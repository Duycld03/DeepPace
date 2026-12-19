using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using DeepPace.Application.Interfaces;
using DeepPace.Domain.Common;
using DeepPace.Domain.Entities;

namespace DeepPace.Infrastructure.Persistence;

public class DeepPaceDbContext : DbContext, IDeepPaceDbContext
{
    public DeepPaceDbContext(DbContextOptions<DeepPaceDbContext> options) : base(options)
    {
    }

    public DbSet<User> Users => Set<User>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<AuthorizationInitialization> AuthorizationInitializations => Set<AuthorizationInitialization>();
    public DbSet<InterviewQuestion> InterviewQuestions => Set<InterviewQuestion>();
    public DbSet<DocumentBook> DocumentBooks => Set<DocumentBook>();
    public DbSet<DocumentCategory> DocumentCategories => Set<DocumentCategory>();
    public DbSet<DocumentChunk> DocumentChunks => Set<DocumentChunk>();
    public DbSet<DocumentChunkAudio> DocumentChunkAudios => Set<DocumentChunkAudio>();
    public DbSet<DailyDrill> DailyDrills => Set<DailyDrill>();
    public DbSet<SpacedRepetitionCard> SpacedRepetitionCards => Set<SpacedRepetitionCard>();
    public DbSet<StreakRecord> StreakRecords => Set<StreakRecord>();
    public DbSet<UserHighlight> UserHighlights => Set<UserHighlight>();
    public DbSet<TermExplanationCache> TermExplanationCaches => Set<TermExplanationCache>();
    public DbSet<TechInsight> TechInsights => Set<TechInsight>();
    public DbSet<UserInsightBookmark> UserInsightBookmarks => Set<UserInsightBookmark>();
    public DbSet<QuizQuestion> QuizQuestions => Set<QuizQuestion>();
    public DbSet<UserQuizProgress> UserQuizProgresses => Set<UserQuizProgress>();
    public DbSet<UserBookPacer> UserBookPacers => Set<UserBookPacer>();
    public DbSet<UserPushSubscription> UserPushSubscriptions => Set<UserPushSubscription>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<EmailOtp> EmailOtps => Set<EmailOtp>();
    public DbSet<CatalogDocument> CatalogDocuments => Set<CatalogDocument>();
    public DbSet<CatalogSlice> CatalogSlices => Set<CatalogSlice>();
    public DbSet<AdminAuditEvent> AdminAuditEvents => Set<AdminAuditEvent>();
    public DbSet<IngestionAttempt> IngestionAttempts => Set<IngestionAttempt>();
    public DbSet<IngestionSource> IngestionSources => Set<IngestionSource>();
    public DbSet<AccountSourceQuota> AccountSourceQuotas => Set<AccountSourceQuota>();
    public DbSet<StorageReservation> StorageReservations => Set<StorageReservation>();
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Apply all entity configurations in this assembly
        modelBuilder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());

        var isNpgsql = Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true;

        if (isNpgsql)
        {
            // Enable pgvector extension in PostgreSQL
            modelBuilder.HasPostgresExtension("vector");
            modelBuilder.Entity<DocumentChunk>().Property(c => c.Embedding).HasColumnType("vector(768)");
            modelBuilder.Entity<TermExplanationCache>().Property(t => t.Embedding).HasColumnType("vector(768)");

            // Configure HNSW approximate nearest neighbor (ANN) indexes for sub-millisecond semantic search
            modelBuilder.Entity<DocumentChunk>()
                .HasIndex(c => c.Embedding)
                .HasMethod("hnsw")
                .HasOperators("vector_cosine_ops");

            modelBuilder.Entity<TermExplanationCache>()
                .HasIndex(t => t.Embedding)
                .HasMethod("hnsw")
                .HasOperators("vector_cosine_ops");
            modelBuilder.Entity<CatalogSlice>().Property(c => c.Embedding).HasColumnType("vector(768)");
            modelBuilder.Entity<CatalogSlice>()
                .HasIndex(c => c.Embedding)
                .HasMethod("hnsw")
                .HasOperators("vector_cosine_ops");
        }
        else
        {
            // For SQLite / InMemory test providers, convert Vector to string directly to avoid EF 9 primitive collection conflicts
            modelBuilder.Entity<DocumentChunk>()
                .Property(c => c.Embedding)
                .HasConversion(
                    v => v == null ? null : string.Join(";", v.ToArray()),
                    s => s == null ? null : new Pgvector.Vector(s.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(float.Parse).ToArray()));

            modelBuilder.Entity<TermExplanationCache>()
                .Property(t => t.Embedding)
                .HasConversion(
                    v => v == null ? null : string.Join(";", v.ToArray()),
                    s => s == null ? null : new Pgvector.Vector(s.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(float.Parse).ToArray()));
            modelBuilder.Entity<CatalogSlice>()
                .Property(c => c.Embedding)
                .HasConversion(
                    v => v == null ? null : string.Join(";", v.ToArray()),
                    s => s == null ? null : new Pgvector.Vector(s.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(float.Parse).ToArray()));

            foreach (var entityType in modelBuilder.Model.GetEntityTypes())
            {
                var properties = entityType.ClrType.GetProperties()
                    .Where(p => p.PropertyType == typeof(DateTimeOffset) || p.PropertyType == typeof(DateTimeOffset?));
                foreach (var property in properties)
                {
                    modelBuilder.Entity(entityType.ClrType)
                        .Property(property.Name)
                        .HasConversion(new Microsoft.EntityFrameworkCore.Storage.ValueConversion.DateTimeOffsetToBinaryConverter());
                }

                var timeProperties = entityType.ClrType.GetProperties()
                    .Where(p => p.PropertyType == typeof(TimeOnly) || p.PropertyType == typeof(TimeOnly?));
                foreach (var property in timeProperties)
                {
                    modelBuilder.Entity(entityType.ClrType)
                        .Property(property.Name)
                        .HasConversion<string>();
                }
            }
        }

        // Global query filter for soft delete
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            if (typeof(BaseEntity).IsAssignableFrom(entityType.ClrType))
            {
                modelBuilder.Entity(entityType.ClrType)
                    .HasQueryFilter(ConvertFilterExpression(entityType.ClrType));
            }
        }
    }

    private static LambdaExpression ConvertFilterExpression(Type entityType)
    {
        var parameter = Expression.Parameter(entityType, "e");
        var property = Expression.Property(parameter, nameof(BaseEntity.IsDeleted));
        var condition = Expression.Equal(property, Expression.Constant(false));
        return Expression.Lambda(condition, parameter);
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        foreach (var entry in ChangeTracker.Entries<AdminAuditEvent>())
        {
            if (entry.State == EntityState.Modified || entry.State == EntityState.Deleted)
            {
                throw new InvalidOperationException("AdminAuditEvent records are append-only and cannot be modified or deleted.");
            }
        }

        return base.SaveChangesAsync(cancellationToken);
    }

    public override int SaveChanges()
    {
        foreach (var entry in ChangeTracker.Entries<AdminAuditEvent>())
        {
            if (entry.State == EntityState.Modified || entry.State == EntityState.Deleted)
            {
                throw new InvalidOperationException("AdminAuditEvent records are append-only and cannot be modified or deleted.");
            }
        }

        return base.SaveChanges();
    }
}

public class DeepPaceDbContextFactory : Microsoft.EntityFrameworkCore.Design.IDesignTimeDbContextFactory<DeepPaceDbContext>
{
    public DeepPaceDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<DeepPaceDbContext>();
        optionsBuilder.UseNpgsql("Host=localhost;Port=5432;Database=deeppace_db;Username=deeppace_user;Password=deeppace_password_secret",
            o => o.UseVector());
        return new DeepPaceDbContext(optionsBuilder.Options);
    }
}
