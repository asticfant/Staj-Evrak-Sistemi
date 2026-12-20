using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace StajEvrakSistemi.Readers;

/// <summary>
/// El yazısı tanıma (HTR) soyutlaması.
/// Tesseract basılı metin için eğitilmiştir; el yazısıyla doldurulmuş alanları okuyamaz.
/// OCR yolundan geçen belgede (taranmış belge, fotoğraf, el yazısı notu içeren PDF) sayfa görüntüsü bu okuyucuya da verilir;
/// döndürdüğü METİN alanları Tesseract'ın okuduklarının yerine geçer (Ek16FormOkuyucu.ElYazisiIleTamamla).
/// Tablo çizgileri, imza / kaşe ve onay alanları yine piksel analiziyle bulunur.
/// </summary>
public interface IElYazisiOkuyucu
{
    /// <summary>Ayarlarda açık ve API anahtarı tanımlı mı?</summary>
    bool EtkinMi { get; }

    /// <summary>Sayfa görüntüsündeki alanları okur (anahtarlar: Ek16Alanlari). Okuyamazsa boş sözlük döner, hata fırlatmaz.</summary>
    Dictionary<string, string> Oku(byte[] goruntu);
}

/// <summary>
/// Gemini (Google) görme modeliyle el yazısı okuma. REST: models/{model}:generateContent, cevap JSON.
/// Ayarlar (appsettings.json → "ElYazisi"): Etkin, Model, ZamanAsimiSaniye.
/// API anahtarı GitHub'a gitmesin diye appsettings'e YAZILMAZ: dotnet user-secrets ("ElYazisi:ApiAnahtari")
/// ya da GEMINI_API_KEY ortam değişkeni.
/// Not (KVKK): Belge görüntüsü (kişisel veriler dahil) Google'a gönderilir; "Etkin": false ile kapatılabilir.
/// </summary>
public class GeminiElYazisiOkuyucu : IElYazisiOkuyucu
{
    private readonly HttpClient _http;
    private readonly ILogger<GeminiElYazisiOkuyucu>? _log;
    private readonly string? _anahtar;
    private readonly string _model;
    private readonly bool _etkin;

    public GeminiElYazisiOkuyucu(HttpClient http, IConfiguration ayarlar, ILogger<GeminiElYazisiOkuyucu>? log = null)
    {
        _http = http;
        _log = log;
        _etkin = ayarlar.GetValue("ElYazisi:Etkin", true);
        _model = ayarlar["ElYazisi:Model"] is { Length: > 0 } m ? m : "gemini-3.8-flash";
        _anahtar = ayarlar["ElYazisi:ApiAnahtari"] is { Length: > 0 } a ? a : Environment.GetEnvironmentVariable("GEMINI_API_KEY");
        _http.Timeout = TimeSpan.FromSeconds(ayarlar.GetValue("ElYazisi:ZamanAsimiSaniye", 90));
    }

    public bool EtkinMi => _etkin && !string.IsNullOrWhiteSpace(_anahtar);

    public Dictionary<string, string> Oku(byte[] goruntu)
    {
        if (!EtkinMi || goruntu.Length == 0)
        {
            return new();
        }

        try
        {
            // Arka plan kuyruğunda çalışır (istek bekletilmez); okuyucu arayüzü senkron olduğu için burada beklenir.
            return OkuAsync(goruntu).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            // El yazısı okunamazsa belge Tesseract sonucuyla değerlendirilir; sistem durmaz.
            _log?.LogWarning(ex, "El yazısı okunamadı (Gemini); Tesseract sonucu kullanılacak.");
            return new();
        }
    }

