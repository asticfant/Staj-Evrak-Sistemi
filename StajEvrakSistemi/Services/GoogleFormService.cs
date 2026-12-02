using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace StajEvrakSistemi.Services;

// =====================================================================
//  Model: forma gönderilecek bilgiler (Document + Student + StajBilgisi'nden doldurulur)
// =====================================================================
public class StajBasvuru
{
    public string AdSoyad { get; set; } = string.Empty;
    public string OgrenciNo { get; set; } = string.Empty;
    public string TcKimlikNo { get; set; } = string.Empty;
    public string? Bolum { get; set; }
    public string? Email { get; set; }
    public string? Telefon { get; set; }
    public string? IsyeriAdi { get; set; }
    public string? OgretimYili { get; set; }
    public string? Uyruk { get; set; }
    public DateTime? DogumTarihi { get; set; }
    public DateTime StajBaslangic { get; set; }
    public DateTime StajBitis { get; set; }
    public int StajGunSayisi { get; set; }
}

/// <summary>Gönderim sonucu: controller/servis bunu loglar veya ekranda gösterir.</summary>
public class FormGonderimSonucu
{
    public bool Basarili { get; init; }
    public string Mesaj { get; init; } = string.Empty;
    public HttpStatusCode? HttpDurumu { get; init; }

    /// <summary>Formdaki hangi sorunun hangi alanla dolduğu (rapor/hata ayıklama için).</summary>
    public Dictionary<string, string> EslesenSorular { get; init; } = new();

    public static FormGonderimSonucu Hata(string mesaj, HttpStatusCode? kod = null) => new() { Mesaj = mesaj, HttpDurumu = kod };
}

/// <summary>Formdan okunan tek bir soru.</summary>
public record FormSorusu(string Baslik, long EntryId, int Tur, bool Zorunlu)
{
    public const int TurTarih = 9;
    public const int TurBolumBasligi = 8;
}

/// <summary>
/// Google Form'a OAuth olmadan, tarayıcının yaptığı gibi HTTP POST ile yanıt gönderir.
///
///   viewform  →  GET: sayfadaki FB_PUBLIC_LOAD_DATA_ içinden soru başlıkları ve entry ID'leri okunur
///   formResponse → POST: "entry.123456=değer" alanları FormUrlEncodedContent ile gönderilir
///
/// Öğrenci rastgele form linki girdiği için entry ID'ler elle yazılmaz; soru BAŞLIKLARINA göre
/// otomatik eşlenir. İstenirse elle eşleme sözlüğü de verilebilir (GonderAsync'in ikinci aşırı yüklemesi).
/// </summary>
public class GoogleFormIntegrationService
{
    // https://docs.google.com/forms/d/e/<yayın-id>/viewform  (sorgu kısmı serbest: ?usp=sf_link vb.)
    private static readonly Regex FormYoluRegex =
        new(@"^/forms/d/e/(?<id>[A-Za-z0-9_-]{20,})/(viewform|formResponse)/?$", RegexOptions.Compiled);

    private static readonly Regex VeriRegex =
        new(@"FB_PUBLIC_LOAD_DATA_\s*=\s*(?<json>.*?);\s*</script>", RegexOptions.Singleline | RegexOptions.Compiled);

