using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using StajEvrakSistemi.Guvenlik;
using StajEvrakSistemi.Dtos;
using StajEvrakSistemi.Models;
using StajEvrakSistemi.Services;

namespace StajEvrakSistemi.Controllers;

/// <summary>Sadece Student rolündeki kullanıcılar erişebilir (Gereksinim 4.2).</summary>
[Authorize(Roles = nameof(UserRole.Student))]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)] // kişisel veri: sayfalar önbelleğe alınmaz
public class StudentController : Controller
{
    private readonly AuthService _auth;
    private readonly ProfilService _profil;
    private readonly DocumentService _belgeler;
    private readonly BelgeSorguService _sorgu;
    private readonly GoogleFormIntegrationService _googleForm;

    public StudentController(AuthService auth, ProfilService profil, DocumentService belgeler, BelgeSorguService sorgu,
        GoogleFormIntegrationService googleForm)
    {
        _googleForm = googleForm;
        _auth = auth;
        _profil = profil;
        _belgeler = belgeler;
        _sorgu = sorgu;
    }

    // ---------------- Profil ----------------

    [HttpGet]
    public async Task<IActionResult> Profil()
    {
        var ogrenci = await AktifOgrenci();
        return View(ogrenci);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ProfilKaydet(ProfilFormu form)
    {
        var ogrenci = await AktifOgrenci();
        var sonuc = await _profil.ProfilGuncelle(ogrenci.Id, form);
        TempData["Mesaj"] = sonuc.Mesaj;
        return RedirectToAction(nameof(Profil));
    }

    // ---------------- Evrak yükleme (dosya + staj formu aynı sayfada) ----------------

    [HttpGet]
    public IActionResult EvrakYukle() => View();

    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(HizSiniri.Yukleme)]
    public async Task<IActionResult> EvrakYukle(
        IFormFile dosya,
        [Bind(StajFormAlanlari)] StajBilgisi staj)
    {
        var ogrenci = await AktifOgrenci();
        var sonuc = await _belgeler.BelgeYukle(dosya, staj, ogrenci);
        if (!sonuc.Basarili || sonuc.Belge is null)
        {
            // Geçersiz format / uzantı uyarısı (Gereksinim 4.4)
            ModelState.AddModelError(string.Empty, sonuc.Mesaj);
            return View(staj);
        }

        return RedirectToAction(nameof(Rapor), new { documentId = sonuc.Belge.Id });
    }

