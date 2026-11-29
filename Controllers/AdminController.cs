using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace iTutor.Web.Controllers;

/// <summary>Admin pages. Only a signed-in admin can open them. Sign-in and sign-out are in AdminAccountController.</summary>
[Authorize(AuthenticationSchemes = Scheme, Roles = "Admin")]
public sealed class AdminController : Controller
{
    /// <summary>The admin sign-in cookie scheme. Registered in Program.cs.</summary>
    public const string Scheme = "AdminCookie";

    [HttpGet]
    public IActionResult Dashboard()
    {
        ViewData["Title"] = "Admin Dashboard";
        return View();
    }

    [HttpGet]
    public IActionResult Messages() => Section("Messages");

    [HttpGet]
    public IActionResult UserLinks() => Section("Manage User Links");

    [HttpGet]
    public IActionResult MessageTemplates() => Section("Manage Message Templates");

    private ViewResult Section(string title)
    {
        ViewData["Title"] = title;
        ViewData["Description"] = "This page is coming soon.";
        return View("Section");
    }
}