    // Model alanı → form başlığında aranacak ifadeler (sadeleştirilmiş: büyük harf, Türkçe harfsiz).
    // Bir başlık, listedeki ifadelerden birinin TÜM kelimelerini içeriyorsa eşleşir. Sıra önemli: özelden genele.
    private static readonly (string Alan, string[] Ifadeler)[] BaslikEslemeleri =
    {
        ("StajBaslangic", new[] { "STAJ BASLAMA", "BASLAMA TARIHI", "BASLANGIC TARIHI", "STAJ BASLANGIC" }),
        ("StajBitis",     new[] { "STAJ BITIS", "BITIS TARIHI" }),
        ("StajGunSayisi", new[] { "GUN SAYISI", "STAJ GUNU", "STAJ SURESI" }),
        ("TcKimlikNo",    new[] { "KIMLIK", "TC NO", "TCKN" }),
        ("OgrenciNo",     new[] { "OGRENCI NO", "OGRENCI NUMARASI", "OKUL NO", "NUMARA" }),
        ("AdSoyad",       new[] { "AD SOYAD", "ADI SOYADI", "ISIM SOYISIM", "AD SOYADI" }),
        ("DogumTarihi",   new[] { "DOGUM TARIHI" }),
        ("OgretimYili",   new[] { "OGRETIM YILI", "EGITIM YILI", "AKADEMIK YIL", "DONEM" }),
        ("IsyeriAdi",     new[] { "STAJ YERI", "ISYERI", "IS YERI", "FIRMA", "KURUM" }),
        ("Uyruk",         new[] { "UYRUK" }),
        ("Bolum",         new[] { "BOLUM" }),
        ("Email",         new[] { "E POSTA", "EPOSTA", "MAIL" }),
        ("Telefon",       new[] { "TELEFON", "GSM", "CEP" }),
    };

    private readonly HttpClient _http;
    private readonly ILogger<GoogleFormIntegrationService> _log;

    public GoogleFormIntegrationService(HttpClient http, ILogger<GoogleFormIntegrationService> log)
    {
        _http = http;
        _log = log;
    }

    // -----------------------------------------------------------------
    //  1) URL kontrolü
    // -----------------------------------------------------------------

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

    /// <summary>
    /// Biçim + erişim kontrolü: form gerçekten var mı, giriş istemeden açılıyor mu?
    /// Öğrenci URL'yi kaydederken çağrılır.
    /// </summary>
    public async Task<(bool Gecerli, string Mesaj)> UrlDogrulaAsync(string? url, CancellationToken ct = default)
    {
        if (!UrlGecerliMi(url, out _, out var hata))
        {
            return (false, hata);
        }

        var (sorular, okumaHatasi) = await SorulariOkuAsync(url!, ct);
        return sorular == null
            ? (false, okumaHatasi)
            : (true, $"Form bulundu ({sorular.Count} soru).");
    }

    // -----------------------------------------------------------------
    //  2) Formun sorularını okuma (entry ID'leri bulma)
    // -----------------------------------------------------------------

    public async Task<(List<FormSorusu>? Sorular, string Hata)> SorulariOkuAsync(string viewformUrl, CancellationToken ct = default)
    {
        try
        {
            using var yanit = await _http.GetAsync(viewformUrl.Trim(), ct);

            // Kuruma kısıtlı formlar Google giriş sayfasına yönlendirir
            if (yanit.RequestMessage?.RequestUri?.Host.Contains("accounts.google.com") == true)
            {
                return (null, "Form Google hesabıyla giriş istiyor; \"Yanıtlayanların oturum açması gerekir\" ayarı kapalı olmalı.");
            }
            if (yanit.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                return (null, "Form herkese açık değil (Google girişi istiyor). Formun Yayınla / Ayarlar bölümünde " +
                              "yanıtlayanları \"Bağlantıya sahip olan herkes\" yapın; kuruluşla sınırlama ve oturum açma zorunluluğu kapalı olmalı.");
            }
            if (yanit.StatusCode == HttpStatusCode.NotFound)
            {
                return (null, "Form bulunamadı (silinmiş ya da link hatalı).");
            }
            if (!yanit.IsSuccessStatusCode)
            {
                return (null, $"Form açılamadı (HTTP {(int)yanit.StatusCode}).");
            }

            var html = await yanit.Content.ReadAsStringAsync(ct);
            var sorular = SorulariAyristir(html);
            return sorular == null
                ? (null, "Form yanıt kabul etmiyor ya da yapısı okunamadı.")
                : (sorular, string.Empty);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return (null, "Google Form zamanında yanıt vermedi (zaman aşımı).");
        }
        catch (HttpRequestException ex)
        {
            _log.LogWarning(ex, "Google Form okunamadı: {Url}", viewformUrl);
            return (null, "Google Form'a bağlanılamadı.");
        }
    }

