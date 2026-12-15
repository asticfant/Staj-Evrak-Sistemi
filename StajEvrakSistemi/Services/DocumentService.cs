using Microsoft.EntityFrameworkCore;
using StajEvrakSistemi.Data;
using StajEvrakSistemi.Dtos;
using StajEvrakSistemi.Models;

namespace StajEvrakSistemi.Services;

/// <summary>
/// Gereksinim 4.4 ve 5 – belge yükleme, düzeltme, durum işlemleri.
/// Vize kontrolleri (hocanın cevabı): sadece dosya formatı / uzantı (+ imza ve boyut).
/// </summary>
public class DocumentService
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

    private readonly AppDbContext _db;
    private readonly BelgeIslemeService _isleme;
    private readonly IWebHostEnvironment _env;
    private readonly GoogleFormIntegrationService _googleForm;
    private readonly AdminLogService _log;

    public DocumentService(AppDbContext db, BelgeIslemeService isleme, IWebHostEnvironment env,
        GoogleFormIntegrationService googleForm, AdminLogService log)
    {
        _log = log;
        _db = db;
        _isleme = isleme;
        _env = env;
        _googleForm = googleForm;
    }

    /// <summary>
    /// Öğrencinin Ek-16 belgesini staj formuyla birlikte yükler.
    /// Profil eksikse, dosya boş/büyükse, uzantı veya içerik uygun değilse reddeder.
    /// </summary>
    public async Task<YuklemeSonucu> BelgeYukle(IFormFile dosya, StajBilgisi staj, Student student)
    {
        // 0) Profil dolu mu? (Karşılaştırma profil bilgilerine dayanıyor)
        if (!student.ProfilTamamMi())
        {
            return Hata("Belge yüklemeden önce profil bilgilerinizi doldurun");
        }

        // 1) Dosya kontrolleri
        var dosyaHatasi = DosyaHatasi(dosya);
        if (dosyaHatasi != null)
        {
            return Hata(dosyaHatasi);
        }

        // 2) Dosyayı uploads klasörüne benzersiz bir adla kaydet
        var (tamYol, tur) = await DosyayiKaydet(dosya);

        // 3) Veritabanına belge kaydı (+ staj bilgisi aynı anda)
        var belge = new Document
        {
            StudentId = student.Id,
            DosyaYolu = tamYol,
            DosyaTuru = tur,
            StajBilgisi = staj
        };

        _db.Documents.Add(belge);
        await _db.SaveChangesAsync();

        // 4) Belgeyi işle (oku → karşılaştır → durumu belirle)
        await _isleme.Isle(belge);

        return new YuklemeSonucu
        {
            Basarili = true,
            Mesaj = "Belge yüklendi",
            Belge = belge
        };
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
        await _db.SaveChangesAsync();

        
        await _isleme.Isle(belge);

        return new YuklemeSonucu
        {
            Basarili = true,
            Mesaj = "Bilgiler güncellendi, belge yeniden kontrol ediliyor",
            Belge = belge
        };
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

        var dosyaHatasi = DosyaHatasi(dosya);
        if (dosyaHatasi != null)
        {
            return Hata(dosyaHatasi);
        }

        var eskiYol = belge.DosyaYolu;
        var (yeniYol, tur) = await DosyayiKaydet(dosya);

        // Eski sonuçları temizle, yeni dosyayı belgeye bağla (durum: İnceleniyor)
        _db.ValidationIssues.RemoveRange(belge.Hatalar);
        _db.OkunanAlanlar.RemoveRange(belge.OkunanAlanlar);
        belge.Hatalar = new List<ValidationIssue>();
        belge.OkunanAlanlar = new List<OkunanAlan>();
        belge.DosyaDegistir(yeniYol, tur, neden.Trim());
        await _db.SaveChangesAsync();

        if (File.Exists(eskiYol))
        {
            File.Delete(eskiYol);
        }

        await _isleme.Isle(belge);

        return new YuklemeSonucu
        {
            Basarili = true,
            Mesaj = "Belge değiştirildi ve yeniden kontrol edildi",
            Belge = belge
        };
    }

    /// <summary>
    /// Admin onaylanmış belgeyi tamamlar (2. onay). Ardından öğrencinin girdiği Google Form'a bilgiler gönderilir
    /// (Gereksinim 4.6). Gönderim başarısız olsa da belge Tamamlandı kalır; sonuç belgeye yazılır, admin tekrar deneyebilir.
    /// </summary>
    public async Task<string> Tamamla(int documentId, Admin yapan)
    {
        var belge = await BelgeyiGetir(documentId);
        var eski = belge.Durum;
        belge.Tamamla(); // Onaylandı değilse Document hata fırlatır
        _log.Ekle(yapan, AdminIslemTuru.BelgeTamamlandi, belge, $"{eski.GorunenAd()} → {belge.Durum.GorunenAd()}");
        await _db.SaveChangesAsync();

        var form = await GoogleFormaGonder(belge, yapan);
        return "Belge tamamlandı. " + form;
    }

    /// <summary>Tamamlanmış belgenin bilgilerini Google Form'a (yeniden) gönderir.</summary>
    public async Task<string> GoogleFormaGonder(int documentId, Admin yapan)
    {
        var belge = await BelgeyiGetir(documentId);
        if (belge.Durum != DocumentDurum.Tamamlandi)
        {
            throw new InvalidOperationException("Sadece tamamlanmış belge Google Form'a gönderilir.");
        }
        return await GoogleFormaGonder(belge, yapan);
    }

    private async Task<string> GoogleFormaGonder(Document belge, Admin yapan)
    {
        var url = belge.Student?.GoogleFormUrl;
        if (string.IsNullOrWhiteSpace(url))
        {
            belge.GoogleFormSonucuKaydet(false, "Öğrenci Google Form adresi girmemiş");
            _log.Ekle(yapan, AdminIslemTuru.GoogleFormGonderildi, belge, "Gönderilmedi: öğrenci Google Form adresi girmemiş");
            await _db.SaveChangesAsync();
            return "Öğrenci Google Form adresi girmediği için form gönderilmedi.";
        }

        var sonuc = await _googleForm.GonderAsync(url, BasvuruOlustur(belge));
        belge.GoogleFormSonucuKaydet(sonuc.Basarili, sonuc.Mesaj);
        _log.Ekle(yapan, AdminIslemTuru.GoogleFormGonderildi, belge, (sonuc.Basarili ? "Başarılı: " : "Başarısız: ") + sonuc.Mesaj);
        await _db.SaveChangesAsync();
        return sonuc.Mesaj;
    }

    /// <summary>Forma gidecek bilgiler: belgeden okunan değer öncelikli, yoksa profil / staj formu.</summary>
    public static StajBasvuru BasvuruOlustur(Document belge)
    {
        var o = belge.Student!;
        var s = belge.StajBilgisi;
        string? Okunan(string alan) =>
            belge.OkunanAlanlar.FirstOrDefault(a => a.AlanAdi == alan)?.Deger is { Length: > 0 } d ? d : null;

        return new StajBasvuru
        {
            AdSoyad = o.AdSoyad ?? string.Empty,
            OgrenciNo = o.OgrenciNo ?? string.Empty,
            TcKimlikNo = o.TcKimlikNo ?? string.Empty,
            Uyruk = o.Uyruk,
            DogumTarihi = o.DogumTarihi,
            Bolum = o.Bolum,
            Email = o.Email,
            Telefon = o.Telefon,
            IsyeriAdi = s?.IsyeriAdi ?? Okunan(Readers.Ek16Alanlari.IsyeriAdi),
            OgretimYili = s?.Ek16TeslimYili ?? Okunan(Readers.Ek16Alanlari.Ek16TeslimYili),
            StajBaslangic = s?.StajBaslangic ?? DateTime.MinValue,
            StajBitis = s?.StajBitis ?? DateTime.MinValue,
            StajGunSayisi = int.TryParse(Okunan(Readers.Ek16Alanlari.StajGunSayisi), out var gun) ? gun : 0
        };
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
        if (yapan is Admin admin && eski != yeniDurum)
        {
            _log.Ekle(admin, AdminIslemTuru.DurumDegistirildi, belge, $"{eski.GorunenAd()} → {yeniDurum.GorunenAd()}");
        }
        await _db.SaveChangesAsync();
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

        if (File.Exists(belge.DosyaYolu))
        {
            File.Delete(belge.DosyaYolu);
        }

        // Log FK'sız: belge silinse de "kim neyi sildi" kalır
        if (yapan is Admin admin)
        {
            _log.Ekle(admin, AdminIslemTuru.BelgeSilindi, belge,
                $"Durumu: {belge.Durum.GorunenAd()}, dosya: {belge.DosyaTuru.ToString().ToUpperInvariant()}");
        }

        // StajBilgisi, OkunanAlanlar ve Hatalar cascade ile birlikte silinir
        _db.Documents.Remove(belge);
        await _db.SaveChangesAsync();
    }

    // ---------------- Yardımcılar ----------------

    /// <summary>Boyut, uzantı ve dosya imzası kontrolleri. Sorun yoksa null döner.</summary>
    private string? DosyaHatasi(IFormFile? dosya)
    {
        if (dosya == null || !BoyutGecerliMi(dosya))
        {
            return "Dosya boş ya da 10 MB'tan büyük";
        }

        if (!UzantiGecerliMi(dosya.FileName))
        {
            return "Sadece Word (.doc, .docx), PDF, JPEG ve PNG dosyaları kabul edilir";
        }

        if (!ImzaGecerliMi(dosya))
        {
            return "Dosyanın içeriği uzantısıyla uyuşmuyor";
        }

        return null;
    }

    /// <summary>Dosyayı uploads klasörüne benzersiz (Guid) bir adla kaydeder.</summary>
    private async Task<(string Yol, DosyaTuru Tur)> DosyayiKaydet(IFormFile dosya)
    {
        var uzanti = Path.GetExtension(dosya.FileName).ToLowerInvariant();
        var klasor = Path.Combine(_env.ContentRootPath, "uploads");
        Directory.CreateDirectory(klasor); // klasör yoksa oluşturur, varsa bir şey yapmaz

        var tamYol = Path.Combine(klasor, $"{Guid.NewGuid()}{uzanti}");
        using (var akis = new FileStream(tamYol, FileMode.Create))
        {
            await dosya.CopyToAsync(akis);
        }

        var tur = uzanti switch
        {
            ".doc" => DosyaTuru.Doc,
            ".docx" => DosyaTuru.Docx,
            ".pdf" => DosyaTuru.Pdf,
            ".png" => DosyaTuru.Png,
            _ => DosyaTuru.Jpeg // .jpg ve .jpeg
        };
        return (tamYol, tur);
    }

    private bool UzantiGecerliMi(string dosyaAdi)
    {
        var uzanti = Path.GetExtension(dosyaAdi).ToLowerInvariant();
        return IzinliUzantilar.Contains(uzanti);
    }

    private bool ImzaGecerliMi(IFormFile dosya)
    {
        var uzanti = Path.GetExtension(dosya.FileName).ToLowerInvariant();
        if (!DosyaImzalari.TryGetValue(uzanti, out var beklenen))
        {
            return false;
        }

        var baslik = new byte[beklenen.Length];
        using var akis = dosya.OpenReadStream();
        var okunan = akis.Read(baslik, 0, baslik.Length);

        return okunan == beklenen.Length && baslik.SequenceEqual(beklenen);
    }

    private bool BoyutGecerliMi(IFormFile dosya)
    {
        return dosya.Length > 0 && dosya.Length <= MaxDosyaBoyutu;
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