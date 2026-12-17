using System.Globalization;
using System.Text.RegularExpressions;
using StajEvrakSistemi.Models;
using StajEvrakSistemi.Readers;
using StajEvrakSistemi.Validators;

namespace StajEvrakSistemi.Services;

/// <summary>Bir kuralın ihtiyaç duyduğu her şey: belgeden okunanlar, öğrenci, staj formu, teslim tarihi, tatiller.</summary>
public class KuralBaglami
{
    public required Dictionary<string, string> Alanlar { get; init; }
    public required Student Ogrenci { get; init; }
    public required StajBilgisi Staj { get; init; }
    public required DateTime TeslimTarihi { get; init; }
    public required ResmiTatilTakvimi Tatiller { get; init; }

    /// <summary>Belgeden okunan değer (yoksa null).</summary>
    public string? Deger(string alan) => Alanlar.TryGetValue(alan, out var d) ? d : null;

    public bool BosMu(string alan) => string.IsNullOrWhiteSpace(Deger(alan));
}

/// <summary>
/// Gereksinim 6: belgeye uygulanan kurallar. Her kural ayrı bir sınıftır (Strategy);
/// BelgeIslemeService hepsini sırayla çalıştırır. Yeni kural = yeni sınıf, başka kod değişmez.
/// </summary>
public interface IBelgeKurali
{
    string Ad { get; }
    IEnumerable<ValidationIssue> Denetle(KuralBaglami b);
}

/// <summary>Kurallar için ortak yardımcılar.</summary>
public abstract class BelgeKurali : IBelgeKurali
{
    public abstract string Ad { get; }
    public abstract IEnumerable<ValidationIssue> Denetle(KuralBaglami b);

    protected static ValidationIssue Hata(string alan, string? okunan, string mesaj, IssueTuru tur = IssueTuru.FormatHatasi) =>
        new() { AlanAdi = alan, OkunanDeger = okunan, Mesaj = mesaj, Tur = tur };

    protected static ValidationIssue Bos(string alan, string mesaj) =>
        new() { AlanAdi = alan, Mesaj = mesaj, Tur = IssueTuru.BosAlan };

    protected static ValidationIssue Uyari(string alan, string? okunan, string mesaj) =>
        new() { AlanAdi = alan, OkunanDeger = okunan, Mesaj = mesaj, Tur = IssueTuru.Uyari };

    protected static readonly CultureInfo Tr = new("tr-TR");

    protected static DateTime? Tarih(string? deger) =>
        DateTime.TryParseExact(deger?.Trim(), new[] { "dd.MM.yyyy", "d.M.yyyy", "dd/MM/yyyy", "yyyy-MM-dd" },
            Tr, DateTimeStyles.None, out var t) ? t : null;

    protected static int? Sayi(string? deger) => int.TryParse(deger?.Trim(), out var s) ? s : null;
}

/// <summary>
/// Belgede doldurulması zorunlu alanlar boş mu? (Faks ve web adresi isteğe bağlı.)
/// Ayrıca E/H sorularının cevabı E ya da H olmalı.
/// </summary>
public class ZorunluAlanKurali : BelgeKurali
{
    public override string Ad => "Boş alan kontrolü";

    private static readonly string[] Zorunlu =
    {
        Ek16Alanlari.TcKimlikNo, Ek16Alanlari.Uyruk, Ek16Alanlari.Bolum, Ek16Alanlari.AdSoyad,
        Ek16Alanlari.OncekiStajGunSayisi, Ek16Alanlari.DogumTarihi, Ek16Alanlari.Ek16TeslimYili,
        Ek16Alanlari.OgrenciNo, Ek16Alanlari.Adres, Ek16Alanlari.SaglikYardimiStatusu,
        Ek16Alanlari.IsyeriAdi, Ek16Alanlari.HizmetAlani, Ek16Alanlari.IsyeriTelefon, Ek16Alanlari.IsyeriEmail,
        Ek16Alanlari.MuhendisSayisi, Ek16Alanlari.IsyeriAdresi, Ek16Alanlari.YurtdisiStaji,
        Ek16Alanlari.StajBaslangic, Ek16Alanlari.StajBitis, Ek16Alanlari.StajGunSayisi,
        Ek16Alanlari.HaftaSonuCalisiliyor, Ek16Alanlari.CalisanSayisi, Ek16Alanlari.UcretAliyor
    };

    private static readonly string[] EvetHayir =
    {
        Ek16Alanlari.YurtdisiStaji, Ek16Alanlari.HaftaSonuCalisiliyor, Ek16Alanlari.UcretAliyor
    };

