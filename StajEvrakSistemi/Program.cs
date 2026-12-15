using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using StajEvrakSistemi.Data;
using StajEvrakSistemi.Readers;
using StajEvrakSistemi.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();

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
    });
builder.Services.AddAuthorization();

// --- Servisler ---
builder.Services.AddScoped<IPasswordHasher, BCryptPasswordHasher>();
builder.Services.AddScoped<DbSeeder>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<ProfilService>();
builder.Services.AddScoped<DocumentService>();
builder.Services.AddScoped<BelgeSorguService>();
builder.Services.AddScoped<BelgeIslemeService>();
builder.Services.AddScoped<ComparisonService>();
builder.Services.AddScoped<DatasetImportService>();
builder.Services.AddScoped<Ek17Generator>();
builder.Services.AddScoped<AdminLogService>();

// --- Belge okuyucular (taranmış belgeler için OCR: Tesseract motoru bir kez yüklenir) ---
builder.Services.AddSingleton<IOcrMotoru, TesseractOcrMotoru>();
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

// --- Veritabanını güncelle ve varsayılan admin'i oluştur ---
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.Migrate();
    scope.ServiceProvider.GetRequiredService<DbSeeder>().AdminOlustur();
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

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();
