using Microsoft.EntityFrameworkCore;
using DeepPace.Application.Common;
using DeepPace.Application.Features.Admin.Categories.DTOs;
using DeepPace.Application.Interfaces;

namespace DeepPace.Application.Features.Admin.Categories;

public class GetCategoriesHandler : IUseCase<GetCategoriesRequest, IReadOnlyList<CategoryDescriptorDto>>
{
    public const string CacheKey = "all";
    public static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(5);

    private readonly IDeepPaceDbContext _dbContext;
    private readonly IHotPathCache? _cache;

    public GetCategoriesHandler(IDeepPaceDbContext dbContext, IHotPathCache? cache = null)
    {
        _dbContext = dbContext;
        _cache = cache;
    }

    public async Task<Result<IReadOnlyList<CategoryDescriptorDto>>> ExecuteAsync(
        GetCategoriesRequest request,
        CancellationToken cancellationToken = default)
    {
        if (_cache != null && _cache.TryGetValue<IReadOnlyList<CategoryDescriptorDto>>(CacheKey, out var cached, HotPathCacheGroups.CategoriesPublic) && cached != null)
        {
            return Result<IReadOnlyList<CategoryDescriptorDto>>.Success(cached);
        }

        var categories = await _dbContext.DocumentCategories
            .AsNoTracking()
            .Where(c => !c.IsDeleted)
            .OrderBy(c => c.SortOrder)
            .ThenBy(c => c.Slug)
            .Select(c => new CategoryDescriptorDto(
                c.Id,
                c.Slug,
                c.NameEn,
                c.NameVi,
                c.SortOrder,
                c.IsActive,
                c.ConcurrencyVersion))
            .ToListAsync(cancellationToken);

        _cache?.Set<IReadOnlyList<CategoryDescriptorDto>>(
            CacheKey,
            categories,
            CacheTtl,
            size: Math.Max(1, categories.Count),
            group: HotPathCacheGroups.CategoriesPublic);

        return Result<IReadOnlyList<CategoryDescriptorDto>>.Success(categories);
    }
}
