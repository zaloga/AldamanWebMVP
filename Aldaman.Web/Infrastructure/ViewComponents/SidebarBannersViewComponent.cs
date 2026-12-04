using System.Globalization;
using Aldaman.Services.Interfaces;
using Aldaman.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace Aldaman.Web.Infrastructure.ViewComponents;

public class SidebarBannersViewComponent : ViewComponent
{
    private IContentGroupService ContentGroupService { get; }

    public SidebarBannersViewComponent(IContentGroupService contentGroupService)
    {
        ContentGroupService = contentGroupService;
    }

    public async Task<IViewComponentResult> InvokeAsync()
    {
        string cultureCode = CultureInfo.CurrentUICulture.Name;

        var sidebarGroups = await ContentGroupService.GetSidebarContentGroupsCachedAsync(cultureCode);

        var model = new SidebarBannersViewModel
        {
            SidebarGroups = sidebarGroups
        };

        return View(model);
    }
}
