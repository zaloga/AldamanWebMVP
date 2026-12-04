using Aldaman.Persistence.Context;
using Aldaman.Persistence.Entities;
using Aldaman.Persistence.Enums;
using Aldaman.Persistence.Interfaces;
using Aldaman.Services.Configuration;
using Aldaman.Services.Constants;
using Aldaman.Services.Dtos.Content;
using Aldaman.Services.Dtos.ContentGroup;
using Aldaman.Services.Dtos.General;
using Aldaman.Services.Helpers;
using Aldaman.Services.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

namespace Aldaman.Services.Services;

public sealed class ContentService : IContentService
{
    private static CancellationTokenSource _contentCacheTokenSource = new();

    private AppDbContext Context { get; }
    private LocalizationSettings Localization { get; }
    private IMediaService MediaService { get; }
    private IMemoryCache Cache { get; }
    private MemoryCacheEntryOptions CacheOptions { get; }
    private IUserContext UserContext { get; }

    public ContentService(
        AppDbContext context,
        IOptions<LocalizationSettings> localizationOptions,
        IOptions<CacheSettings> cacheOptions,
        IMediaService mediaService,
        IMemoryCache cache,
        IUserContext userContext)
    {
        Context = context;
        Localization = localizationOptions.Value;
        MediaService = mediaService;
        Cache = cache;
        CacheOptions = new MemoryCacheEntryOptions()
            .SetAbsoluteExpiration(TimeSpan.FromHours(cacheOptions.Value.ContentExpirationHours))
            .AddExpirationToken(new CancellationChangeToken(_contentCacheTokenSource.Token));
        UserContext = userContext;
    }

    /// <summary>
    /// Instantly invalidates all content-related cached entries, content groups, and navigation.
    /// It swaps the shared <see cref="_contentCacheTokenSource"/> with a new instance and cancels the old one,
    /// triggering eviction for all cache entries associated with the cancellation change token.
    /// </summary>
    internal static void InvalidateCache()
    {
        var oldSource = Interlocked.Exchange(ref _contentCacheTokenSource, new CancellationTokenSource());
        oldSource.Cancel();
        oldSource.Dispose();
        ContentGroupService.InvalidateCache();
        NavigationService.InvalidateCache();
    }

    #region Admin web part methods

