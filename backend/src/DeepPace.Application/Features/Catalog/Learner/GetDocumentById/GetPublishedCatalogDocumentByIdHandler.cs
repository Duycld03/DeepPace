using DeepPace.Application.Features.Admin.Categories.DTOs;
using Microsoft.EntityFrameworkCore;
using DeepPace.Application.Common;
using DeepPace.Application.Features.Catalog.DTOs;
using DeepPace.Application.Interfaces;
using DeepPace.Domain.Enums;

namespace DeepPace.Application.Features.Catalog.Learner.GetDocumentById;

public record GetPublishedCatalogDocumentByIdRequest(Guid Id, Guid? UserId = null);

public class GetPublishedCatalogDocumentByIdHandler : IUseCase<GetPublishedCatalogDocumentByIdRequest, LearnerCatalogDetailDto>
{
    private readonly IDeepPaceDbContext _dbContext;

    public GetPublishedCatalogDocumentByIdHandler(IDeepPaceDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<Result<LearnerCatalogDetailDto>> ExecuteAsync(
        GetPublishedCatalogDocumentByIdRequest request,
        CancellationToken cancellationToken = default)
    {
        var doc = await _dbContext.CatalogDocuments
            .AsNoTracking()
            .Where(d => d.Id == request.Id && d.Visibility == CatalogVisibility.Published && !d.IsDeleted)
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
                d.TotalSlices,
                d.EstimatedReadMinutes,
                d.PublishedAt
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (doc == null)
        {
            return Error.Custom("Catalog.NotFound", "The requested document was not found or is not currently published.");
        }

        // Load lightweight TOC metadata only (never loading markdown bodies or vector(768) embeddings for slices 2..N).
        var toc = await _dbContext.CatalogSlices
            .AsNoTracking()
            .Where(s => s.CatalogDocumentId == doc.Id && !s.IsDeleted)
            .OrderBy(s => s.SliceOrder)
            .Select(s => new CatalogTocItemDto(s.SliceOrder, s.ChapterTitle, s.EstimatedReadMinutes))
            .ToListAsync(cancellationToken);

        CatalogFirstSlicePreviewDto? preview = null;
        if (toc.Any(item => item.SliceOrder == 1))
        {
            preview = await _dbContext.CatalogSlices
                .AsNoTracking()
                .Where(s => s.CatalogDocumentId == doc.Id && s.SliceOrder == 1 && !s.IsDeleted)
                .Select(s => new CatalogFirstSlicePreviewDto(
                    s.SliceOrder,
                    s.ChapterTitle,
                    s.OriginalTextMarkdown,
                    s.SummaryMarkdown,
                    s.KeyTakeaways,
                    s.EstimatedReadMinutes))
                .FirstOrDefaultAsync(cancellationToken);
        }

        Guid? existingBookId = null;
        if (request.UserId.HasValue)
        {
            existingBookId = await _dbContext.DocumentBooks
                .AsNoTracking()
                .Where(b => b.CreatedByUserId == request.UserId.Value
                    && b.SourceCatalogDocumentId == doc.Id
                    && !b.IsDeleted)
                .Select(b => (Guid?)b.Id)
                .FirstOrDefaultAsync(cancellationToken);
        }

        return new LearnerCatalogDetailDto(
            Id: doc.Id,
            Title: doc.Title,
            Description: doc.Description,
            CategoryId: doc.CategoryId,
            Category: doc.Category!.ToDescriptor(),
            Language: doc.Language,
            SourceType: doc.SourceType,
            AuthorOrSourceUrl: doc.AuthorOrSourceUrl,
            AttributionText: doc.AttributionText,
            TotalSlices: doc.TotalSlices,
            EstimatedReadMinutes: doc.EstimatedReadMinutes,
            PublishedAt: doc.PublishedAt,
            ExistingBookId: existingBookId,
            TableOfContents: toc,
            FirstSlicePreview: preview);
    }
}
