using DeepPace.Application.Features.Admin.Accounts.DTOs;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Google.Apis.Auth;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection;
using DeepPace.Api.Contracts;
using DeepPace.Api.Http;
using DeepPace.Application.Common;
using DeepPace.Application.Interfaces;
using DeepPace.Domain.Entities;
using DeepPace.Infrastructure.Persistence;
using DeepPace.Infrastructure.Security;

namespace DeepPace.Api.Endpoints;

public static class AuthEndpoints
{
    public static RouteGroupBuilder MapAuthEndpoints(this RouteGroupBuilder group, IConfiguration configuration)
    {
        var jwtSecret = configuration["Jwt:Secret"];
        if (string.IsNullOrWhiteSpace(jwtSecret) || jwtSecret.Length < 32)
        {
            throw new InvalidOperationException("Jwt:Secret must be configured with at least 32 characters (256-bit entropy).");
        }
        var jwtIssuer = configuration["Jwt:Issuer"] ?? "DeepPace";
        var jwtAudience = configuration["Jwt:Audience"] ?? "DeepPaceUsers";
        var jwtExpiryMinutes = configuration.GetValue<int?>("Jwt:ExpiryMinutes") ?? 60;
        // Standard Email & Password Registration
        group.MapPost("/register", async (
            [FromBody] RegisterRequest request,
            DeepPaceDbContext db,
            IOtpService otpService,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
            {
                return Error.EmailPasswordRequired.ToProblem(StatusCodes.Status400BadRequest);
            }

            if (request.Password.Length < 8)
            {
                return new Error("AUTH_PASSWORD_TOO_SHORT", "Password must be at least 8 characters long.").ToProblem(StatusCodes.Status400BadRequest);
            }

            var normalizedEmail = request.Email.Trim().ToLowerInvariant();
            var exists = await db.Users.AnyAsync(u => u.Email.ToLower() == normalizedEmail, ct);
            if (exists)
            {
                return Error.EmailExists.ToProblem(StatusCodes.Status409Conflict);
            }

            var name = string.IsNullOrWhiteSpace(request.Name) ? normalizedEmail.Split('@')[0] : request.Name.Trim();
            var locale = request.Locale ?? "en";
            var pending = new PendingRegistration(name, PasswordHasher.HashPassword(request.Password), locale);

            var result = await otpService.RequestAsync(normalizedEmail, OtpPurpose.EmailVerification, pending, locale, ct);
            if (result.IsFailure)
            {
                return result.Error.ToProblem();
            }

            // Step 1 of OTP-first registration: no session is issued until the code is verified.
            return Results.Ok(new OtpChallengeResponse(normalizedEmail));
        })
        .WithName("Register")
        .WithSummary("Register User (request email verification code)")
        .WithDescription("Validates the input, stores a pending registration, and emails a verification code. No account or session is created until the code is verified.")
        .Produces<OtpChallengeResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireRateLimiting("OtpEndpointsPolicy");

        // Standard Email & Password Login
        group.MapPost("/login", async (
            [FromBody] LoginRequest request,
            HttpContext context,
            DeepPaceDbContext db,
            IRefreshTokenService tokenService) =>
        {
            if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
            {
                return Error.EmailPasswordRequired.ToProblem(StatusCodes.Status400BadRequest);
            }

            var normalizedEmail = request.Email.Trim().ToLowerInvariant();
            var user = await db.Users.Include(u => u.Role).FirstOrDefaultAsync(u => u.Email.ToLower() == normalizedEmail);

            if (user == null || string.IsNullOrWhiteSpace(user.PasswordHash))
            {
                return Error.InvalidCredentials.ToProblem(StatusCodes.Status400BadRequest);
            }

            if (user.Role == null)
            {
                return Error.Custom("Role.Unavailable", "Account role is unavailable.").ToProblem(StatusCodes.Status503ServiceUnavailable);
            }

            if (user.Status == DeepPace.Domain.Enums.AccountStatus.Suspended)
            {
                return Error.Custom("AUTH_ACCOUNT_SUSPENDED", "Account is suspended.").ToProblem(StatusCodes.Status403Forbidden);
            }
            if (!PasswordHasher.VerifyPassword(request.Password, user.PasswordHash))
            {
                return Error.InvalidCredentials.ToProblem(StatusCodes.Status400BadRequest);
            }

            // Automatic password rehash migration if iterations were upgraded
            if (PasswordHasher.NeedsRehash(user.PasswordHash))
            {
                user.PasswordHash = PasswordHasher.HashPassword(request.Password);
                user.MarkUpdated();
                await db.SaveChangesAsync();
            }

            var (rawRefreshToken, _) = await tokenService.IssueTokenAsync(user.Id, isPersistent: request.RememberMe);
            SetRefreshTokenCookie(context, rawRefreshToken, request.RememberMe);

            var token = GenerateJwtToken(user, jwtSecret, jwtIssuer, jwtAudience, jwtExpiryMinutes);
            return Results.Ok(new AuthSessionResponse(
                Token: token,
                User: new AuthUserDto(
                    Id: user.Id,
                    Email: user.Email,
                    Name: user.Name,
                    PreferredLocale: user.PreferredLocale,
                    TargetRole: user.TargetRole,
                    DailyGoalMinutes: user.DailyGoalMinutes,
                    AvatarUrl: user.AvatarUrl,
                    Role: user.Role.ToDescriptor())));
        })
        .WithName("Login")
        .WithSummary("Login User")
        .WithDescription("Authenticates user with standard email and password.")
        .Produces<AuthSessionResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest);