    public override IEnumerable<ValidationIssue> Denetle(KuralBaglami b)
    {
        foreach (var alan in Zorunlu.Where(b.BosMu))
        {
            yield return Bos(alan, "Belgede bu alan boş bırakılmış");
        }

        foreach (var alan in EvetHayir.Where(a => !b.BosMu(a)))
        {
            var d = b.Deger(alan)!.Trim().ToUpper(Tr);
            if (d is not ("E" or "H" or "EVET" or "HAYIR"))
            {
                yield return Hata(alan, b.Deger(alan), "Cevap E (evet) ya da H (hayır) olmalı");
            }
        }

        var saglik = b.Deger(Ek16Alanlari.SaglikYardimiStatusu);
        if (saglik?.Contains(',') == true)
        {
            yield return Hata(Ek16Alanlari.SaglikYardimiStatusu, saglik, "Sağlık yardım statüsünde yalnızca bir kutu işaretlenmeli");
        }
    }
}

/// <summary>
/// 6.1 – Adres, telefon ve e-posta biçimleri.
/// Adres: Mahalle, Cadde/Sokak, Bina No, Daire No, İlçe/İl sırası. Telefon: +90 xxx xxx xx xx.
/// Öğrencinin hem e-postası hem telefonu olmalı; faks boş olabilir ama doluysa telefon biçiminde olmalı.
/// </summary>
public class IletisimKurali : BelgeKurali
{
    public override string Ad => "6.1 Adres, telefon, e-posta";

    private static readonly IFieldValidator AdresV = new AdresValidator();
    private static readonly IFieldValidator TelefonV = new TelefonValidator();
    private static readonly IFieldValidator EpostaV = new EmailValidator();

    public override IEnumerable<ValidationIssue> Denetle(KuralBaglami b)
    {
        foreach (var alan in new[] { Ek16Alanlari.Adres, Ek16Alanlari.IsyeriAdresi })
        {
            if (b.BosMu(alan)) continue;
            var hata = AdresV.Validate(b.Deger(alan));
            if (hata != null) yield return Hata(alan, b.Deger(alan), Buyut(hata));
        }

        // Öğrenci: e-posta ve telefon birlikte zorunlu
        if (b.BosMu(Ek16Alanlari.Telefon))
            yield return Bos(Ek16Alanlari.Telefon, "Öğrencinin telefon numarası yazılmalı (e-posta ve telefon birlikte zorunlu)");
        if (b.BosMu(Ek16Alanlari.Email))
            yield return Bos(Ek16Alanlari.Email, "Öğrencinin e-posta adresi yazılmalı (e-posta ve telefon birlikte zorunlu)");

        foreach (var alan in new[] { Ek16Alanlari.Telefon, Ek16Alanlari.IsyeriTelefon, Ek16Alanlari.IsverenTelefon, Ek16Alanlari.IsyeriFax })
        {
            if (b.BosMu(alan)) continue; // faks boş olabilir; diğerlerinin boşluğu ayrı kuralda
            var hata = TelefonV.Validate(b.Deger(alan));
            if (hata != null) yield return Hata(alan, b.Deger(alan), "Telefon +90 xxx xxx xx xx biçiminde olmalı");
        }

        foreach (var alan in new[] { Ek16Alanlari.Email, Ek16Alanlari.IsyeriEmail, Ek16Alanlari.IsverenEmail })
        {
            if (b.BosMu(alan)) continue;
            var hata = EpostaV.Validate(b.Deger(alan));
            if (hata != null) yield return Hata(alan, b.Deger(alan), "E-posta adresi geçersiz (ad@alanadi.uzanti biçiminde olmalı)");
        }
    }

    private static string Buyut(string m) => char.ToUpper(m[0], Tr) + m[1..];
}

/// <summary>
/// 6.2 – Kimlik numarası. Uyruk T.C. ise 11 hane, 0 ile başlamaz (+ algoritma kontrolü uyarı olarak);
/// yabancı uyruklu ise 11 hane ve 99 ile başlar.
/// </summary>
public class KimlikKurali : BelgeKurali
{
    public override string Ad => "6.2 Kimlik numarası";

