using DeepPace.Application.Features.Admin.Categories.DTOs;
using DeepPace.Domain.Entities;

using Microsoft.EntityFrameworkCore;
using DeepPace.Application.Common;
using DeepPace.Application.Features.Catalog.DTOs;
using DeepPace.Application.Interfaces;
using DeepPace.Domain.Enums;

namespace DeepPace.Application.Features.Catalog.Admin.GetDocuments;

public record AdminGetCatalogDocumentsRequest(
    string? Search = null,
    CatalogVisibility? Visibility = null,
    ProcessingStatus? Status = null,
    Guid? CategoryId = null,
    int Page = 1,
    int PageSize = 20);

public record AdminGetCatalogDocumentsResponse(
    IReadOnlyList<AdminCatalogDocumentDto> Items,
    int TotalCount,
    int Page,
    int PageSize);

public class AdminGetCatalogDocumentsHandler : IUseCase<AdminGetCatalogDocumentsRequest, AdminGetCatalogDocumentsResponse>
{
    private readonly IDeepPaceDbContext _dbContext;

    public AdminGetCatalogDocumentsHandler(IDeepPaceDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<Result<AdminGetCatalogDocumentsResponse>> ExecuteAsync(
        AdminGetCatalogDocumentsRequest request,
        CancellationToken cancellationToken = default)
    {
        var page = Math.Max(1, request.Page);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);

        var query = _dbContext.CatalogDocuments
            .AsNoTracking()
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var trimmed = request.Search.Trim();
            var isNpgsql = (_dbContext as DbContext)?.Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true;
            if (isNpgsql)
            {
                var pattern = $"%{EscapeLikePattern(trimmed)}%";
                query = query.Where(d => EF.Functions.ILike(d.Title, pattern) || EF.Functions.ILike(d.Description, pattern));
            }
            else
            {
                var search = trimmed.ToLower();
                query = query.Where(d => d.Title.ToLower().Contains(search) || d.Description.ToLower().Contains(search));
            }
        }

        if (request.Visibility.HasValue)
        {
            query = query.Where(d => d.Visibility == request.Visibility.Value);
        }

        if (request.Status.HasValue)
        {
            query = query.Where(d => d.ProcessingStatus == request.Status.Value);
        }

        if (request.CategoryId.HasValue)
        {
            query = query.Where(d => d.CategoryId == request.CategoryId.Value);
        }

        var totalCount = await query.CountAsync(cancellationToken);

        // Project eligibility aggregates in SQL so full slice markdown and vector(768) embeddings are never loaded.
        var items = await query
            .OrderByDescending(d => d.CreatedAt)
            .ThenBy(d => d.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(d => new
            {
                d.Id,
                d.Title,
                d.Description,
                d.CategoryId,
                d.Category,
                d.Language,
                d.SourceType,
                d.AuthorOrSourceUrl,
                d.AttributionText,
                d.Visibility,
                d.ProcessingStatus,
                d.TotalSlices,
                d.EstimatedReadMinutes,
                d.Revision,
                d.ConcurrencyVersion,
                d.ProcessingGeneration,
                d.ProcessingStatusMessage,
                d.ProcessingErrorMessage,
                d.CreatedByUserId,
                d.ReviewedByUserId,
                d.ReviewedRevision,
                d.ReviewedAt,
                d.PublishedByUserId,
                d.PublishedAt,
                d.HiddenByUserId,
                d.HiddenAt,
                d.CreatedAt,
                d.UpdatedAt,
                SliceCount = d.Slices.Count,
                HasEmptySlice = d.Slices.Any(s => s.OriginalTextMarkdown == null || s.OriginalTextMarkdown.Trim() == ""),
                InitialUnformattedCount = d.Slices.OrderBy(s => s.SliceOrder).Take(3).Count(s => !s.IsAiFormatted)
            })
            .ToListAsync(cancellationToken);

        var dtos = items.Select(d =>
        {
            var unmet = new List<string>();
            if (d.ProcessingStatus != ProcessingStatus.Ready)
                unmet.Add("Document processing must be complete and in Ready status.");
            if (d.SliceCount == 0)
                unmet.Add("Document must contain at least one extracted slice.");
            else
            {
                if (d.HasEmptySlice)
                    unmet.Add("All extracted slices must contain readable source content.");
                var target = Math.Min(3, d.SliceCount);
                if (d.InitialUnformattedCount > 0)
                    unmet.Add($"First {target} initial slices require AI initial formatting before publication.");
            }
            if (string.IsNullOrWhiteSpace(d.AttributionText) && string.IsNullOrWhiteSpace(d.AuthorOrSourceUrl))
                unmet.Add("Source attribution or author URL is required.");

            return new AdminCatalogDocumentDto(
                Id: d.Id,
                Title: d.Title,
                Description: d.Description,
                CategoryId: d.CategoryId,
                Category: d.Category!.ToDescriptor(),
                Language: d.Language,
                SourceType: d.SourceType,
                AuthorOrSourceUrl: d.AuthorOrSourceUrl,
                AttributionText: d.AttributionText,
                Visibility: d.Visibility,
                ProcessingStatus: d.ProcessingStatus,
                TotalSlices: d.TotalSlices,
                EstimatedReadMinutes: d.EstimatedReadMinutes,
                Revision: d.Revision,
                ConcurrencyVersion: d.ConcurrencyVersion,
                ProcessingGeneration: d.ProcessingGeneration,
                ProcessingStatusMessage: d.ProcessingStatusMessage,
                ProcessingErrorMessage: d.ProcessingErrorMessage,
                CreatedByUserId: d.CreatedByUserId,
                ReviewedByUserId: d.ReviewedByUserId,
                ReviewedRevision: d.ReviewedRevision,
                ReviewedAt: d.ReviewedAt,
                PublishedByUserId: d.PublishedByUserId,
                PublishedAt: d.PublishedAt,
                HiddenByUserId: d.HiddenByUserId,
                HiddenAt: d.HiddenAt,
                CreatedAt: d.CreatedAt,
                UpdatedAt: d.UpdatedAt,
                IsEligibleForPublication: unmet.Count == 0,
                UnmetPublicationRequirements: unmet);
        }).ToList();

        return new AdminGetCatalogDocumentsResponse(
            Items: dtos,
            TotalCount: totalCount,
            Page: page,
            PageSize: pageSize);
    }

    private static string EscapeLikePattern(string input) =>
        input.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
}
