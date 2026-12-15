using System.Globalization;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using StajEvrakSistemi.Models;
using StajEvrakSistemi.Readers;

namespace StajEvrakSistemi.Services;

/// <summary>Ek-17 listesinin başlık ve imza bölümüne yazılacak bilgiler.</summary>
public class Ek17Secenekleri
{
    /// <summary>Örn. "2026-2027". Boşsa belgelerdeki öğretim yıllarından alınır.</summary>
    public string? OgretimYili { get; set; }

    /// <summary>Listeyi düzenleyen (staj komisyonu üyesi / admin)</summary>
    public string? Duzenleyen { get; set; }

    public string? Telefon { get; set; }
    public DateTime Tarih { get; set; } = DateTime.Today;
}

/// <summary>
/// Gereksinim 4.7 – Ek-17 (MF-OGR-EK-17) "Staj Başvuru Listesi" üretir.
///
/// Ek-17 bölüm bazında bir listedir: her tamamlanmış Ek-16 bir satır olur (adı, soyadı, T.C. no / uyruğu,
/// doğum tarihi, sağlık yardım statüsü, staj tarihleri, gün sayısı, yurt dışı stajı, işletme adı-adresi).
/// Şablon: Sablonlar/Ek17_StajBasvuruListesi.xlsx (fakültenin formu). Her bölüm için şablon sayfası
/// kopyalanır ve doldurulur; böylece tek dosyada bölüm başına bir sayfa olur.
/// </summary>
public class Ek17Generator
{
    private const string SablonSayfasi = "Ek17 Formu";
    private const int IlkSatir = 6;           // 1. öğrencinin satırı
    private const int SablondakiSatir = 17;   // şablonda hazır 17 satır var; fazlası için satır eklenir
    private const int TarihSatiri = 27;       // "Tarih :" satırı (alttaki imza bölümü)

    private static readonly CultureInfo Tr = new("tr-TR");

    // Sütunlar (şablondaki yerleri)
    private const int SiraNo = 2, Adi = 3, Soyadi = 4, TcUyruk = 5, DogumTarihi = 6, Saglik = 7,
        StajBaslangic = 8, StajBitis = 9, GunSayisi = 10, DevamEtmedigi = 11, Yurtdisi = 12, Isletme = 13;

    private readonly string _sablonYolu;

    public Ek17Generator(IWebHostEnvironment env)
    {
        _sablonYolu = Path.Combine(env.ContentRootPath, "Sablonlar", "Ek17_StajBasvuruListesi.xlsx");
    }

    /// <summary>
    /// Tamamlanmış belgelerden Ek-17 Excel dosyası üretir. Belgelerin Student, StajBilgisi ve OkunanAlanlar'ı yüklü olmalı.
    /// </summary>
    public byte[] Olustur(IEnumerable<Document> belgeler, Ek17Secenekleri secenekler)
    {
        var liste = belgeler.ToList();
        if (liste.Count == 0)
        {
            throw new InvalidOperationException("Ek-17 için tamamlanmış belge yok.");
        }
        if (liste.Any(b => b.Durum != DocumentDurum.Tamamlandi))
        {
            throw new InvalidOperationException("Ek-17'ye yalnızca tamamlanmış belgeler girer.");
        }

        using var kitap = new XLWorkbook(_sablonYolu);
        var sablon = kitap.Worksheet(SablonSayfasi);
        foreach (var fazla in kitap.Worksheets.Where(s => s.Name != SablonSayfasi).ToList())
        {
            fazla.Delete(); // şablondaki boş "Sayfa2"
        }

        // Listede her öğrenci bir kez yer alır: birden çok tamamlanmış Ek-16'sı varsa en son yüklenen
        var ogrenciBasina = liste
            .GroupBy(b => b.StudentId)
            .Select(g => g.OrderByDescending(b => b.YuklenmeTarihi).First());

        // Bölüm başına bir sayfa
        var gruplar = ogrenciBasina
            .GroupBy(BolumAdi)
            .OrderBy(g => g.Key, StringComparer.Create(Tr, true));

        foreach (var grup in gruplar)
        {
            var sayfa = sablon.CopyTo(SayfaAdi(grup.Key));
            Doldur(sayfa, grup.OrderBy(b => b.Student?.OgrenciNo).ToList(), grup.Key, secenekler);
        }

        sablon.Delete();
        kitap.Worksheet(1).SetTabActive();

        using var akis = new MemoryStream();
        kitap.SaveAs(akis);
        return akis.ToArray();
    }

