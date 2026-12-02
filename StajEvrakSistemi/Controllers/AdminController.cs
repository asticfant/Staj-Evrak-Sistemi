using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StajEvrakSistemi.Dtos;
using StajEvrakSistemi.Models;
using StajEvrakSistemi.Services;

namespace StajEvrakSistemi.Controllers;

/// <summary>Sadece Admin rolündeki kullanıcılar erişebilir (Gereksinim 4.2 / 4.7).</summary>
[Authorize(Roles = nameof(UserRole.Admin))]
public class AdminController : Controller
{
    private readonly AuthService _auth;
    private readonly BelgeSorguService _sorgu;
    private readonly DocumentService _belgeler;
    private readonly DatasetImportService _veriSeti;
    private readonly Ek17Generator _ek17;

    public AdminController(AuthService auth, BelgeSorguService sorgu, DocumentService belgeler,
        DatasetImportService veriSeti, Ek17Generator ek17)
    {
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
        var belgeler = await _sorgu.Listele(filtre);
        ViewData["Filtre"] = filtre;
        return View(belgeler);
    }

    /// <summary>Filtreye uyan belgeleri Excel'de açılabilen CSV olarak indirir.</summary>
    [HttpGet]
    public async Task<IActionResult> BelgelerCsv([FromQuery] BelgeFiltresi filtre)
    {
        var belgeler = await _sorgu.Listele(filtre);
        var csv = RaporCsv.Olustur(belgeler);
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
    public async Task<IActionResult> Tamamlananlar()
    {
        var belgeler = await _sorgu.TamamlananlariListele();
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

    // ---------------- Final ----------------

    /// <summary>Tamamlanmış belgenin Ek-17 (Staj Sicil Fişi) dosyasını indirir.</summary>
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
            var dosya = _ek17.Olustur(detay.Belge);
            return File(dosya, DocxMime, Ek17Generator.DosyaAdi(detay.Belge));
        }
        catch (InvalidOperationException ex)
        {
            TempData["Mesaj"] = ex.Message;
            return RedirectToAction(nameof(BelgeDetay), new { documentId });
        }
    }

    /// <summary>Bütün tamamlanmış belgelerin Ek-17'leri tek ZIP dosyasında.</summary>
    [HttpGet]
    public async Task<IActionResult> Ek17Toplu()
    {
        var belgeler = await _sorgu.TamamlananlariAlanlariylaGetir();
        if (belgeler.Count == 0)
        {
            TempData["Mesaj"] = "Tamamlanmış belge yok.";
            return RedirectToAction(nameof(Tamamlananlar));
        }
        return File(_ek17.TopluOlustur(belgeler), "application/zip", $"Ek17_{DateTime.Now:yyyyMMdd}.zip");
    }

    /// <summary>Tamamlanmış belgenin bilgilerini öğrencinin Google Form'una yeniden gönderir.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GoogleFormGonder(int documentId)
    {
        try
        {
            TempData["Mesaj"] = await _belgeler.GoogleFormaGonder(documentId);
        }
        catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
        {
            TempData["Mesaj"] = ex.Message;
        }
        return RedirectToAction(nameof(BelgeDetay), new { documentId });
    }

    private const string DocxMime = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";

    // ---------------- Yardımcılar ----------------

    private async Task<Admin> AktifAdmin()
    {
        var kullanici = await _auth.AktifKullaniciGetir();
        return kullanici as Admin
            ?? throw new UnauthorizedAccessException("Giriş yapan kullanıcı admin değil.");
    }
}
