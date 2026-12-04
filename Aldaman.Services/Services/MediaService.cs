using System.Linq.Expressions;
using Aldaman.Persistence.Context;
using Aldaman.Persistence.Entities;
using Aldaman.Persistence.Enums;
using Aldaman.Services.Constants;
using Aldaman.Services.Dtos.General;
using Aldaman.Services.Dtos.Media;
using Aldaman.Services.Interfaces;
using Aldaman.Services.Services.Images;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Aldaman.Services.Services;

public sealed class MediaService : IMediaService
{
    private AppDbContext Context { get; }
    private IFileStorageService StorageService { get; }
    private IImageProcessingService ImageProcessingService { get; }
    private IServiceProvider ServiceProvider { get; }
    private ILogger<MediaService> Logger { get; }

    public MediaService(
        AppDbContext context,
        IFileStorageService storageService,
        IImageProcessingService imageProcessingService,
        IServiceProvider serviceProvider,
        ILogger<MediaService> logger)
    {
        Context = context;
        StorageService = storageService;
        ImageProcessingService = imageProcessingService;
        ServiceProvider = serviceProvider;
        Logger = logger;
    }

    public async Task<PagedResultDto<MediaAssetDto>> ListAssetsAsync(PaginationQuery query, bool filterDeleted = false, bool onlyImages = false, CancellationToken ct = default)
    {
        IQueryable<MediaAssetEntity> dbQuery = filterDeleted
            ? Context.MediaAssets.IgnoreQueryFilters().AsNoTracking().Where(p => p.IsDeleted)
            : Context.MediaAssets.AsNoTracking();

        if (onlyImages)
        {
            dbQuery = dbQuery.Where(p => p.IsImage);
        }

        // Filtering
        if (!string.IsNullOrWhiteSpace(query.SearchTerm))
        {
            dbQuery = dbQuery.Where(p => p.OriginalFileName.Contains(query.SearchTerm) || (p.AltTextDefault != null && p.AltTextDefault.Contains(query.SearchTerm)) || (p.TitleDefault != null && p.TitleDefault.Contains(query.SearchTerm)));
        }

        // Sorting
        IOrderedQueryable<MediaAssetEntity> orderedQuery = query.SortBy switch
        {
            SortByConstants.Status => filterDeleted
                ? (query.SortDescending
                    ? dbQuery.OrderByDescending(p => p.DeletedAtUtc).ThenByDescending(p => p.CreatedAtUtc).ThenByDescending(p => p.UpdatedAtUtc)
                    : dbQuery.OrderBy(p => p.DeletedAtUtc).ThenBy(p => p.CreatedAtUtc).ThenBy(p => p.UpdatedAtUtc))
                : (query.SortDescending
                    ? dbQuery.OrderByDescending(p => p.CreatedAtUtc).ThenByDescending(p => p.UpdatedAtUtc)
                    : dbQuery.OrderBy(p => p.CreatedAtUtc).ThenBy(p => p.UpdatedAtUtc)),
            SortByConstants.FileName => query.SortDescending ? dbQuery.OrderByDescending(p => p.OriginalFileName) : dbQuery.OrderBy(p => p.OriginalFileName),
            SortByConstants.Title => query.SortDescending
                ? dbQuery.OrderByDescending(p => p.TitleDefault).ThenByDescending(p => p.AltTextDefault)
                : dbQuery.OrderBy(p => p.TitleDefault).ThenBy(p => p.AltTextDefault),
            SortByConstants.UploadedAt => query.SortDescending ? dbQuery.OrderByDescending(p => p.CreatedAtUtc) : dbQuery.OrderBy(p => p.CreatedAtUtc),
            SortByConstants.CreatedAt => query.SortDescending ? dbQuery.OrderByDescending(p => p.CreatedAtUtc) : dbQuery.OrderBy(p => p.CreatedAtUtc),
            SortByConstants.Size => query.SortDescending ? dbQuery.OrderByDescending(p => p.FileSize) : dbQuery.OrderBy(p => p.FileSize),
            SortByConstants.DeletedAt => query.SortDescending ? dbQuery.OrderByDescending(p => p.DeletedAtUtc) : dbQuery.OrderBy(p => p.DeletedAtUtc),
            _ => filterDeleted
                ? dbQuery.OrderByDescending(p => p.DeletedAtUtc).ThenByDescending(p => p.CreatedAtUtc).ThenByDescending(p => p.UpdatedAtUtc)
                : dbQuery.OrderByDescending(p => p.CreatedAtUtc).ThenByDescending(p => p.UpdatedAtUtc)
        };

        // Secondary fallback sorting
        if (filterDeleted)
        {
            if (query.SortBy != SortByConstants.DeletedAt && query.SortBy != SortByConstants.Status)
            {
                orderedQuery = orderedQuery.ThenByDescending(p => p.DeletedAtUtc);
            }
        }
        else
        {
            if (query.SortBy != SortByConstants.UploadedAt && query.SortBy != SortByConstants.CreatedAt && query.SortBy != SortByConstants.Status)
            {
                orderedQuery = orderedQuery.ThenByDescending(p => p.CreatedAtUtc);
            }
        }

        // Deterministic tie-breaker
        orderedQuery = orderedQuery.ThenBy(p => p.Id);

        dbQuery = orderedQuery;

        int totalCount = await dbQuery.CountAsync(ct);
        List<MediaAssetDto> items = await dbQuery
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(ProjectToDto)
            .ToListAsync(ct);

        return new PagedResultDto<MediaAssetDto>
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

    public Task<MediaAssetDto> UploadAsync(
        Stream fileStream,
        string fileName,
        string contentType,
        CancellationToken ct = default)
    {
        return UploadAsync(fileStream, fileName, contentType, null, null, ct);
    }

    public async Task<MediaAssetDto> UploadAsync(
        Stream fileStream,
        string fileName,
        string contentType,
        int? targetWidth,
        int? targetHeight = null,
        CancellationToken ct = default)
    {
        if (fileStream.CanSeek && fileStream.Length > 1 * 1024 * 1024)
        {
            throw new InvalidOperationException("File size exceeds the 1 MB limit.");
        }

        using MemoryStream bufferStream = new();
        if (fileStream.CanSeek)
        {
            fileStream.Position = 0;
        }
        await fileStream.CopyToAsync(bufferStream, ct);

        if (bufferStream.Length > 1 * 1024 * 1024)
        {
            throw new InvalidOperationException("File size exceeds the 1 MB limit.");
        }

        bufferStream.Position = 0;

        bool isImage = contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase);
        int? width = null;
        int? height = null;
        Stream uploadStream = bufferStream;
        string finalFileName = fileName;
        string finalContentType = contentType;

        if (isImage)
        {
            try
            {
                ProcessedImageResultDto processedResult = await ImageProcessingService.ProcessImageAsync(bufferStream, targetWidth, targetHeight, ct);
                uploadStream = new MemoryStream(processedResult.Data);
                width = processedResult.Width;
                height = processedResult.Height;
                finalFileName = Path.ChangeExtension(fileName, ".webp");
                finalContentType = "image/webp";
            }
            catch (Exception ex)
            {
                Logger.LogWarning(ex, "Failed to process image {FileName} to WebP. Treating as raw upload.", fileName);
                bufferStream.Position = 0;
                uploadStream = bufferStream;
                isImage = false;
            }
        }

        try
        {
            long fileSize = uploadStream.Length;
            FileStorageResultDto storageResult = await StorageService.SaveAsync(uploadStream, finalFileName, finalContentType, ct);

            MediaAssetEntity asset = new()
            {
                OriginalFileName = finalFileName,
                StoredFileName = storageResult.StoredFileName,
                RelativePath = storageResult.RelativePath,
                ContentType = finalContentType,
                FileSize = fileSize,
                IsImage = isImage,
                IsVideo = finalContentType.StartsWith("video/", StringComparison.OrdinalIgnoreCase),
                Width = width,
                Height = height,
                StorageProvider = storageResult.StorageProvider
            };

            Context.MediaAssets.Add(asset);
            await Context.SaveChangesAsync(ct);

            return Map(asset);
        }
        finally
        {
            if (uploadStream != bufferStream)
            {
                await uploadStream.DisposeAsync();
            }
        }
    }