    /// <summary>
    /// Sayfadaki "var FB_PUBLIC_LOAD_DATA_ = [...]" dizisini çözer.
    /// Yapı: veri[1][1] = sorular; her soru [itemId, başlık, açıklama, tür, [[entryId, seçenekler, zorunlu, ...]]]
    /// Public: birim testinde örnek HTML ile denenebilsin diye.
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

    // -----------------------------------------------------------------
    //  3) Gönderim
    // -----------------------------------------------------------------

    /// <summary>Otomatik eşleme: formdaki soru başlıklarına göre alanları doldurur.</summary>
    public async Task<FormGonderimSonucu> GonderAsync(string viewformUrl, StajBasvuru basvuru, CancellationToken ct = default)
    {
        if (!UrlGecerliMi(viewformUrl, out var postUrl, out var hata))
        {
            return FormGonderimSonucu.Hata(hata);
        }

        var (sorular, okumaHatasi) = await SorulariOkuAsync(viewformUrl, ct);
        if (sorular == null)
        {
            return FormGonderimSonucu.Hata(okumaHatasi);
        }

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

        if (eksikZorunlu.Count > 0)
        {
            return FormGonderimSonucu.Hata("Formdaki şu zorunlu sorular sistemdeki bir bilgiyle eşleşmedi: " +
                                           string.Join(", ", eksikZorunlu));
        }

        // Çok sayfalı formlarda Google hangi sayfaların görüldüğünü ister: "0,1,2"
        var sayfaSayisi = sorular.Count(s => s.Tur == FormSorusu.TurBolumBasligi) + 1;
        alanlar.Add(new("pageHistory", string.Join(",", Enumerable.Range(0, sayfaSayisi))));
        alanlar.Add(new("fvv", "1"));

        var sonuc = await PostAsync(postUrl!, alanlar, ct);
        return new FormGonderimSonucu
        {
            Basarili = sonuc.Basarili,
            Mesaj = sonuc.Mesaj,
            HttpDurumu = sonuc.HttpDurumu,
            EslesenSorular = eslesen
        };
    }

    /// <summary>
    /// Elle eşleme: entry ID'leri tarayıcıdan bulunup verildiğinde (örn. sabit bir bölüm formu).
    /// eslemeler: { "AdSoyad": "entry.123456789", "StajBaslangic": "entry.987654321", ... }
    /// Tarih soruları için Google'ın tarih sorusu kullanılıyorsa "entry.X_year/_month/_day" ayrı gönderilir;
    /// burada metin ("dd.MM.yyyy") gönderilir, yani formdaki soru "Kısa yanıt" olmalı.
    /// </summary>
    public async Task<FormGonderimSonucu> GonderAsync(string viewformUrl, StajBasvuru basvuru,
        IReadOnlyDictionary<string, string> eslemeler, CancellationToken ct = default)
    {
        if (!UrlGecerliMi(viewformUrl, out var postUrl, out var hata))
        {
            return FormGonderimSonucu.Hata(hata);
        }

        var icerik = PaketOlustur(basvuru, eslemeler);
        return await PostAsync(postUrl!, icerik, ct);
    }

    /// <summary>
    /// ÖRNEK: StajBasvuru → "entry.ID=değer" listesi. FormUrlEncodedContent bu listeyi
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

