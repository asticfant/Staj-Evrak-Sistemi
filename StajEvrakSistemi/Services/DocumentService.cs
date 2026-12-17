using Microsoft.EntityFrameworkCore;
using StajEvrakSistemi.Data;
using StajEvrakSistemi.Dtos;
using StajEvrakSistemi.Models;

namespace StajEvrakSistemi.Services;

/// <summary>
/// Gereksinim 4.4 ve 5 – belge yükleme, düzeltme, değiştirme ve admin durum işlemleri.
///
/// Dosya kontrolü ve saklama <see cref="IDosyaDeposu"/>'nda. Uzun süren işler (okuma / OCR ve Google Form)
/// burada yapılmaz: belge kaydedilip <see cref="IBelgeKuyrugu"/>'na bırakılır, istek hemen döner.
/// </summary>
public class DocumentService
{
    public const string EszamanlilikMesaji =
        "Belge bu sırada başka biri tarafından değiştirildi. Sayfayı yenileyip tekrar deneyin.";

    private readonly AppDbContext _db;
    private readonly IDosyaDeposu _depo;
    private readonly IBelgeKuyrugu _kuyruk;
    private readonly AdminLogService _islemKaydi;
    private readonly ILogger<DocumentService> _log;

    public DocumentService(AppDbContext db, IDosyaDeposu depo, IBelgeKuyrugu kuyruk, AdminLogService islemKaydi,
        ILogger<DocumentService> log)
    {
        _db = db;
        _depo = depo;
        _kuyruk = kuyruk;
        _islemKaydi = islemKaydi;
        _log = log;
    }

    // ---------------- Öğrenci işlemleri ----------------

    /// <summary>
    /// Öğrencinin Ek-16 belgesini staj formuyla birlikte yükler.
    /// Profil eksikse, dosya boş/büyükse, uzantı veya içerik uygun değilse reddeder.
    /// Belge kaydedilir ve okunmak üzere kuyruğa alınır; sonuç birkaç saniye içinde rapor sayfasında görünür.
    /// </summary>
    public async Task<YuklemeSonucu> BelgeYukle(IFormFile dosya, StajBilgisi staj, Student student)
    {
        // 0) Profil dolu mu? (Karşılaştırma profil bilgilerine dayanıyor)
        if (!student.ProfilTamamMi())
        {
            return Hata("Belge yüklemeden önce profil bilgilerinizi doldurun");
        }

        // 1) Staj formu ve dosya kontrolleri (tarayıcıdaki kontroller atlanabilir; sunucuda tekrar)
        var formHatasi = StajFormuHatasi(staj);
        if (formHatasi != null)
        {
            return Hata(formHatasi);
        }

        var dosyaHatasi = _depo.Dogrula(dosya);
        if (dosyaHatasi != null)
        {
            return Hata(dosyaHatasi);
        }

        // 2) Dosyayı benzersiz bir adla sakla
        var (dosyaAdi, tur) = await _depo.KaydetAsync(dosya);

        // 3) Veritabanına belge kaydı (+ staj bilgisi aynı anda)
        var belge = new Document
        {
            StudentId = student.Id,
            DosyaYolu = dosyaAdi,
            DosyaTuru = tur,
            StajBilgisi = staj
        };
        belge.IslemeAl();

        _db.Documents.Add(belge);
        await _db.SaveChangesAsync();

        // 4) Okuma → karşılaştırma → durum arka planda
        _kuyruk.Ekle(new KuyrukIsi(KuyrukIsTuru.BelgeIsle, belge.Id));
        _log.LogInformation("Belge {Belge} yüklendi ({Tur}), okuma kuyruğa alındı", belge.Id, tur);

        return new YuklemeSonucu { Basarili = true, Mesaj = "Belge yüklendi, okunuyor", Belge = belge };
    }

