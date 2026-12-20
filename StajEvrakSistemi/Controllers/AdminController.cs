using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StajEvrakSistemi.Dtos;
using StajEvrakSistemi.Models;
using StajEvrakSistemi.Services;

namespace StajEvrakSistemi.Controllers;

/// <summary>Sadece Admin rolündeki kullanıcılar erişebilir (Gereksinim 4.2 / 4.7).</summary>
[Authorize(Roles = nameof(UserRole.Admin))]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)] // kişisel veri: sayfalar ve indirmeler önbelleğe alınmaz
public class AdminController : Controller
{
    private readonly AuthService _auth;
    private readonly BelgeSorguService _sorgu;
    private readonly DocumentService _belgeler;
    private readonly DatasetImportService _veriSeti;
    private readonly Ek17Generator _ek17;
    private readonly AdminLogService _log;

    public AdminController(AuthService auth, BelgeSorguService sorgu, DocumentService belgeler,
        DatasetImportService veriSeti, Ek17Generator ek17, AdminLogService log)
    {
        _log = log;
        _auth = auth;
        _sorgu = sorgu;
        _belgeler = belgeler;
        _veriSeti = veriSeti;
        _ek17 = ek17;
    }

    // ---------------- Listeleme ----------------

    [HttpGet]
    public async Task<IActionResult> Belgeler([FromQuery] BelgeFiltresi filtre)
    {
        ViewData["Filtre"] = filtre;
        return View(await _sorgu.SayfaGetir(filtre));
    }

    /// <summary>Filtreye uyan belgeleri Excel'de açılabilen CSV olarak indirir.</summary>
    [HttpGet]
    public async Task<IActionResult> BelgelerCsv([FromQuery] BelgeFiltresi filtre)
    {
        var belgeler = await _sorgu.Listele(filtre);
        var csv = RaporCsv.Olustur(belgeler);
        await _log.KaydetAsync(await AktifAdmin(), AdminIslemTuru.CsvIndirildi,
            aciklama: $"{belgeler.Count} belge{(filtre.BosMu ? "" : " (filtreli)")}");
        return File(csv, "text/csv; charset=utf-8", $"belgeler_{DateTime.Now:yyyyMMdd_HHmm}.csv");
    }

    /// <summary>Raporlar: durum, bölüm, sık hata, dosya türü, Google Form özeti (aynı filtrelerle).</summary>
    [HttpGet]
    public async Task<IActionResult> Raporlar([FromQuery] BelgeFiltresi filtre)
    {
        ViewData["Filtre"] = filtre;
        return View(await _sorgu.RaporHazirla(filtre));
    }

    [HttpGet]
    public async Task<IActionResult> Tamamlananlar(int? sayfa)
    {
        var belgeler = await _sorgu.TamamlananlariListele(sayfa);

        // Ek-17 listesi formundaki seçenekler
        var ek17 = await _sorgu.TamamlananlariAlanlariylaGetir();
        ViewBag.Bolumler = ek17.Select(Ek17Generator.BolumAdi).Distinct().OrderBy(b => b).ToList();
        ViewBag.OgretimYillari = ek17.Select(Ek17Generator.OgretimYili).OfType<string>()
            .Distinct().OrderByDescending(y => y).ToList();
        return View(belgeler);
    }

    [HttpGet]
    public async Task<IActionResult> BelgeDetay(int documentId)
    {
        var detay = await _sorgu.DetayGetir(documentId);
        if (detay is null)
        {
            return NotFound();
        }
        detay.IslemGecmisi = await _log.BelgeGecmisi(documentId);
        return View(detay);
    }