    public async Task<PagedResultDto<ContentListItemDto>> GetPagedContentsAdminAsync(
        PaginationQuery query,
        string? culture = null,
        bool filterDeleted = false,
        CancellationToken ct = default)
    {
        IQueryable<ContentEntity> dbQuery = filterDeleted
            ? Context.Contents.IgnoreQueryFilters().AsNoTracking().Where(p => p.IsDeleted)
            : Context.Contents.AsNoTracking();

        // Filtering
        if (!string.IsNullOrWhiteSpace(query.SearchTerm))
        {
            dbQuery = dbQuery.Where(p => p.Translations.Any(
                t => t.Title.Contains(query.SearchTerm)
                || (t.Perex != null && t.Perex.Contains(query.SearchTerm))
                || (t.PlainText != null && t.PlainText.Contains(query.SearchTerm))));
        }

        // Sorting
        IOrderedQueryable<ContentEntity> orderedQuery = query.SortBy switch
        {
            SortByConstants.Status => filterDeleted
                ? (query.SortDescending
                    ? dbQuery.OrderByDescending(p => p.DeletedAtUtc).ThenByDescending(p => p.CreatedAtUtc).ThenByDescending(p => p.UpdatedAtUtc)
                    : dbQuery.OrderBy(p => p.DeletedAtUtc).ThenBy(p => p.CreatedAtUtc).ThenBy(p => p.UpdatedAtUtc))
                : (query.SortDescending
                    ? dbQuery.OrderByDescending(p => p.PublishedAtUtc).ThenByDescending(p => p.CreatedAtUtc).ThenByDescending(p => p.UpdatedAtUtc)
                    : dbQuery.OrderBy(p => p.PublishedAtUtc).ThenBy(p => p.CreatedAtUtc).ThenBy(p => p.UpdatedAtUtc)),
            SortByConstants.Title => query.SortDescending
                ? dbQuery.OrderByDescending(p => p.Translations.Where(t => culture == null || t.CultureCode == culture).Select(t => t.Title).FirstOrDefault())
                : dbQuery.OrderBy(p => p.Translations.Where(t => culture == null || t.CultureCode == culture).Select(t => t.Title).FirstOrDefault()),
            SortByConstants.Locations => query.SortDescending
                ? dbQuery.OrderByDescending(p => p.PlaceToShow)
                : dbQuery.OrderBy(p => p.PlaceToShow),
            SortByConstants.DisplayMode => query.SortDescending
                ? dbQuery.OrderByDescending(p => p.ContentType)
                : dbQuery.OrderBy(p => p.ContentType),
            SortByConstants.CreatedAt => query.SortDescending
                ? dbQuery.OrderByDescending(p => p.CreatedAtUtc)
                : dbQuery.OrderBy(p => p.CreatedAtUtc),
            SortByConstants.PublishedAt => query.SortDescending
                ? dbQuery.OrderByDescending(p => p.PublishedAtUtc)
                : dbQuery.OrderBy(p => p.PublishedAtUtc),
            SortByConstants.PageOrder or nameof(ContentEntity.Order) => query.SortDescending
                ? dbQuery.OrderByDescending(p => p.Order)
                : dbQuery.OrderBy(p => p.Order),
            SortByConstants.GroupOrder => query.SortDescending
                ? dbQuery.OrderByDescending(p => p.ContentGroups.Select(cg => (int?)cg.ContentGroup.GroupOrder).FirstOrDefault() ?? int.MaxValue)
                : dbQuery.OrderBy(p => p.ContentGroups.Select(cg => (int?)cg.ContentGroup.GroupOrder).FirstOrDefault() ?? int.MaxValue),
            SortByConstants.DeletedAt => query.SortDescending
                ? dbQuery.OrderByDescending(p => p.DeletedAtUtc)
                : dbQuery.OrderBy(p => p.DeletedAtUtc),
            _ => filterDeleted
                ? dbQuery.OrderByDescending(p => p.DeletedAtUtc).ThenByDescending(p => p.CreatedAtUtc).ThenByDescending(p => p.UpdatedAtUtc)
                : (query.SortDescending
                    ? dbQuery.OrderByDescending(p => p.PublishedAtUtc).ThenByDescending(p => p.CreatedAtUtc).ThenByDescending(p => p.UpdatedAtUtc)
                    : dbQuery.OrderBy(p => p.PublishedAtUtc).ThenBy(p => p.CreatedAtUtc).ThenBy(p => p.UpdatedAtUtc))
        };

        // Secondary sort: GroupOrder asc (if not already primary)
        if (query.SortBy != SortByConstants.GroupOrder && query.SortBy != SortByConstants.Status)
        {
            orderedQuery = orderedQuery.ThenBy(p => p.ContentGroups.Select(cg => (int?)cg.ContentGroup.GroupOrder).FirstOrDefault() ?? int.MaxValue);
        }

        // Tertiary sort: PageOrder (Order) asc (if not already primary)
        if (query.SortBy != SortByConstants.PageOrder && query.SortBy != nameof(ContentEntity.Order) && query.SortBy != SortByConstants.Status)
        {
            orderedQuery = orderedQuery.ThenBy(p => p.Order);
        }

        // Date fallback desc
        if (filterDeleted)
        {
            if (query.SortBy != SortByConstants.DeletedAt && query.SortBy != SortByConstants.Status)
            {
                orderedQuery = orderedQuery.ThenByDescending(p => p.DeletedAtUtc);
            }
        }
        else
        {
            if (query.SortBy != SortByConstants.PublishedAt && query.SortBy != SortByConstants.Status)
            {
                orderedQuery = orderedQuery.ThenByDescending(p => p.PublishedAtUtc);
            }

            if (query.SortBy != SortByConstants.CreatedAt && query.SortBy != SortByConstants.Status)
            {
                orderedQuery = orderedQuery.ThenByDescending(p => p.CreatedAtUtc);
            }
        }

        // Deterministic tie-breaker
        orderedQuery = orderedQuery.ThenBy(p => p.Id);

        dbQuery = orderedQuery;

        var totalCount = await dbQuery.CountAsync(ct);
        List<ContentListItemDto> items = await dbQuery
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(p => new
            {
                Content = p,
                Translation = p.Translations
                    .OrderByDescending(t => culture == null || t.CultureCode == culture)
                    .Select(t => new { t.Title, t.Slug, t.Perex, t.DisplayExpanded })
                    .FirstOrDefault(),
                CoverImageRelativePath = p.CoverMediaAsset != null ? p.CoverMediaAsset.RelativePath : null,
                MaxTranslationUpdatedAtUtc = p.Translations.Max(t => (DateTime?)t.UpdatedAtUtc)
            })
            .Select(x => new ContentListItemDto
            {
                Id = x.Content.Id,
                ContentType = x.Content.ContentType,
                Title = x.Translation != null ? x.Translation.Title : string.Empty,
                Slug = x.Translation != null ? x.Translation.Slug : string.Empty,
                Perex = x.Translation != null ? x.Translation.Perex : null,
                DisplayExpanded = x.Translation != null && x.Translation.DisplayExpanded,
                PlaceToShow = x.Content.PlaceToShow,
                Order = x.Content.Order,
                IsPublished = x.Content.IsPublished,
                PublishedAtUtc = x.Content.PublishedAtUtc,
                CoverImageRelativePath = x.CoverImageRelativePath,
                UpdatedAtUtc = x.Content.UpdatedAtUtc == null
                    ? x.MaxTranslationUpdatedAtUtc
                    : (x.MaxTranslationUpdatedAtUtc > x.Content.UpdatedAtUtc
                        ? x.MaxTranslationUpdatedAtUtc
                        : x.Content.UpdatedAtUtc),
                CreatedAtUtc = x.Content.CreatedAtUtc,
                DeletedAtUtc = x.Content.DeletedAtUtc
            })
            .ToListAsync(ct);

        return new PagedResultDto<ContentListItemDto>
        {
            Items = items,
            TotalCount = totalCount,
            Page = query.Page,
            PageSize = query.PageSize,
            IsDeleted = filterDeleted,
            SortBy = query.SortBy,
            SortDescending = query.SortDescending
        };
    }

