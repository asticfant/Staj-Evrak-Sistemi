using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using StajEvrakSistemi.Data;
using StajEvrakSistemi.Services;

namespace StajEvrakSistemi.Guvenlik;

/// <summary>
/// Cookie her istekte doğrulanır (CookieAuthenticationEvents.OnValidatePrincipal):
/// kullanıcı silinmiş, pasif yapılmış ya da güvenlik damgası değişmişse (şifre değişti / pasif yapıldı)
/// oturum hemen kapanır. Önceden cookie 2 saat boyunca, hesap kapatılsa bile geçerli kalıyordu.
/// </summary>
public static class OturumDogrulayici
{
    public static async Task DogrulaAsync(CookieValidatePrincipalContext context)
    {
        var idText = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
        var damga = context.Principal?.FindFirstValue(AuthService.DamgaClaim);
        if (!int.TryParse(idText, out var id))
        {
            await Reddet(context);
            return;
        }

        var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
        var kullanici = await db.Users.AsNoTracking()
            .Where(u => u.Id == id)
            .Select(u => new { u.AktifMi, u.GuvenlikDamgasi, u.SifreDegistirmeli })
            .FirstOrDefaultAsync();

        if (kullanici is null || !kullanici.AktifMi || kullanici.GuvenlikDamgasi != damga)
        {
            await Reddet(context);
            return;
        }

        // "Şifre değiştirmeli" bayrağı oturum açıkken değiştiyse cookie'deki bilgi güncellenir
        var cookiedeVar = context.Principal!.HasClaim(c => c.Type == AuthService.SifreDegistirClaim);
        if (cookiedeVar != kullanici.SifreDegistirmeli)
        {
            var kimlik = new ClaimsIdentity(
                context.Principal!.Claims.Where(c => c.Type != AuthService.SifreDegistirClaim),
                CookieAuthenticationDefaults.AuthenticationScheme);
            if (kullanici.SifreDegistirmeli)
            {
                kimlik.AddClaim(new Claim(AuthService.SifreDegistirClaim, "1"));
            }
            context.ReplacePrincipal(new ClaimsPrincipal(kimlik));
            context.ShouldRenew = true;
        }
    }

    private static async Task Reddet(CookieValidatePrincipalContext context)
    {
        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    }
}
