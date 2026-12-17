using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace StajEvrakSistemi.Services;

/// <summary>
/// Google Form'un ağa çıkmayan (saf) kısmı: adres kontrolü, sayfadaki soruların çözülmesi,
/// soru başlıklarının sistem alanlarıyla eşlenmesi ve gönderilecek "entry.X=değer" paketinin hazırlanması.
/// HTTP işleri <see cref="GoogleFormIntegrationService"/>'te. Ayrı olduğu için birim testiyle denenebilir.
/// </summary>
public static class GoogleFormAyristirici
{
    // https://docs.google.com/forms/d/e/<yayın-id>/viewform  (sorgu kısmı serbest: ?usp=sf_link vb.)
    private static readonly Regex FormYoluRegex =
        new(@"^/forms/d/e/(?<id>[A-Za-z0-9_-]{20,})/(viewform|formResponse)/?$", RegexOptions.Compiled);

    // Google'ın "URL'yi kısalt" bağlantısı: https://forms.gle/AbC123
    private static readonly Regex KisaLinkRegex =
        new(@"^https://forms\.gle/[A-Za-z0-9]+/?$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex VeriRegex =
        new(@"FB_PUBLIC_LOAD_DATA_\s*=\s*(?<json>.*?);\s*</script>", RegexOptions.Singleline | RegexOptions.Compiled);

    // Model alanı → form başlığında aranacak ifadeler (sadeleştirilmiş: büyük harf, Türkçe harfsiz).
    // Bir başlık, listedeki ifadelerden birinin TÜM kelimelerini içeriyorsa eşleşir. Sıra önemli: özelden genele
    // (örn. "Önceki staj gün sayısı" StajGunSayisi'ndan, "İşyeri adresi" İşyeri adından, "E-posta adresi" Adres'ten önce).
    private static readonly (string Alan, string[] Ifadeler)[] BaslikEslemeleri =
    {
        ("OncekiStajGunSayisi", new[] { "ONCEKI STAJ", "DAHA ONCE", "ONCEKI GUN" }),
        ("StajBaslangic", new[] { "STAJ BASLAMA", "BASLAMA TARIHI", "BASLANGIC TARIHI", "STAJ BASLANGIC" }),
        ("StajBitis",     new[] { "STAJ BITIS", "BITIS TARIHI" }),
        ("StajGunSayisi", new[] { "GUN SAYISI", "STAJ GUNU", "STAJ SURESI" }),
        ("TcKimlikNo",    new[] { "KIMLIK", "TC NO", "TCKN" }),
        ("OgrenciNo",     new[] { "OGRENCI NO", "OGRENCI NUMARASI", "OKUL NO", "NUMARA" }),
        ("AdSoyad",       new[] { "AD SOYAD", "ADI SOYADI", "ISIM SOYISIM", "AD SOYADI" }),
        ("DogumTarihi",   new[] { "DOGUM TARIHI" }),
        ("OgretimYili",   new[] { "OGRETIM YILI", "EGITIM YILI", "AKADEMIK YIL", "DONEM" }),
        ("IsyeriAdresi",  new[] { "ISYERI ADRESI", "IS YERI ADRESI", "STAJ YERI ADRESI", "FIRMA ADRESI", "KURUM ADRESI", "ISLETME ADRESI",
                                  "ISYERI ADRES", "IS YERI ADRES", "STAJ YERI ADRES", "FIRMA ADRES", "KURUM ADRES", "ISLETME ADRES" }),
        ("IsyeriAdi",     new[] { "STAJ YERI", "ISYERI", "IS YERI", "FIRMA", "KURUM", "ISLETME" }),
        ("SaglikYardimiStatusu", new[] { "SAGLIK" }),
        ("Uyruk",         new[] { "UYRUK" }),
        ("Bolum",         new[] { "BOLUM" }),
        ("Email",         new[] { "E POSTA", "EPOSTA", "MAIL" }),
        ("Telefon",       new[] { "TELEFON", "GSM", "CEP" }),
        ("Adres",         new[] { "ADRES", "ADRESI", "IKAMET", "IKAMETGAH", "IKAMETGAHI" }),
    };

    /// <summary>
    /// Biçim kontrolü (ağa çıkmaz). Profil sayfası pop-up uyarısı için de kullanılır.
    /// Geçerliyse formResponse adresini döner.
    /// </summary>
    public static bool UrlGecerliMi(string? url, out Uri? formResponseUrl, out string hata)
    {
        formResponseUrl = null;
        hata = string.Empty;

        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri))
        {
            hata = "Geçerli bir adres girin.";
            return false;
        }
        if (uri.Scheme != Uri.UriSchemeHttps || !uri.Host.Equals("docs.google.com", StringComparison.OrdinalIgnoreCase))
        {
            hata = "Adres https://docs.google.com/forms/... ile başlamalı.";
            return false;
        }