    public async Task<ContentEditDto?> GetContentForEditAsync(Guid id, string? culture = null, CancellationToken ct = default)
    {
        var entity = await Context.Contents
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(p => p.Id == id)
            .Select(p => new
            {
                p.Id,
                p.ContentType,
                p.PlaceToShow,
                p.Order,
                p.IsDeleted,
                p.DeletedAtUtc,
                p.CoverMediaAssetId,
                CoverImageRelativePath = p.CoverMediaAsset != null ? p.CoverMediaAsset.RelativePath : null,
                p.IsPublished,
                p.PublishedAtUtc,
                ContentGroupId = p.ContentGroups.Select(cg => (Guid?)cg.ContentGroupId).FirstOrDefault(),
                Translations = p.Translations.Select(t => new
                {
                    t.CultureCode,
                    t.Title,
                    t.DisplayTitle,
                    t.Slug,
                    t.Perex,
                    t.BodyHtml,
                    t.BodyDeltaJson,
                    t.PlainText,
                    t.DisplayExpanded
                }).ToList()
            })
            .FirstOrDefaultAsync(ct);

        if (entity == null) return null;

        var dto = new ContentEditDto
        {
            Id = entity.Id,
            ContentType = entity.ContentType,
            PlaceToShow = entity.PlaceToShow,
            Order = entity.Order,
            IsDeleted = entity.IsDeleted,
            DeletedAtUtc = entity.DeletedAtUtc,
            CoverMediaAssetId = entity.CoverMediaAssetId,
            CoverImageRelativePath = entity.CoverImageRelativePath,
            IsPublished = entity.IsPublished,
            PublishedAtUtc = entity.PublishedAtUtc,
            ContentGroupId = entity.ContentGroupId,
            Translations = Localization.SupportedCultures.Select(c =>
            {
                var translation = entity.Translations.FirstOrDefault(t => t.CultureCode == c);
                return new ContentTranslationDto
                {
                    CultureCode = c,
                    Title = translation?.Title ?? string.Empty,
                    DisplayTitle = translation?.DisplayTitle ?? true,
                    Slug = translation?.Slug ?? string.Empty,
                    Perex = translation?.Perex,
                    BodyHtml = translation?.BodyHtml,
                    BodyDeltaJson = translation?.BodyDeltaJson,
                    PlainText = translation?.PlainText,
                    DisplayExpanded = translation?.DisplayExpanded ?? false
                };
            }).ToList()
        };

        await PopulateAvailableOptionsAsync(dto, culture, ct);
        return dto;
    }

    public ContentEditDto GetContentForCreate()
    {
        return new ContentEditDto
        {
            Translations = Localization.SupportedCultures.Select(c => new ContentTranslationDto
            {
                CultureCode = c,
                DisplayTitle = true
            }).ToList()
        };
    }

    public async Task<ContentEditDto> GetContentForCreateAsync(Guid? contentGroupId = null, string? culture = null, CancellationToken ct = default)
    {
        var dto = new ContentEditDto
        {
            ContentGroupId = contentGroupId,
            Translations = Localization.SupportedCultures.Select(c => new ContentTranslationDto
            {
                CultureCode = c,
                DisplayTitle = true
            }).ToList()
        };

        await PopulateAvailableOptionsAsync(dto, culture, ct);
        return dto;
    }

