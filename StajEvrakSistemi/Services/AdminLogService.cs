using Microsoft.EntityFrameworkCore;
using StajEvrakSistemi.Data;
using StajEvrakSistemi.Dtos;
using StajEvrakSistemi.Models;

namespace StajEvrakSistemi.Services;

/// <summary>
/// Admin işlemlerinin denetim izi (kim, ne zaman, hangi belgeye, ne yaptı) ve giriş denemelerinin listesi.
///
/// Ekle() kaydı sadece DbContext'e ekler; işlemi yapan servis kendi SaveChanges'ında belgeyle birlikte kaydeder.
/// Böylece belge değişikliği kaydedilip log kaydedilmemesi (ya da tersi) olmaz. Belgeye dokunmayan işlemler
/// (Ek-17 / CSV indirme) için KaydetAsync() kullanılır.
/// </summary>
public class AdminLogService
{
    public const int SayfaBoyutu = 50;

    private readonly AppDbContext _db;

    public AdminLogService(AppDbContext db)
    {
        _db = db;
    }

    public void Ekle(Admin yapan, AdminIslemTuru islem, Document? belge = null, string? aciklama = null)
    {
        _db.AdminLoglari.Add(new AdminLog
        {
            AdminId = yapan.Id,
            AdminKullaniciAdi = yapan.KullaniciAdi,
            Islem = islem,
            DocumentId = belge?.Id,
            BelgeOzeti = belge is null ? null : BelgeOzeti(belge),
            Aciklama = aciklama
        });
    }

    /// <summary>Bir admin başlatmadan sistemin yaptığı işlem (örn. açılışta yarım kalan Google Form gönderimi).</summary>
    public void EkleSistem(AdminIslemTuru islem, Document? belge = null, string? aciklama = null)
    {
        _db.AdminLoglari.Add(new AdminLog
        {
            AdminId = 0,
            AdminKullaniciAdi = SistemAdi,
            Islem = islem,
            DocumentId = belge?.Id,
            BelgeOzeti = belge is null ? null : BelgeOzeti(belge),
            Aciklama = aciklama
        });
    }

    public const string SistemAdi = "(sistem)";

    public async Task KaydetAsync(Admin yapan, AdminIslemTuru islem, Document? belge = null, string? aciklama = null)
    {
        Ekle(yapan, islem, belge, aciklama);
        await _db.SaveChangesAsync();
    }

    /// <summary>Belge detayındaki işlem geçmişi (en yeni üstte).</summary>
    public async Task<List<AdminLog>> BelgeGecmisi(int documentId)
    {
        return await _db.AdminLoglari
            .Where(l => l.DocumentId == documentId)
            .OrderByDescending(l => l.Tarih)
            .ToListAsync();
    }

    /// <summary>İşlem kayıtları sayfası: seçilen sekmeye göre admin işlemleri ya da giriş denemeleri (sayfalı, en yeni üstte).</summary>
    public async Task<IslemKayitlari> Listele(IslemKaydiFiltresi filtre)
    {
        var (bas, bitis) = TarihAraligi.UtcAraligi(filtre.BaslangicTarihi, filtre.BitisTarihi);
        var sonuc = new IslemKayitlari { Filtre = filtre };

        if (filtre.GirisSekmesi)
        {
            var sorgu = _db.LoginLogs.AsQueryable();
            if (!string.IsNullOrWhiteSpace(filtre.KullaniciAdi))
                sorgu = sorgu.Where(l => l.KullaniciAdi.Contains(filtre.KullaniciAdi.Trim()));
            if (filtre.Basarili.HasValue)
                sorgu = sorgu.Where(l => l.BasariliMi == filtre.Basarili.Value);
            if (bas.HasValue) sorgu = sorgu.Where(l => l.Tarih >= bas.Value);
            if (bitis.HasValue) sorgu = sorgu.Where(l => l.Tarih < bitis.Value);

            sonuc.GirisDenemeleri = await SayfaliListe<LoginLog>.OlusturAsync(
                sorgu.OrderByDescending(l => l.Tarih).ThenByDescending(l => l.Id), filtre.Sayfa, SayfaBoyutu);
        }
        else
        {
            var sorgu = _db.AdminLoglari.AsQueryable();
            if (!string.IsNullOrWhiteSpace(filtre.KullaniciAdi))
                sorgu = sorgu.Where(l => l.AdminKullaniciAdi.Contains(filtre.KullaniciAdi.Trim()));
            if (filtre.Islem.HasValue)
                sorgu = sorgu.Where(l => l.Islem == filtre.Islem.Value);
            if (filtre.BelgeId.HasValue)
                sorgu = sorgu.Where(l => l.DocumentId == filtre.BelgeId.Value);
            if (bas.HasValue) sorgu = sorgu.Where(l => l.Tarih >= bas.Value);
            if (bitis.HasValue) sorgu = sorgu.Where(l => l.Tarih < bitis.Value);

            sonuc.AdminIslemleri = await SayfaliListe<AdminLog>.OlusturAsync(
                sorgu.OrderByDescending(l => l.Tarih).ThenByDescending(l => l.Id), filtre.Sayfa, SayfaBoyutu);

            var idler = sonuc.AdminIslemleri.Kayitlar.Where(l => l.DocumentId.HasValue).Select(l => l.DocumentId!.Value).Distinct().ToList();
            sonuc.MevcutBelgeler = (await _db.Documents.Where(d => idler.Contains(d.Id)).Select(d => d.Id).ToListAsync()).ToHashSet();
        }

        return sonuc;
    }

    /// <summary>"230000001 – Ahmet Yılmaz"</summary>
    public static string BelgeOzeti(Document belge)
    {
        var no = belge.Student?.OgrenciNo;
        var ad = belge.Student?.AdSoyad;
        return string.Join(" – ", new[] { no, ad }.Where(x => !string.IsNullOrWhiteSpace(x)));
    }
}
