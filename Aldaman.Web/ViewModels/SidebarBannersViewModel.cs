using Aldaman.Services.Dtos.ContentGroup;

namespace Aldaman.Web.ViewModels;

public class SidebarBannersViewModel
{
    public IEnumerable<ContentGroupDetailDto> SidebarGroups { get; set; } = Enumerable.Empty<ContentGroupDetailDto>();
}
