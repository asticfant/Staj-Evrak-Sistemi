namespace StajEvrakSistemi.Models;

/// <summary>
/// Admin'in kendine özgü tek alanı KurucuMu. Kalıtımın amacı rolü tip düzeyinde ayırmak;
/// admin işlemleri servis katmanında. AnaSayfa() User'daki abstract metodu override eder.
/// </summary>
public class Admin : User
{
    /// <summary>
    /// Kurucu admin (ilk kurulumda oluşan hesap): diğer adminleri pasif / aktif yapabilir.
    /// Kurucu kendisi pasif yapılamaz; böylece sistemde her zaman en az bir aktif admin kalır.
    /// </summary>
    public bool KurucuMu { get; private set; }

    public void KurucuYap() => KurucuMu = true;

    // EF Core için
    private Admin() { }

    public Admin(string kullaniciAdi, string email, string sifreHash)
        : base(kullaniciAdi, email, sifreHash, UserRole.Admin)
    {
    }

    /// <summary>Admin girişten sonra belge listesine gider.</summary>
    public override string AnaSayfa() => "/Admin/Belgeler";
}