    public async Task PopulateAvailableOptionsAsync(ContentEditDto dto, string? culture = null, CancellationToken ct = default)
    {
        dto.AvailableContentGroups = await Context.ContentGroups
            .AsNoTracking()
            .OrderBy(g => g.GroupOrder)
            .Select(g => new
            {
                g.Id,
                Translation = g.Translations
                    .OrderByDescending(t => culture == null || t.CultureCode == culture)
                    .Select(t => new { t.Title, t.Slug })
                    .FirstOrDefault()
            })
            .Select(x => new ContentGroupItemOptionDto
            {
                Id = x.Id,
                Title = x.Translation != null ? x.Translation.Title : string.Empty,
                Slug = x.Translation != null ? x.Translation.Slug : string.Empty
            })
            .ToListAsync(ct);
    }

    public async Task CreateContentAsync(ContentEditDto dto, CancellationToken ct = default)
    {
        var entity = new ContentEntity
        {
            ContentType = dto.ContentType,
            PlaceToShow = dto.PlaceToShow,
            Order = dto.Order,
            CoverMediaAssetId = dto.CoverMediaAssetId,
            IsPublished = dto.IsPublished,
            PublishedAtUtc = dto.IsPublished ? (dto.PublishedAtUtc ?? DateTime.UtcNow) : null,
        };

        foreach (var translationDto in dto.Translations)
        {
            if (string.IsNullOrWhiteSpace(translationDto.Title) && string.IsNullOrWhiteSpace(translationDto.Slug))
                continue;

            var title = translationDto.Title?.Trim() ?? string.Empty;
            var slug = !string.IsNullOrWhiteSpace(translationDto.Slug)
                ? StringHelpers.ToSlug(translationDto.Slug)
                : StringHelpers.ToSlug(title);

            var translation = new ContentTranslationEntity
            {
                CultureCode = translationDto.CultureCode,
                Title = title,
                DisplayTitle = translationDto.DisplayTitle,
                Slug = slug,
                Perex = translationDto.Perex,
                BodyHtml = translationDto.BodyHtml,
                BodyDeltaJson = translationDto.BodyDeltaJson,
                PlainText = StringHelpers.StripHtml(translationDto.BodyHtml, ContentTranslationEntity.PlainTextMaxLength),
                DisplayExpanded = translationDto.DisplayExpanded
            };

            entity.Translations.Add(translation);
        }

        Context.Contents.Add(entity);

        if (dto.ContentGroupId.HasValue && dto.ContentGroupId.Value != Guid.Empty)
        {
            var maxOrder = await Context.ContentGroupContents
                .Where(c => c.ContentGroupId == dto.ContentGroupId.Value)
                .Select(c => (int?)c.Order)
                .MaxAsync(ct) ?? -1;

            var groupContent = new ContentGroupContentEntity
            {
                ContentGroupId = dto.ContentGroupId.Value,
                ContentId = entity.Id,
                Order = maxOrder + 1
            };
            Context.ContentGroupContents.Add(groupContent);
        }

        await Context.SaveChangesAsync(ct);
        InvalidateCache();
        ContentGroupService.InvalidateCache();
    }

