using System.Net;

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
    public string? Adres { get; set; }
    public string? IsyeriAdresi { get; set; }
    /// <summary>Ek-16'da işaretlenen rakam (1-6); yoksa profildeki metin</summary>
    public string? SaglikYardimiStatusu { get; set; }
    public int? OncekiStajGunSayisi { get; set; }

    /// <summary>E / H (Ek-16'dan okunan)</summary>
    public string? YurtdisiStaji { get; set; }

    /// <summary>T.C. no 99 ile başlıyor ya da uyruk T.C. değil: "T.C. No / Uyruğu" sütununa uyruk da yazılır</summary>
    public bool YabanciMi { get; set; }
}

/// <summary>Gönderim sonucu: controller/servis bunu loglar veya ekranda gösterir.</summary>
public class FormGonderimSonucu
{
    public bool Basarili { get; init; }
    public string Mesaj { get; init; } = string.Empty;
    public HttpStatusCode? HttpDurumu { get; init; }

    /// <summary>Geçici hata (zaman aşımı, bağlantı, 5xx): arka plan kuyruğu bir süre sonra tekrar dener.</summary>
    public bool TekrarDenenebilir { get; init; }

    /// <summary>Formdaki hangi sorunun hangi alanla dolduğu (rapor/hata ayıklama için).</summary>
    public Dictionary<string, string> EslesenSorular { get; init; } = new();

    public static FormGonderimSonucu Hata(string mesaj, HttpStatusCode? kod = null, bool gecici = false) =>
        new() { Mesaj = mesaj, HttpDurumu = kod, TekrarDenenebilir = gecici };
}

/// <summary>Formdan okunan tek bir soru. Secenekler: çoktan seçmeli / açılır liste / onay kutusu sorularda.</summary>
public record FormSorusu(string Baslik, long EntryId, int Tur, bool Zorunlu, IReadOnlyList<string>? Secenekler = null)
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
///
/// Bu sınıf sadece HTTP işini yapar; adres kontrolü, soru çözme ve başlık eşleme <see cref="GoogleFormAyristirici"/>'de.
/// </summary>
public class GoogleFormIntegrationService
{
    private readonly HttpClient _http;
    private readonly ILogger<GoogleFormIntegrationService> _log;

    public GoogleFormIntegrationService(HttpClient http, ILogger<GoogleFormIntegrationService> log)
    {
        _http = http;
        _log = log;
    }

    /// <summary>Biçim kontrolü (ağa çıkmaz). Ayrıntısı <see cref="GoogleFormAyristirici.UrlGecerliMi"/>.</summary>
    public static bool UrlGecerliMi(string? url, out Uri? formResponseUrl, out string hata) =>
        GoogleFormAyristirici.UrlGecerliMi(url, out formResponseUrl, out hata);

    /// <summary>
    /// Biçim + erişim kontrolü: form gerçekten var mı, giriş istemeden açılıyor mu?
    /// Öğrenci URL'yi kaydederken çağrılır. Kısa bağlantı (forms.gle) tam adrese çevrilir; kaydedilecek olan TamAdres'tir.
    /// </summary>
    public async Task<(bool Gecerli, string Mesaj, string? TamAdres)> UrlDogrulaAsync(string? url, CancellationToken ct = default)
    {
        var (tamAdres, cozumHatasi) = await TamAdreseCevirAsync(url, ct);
        if (tamAdres is null)
        {
            return (false, cozumHatasi, null);
        }
        if (!UrlGecerliMi(tamAdres, out _, out var hata))
        {
            return (false, hata, null);
        }

        var okuma = await SorulariOkuAsync(tamAdres, ct);
        return okuma.Sorular == null
            ? (false, okuma.Hata, null)
            : (true, $"Form bulundu ({okuma.Sorular.Count} soru).", tamAdres);
    }

    /// <summary>
    /// forms.gle kısa bağlantısını Google'ın yönlendirdiği tam viewform adresine çevirir; kısa değilse olduğu gibi döner.
    /// </summary>
    public async Task<(string? TamAdres, string Hata)> TamAdreseCevirAsync(string? url, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return (null, "Geçerli bir adres girin.");
        }
        if (!GoogleFormAyristirici.KisaLinkMi(url))
        {
            return (url.Trim(), string.Empty);
        }

