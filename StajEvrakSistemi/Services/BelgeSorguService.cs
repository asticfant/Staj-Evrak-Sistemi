using Microsoft.EntityFrameworkCore;
using StajEvrakSistemi.Data;
using StajEvrakSistemi.Dtos;
using StajEvrakSistemi.Models;

namespace StajEvrakSistemi.Services;

/// <summary>Gereksinim 4.2 / 4.7 – listeleme, filtreleme, detay (sadece okuma işlemleri).</summary>
public class BelgeSorguService
{
    private readonly AppDbContext _db;
    private readonly ComparisonService _karsilastirma;

    public BelgeSorguService(AppDbContext db, ComparisonService karsilastirma)
    {
        _db = db;
        _karsilastirma = karsilastirma;
    }

    public const int SayfaBoyutu = 25;

    /// <summary>Filtreye uyan bütün belgeler (CSV ve rapor için).</summary>
    public async Task<List<Document>> Listele(BelgeFiltresi filtre)
    {
        return await Sorgu(filtre).ToListAsync();
    }

    /// <summary>Belge listesi sayfaları: filtreye uyanların bir sayfası (en yeni üstte) ve toplam sayı.</summary>
    public async Task<SayfaliListe<Document>> SayfaGetir(BelgeFiltresi filtre)
    {
        return await SayfaliListe<Document>.OlusturAsync(Sorgu(filtre), filtre.Sayfa, SayfaBoyutu);
    }

    private IQueryable<Document> Sorgu(BelgeFiltresi filtre)
    {
        IQueryable<Document> sorgu = _db.Documents
            .Include(d => d.Student)
            .Include(d => d.StajBilgisi)
            .Include(d => d.Hatalar);

        if (filtre.Durum.HasValue)
        {
            sorgu = sorgu.Where(d => d.Durum == filtre.Durum.Value);
        }
        if (!string.IsNullOrWhiteSpace(filtre.OgrenciNo))
        {
            var no = filtre.OgrenciNo.Trim();
            sorgu = sorgu.Where(d => d.Student!.OgrenciNo != null && d.Student.OgrenciNo.Contains(no));
        }
        if (!string.IsNullOrWhiteSpace(filtre.Bolum))
        {
            var bolum = filtre.Bolum.Trim();
            sorgu = sorgu.Where(d => d.Student!.Bolum != null && d.Student.Bolum.Contains(bolum));
        }
        // Formdaki günler yerel, kayıtlar UTC
        var (bas, bitis) = TarihAraligi.UtcAraligi(filtre.BaslangicTarihi, filtre.BitisTarihi);
        if (bas.HasValue)
        {
            sorgu = sorgu.Where(d => d.YuklenmeTarihi >= bas.Value);
        }
        if (bitis.HasValue)
        {
            sorgu = sorgu.Where(d => d.YuklenmeTarihi < bitis.Value);
        }

        if (!string.IsNullOrWhiteSpace(filtre.AdSoyad))
        {
            var ad = filtre.AdSoyad.Trim();
            sorgu = sorgu.Where(d => d.Student!.AdSoyad != null && d.Student.AdSoyad.Contains(ad));
        }
        if (filtre.DosyaTuru.HasValue)
        {
            sorgu = sorgu.Where(d => d.DosyaTuru == filtre.DosyaTuru.Value);
        }
        if (filtre.BulguTuru.HasValue)
        {
            var tur = filtre.BulguTuru.Value;
            sorgu = sorgu.Where(d => d.Hatalar.Any(h => h.Tur == tur));
        }
        if (filtre.GoogleForm.HasValue)
        {
            sorgu = sorgu.Where(d => d.GoogleFormGonderildi == filtre.GoogleForm.Value);
        }

        return sorgu.OrderByDescending(d => d.YuklenmeTarihi).ThenByDescending(d => d.Id);
    }

    /// <summary>Ek-17 toplu üretimi için tamamlanan belgeler, okunan alanlarıyla birlikte.</summary>
    public async Task<List<Document>> TamamlananlariAlanlariylaGetir()
    {
        return await _db.Documents
            .Include(d => d.Student)
            .Include(d => d.StajBilgisi)
            .Include(d => d.OkunanAlanlar)
            .Where(d => d.Durum == DocumentDurum.Tamamlandi)
            .OrderBy(d => d.Student!.OgrenciNo)
            .ToListAsync();
    }

