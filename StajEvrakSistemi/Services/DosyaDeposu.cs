using StajEvrakSistemi.Models;

namespace StajEvrakSistemi.Services;

/// <summary>Yüklenen belge dosyalarının saklandığı yer (kontrol, kaydetme, silme, yol çözme).</summary>
public interface IDosyaDeposu
{
    /// <summary>Boyut, uzantı ve dosya imzası kontrolleri. Sorun yoksa null döner.</summary>
    string? Dogrula(IFormFile? dosya);

    /// <summary>Dosyayı benzersiz bir adla kaydeder; veritabanına yalnızca bu ad yazılır.</summary>
    Task<(string DosyaAdi, DosyaTuru Tur)> KaydetAsync(IFormFile dosya);

    /// <summary>Veritabanındaki addan dosyanın diskteki tam yolu.</summary>
    string TamYol(string kayitliAd);

    void Sil(string kayitliAd);
}

/// <summary>
/// Dosyalar "Depolama:Klasor" ayarındaki klasörde (varsayılan: proje içinde uploads/) tutulur.
/// Veritabanına tam yol değil sadece dosya adı yazılır; proje taşınsa ya da başka bilgisayarda açılsa da
/// belgelerin bağlantısı kopmaz. Klasör wwwroot dışında olduğu için dosyalar doğrudan URL ile açılamaz;
/// yetki kontrolüyle BelgeController.Dosya üzerinden verilir.
/// </summary>
public class DosyaDeposu : IDosyaDeposu
{
    public const long MaxDosyaBoyutu = 10 * 1024 * 1024; // 10 MB

    private static readonly string[] IzinliUzantilar = { ".doc", ".docx", ".pdf", ".jpg", ".jpeg", ".png" };

    // Her dosya türünün ilk byte'ları ("sihirli sayı"). Uzantısı değiştirilmiş dosyaları yakalar.
    private static readonly Dictionary<string, byte[]> DosyaImzalari = new()
    {
        [".pdf"] = new byte[] { 0x25, 0x50, 0x44, 0x46 }, // %PDF
        [".docx"] = new byte[] { 0x50, 0x4B, 0x03, 0x04 }, // ZIP (docx aslında zip)
        [".doc"] = new byte[] { 0xD0, 0xCF, 0x11, 0xE0 }, // eski Word
        [".jpg"] = new byte[] { 0xFF, 0xD8, 0xFF },
        [".jpeg"] = new byte[] { 0xFF, 0xD8, 0xFF },
        [".png"] = new byte[] { 0x89, 0x50, 0x4E, 0x47 }
    };

    private readonly string _klasor;

    public DosyaDeposu(IWebHostEnvironment env, IConfiguration ayarlar)
    {
        var klasor = ayarlar["Depolama:Klasor"];
        if (string.IsNullOrWhiteSpace(klasor)) klasor = "uploads";
        _klasor = Path.IsPathRooted(klasor) ? klasor : Path.Combine(env.ContentRootPath, klasor);
    }

    public string? Dogrula(IFormFile? dosya)
    {
        if (dosya == null || dosya.Length <= 0 || dosya.Length > MaxDosyaBoyutu)
        {
            return "Dosya boş ya da 10 MB'tan büyük";
        }

        var uzanti = Path.GetExtension(dosya.FileName).ToLowerInvariant();
        if (!IzinliUzantilar.Contains(uzanti))
        {
            return "Sadece Word (.doc, .docx), PDF, JPEG ve PNG dosyaları kabul edilir";
        }

        if (!ImzaGecerliMi(dosya, uzanti))
        {
            return "Dosyanın içeriği uzantısıyla uyuşmuyor";
        }

        return null;
    }

    public async Task<(string DosyaAdi, DosyaTuru Tur)> KaydetAsync(IFormFile dosya)
    {
        var uzanti = Path.GetExtension(dosya.FileName).ToLowerInvariant();
        Directory.CreateDirectory(_klasor); // klasör yoksa oluşturur, varsa bir şey yapmaz

        var ad = $"{Guid.NewGuid()}{uzanti}";
        await using (var akis = new FileStream(Path.Combine(_klasor, ad), FileMode.CreateNew))
        {
            await dosya.CopyToAsync(akis);
        }
        return (ad, TurBul(uzanti));
    }

    public string TamYol(string kayitliAd)
    {
        // Eski kayıtlarda tam yol olabilir; dosya hâlâ oradaysa o kullanılır.
        if (Path.IsPathRooted(kayitliAd) && File.Exists(kayitliAd))
        {
            return kayitliAd;
        }
        // GetFileName: "..\..\" gibi klasör dışına çıkma girişimlerini de keser
        return Path.Combine(_klasor, Path.GetFileName(kayitliAd));
    }

    public void Sil(string kayitliAd)
    {
        var yol = TamYol(kayitliAd);
        if (File.Exists(yol))
        {
            File.Delete(yol);
        }
    }

    public static DosyaTuru TurBul(string uzanti) => uzanti.ToLowerInvariant() switch
    {
        ".doc" => DosyaTuru.Doc,
        ".docx" => DosyaTuru.Docx,
        ".pdf" => DosyaTuru.Pdf,
        ".png" => DosyaTuru.Png,
        _ => DosyaTuru.Jpeg // .jpg ve .jpeg
    };

    /// <summary>Tarayıcıya gönderilirken içerik türü; PDF ve resimler tarayıcıda açılır, Word indirilir.</summary>
    public static (string IcerikTuru, bool TarayicidaAcilir) IcerikTuru(DosyaTuru tur) => tur switch
    {
        DosyaTuru.Pdf => ("application/pdf", true),
        DosyaTuru.Jpeg => ("image/jpeg", true),
        DosyaTuru.Png => ("image/png", true),
        DosyaTuru.Docx => ("application/vnd.openxmlformats-officedocument.wordprocessingml.document", false),
        _ => ("application/msword", false)
    };

    private static bool ImzaGecerliMi(IFormFile dosya, string uzanti)
    {
        if (!DosyaImzalari.TryGetValue(uzanti, out var beklenen))
        {
            return false;
        }

        var baslik = new byte[beklenen.Length];
        using var akis = dosya.OpenReadStream();
        var okunan = akis.Read(baslik, 0, baslik.Length);

        return okunan == beklenen.Length && baslik.SequenceEqual(beklenen);
    }
}