    public override IEnumerable<ValidationIssue> Denetle(KuralBaglami b)
    {
        var no = b.Deger(Ek16Alanlari.TcKimlikNo);
        if (string.IsNullOrWhiteSpace(no)) yield break;

        // Uyruk belgede okunamadıysa profildeki uyruk kullanılır
        var uyruk = b.BosMu(Ek16Alanlari.Uyruk) ? b.Ogrenci.Uyruk : b.Deger(Ek16Alanlari.Uyruk);
        var hata = KimlikValidatorSecici.Sec(uyruk).Validate(no);
        if (hata != null)
        {
            yield return Hata(Ek16Alanlari.TcKimlikNo, no, char.ToUpper(hata[0], Tr) + hata[1..]);
            yield break;
        }

        if (!Student.YabanciUyrukMu(uyruk) && !TcAlgoritmasiGecerli(no.Trim()))
        {
            yield return Uyari(Ek16Alanlari.TcKimlikNo, no, "T.C. kimlik numarası doğrulama algoritmasına uymuyor, kontrol edin");
        }
    }

    /// <summary>
    /// 10. hane = ((1.+3.+5.+7.+9. haneler) × 7 − (2.+4.+6.+8. haneler)) mod 10
    /// 11. hane = (ilk 10 hanenin toplamı) mod 10
    /// </summary>
    public static bool TcAlgoritmasiGecerli(string tc)
    {
        if (!Regex.IsMatch(tc, @"^[1-9]\d{10}$")) return false;
        var d = tc.Select(c => c - '0').ToArray();
        var tek = d[0] + d[2] + d[4] + d[6] + d[8];
        var cift = d[1] + d[3] + d[5] + d[7];
        var onuncu = ((tek * 7 - cift) % 10 + 10) % 10;
        var onBirinci = d.Take(10).Sum() % 10;
        return d[9] == onuncu && d[10] == onBirinci;
    }
}

/// <summary>
/// 6.3 – Tarihler:
///  - Öğretim yılı "2026-2027 Bahar" biçiminde ve yıllar ardışık olmalı; staj bu öğretim yılına uygun yılda başlamalı.
///  - Belge, staj başlangıcından en az 30 gün önce teslim edilmeli (değilse en erken başlama tarihi önerilir).
///  - Staj gün sayısı: seçilen çalışma günleri, resmi tatiller düşülerek hesaplanır ve belgedekiyle karşılaştırılır.
/// </summary>
public class TarihKurali : BelgeKurali
{
    public const int EnAzGunOnce = 30;

    public override string Ad => "6.3 Tarihler ve staj gün sayısı";

    private static readonly Regex OgretimYili =
        new(@"^(?<y1>\d{4})\s*[-/]\s*(?<y2>\d{4})\s+(?<donem>G[üu]z|Bahar|Yaz)$", RegexOptions.IgnoreCase); // yarıyıl zorunlu (6.3)