    public async Task<MediaAssetDto?> GetAssetAsync(Guid id, CancellationToken ct = default)
    {
        return await Context.MediaAssets
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(p => p.Id == id)
            .Select(ProjectToDto)
            .FirstOrDefaultAsync(ct);
    }

    public async Task UpdateAssetAsync(UpdateMediaAssetDto dto, CancellationToken ct = default)
    {
        MediaAssetEntity? asset = await Context.MediaAssets.FirstOrDefaultAsync(p => p.Id == dto.Id, ct);
        if (asset != null)
        {
            asset.AltTextDefault = dto.AltTextDefault;
            asset.TitleDefault = dto.TitleDefault;
            asset.UpdatedAtUtc = DateTime.UtcNow;

            await Context.SaveChangesAsync(ct);
        }
    }

    public async Task DeleteAssetAsync(Guid id, CancellationToken ct = default)
    {
        MediaAssetEntity? asset = await Context.MediaAssets.FindAsync([id], cancellationToken: ct);
        if (asset != null)
        {
            asset.IsDeleted = true;
            asset.DeletedAtUtc = DateTime.UtcNow;
            await Context.SaveChangesAsync(ct);
        }
    }

    public async Task RestoreAssetAsync(Guid id, CancellationToken ct = default)
    {
        MediaAssetEntity? asset = await Context.MediaAssets
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(p => p.Id == id, ct);

        if (asset != null)
        {
            asset.IsDeleted = false;
            asset.DeletedAtUtc = null;
            await Context.SaveChangesAsync(ct);
        }
    }

