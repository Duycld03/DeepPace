using DeepPace.Application.Features.Admin.Categories.DTOs;
using Microsoft.EntityFrameworkCore;
using DeepPace.Application.Common;
using DeepPace.Application.Features.Catalog.DTOs;
using DeepPace.Application.Interfaces;
using DeepPace.Domain.Enums;

namespace DeepPace.Application.Features.Catalog.Admin.GetDocumentById;

public record AdminGetCatalogDocumentByIdRequest(Guid Id);

public class AdminGetCatalogDocumentByIdHandler : IUseCase<AdminGetCatalogDocumentByIdRequest, AdminCatalogDocumentDto>
{
    private readonly IDeepPaceDbContext _dbContext;

    public AdminGetCatalogDocumentByIdHandler(IDeepPaceDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<Result<AdminCatalogDocumentDto>> ExecuteAsync(
        AdminGetCatalogDocumentByIdRequest request,
        CancellationToken cancellationToken = default)
    {
        // Project eligibility aggregates in SQL to avoid loading full slice markdown and vector(768) embeddings.
        var doc = await _dbContext.CatalogDocuments
            .AsNoTracking()
            .Where(d => d.Id == request.Id && !d.IsDeleted)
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
            .FirstOrDefaultAsync(cancellationToken);

        if (doc == null)
        {
            return Error.Custom("Catalog.NotFound", "Catalog document not found.");
        }

        var unmet = new List<string>();
        if (doc.ProcessingStatus != ProcessingStatus.Ready)
            unmet.Add("Document processing must be complete and in Ready status.");
        if (doc.SliceCount == 0)
            unmet.Add("Document must contain at least one extracted slice.");
        else
        {
            if (doc.HasEmptySlice)
                unmet.Add("All extracted slices must contain readable source content.");
            var target = Math.Min(3, doc.SliceCount);
            if (doc.InitialUnformattedCount > 0)
                unmet.Add($"First {target} initial slices require AI initial formatting before publication.");
        }
        if (string.IsNullOrWhiteSpace(doc.AttributionText) && string.IsNullOrWhiteSpace(doc.AuthorOrSourceUrl))
            unmet.Add("Source attribution or author URL is required.");

        return new AdminCatalogDocumentDto(
            Id: doc.Id,
            Title: doc.Title,
            Description: doc.Description,
            CategoryId: doc.CategoryId,
            Category: doc.Category!.ToDescriptor(),
            Language: doc.Language,
            SourceType: doc.SourceType,
            AuthorOrSourceUrl: doc.AuthorOrSourceUrl,
            AttributionText: doc.AttributionText,
            Visibility: doc.Visibility,
            ProcessingStatus: doc.ProcessingStatus,
            TotalSlices: doc.TotalSlices,
            EstimatedReadMinutes: doc.EstimatedReadMinutes,
            Revision: doc.Revision,
            ConcurrencyVersion: doc.ConcurrencyVersion,
            ProcessingGeneration: doc.ProcessingGeneration,
            ProcessingStatusMessage: doc.ProcessingStatusMessage,
            ProcessingErrorMessage: doc.ProcessingErrorMessage,
            CreatedByUserId: doc.CreatedByUserId,
            ReviewedByUserId: doc.ReviewedByUserId,
            ReviewedRevision: doc.ReviewedRevision,
            ReviewedAt: doc.ReviewedAt,
            PublishedByUserId: doc.PublishedByUserId,
            PublishedAt: doc.PublishedAt,
            HiddenByUserId: doc.HiddenByUserId,
            HiddenAt: doc.HiddenAt,
            CreatedAt: doc.CreatedAt,
            UpdatedAt: doc.UpdatedAt,
            IsEligibleForPublication: unmet.Count == 0,
            UnmetPublicationRequirements: unmet);
    }
}