    public async Task UpdateContentAsync(Guid id, ContentEditDto dto, CancellationToken ct = default)
    {
        ContentEntity? entity = await Context.Contents
            .IgnoreQueryFilters()
            .Include(p => p.Translations)
            .Include(p => p.ContentGroups)
            .AsSplitQuery()
            .FirstOrDefaultAsync(p => p.Id == id, ct);

        if (entity == null)
        {
            throw new KeyNotFoundException($"Content with ID {id} not found.");
        }

        // 1. Capture old state for media cleanup
        var oldMediaPaths = entity.Translations.ToDictionary(t => t.CultureCode, t => StringHelpers.ExtractMediaPaths(t.BodyHtml));
        var mediaToDelete = new HashSet<string>();

        // 2. Update core properties
        entity.ContentType = dto.ContentType;
        entity.PlaceToShow = dto.PlaceToShow;
        entity.Order = dto.Order;
        entity.IsPublished = dto.IsPublished;

        if (dto.RemoveCoverImage)
        {
            entity.CoverMediaAssetId = null;
        }
        else if (dto.CoverMediaAssetId.HasValue)
        {
            entity.CoverMediaAssetId = dto.CoverMediaAssetId;
        }

        if (dto.IsPublished && !entity.PublishedAtUtc.HasValue)
        {
            entity.PublishedAtUtc = dto.PublishedAtUtc ?? DateTime.UtcNow;
        }
        else if (dto.PublishedAtUtc.HasValue)
        {
            entity.PublishedAtUtc = dto.PublishedAtUtc;
        }

        // 3. Process translations following EF Core rules (DbSet Add/Remove, no direct collection mutation)
        var validCultureCodes = dto.Translations
            .Where(t => !string.IsNullOrWhiteSpace(t.Title) || !string.IsNullOrWhiteSpace(t.Slug) || !string.IsNullOrWhiteSpace(t.BodyHtml))
            .Select(t => t.CultureCode)
            .ToHashSet();

        var toRemove = entity.Translations.Where(t => !validCultureCodes.Contains(t.CultureCode)).ToList();
        if (toRemove.Count > 0)
        {
            foreach (var removedTrans in toRemove)
            {
                if (oldMediaPaths.TryGetValue(removedTrans.CultureCode, out var paths))
                {
                    foreach (var path in paths) mediaToDelete.Add(path);
                }
            }
            Context.ContentTranslations.RemoveRange(toRemove);
        }

        foreach (var translationDto in dto.Translations)
        {
            var title = translationDto.Title?.Trim() ?? string.Empty;
            var slug = translationDto.Slug?.Trim() ?? string.Empty;
            var bodyHtml = translationDto.BodyHtml;

            bool isEmpty = string.IsNullOrWhiteSpace(title) &&
                           string.IsNullOrWhiteSpace(slug) &&
                           string.IsNullOrWhiteSpace(bodyHtml);

            var existingTranslation = entity.Translations.FirstOrDefault(t => t.CultureCode == translationDto.CultureCode);

            if (isEmpty)
            {
                continue;
            }

            string finalSlug = !string.IsNullOrWhiteSpace(slug) ? StringHelpers.ToSlug(slug) : StringHelpers.ToSlug(title);
            string? plainText = StringHelpers.StripHtml(bodyHtml, ContentTranslationEntity.PlainTextMaxLength);

            if (existingTranslation != null)
            {
                // Check removed media in existing translation
                if (oldMediaPaths.TryGetValue(translationDto.CultureCode, out var oldPaths))
                {
                    var newPaths = StringHelpers.ExtractMediaPaths(bodyHtml).ToHashSet();
                    foreach (var oldPath in oldPaths)
                    {
                        if (!newPaths.Contains(oldPath))
                        {
                            mediaToDelete.Add(oldPath);
                        }
                    }
                }

                existingTranslation.Title = title;
                existingTranslation.DisplayTitle = translationDto.DisplayTitle;
                existingTranslation.Slug = finalSlug;
                existingTranslation.Perex = translationDto.Perex;
                existingTranslation.BodyHtml = bodyHtml;
                existingTranslation.BodyDeltaJson = translationDto.BodyDeltaJson;
                existingTranslation.PlainText = plainText;
                existingTranslation.DisplayExpanded = translationDto.DisplayExpanded;
            }
            else
            {
                var newTrans = new ContentTranslationEntity
                {
                    ContentId = entity.Id,
                    CultureCode = translationDto.CultureCode,
                    Title = title,
                    DisplayTitle = translationDto.DisplayTitle,
                    Slug = finalSlug,
                    Perex = translationDto.Perex,
                    BodyHtml = bodyHtml,
                    BodyDeltaJson = translationDto.BodyDeltaJson,
                    PlainText = plainText,
                    DisplayExpanded = translationDto.DisplayExpanded
                };
                Context.ContentTranslations.Add(newTrans);
            }
        }

        // 4. Update ContentGroup association
        var currentGroup = entity.ContentGroups.FirstOrDefault();
        if (dto.ContentGroupId.HasValue && dto.ContentGroupId.Value != Guid.Empty)
        {
            if (currentGroup == null)
            {
                var maxOrder = await Context.ContentGroupContents
                    .Where(c => c.ContentGroupId == dto.ContentGroupId.Value)
                    .Select(c => (int?)c.Order)
                    .MaxAsync(ct) ?? -1;

                Context.ContentGroupContents.Add(new ContentGroupContentEntity
                {
                    ContentGroupId = dto.ContentGroupId.Value,
                    ContentId = entity.Id,
                    Order = maxOrder + 1
                });
            }
            else if (currentGroup.ContentGroupId != dto.ContentGroupId.Value)
            {
                Context.ContentGroupContents.Remove(currentGroup);
                var maxOrder = await Context.ContentGroupContents
                    .Where(c => c.ContentGroupId == dto.ContentGroupId.Value)
                    .Select(c => (int?)c.Order)
                    .MaxAsync(ct) ?? -1;

                Context.ContentGroupContents.Add(new ContentGroupContentEntity
                {
                    ContentGroupId = dto.ContentGroupId.Value,
                    ContentId = entity.Id,
                    Order = maxOrder + 1
                });
            }
        }
        else if (currentGroup != null)
        {
            Context.ContentGroupContents.Remove(currentGroup);
        }

        await Context.SaveChangesAsync(ct);
        InvalidateCache();
        ContentGroupService.InvalidateCache();

        // 5. Cleanup orphaned media files
        if (mediaToDelete.Any())
        {
            await MediaService.DeleteMediaAsync(mediaToDelete.ToList(), ct);
        }
    }

