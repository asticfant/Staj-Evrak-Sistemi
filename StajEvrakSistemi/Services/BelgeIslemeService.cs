using Microsoft.EntityFrameworkCore;
using StajEvrakSistemi.Data;
using StajEvrakSistemi.Models;
using StajEvrakSistemi.Readers;

namespace StajEvrakSistemi.Services;

/// <summary>
/// Yüklenen belgeyi sırasıyla işler: oku -> kaydet -> karşılaştır -> durumu belirle.
/// Arka plan kuyruğundan (<see cref="BelgeKuyruguIsleyici"/>) çağrılır; istek beklemez.
/// </summary>
public class BelgeIslemeService
{
    private readonly AppDbContext _db;
    private readonly OkuyucuSecici _okuyucuSecici;
    private readonly KuralDenetimi _kurallar;
    private readonly ComparisonService _karsilastirma;
    private readonly IDosyaDeposu _depo;
    private readonly ILogger<BelgeIslemeService> _log;

    public BelgeIslemeService(AppDbContext db, OkuyucuSecici okuyucuSecici, ComparisonService karsilastirma, KuralDenetimi kurallar,
        IDosyaDeposu depo, ILogger<BelgeIslemeService> log)
    {
        _depo = depo;
        _log = log;
        _kurallar = kurallar;
        _db = db;
        _okuyucuSecici = okuyucuSecici;
        _karsilastirma = karsilastirma;
    }

    /// <summary>Kuyruktan gelen belge numarasıyla: belgeyi yükler ve işler. Belge bu arada silindiyse bir şey yapmaz.</summary>
    public async Task Isle(int documentId)
    {
        var belge = await _db.Documents
            .Include(d => d.Student)
            .Include(d => d.StajBilgisi)
            .Include(d => d.OkunanAlanlar)
            .Include(d => d.Hatalar)
            .FirstOrDefaultAsync(d => d.Id == documentId);

        if (belge is null || !belge.IslemBekliyor)
        {
            return;
        }

        var sure = System.Diagnostics.Stopwatch.StartNew();
        await Isle(belge);
        _log.LogInformation("Belge {Belge} işlendi: {Durum}, {Bulgu} bulgu, {Sure} ms",
            belge.Id, belge.Durum, belge.Hatalar.Count, sure.ElapsedMilliseconds);
    }