    private static void Doldur(IXLWorksheet s, List<Document> belgeler, string bolum, Ek17Secenekleri secenek)
    {
        // Başlık: "KOCAELİ ÜNİVERSİTESİ YAZILIM MÜHENDİSLİĞİ BÖLÜMÜ", "2026-2027 EĞİTİM ÖĞRETİM DÖNEMİ ..."
        var bolumMetni = bolum.ToUpper(Tr);
        if (!bolumMetni.EndsWith("BÖLÜMÜ")) bolumMetni += " BÖLÜMÜ";
        s.Cell("B2").Value = $"KOCAELİ ÜNİVERSİTESİ {bolumMetni}";

        var yil = string.IsNullOrWhiteSpace(secenek.OgretimYili)
            ? string.Join(", ", belgeler.Select(OgretimYili).Where(y => y != null).Distinct())
            : secenek.OgretimYili;
        s.Cell("B3").Value = $"{(string.IsNullOrWhiteSpace(yil) ? "……-……" : yil)}   EĞİTİM ÖĞRETİM DÖNEMİ STAJ BAŞVURU LİSTESİ";

        // Şablondaki 17 satır yetmezse son satırın altına aynı biçimde satır ekle
        var eklenen = Math.Max(0, belgeler.Count - SablondakiSatir);
        if (eklenen > 0)
        {
            s.Row(IlkSatir + SablondakiSatir - 1).InsertRowsBelow(eklenen);
        }

        for (var i = 0; i < belgeler.Count; i++)
        {
            SatirYaz(s, IlkSatir + i, i + 1, belgeler[i]);
        }

        // İmza bölümü (eklenen satır kadar aşağı kaydı)
        var t = TarihSatiri + eklenen;
        s.Cell(t, Adi).Value = $"Tarih : {secenek.Tarih:dd.MM.yyyy}";
        if (!string.IsNullOrWhiteSpace(secenek.Duzenleyen))
            s.Cell(t + 2, Adi).Value = $"Adı-Soyadı: {secenek.Duzenleyen}";
        if (!string.IsNullOrWhiteSpace(secenek.Telefon))
            s.Cell(t + 3, Adi).Value = $"Telefon : {secenek.Telefon}";

        // Yatay A4, tek sayfa genişliğinde yazdırılsın (İşletme sütunu ikinci sayfaya taşmasın)
        s.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        s.PageSetup.PaperSize = XLPaperSize.A4Paper;
        s.PageSetup.FitToPages(1, 0);
    }

    private static void SatirYaz(IXLWorksheet s, int satir, int sira, Document b)
    {
        var o = b.Student;
        var st = b.StajBilgisi;
        string? Okunan(string alan) =>
            b.OkunanAlanlar.FirstOrDefault(a => a.AlanAdi == alan)?.Deger is { Length: > 0 } d ? d.Trim() : null;

        s.Cell(satir, SiraNo).Value = sira;

        var (ad, soyad) = AdSoyadAyir(o?.AdSoyad ?? Okunan(Ek16Alanlari.AdSoyad));
        s.Cell(satir, Adi).Value = ad;
        s.Cell(satir, Soyadi).Value = soyad;

        // * 99 ile başlayan numaralar yabancı uyruklu: uyruk da yazılır
        var tc = o?.TcKimlikNo ?? Okunan(Ek16Alanlari.TcKimlikNo) ?? "";
        var uyruk = o?.Uyruk ?? Okunan(Ek16Alanlari.Uyruk);
        var yabanci = tc.StartsWith("99") || Student.YabanciUyrukMu(uyruk);
        var tcHucre = s.Cell(satir, TcUyruk);
        tcHucre.Value = yabanci ? $"{tc}\n{uyruk}" : tc;  // metin olarak: 11 hane bilimsel gösterime dönmesin
        tcHucre.Style.Alignment.WrapText = yabanci;

        TarihYaz(s.Cell(satir, DogumTarihi), o?.DogumTarihi ?? Tarih(Okunan(Ek16Alanlari.DogumTarihi)));

        // ** Ek-16'da işaretlenen rakam
        var saglik = SaglikRakami(Okunan(Ek16Alanlari.SaglikYardimiStatusu), o?.SaglikYardimiStatusu);
        var saglikHucre = s.Cell(satir, Saglik);
        if (saglik.HasValue) saglikHucre.Value = saglik.Value;
        saglikHucre.Style.NumberFormat.Format = "0"; // şablonda bu sütun yanlışlıkla tarih biçimli

        TarihYaz(s.Cell(satir, StajBaslangic), Tarih(Okunan(Ek16Alanlari.StajBaslangic)) ?? st?.StajBaslangic);
        TarihYaz(s.Cell(satir, StajBitis), Tarih(Okunan(Ek16Alanlari.StajBitis)) ?? st?.StajBitis);

        if (int.TryParse(Okunan(Ek16Alanlari.StajGunSayisi), out var gun))
            s.Cell(satir, GunSayisi).Value = gun;

        // Devam etmediği günler staj bittikten sonra bilinir; başvuru listesinde boş kalır
        s.Cell(satir, DevamEtmedigi).Clear(XLClearOptions.Contents);

        var yurtdisi = Okunan(Ek16Alanlari.YurtdisiStaji)?.ToUpper(Tr);
        s.Cell(satir, Yurtdisi).Value = yurtdisi switch
        {
            "E" or "EVET" => "E",
            "H" or "HAYIR" => "H",
            _ => yurtdisi ?? ""
        };

        var isletmeAdi = Okunan(Ek16Alanlari.IsyeriAdi) ?? st?.IsyeriAdi;
        var isletmeAdresi = Okunan(Ek16Alanlari.IsyeriAdresi) ?? st?.IsyeriAdresi;
        var isletme = s.Cell(satir, Isletme);
        isletme.Value = string.Join(" - ", new[] { isletmeAdi, isletmeAdresi }.Where(x => !string.IsNullOrWhiteSpace(x)));
        isletme.Style.Alignment.WrapText = true;

        // Şablonda satır yüksekliği tek satırlık (12.6); uzun adres ya da "T.C. No + uyruk" sığsın diye büyüt
        var satirSayisi = Math.Max(yabanci ? 2 : 1, (int)Math.Ceiling(isletme.GetString().Length / 32.0));
        s.Row(satir).Height = Math.Max(12.6, satirSayisi * 11.5);
    }