    public async Task SoftDeleteContentAsync(Guid id, CancellationToken ct = default)
    {
        var entity = await Context.Contents.FindAsync([id], cancellationToken: ct);
        if (entity != null)
        {
            entity.IsDeleted = true;
            entity.DeletedAtUtc = DateTime.UtcNow;
            await Context.SaveChangesAsync(ct);
            InvalidateCache();
        }
    }

    public async Task RestoreContentAsync(Guid id, CancellationToken ct = default)
    {
        var entity = await Context.Contents.IgnoreQueryFilters().FirstOrDefaultAsync(p => p.Id == id, ct);
        if (entity != null)
        {
            entity.IsDeleted = false;
            entity.DeletedAtUtc = null;
            entity.DeletedByUserId = null;
            await Context.SaveChangesAsync(ct);
            InvalidateCache();
        }
    }

    public async Task HardDeleteContentAsync(Guid id, CancellationToken ct = default)
    {
        bool exists = await Context.Contents
            .IgnoreQueryFilters()
            .AnyAsync(p => p.Id == id, ct);

        if (!exists)
        {
            return;
        }

        // Capture RTE media paths across translations before deleting
        List<string?> translationBodies = await Context.ContentTranslations
            .IgnoreQueryFilters()
            .Where(t => t.ContentId == id && t.BodyHtml != null)
            .Select(t => t.BodyHtml)
            .ToListAsync(ct);

        List<string> rteMediaPaths = translationBodies
            .SelectMany(body => StringHelpers.ExtractMediaPaths(body))
            .ToList();

        await using IDbContextTransaction transaction = await Context.Database.BeginTransactionAsync(ct);

        await Context.ContentTranslations
            .IgnoreQueryFilters()
            .Where(t => t.ContentId == id)
            .ExecuteDeleteAsync(ct);

        await Context.ContentGroupContents
            .IgnoreQueryFilters()
            .Where(c => c.ContentId == id)
            .ExecuteDeleteAsync(ct);

        await Context.Contents
            .IgnoreQueryFilters()
            .Where(p => p.Id == id)
            .ExecuteDeleteAsync(ct);

        await transaction.CommitAsync(ct);

        InvalidateCache();

        if (rteMediaPaths.Count > 0)
        {
            await MediaService.DeleteMediaAsync(rteMediaPaths, ct);
        }
    }

    #endregion

    #region Public web part methods

    public async Task<PagedResultDto<ContentListItemDto>> GetPagedContentsCachedAsync(
        int page,
        int pageSize,
        string culture,
        CancellationToken ct = default)
    {
        string cacheKey = $"Content:Paged:{page}:{pageSize}:{culture}";

        if (!Cache.TryGetValue(cacheKey, out PagedResultDto<ContentListItemDto>? result) || result == null)
        {
            IQueryable<ContentEntity> dbQuery = Context.Contents
                .AsNoTracking()
                .Where(p => p.IsPublished && p.Translations.Any(t => t.CultureCode == culture))
                .OrderByDescending(p => p.PublishedAtUtc);

            int totalCount = await dbQuery.CountAsync(ct);
            List<ContentListItemDto> items = await dbQuery
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(p => new
                {
                    Content = p,
                    Translation = p.Translations
                        .Where(t => t.CultureCode == culture)
                        .Select(t => new { t.Title, t.Slug, t.Perex, t.DisplayExpanded, t.BodyHtml })
                        .First(),
                    CoverImageRelativePath = p.CoverMediaAsset != null ? p.CoverMediaAsset.RelativePath : null
                })
                .Select(x => new ContentListItemDto
                {
                    Id = x.Content.Id,
                    ContentType = x.Content.ContentType,
                    Title = x.Translation.Title,
                    Slug = x.Translation.Slug,
                    Perex = x.Translation.Perex,
                    DisplayExpanded = x.Translation.DisplayExpanded,
                    BodyHtml = x.Translation.DisplayExpanded ? x.Translation.BodyHtml : null,
                    PublishedAtUtc = x.Content.PublishedAtUtc,
                    IsPublished = x.Content.IsPublished,
                    CoverImageRelativePath = x.CoverImageRelativePath,
                    PlaceToShow = x.Content.PlaceToShow,
                    Order = x.Content.Order,
                    CreatedAtUtc = x.Content.CreatedAtUtc
                })
                .ToListAsync(ct);

            result = new PagedResultDto<ContentListItemDto>
            {
                Items = items,
                TotalCount = totalCount,
                Page = page,
                PageSize = pageSize
            };

            Cache.Set(cacheKey, result, CacheOptions);
        }

        return result;
    }

    public async Task<ContentDetailDto?> GetContentBySlugCachedAsync(string slug, string culture, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(slug) || string.IsNullOrWhiteSpace(culture))
        {
            return null;
        }

