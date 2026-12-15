using StajEvrakSistemi.Models;

namespace StajEvrakSistemi.Dtos;

/// <summary>Kayıt, profil güncelleme gibi basit işlemlerin sonucu.</summary>
public class IslemSonucu
{
    public bool Basarili { get; set; }
    public string Mesaj { get; set; } = string.Empty;

    public static IslemSonucu Ok(string mesaj = "") => new() { Basarili = true, Mesaj = mesaj };
    public static IslemSonucu Hata(string mesaj) => new() { Basarili = false, Mesaj = mesaj };
}

/// <summary>"Şifre yanlış" ile "hesap kilitli" farklı mesajlar gösterebilmek için.</summary>
public class GirisSonucu
{
    public bool Basarili { get; set; }
    public string Mesaj { get; set; } = string.Empty;
    public User? Kullanici { get; set; }
}

public class YuklemeSonucu
{
    public bool Basarili { get; set; }
    public string Mesaj { get; set; } = string.Empty;
    public Document? Belge { get; set; }
}

public class ImportSonucu
{
    public int EklenenSayisi { get; set; }
    public int AtlananSayisi { get; set; }
    public List<string> Hatalar { get; set; } = new();
}

/// <summary>Admin belge listesindeki filtre alanları. Boş bırakılan alan filtrelenmez.</summary>
public class BelgeFiltresi
{
    public DocumentDurum? Durum { get; set; }
    public string? OgrenciNo { get; set; }
    public string? Bolum { get; set; }
    public DateTime? BaslangicTarihi { get; set; }
    public DateTime? BitisTarihi { get; set; }

    /// <summary>Ad soyadda geçen metin</summary>
    public string? AdSoyad { get; set; }
    public DosyaTuru? DosyaTuru { get; set; }

    /// <summary>Belgede bu türden en az bir bulgu olsun (örn. Uyusmazlik, FormatHatasi)</summary>
    public IssueTuru? BulguTuru { get; set; }

    /// <summary>true: forma gönderildi, false: gönderilmedi / başarısız</summary>
    public bool? GoogleForm { get; set; }

    /// <summary>Liste sayfası (1'den başlar); filtre değil, BosMu'ya katılmaz</summary>
    public int? Sayfa { get; set; }

    public bool BosMu =>
        Durum == null && string.IsNullOrWhiteSpace(OgrenciNo) && string.IsNullOrWhiteSpace(Bolum) &&
        BaslangicTarihi == null && BitisTarihi == null && string.IsNullOrWhiteSpace(AdSoyad) &&
        DosyaTuru == null && BulguTuru == null && GoogleForm == null;
}

/// <summary>Admin rapor sayfasının özeti (Final: raporlar ve veri filtreleme).</summary>
public class RaporOzeti
{
    public int Toplam { get; set; }
    public Dictionary<DocumentDurum, int> Durumlar { get; set; } = new();
    public List<BolumSatiri> Bolumler { get; set; } = new();
    public List<BulguSatiri> SikBulgular { get; set; } = new();
    public Dictionary<DosyaTuru, int> DosyaTurleri { get; set; } = new();
    public int OcrIleOkunan { get; set; }
    public int OnaydanSonraDegisen { get; set; }
    public int GoogleFormGonderilen { get; set; }
    public int GoogleFormBasarisiz { get; set; }
    public List<GunSatiri> GunlukYukleme { get; set; } = new();
    public double OnayOrani => Toplam == 0 ? 0 :
        100.0 * (Durumlar.GetValueOrDefault(DocumentDurum.Onaylandi) + Durumlar.GetValueOrDefault(DocumentDurum.Tamamlandi)) / Toplam;
}

public record BolumSatiri(string Bolum, int Toplam, int Hatali, int Onaylandi, int Tamamlandi);
public record BulguSatiri(string AlanAdi, IssueTuru Tur, int BelgeSayisi);
public record GunSatiri(DateTime Gun, int Sayi);

/// <summary>Belge detay / rapor sayfasında gösterilecek her şey.</summary>
public class BelgeDetay
{
    public Document Belge { get; set; } = null!;
    public StajBilgisi? StajBilgisi { get; set; }
    public List<OkunanAlan> OkunanAlanlar { get; set; } = new();
    public List<ValidationIssue> Hatalar { get; set; } = new();
    public List<ValidationIssue> VeriSetiFarklari { get; set; } = new();

    /// <summary>Bu belgeye adminlerin yaptığı işlemler (en yeni üstte)</summary>
    public List<AdminLog> IslemGecmisi { get; set; } = new();
}

/// <summary>Öğrencinin profil formunda girdiği kişisel bilgiler.</summary>
public class ProfilFormu
{
    public string AdSoyad { get; set; } = string.Empty;
    public string TcKimlikNo { get; set; } = string.Empty;
    public string Uyruk { get; set; } = string.Empty;
    public string OgrenciNo { get; set; } = string.Empty;
    public DateTime DogumTarihi { get; set; }
    public string Adres { get; set; } = string.Empty;
    public string Bolum { get; set; } = string.Empty;
    public string Telefon { get; set; } = string.Empty;
    public string SaglikYardimiStatusu { get; set; } = string.Empty;
    public int OncekiStajGunSayisi { get; set; }
}

/// <summary>
/// İşlem kayıtları sayfasının filtresi. Sekme "giris" ise giriş denemeleri, değilse admin işlemleri listelenir.
/// Boş bırakılan alan filtrelenmez.
/// </summary>
public class IslemKaydiFiltresi
{
    public string? Sekme { get; set; }

    /// <summary>Admin işlemlerinde adminin, giriş kayıtlarında denenen kullanıcı adı (içinde geçen)</summary>
    public string? KullaniciAdi { get; set; }
    public AdminIslemTuru? Islem { get; set; }
    public int? BelgeId { get; set; }

    /// <summary>Giriş kayıtlarında: true başarılı, false başarısız denemeler</summary>
    public bool? Basarili { get; set; }

    public DateTime? BaslangicTarihi { get; set; }
    public DateTime? BitisTarihi { get; set; }
    public int? Sayfa { get; set; }

    public bool GirisSekmesi => string.Equals(Sekme, "giris", StringComparison.OrdinalIgnoreCase);
}

/// <summary>İşlem kayıtları sayfasının modeli (seçili sekmeye göre biri dolu).</summary>
public class IslemKayitlari
{
    public IslemKaydiFiltresi Filtre { get; set; } = new();
    public SayfaliListe<AdminLog> AdminIslemleri { get; set; } = SayfaliListe<AdminLog>.Bos;
    public SayfaliListe<LoginLog> GirisDenemeleri { get; set; } = SayfaliListe<LoginLog>.Bos;

    /// <summary>Listedeki belge Id'lerinden hâlâ var olanlar (silinmiş belgeye bağlantı verilmez)</summary>
    public HashSet<int> MevcutBelgeler { get; set; } = new();
}
