using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using StajEvrakSistemi.Services;

namespace StajEvrakSistemi.Guvenlik;

/// <summary>
/// İlk girişte (varsayılan şifreli kurucu admin) şifre değiştirilmeden başka bir sayfa açılamaz.
/// Bütün controller'lara global filtre olarak eklenir; sadece şifre değiştirme ve çıkış serbest.
/// </summary>
public class SifreDegistirmeZorunluFiltresi : IActionFilter
{
    public void OnActionExecuting(ActionExecutingContext context)
    {
        var kullanici = context.HttpContext.User;
        if (kullanici.Identity?.IsAuthenticated != true || !kullanici.HasClaim(c => c.Type == AuthService.SifreDegistirClaim))
        {
            return;
        }

        var controller = context.RouteData.Values["controller"]?.ToString();
        var action = context.RouteData.Values["action"]?.ToString();
        if (controller == "Account" && action is "SifreDegistir" or "Cikis")
        {
            return;
        }

        context.Result = new RedirectToActionResult("SifreDegistir", "Account", null);
    }

    public void OnActionExecuted(ActionExecutedContext context) { }
}
