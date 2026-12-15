using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using StajEvrakSistemi.Data;
using StajEvrakSistemi.Dtos;
using StajEvrakSistemi.Models;

namespace StajEvrakSistemi.Services;

/// <summary>Gereksinim 4.1 – kayıt, giriş, çıkış, loglama, kilitleme.</summary>
public class AuthService
{
    private readonly AppDbContext _db;
    private readonly IPasswordHasher _hasher;
    private readonly IHttpContextAccessor _http;
    private readonly AdminLogService _log;
    private readonly ILogger<AuthService> _logger;

    public AuthService(AppDbContext db, IPasswordHasher hasher, IHttpContextAccessor http, AdminLogService log,
        ILogger<AuthService> logger)
    {
        _log = log;
        _logger = logger;
        _db = db;
        _hasher = hasher;
        _http = http;
    }

    /// <summary>Öğrencinin kendi hesabını oluşturması. Şifre hash'lenerek saklanır.</summary>
    public async Task<IslemSonucu> KayitOl(string kullaniciAdi, string email, string sifre, string sifreTekrar)
    {
        // 1) Şifreler aynı mı?
        if (sifre != sifreTekrar)
        {
            return IslemSonucu.Hata("Şifreler eşleşmiyor");
        }

        // 2) Kullanıcı adı veya e-posta daha önce alınmış mı?
        if (KullaniciVarMi(kullaniciAdi, email))
        {
            return IslemSonucu.Hata("Bu kullanıcı adı veya e-posta kullanılıyor");
        }

        // 3) Yeni öğrenci (şifre düz değil, hash olarak)
        var ogrenci = new Student(kullaniciAdi, email, _hasher.Hashle(sifre));

        // 4) Veritabanına kaydet
        _db.Students.Add(ogrenci);
        await _db.SaveChangesAsync();

        // 5) Başarılı
        return IslemSonucu.Ok("Kayıt başarılı");
    }

    /// <summary>
    /// Admin'in yeni bir admin hesabı açması. Admin kendi kendine kayıt olamaz (kayıt sayfası sadece öğrenci açar);
    /// yeni hesabı ancak giriş yapmış bir admin, kendi şifresini tekrar girerek oluşturabilir.
    /// </summary>
    public async Task<IslemSonucu> AdminOlustur(Admin yapan, AdminFormu form)
    {
        // 1) İkinci doğrulama: işlemi yapan admin gerçekten oturumun sahibi mi?
        if (!SifreDogruMu(yapan, form.MevcutSifre))
        {
            return IslemSonucu.Hata("Kendi şifreniz hatalı, hesap oluşturulmadı");
        }

        // 2) Şifreler aynı mı?
        if (form.Sifre != form.SifreTekrar)
        {
            return IslemSonucu.Hata("Yeni hesabın şifreleri eşleşmiyor");
        }

        // 3) Kullanıcı adı veya e-posta daha önce alınmış mı? (öğrenci hesapları dahil)
        if (KullaniciVarMi(form.KullaniciAdi, form.Email))
        {
            return IslemSonucu.Hata("Bu kullanıcı adı veya e-posta kullanılıyor");
        }

        _db.Admins.Add(new Admin(form.KullaniciAdi.Trim(), form.Email.Trim(), _hasher.Hashle(form.Sifre)));
        _log.Ekle(yapan, AdminIslemTuru.AdminOlusturuldu, aciklama: $"Yeni admin: {form.KullaniciAdi.Trim()} ({form.Email.Trim()})");
        await _db.SaveChangesAsync();
        return IslemSonucu.Ok($"\"{form.KullaniciAdi}\" admin hesabı oluşturuldu");
    }

    /// <summary>Admin listesi (Yöneticiler sayfası): önce kurucu, sonra aktifler.</summary>
    public List<Admin> Adminler()
    {
        return _db.Admins.OrderByDescending(a => a.KurucuMu).ThenByDescending(a => a.AktifMi).ThenBy(a => a.KullaniciAdi).ToList();
    }