    // ---------------- Yardımcılar ----------------

    private static void TarihYaz(IXLCell hucre, DateTime? tarih)
    {
        if (tarih is null) return;
        hucre.Value = tarih.Value.Date;
        hucre.Style.DateFormat.Format = "dd.mm.yyyy";
    }

    /// <summary>"Mevlüt Alp Kılınç" → ("Mevlüt Alp", "Kılınç"): son kelime soyadı.</summary>
    public static (string Ad, string Soyad) AdSoyadAyir(string? adSoyad)
    {
        var parcalar = (adSoyad ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parcalar.Length switch
        {
            0 => ("", ""),
            1 => (parcalar[0], ""),
            _ => (string.Join(" ", parcalar[..^1]), parcalar[^1])
        };
    }

    /// <summary>Belgede işaretli kutu (tek rakam) öncelikli; yoksa profildeki seçenek.</summary>
    public static int? SaglikRakami(string? okunan, string? profil)
    {
        if (okunan is { Length: 1 } && char.IsDigit(okunan[0])) return okunan[0] - '0';
        var p = string.IsNullOrWhiteSpace(profil) ? null : ComparisonService.SaglikSecenegi(profil);
        return p is { Length: 1 } && char.IsDigit(p[0]) ? p[0] - '0' : null;
    }

    /// <summary>"2026-2027 Bahar" → "2026-2027"</summary>
    public static string? OgretimYili(Document b)
    {
        var metin = b.StajBilgisi?.Ek16TeslimYili
                    ?? b.OkunanAlanlar.FirstOrDefault(a => a.AlanAdi == Ek16Alanlari.Ek16TeslimYili)?.Deger;
        var m = Regex.Match(metin ?? "", @"(\d{4})\s*[-/]\s*(\d{4})");
        return m.Success ? $"{m.Groups[1].Value}-{m.Groups[2].Value}" : null;
    }

    public static string BolumAdi(Document b) =>
        string.IsNullOrWhiteSpace(b.Student?.Bolum) ? "Bölüm belirtilmemiş" : b.Student!.Bolum!.Trim();

    private static DateTime? Tarih(string? metin) =>
        DateTime.TryParseExact(metin, new[] { "dd.MM.yyyy", "d.M.yyyy", "dd/MM/yyyy", "yyyy-MM-dd" }, Tr,
            DateTimeStyles.None, out var t) ? t : null;

    /// <summary>Excel sayfa adı: en fazla 31 karakter, [ ] : * ? / \ olamaz.</summary>
    private static string SayfaAdi(string bolum)
    {
        var ad = Regex.Replace(bolum, @"[\[\]:*?/\\]", " ").Trim();
        return ad.Length > 31 ? ad[..31] : ad;
    }

    /// <summary>İndirilen dosyanın adı, örn. "Ek17_Yazilim_Muhendisligi_2026-2027.xlsx"</summary>
    public static string DosyaAdi(string? bolum, string? yil)
    {
        var parca = string.IsNullOrWhiteSpace(bolum) ? "Tum_Bolumler" : bolum;
        var s = parca.Replace('ı', 'i').Replace('İ', 'I').Replace('ş', 's').Replace('Ş', 'S').Replace('ğ', 'g')
            .Replace('Ğ', 'G').Replace('ü', 'u').Replace('Ü', 'U').Replace('ö', 'o').Replace('Ö', 'O')
            .Replace('ç', 'c').Replace('Ç', 'C');
        s = Regex.Replace(s, @"[^A-Za-z0-9]+", "_").Trim('_');
        return $"Ek17_{s}{(string.IsNullOrWhiteSpace(yil) ? "" : "_" + yil)}.xlsx";
    }
}