    /// <summary>
    /// Hatalı/Eksik belgenin staj bilgilerini düzeltir ve belgeyi yeniden kontrole sokar.
    /// Öğrenci sadece kendi belgesini düzeltebilir.
    /// </summary>
    public async Task<YuklemeSonucu> StajBilgisiDuzelt(int documentId, StajBilgisi staj, Student student)
    {
        var belge = await _db.Documents
            .Include(d => d.StajBilgisi)
            .Include(d => d.Hatalar)
            .Include(d => d.OkunanAlanlar)
            .FirstOrDefaultAsync(d => d.Id == documentId);

        if (belge == null || belge.StudentId != student.Id)
        {
            return Hata("Belge bulunamadı");
        }

        if (belge.Durum != DocumentDurum.HataliEksik)
        {
            return Hata("Sadece Hatalı/Eksik durumundaki belgenin bilgileri düzeltilebilir");
        }

        var formHatasi = StajFormuHatasi(staj);
        if (formHatasi != null)
        {
            return Hata(formHatasi);
        }

        // Yeni bilgileri mevcut kayda kopyala
        var mevcut = belge.StajBilgisi!;
        mevcut.Ek16TeslimYili = staj.Ek16TeslimYili;
        mevcut.StajBaslangic = staj.StajBaslangic;
        mevcut.StajBitis = staj.StajBitis;
        mevcut.CalisilanGunler = staj.CalisilanGunler;
        mevcut.IsyeriAdi = staj.IsyeriAdi;
        mevcut.IsyeriAdresi = staj.IsyeriAdresi;
        mevcut.IsyeriTelefon = staj.IsyeriTelefon;
        mevcut.IsyeriEmail = staj.IsyeriEmail;
        mevcut.MuhendisSayisi = staj.MuhendisSayisi;
        mevcut.MuhendisBolumu = staj.MuhendisBolumu;

        // Eski sonuçları temizle, belgeyi tekrar kontrole al
        _db.ValidationIssues.RemoveRange(belge.Hatalar);
        _db.OkunanAlanlar.RemoveRange(belge.OkunanAlanlar);
        belge.YenidenKontrolEt();
        belge.IslemeAl();

        if (!await EszamanliKaydet())
        {
            return Hata(EszamanlilikMesaji);
        }

        _kuyruk.Ekle(new KuyrukIsi(KuyrukIsTuru.BelgeIsle, belge.Id));
        return new YuklemeSonucu { Basarili = true, Mesaj = "Bilgiler güncellendi, belge yeniden kontrol ediliyor", Belge = belge };
    }

    /// <summary>
    /// Öğrenci belgesini yeni dosyayla değiştirir (Onaylandı belge dahil, Tamamlandı hariç).
    /// Şifre kontrolü (ikinci doğrulama) controller'da AuthService ile yapılır.
    /// Yeni dosya baştan okunur ve karşılaştırılır; eski dosya silinir.
    /// </summary>
    public async Task<YuklemeSonucu> BelgeDegistir(int documentId, IFormFile dosya, string neden, Student student)
    {
        var belge = await _db.Documents
            .Include(d => d.StajBilgisi)
            .Include(d => d.Hatalar)
            .Include(d => d.OkunanAlanlar)
            .FirstOrDefaultAsync(d => d.Id == documentId);

        if (belge == null || belge.StudentId != student.Id)
        {
            return Hata("Belge bulunamadı");
        }

        if (!belge.DegistirilebilirMi(student.Rol))
        {
            return Hata("Tamamlanmış belge değiştirilemez; değişiklik için admin ile iletişime geçin");
        }

        var dosyaHatasi = _depo.Dogrula(dosya);
        if (dosyaHatasi != null)
        {
            return Hata(dosyaHatasi);
        }

        var eskiDosya = belge.DosyaYolu;
        var (yeniDosya, tur) = await _depo.KaydetAsync(dosya);

        // Eski sonuçları temizle, yeni dosyayı belgeye bağla (durum: İnceleniyor)
        _db.ValidationIssues.RemoveRange(belge.Hatalar);
        _db.OkunanAlanlar.RemoveRange(belge.OkunanAlanlar);
        belge.Hatalar = new List<ValidationIssue>();
        belge.OkunanAlanlar = new List<OkunanAlan>();
        belge.DosyaDegistir(yeniDosya, tur, neden.Trim());
        belge.IslemeAl();

        if (!await EszamanliKaydet())
        {
            _depo.Sil(yeniDosya); // kaydedilemeyen yeni dosya boşta kalmasın
            return Hata(EszamanlilikMesaji);
        }

        _depo.Sil(eskiDosya);
        _kuyruk.Ekle(new KuyrukIsi(KuyrukIsTuru.BelgeIsle, belge.Id));

        return new YuklemeSonucu { Basarili = true, Mesaj = "Belge değiştirildi, yeniden kontrol ediliyor", Belge = belge };
    }