    /// <summary>
    /// Kurucu admin başka bir admini pasif / aktif yapar (kendi şifresiyle onaylayarak).
    /// Kurallar: sadece kurucu yapabilir; kurucu kendisini ya da başka bir kurucuyu pasif yapamaz.
    /// Bu yüzden sistemde her zaman en az bir aktif admin (kurucu) kalır. Pasif yapılan adminin
    /// açık oturumu, güvenlik damgası değiştiği için bir sonraki isteğinde kapanır.
    /// </summary>
    public async Task<IslemSonucu> AdminDurumuDegistir(Admin yapan, int hedefId, bool aktif, string? mevcutSifre)
    {
        if (!yapan.KurucuMu)
        {
            return IslemSonucu.Hata("Adminleri sadece kurucu admin pasif / aktif yapabilir");
        }
        if (!SifreDogruMu(yapan, mevcutSifre))
        {
            return IslemSonucu.Hata("Kendi şifreniz hatalı, işlem yapılmadı");
        }

        var hedef = await _db.Admins.FindAsync(hedefId);
        if (hedef is null)
        {
            return IslemSonucu.Hata("Admin bulunamadı");
        }
        if (hedef.Id == yapan.Id || hedef.KurucuMu)
        {
            return IslemSonucu.Hata("Kurucu admin pasif yapılamaz");
        }
        if (hedef.AktifMi == aktif)
        {
            return IslemSonucu.Ok($"\"{hedef.KullaniciAdi}\" zaten {(aktif ? "aktif" : "pasif")}");
        }

        if (aktif)
        {
            hedef.AktifYap();
            _log.Ekle(yapan, AdminIslemTuru.AdminAktifYapildi, aciklama: hedef.KullaniciAdi);
        }
        else
        {
            hedef.PasifYap();
            _log.Ekle(yapan, AdminIslemTuru.AdminPasifYapildi, aciklama: hedef.KullaniciAdi);
        }
        await _db.SaveChangesAsync();
        return IslemSonucu.Ok($"\"{hedef.KullaniciAdi}\" {(aktif ? "aktif" : "pasif")} yapıldı");
    }

