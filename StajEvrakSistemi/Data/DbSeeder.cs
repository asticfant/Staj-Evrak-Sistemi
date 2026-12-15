using StajEvrakSistemi.Models;
using StajEvrakSistemi.Services;

namespace StajEvrakSistemi.Data;

/// <summary>
/// Açılışta veritabanını kullanıma hazırlar:
/// - Hiç admin yoksa kurucu admini oluşturur (ilk girişte şifresini değiştirmesi istenir).
/// - Eski kayıtları yeni alanlara uyarlar (kurucu admin, güvenlik damgası, dosyaların göreli adı).
/// Her açılışta çalışır; yapılacak bir şey yoksa hiçbir şeyi değiştirmez.
/// </summary>
public class DbSeeder
{
    /// <summary>appsettings'te "VarsayilanAdmin:Sifre" verilmezse kullanılan ilk şifre (ilk girişte değiştirilir).</summary>
    public const string OntanimliSifre = "Admin123!";

    private readonly AppDbContext _db;
    private readonly IPasswordHasher _hasher;
    private readonly IConfiguration _ayarlar;
    private readonly ILogger<DbSeeder> _log;

    public DbSeeder(AppDbContext db, IPasswordHasher hasher, IConfiguration ayarlar, ILogger<DbSeeder> log)
    {
        _db = db;
        _hasher = hasher;
        _ayarlar = ayarlar;
        _log = log;
    }

    public void Hazirla()
    {
        KurucuAdminiHazirla();
        GuvenlikDamgalariniDoldur();
        DosyaYollariniGoreliYap();
        _db.SaveChanges();
    }

    private void KurucuAdminiHazirla()
    {
        var ilkSifre = _ayarlar["VarsayilanAdmin:Sifre"];
        if (string.IsNullOrWhiteSpace(ilkSifre)) ilkSifre = OntanimliSifre;

        var adminler = _db.Admins.OrderBy(a => a.Id).ToList();
        if (adminler.Count == 0)
        {
            var admin = new Admin(
                _ayarlar["VarsayilanAdmin:KullaniciAdi"] ?? "admin",
                _ayarlar["VarsayilanAdmin:Email"] ?? "admin@stajevrak.local",
                _hasher.Hashle(ilkSifre));
            admin.KurucuYap();
            admin.SifreDegistirmeyeZorla();
            _db.Admins.Add(admin);
            _log.LogInformation("Kurucu admin oluşturuldu: {Ad}", admin.KullaniciAdi);
            return;
        }

        // Eski veritabanı: kurucu yoksa ilk açılan admin kurucu olur
        if (!adminler.Any(a => a.KurucuMu))
        {
            adminler[0].KurucuYap();
        }

        // Hâlâ ilk şifreyi kullanan admin varsa bir sonraki girişte değiştirmesi istenir
        foreach (var a in adminler.Where(a => !a.SifreDegistirmeli && _hasher.Dogrula(ilkSifre, a.SifreHash)))
        {
            a.SifreDegistirmeyeZorla();
            _log.LogWarning("{Ad} hesabı varsayılan şifreyi kullanıyor; ilk girişte değiştirmesi istenecek", a.KullaniciAdi);
        }
    }

    /// <summary>Damga alanı eklenmeden önce açılmış hesaplara damga verir.</summary>
    private void GuvenlikDamgalariniDoldur()
    {
        foreach (var u in _db.Users.Where(u => u.GuvenlikDamgasi == ""))
        {
            u.DamgaYenile();
        }
    }

    /// <summary>Eski kayıtlarda dosyanın tam yolu yazılı (C:\...\uploads\x.pdf); sadece dosya adı bırakılır.</summary>
    private void DosyaYollariniGoreliYap()
    {
        var eskiler = _db.Documents.Where(d => d.DosyaYolu.Contains("/") || d.DosyaYolu.Contains("\\")).ToList();
        foreach (var d in eskiler)
        {
            d.DosyaYolu = Path.GetFileName(d.DosyaYolu.Replace('\\', '/'));
        }
        if (eskiler.Count > 0)
        {
            _log.LogInformation("{Sayi} belgenin dosya yolu göreli ada çevrildi", eskiler.Count);
        }
    }
}