    private async Task<Dictionary<string, string>> OkuAsync(byte[] goruntu)
    {
        var govde = new
        {
            contents = new[]
            {
                new
                {
                    parts = new object[]
                    {
                        new { text = Istem },
                        new { inline_data = new { mime_type = MimeTuru(goruntu), data = Convert.ToBase64String(goruntu) } }
                    }
                }
            },
            generationConfig = new { temperature = 0, responseMimeType = "application/json" }
        };

        using var istek = new HttpRequestMessage(HttpMethod.Post,
            $"https://generativelanguage.googleapis.com/v1beta/models/{_model}:generateContent")
        {
            Content = new StringContent(JsonSerializer.Serialize(govde), Encoding.UTF8, "application/json")
        };
        istek.Headers.Add("x-goog-api-key", _anahtar);
        istek.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        using var cevap = await _http.SendAsync(istek);
        var metin = await cevap.Content.ReadAsStringAsync();
        if (!cevap.IsSuccessStatusCode)
        {
            _log?.LogWarning("Gemini HTTP {Kod}: {Metin}", (int)cevap.StatusCode, metin.Length > 300 ? metin[..300] : metin);
            return new();
        }

        var sonuc = YanitiCoz(metin);
        _log?.LogInformation("El yazısı (Gemini) {Sayi} alan okudu.", sonuc.Count);
        return sonuc;
    }

    /// <summary>generateContent cevabından modelin yazdığı JSON'u çıkarıp alan sözlüğüne çevirir. Bilinmeyen anahtarlar atılır.</summary>
    public static Dictionary<string, string> YanitiCoz(string yanitJson)
    {
        var sonuc = new Dictionary<string, string>();
        using var belge = JsonDocument.Parse(yanitJson);
        if (!belge.RootElement.TryGetProperty("candidates", out var adaylar) || adaylar.GetArrayLength() == 0)
        {
            return sonuc;
        }

        var metin = new StringBuilder();
        if (adaylar[0].TryGetProperty("content", out var icerik) && icerik.TryGetProperty("parts", out var parcalar))
        {
            foreach (var p in parcalar.EnumerateArray())
            {
                var dusunce = p.TryGetProperty("thought", out var t) && t.ValueKind == JsonValueKind.True;
                if (!dusunce && p.TryGetProperty("text", out var tx))
                {
                    metin.Append(tx.GetString());
                }
            }
        }

        return AlanlariCoz(metin.ToString());
    }

    /// <summary>Modelin döndürdüğü {"AdSoyad": "...", ...} metnini sözlüğe çevirir (```json çitleri de temizlenir).</summary>
    public static Dictionary<string, string> AlanlariCoz(string modelMetni)
    {
        var sonuc = new Dictionary<string, string>();
        var temiz = Regex.Replace(modelMetni.Trim(), @"^```(json)?\s*|\s*```$", "", RegexOptions.IgnoreCase).Trim();
        var bas = temiz.IndexOf('{');
        var son = temiz.LastIndexOf('}');
        if (bas < 0 || son <= bas)
        {
            return sonuc;
        }

        using var belge = JsonDocument.Parse(temiz[bas..(son + 1)]);
        foreach (var ozellik in belge.RootElement.EnumerateObject())
        {
            if (!OkunacakAlanlar.Contains(ozellik.Name))
            {
                continue;
            }
            var deger = ozellik.Value.ValueKind switch
            {
                JsonValueKind.String => ozellik.Value.GetString() ?? "",
                JsonValueKind.Number => ozellik.Value.GetRawText(),
                JsonValueKind.Array => string.Join(",", ozellik.Value.EnumerateArray().Select(e => e.ToString())),
                _ => ""
            };
            sonuc[ozellik.Name] = Regex.Replace(deger, @"\s+", " ").Trim();
        }
        return sonuc;
    }

    private static string MimeTuru(byte[] b) =>
        b.Length > 3 && b[0] == 0x89 && b[1] == 0x50 ? "image/png" : "image/jpeg";