    /// <summary>
    /// Kullanıcının kendi şifresini değiştirmesi. Güvenlik damgası yenilenir: diğer cihazlardaki oturumlar kapanır,
    /// bu oturum yeni damgayla devam eder.
    /// </summary>
    public async Task<IslemSonucu> SifreDegistir(User kullanici, string? mevcutSifre, string yeniSifre)
    {
        if (!SifreDogruMu(kullanici, mevcutSifre))
        {
            return IslemSonucu.Hata("Mevcut şifreniz hatalı");
        }
        if (_hasher.Dogrula(yeniSifre, kullanici.SifreHash))
        {
            return IslemSonucu.Hata("Yeni şifre eskisiyle aynı olamaz");
        }

        kullanici.SifreDegistir(_hasher.Hashle(yeniSifre));
        await _db.SaveChangesAsync();

        await _http.HttpContext!.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, ClaimsOlustur(kullanici));
        return IslemSonucu.Ok("Şifreniz değiştirildi");
    }

    /// <summary>
    /// Önemli işlemlerden önce şifrenin tekrar sorulması (ikinci doğrulama).
    /// Oturum açık bırakılmış bir bilgisayarda başkası işlem yapamasın diye.
    /// </summary>
    public bool SifreDogruMu(User kullanici, string? sifre)
    {
        return !string.IsNullOrEmpty(sifre) && _hasher.Dogrula(sifre, kullanici.SifreHash);
    }

    /// <summary>
    /// Kullanıcı adı veya e-posta + şifre ile giriş.
    /// Her deneme loglanır; 5 hatalı denemede hesap 15 dakika kilitlenir.
    /// </summary>
    public async Task<GirisSonucu> GirisYap(string kullaniciAdiVeyaEmail, string sifre)
    {
        // 1) Kullanıcı var mı?
        var user = KullaniciBul(kullaniciAdiVeyaEmail);
        if (user == null)
        {
            LogKaydet(kullaniciAdiVeyaEmail, false);
            await _db.SaveChangesAsync();
            return new GirisSonucu
            {
                Basarili = false,
                Mesaj = "Kullanıcı adı veya şifre hatalı"
            };
        }

        // 2) Hesap kilitli mi? (Kilitliyse şifreye hiç bakılmaz)
        if (user.KilitliMi())
        {
            LogKaydet(user.KullaniciAdi, false);
            await _db.SaveChangesAsync();
            return new GirisSonucu
            {
                Basarili = false,
                Mesaj = "Hesabınız 15 dakika kilitli"
            };
        }

        // 3) Şifre yanlış mı?
        if (!_hasher.Dogrula(sifre, user.SifreHash))
        {
            user.HataliGirisKaydet();
            LogKaydet(user.KullaniciAdi, false);
            await _db.SaveChangesAsync();
            if (user.KilitliMi())
            {
                _logger.LogWarning("{Kullanici} hesabı {Sayi} hatalı denemeden sonra kilitlendi (IP {Ip})",
                    user.KullaniciAdi, User.MaxHataliGiris, _http.HttpContext?.Connection.RemoteIpAddress);
            }
            return new GirisSonucu
            {
                Basarili = false,
                Mesaj = user.KilitliMi()
                    ? "5 hatalı deneme yaptınız, hesabınız 15 dakika kilitlendi"
                    : "Kullanıcı adı veya şifre hatalı"
            };
        }

        // 4) Şifre doğru ama hesap pasif yapılmış (şifre doğrulandıktan sonra söylenir:
        //    yanlış şifreyle hesabın pasif olup olmadığı öğrenilemesin)
        if (!user.AktifMi)
        {
            LogKaydet(user.KullaniciAdi, false);
            await _db.SaveChangesAsync();
            return new GirisSonucu
            {
                Basarili = false,
                Mesaj = "Hesabınız devre dışı bırakılmış. Kurucu admin ile iletişime geçin."
            };
        }

        // 5) Şifre doğru: sayacı sıfırla, logla, kaydet, cookie ile giriş yap
        user.SayaciSifirla();
        LogKaydet(user.KullaniciAdi, true);
        await _db.SaveChangesAsync();

        await _http.HttpContext!.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            ClaimsOlustur(user));

        // 6) Başarılı
        return new GirisSonucu
        {
            Basarili = true,
            Mesaj = "Giriş başarılı",
            Kullanici = user
        };
    }

    /// <summary>Cookie'yi siler; oturum sona erer.</summary>
    public async Task CikisYap()
    {
        await _http.HttpContext!.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    }

    /// <summary>Cookie'deki kullanıcı Id'sinden giriş yapmış kullanıcıyı getirir (controller'lar kullanır).</summary>
    public async Task<User?> AktifKullaniciGetir()
    {
        var idText = _http.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (!int.TryParse(idText, out var id))
        {
            return null;
        }

        return await _db.Users.FindAsync(id);
    }

    /// <summary>Kullanıcı adı veya e-posta daha önce kullanılmış mı?</summary>
    private bool KullaniciVarMi(string kullaniciAdi, string email)
    {
        return _db.Users.Any(u => u.KullaniciAdi == kullaniciAdi || u.Email == email);
    }

    /// <summary>Girdide '@' varsa e-postaya, yoksa kullanıcı adına göre arar.</summary>
    private User? KullaniciBul(string girdi)
    {
        if (girdi.Contains('@'))
        {
            return _db.Users.FirstOrDefault(u => u.Email == girdi);
        }
        else
        {
            return _db.Users.FirstOrDefault(u => u.KullaniciAdi == girdi);
        }
    }

    /// <summary>
    /// Her giriş denemesi için log satırı hazırlar.
    /// Kaydetmez; SaveChangesAsync'i çağıran metot kaydeder.
    /// </summary>
    private void LogKaydet(string kullaniciAdi, bool basariliMi)
    {
        _db.LoginLogs.Add(new LoginLog
        {
            KullaniciAdi = kullaniciAdi,
            BasariliMi = basariliMi,
            Tarih = DateTime.UtcNow
        });
    }

    /// <summary>Cookie'deki güvenlik damgası (OturumDogrulayici veritabanındakiyle karşılaştırır).</summary>
    public const string DamgaClaim = "damga";

    /// <summary>Varsa kullanıcı şifresini değiştirmeden başka sayfaya geçemez (SifreDegistirmeZorunluFiltresi).</summary>
    public const string SifreDegistirClaim = "sifre_degistir";

    /// <summary>
    /// Cookie'ye yazılacak kimliği hazırlar (Id, kullanıcı adı, rol, güvenlik damgası).
    /// Rol bilgisi [Authorize(Roles = ...)] kontrollerinde kullanılır.
    /// </summary>
    public static ClaimsPrincipal ClaimsOlustur(User user)
    {
        var claims = new List<Claim>
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.KullaniciAdi),
            new Claim(ClaimTypes.Role, user.Rol.ToString()),
            new Claim(DamgaClaim, user.GuvenlikDamgasi)
        };
        if (user.SifreDegistirmeli)
        {
            claims.Add(new Claim(SifreDegistirClaim, "1"));
        }

        var kimlik = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        return new ClaimsPrincipal(kimlik);
    }
}