    // ---------------- Admin işlemleri ----------------

    /// <summary>
    /// Admin onaylanmış belgeyi tamamlar (2. onay). Ardından öğrencinin Google Form'una gönderim kuyruğa alınır
    /// (Gereksinim 4.6). Gönderim başarısız olsa da belge Tamamlandı kalır; sonuç belgeye yazılır,
    /// geçici hatalarda kuyruk kendisi tekrar dener, admin de elle yeniden gönderebilir.
    /// </summary>
    public async Task<string> Tamamla(int documentId, Admin yapan)
    {
        var belge = await BelgeyiGetir(documentId);
        var eski = belge.Durum;
        belge.Tamamla(); // Onaylandı değilse Document hata fırlatır
        belge.GoogleFormSirayaAl();
        _islemKaydi.Ekle(yapan, AdminIslemTuru.BelgeTamamlandi, belge, $"{eski.GorunenAd()} → {belge.Durum.GorunenAd()}");
        await KaydetYaDaHata();

        _kuyruk.Ekle(new KuyrukIsi(KuyrukIsTuru.GoogleFormGonder, belge.Id, yapan.Id));
        return "Belge tamamlandı. Bilgiler öğrencinin Google Form'una gönderiliyor; sonuç birkaç saniye içinde bu sayfada görünür.";
    }

    /// <summary>Tamamlanmış belgenin bilgilerini Google Form'a yeniden gönderir (kuyruk üzerinden).</summary>
    public async Task<string> GoogleFormaGonder(int documentId, Admin yapan)
    {
        var belge = await BelgeyiGetir(documentId);
        if (belge.Durum != DocumentDurum.Tamamlandi)
        {
            throw new InvalidOperationException("Sadece tamamlanmış belge Google Form'a gönderilir.");
        }
        if (belge.GoogleFormBekliyorMu)
        {
            return "Bu belgenin gönderimi zaten sırada.";
        }

        belge.GoogleFormSirayaAl();
        await KaydetYaDaHata();

        _kuyruk.Ekle(new KuyrukIsi(KuyrukIsTuru.GoogleFormGonder, belge.Id, yapan.Id));
        return "Gönderim sıraya alındı; sonuç birkaç saniye içinde bu sayfada görünür.";
    }

    /// <summary>Admin'in elle durum değiştirmesi (Tamamlandı belgeler dahil).</summary>
    public async Task DurumGuncelle(int documentId, DocumentDurum yeniDurum, User yapan)
    {
        var belge = await BelgeyiGetir(documentId);

        // Elle değiştirmede de "sadece onaylanan belge tamamlanır" kuralı geçerli.
        // Admin okunamayan bir belgeyi inceleyip önce Onaylandı yapar, sonra Tamamla'ya basar.
        // Tamamlandı belgeyi geri almak (forum cevabı) serbest.
        if (yeniDurum == DocumentDurum.Tamamlandi && belge.Durum is not (DocumentDurum.Onaylandi or DocumentDurum.Tamamlandi))
        {
            throw new InvalidOperationException("Sadece onaylanmış belge tamamlanabilir.");
        }

        var eski = belge.Durum;
        belge.DurumAta(yeniDurum, yapan.Rol); // Admin değilse Document hata fırlatır

        // Menüden elle "Tamamlandı" seçilmesi de Tamamla butonu gibi Google Form gönderimini başlatır (4.6)
        var formaGonder = yeniDurum == DocumentDurum.Tamamlandi && eski != DocumentDurum.Tamamlandi;
        if (formaGonder)
        {
            belge.GoogleFormSirayaAl();
        }

        if (yapan is Admin admin && eski != yeniDurum)
        {
            _islemKaydi.Ekle(admin, AdminIslemTuru.DurumDegistirildi, belge, $"{eski.GorunenAd()} → {yeniDurum.GorunenAd()}");
        }
        await KaydetYaDaHata();

        if (formaGonder)
        {
            _kuyruk.Ekle(new KuyrukIsi(KuyrukIsTuru.GoogleFormGonder, belge.Id, (yapan as Admin)?.Id));
        }
    }