    public async Task Isle(Document document)
    {
        // Sonuç ne olursa olsun belge artık "okunuyor" görünmesin (her SaveChanges'tan önce)
        document.IslemBitti();

        // Öğrenci ve staj bilgisi yüklü değilse getir (karşılaştırma ikisine de bakar)
        if (document.Student == null)
        {
            await _db.Entry(document).Reference(d => d.Student).LoadAsync();
        }
        if (document.StajBilgisi == null)
        {
            await _db.Entry(document).Reference(d => d.StajBilgisi).LoadAsync();
        }

        // 1) Yeni yüklenen belge kontrole alınır (yeniden kontrolde zaten Inceleniyor'dadır)
        if (document.Durum == DocumentDurum.Yuklendi)
        {
            document.IncelemeyeAl();
        }

        // 2) Dosya türüne uygun okuyucu
        var okuyucu = _okuyucuSecici.Sec(document.DosyaTuru);
        if (okuyucu == null)
        {
            // Eski Word (.doc) için okuyucu yok: belge İnceleniyor'da kalır, admin elle inceler
            document.Hatalar.Add(new ValidationIssue
            {
                AlanAdi = "Belge",
                Tur = IssueTuru.Okunamadi,
                Mesaj = "Eski Word (.doc) formatı otomatik okunamıyor, belge admin incelemesine alındı."
            });
            await _db.SaveChangesAsync();
            return;
        }

        // 3) Oku ve okunan alanları kaydet
        Dictionary<string, string> alanlar;
        try
        {
            alanlar = okuyucu.Oku(_depo.TamYol(document.DosyaYolu));
        }
        catch (Exception ex) when (ex is not NotSupportedException)
        {
            // Sebebi kullanıcıya değil kayda: hangi belge, hangi okuyucu, hangi hata
            _log.LogWarning(ex, "Belge {Belge} okunamadı ({Okuyucu}, {Dosya})",
                document.Id, okuyucu.GetType().Name, document.DosyaYolu);
            // Bozuk / şifreli dosya: belge Inceleniyor'da kalır
            document.Hatalar.Add(new ValidationIssue
            {
                AlanAdi = "Belge",
                Tur = IssueTuru.Okunamadi,
                Mesaj = "Belge okunamadı: dosya bozuk olabilir"
            });
            await _db.SaveChangesAsync();
            return;
        }

        if (alanlar.Count == 0)
        {
            _log.LogInformation("Belge {Belge}: Ek-16 alanı bulunamadı ({Tur})", document.Id, document.DosyaTuru);
            // Hiç alan bulunamadı: farklı şablon ya da okunamayacak kadar bozuk görüntü; admin elle inceler
            document.Hatalar.Add(new ValidationIssue
            {
                AlanAdi = "Belge",
                Tur = IssueTuru.Okunamadi,
                Mesaj = "Belgede Ek-16 alanı bulunamadı (taranmış belge ya da farklı bir şablon olabilir)"
            });
            await _db.SaveChangesAsync();
            return;
        }

        document.OkunanAlanlar = alanlar
            .Select(a => new OkunanAlan { AlanAdi = a.Key, Deger = a.Value })
            .ToList();

        // 4-6) Karşılaştırma + Bölüm 6 kuralları → bulgular ve sonuç
        var teslim = document.SonDegisiklikTarihi ?? document.YuklenmeTarihi;
        var (hatalar, hatali) = Degerlendir(_karsilastirma, _kurallar, alanlar, document.Student!, document.StajBilgisi!,
            document.OkunanAlanlar, teslim.ToLocalTime());
        document.Hatalar = hatalar;

        if (hatali)
        {
            document.HataliOlarakIsaretle();
        }
        else
        {
            document.Onayla();
        }

        // 7) Kaydet
        await _db.SaveChangesAsync();
    }

    /// <summary>
    /// Okunan alanları değerlendirir (veritabanına dokunmaz; birim testleri de bunu kullanır):
    /// 1) öğrencinin girdiği bilgilerle karşılaştırma, 2) Bölüm 6 kuralları (biçim, kimlik, tarihler, onay/imza,
    /// mühendis sayısı; karşılaştırmanın zaten bildirdiği alan + tür tekrar yazılmaz), 3) sonuç:
    /// uyuşmazlık, boş alan ya da kural ihlali varsa Hatalı/Eksik, yoksa Onaylandı (uyarılar engellemez).
    /// </summary>
    public static (List<ValidationIssue> Bulgular, bool Hatali) Degerlendir(ComparisonService karsilastirma, KuralDenetimi kurallar,
        Dictionary<string, string> alanlar, Student ogrenci, StajBilgisi staj, List<OkunanAlan> okunanAlanlar, DateTime teslim)
    {
        var hatalar = karsilastirma.FormIleKarsilastir(ogrenci, staj, okunanAlanlar);
        var kuralBulgulari = kurallar.Denetle(alanlar, ogrenci, staj, teslim);
        var ocr = alanlar.GetValueOrDefault(Ek16Alanlari.OkumaYontemi) == "OCR";
        var uyusan = karsilastirma.UyusanAlanlar(ogrenci, staj, okunanAlanlar);
        hatalar = KuralDenetimi.Birlestir(hatalar, kuralBulgulari, ocr, uyusan);

        var hatali = hatalar.Any(h => h.Tur is IssueTuru.Uyusmazlik or IssueTuru.BosAlan or IssueTuru.FormatHatasi);
        return (hatalar, hatali);
    }
}
