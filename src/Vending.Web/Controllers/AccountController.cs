using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vending.Web.Models;
using Vending.Web.Services;

namespace Vending.Web.Controllers;

public class AccountController(ApiService api) : Controller
{
    [AllowAnonymous]
    [HttpGet]
    public IActionResult Login() => View(new LoginViewModel());

    [AllowAnonymous]
    [HttpPost]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        var resp = await api.LoginAsync(model.Email?.Trim() ?? "", model.Password ?? "");
        if (resp is null)
        {
            model.Error = "Неверный логин или пароль";
            return View(model);
        }
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, resp.User.UserId.ToString()),
            new(ClaimTypes.Name, resp.User.ShortName),
            new(ClaimTypes.Role, resp.User.RoleName),
            new(ClaimTypes.Email, resp.User.Email),
            new("company", resp.User.CompanyName),
            new("access_token", resp.AccessToken),
            new("refresh_token", resp.RefreshToken)
        };
        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(identity), new AuthenticationProperties { IsPersistent = true });
        return RedirectToAction("Index", "Machines");
    }

    [Authorize]
    public async Task<IActionResult> Logout()
    {
        await api.LogoutAsync();
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction("Login");
    }
}
