namespace StajEvrakSistemi.Models;

/// <summary>
/// Öğrenci ve Admin'in ortak üst sınıfı. Kendisinden nesne üretilemez (abstract).
/// Veritabanında Student ve Admin ile birlikte tek tabloda (TPH) tutulur.
/// </summary>
public abstract class User
{
    public const int MaxHataliGiris = 5;
    public const int KilitSuresiDakika = 15;

    public int Id { get; set; }
    public string KullaniciAdi { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;

    // Kapsülleme: aşağıdaki alanlar dışarıdan doğrudan değiştirilemez.
    public string SifreHash { get; private set; } = string.Empty;
    public UserRole Rol { get; private set; }
    public int HataliGirisSayisi { get; private set; }
    public DateTime? KilitBitisZamani { get; private set; }

    /// <summary>Pasif hesap giriş yapamaz; açık oturumu da bir sonraki istekte kapanır.</summary>
    public bool AktifMi { get; private set; } = true;

    /// <summary>
    /// Güvenlik damgası: oturum cookie'sine yazılır ve her istekte veritabanındakiyle karşılaştırılır.
    /// Şifre değişince ya da hesap pasif yapılınca yenilenir; böylece eski oturumlar geçersiz olur.
    /// </summary>
    public string GuvenlikDamgasi { get; private set; } = YeniDamga();

    /// <summary>İlk girişte (varsayılan şifreli hesap) şifre değiştirmeye zorlanır.</summary>
    public bool SifreDegistirmeli { get; private set; }

    // EF Core için
    protected User() { }

    protected User(string kullaniciAdi, string email, string sifreHash, UserRole rol)
    {
        KullaniciAdi = kullaniciAdi;
        Email = email;
        SifreHash = sifreHash;
        Rol = rol;
    }

    /// <summary>
    /// Giriş yaptıktan sonra kullanıcının gideceği sayfa.
    /// Her alt sınıf kendi sayfasını söyler (abstract + override = çok biçimlilik).
    /// Böylece giriş kodunda "rol Admin mi?" diye if/else yazmaya gerek kalmaz.
    /// </summary>
    public abstract string AnaSayfa();

    public bool KilitliMi()
    {
        return KilitBitisZamani.HasValue && KilitBitisZamani.Value > DateTime.UtcNow;
    }

    public void HataliGirisKaydet()
    {
        // Önceki kilidin süresi dolmuşsa sayaç sıfırdan başlar.
        // Yoksa kilit açıldıktan sonraki ilk yanlış denemede hesap yine kilitlenirdi.
        if (KilitBitisZamani.HasValue && KilitBitisZamani.Value <= DateTime.UtcNow)
        {
            SayaciSifirla();
        }

        HataliGirisSayisi++;

        if (HataliGirisSayisi >= MaxHataliGiris)
        {
            KilitBitisZamani = DateTime.UtcNow.AddMinutes(KilitSuresiDakika);
        }
    }

    public void SayaciSifirla()
    {
        HataliGirisSayisi = 0;
        KilitBitisZamani = null;
    }

    /// <summary>Yeni şifre (hash'lenmiş) atanır; diğer cihazlardaki oturumlar düşer.</summary>
    public void SifreDegistir(string yeniSifreHash)
    {
        SifreHash = yeniSifreHash;
        SifreDegistirmeli = false;
        DamgaYenile();
    }

    public void SifreDegistirmeyeZorla() => SifreDegistirmeli = true;

    public void PasifYap()
    {
        AktifMi = false;
        DamgaYenile();
    }

    public void AktifYap() => AktifMi = true;

    /// <summary>Damga boşsa (eski kayıt) üretir; doluysa yenisini verir.</summary>
    public void DamgaYenile() => GuvenlikDamgasi = YeniDamga();

    private static string YeniDamga() => Guid.NewGuid().ToString("N");
}