    /// <summary>Filtreye uyan belgelerin özet istatistikleri (Rapor sayfası).</summary>
    public async Task<RaporOzeti> RaporHazirla(BelgeFiltresi filtre)
    {
        var belgeler = await Listele(filtre);
        var ids = belgeler.Select(b => b.Id).ToList();
        var ocrIds = await _db.OkunanAlanlar
            .Where(a => ids.Contains(a.DocumentId) && a.AlanAdi == Readers.Ek16Alanlari.OkumaYontemi && a.Deger == "OCR")
            .Select(a => a.DocumentId)
            .ToListAsync();

        return new RaporOzeti
        {
            Toplam = belgeler.Count,
            Durumlar = belgeler.GroupBy(b => b.Durum).ToDictionary(g => g.Key, g => g.Count()),
            Bolumler = belgeler
                .GroupBy(b => string.IsNullOrWhiteSpace(b.Student?.Bolum) ? "(bölüm yok)" : b.Student!.Bolum!)
                .Select(g => new BolumSatiri(g.Key, g.Count(),
                    g.Count(b => b.Durum == DocumentDurum.HataliEksik),
                    g.Count(b => b.Durum == DocumentDurum.Onaylandi),
                    g.Count(b => b.Durum == DocumentDurum.Tamamlandi)))
                .OrderByDescending(s => s.Toplam)
                .ToList(),
            // Aynı belgede aynı alan birden çok kez sayılmasın diye belge sayısı
            SikBulgular = belgeler
                .SelectMany(b => b.Hatalar.Select(h => (h.AlanAdi, h.Tur, b.Id)).Distinct())
                .Where(x => x.Tur != IssueTuru.Uyari)
                .GroupBy(x => (x.AlanAdi, x.Tur))
                .Select(g => new BulguSatiri(g.Key.AlanAdi, g.Key.Tur, g.Count()))
                .OrderByDescending(s => s.BelgeSayisi)
                .Take(10)
                .ToList(),
            DosyaTurleri = belgeler.GroupBy(b => b.DosyaTuru).ToDictionary(g => g.Key, g => g.Count()),
            OcrIleOkunan = ocrIds.Distinct().Count(),
            OnaydanSonraDegisen = belgeler.Count(b => b.OnaydanSonraDegisti),
            GoogleFormGonderilen = belgeler.Count(b => b.GoogleFormGonderildi),
            GoogleFormBasarisiz = belgeler.Count(b => b.Durum == DocumentDurum.Tamamlandi && !b.GoogleFormGonderildi),
            GunlukYukleme = belgeler
                .GroupBy(b => b.YuklenmeTarihi.ToLocalTime().Date)
                .Select(g => new GunSatiri(g.Key, g.Count()))
                .OrderBy(g => g.Gun)
                .ToList()
        };
    }

    public Task<SayfaliListe<Document>> TamamlananlariListele(int? sayfa)
    {
        return SayfaGetir(new BelgeFiltresi { Durum = DocumentDurum.Tamamlandi, Sayfa = sayfa });
    }

    public async Task<List<Document>> OgrencininBelgeleri(int studentId)
    {
        return await _db.Documents
            .Include(d => d.StajBilgisi)
            .Where(d => d.StudentId == studentId)
            .OrderByDescending(d => d.YuklenmeTarihi)
            .ToListAsync();
    }

    public async Task<BelgeDetay?> DetayGetir(int documentId)
    {
        var belge = await _db.Documents
            .Include(d => d.Student)
            .Include(d => d.StajBilgisi)
            .Include(d => d.OkunanAlanlar)
            .Include(d => d.Hatalar)
            .FirstOrDefaultAsync(d => d.Id == documentId);

        if (belge == null)
        {
            return null;
        }

        return new BelgeDetay
        {
            Belge = belge,
            StajBilgisi = belge.StajBilgisi,
            OkunanAlanlar = belge.OkunanAlanlar,
            Hatalar = belge.Hatalar,
            // Admin sayfası için; kaydedilmez, her açılışta hesaplanır
            VeriSetiFarklari = belge.OkunanAlanlar.Count > 0
                ? _karsilastirma.VeriSetiIleKarsilastir(belge.OkunanAlanlar)
                : new List<ValidationIssue>()
        };
    }
}