        try
        {
            // HttpClient yönlendirmeleri izler; son istek adresi formun tam adresidir
            using var yanit = await _http.GetAsync(url.Trim(), HttpCompletionOption.ResponseHeadersRead, ct);
            var son = yanit.RequestMessage?.RequestUri;
            if (son is null || !son.Host.Equals("docs.google.com", StringComparison.OrdinalIgnoreCase))
            {
                return (null, yanit.StatusCode == HttpStatusCode.NotFound
                    ? "Kısa bağlantı geçersiz (Google bulamadı)."
                    : "Kısa bağlantı bir Google Form'a yönlenmiyor.");
            }
            _log.LogInformation("Kısa bağlantı çözüldü: {Kisa} → {Tam}", url, son);
            return (son.GetLeftPart(UriPartial.Path), string.Empty);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            _log.LogWarning(ex, "Kısa bağlantı çözülemedi: {Url}", url);
            return (null, "Kısa bağlantı açılamadı; formun tam adresini (…/viewform) girin.");
        }
    }

    /// <summary>Formun sorularını okur (entry ID'leri bulma). Gecici: ağ / zaman aşımı / 5xx hatası.</summary>
    public async Task<(List<FormSorusu>? Sorular, string Hata, bool Gecici)> SorulariOkuAsync(string viewformUrl, CancellationToken ct = default)
    {
        try
        {
            using var yanit = await _http.GetAsync(viewformUrl.Trim(), ct);

            // Kuruma kısıtlı formlar Google giriş sayfasına yönlendirir
            if (yanit.RequestMessage?.RequestUri?.Host.Contains("accounts.google.com") == true)
            {
                return (null, "Form Google hesabıyla giriş istiyor; \"Yanıtlayanların oturum açması gerekir\" ayarı kapalı olmalı.", false);
            }
            if (yanit.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                return (null, "Form herkese açık değil (Google girişi istiyor). Formun Yayınla / Ayarlar bölümünde " +
                              "yanıtlayanları \"Bağlantıya sahip olan herkes\" yapın; kuruluşla sınırlama ve oturum açma zorunluluğu kapalı olmalı.", false);
            }
            if (yanit.StatusCode == HttpStatusCode.NotFound)
            {
                return (null, "Form bulunamadı (silinmiş ya da link hatalı).", false);
            }
            if (!yanit.IsSuccessStatusCode)
            {
                return (null, $"Form açılamadı (HTTP {(int)yanit.StatusCode}).", (int)yanit.StatusCode >= 500);
            }

            var html = await yanit.Content.ReadAsStringAsync(ct);
            var sorular = GoogleFormAyristirici.SorulariAyristir(html);
            return sorular == null
                ? (null, "Form yanıt kabul etmiyor ya da yapısı okunamadı.", false)
                : (sorular, string.Empty, false);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return (null, "Google Form zamanında yanıt vermedi (zaman aşımı).", true);
        }
        catch (HttpRequestException ex)
        {
            _log.LogWarning(ex, "Google Form okunamadı: {Url}", viewformUrl);
            return (null, "Google Form'a bağlanılamadı.", true);
        }
    }

    /// <summary>Otomatik eşleme: formdaki soru başlıklarına göre alanları doldurur.</summary>
    public async Task<FormGonderimSonucu> GonderAsync(string viewformUrl, StajBasvuru basvuru, CancellationToken ct = default)
    {
        // Eski kayıtlarda kısa bağlantı kalmış olabilir
        var (tamAdres, cozumHatasi) = await TamAdreseCevirAsync(viewformUrl, ct);
        if (tamAdres is null)
        {
            return FormGonderimSonucu.Hata(cozumHatasi, gecici: true);
        }
        viewformUrl = tamAdres;

        if (!UrlGecerliMi(viewformUrl, out var postUrl, out var hata))
        {
            return FormGonderimSonucu.Hata(hata);
        }

        var okuma = await SorulariOkuAsync(viewformUrl, ct);
        if (okuma.Sorular == null)
        {
            return FormGonderimSonucu.Hata(okuma.Hata, gecici: okuma.Gecici);
        }

        var (alanlar, eslesen, eksikZorunlu) = GoogleFormAyristirici.GonderimPaketi(okuma.Sorular, basvuru);
        if (eksikZorunlu.Count > 0)
        {
            return FormGonderimSonucu.Hata("Formdaki şu zorunlu sorular sistemdeki bir bilgiyle eşleşmedi: " +
                                           string.Join(", ", eksikZorunlu));
        }

        var sonuc = await PostAsync(postUrl!, alanlar, ct);
        return new FormGonderimSonucu
        {
            Basarili = sonuc.Basarili,
            Mesaj = sonuc.Mesaj,
            HttpDurumu = sonuc.HttpDurumu,
            TekrarDenenebilir = sonuc.TekrarDenenebilir,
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

        var icerik = GoogleFormAyristirici.PaketOlustur(basvuru, eslemeler);
        return await PostAsync(postUrl!, icerik, ct);
    }

    private async Task<FormGonderimSonucu> PostAsync(Uri postUrl, List<KeyValuePair<string, string>> alanlar, CancellationToken ct)
    {
        // Ağ hatası / zaman aşımı / 5xx'te bir kez daha dener; 4xx'te denemez (veri hatalıdır, tekrar etse de olmaz).
        // İkisi de başarısızsa sonuç "geçici" işaretlenir; arka plan kuyruğu daha sonra yeniden dener.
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
                    if (!GoogleFormAyristirici.OnaySayfasiMi(govde) && govde.Contains("FB_PUBLIC_LOAD_DATA_"))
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
                    return FormGonderimSonucu.Hata(mesaj, yanit.StatusCode, gecici: (int)yanit.StatusCode >= 500);
                }
            }
            catch (TaskCanceledException) when (!ct.IsCancellationRequested)
            {
                if (deneme == denemeSayisi) return FormGonderimSonucu.Hata("Google Form zamanında yanıt vermedi (zaman aşımı).", gecici: true);
            }
            catch (HttpRequestException ex)
            {
                _log.LogWarning(ex, "Google Form'a bağlanılamadı (deneme {Deneme})", deneme);
                if (deneme == denemeSayisi) return FormGonderimSonucu.Hata("Google Form'a bağlanılamadı.", gecici: true);
            }

            await Task.Delay(TimeSpan.FromSeconds(2 * deneme), ct); // kısa bekleme, sonra tekrar
        }

        return FormGonderimSonucu.Hata("Gönderim tamamlanamadı.", gecici: true);
    }
}
