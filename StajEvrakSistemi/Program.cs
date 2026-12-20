using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using StajEvrakSistemi.Data;
using StajEvrakSistemi.Guvenlik;
using StajEvrakSistemi.Readers;
using StajEvrakSistemi.Services;

var builder = WebApplication.CreateBuilder(args);

// Varsayılan şifreli hesap şifresini değiştirmeden hiçbir sayfaya geçemesin (bütün controller'lar)
builder.Services.AddControllersWithViews(o => o.Filters.Add<SifreDegistirmeZorunluFiltresi>());

// --- Veritabanı (SQLite) ---
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("Default")));

// --- Kimlik doğrulama: cookie (rol bilgisi claim olarak cookie'de taşınır) ---
builder.Services.AddHttpContextAccessor();
builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Giris";
        options.LogoutPath = "/Account/Cikis";
        options.AccessDeniedPath = "/Account/ErisimEngellendi";
        options.ExpireTimeSpan = TimeSpan.FromHours(2);
        // Her istekte: kullanıcı hâlâ var ve aktif mi, şifresi değişmiş mi? Değilse oturum hemen kapanır.
        options.Events.OnValidatePrincipal = OturumDogrulayici.DogrulaAsync;
    });
builder.Services.AddAuthorization();
builder.Services.AddHizSinirlari(); // giriş / kayıt / yükleme istek sınırları

// --- Servisler ---
builder.Services.AddScoped<IPasswordHasher, BCryptPasswordHasher>();
builder.Services.AddScoped<DbSeeder>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<ProfilService>();
builder.Services.AddSingleton<IDosyaDeposu, DosyaDeposu>();
builder.Services.AddScoped<DocumentService>();
builder.Services.AddScoped<BelgeSorguService>();
builder.Services.AddScoped<BelgeIslemeService>();
builder.Services.AddScoped<ComparisonService>();
builder.Services.AddScoped<DatasetImportService>();
builder.Services.AddScoped<Ek17Generator>();
builder.Services.AddScoped<AdminLogService>();
builder.Services.AddScoped<GoogleFormGonderimService>();

// --- Arka plan kuyruğu: belge okuma (OCR dahil) ve Google Form gönderimi isteği bekletmez ---
builder.Services.AddSingleton<IBelgeKuyrugu, BelgeKuyrugu>();
builder.Services.AddHostedService<BelgeKuyruguIsleyici>();

// --- Belge okuyucular (taranmış belgeler için OCR: Tesseract motoru bir kez yüklenir) ---
builder.Services.AddSingleton<IOcrMotoru, TesseractOcrMotoru>();
// El yazısı (HTR): Gemini görme modeli. Anahtar yoksa ya da "ElYazisi:Etkin" false ise devre dışı, Tesseract ile devam edilir.
builder.Services.AddHttpClient<IElYazisiOkuyucu, GeminiElYazisiOkuyucu>();
builder.Services.AddScoped<OcrReader>();
builder.Services.AddScoped<DocxReader>();
builder.Services.AddScoped<PdfReader>();
builder.Services.AddScoped<OkuyucuSecici>();

// --- Bölüm 6 kuralları: her kural ayrı sınıf, KuralDenetimi hepsini IEnumerable<IBelgeKurali> olarak alır ---
builder.Services.AddSingleton<ResmiTatilTakvimi>();
builder.Services.AddScoped<IBelgeKurali, ZorunluAlanKurali>();
builder.Services.AddScoped<IBelgeKurali, IletisimKurali>();
builder.Services.AddScoped<IBelgeKurali, KimlikKurali>();
builder.Services.AddScoped<IBelgeKurali, TarihKurali>();
builder.Services.AddScoped<IBelgeKurali, OnayKurali>();
builder.Services.AddScoped<IBelgeKurali, MuhendisKurali>();
builder.Services.AddScoped<KuralDenetimi>();

// --- Google Form (OAuth yok: formun kendi yanıt adresine HTTP POST) ---
builder.Services.AddHttpClient<GoogleFormIntegrationService>(c =>
{
    c.Timeout = TimeSpan.FromSeconds(15);
    c.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 StajEvrakSistemi");
});

var app = builder.Build();

// --- Veritabanını güncelle, kurucu admini ve eski kayıtları hazırla ---
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.Migrate();
    scope.ServiceProvider.GetRequiredService<DbSeeder>().Hazirla();
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter(); // kimlik doğrulamadan sonra: yükleme sınırı kullanıcıya göre

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();