    public override IEnumerable<ValidationIssue> Denetle(KuralBaglami b)
    {
        // --- Öğretim yılı ---
        var yil = b.Deger(Ek16Alanlari.Ek16TeslimYili)?.Trim();
        int? y1 = null, y2 = null;
        if (!string.IsNullOrEmpty(yil))
        {
            var m = OgretimYili.Match(yil);
            if (!m.Success)
            {
                yield return Hata(Ek16Alanlari.Ek16TeslimYili, yil, "Öğretim yılı yarıyılla birlikte \"2026-2027 Bahar\" biçiminde olmalı (Güz / Bahar / Yaz)");
            }
            else
            {
                y1 = int.Parse(m.Groups["y1"].Value);
                y2 = int.Parse(m.Groups["y2"].Value);
                if (y2 != y1 + 1)
                {
                    yield return Hata(Ek16Alanlari.Ek16TeslimYili, yil, $"Öğretim yılındaki yıllar ardışık olmalı ({y1}-{y1 + 1} gibi)");
                    y1 = y2 = null;
                }
            }
        }

        // --- Staj tarihleri ---
        var bas = Tarih(b.Deger(Ek16Alanlari.StajBaslangic));
        var bit = Tarih(b.Deger(Ek16Alanlari.StajBitis));
        if (!b.BosMu(Ek16Alanlari.StajBaslangic) && bas == null)
            yield return Hata(Ek16Alanlari.StajBaslangic, b.Deger(Ek16Alanlari.StajBaslangic), "Tarih gg.aa.yyyy biçiminde olmalı");
        if (!b.BosMu(Ek16Alanlari.StajBitis) && bit == null)
            yield return Hata(Ek16Alanlari.StajBitis, b.Deger(Ek16Alanlari.StajBitis), "Tarih gg.aa.yyyy biçiminde olmalı");

        if (bas == null || bit == null) yield break;

        if (bit < bas)
        {
            yield return Hata(Ek16Alanlari.StajBitis, b.Deger(Ek16Alanlari.StajBitis), "Staj bitiş tarihi başlangıçtan önce olamaz");
            yield break;
        }

        if (y1 != null && bas.Value.Year != y1 && bas.Value.Year != y2)
        {
            yield return Hata(Ek16Alanlari.StajBaslangic, b.Deger(Ek16Alanlari.StajBaslangic),
                $"Staj tarihi öğretim yılıyla ({yil}) uyumlu değil; staj {y1} ya da {y2} yılında olmalı");
        }

        // --- 30 gün kuralı ---
        var teslim = b.TeslimTarihi.Date;
        var kalan = (bas.Value - teslim).Days;
        if (kalan < EnAzGunOnce)
        {
            // 6.3: önerilen teslim tarihi = başlangıçtan 30 gün önce; o tarih geçtiyse en erken başlangıç da gösterilir
            var onerilenTeslim = bas.Value.Date.AddDays(-EnAzGunOnce);
            var enErkenBaslangic = teslim.AddDays(EnAzGunOnce);
            yield return Hata(Ek16Alanlari.StajBaslangic, b.Deger(Ek16Alanlari.StajBaslangic),
                $"Belge staj başlangıcından en az {EnAzGunOnce} gün önce teslim edilmeli (kalan: {kalan} gün). " +
                $"{bas.Value:dd.MM.yyyy} başlangıcı için önerilen teslim tarihi en geç {onerilenTeslim:dd.MM.yyyy}; " +
                $"bugün teslim edilirse staj en erken {enErkenBaslangic:dd.MM.yyyy} tarihinde başlayabilir");
        }

        // --- Staj gün sayısı ---
        var gunler = b.Staj.CalisilanGunler;
        if (gunler.Count == 0)
        {
            // Gün seçilmeden gün sayısı hesaplanamaz; kontrol sessizce atlanmasın
            yield return Bos(Ek16Alanlari.StajGunSayisi, "Staj yapılacak haftalık çalışma günleri seçilmelidir");
            yield break;
        }

        var hesaplanan = b.Tatiller.IsGunuSay(DateOnly.FromDateTime(bas.Value), DateOnly.FromDateTime(bit.Value), gunler, out var dusulen);
        var belgedeki = Sayi(b.Deger(Ek16Alanlari.StajGunSayisi));
        if (belgedeki != null && belgedeki != hesaplanan)
        {
            var tatilNotu = dusulen.Count == 0 ? "" : $", düşülen resmi tatil: {string.Join(", ", dusulen.Select(t => t.ToString("dd.MM.yyyy")))}";
            yield return new ValidationIssue
            {
                AlanAdi = Ek16Alanlari.StajGunSayisi,
                GirilenDeger = hesaplanan.ToString(),
                OkunanDeger = belgedeki.ToString(),
                Tur = IssueTuru.Uyusmazlik,
                Mesaj = $"Seçtiğin çalışma günlerine göre {hesaplanan} gün hesaplandı{tatilNotu}"
            };
        }

        // Hafta sonu çalışılmıyor denmiş ama cumartesi/pazar seçilmiş
        var haftaSonu = b.Deger(Ek16Alanlari.HaftaSonuCalisiliyor)?.Trim().ToUpper(Tr);
        if (haftaSonu is "H" or "HAYIR" && gunler.Any(g => g is DayOfWeek.Saturday or DayOfWeek.Sunday))
        {
            yield return Uyari(Ek16Alanlari.HaftaSonuCalisiliyor, haftaSonu,
                "Belgede hafta sonu çalışılmadığı yazıyor ama formda cumartesi/pazar seçilmiş");
        }
    }
}

/// <summary>
/// 6.4 – Onay alanları: öğrenci ve staj danışmanı onayı BOŞ olmalı (belge onaydan önce teslim edilir);
/// işveren bölümü tamamen dolu olmalı, kaşe ve imza bulunmalı.
/// </summary>
public class OnayKurali : BelgeKurali
{
    public override string Ad => "6.4 Onay ve imza alanları";

    public override IEnumerable<ValidationIssue> Denetle(KuralBaglami b)
    {
        if (!b.BosMu(Ek16Alanlari.OgrenciOnayi))
            yield return Hata(Ek16Alanlari.OgrenciOnayi, b.Deger(Ek16Alanlari.OgrenciOnayi),
                "Öğrenci onayı bölümü boş bırakılmalı (danışmana teslimde imzalanır)");
        if (!b.BosMu(Ek16Alanlari.DanismanOnayi))
            yield return Hata(Ek16Alanlari.DanismanOnayi, b.Deger(Ek16Alanlari.DanismanOnayi),
                "Staj danışmanı onayı bölümü boş bırakılmalı");

        foreach (var alan in new[] { Ek16Alanlari.IsverenAdSoyad, Ek16Alanlari.IsverenGorev, Ek16Alanlari.IsverenEmail, Ek16Alanlari.IsverenTelefon })
        {
            if (b.BosMu(alan)) yield return Bos(alan, "İşveren / yetkili bölümü tamamen doldurulmalı");
        }

        if (b.BosMu(Ek16Alanlari.IsverenImzaKase))
            yield return Bos(Ek16Alanlari.IsverenImzaKase, "İşveren kaşesi ve imzası yok");
    }
}