    private async Task<FormGonderimSonucu> PostAsync(Uri postUrl, List<KeyValuePair<string, string>> alanlar, CancellationToken ct)
    {
        // Ağ hatası / zaman aşımı / 5xx'te bir kez daha dener; 4xx'te denemez (veri hatalıdır, tekrar etse de olmaz)
        const int denemeSayisi = 2;

        for (var deneme = 1; deneme <= denemeSayisi; deneme++)
        {
            try
            {
                using var icerik = new FormUrlEncodedContent(alanlar);
                using var yanit = await _http.PostAsync(postUrl, icerik, ct);
                var govde = await yanit.Content.ReadAsStringAsync(ct);

                if (yanit.IsSuccessStatusCode)
                {
                    // Google başarılı gönderimde "Yanıtınız kaydedildi" onay sayfasını döner (yeni Forms'ta bu sayfada da
                    // FB_PUBLIC_LOAD_DATA_ bulunur). Onay işareti yoksa ve form yeniden gelmişse bir cevap kabul edilmemiştir.
                    if (!OnaySayfasiMi(govde) && govde.Contains("FB_PUBLIC_LOAD_DATA_"))
                    {
                        return FormGonderimSonucu.Hata("Google formu kabul etmedi; bir cevabın biçimi uygun değil.", yanit.StatusCode);
                    }
                    _log.LogInformation("Google Form gönderildi: {Url}", postUrl);
                    return new FormGonderimSonucu { Basarili = true, Mesaj = "Bilgiler Google Form'a gönderildi.", HttpDurumu = yanit.StatusCode };
                }

                if ((int)yanit.StatusCode < 500 || deneme == denemeSayisi)
                {
                    var mesaj = yanit.StatusCode switch
                    {
                        HttpStatusCode.BadRequest => "Google yanıtı reddetti (zorunlu bir soru boş ya da seçenek geçersiz).",
                        HttpStatusCode.NotFound => "Form bulunamadı ya da artık yanıt kabul etmiyor.",
                        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "Form oturum açmayı gerektiriyor.",
                        _ => $"Google Form hata döndürdü (HTTP {(int)yanit.StatusCode})."
                    };
                    _log.LogWarning("Google Form gönderimi başarısız {Kod}: {Url}", yanit.StatusCode, postUrl);
                    return FormGonderimSonucu.Hata(mesaj, yanit.StatusCode);
                }
            }
            catch (TaskCanceledException) when (!ct.IsCancellationRequested)
            {
                if (deneme == denemeSayisi) return FormGonderimSonucu.Hata("Google Form zamanında yanıt vermedi (zaman aşımı).");
            }
            catch (HttpRequestException ex)
            {
                _log.LogWarning(ex, "Google Form'a bağlanılamadı (deneme {Deneme})", deneme);
                if (deneme == denemeSayisi) return FormGonderimSonucu.Hata("Google Form'a bağlanılamadı.");
            }

            await Task.Delay(TimeSpan.FromSeconds(2 * deneme), ct); // kısa bekleme, sonra tekrar
        }

        return FormGonderimSonucu.Hata("Gönderim tamamlanamadı.");
    }

    // -----------------------------------------------------------------
    //  Yardımcılar
    // -----------------------------------------------------------------

    /// <summary>Gönderimden sonra dönen sayfa onay sayfası mı? (Türkçe / İngilizce arayüz ve onay mesajı kutusu)</summary>
    private static bool OnaySayfasiMi(string html) =>
        html.Contains("freebirdFormviewerViewResponseConfirmationMessage") || html.Contains("vHW8K") ||
        Regex.IsMatch(html, "Yanıtınız kaydedildi|Yanıtınız gönderildi|has been recorded", RegexOptions.IgnoreCase);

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
        ["StajGunSayisi"] = b.StajGunSayisi > 0 ? b.StajGunSayisi.ToString(CultureInfo.InvariantCulture) : null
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

    private static string? BasligaGoreAlan(string baslik)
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

    private static string Sadelestir(string metin)
    {
        var s = metin.ToUpper(new CultureInfo("tr-TR"))
            .Replace('İ', 'I').Replace('Ş', 'S').Replace('Ğ', 'G')
            .Replace('Ü', 'U').Replace('Ö', 'O').Replace('Ç', 'C');
        var sb = new StringBuilder();
        foreach (var c in s) sb.Append(char.IsLetterOrDigit(c) ? c : ' ');
        return Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
    }
}