        // Google OAuth Login
        group.MapPost("/google", async (
            [FromBody] GoogleAuthRequest request,
            HttpContext context,
            DeepPaceDbContext db,
            IRefreshTokenService tokenService,
            ILoggerFactory loggerFactory,
            IConfiguration config,
            CancellationToken ct) =>
        {
            var clientId = (!string.IsNullOrWhiteSpace(config["Authentication:Google:ClientId"]) ? config["Authentication:Google:ClientId"] : null)
                ?? (!string.IsNullOrWhiteSpace(config["Authentication__Google__ClientId"]) ? config["Authentication__Google__ClientId"] : null)
                ?? (!string.IsNullOrWhiteSpace(config["GOOGLE_CLIENT_ID"]) ? config["GOOGLE_CLIENT_ID"] : null);

            if (string.IsNullOrWhiteSpace(clientId))
            {
                return Error.GoogleNotConfigured.ToProblem(StatusCodes.Status400BadRequest);
            }

            var rawToken = !string.IsNullOrWhiteSpace(request.AccessToken) ? request.AccessToken : request.IdToken;
            if (string.IsNullOrWhiteSpace(rawToken))
            {
                return Error.GoogleTokenInvalid.ToProblem(StatusCodes.Status400BadRequest);
            }

            string? email = null;
            string? name = null;
            string? avatarUrl = null;
            string? subject = null;

            if (rawToken.StartsWith("ya29.") || !rawToken.Contains('.'))
            {
                var factory = context.RequestServices.GetService<IHttpClientFactory>();
                using var httpClient = factory?.CreateClient() ?? new HttpClient();
                httpClient.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", rawToken);
                var userInfoRes = await httpClient.GetAsync("https://www.googleapis.com/oauth2/v3/userinfo", ct);
                if (!userInfoRes.IsSuccessStatusCode)
                {
                    return Error.GoogleTokenInvalid.ToProblem(StatusCodes.Status400BadRequest);
                }

                var userInfoJson = await userInfoRes.Content.ReadAsStringAsync(ct);
                using var doc = JsonDocument.Parse(userInfoJson);
                var root = doc.RootElement;
                if (!root.TryGetProperty("email", out var emailProp) || string.IsNullOrWhiteSpace(emailProp.GetString()))
                {
                    return Error.GoogleTokenInvalid.ToProblem(StatusCodes.Status400BadRequest);
                }

                email = emailProp.GetString()!;
                name = root.TryGetProperty("name", out var nameProp) ? nameProp.GetString() : email.Split('@')[0];
                avatarUrl = root.TryGetProperty("picture", out var picProp) ? picProp.GetString() : null;
                subject = root.TryGetProperty("sub", out var subProp) ? subProp.GetString() : null;
            }
            else
            {
                GoogleJsonWebSignature.Payload payload;
                try
                {
                    payload = await GoogleJsonWebSignature.ValidateAsync(rawToken, new GoogleJsonWebSignature.ValidationSettings
                    {
                        Audience = new[] { clientId.Trim() },
                        IssuedAtClockTolerance = TimeSpan.FromMinutes(5),
                        ExpirationTimeClockTolerance = TimeSpan.FromMinutes(5)
                    });
                    email = payload.Email;
                    name = payload.Name ?? payload.Email.Split('@')[0];
                    avatarUrl = payload.Picture;
                    subject = payload.Subject;
                }
                catch (Exception ex)
                {
                    loggerFactory.CreateLogger("GoogleAuth").LogWarning(ex, "Google token validation failed: {Message}", ex.Message);
                    return new Error(Error.GoogleTokenInvalid.Code, "Invalid Google token: " + ex.Message).ToProblem(StatusCodes.Status400BadRequest);
                }
            }
            var user = await db.Users.Include(u => u.Role).FirstOrDefaultAsync(u => u.Email == email);
            if (user != null && user.Status == DeepPace.Domain.Enums.AccountStatus.Suspended)
            {
                return Error.Custom("AUTH_ACCOUNT_SUSPENDED", "Account is suspended.").ToProblem(StatusCodes.Status403Forbidden);
            }
            if (user == null)
            {
                var defaultRole = await db.Roles.FirstOrDefaultAsync(r => r.Id == RoleDefaults.LearnerRoleId && !r.IsDeleted, ct);
                if (defaultRole == null)
                {
                    return Error.Custom("Role.DefaultMissing", "System default role is unavailable.").ToProblem(StatusCodes.Status503ServiceUnavailable);
                }

                user = new User
                {
                    Email = email!,
                    Name = name ?? email!.Split('@')[0],
                    AvatarUrl = avatarUrl,
                    GoogleSubjectId = subject,
                    PreferredLocale = "vi",
                    TargetRole = "Deep Work & Focus Practitioner",
                    DailyGoalMinutes = 10,
                    RoleId = RoleDefaults.LearnerRoleId,
                    Role = defaultRole
                };
                await db.Users.AddAsync(user);

                var streak = StreakRecord.Create(user.Id);
                await db.StreakRecords.AddAsync(streak);

                await db.SaveChangesAsync(ct);
            }
            else
            {
                bool updated = false;
                if (string.IsNullOrWhiteSpace(user.GoogleSubjectId) && !string.IsNullOrWhiteSpace(subject))
                {
                    user.GoogleSubjectId = subject;
                    updated = true;
                }
                if (!string.IsNullOrWhiteSpace(avatarUrl) && user.AvatarUrl != avatarUrl)
                {
                    user.AvatarUrl = avatarUrl;
                    updated = true;
                }
                if (string.IsNullOrWhiteSpace(user.Name) && !string.IsNullOrWhiteSpace(name))
                {
                    user.Name = name;
                    updated = true;
                }
                if (string.IsNullOrWhiteSpace(user.TargetRole))
                {
                    user.TargetRole = "Deep Work & Focus Practitioner";
                    updated = true;
                }
                if (user.DailyGoalMinutes <= 0)
                {
                    user.DailyGoalMinutes = 10;
                    updated = true;
                }

                if (updated)
                {
                    user.UpdatedAt = DateTime.UtcNow;
                    await db.SaveChangesAsync();
                }
            }

            if (user.Role == null)
            {
                user.Role = await db.Roles.AsNoTracking().FirstOrDefaultAsync(r => r.Id == user.RoleId && !r.IsDeleted, ct);
                if (user.Role == null)
                {
                    return Error.Custom("Role.Unavailable", "Account role is unavailable.").ToProblem(StatusCodes.Status503ServiceUnavailable);
                }
            }

            var (rawRefreshToken, _) = await tokenService.IssueTokenAsync(user.Id);
            SetRefreshTokenCookie(context, rawRefreshToken);

            var token = GenerateJwtToken(user, jwtSecret, jwtIssuer, jwtAudience, jwtExpiryMinutes);
            return Results.Ok(new AuthSessionResponse(
                Token: token,
                User: new AuthUserDto(
                    Id: user.Id,
                    Email: user.Email,
                    Name: user.Name,
                    PreferredLocale: user.PreferredLocale,
                    TargetRole: user.TargetRole,
                    DailyGoalMinutes: user.DailyGoalMinutes,
                    AvatarUrl: user.AvatarUrl,
                    Role: user.Role.ToDescriptor())));
        })
        .WithName("GoogleLogin")
        .WithSummary("Google Login")
        .WithDescription("Authenticates with Google ID token and returns app JWT.")
        .Produces<AuthSessionResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest);

        // Refresh Token Rotation
        group.MapPost("/refresh", async (
            HttpContext context,
            IRefreshTokenService tokenService) =>
        {
            var rawToken = context.Request.Cookies["refreshToken"];
            if (string.IsNullOrWhiteSpace(rawToken))
            {
                return new Error("AUTH_INVALID_CREDENTIALS", "Refresh token is missing.").ToProblem(StatusCodes.Status401Unauthorized);
            }

            var rotateResult = await tokenService.RotateTokenAsync(rawToken);
            if (!rotateResult.IsSuccess)
            {
                ClearRefreshTokenCookie(context);
                var statusCode = rotateResult.Error.Code == "AUTH_ACCOUNT_SUSPENDED"
                    ? StatusCodes.Status403Forbidden
                    : StatusCodes.Status401Unauthorized;
                return rotateResult.Error.ToProblem(statusCode);
            }
            var (newRawToken, newToken, user) = rotateResult.Value;
            SetRefreshTokenCookie(context, newRawToken, newToken.IsPersistent);
            if (user.Role == null)
            {
                return Error.Custom("Role.Unavailable", "Account role is unavailable.").ToProblem(StatusCodes.Status503ServiceUnavailable);
            }

            var newAccessToken = GenerateJwtToken(user, jwtSecret, jwtIssuer, jwtAudience, jwtExpiryMinutes);
            return Results.Ok(new AuthSessionResponse(
                Token: newAccessToken,
                User: new AuthUserDto(
                    Id: user.Id,
                    Email: user.Email,
                    Name: user.Name,
                    PreferredLocale: user.PreferredLocale,
                    TargetRole: user.TargetRole,
                    DailyGoalMinutes: user.DailyGoalMinutes,
                    AvatarUrl: user.AvatarUrl,
                    Role: user.Role.ToDescriptor())));
        })
        .WithName("RefreshToken")
        .WithSummary("Refresh Access Token")
        .WithDescription("Rotates refresh token and issues a new access token.")
        .Produces<AuthSessionResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized);

        // Revoke Token / Logout
        group.MapPost("/revoke", async (
            HttpContext context,
            IRefreshTokenService tokenService) =>
        {
            var rawToken = context.Request.Cookies["refreshToken"];
            if (!string.IsNullOrWhiteSpace(rawToken))
            {
                await tokenService.RevokeFamilyAsync(rawToken);
            }
            ClearRefreshTokenCookie(context);
            return Results.NoContent();
        })
        .WithName("RevokeToken")
        .WithSummary("Revoke Token")
        .WithDescription("Revokes refresh token family and clears the cookie.")
        .Produces(StatusCodes.Status204NoContent);

        // Register Step 2: verify the emailed code, create the account, and sign in
        group.MapPost("/register/verify", async (
            [FromBody] VerifyRegistrationRequest request,
            HttpContext context,
            DeepPaceDbContext db,
            IOtpService otpService,
            IRefreshTokenService tokenService,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Code))
            {
                return Error.OtpInvalid.ToProblem();
            }

            var verify = await otpService.VerifyAsync(request.Email, OtpPurpose.EmailVerification, request.Code, ct);
            if (verify.IsFailure)
            {
                return verify.Error.ToProblem();
            }

            var otp = verify.Value;
            var normalizedEmail = request.Email.Trim().ToLowerInvariant();

            if (await db.Users.AnyAsync(u => u.Email.ToLower() == normalizedEmail, ct))
            {
                return Error.EmailExists.ToProblem(StatusCodes.Status409Conflict);
            }

            if (string.IsNullOrWhiteSpace(otp.PendingPasswordHash))
            {
                return Error.OtpInvalid.ToProblem();
            }

            var defaultRole = await db.Roles.AsNoTracking().FirstOrDefaultAsync(r => r.Id == RoleDefaults.LearnerRoleId && !r.IsDeleted, ct);
            if (defaultRole == null)
            {
                return Error.Custom("Role.DefaultMissing", "System default role is unavailable.").ToProblem(StatusCodes.Status503ServiceUnavailable);
            }

            var user = new User
            {
                Email = normalizedEmail,
                Name = string.IsNullOrWhiteSpace(otp.PendingName) ? normalizedEmail.Split('@')[0] : otp.PendingName!,
                PasswordHash = otp.PendingPasswordHash!,
                PreferredLocale = otp.PendingLocale ?? "en",
                TargetRole = "Deep Work & Focus Practitioner",
                DailyGoalMinutes = 10,
                RoleId = RoleDefaults.LearnerRoleId
            };

            await db.Users.AddAsync(user, ct);
            await db.StreakRecords.AddAsync(StreakRecord.Create(user.Id), ct);
            await db.SaveChangesAsync(ct);


            var (rawRefreshToken, _) = await tokenService.IssueTokenAsync(user.Id, isPersistent: request.RememberMe);
            SetRefreshTokenCookie(context, rawRefreshToken, request.RememberMe);

            var token = GenerateJwtToken(user, jwtSecret, jwtIssuer, jwtAudience, jwtExpiryMinutes);
            return Results.Ok(new AuthSessionResponse(
                Token: token,
                User: new AuthUserDto(
                    Id: user.Id,
                    Email: user.Email,
                    Name: user.Name,
                    PreferredLocale: user.PreferredLocale,
                    TargetRole: user.TargetRole,
                    DailyGoalMinutes: user.DailyGoalMinutes,
                    AvatarUrl: user.AvatarUrl,
                    Role: defaultRole.ToDescriptor())));
        })
        .WithName("RegisterVerify")
        .WithSummary("Verify Registration Code")
        .WithDescription("Verifies the email OTP, creates the user, and returns an authenticated session.")
        .Produces<AuthSessionResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireRateLimiting("OtpEndpointsPolicy");

        // Forgot Password: always 200 (anti-enumeration); emails a reset code if the account exists
        group.MapPost("/forgot-password", async (
            [FromBody] ForgotPasswordRequest request,
            DeepPaceDbContext db,
            IOtpService otpService,
            CancellationToken ct) =>
        {
            if (!string.IsNullOrWhiteSpace(request.Email))
            {
                var normalizedEmail = request.Email.Trim().ToLowerInvariant();
                var user = await db.Users.FirstOrDefaultAsync(u => u.Email.ToLower() == normalizedEmail, ct);
                if (user != null)
                {
                    // Ignore cooldown result to avoid leaking existence; transport failures still surface as 500.
                    await otpService.RequestAsync(normalizedEmail, OtpPurpose.PasswordReset, null, user.PreferredLocale, ct);
                }
            }

            return Results.Ok(new MessageResponse("If the email is registered, a reset code has been sent."));
        })
        .WithName("ForgotPassword")
        .WithSummary("Request Password Reset Code")
        .WithDescription("Sends a password reset OTP when the email is registered. Always returns 200 to prevent account enumeration.")
        .Produces<MessageResponse>(StatusCodes.Status200OK)
        .RequireRateLimiting("OtpEndpointsPolicy");

        // Reset Password: verify code, set new hash, revoke all sessions
        group.MapPost("/reset-password", async (
            [FromBody] ResetPasswordRequest request,
            HttpContext context,
            DeepPaceDbContext db,
            IOtpService otpService,
            IRefreshTokenService tokenService,
            [FromServices] IAccountSessionAuthority sessionAuthority,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Code))
            {
                return Error.OtpInvalid.ToProblem();
            }

            if (string.IsNullOrWhiteSpace(request.NewPassword) || request.NewPassword.Length < 8)
            {
                return new Error("AUTH_PASSWORD_TOO_SHORT", "Password must be at least 8 characters long.").ToProblem(StatusCodes.Status400BadRequest);
            }

            var verify = await otpService.VerifyAsync(request.Email, OtpPurpose.PasswordReset, request.Code, ct);
            if (verify.IsFailure)
            {
                return verify.Error.ToProblem();
            }

            var normalizedEmail = request.Email.Trim().ToLowerInvariant();
            var user = await db.Users.FirstOrDefaultAsync(u => u.Email.ToLower() == normalizedEmail, ct);
            if (user == null)
            {
                return Error.InvalidCredentials.ToProblem(StatusCodes.Status400BadRequest);
            }

            user.PasswordHash = PasswordHasher.HashPassword(request.NewPassword);
            user.MarkUpdated();
            await db.SaveChangesAsync(ct);

            // A credential change signs the account out of every device.
            await tokenService.RevokeAllForUserAsync(user.Id, ct);
            sessionAuthority.InvalidateUser(user.Id);
            ClearRefreshTokenCookie(context);

            return Results.Ok(new MessageResponse("Password has been reset. Please sign in again."));
        })
        .WithName("ResetPassword")
        .WithSummary("Reset Password")
        .WithDescription("Verifies the reset OTP, updates the password, and revokes all refresh token families for the user.")
        .Produces<MessageResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .RequireRateLimiting("OtpEndpointsPolicy");

        // Resend an OTP (subject to the 60s cooldown)
        group.MapPost("/otp/resend", async (
            [FromBody] ResendOtpRequest request,
            DeepPaceDbContext db,
            IOtpService otpService,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.Email)
                || string.IsNullOrWhiteSpace(request.Purpose)
                || !Enum.TryParse<OtpPurpose>(request.Purpose, ignoreCase: true, out var purpose))
            {
                return Error.OtpInvalid.ToProblem();
            }

            var normalizedEmail = request.Email.Trim().ToLowerInvariant();

            if (purpose == OtpPurpose.PasswordReset)
            {
                var user = await db.Users.FirstOrDefaultAsync(u => u.Email.ToLower() == normalizedEmail, ct);
                if (user == null)
                {
                    return Results.Ok(new MessageResponse("If the email is registered, a reset code has been sent."));
                }

                var reset = await otpService.RequestAsync(normalizedEmail, OtpPurpose.PasswordReset, null, user.PreferredLocale, ct);
                return reset.IsFailure ? reset.Error.ToProblem() : Results.Ok(new OtpChallengeResponse(normalizedEmail));
            }

            var resend = await otpService.RequestAsync(normalizedEmail, OtpPurpose.EmailVerification, null, null, ct);
            return resend.IsFailure ? resend.Error.ToProblem() : Results.Ok(new OtpChallengeResponse(normalizedEmail));
        })
        .WithName("ResendOtp")
        .WithSummary("Resend OTP")
        .WithDescription("Re-issues a verification or password reset code, subject to the resend cooldown.")
        .Produces<OtpChallengeResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status429TooManyRequests)
        .RequireRateLimiting("OtpEndpointsPolicy");

        return group;
    }

    private static bool IsHttpsRequest(HttpContext context)
    {
        return context.Request.IsHttps ||
               string.Equals(context.Request.Headers["X-Forwarded-Proto"], "https", StringComparison.OrdinalIgnoreCase);
    }

    private static void SetRefreshTokenCookie(HttpContext context, string refreshToken, bool persistent = true)
    {
        var isHttps = IsHttpsRequest(context);
        var options = new CookieOptions
        {
            HttpOnly = true,
            Secure = isHttps,
            SameSite = SameSiteMode.Lax,
            Path = "/"
        };
        if (persistent)
        {
            options.MaxAge = TimeSpan.FromDays(30);
        }
        context.Response.Cookies.Append("refreshToken", refreshToken, options);
    }

    private static void ClearRefreshTokenCookie(HttpContext context)
    {
        var isHttps = IsHttpsRequest(context);
        context.Response.Cookies.Delete("refreshToken", new CookieOptions
        {
            HttpOnly = true,
            Secure = isHttps,
            SameSite = SameSiteMode.Lax,
            Path = "/"
        });
    }

    private static string GenerateJwtToken(User user, string secret, string issuer, string audience, int expiryMinutes = 60)
    {
        var tokenHandler = new JwtSecurityTokenHandler();
        var key = Encoding.UTF8.GetBytes(secret);

        var tokenDescriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new Claim(ClaimTypes.Email, user.Email),
                new Claim(ClaimTypes.Name, user.Name),
                new Claim("session_version", user.AuthenticationVersion.ToString())
            }),
            Expires = DateTime.UtcNow.AddMinutes(expiryMinutes),
            Issuer = issuer,
            Audience = audience,
            SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(key), SecurityAlgorithms.HmacSha256Signature)
        };

        var token = tokenHandler.CreateToken(tokenDescriptor);
        return tokenHandler.WriteToken(token);
    }
}

public record RegisterRequest(string Email, string Password, string? Name = null, string? Locale = "en", bool RememberMe = true);
public record LoginRequest(string Email, string Password, bool RememberMe = true);
public record GoogleAuthRequest(string? IdToken = null, string? AccessToken = null);
public record VerifyRegistrationRequest(string Email, string Code, bool RememberMe = true);
public record ForgotPasswordRequest(string Email);
public record ResetPasswordRequest(string Email, string Code, string NewPassword);
public record ResendOtpRequest(string Email, string Purpose);
public record OtpChallengeResponse(string Email);
