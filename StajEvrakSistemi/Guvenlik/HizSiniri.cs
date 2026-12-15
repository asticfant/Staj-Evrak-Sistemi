using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace StajEvrakSistemi.Guvenlik;

/// <summary>
/// IP / kullanıcı bazlı istek sınırları (ASP.NET Core RateLimiter).
/// Hesap kilitleme tek hesabı korur; bu sınır bir IP'nin çok sayıda hesabı denemesini (ve kilitlemesini) yavaşlatır.
/// </summary>
public static class HizSiniri
{
    /// <summary>Giriş, kayıt ve şifre değiştirme: IP başına dakikada 10 deneme</summary>
    public const string Giris = "giris";

    /// <summary>Belge yükleme / değiştirme: kullanıcı başına 10 dakikada 20 yükleme</summary>
    public const string Yukleme = "yukleme";

    public static IServiceCollection AddHizSinirlari(this IServiceCollection services)
    {
        return services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            o.AddPolicy(Giris, http => RateLimitPartition.GetFixedWindowLimiter(
                http.Connection.RemoteIpAddress?.ToString() ?? "bilinmiyor",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));

            o.AddPolicy(Yukleme, http => RateLimitPartition.GetFixedWindowLimiter(
                http.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? http.Connection.RemoteIpAddress?.ToString() ?? "bilinmiyor",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(10), QueueLimit = 0 }));

            o.OnRejected = async (ctx, ct) =>
            {
                var yanit = ctx.HttpContext.Response;
                if (ctx.Lease.TryGetMetadata(MetadataName.RetryAfter, out var bekle))
                {
                    yanit.Headers.RetryAfter = ((int)bekle.TotalSeconds).ToString();
                }
                yanit.ContentType = "text/html; charset=utf-8";
                await yanit.WriteAsync(
                    "<!DOCTYPE html><html lang=\"tr\"><head><meta charset=\"utf-8\"><title>Çok fazla deneme</title>" +
                    "<link rel=\"stylesheet\" href=\"/lib/bootstrap/dist/css/bootstrap.min.css\"></head>" +
                    "<body class=\"p-5\"><h1 class=\"h4\">Çok fazla deneme</h1>" +
                    "<p>Kısa sürede çok fazla istek gönderildi. Lütfen bir dakika bekleyip tekrar deneyin.</p>" +
                    "<a href=\"javascript:history.back()\">Geri dön</a></body></html>", ct);
            };
        });
    }
}