    /// <summary>El yazısı okuyucunun doldurduğu metin alanları. İmza / kaşe ve onaylar piksel analizinde kalır.</summary>
    public static readonly HashSet<string> OkunacakAlanlar = new()
    {
        Ek16Alanlari.TcKimlikNo, Ek16Alanlari.Uyruk, Ek16Alanlari.Bolum, Ek16Alanlari.AdSoyad,
        Ek16Alanlari.OncekiStajGunSayisi, Ek16Alanlari.DogumTarihi, Ek16Alanlari.Ek16TeslimYili,
        Ek16Alanlari.OgrenciNo, Ek16Alanlari.Email, Ek16Alanlari.Telefon, Ek16Alanlari.Adres,
        Ek16Alanlari.SaglikYardimiStatusu,
        Ek16Alanlari.IsyeriAdi, Ek16Alanlari.HizmetAlani, Ek16Alanlari.IsyeriTelefon, Ek16Alanlari.IsyeriFax,
        Ek16Alanlari.IsyeriEmail, Ek16Alanlari.IsyeriWeb, Ek16Alanlari.MuhendisSayisi, Ek16Alanlari.IsyeriAdresi,
        Ek16Alanlari.YurtdisiStaji, Ek16Alanlari.StajBaslangic, Ek16Alanlari.StajBitis, Ek16Alanlari.StajGunSayisi,
        Ek16Alanlari.HaftaSonuCalisiliyor, Ek16Alanlari.CalisanSayisi, Ek16Alanlari.UcretAliyor,
        Ek16Alanlari.IsverenAdSoyad, Ek16Alanlari.IsverenGorev, Ek16Alanlari.IsverenEmail, Ek16Alanlari.IsverenTelefon
    };

    private const string Istem = """
        Bu görüntü, Kocaeli Üniversitesi Mühendislik Fakültesi "EK-16 Staj Formu"dur. Alanlar el yazısıyla ya da
        bilgisayarla doldurulmuş olabilir. Her alanda YAZANI AYNEN oku: düzeltme, tahmin, biçim değiştirme yapma.
        Boş alan için "" yaz. Okunamayan karakteri atla. Sadece aşağıdaki anahtarlarla tek bir JSON nesnesi döndür.

        ÖĞRENCİNİN tablosu:
        TcKimlikNo: "T.C. KİMLİK NO / UYRUĞU" hücresindeki numara (rakamlar boşluksuz)
        Uyruk: aynı hücrede '/' sonrası uyruk yazıyorsa o, yoksa ""
        Bolum: "BÖLÜMÜ"
        AdSoyad: "ADI SOYADI"
        OncekiStajGunSayisi: "DAHA ÖNCE YAPTIĞI STAJ GÜN SAYISI"
        DogumTarihi: "DOĞUM TARİHİ" (yazıldığı gibi, örn. 24.09.2009)
        Ek16TeslimYili: "ÖĞRETİM YILI" (yazıldığı gibi)
        OgrenciNo: "ÖĞRENCİ NUMARASI"
        Email: "E-POSTA ADRESİ / TELEFON NO" hücresindeki e-posta
        Telefon: aynı hücredeki telefon numarası (yoksa "")
        Adres: "İKAMETGÂH ADRESİ" (satırları tek satırda birleştir)
        SaglikYardimiStatusu: "SAĞLIK YARDIM STATÜSÜ" kutucuklarından İŞARETLİ olanların numaraları (1-6), birden fazlaysa virgülle (örn. "2" ya da "1,2,3"), hiçbiri işaretli değilse ""

        STAJ YAPILAN YERİN tablosu:
        IsyeriAdi: "Adı", HizmetAlani: "Hizmet Alanı", IsyeriTelefon: "Telefon No", IsyeriFax: "Fax No",
        IsyeriEmail: "E-Posta Adresi", IsyeriWeb: "Web Adresi", MuhendisSayisi: "Mühendis Sayısı",
        IsyeriAdresi: "Adres Bilgisi", YurtdisiStaji: "Yurtdışı Stajı mı? (E / H)", StajBaslangic: "Staj Başlama Tarihi",
        StajBitis: "Staj Bitiş Tarihi", StajGunSayisi: "Staj Gün Sayısı", HaftaSonuCalisiliyor: "Hafta Sonu Çalışılıyor mu? (E / H)",
        CalisanSayisi: "Çalışan Sayısı", UcretAliyor: "Ücret Alıyor mu? (E / H)"

        İŞVEREN VEYA YETKİLİNİN tablosu:
        IsverenAdSoyad: "Adı Soyadı", IsverenGorev: "Görev / Unvanı", IsverenEmail: "E-Posta adresi", IsverenTelefon: "Telefon No"

        Formun basılı etiketlerini değer olarak yazma. İmza, kaşe ve onay alanlarını okuma.
        """;
}