        var eslesme = FormYoluRegex.Match(uri.AbsolutePath);
        if (!eslesme.Success)
        {
            hata = uri.AbsolutePath.EndsWith("/edit")
                ? "Bu, formun düzenleme linki. Formdaki \"Gönder\" düğmesinden alınan yanıt linkini (…/viewform) girin."
                : "Adres bir Google Form yanıt linki değil (…/forms/d/e/…/viewform olmalı).";
            return false;
        }

        formResponseUrl = new Uri($"https://docs.google.com/forms/d/e/{eslesme.Groups["id"].Value}/formResponse");
        return true;
    }

    /// <summary>Google'ın kısa form bağlantısı mı (https://forms.gle/…)? Ağa çıkmadan; çözümlemesi HTTP servisinde.</summary>
    public static bool KisaLinkMi(string? url) => url is not null && KisaLinkRegex.IsMatch(url.Trim());

    /// <summary>
    /// Sayfadaki "var FB_PUBLIC_LOAD_DATA_ = [...]" dizisini çözer.
    /// Yapı: veri[1][1] = sorular; her soru [itemId, başlık, açıklama, tür, [[entryId, seçenekler, zorunlu, ...]]]
    /// </summary>
    public static List<FormSorusu>? SorulariAyristir(string html)
    {
        var m = VeriRegex.Match(html);
        if (!m.Success)
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(m.Groups["json"].Value);
            var ogeler = doc.RootElement[1][1];
            var sorular = new List<FormSorusu>();

            foreach (var oge in ogeler.EnumerateArray())
            {
                var baslik = oge[1].ValueKind == JsonValueKind.String ? oge[1].GetString()! : string.Empty;
                var tur = oge[3].GetInt32();

                if (tur == FormSorusu.TurBolumBasligi)
                {
                    sorular.Add(new FormSorusu(baslik, 0, tur, false)); // sayfa sayısı için tutulur
                    continue;
                }
                if (oge.GetArrayLength() < 5 || oge[4].ValueKind != JsonValueKind.Array)
                {
                    continue; // açıklama/görsel gibi soru olmayan öğeler
                }

                var giris = oge[4][0];
                var zorunlu = giris.GetArrayLength() > 2 && giris[2].ValueKind == JsonValueKind.Number && giris[2].GetInt32() == 1;
                sorular.Add(new FormSorusu(baslik, giris[0].GetInt64(), tur, zorunlu));
            }
            return sorular;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or IndexOutOfRangeException)
        {
            return null; // Google yapıyı değiştirdiyse
        }
    }

    /// <summary>Soru başlıklarına göre gönderilecek alanlar, eşleşen sorular ve eşleşmeyen zorunlu sorular.</summary>
    public static (List<KeyValuePair<string, string>> Alanlar, Dictionary<string, string> Eslesen, List<string> EksikZorunlu)
        GonderimPaketi(IReadOnlyList<FormSorusu> sorular, StajBasvuru basvuru)
    {
        var degerler = AlanDegerleri(basvuru);
        var alanlar = new List<KeyValuePair<string, string>>();
        var eslesen = new Dictionary<string, string>();
        var eksikZorunlu = new List<string>();

        foreach (var soru in sorular.Where(s => s.EntryId != 0))
        {
            var alan = BasligaGoreAlan(soru.Baslik);
            if (alan == null || !degerler.TryGetValue(alan, out var deger) || deger == null)
            {
                if (soru.Zorunlu) eksikZorunlu.Add(soru.Baslik);
                continue;
            }

            AlanEkle(alanlar, soru, deger);
            eslesen[soru.Baslik] = alan;
        }

        // Çok sayfalı formlarda Google hangi sayfaların görüldüğünü ister: "0,1,2"
        var sayfaSayisi = sorular.Count(s => s.Tur == FormSorusu.TurBolumBasligi) + 1;
        alanlar.Add(new("pageHistory", string.Join(",", Enumerable.Range(0, sayfaSayisi))));
        alanlar.Add(new("fvv", "1"));

        return (alanlar, eslesen, eksikZorunlu);
    }

    /// <summary>
    /// Elle eşleme: StajBasvuru → "entry.ID=değer" listesi. FormUrlEncodedContent bu listeyi
    /// application/x-www-form-urlencoded gövdeye çevirir (Türkçe karakterler otomatik kodlanır).
    /// </summary>
    public static List<KeyValuePair<string, string>> PaketOlustur(StajBasvuru b, IReadOnlyDictionary<string, string> eslemeler)
    {
        var liste = new List<KeyValuePair<string, string>>();
        foreach (var (alan, deger) in AlanDegerleri(b))
        {
            if (deger != null && eslemeler.TryGetValue(alan, out var entry))
            {
                liste.Add(new(entry, deger));          // örn. ("entry.123456789", "Ahmet Yılmaz")
            }
        }
        return liste;
    }

    /// <summary>Gönderimden sonra dönen sayfa onay sayfası mı? (Türkçe / İngilizce arayüz ve onay mesajı kutusu)</summary>
    public static bool OnaySayfasiMi(string html) =>
        html.Contains("freebirdFormviewerViewResponseConfirmationMessage") || html.Contains("vHW8K") ||
        Regex.IsMatch(html, "Yanıtınız kaydedildi|Yanıtınız gönderildi|has been recorded", RegexOptions.IgnoreCase);

    /// <summary>Başlığın eşlendiği sistem alanı (örn. "Öğrenci Numarası" → "OgrenciNo"), yoksa null.</summary>
    public static string? BasligaGoreAlan(string baslik)
    {
        var kelimeler = Sadelestir(baslik).Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        foreach (var (alan, ifadeler) in BaslikEslemeleri)
        {
            if (ifadeler.Any(i => i.Split(' ').All(kelimeler.Contains)))
            {
                return alan;
            }
        }
        return null;
    }

    private static Dictionary<string, string?> AlanDegerleri(StajBasvuru b) => new()
    {
        ["AdSoyad"] = b.AdSoyad,
        ["OgrenciNo"] = b.OgrenciNo,
        ["TcKimlikNo"] = b.TcKimlikNo,
        ["Bolum"] = b.Bolum,
        ["Email"] = b.Email,
        ["Telefon"] = b.Telefon,
        ["IsyeriAdi"] = b.IsyeriAdi,
        ["OgretimYili"] = b.OgretimYili,
        ["Uyruk"] = b.Uyruk,
        ["DogumTarihi"] = b.DogumTarihi?.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture),
        ["StajBaslangic"] = b.StajBaslangic.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture),
        ["StajBitis"] = b.StajBitis.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture),
        ["StajGunSayisi"] = b.StajGunSayisi > 0 ? b.StajGunSayisi.ToString(CultureInfo.InvariantCulture) : null,
        ["Adres"] = b.Adres,
        ["IsyeriAdresi"] = b.IsyeriAdresi,
        ["SaglikYardimiStatusu"] = b.SaglikYardimiStatusu,
        ["OncekiStajGunSayisi"] = b.OncekiStajGunSayisi?.ToString(CultureInfo.InvariantCulture)
    };

    /// <summary>Tarih sorusu ise Google'ın beklediği _year/_month/_day parçalarına böler.</summary>
    private static void AlanEkle(List<KeyValuePair<string, string>> alanlar, FormSorusu soru, string deger)
    {
        var anahtar = $"entry.{soru.EntryId}";
        if (soru.Tur == FormSorusu.TurTarih &&
            DateTime.TryParseExact(deger, "dd.MM.yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t))
        {
            alanlar.Add(new($"{anahtar}_year", t.Year.ToString()));
            alanlar.Add(new($"{anahtar}_month", t.Month.ToString()));
            alanlar.Add(new($"{anahtar}_day", t.Day.ToString()));
            return;
        }
        alanlar.Add(new(anahtar, deger));
    }

    private static string Sadelestir(string metin)
    {
        var s = metin.ToUpper(new CultureInfo("tr-TR"))
            .Replace('İ', 'I').Replace('Ş', 'S').Replace('Ğ', 'G')
            .Replace('Ü', 'U').Replace('Ö', 'O').Replace('Ç', 'C')
            .Replace('Â', 'A').Replace('Î', 'I').Replace('Û', 'U'); // şapkalı harfler (İkametgâh)
        var sb = new StringBuilder();
        foreach (var c in s) sb.Append(char.IsLetterOrDigit(c) ? c : ' ');
        return Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
    }
}
