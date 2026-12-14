using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;

namespace Vending.Web.Controllers;

public class HomeController : Controller
{
    public IActionResult Index() => RedirectToAction("Index", "Machines");

    public IActionResult Error() => View();

    /// <summary>Переключение языка интерфейса (ru / en).</summary>
    public IActionResult SetLanguage(string culture, string returnUrl)
    {
        Response.Cookies.Append(CookieRequestCultureProvider.DefaultCookieName,
            CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(culture)),
            new CookieOptions { Expires = DateTimeOffset.UtcNow.AddYears(1) });
        return LocalRedirect(string.IsNullOrEmpty(returnUrl) ? "/" : returnUrl);
    }
}