        bool isAdmin = UserContext.IsAdminOrSuperAdmin;
        string cacheKey = $"Content:Slug:{culture}:{slug.ToLowerInvariant()}:{isAdmin}";

        if (!Cache.TryGetValue(cacheKey, out ContentDetailDto? result))
        {
            IQueryable<ContentEntity> query = isAdmin
                ? Context.Contents.IgnoreQueryFilters()
                : Context.Contents.Where(p => p.IsPublished);

            result = await query
                .AsNoTracking()
                .Where(p => p.Translations.Any(t => t.Slug == slug && t.CultureCode == culture))
                .Select(p => new
                {
                    Content = p,
                    Translation = p.Translations
                        .Where(t => t.CultureCode == culture && t.Slug == slug)
                        .Select(t => new { t.Title, t.DisplayTitle, t.DisplayExpanded, t.Slug, t.Perex, t.BodyHtml })
                        .First(),
                    CoverImageRelativePath = p.CoverMediaAsset != null ? p.CoverMediaAsset.RelativePath : null,
                    AuthorName = p.CreatedByUser != null ? p.CreatedByUser.DisplayName : null
                })
                .Select(x => new ContentDetailDto
                {
                    Id = x.Content.Id,
                    ContentType = x.Content.ContentType,
                    Title = x.Translation.Title,
                    DisplayTitle = x.Translation.DisplayTitle,
                    DisplayExpanded = x.Translation.DisplayExpanded,
                    Slug = x.Translation.Slug,
                    Perex = x.Translation.Perex,
                    BodyHtml = x.Translation.BodyHtml,
                    CoverImageRelativePath = x.CoverImageRelativePath,
                    PublishedAtUtc = x.Content.PublishedAtUtc,
                    IsPublished = x.Content.IsPublished,
                    PlaceToShow = x.Content.PlaceToShow,
                    Order = x.Content.Order,
                    AuthorName = x.AuthorName
                })
                .FirstOrDefaultAsync(ct);

            Cache.Set(cacheKey, result, CacheOptions);
        }