    public async Task HardDeleteAssetAsync(Guid id, CancellationToken ct = default)
    {
        MediaAssetEntity? asset = await Context.MediaAssets
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(p => p.Id == id, ct);

        if (asset != null)
        {
            IFileStorageService targetStorage = ServiceProvider.GetKeyedService<IFileStorageService>(asset.StorageProvider)
                ?? ServiceProvider.GetRequiredKeyedService<IFileStorageService>(StorageProviderType.FileSystem);

            await targetStorage.DeleteAsync(asset.StoredFileName, ct);

            Context.MediaAssets.Remove(asset);
            await Context.SaveChangesAsync(ct);
        }
    }

    public async Task DeleteMediaAsync(IEnumerable<string> relativePaths, CancellationToken ct = default)
    {
        List<string> distinctPaths = relativePaths.Distinct().ToList();
        if (distinctPaths.Count == 0)
        {
            return;
        }

        var assets = await Context.MediaAssets
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(a => distinctPaths.Contains(a.RelativePath))
            .Select(a => new { a.Id, a.StoredFileName, a.StorageProvider })
            .ToListAsync(ct);

        if (assets.Count == 0)
        {
            return;
        }

        foreach (var asset in assets)
        {
            IFileStorageService targetStorage = ServiceProvider.GetKeyedService<IFileStorageService>(asset.StorageProvider)
                ?? ServiceProvider.GetRequiredKeyedService<IFileStorageService>(StorageProviderType.FileSystem);

            await targetStorage.DeleteAsync(asset.StoredFileName, ct);
        }

        List<Guid> assetIds = assets.Select(a => a.Id).ToList();
        await Context.MediaAssets
            .IgnoreQueryFilters()
            .Where(a => assetIds.Contains(a.Id))
            .ExecuteDeleteAsync(ct);
    }

    private static readonly Expression<Func<MediaAssetEntity, MediaAssetDto>> ProjectToDto = p => new MediaAssetDto
    {
        Id = p.Id,
        OriginalFileName = p.OriginalFileName,
        RelativePath = p.RelativePath,
        ContentType = p.ContentType,
        FileSize = p.FileSize,
        Width = p.Width,
        Height = p.Height,
        StorageProvider = p.StorageProvider,
        AltTextDefault = p.AltTextDefault,
        TitleDefault = p.TitleDefault,
        UploadedAtUtc = p.CreatedAtUtc,
        UpdatedAtUtc = p.UpdatedAtUtc,
        IsImage = p.IsImage,
        IsVideo = p.IsVideo,
        IsDeleted = p.IsDeleted,
        DeletedAtUtc = p.DeletedAtUtc
    };

    private static MediaAssetDto Map(MediaAssetEntity p)
    {
        return new MediaAssetDto
        {
            Id = p.Id,
            OriginalFileName = p.OriginalFileName,
            RelativePath = p.RelativePath,
            ContentType = p.ContentType,
            FileSize = p.FileSize,
            Width = p.Width,
            Height = p.Height,
            StorageProvider = p.StorageProvider,
            AltTextDefault = p.AltTextDefault,
            TitleDefault = p.TitleDefault,
            UploadedAtUtc = p.CreatedAtUtc,
            UpdatedAtUtc = p.UpdatedAtUtc,
            IsImage = p.IsImage,
            IsVideo = p.IsVideo,
            IsDeleted = p.IsDeleted,
            DeletedAtUtc = p.DeletedAtUtc
        };
    }
}
