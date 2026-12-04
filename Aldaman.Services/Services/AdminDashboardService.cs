using Aldaman.Persistence.Context;
using Aldaman.Services.Dtos.AdminDashboard;
using Aldaman.Services.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Aldaman.Services.Services;

internal sealed class AdminDashboardService : IAdminDashboardService
{
    private readonly AppDbContext _context;

    public AdminDashboardService(AppDbContext context)
    {
        _context = context;
    }

    public async Task<AdminDashboardStatsDto> GetStatsAsync(CancellationToken ct = default)
    {
        int totalContents = await _context.Contents.AsNoTracking().CountAsync(ct);
        int totalContentGroups = await _context.ContentGroups.AsNoTracking().CountAsync(ct);
        int totalMessages = await _context.ContactMessages.AsNoTracking().CountAsync(ct);
        var mediaStats = await _context.MediaAssets
            .AsNoTracking()
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Count = g.Count(),
                TotalSize = g.Sum(x => x.FileSize)
            })
            .FirstOrDefaultAsync(ct);

        return new AdminDashboardStatsDto
        {
            TotalContentsCount = totalContents,
            TotalContentGroupsCount = totalContentGroups,
            ContactMessagesCount = totalMessages,
            TotalMediaCount = mediaStats?.Count ?? 0,
            TotalMediaSizeInBytes = mediaStats?.TotalSize ?? 0
        };
    }
}