    [HttpGet]
    public async Task<IActionResult> StajBilgisiDuzelt(int documentId)
    {
        var detay = await KendiBelgesininDetayi(documentId);
        if (detay is null)
        {
            return NotFound();
        }

        // Sadece Hatalı/Eksik belge düzeltilebilir; diğerlerinde form hiç açılmaz.
        if (detay.Belge.Durum != DocumentDurum.HataliEksik)
        {
            TempData["Mesaj"] = $"\"{detay.Belge.Durum.GorunenAd()}\" durumundaki belgenin bilgileri düzeltilemez.";
            return RedirectToAction(nameof(Rapor), new { documentId });
        }
        return View(detay.StajBilgisi);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> StajBilgisiDuzelt(int documentId, [Bind(StajFormAlanlari)] StajBilgisi staj)
    {
        var ogrenci = await AktifOgrenci();
        var sonuc = await _belgeler.StajBilgisiDuzelt(documentId, staj, ogrenci);
        TempData["Mesaj"] = sonuc.Mesaj;
        return RedirectToAction(nameof(Rapor), new { documentId });
    }

    /// <summary>
    /// Öğrenci belgesinin dosyasını değiştirir (Onaylandı dahil, Tamamlandı hariç).
    /// İkinci doğrulama: işlemden önce şifre tekrar sorulur.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(HizSiniri.Yukleme)]
    public async Task<IActionResult> BelgeDegistir(BelgeDegistirFormu form, IFormFile dosya)
    {
        var ogrenci = await AktifOgrenci();

        if (!ModelState.IsValid)
        {
            TempData["Mesaj"] = ModelState.Values.SelectMany(v => v.Errors).First().ErrorMessage;
            return RedirectToAction(nameof(Rapor), new { documentId = form.DocumentId });
        }

        if (!_auth.SifreDogruMu(ogrenci, form.Sifre))
        {
            TempData["Mesaj"] = "Şifre hatalı, belge değiştirilmedi";
            return RedirectToAction(nameof(Rapor), new { documentId = form.DocumentId });
        }

        var sonuc = await _belgeler.BelgeDegistir(form.DocumentId, dosya, form.Neden, ogrenci);
        TempData["Mesaj"] = sonuc.Mesaj;
        return RedirectToAction(nameof(Rapor), new { documentId = form.DocumentId });
    }

    // ---------------- Belgeler ve rapor ----------------

    [HttpGet]
    public async Task<IActionResult> Belgelerim()
    {
        var ogrenci = await AktifOgrenci();
        var belgeler = await _sorgu.OgrencininBelgeleri(ogrenci.Id);
        return View(belgeler);
    }

    [HttpGet]
    public async Task<IActionResult> Rapor(int documentId)
    {
        var detay = await KendiBelgesininDetayi(documentId);
        if (detay is null)
        {
            return NotFound();
        }
        return View(detay);
    }

    /// <summary>
    /// Gereksinim 4.6: Google Form adresini kaydeder. Adres önce biçim olarak, sonra formun gerçekten
    /// açıldığı (giriş istemediği) kontrol edilerek doğrulanır; geçersizse pop-up uyarı gösterilir.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GoogleFormUrlKaydet(string? url)
    {
        var ogrenci = await AktifOgrenci();

        if (string.IsNullOrWhiteSpace(url))
        {
            await _profil.GoogleFormUrlKaydet(ogrenci.Id, null);
            TempData["Mesaj"] = "Google Form adresi silindi.";
            return RedirectToAction(nameof(Profil));
        }

        var (gecerli, mesaj, tamAdres) = await _googleForm.UrlDogrulaAsync(url, HttpContext.RequestAborted);
        if (!gecerli)
        {
            TempData["PopupBaslik"] = "Google Form adresi geçersiz";
            TempData["Popup"] = mesaj;
            TempData["GoogleFormUrl"] = url; // kutudaki yazı kaybolmasın
            return RedirectToAction(nameof(Profil));
        }

        await _profil.GoogleFormUrlKaydet(ogrenci.Id, tamAdres); // kısa bağlantı verildiyse tam adresi saklanır
        TempData["Mesaj"] = "Google Form adresi kaydedildi. " + mesaj;
        return RedirectToAction(nameof(Profil));
    }

    // ---------------- Yardımcılar ----------------

    // Overposting önlemi: formdan sadece bu alanlar alınır (Id, DocumentId alınmaz).
    private const string StajFormAlanlari =
        "Ek16TeslimYili,StajBaslangic,StajBitis,CalisilanGunler,IsyeriAdi,IsyeriAdresi," +
        "IsyeriTelefon,IsyeriEmail,MuhendisSayisi,MuhendisBolumu";

    private async Task<Student> AktifOgrenci()
    {
        var kullanici = await _auth.AktifKullaniciGetir();
        return kullanici as Student
            ?? throw new UnauthorizedAccessException("Giriş yapan kullanıcı öğrenci değil.");
    }

    /// <summary>Öğrenci sadece kendi belgesini görebilir.</summary>
    private async Task<BelgeDetay?> KendiBelgesininDetayi(int documentId)
    {
        var ogrenci = await AktifOgrenci();
        var detay = await _sorgu.DetayGetir(documentId);
        return detay is not null && detay.Belge.StudentId == ogrenci.Id ? detay : null;
    }
}
