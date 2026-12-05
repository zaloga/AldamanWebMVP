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
using Aldaman.Services.Resources;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

namespace Aldaman.Services.Services;

public sealed class ContentGroupService : IContentGroupService
{
    private static readonly PlaceToShowEnum[] AllPlacementLocations = Enum
        .GetValues<PlaceToShowEnum>()
        .Where(v => v != PlaceToShowEnum.None)
        .ToArray();

    private static CancellationTokenSource _contentGroupCacheTokenSource = new();

    private AppDbContext Context { get; }
    private LocalizationSettings Localization { get; }
    private IMemoryCache Cache { get; }
    private MemoryCacheEntryOptions CacheOptions { get; }
    private IStringLocalizer<ValidationResources> Localizer { get; }
    private IUserContext UserContext { get; }

    public ContentGroupService(
        AppDbContext context,
        IOptions<LocalizationSettings> localizationOptions,
        IOptions<CacheSettings> cacheOptions,
        IMemoryCache cache,
        IStringLocalizer<ValidationResources> localizer,
        IUserContext userContext)
    {
        Context = context;
        Localization = localizationOptions.Value;
        Cache = cache;
        Localizer = localizer;
        UserContext = userContext;
        CacheOptions = new MemoryCacheEntryOptions()
            .SetAbsoluteExpiration(TimeSpan.FromHours(cacheOptions.Value.ContentExpirationHours))
            .AddExpirationToken(new CancellationChangeToken(_contentGroupCacheTokenSource.Token));
    }

    /// <summary>
    /// Instantly invalidates all content group related cached entries and navigation caches.
    /// </summary>
    internal static void InvalidateCache()
    {
        var oldSource = Interlocked.Exchange(ref _contentGroupCacheTokenSource, new CancellationTokenSource());
        oldSource.Cancel();
        oldSource.Dispose();
        NavigationService.InvalidateCache();
    }

    public async Task<PagedResultDto<ContentGroupListItemDto>> GetPagedContentGroupsAsync(
        PaginationQuery query,
        string? culture = null,
        bool filterDeleted = false,
        CancellationToken ct = default)
    {
        IQueryable<ContentGroupEntity> dbQuery = filterDeleted
            ? Context.ContentGroups.IgnoreQueryFilters().AsNoTracking().Where(p => p.IsDeleted)
            : Context.ContentGroups.IgnoreQueryFilters().AsNoTracking().Where(p => !p.IsDeleted);

        // Filtering
        if (!string.IsNullOrWhiteSpace(query.SearchTerm))
        {
            dbQuery = dbQuery.Where(p => p.Translations.Any(c => c.Slug.Contains(query.SearchTerm) || c.Title.Contains(query.SearchTerm)));
        }

        // Sorting
        IOrderedQueryable<ContentGroupEntity> orderedQuery = query.SortBy switch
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
                ? dbQuery.OrderByDescending(p => p.Placements.Count()).ThenByDescending(p => p.Placements.Min(pl => (int?)pl.PlaceToShow) ?? int.MaxValue)
                : dbQuery.OrderBy(p => p.Placements.Count()).ThenBy(p => p.Placements.Min(pl => (int?)pl.PlaceToShow) ?? int.MaxValue),
            SortByConstants.Contents => query.SortDescending
                ? dbQuery.OrderByDescending(p => p.Contents.Count())
                : dbQuery.OrderBy(p => p.Contents.Count()),
            SortByConstants.CreatedAt => query.SortDescending
                ? dbQuery.OrderByDescending(p => p.CreatedAtUtc)
                : dbQuery.OrderBy(p => p.CreatedAtUtc),
            SortByConstants.PublishedAt => query.SortDescending
                ? dbQuery.OrderByDescending(p => p.PublishedAtUtc)
                : dbQuery.OrderBy(p => p.PublishedAtUtc),
            SortByConstants.GroupOrder or SortByConstants.PageOrder => query.SortDescending
                ? dbQuery.OrderByDescending(p => p.Placements.Min(pl => (int?)pl.Order) ?? int.MaxValue)
                : dbQuery.OrderBy(p => p.Placements.Min(pl => (int?)pl.Order) ?? int.MaxValue),
            SortByConstants.DeletedAt => query.SortDescending
                ? dbQuery.OrderByDescending(p => p.DeletedAtUtc)
                : dbQuery.OrderBy(p => p.DeletedAtUtc),
            _ => filterDeleted
                ? dbQuery.OrderByDescending(p => p.DeletedAtUtc).ThenByDescending(p => p.CreatedAtUtc).ThenByDescending(p => p.UpdatedAtUtc)
                : (query.SortDescending
                    ? dbQuery.OrderByDescending(p => p.CreatedAtUtc).ThenByDescending(p => p.UpdatedAtUtc)
                    : dbQuery.OrderBy(p => p.CreatedAtUtc).ThenBy(p => p.UpdatedAtUtc))
        };

