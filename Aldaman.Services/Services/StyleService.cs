using Aldaman.Persistence.Context;
using Aldaman.Services.Configuration;
using Aldaman.Services.Dtos.StyleSettings;
using Aldaman.Services.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace Aldaman.Services.Services;

public sealed class StyleService : IStyleService
{
    private const string CacheKey = "ActiveStyles";
    private readonly AppDbContext _context;
    private readonly IMemoryCache _cache;
    private readonly MemoryCacheEntryOptions _cacheOptions;

    public StyleService(AppDbContext context, IMemoryCache cache, IOptions<CacheSettings> cacheOptions)
    {
        _context = context;
        _cache = cache;
        _cacheOptions = new MemoryCacheEntryOptions()
            .SetAbsoluteExpiration(TimeSpan.FromHours(cacheOptions.Value.StyleExpirationHours));
    }

    public async Task<Dictionary<string, string>> GetActiveStylesAsync(CancellationToken ct = default)
    {
        if (!_cache.TryGetValue(CacheKey, out Dictionary<string, string>? styles) || styles == null)
        {
            styles = await _context.StyleSettings
                .AsNoTracking()
                .Select(s => new { s.Key, s.Value })
                .ToDictionaryAsync(s => s.Key, s => s.Value, ct);

            _cache.Set(CacheKey, styles, _cacheOptions);
        }

        return styles;
    }

    public async Task<List<StyleSettingDto>> GetAllSettingsAsync(CancellationToken ct = default)
    {
        return await _context.StyleSettings
            .AsNoTracking()
            .Select(s => new StyleSettingDto
            {
                Id = s.Id,
                Type = s.Type,
                Key = s.Key,
                Value = s.Value,
                DefaultValue = s.DefaultValue
            })
            .ToListAsync(ct);
    }

    public async Task<StyleSettingDto?> GetSettingByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await _context.StyleSettings
            .AsNoTracking()
            .Where(s => s.Id == id)
            .Select(s => new StyleSettingDto
            {
                Id = s.Id,
                Type = s.Type,
                Key = s.Key,
                Value = s.Value,
                DefaultValue = s.DefaultValue
            })
            .FirstOrDefaultAsync(ct);
    }

    public async Task UpdateSettingAsync(UpdateStyleSettingDto dto, CancellationToken ct = default)
    {
        Aldaman.Persistence.Entities.StyleSettingEntity? entity;

        if (dto.Id.HasValue && dto.Id.Value != Guid.Empty)
        {
            entity = await _context.StyleSettings.FindAsync([dto.Id.Value], cancellationToken: ct);
            if (entity == null) return;

            // Only update fields that are provided (for inline updates)
            entity.Key = dto.Key ?? entity.Key;
            entity.Type = dto.Type != 0 ? dto.Type : entity.Type;
            entity.Value = dto.Value;
            entity.DefaultValue = dto.DefaultValue ?? entity.DefaultValue;
        }
        else
        {
            entity = new Aldaman.Persistence.Entities.StyleSettingEntity
            {
                Type = dto.Type,
                Key = dto.Key ?? string.Empty,
                Value = dto.Value,
                DefaultValue = dto.DefaultValue ?? dto.Value
            };
            _context.StyleSettings.Add(entity);
        }

        await _context.SaveChangesAsync(ct);

        // Invalidate cache
        _cache.Remove(CacheKey);
    }

    public async Task ResetToDefaultSettingAsync(Guid id, CancellationToken ct = default)
    {
        var entity = await _context.StyleSettings.FindAsync([id], cancellationToken: ct);
        if (entity != null)
        {
            entity.Value = entity.DefaultValue;
            await _context.SaveChangesAsync(ct);
            _cache.Remove(CacheKey);
        }
    }

    public async Task SoftDeleteSettingAsync(Guid id, CancellationToken ct = default)
    {
        var entity = await _context.StyleSettings.FindAsync([id], cancellationToken: ct);
        if (entity != null)
        {
            entity.IsDeleted = true;
            await _context.SaveChangesAsync(ct);
            _cache.Remove(CacheKey);
        }
    }

    public async Task RestoreSettingAsync(Guid id, CancellationToken ct = default)
    {
        var entity = await _context.StyleSettings
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(s => s.Id == id, ct);

        if (entity != null)
        {
            entity.IsDeleted = false;
            await _context.SaveChangesAsync(ct);
            _cache.Remove(CacheKey);
        }
    }

    public async Task HardDeleteSettingAsync(Guid id, CancellationToken ct = default)
    {
        var entity = await _context.StyleSettings
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(s => s.Id == id, ct);

        if (entity != null)
        {
            _context.StyleSettings.Remove(entity);
            await _context.SaveChangesAsync(ct);
            _cache.Remove(CacheKey);
        }
    }

    public async Task<List<StyleSettingDto>> GetDeletedSettingsAsync(CancellationToken ct = default)
    {
        return await _context.StyleSettings
            .IgnoreQueryFilters()
            .Where(s => s.IsDeleted)
            .AsNoTracking()
            .Select(s => new StyleSettingDto
            {
                Id = s.Id,
                Type = s.Type,
                Key = s.Key,
                Value = s.Value,
                DefaultValue = s.DefaultValue
            })
            .ToListAsync(ct);
    }
}
