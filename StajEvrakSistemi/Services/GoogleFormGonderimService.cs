using Microsoft.EntityFrameworkCore;
using StajEvrakSistemi.Data;
using StajEvrakSistemi.Models;
using StajEvrakSistemi.Readers;

namespace StajEvrakSistemi.Services;

/// <summary>
/// Gereksinim 4.6 – Tamamlanan belgenin bilgilerini öğrencinin Google Form'una gönderir.
/// Arka plan kuyruğundan (<see cref="BelgeKuyruguIsleyici"/>) çağrılır; sonucu belgeye ve işlem kaydına yazar.
/// </summary>
public class GoogleFormGonderimService
{
    private readonly AppDbContext _db;
    private readonly GoogleFormIntegrationService _form;
    private readonly AdminLogService _islemKaydi;
    private readonly ILogger<GoogleFormGonderimService> _log;
    private readonly ResmiTatilTakvimi _tatiller;

    public GoogleFormGonderimService(AppDbContext db, GoogleFormIntegrationService form, AdminLogService islemKaydi,
        ILogger<GoogleFormGonderimService> log, ResmiTatilTakvimi tatiller)
    {
        _tatiller = tatiller;
        _db = db;
        _form = form;
        _islemKaydi = islemKaydi;
        _log = log;
    }

    public async Task<FormGonderimSonucu> GonderAsync(int documentId, int? adminId, int deneme, CancellationToken ct = default)
    {
        var belge = await _db.Documents
            .Include(d => d.Student)
            .Include(d => d.StajBilgisi)
            .Include(d => d.OkunanAlanlar)
            .FirstOrDefaultAsync(d => d.Id == documentId, ct);

        if (belge is null || belge.Durum != DocumentDurum.Tamamlandi)
        {
            // Bu arada silinmiş ya da admin tarafından geri alınmış
            return FormGonderimSonucu.Hata("Belge artık tamamlanmış değil; gönderilmedi.");
        }

        var url = belge.Student?.GoogleFormUrl;
        FormGonderimSonucu sonuc = string.IsNullOrWhiteSpace(url)
            ? FormGonderimSonucu.Hata("Öğrenci Google Form adresi girmemiş")
            : await _form.GonderAsync(url, BasvuruOlustur(belge, _tatiller), ct);

        var tekrarDenenecek = sonuc is { Basarili: false, TekrarDenenebilir: true } && deneme < BelgeKuyruguIsleyici.EnFazlaDeneme;
        if (tekrarDenenecek)
        {
            belge.GoogleFormTekrarDenenecek(sonuc.Mesaj);
        }
        else
        {
            belge.GoogleFormSonucuKaydet(sonuc.Basarili, sonuc.Mesaj);
            var aciklama = (sonuc.Basarili ? "Başarılı: " : "Başarısız: ") + sonuc.Mesaj + (deneme > 1 ? $" ({deneme}. deneme)" : "");
            var admin = adminId is int id ? await _db.Admins.FindAsync(new object[] { id }, ct) : null;
            if (admin is not null)
                _islemKaydi.Ekle(admin, AdminIslemTuru.GoogleFormGonderildi, belge, aciklama);
            else
                _islemKaydi.EkleSistem(AdminIslemTuru.GoogleFormGonderildi, belge, aciklama);
        }

        await _db.SaveChangesAsync(ct);
        _log.LogInformation("Google Form belge {Belge}: {Sonuc} (deneme {Deneme})", documentId, sonuc.Mesaj, deneme);
        return sonuc;
    }

    /// <summary>
    /// Forma gidecek bilgiler: belgeden okunan değer öncelikli, yoksa profil / staj formu.
    /// Belge okunamadıysa (örn. .doc, admin elle onayladı) staj gün sayısı staj formundaki tarih ve günlerden,
    /// resmi tatiller düşülerek hesaplanır.
    /// </summary>
    public static StajBasvuru BasvuruOlustur(Document belge, ResmiTatilTakvimi? tatiller = null)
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
            IsyeriAdi = s?.IsyeriAdi ?? Okunan(Ek16Alanlari.IsyeriAdi),
            OgretimYili = s?.Ek16TeslimYili ?? Okunan(Ek16Alanlari.Ek16TeslimYili),
            StajBaslangic = s?.StajBaslangic ?? DateTime.MinValue,
            StajBitis = s?.StajBitis ?? DateTime.MinValue,
            StajGunSayisi = int.TryParse(Okunan(Ek16Alanlari.StajGunSayisi), out var gun) ? gun : YedekGunSayisi(s, tatiller),
            Adres = o.Adres ?? Okunan(Ek16Alanlari.Adres),
            IsyeriAdresi = s?.IsyeriAdresi is { Length: > 0 } ia ? ia : Okunan(Ek16Alanlari.IsyeriAdresi),
            // Ek-17 notu: "Ek-16 formunda öğrencinin işaretlediği rakam yazılacaktır"
            SaglikYardimiStatusu = Ek17Generator.SaglikRakami(Okunan(Ek16Alanlari.SaglikYardimiStatusu), o.SaglikYardimiStatusu)?.ToString()
                                   ?? o.SaglikYardimiStatusu,
            OncekiStajGunSayisi = o.OncekiStajGunSayisi,
            YurtdisiStaji = Okunan(Ek16Alanlari.YurtdisiStaji)?.Trim().ToUpperInvariant() switch
            {
                "E" or "EVET" => "E",
                "H" or "HAYIR" => "H",
                _ => null
            },
            YabanciMi = (o.TcKimlikNo ?? "").StartsWith("99") || Student.YabanciUyrukMu(o.Uyruk)
        };
    }

    /// <summary>Okunan gün sayısı yoksa: staj formundaki aralık ve çalışılan günlerden (resmi tatiller hariç).</summary>
    private static int YedekGunSayisi(StajBilgisi? staj, ResmiTatilTakvimi? tatiller)
    {
        if (staj is null || tatiller is null || staj.CalisilanGunler.Count == 0 || staj.StajBitis < staj.StajBaslangic)
        {
            return 0;
        }
        return tatiller.IsGunuSay(DateOnly.FromDateTime(staj.StajBaslangic), DateOnly.FromDateTime(staj.StajBitis),
            staj.CalisilanGunler, out _);
    }
}