        // Secondary sort: minimum placement Order asc (if not already primary)
        if (query.SortBy != SortByConstants.GroupOrder && query.SortBy != SortByConstants.PageOrder && query.SortBy != SortByConstants.Status)
        {
            orderedQuery = orderedQuery.ThenBy(p => p.Placements.Min(pl => (int?)pl.Order) ?? int.MaxValue);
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

        int totalCount = await dbQuery.CountAsync(ct);
        List<ContentGroupListItemDto> items = await dbQuery
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(p => new
            {
                Group = p,
                Translation = p.Translations
                    .OrderByDescending(t => culture == null || t.CultureCode == culture)
                    .Select(t => new { t.Title, t.Slug })
                    .FirstOrDefault(),
                MaxTranslationUpdatedAtUtc = p.Translations.Max(t => (DateTime?)t.UpdatedAtUtc),
                Placements = p.Placements
                    .OrderBy(pl => pl.PlaceToShow)
                    .Select(pl => new ContentGroupPlacementDto
                    {
                        PlaceToShow = pl.PlaceToShow,
                        IsSelected = true,
                        Order = pl.Order
                    })
                    .ToList(),
                Contents = p.Contents
                    .OrderBy(c => c.Order)
                    .Select(c => new
                    {
                        c.ContentId,
                        c.Order,
                        c.Content.IsPublished,
                        c.Content.IsDeleted,
                        Translation = c.Content.Translations
                            .OrderByDescending(t => culture == null || t.CultureCode == culture)
                            .Select(t => new { t.Title, t.Slug })
                            .FirstOrDefault()
                    })
                    .ToList()
            })
            .Select(x => new ContentGroupListItemDto
            {
                Id = x.Group.Id,
                Title = x.Translation != null ? x.Translation.Title : string.Empty,
                Slug = x.Translation != null ? x.Translation.Slug : string.Empty,
                Placements = x.Placements,
                IsPublished = x.Group.IsPublished,
                PublishedAtUtc = x.Group.PublishedAtUtc,
                UpdatedAtUtc = x.Group.UpdatedAtUtc == null
                    ? x.MaxTranslationUpdatedAtUtc
                    : (x.MaxTranslationUpdatedAtUtc > x.Group.UpdatedAtUtc
                        ? x.MaxTranslationUpdatedAtUtc
                        : x.Group.UpdatedAtUtc),
                CreatedAtUtc = x.Group.CreatedAtUtc,
                DeletedAtUtc = x.Group.DeletedAtUtc,
                Contents = x.Contents.Select(c => new ContentGroupItemSelectionDto
                {
                    Id = c.ContentId,
                    Title = c.Translation != null ? c.Translation.Title : string.Empty,
                    Slug = c.Translation != null ? c.Translation.Slug : string.Empty,
                    Order = c.Order,
                    IsPublished = c.IsPublished,
                    IsDeleted = c.IsDeleted
                }).ToList()
            })
            .ToListAsync(ct);

        return new PagedResultDto<ContentGroupListItemDto>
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

    public async Task<ContentGroupEditDto?> GetContentGroupForEditAsync(Guid id, string? culture = null, CancellationToken ct = default)
    {
        var group = await Context.ContentGroups
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(p => p.Id == id)
            .Select(p => new
            {
                p.Id,
                p.IsPublished,
                p.PublishedAtUtc,
                p.IsDeleted,
                p.DeletedAtUtc,
                Placements = p.Placements.Select(pl => new ContentGroupPlacementDto
                {
                    PlaceToShow = pl.PlaceToShow,
                    IsSelected = true,
                    Order = pl.Order
                }).ToList(),
                Translations = p.Translations.Select(t => new
                {
                    t.CultureCode,
                    t.Title,
                    t.Slug
                }).ToList(),
                Contents = p.Contents
                    .OrderBy(c => c.Order)
                    .Select(c => new
                    {
                        c.ContentId,
                        c.Order,
                        c.Content.IsPublished,
                        c.Content.IsDeleted,
                        Translation = c.Content.Translations
                            .OrderByDescending(t => culture == null || t.CultureCode == culture)
                            .Select(t => new { t.Title, t.Slug })
                            .FirstOrDefault()
                    })
                    .ToList()
            })
            .FirstOrDefaultAsync(ct);

        if (group == null)
            return null;

        var dto = new ContentGroupEditDto
        {
            Id = group.Id,
            IsPublished = group.IsPublished,
            PublishedAtUtc = group.PublishedAtUtc,
            IsDeleted = group.IsDeleted,
            DeletedAtUtc = group.DeletedAtUtc,
            Placements = BuildPlacementsDtoList(group.Placements),
            Translations = Localization.SupportedCultures.Select(c =>
            {
                var translation = group.Translations.FirstOrDefault(t => t.CultureCode == c);
                return new ContentGroupTranslationDto
                {
                    CultureCode = c,
                    Title = translation?.Title ?? string.Empty,
                    Slug = translation?.Slug ?? string.Empty
                };
            }).ToList(),
            SelectedItems = group.Contents.Select(c => new ContentGroupItemSelectionDto
            {
                Id = c.ContentId,
                Title = c.Translation?.Title ?? string.Empty,
                Slug = c.Translation?.Slug ?? string.Empty,
                Order = c.Order,
                IsPublished = c.IsPublished,
                IsDeleted = c.IsDeleted
            })
            .ToList()
        };

        await PopulateAvailableOptionsAsync(dto, culture, ct);

        return dto;
    }

    public async Task<ContentGroupEditDto> GetContentGroupForCreateAsync(string? culture = null, CancellationToken ct = default)
    {
        var dto = new ContentGroupEditDto
        {
            Placements = BuildPlacementsDtoList(null),
            Translations = Localization.SupportedCultures.Select(c => new ContentGroupTranslationDto
            {
                CultureCode = c
            }).ToList()
        };

        await PopulateAvailableOptionsAsync(dto, culture, ct);

        return dto;
    }

    public async Task PopulateAvailableOptionsAsync(ContentGroupEditDto dto, string? culture = null, CancellationToken ct = default)
    {
        dto.Placements = BuildPlacementsDtoList(dto.Placements);

        dto.AvailableContents = await Context.Contents
            .AsNoTracking()
            .OrderByDescending(p => p.CreatedAtUtc)
            .Select(p => new
            {
                p.Id,
                p.IsPublished,
                p.IsDeleted,
                Translation = p.Translations
                    .OrderByDescending(t => culture == null || t.CultureCode == culture)
                    .Select(t => new { t.Title, t.Slug })
                    .FirstOrDefault()
            })
            .Select(x => new ContentGroupItemOptionDto
            {
                Id = x.Id,
                Title = x.Translation != null ? x.Translation.Title : string.Empty,
                Slug = x.Translation != null ? x.Translation.Slug : string.Empty,
                IsPublished = x.IsPublished,
                IsDeleted = x.IsDeleted
            })
            .ToListAsync(ct);
    }

    public async Task CreateContentGroupAsync(ContentGroupEditDto dto, CancellationToken ct = default)
    {
        List<ContentGroupPlacementDto> selectedPlacements = (dto.Placements ?? [])
            .Where(p => p.IsSelected && p.PlaceToShow != PlaceToShowEnum.None)
            .ToList();

        if (dto.IsPublished && selectedPlacements.Any(p => p.PlaceToShow == PlaceToShowEnum.HomePage))
        {
            bool hasOtherHomePageGroup = await Context.ContentGroupPlacements
                .AnyAsync(p => p.PlaceToShow == PlaceToShowEnum.HomePage && !p.ContentGroup.IsDeleted && p.ContentGroup.IsPublished, ct);

            if (hasOtherHomePageGroup)
            {
                throw new InvalidOperationException(Localizer[ValidationResources.OnlyOneContentGroupAllowedOnHomePage].Value);
            }
        }

        var group = new ContentGroupEntity
        {
            IsPublished = dto.IsPublished,
            PublishedAtUtc = dto.IsPublished ? (dto.PublishedAtUtc ?? DateTime.UtcNow) : null
        };

        foreach (ContentGroupPlacementDto placementDto in selectedPlacements)
        {
            group.Placements.Add(new ContentGroupPlacementEntity
            {
                ContentGroupId = group.Id,
                PlaceToShow = placementDto.PlaceToShow,
                Order = placementDto.Order
            });
        }

        foreach (var translationDto in dto.Translations)
        {
            if (string.IsNullOrWhiteSpace(translationDto.Title) && string.IsNullOrWhiteSpace(translationDto.Slug))
                continue;

            var translation = new ContentGroupTranslationEntity
            {
                ContentGroupId = group.Id,
                CultureCode = translationDto.CultureCode,
                Title = translationDto.Title ?? string.Empty,
                Slug = !string.IsNullOrWhiteSpace(translationDto.Slug)
                    ? translationDto.Slug
                    : (translationDto.Title ?? string.Empty).ToLower().Replace(" ", "-")
            };

            group.Translations.Add(translation);
        }

        if (dto.SelectedItems != null)
        {
            int itemIndex = 0;
            foreach (var item in dto.SelectedItems.Where(x => x.Id != Guid.Empty))
            {
                int resolvedOrder = item.Order != 0 ? item.Order : itemIndex;
                group.Contents.Add(new ContentGroupContentEntity
                {
                    ContentGroupId = group.Id,
                    ContentId = item.Id,
                    Order = resolvedOrder
                });
                itemIndex++;
            }
        }

        Context.ContentGroups.Add(group);
        await Context.SaveChangesAsync(ct);
        InvalidateCache();
    }

    public async Task UpdateContentGroupAsync(Guid id, ContentGroupEditDto dto, CancellationToken ct = default)
    {
        var group = await Context.ContentGroups
            .IgnoreQueryFilters()
            .Include(p => p.Placements)
            .Include(p => p.Translations)
            .Include(p => p.Contents)
            .AsSplitQuery()
            .FirstOrDefaultAsync(p => p.Id == id, ct);

        if (group == null)
        {
            throw new KeyNotFoundException($"Content group with ID {id} not found.");
        }

        List<ContentGroupPlacementDto> selectedPlacements = (dto.Placements ?? [])
            .Where(p => p.IsSelected && p.PlaceToShow != PlaceToShowEnum.None)
            .ToList();

        if (!group.IsDeleted && dto.IsPublished && selectedPlacements.Any(p => p.PlaceToShow == PlaceToShowEnum.HomePage))
        {
            bool hasOtherHomePageGroup = await Context.ContentGroupPlacements
                .AnyAsync(p => p.ContentGroupId != id && p.PlaceToShow == PlaceToShowEnum.HomePage && !p.ContentGroup.IsDeleted && p.ContentGroup.IsPublished, ct);

            if (hasOtherHomePageGroup)
            {
                throw new InvalidOperationException(Localizer[ValidationResources.OnlyOneContentGroupAllowedOnHomePage].Value);
            }
        }

        group.IsPublished = dto.IsPublished;
        if (dto.IsPublished && !group.PublishedAtUtc.HasValue)
        {
            group.PublishedAtUtc = dto.PublishedAtUtc ?? DateTime.UtcNow;
        }
        else if (dto.PublishedAtUtc.HasValue)
        {
            group.PublishedAtUtc = dto.PublishedAtUtc;
        }

        // Process Placements via DbSet
        HashSet<PlaceToShowEnum> selectedLocations = selectedPlacements.Select(p => p.PlaceToShow).ToHashSet();

        List<ContentGroupPlacementEntity> placementsToRemove = group.Placements
            .Where(p => !selectedLocations.Contains(p.PlaceToShow))
            .ToList();

        if (placementsToRemove.Count > 0)
        {
            Context.ContentGroupPlacements.RemoveRange(placementsToRemove);
        }

        foreach (ContentGroupPlacementDto placementDto in selectedPlacements)
        {
            ContentGroupPlacementEntity? existingPlacement = group.Placements
                .FirstOrDefault(p => p.PlaceToShow == placementDto.PlaceToShow);

            if (existingPlacement != null)
            {
                existingPlacement.Order = placementDto.Order;
            }
            else
            {
                Context.ContentGroupPlacements.Add(new ContentGroupPlacementEntity
                {
                    ContentGroupId = group.Id,
                    PlaceToShow = placementDto.PlaceToShow,
                    Order = placementDto.Order
                });
            }
        }

        // Process Translations
        var currentTranslations = group.Translations.ToDictionary(t => t.CultureCode);

        foreach (var translationDto in dto.Translations)
        {
            currentTranslations.TryGetValue(translationDto.CultureCode, out var existingTranslation);

            var title = translationDto.Title?.Trim() ?? string.Empty;
            var slug = translationDto.Slug?.Trim() ?? string.Empty;

            bool isEmpty = string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(slug);

            if (isEmpty)
            {
                if (existingTranslation != null)
                {
                    Context.ContentGroupTranslations.Remove(existingTranslation);
                }
                continue;
            }

            if (existingTranslation == null)
            {
                existingTranslation = new ContentGroupTranslationEntity
                {
                    CultureCode = translationDto.CultureCode,
                    ContentGroupId = group.Id
                };
                Context.ContentGroupTranslations.Add(existingTranslation);
            }

            existingTranslation.Title = title;
            existingTranslation.Slug = !string.IsNullOrWhiteSpace(slug) ? slug : StringHelpers.ToSlug(title);
        }

        // Process unified SelectedItems
        var selectedItems = (dto.SelectedItems ?? new List<ContentGroupItemSelectionDto>())
            .Where(x => x.Id != Guid.Empty)
            .ToList();

        var selectedIds = selectedItems.Select(x => x.Id).ToHashSet();

        // 1. Remove deleted items via DbSet
        var toRemove = group.Contents.Where(c => !selectedIds.Contains(c.ContentId)).ToList();
        if (toRemove.Count > 0)
        {
            Context.ContentGroupContents.RemoveRange(toRemove);
        }

        // 2. Add or update items
        foreach (var item in selectedItems)
        {
            var existing = group.Contents.FirstOrDefault(c => c.ContentId == item.Id);
            if (existing != null)
            {
                existing.Order = item.Order;
            }
            else
            {
                var newEntity = new ContentGroupContentEntity
                {
                    ContentGroupId = group.Id,
                    ContentId = item.Id,
                    Order = item.Order
                };
                Context.ContentGroupContents.Add(newEntity);
            }
        }

        await Context.SaveChangesAsync(ct);
        InvalidateCache();
    }

    public async Task SoftDeleteContentGroupAsync(Guid id, CancellationToken ct = default)
    {
        var group = await Context.ContentGroups.FindAsync([id], cancellationToken: ct);
        if (group != null)
        {
            group.IsDeleted = true;
            group.DeletedAtUtc = DateTime.UtcNow;
            await Context.SaveChangesAsync(ct);
            InvalidateCache();
        }
    }

    public async Task RestoreContentGroupAsync(Guid id, CancellationToken ct = default)
    {
        var group = await Context.ContentGroups
            .IgnoreQueryFilters()
            .Include(p => p.Placements)
            .FirstOrDefaultAsync(p => p.Id == id, ct);

        if (group != null)
        {
            if (group.IsPublished && group.Placements.Any(p => p.PlaceToShow == PlaceToShowEnum.HomePage))
            {
                bool hasOtherHomePageGroup = await Context.ContentGroupPlacements
                    .AnyAsync(p => p.ContentGroupId != id && p.PlaceToShow == PlaceToShowEnum.HomePage && !p.ContentGroup.IsDeleted && p.ContentGroup.IsPublished, ct);

                if (hasOtherHomePageGroup)
                {
                    throw new InvalidOperationException(Localizer[ValidationResources.OnlyOneContentGroupAllowedOnHomePage].Value);
                }
            }

            group.IsDeleted = false;
            group.DeletedAtUtc = null;
            group.DeletedByUserId = null;
            await Context.SaveChangesAsync(ct);
            InvalidateCache();
        }
    }

    public async Task HardDeleteContentGroupAsync(Guid id, CancellationToken ct = default)
    {
        bool exists = await Context.ContentGroups
            .IgnoreQueryFilters()
            .AnyAsync(p => p.Id == id, ct);

        if (!exists)
        {
            return;
        }

        await using IDbContextTransaction transaction = await Context.Database.BeginTransactionAsync(ct);

        await Context.ContentGroupPlacements
            .IgnoreQueryFilters()
            .Where(p => p.ContentGroupId == id)
            .ExecuteDeleteAsync(ct);

        await Context.ContentGroupTranslations
            .IgnoreQueryFilters()
            .Where(t => t.ContentGroupId == id)
            .ExecuteDeleteAsync(ct);

        await Context.ContentGroupContents
            .IgnoreQueryFilters()
            .Where(c => c.ContentGroupId == id)
            .ExecuteDeleteAsync(ct);

        await Context.ContentGroups
            .IgnoreQueryFilters()
            .Where(p => p.Id == id)
            .ExecuteDeleteAsync(ct);

        await transaction.CommitAsync(ct);

        InvalidateCache();
    }

    #region Public web part methods

    public async Task<ContentGroupDetailDto?> GetContentGroupBySlugCachedAsync(string slug, string culture, CancellationToken ct = default)
    {
        bool isAdmin = UserContext.IsAdminOrSuperAdmin;
        string cacheKey = $"ContentGroup:Detail:{slug.ToLowerInvariant()}:{culture}:{isAdmin}";

        if (!Cache.TryGetValue(cacheKey, out ContentGroupDetailDto? result))
        {
            IQueryable<ContentGroupTranslationEntity> groupQuery = isAdmin
                ? Context.ContentGroupTranslations.IgnoreQueryFilters()
                : Context.ContentGroupTranslations.Where(t => t.ContentGroup.IsPublished);

            var group = await groupQuery
                .AsNoTracking()
                .Where(t => t.Slug == slug && t.CultureCode == culture)
                .Select(t => new
                {
                    t.ContentGroup.Id,
                    t.ContentGroup.IsPublished,
                    t.Title,
                    t.Slug
                })
                .FirstOrDefaultAsync(ct);

            if (group == null)
            {
                result = null;
            }
            else
            {
                List<ContentGroupDetailItemDto> items = await LoadContentGroupItemsAsync(group.Id, culture, isAdmin, ct);

                result = new ContentGroupDetailDto
                {
                    Id = group.Id,
                    Title = group.Title,
                    Slug = group.Slug,
                    IsPublished = group.IsPublished,
                    Items = items
                };
            }

            Cache.Set(cacheKey, result, CacheOptions);
        }

        return result;
    }

    public async Task<Dictionary<string, string>> GetAlternativeSlugsCachedAsync(Guid id, CancellationToken ct = default)
    {
        bool isAdmin = UserContext.IsAdminOrSuperAdmin;
        string cacheKey = $"ContentGroup:AlternativeSlugs:{id}:{isAdmin}";

        if (!Cache.TryGetValue(cacheKey, out Dictionary<string, string>? result) || result == null)
        {
            IQueryable<ContentGroupTranslationEntity> query = isAdmin
                ? Context.ContentGroupTranslations.IgnoreQueryFilters()
                : Context.ContentGroupTranslations.Where(t => t.ContentGroup.IsPublished);

            result = await query
                .AsNoTracking()
                .Where(t => t.ContentGroupId == id)
                .Select(t => new { t.CultureCode, t.Slug })
                .ToDictionaryAsync(t => t.CultureCode, t => t.Slug, ct);

            Cache.Set(cacheKey, result, CacheOptions);
        }

        return result;
    }

    public async Task<ContentGroupDetailDto?> GetHomePageContentGroupCachedAsync(string culture, CancellationToken ct = default)
    {
        bool isAdmin = UserContext.IsAdminOrSuperAdmin;
        string cacheKey = $"ContentGroup:HomePage:{culture}:{isAdmin}";

        if (!Cache.TryGetValue(cacheKey, out ContentGroupDetailDto? result))
        {
            var group = await Context.ContentGroups
                .AsNoTracking()
                .Where(p => p.IsPublished && p.Placements.Any(pl => pl.PlaceToShow == PlaceToShowEnum.HomePage))
                .Select(p => new
                {
                    p.Id
                })
                .FirstOrDefaultAsync(ct);

            if (group == null)
            {
                result = null;
            }
            else
            {
                var translations = await Context.ContentGroupTranslations
                    .AsNoTracking()
                    .Where(t => t.ContentGroupId == group.Id)
                    .Select(t => new
                    {
                        t.CultureCode,
                        t.Title,
                        t.Slug
                    })
                    .ToListAsync(ct);

                string defaultCulture = Localization.DefaultCulture;
                var translation = translations.FirstOrDefault(t => string.Equals(t.CultureCode, culture, StringComparison.OrdinalIgnoreCase))
                    ?? translations.FirstOrDefault(t => string.Equals(t.CultureCode, defaultCulture, StringComparison.OrdinalIgnoreCase))
                    ?? translations.FirstOrDefault();

                if (translation == null)
                {
                    result = null;
                }
                else
                {
                    List<ContentGroupDetailItemDto> items = await LoadContentGroupItemsAsync(group.Id, culture, isAdmin, ct);

                    result = new ContentGroupDetailDto
                    {
                        Id = group.Id,
                        Title = translation.Title,
                        Slug = translation.Slug,
                        IsPublished = true,
                        Items = items
                    };
                }
            }

            Cache.Set(cacheKey, result, CacheOptions);
        }

        return result;
    }

    public async Task<IEnumerable<ContentGroupDetailDto>> GetSidebarContentGroupsCachedAsync(string culture, CancellationToken ct = default)
    {
        bool isAdmin = UserContext.IsAdminOrSuperAdmin;
        string cacheKey = $"ContentGroup:Sidebar:{culture}:{isAdmin}";

        if (!Cache.TryGetValue(cacheKey, out List<ContentGroupDetailDto>? result) || result == null)
        {
            var groups = await Context.ContentGroupPlacements
                .AsNoTracking()
                .Where(pl => pl.PlaceToShow == PlaceToShowEnum.Sidebar && !pl.ContentGroup.IsDeleted && pl.ContentGroup.IsPublished)
                .OrderBy(pl => pl.Order)
                .Select(pl => new
                {
                    Id = pl.ContentGroupId,
                    Translations = pl.ContentGroup.Translations.Select(t => new
                    {
                        t.CultureCode,
                        t.Title,
                        t.Slug
                    }).ToList()
                })
                .ToListAsync(ct);

            string defaultCulture = Localization.DefaultCulture;
            result = [];

            foreach (var group in groups)
            {
                var translation = group.Translations.FirstOrDefault(t => string.Equals(t.CultureCode, culture, StringComparison.OrdinalIgnoreCase))
                    ?? group.Translations.FirstOrDefault(t => string.Equals(t.CultureCode, defaultCulture, StringComparison.OrdinalIgnoreCase))
                    ?? group.Translations.FirstOrDefault();

                if (translation == null)
                {
                    continue;
                }

                List<ContentGroupDetailItemDto> items = await LoadContentGroupItemsAsync(group.Id, culture, isAdmin, ct);
                if (items.Count == 0)
                {
                    continue;
                }

                result.Add(new ContentGroupDetailDto
                {
                    Id = group.Id,
                    Title = translation.Title,
                    Slug = translation.Slug,
                    IsPublished = true,
                    Items = items
                });
            }

            Cache.Set(cacheKey, result, CacheOptions);
        }

        return result;
    }

    private async Task<List<ContentGroupDetailItemDto>> LoadContentGroupItemsAsync(
        Guid contentGroupId,
        string culture,
        bool isAdmin,
        CancellationToken ct)
    {
        IQueryable<ContentGroupContentEntity> contentQuery = isAdmin
            ? Context.ContentGroupContents.IgnoreQueryFilters()
            : Context.ContentGroupContents;

        var rawItems = await contentQuery
            .AsNoTracking()
            .Where(c => c.ContentGroupId == contentGroupId
                && (isAdmin || (!c.Content.IsDeleted && c.Content.IsPublished)))
            .OrderBy(c => c.Order)
            .Select(c => new
            {
                c.ContentId,
                c.Order,
                c.Content.ContentType,
                c.Content.PublishedAtUtc,
                c.Content.IsPublished,
                CoverImageRelativePath = c.Content.CoverMediaAsset != null ? c.Content.CoverMediaAsset.RelativePath : null
            })
            .ToListAsync(ct);

        if (rawItems.Count == 0)
        {
            return [];
        }

        List<Guid> contentIds = rawItems
            .Select(i => i.ContentId)
            .Distinct()
            .ToList();

        var translations = await Context.ContentTranslations
            .AsNoTracking()
            .Where(t => contentIds.Contains(t.ContentId))
            .Select(t => new
            {
                t.ContentId,
                t.CultureCode,
                t.Title,
                t.DisplayTitle,
                t.DisplayExpanded,
                t.Slug,
                t.Perex,
                t.BodyHtml
            })
            .ToListAsync(ct);

        string defaultCulture = Localization.DefaultCulture;
        var translationByContentId = translations
            .GroupBy(t => t.ContentId)
            .ToDictionary(
                g => g.Key,
                g => g.FirstOrDefault(t => string.Equals(t.CultureCode, culture, StringComparison.OrdinalIgnoreCase))
                    ?? g.FirstOrDefault(t => string.Equals(t.CultureCode, defaultCulture, StringComparison.OrdinalIgnoreCase))
                    ?? g.First());

        List<ContentGroupDetailItemDto> items = [];

        foreach (var item in rawItems)
        {
            if (!translationByContentId.TryGetValue(item.ContentId, out var translation))
            {
                continue;
            }

            items.Add(new ContentGroupDetailItemDto
            {
                Id = item.ContentId,
                Order = item.Order,
                Content = new ContentDetailDto
                {
                    Id = item.ContentId,
                    ContentType = item.ContentType,
                    Title = translation.Title,
                    DisplayTitle = translation.DisplayTitle,
                    DisplayExpanded = translation.DisplayExpanded,
                    Slug = translation.Slug,
                    Perex = translation.Perex,
                    BodyHtml = translation.BodyHtml,
                    CoverImageRelativePath = item.CoverImageRelativePath,
                    PublishedAtUtc = item.PublishedAtUtc,
                    IsPublished = item.IsPublished
                }
            });
        }

        return items;
    }

    public async Task<string?> GetRedirectSlugCachedAsync(string slug, string targetCulture, CancellationToken ct = default)
    {
        bool isAdmin = UserContext.IsAdminOrSuperAdmin;
        string cacheKey = $"ContentGroup:RedirectSlug:{slug.ToLowerInvariant()}:{targetCulture}:{isAdmin}";

        if (!Cache.TryGetValue(cacheKey, out string? result))
        {
            IQueryable<ContentGroupTranslationEntity> query = isAdmin
                ? Context.ContentGroupTranslations.IgnoreQueryFilters()
                : Context.ContentGroupTranslations.Where(t => !t.ContentGroup.IsDeleted && t.ContentGroup.IsPublished);

            result = await query
                .AsNoTracking()
                .Where(t => t.CultureCode == targetCulture && t.ContentGroup.Translations.Any(s => s.Slug == slug))
                .Select(t => t.Slug)
                .FirstOrDefaultAsync(ct);

            Cache.Set(cacheKey, result, CacheOptions);
        }

        return result;
    }

    #endregion

    private static List<ContentGroupPlacementDto> BuildPlacementsDtoList(IEnumerable<ContentGroupPlacementDto>? existingPlacements)
    {
        Dictionary<PlaceToShowEnum, ContentGroupPlacementDto> existingByLocation = existingPlacements != null
            ? existingPlacements
                .GroupBy(p => p.PlaceToShow)
                .ToDictionary(g => g.Key, g => g.First())
            : [];

        return AllPlacementLocations
            .Select(location => existingByLocation.TryGetValue(location, out ContentGroupPlacementDto? existing)
                ? new ContentGroupPlacementDto
                {
                    PlaceToShow = location,
                    IsSelected = existing.IsSelected,
                    Order = existing.Order
                }
                : new ContentGroupPlacementDto
                {
                    PlaceToShow = location,
                    IsSelected = false,
                    Order = 0
                })
            .ToList();
    }
}