/// <summary>
/// 6.5 – Kurumda en az 1 mühendis olmalı. 5'ten az mühendis varsa mühendisin bölümü sorulur
/// (staj formundaki "Mühendisin bölümü" alanı) ve admin için uyarı yazılır.
/// </summary>
public class MuhendisKurali : BelgeKurali
{
    public const int UyariSiniri = 5;

    public override string Ad => "6.5 Mühendis sayısı";

    public override IEnumerable<ValidationIssue> Denetle(KuralBaglami b)
    {
        var deger = b.Deger(Ek16Alanlari.MuhendisSayisi);
        var sayi = Sayi(deger);
        if (sayi == null) yield break; // boşluk ZorunluAlanKurali'nda

        if (sayi < 1)
        {
            yield return Hata(Ek16Alanlari.MuhendisSayisi, deger, "Staj yapılan kurumda en az 1 mühendis çalışmalı");
            yield break;
        }

        if (sayi < UyariSiniri)
        {
            if (string.IsNullOrWhiteSpace(b.Staj.MuhendisBolumu))
            {
                yield return Bos(Ek16Alanlari.MuhendisBolumu, $"Kurumda {UyariSiniri}'ten az mühendis var; mühendisin bölümünü yazın");
            }
            else
            {
                yield return Uyari(Ek16Alanlari.MuhendisSayisi, deger,
                    $"Kurumda {sayi} mühendis var ({UyariSiniri}'ten az). Mühendisin bölümü: {b.Staj.MuhendisBolumu}");
            }
        }
    }
}

/// <summary>Bütün kuralları çalıştırır, aynı alana aynı türden tekrarlanan bulguları birleştirir.</summary>
public class KuralDenetimi
{
    private readonly IEnumerable<IBelgeKurali> _kurallar;
    private readonly ResmiTatilTakvimi _tatiller;

    public KuralDenetimi(IEnumerable<IBelgeKurali> kurallar, ResmiTatilTakvimi tatiller)
    {
        _kurallar = kurallar;
        _tatiller = tatiller;
    }

    public List<ValidationIssue> Denetle(Dictionary<string, string> alanlar, Student ogrenci, StajBilgisi staj, DateTime teslim)
    {
        var baglam = new KuralBaglami { Alanlar = alanlar, Ogrenci = ogrenci, Staj = staj, TeslimTarihi = teslim, Tatiller = _tatiller };
        return _kurallar.SelectMany(k => k.Denetle(baglam)).ToList();
    }

    /// <summary>
    /// Karşılaştırma bulgularına kural bulgularını ekler:
    ///  - aynı alan + aynı tür ikinci kez yazılmaz,
    ///  - taranmış belgede, girilen bilgiyle aynı ya da "küçük farkla" uyuşan alanın biçim hatası
    ///    uyarıya çevrilir (girilen değer profilde zaten biçim kontrolünden geçti) (ör. OCR "@" işaretini "o" okuduysa e-posta biçimi bozuk görünür; belge bu yüzden reddedilmez).
    /// </summary>
    public static List<ValidationIssue> Birlestir(List<ValidationIssue> karsilastirma, IEnumerable<ValidationIssue> kuralBulgulari,
        bool ocr, IReadOnlySet<string>? girilenleUyusan = null)
    {
        var sonuc = new List<ValidationIssue>(karsilastirma);
        foreach (var b in kuralBulgulari)
        {
            if (sonuc.Any(h => h.AlanAdi == b.AlanAdi && h.Tur == b.Tur))
            {
                continue;
            }

            if (ocr && b.Tur == IssueTuru.FormatHatasi &&
                (karsilastirma.Any(h => h.AlanAdi == b.AlanAdi && h.Tur == IssueTuru.Uyari) || girilenleUyusan?.Contains(b.AlanAdi) == true))
            {
                b.Tur = IssueTuru.Uyari;
                b.Mesaj += " — taranmış belgede OCR hatası olabilir, girilen bilgiyle neredeyse aynı";
            }
            sonuc.Add(b);
        }
        return sonuc;
    }
}