        return result;
    }

    public async Task<IEnumerable<ContentDetailDto>> GetHomePageCachedAsync(string culture, CancellationToken ct = default)
    {
        string cacheKey = $"Content:Home:{culture}";

        if (!Cache.TryGetValue(cacheKey, out IEnumerable<ContentDetailDto>? result) || result == null)
        {
            result = await Context.Contents
                .AsNoTracking()
                .Where(p => p.PlaceToShow.HasFlag(PlaceToShowEnum.HomePage))
                .Where(p => p.Translations.Any(t => t.CultureCode == culture))
                .OrderBy(p => p.Order)
                .Select(p => new
                {
                    Content = p,
                    Translation = p.Translations
                        .Where(t => t.CultureCode == culture)
                        .Select(t => new { t.Title, t.DisplayTitle, t.DisplayExpanded, t.Slug, t.Perex, t.BodyHtml })
                        .First(),
                    CoverImageRelativePath = p.CoverMediaAsset != null ? p.CoverMediaAsset.RelativePath : null
                })
                .Select(x => new ContentDetailDto
                {
                    Id = x.Content.Id,
                    ContentType = x.Content.ContentType,
                    Title = x.Translation.Title,
                    DisplayTitle = x.Translation.DisplayTitle,
                    DisplayExpanded = x.Translation.DisplayExpanded,
                    Slug = x.Translation.Slug,
                    Perex = x.Translation.Perex,
                    BodyHtml = x.Translation.BodyHtml,
                    CoverImageRelativePath = x.CoverImageRelativePath,
                    PublishedAtUtc = x.Content.PublishedAtUtc,
                    IsPublished = x.Content.IsPublished,
                    PlaceToShow = x.Content.PlaceToShow,
                    Order = x.Content.Order
                })
                .ToListAsync(ct);

            Cache.Set(cacheKey, result, CacheOptions);
        }

        return result;
    }

    public async Task<IEnumerable<ContentDetailDto>> GetSidebarBannersCachedAsync(string culture, CancellationToken ct = default)
    {
        string cacheKey = $"Content:Sidebar:{culture}";

        if (!Cache.TryGetValue(cacheKey, out IEnumerable<ContentDetailDto>? result) || result == null)
        {
            result = await Context.Contents
                .AsNoTracking()
                .Where(p => p.PlaceToShow.HasFlag(PlaceToShowEnum.Sidebar) && p.IsPublished)
                .Where(p => p.Translations.Any(t => t.CultureCode == culture))
                .OrderBy(p => p.Order)
                .Select(p => new
                {
                    Content = p,
                    Translation = p.Translations
                        .Where(t => t.CultureCode == culture)
                        .Select(t => new { t.Title, t.DisplayTitle, t.DisplayExpanded, t.Slug, t.Perex, t.BodyHtml })
                        .First(),
                    CoverImageRelativePath = p.CoverMediaAsset != null ? p.CoverMediaAsset.RelativePath : null
                })
                .Select(x => new ContentDetailDto
                {
                    Id = x.Content.Id,
                    ContentType = x.Content.ContentType,
                    Title = x.Translation.Title,
                    DisplayTitle = x.Translation.DisplayTitle,
                    DisplayExpanded = x.Translation.DisplayExpanded,
                    Slug = x.Translation.Slug,
                    Perex = x.Translation.Perex,
                    BodyHtml = x.Translation.BodyHtml,
                    CoverImageRelativePath = x.CoverImageRelativePath,
                    PublishedAtUtc = x.Content.PublishedAtUtc,
                    IsPublished = x.Content.IsPublished,
                    PlaceToShow = x.Content.PlaceToShow,
                    Order = x.Content.Order
                })
                .ToListAsync(ct);

            Cache.Set(cacheKey, result, CacheOptions);
        }

        return result;
    }

    public async Task<Dictionary<string, string>> GetAlternativeSlugsCachedAsync(Guid id, CancellationToken ct = default)
    {
        string cacheKey = $"Content:AlternativeSlugs:{id}";

        if (!Cache.TryGetValue(cacheKey, out Dictionary<string, string>? result) || result == null)
        {
            result = await Context.ContentTranslations
                .AsNoTracking()
                .Where(t => t.ContentId == id && !string.IsNullOrEmpty(t.Slug))
                .Select(t => new { t.CultureCode, t.Slug })
                .ToDictionaryAsync(t => t.CultureCode, t => t.Slug, ct);

            Cache.Set(cacheKey, result, CacheOptions);
        }

        return result;
    }

    public async Task<(ContentNavigationDto? Previous, ContentNavigationDto? Next)> GetContentNavigationCachedAsync(
        Guid currentContentId,
        string culture,
        CancellationToken ct = default)
    {
        string cacheKey = $"Content:Navigation:{currentContentId}:{culture}";

        if (!Cache.TryGetValue(cacheKey, out (ContentNavigationDto? Previous, ContentNavigationDto? Next) result))
        {
            DateTime? publishedAt = await Context.Contents
                .AsNoTracking()
                .Where(p => p.Id == currentContentId)
                .Select(p => p.PublishedAtUtc)
                .FirstOrDefaultAsync(ct);

            if (!publishedAt.HasValue)
            {
                result = (null, null);
            }
            else
            {
                // Previous content (older)
                ContentNavigationDto? previousDto = await Context.Contents
                    .AsNoTracking()
                    .Where(p => p.IsPublished && p.PublishedAtUtc < publishedAt.Value && p.Translations.Any(t => t.CultureCode == culture))
                    .OrderByDescending(p => p.PublishedAtUtc)
                    .Select(p => p.Translations
                        .Where(t => t.CultureCode == culture)
                        .Select(t => new ContentNavigationDto
                        {
                            Title = t.Title,
                            Slug = t.Slug
                        })
                        .First())
                    .FirstOrDefaultAsync(ct);

                // Next content (newer)
                ContentNavigationDto? nextDto = await Context.Contents
                    .AsNoTracking()
                    .Where(p => p.IsPublished && p.PublishedAtUtc > publishedAt.Value && p.Translations.Any(t => t.CultureCode == culture))
                    .OrderBy(p => p.PublishedAtUtc)
                    .Select(p => p.Translations
                        .Where(t => t.CultureCode == culture)
                        .Select(t => new ContentNavigationDto
                        {
                            Title = t.Title,
                            Slug = t.Slug
                        })
                        .First())
                    .FirstOrDefaultAsync(ct);

                result = (previousDto, nextDto);
            }

            Cache.Set(cacheKey, result, CacheOptions);
        }

        return result;
    }

    public async Task<string?> GetRedirectSlugCachedAsync(string slug, string targetCulture, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(slug) || string.IsNullOrWhiteSpace(targetCulture))
        {
            return null;
        }

        string cacheKey = $"Content:RedirectSlug:{slug.ToLowerInvariant()}:{targetCulture}";

        if (!Cache.TryGetValue(cacheKey, out string? result))
        {
            result = await Context.ContentTranslations
                .AsNoTracking()
                .Where(t => t.CultureCode == targetCulture && t.Content.IsPublished && !t.Content.IsDeleted && t.Content.Translations.Any(s => s.Slug == slug))
                .Select(t => t.Slug)
                .FirstOrDefaultAsync(ct);

            Cache.Set(cacheKey, result, CacheOptions);
        }

        return result;
    }

    #endregion
}
