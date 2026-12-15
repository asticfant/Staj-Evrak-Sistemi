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
    /// <summary>Sayfada gösterilen en fazla kayıt (en yeniler)</summary>
    public const int EnFazlaKayit = 500;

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

    /// <summary>İşlem kayıtları sayfası: seçilen sekmeye göre admin işlemleri ya da giriş denemeleri.</summary>
    public async Task<IslemKayitlari> Listele(IslemKaydiFiltresi filtre)
    {
        var (bas, bitis) = UtcAraligi(filtre);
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

            sonuc.Toplam = await sorgu.CountAsync();
            sonuc.GirisDenemeleri = await sorgu.OrderByDescending(l => l.Tarih).Take(EnFazlaKayit).ToListAsync();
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

            sonuc.Toplam = await sorgu.CountAsync();
            sonuc.AdminIslemleri = await sorgu.OrderByDescending(l => l.Tarih).Take(EnFazlaKayit).ToListAsync();

            var idler = sonuc.AdminIslemleri.Where(l => l.DocumentId.HasValue).Select(l => l.DocumentId!.Value).Distinct().ToList();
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

    /// <summary>
    /// Formdaki tarihler yerel gün (Türkiye), kayıtlar UTC tutuluyor: günün başı ve bitiş gününün sonu UTC'ye çevrilir.
    /// </summary>
    private static (DateTime? Bas, DateTime? Bitis) UtcAraligi(IslemKaydiFiltresi f)
    {
        DateTime? bas = f.BaslangicTarihi?.Date is { } b
            ? DateTime.SpecifyKind(b, DateTimeKind.Local).ToUniversalTime() : null;
        DateTime? bitis = f.BitisTarihi?.Date is { } e
            ? DateTime.SpecifyKind(e.AddDays(1), DateTimeKind.Local).ToUniversalTime() : null;
        return (bas, bitis);
    }
}
