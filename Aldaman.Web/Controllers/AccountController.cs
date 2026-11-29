using Aldaman.Services.Interfaces;
using Aldaman.Services.Resources;
using Aldaman.Web.Models.Account;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace Aldaman.Web.Controllers;

public class AccountController : Controller
{
    private IAccountService AccountService { get; }
    private IStringLocalizer<UIResources> Localizer { get; }

    public AccountController(IAccountService accountService, IStringLocalizer<UIResources> localizer)
    {
        AccountService = accountService;
        Localizer = localizer;
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToLocal(returnUrl);
        }

        return View(new LoginRequest { ReturnUrl = returnUrl });
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginRequest request)
    {
        if (!ModelState.IsValid)
        {
            return View(request);
        }

        var result = await AccountService.LoginAsync(request.Email, request.Password, request.RememberMe);

        if (result.Succeeded)
        {
            return RedirectToLocal(request.ReturnUrl);
        }

        if (result.IsLockedOut)
        {
            ModelState.AddModelError(string.Empty, Localizer[UIResources.AccountLockedOut].Value);
            return View(request);
        }

        ModelState.AddModelError(string.Empty, Localizer[UIResources.InvalidLoginAttempt].Value);
        return View(request);
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await AccountService.LogoutAsync();
        return RedirectToAction("Index", "Home");
    }

    [HttpGet]
    public IActionResult AccessDenied()
    {
        return View();
    }

    private IActionResult RedirectToLocal(string? returnUrl)
    {
        if (Url.IsLocalUrl(returnUrl))
        {
            return Redirect(returnUrl);
        }

        return RedirectToAction("Index", "Home");
    }
}