    /// <summary>
    /// Belgeyi ve dosyasını siler. Tamamlandı belgeyi sadece Admin silebilir;
    /// öğrenci sadece kendi belgesini silebilir.
    /// </summary>
    public async Task Sil(int documentId, User yapan)
    {
        var belge = await BelgeyiGetir(documentId);

        if (!belge.DegistirilebilirMi(yapan.Rol))
        {
            throw new UnauthorizedAccessException("Tamamlanmış belgeyi sadece Admin silebilir.");
        }

        if (yapan.Rol == UserRole.Student && belge.StudentId != yapan.Id)
        {
            throw new UnauthorizedAccessException("Başka bir öğrencinin belgesini silemezsiniz.");
        }

        // Log FK'sız: belge silinse de "kim neyi sildi" kalır
        if (yapan is Admin admin)
        {
            _islemKaydi.Ekle(admin, AdminIslemTuru.BelgeSilindi, belge,
                $"Durumu: {belge.Durum.GorunenAd()}, dosya: {belge.DosyaTuru.ToString().ToUpperInvariant()}");
        }

        // StajBilgisi, OkunanAlanlar ve Hatalar cascade ile birlikte silinir; dosya kayıt silindikten sonra
        var dosya = belge.DosyaYolu;
        _db.Documents.Remove(belge);
        await KaydetYaDaHata();
        _depo.Sil(dosya);
    }

    // ---------------- Yardımcılar ----------------

    /// <summary>Staj formunun sunucu tarafı kontrolü (site.js'teki kontrollerin aynısı). Sorun yoksa null.</summary>
    public static string? StajFormuHatasi(StajBilgisi staj)
    {
        if (staj.CalisilanGunler.Count == 0)
        {
            return "Staj yapılacak haftalık çalışma günlerinden en az birini seçin";
        }
        if (staj.StajBitis.Date < staj.StajBaslangic.Date)
        {
            return "Staj bitiş tarihi başlangıçtan önce olamaz";
        }
        return null;
    }

    /// <summary>Kaydeder; belge bu arada başkası tarafından değiştirildiyse false döner (değişiklikler geri alınır).</summary>
    private async Task<bool> EszamanliKaydet()
    {
        try
        {
            await _db.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateConcurrencyException ex)
        {
            _log.LogWarning(ex, "Eşzamanlı değişiklik: kayıt reddedildi");
            _db.ChangeTracker.Clear();
            return false;
        }
    }

    /// <summary>Admin işlemleri için: eşzamanlı değişiklikte controller'ın mesaj olarak göstereceği hata fırlatır.</summary>
    private async Task KaydetYaDaHata()
    {
        if (!await EszamanliKaydet())
        {
            throw new InvalidOperationException(EszamanlilikMesaji);
        }
    }

    private async Task<Document> BelgeyiGetir(int documentId)
    {
        return await _db.Documents
                   .Include(d => d.Student)
                   .Include(d => d.StajBilgisi)
                   .Include(d => d.OkunanAlanlar)
                   .FirstOrDefaultAsync(d => d.Id == documentId)
               ?? throw new KeyNotFoundException("Belge bulunamadı.");
    }

    private static YuklemeSonucu Hata(string mesaj)
    {
        return new YuklemeSonucu { Basarili = false, Mesaj = mesaj };
    }
}