    // ---------------- Durum işlemleri ----------------

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Tamamla(int documentId)
    {
        var admin = await AktifAdmin();
        try
        {
            TempData["Mesaj"] = await _belgeler.Tamamla(documentId, admin);
        }
        catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
        {
            // Kural ihlali (örn. onaylanmamış belge) 500 hata sayfası yerine mesaj olarak gösterilir
            TempData["Mesaj"] = ex.Message;
        }
        return RedirectToAction(nameof(BelgeDetay), new { documentId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DurumGuncelle(int documentId, DocumentDurum durum)
    {
        var admin = await AktifAdmin();
        try
        {
            await _belgeler.DurumGuncelle(documentId, durum, admin);
            TempData["Mesaj"] = "Belge durumu güncellendi.";
        }
        catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
        {
            TempData["Mesaj"] = ex.Message;
        }
        return RedirectToAction(nameof(BelgeDetay), new { documentId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> BelgeSil(int documentId)
    {
        var admin = await AktifAdmin();
        try
        {
            await _belgeler.Sil(documentId, admin);
            TempData["Mesaj"] = "Belge silindi.";
        }
        catch (InvalidOperationException ex)
        {
            // Eşzamanlı değişiklik: belge silinmedi, detayda kalınır
            TempData["Mesaj"] = ex.Message;
            return RedirectToAction(nameof(BelgeDetay), new { documentId });
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or KeyNotFoundException)
        {
            TempData["Mesaj"] = ex.Message;
        }
        return RedirectToAction(nameof(Belgeler));
    }

    // ---------------- Veri seti ----------------

    [HttpGet]
    public IActionResult VeriSetiYukle() => View();

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> VeriSetiYukle(IFormFile dosya)
    {
        var sonuc = await _veriSeti.ExceldenAktar(dosya);
        await _log.KaydetAsync(await AktifAdmin(), AdminIslemTuru.VeriSetiYuklendi,
            aciklama: $"{dosya?.FileName}: {sonuc.EklenenSayisi} kayıt eklendi, {sonuc.AtlananSayisi} atlandı");
        return View(sonuc);
    }

    // ---------------- Yöneticiler (admin hesabı oluşturma) ----------------

    [HttpGet]
    public IActionResult Yoneticiler()
    {
        ViewBag.Adminler = _auth.Adminler();
        return View(new AdminFormu());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Yoneticiler(AdminFormu form)
    {
        if (ModelState.IsValid)
        {
            var sonuc = await _auth.AdminOlustur(await AktifAdmin(), form);
            if (sonuc.Basarili)
            {
                TempData["Mesaj"] = sonuc.Mesaj;
                return RedirectToAction(nameof(Yoneticiler)); // PRG: yenileyince form tekrar gönderilmesin
            }
            ModelState.AddModelError(string.Empty, sonuc.Mesaj);
        }

        // Hatalıysa şifre alanlarını boşalt (sayfada şifre geri yazılmasın)
        form.Sifre = form.SifreTekrar = form.MevcutSifre = string.Empty;
        ViewBag.Adminler = _auth.Adminler();
        return View(form);
    }

    // ---------------- Raporlar, Ek-17, Google Form, yöneticiler ----------------

    /// <summary>
    /// Tek öğrencilik Ek-17 (Staj Başvuru Listesi): belge detayından, yalnızca bu öğrencinin satırıyla.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Ek17(int documentId)
    {
        var detay = await _sorgu.DetayGetir(documentId);
        if (detay is null)
        {
            return NotFound();
        }

        try
        {
            var dosya = _ek17.Olustur(new[] { detay.Belge }, new Ek17Secenekleri());
            var ad = Ek17Generator.DosyaAdi(detay.Belge.Student?.OgrenciNo ?? detay.Belge.Id.ToString(), null);
            await _log.KaydetAsync(await AktifAdmin(), AdminIslemTuru.Ek17Indirildi, detay.Belge, "Tek öğrencilik liste");
            return File(dosya, XlsxMime, ad);
        }
        catch (InvalidOperationException ex)
        {
            TempData["Mesaj"] = ex.Message;
            return RedirectToAction(nameof(BelgeDetay), new { documentId });
        }
    }

    /// <summary>
    /// Ek-17 (MF-OGR-EK-17) Staj Başvuru Listesi: tamamlanmış belgelerden, seçilen bölüm ve öğretim yılı için
    /// Excel listesi. Bölüm seçilmezse her bölüm ayrı sayfada.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Ek17Liste(string? bolum, string? ogretimYili, string? duzenleyen, string? telefon)
    {
        var belgeler = (await _sorgu.TamamlananlariAlanlariylaGetir())
            .Where(b => string.IsNullOrWhiteSpace(bolum) || Ek17Generator.BolumAdi(b) == bolum)
            .Where(b => string.IsNullOrWhiteSpace(ogretimYili) || Ek17Generator.OgretimYili(b) == ogretimYili)
            .ToList();
        if (belgeler.Count == 0)
        {
            TempData["Mesaj"] = "Seçilen bölüm / öğretim yılı için tamamlanmış belge yok.";
            return RedirectToAction(nameof(Tamamlananlar));
        }

        var secenekler = new Ek17Secenekleri
        {
            OgretimYili = ogretimYili,
            Duzenleyen = duzenleyen?.Trim(),
            Telefon = telefon?.Trim()
        };
        var dosya = _ek17.Olustur(belgeler, secenekler);
        await _log.KaydetAsync(await AktifAdmin(), AdminIslemTuru.Ek17Indirildi,
            aciklama: $"{(string.IsNullOrWhiteSpace(bolum) ? "Tüm bölümler" : bolum)}, " +
                      $"{(string.IsNullOrWhiteSpace(ogretimYili) ? "tüm yıllar" : ogretimYili)}, {belgeler.Count} belge");
        return File(dosya, XlsxMime, Ek17Generator.DosyaAdi(bolum, ogretimYili));
    }

    /// <summary>Tamamlanmış belgenin bilgilerini öğrencinin Google Form'una yeniden gönderir.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GoogleFormGonder(int documentId)
    {
        try
        {
            TempData["Mesaj"] = await _belgeler.GoogleFormaGonder(documentId, await AktifAdmin());
        }
        catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
        {
            TempData["Mesaj"] = ex.Message;
        }
        return RedirectToAction(nameof(BelgeDetay), new { documentId });
    }

    /// <summary>Kurucu admin başka bir admini pasif / aktif yapar (kendi şifresiyle).</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AdminDurumu(int adminId, bool aktif, string? mevcutSifre)
    {
        var sonuc = await _auth.AdminDurumuDegistir(await AktifAdmin(), adminId, aktif, mevcutSifre);
        TempData["Mesaj"] = sonuc.Mesaj;
        return RedirectToAction(nameof(Yoneticiler));
    }

    // ---------------- İşlem kayıtları (denetim izi) ----------------

    /// <summary>Admin işlemleri ve giriş denemeleri; filtreli, en yeni üstte.</summary>
    [HttpGet]
    public async Task<IActionResult> IslemKayitlari([FromQuery] IslemKaydiFiltresi filtre)
    {
        return View(await _log.Listele(filtre));
    }

    private const string XlsxMime = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    // ---------------- Yardımcılar ----------------

    private async Task<Admin> AktifAdmin()
    {
        var kullanici = await _auth.AktifKullaniciGetir();
        return kullanici as Admin
            ?? throw new UnauthorizedAccessException("Giriş yapan kullanıcı admin değil.");
    }
}
