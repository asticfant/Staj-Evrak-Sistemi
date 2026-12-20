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

    // Model alanı → form başlığında aranacak ifadeler (sadeleştirilmiş: büyük harf, Türkçe harfsiz, noktalama boşluk).
    // Bir başlık, listedeki ifadelerden birinin TÜM kelimelerini içeriyorsa eşleşir. Sıra önemli: özelden genele.
    // Formdaki sütunlar (duyuru, 4.6): Ek-17'deki bilgiler + öğrenci numarası, iletişim numarası, e-posta.
    // Ek-17: Adı | Soyadı | T.C. No / Uyruğu | Doğum Tarihi | Sağlık Yardım Statüsü | Staj Başlangıç / Bitiş Tarihi |
    //        Staj Yaptığı Gün Sayısı | Devam Etmediği Günler | Yurtdışı Stajı mı? (E/H) | İşletme Adı-Adresi
    private static readonly (string Alan, string[] Ifadeler)[] BaslikEslemeleri =
    {
        ("OncekiStajGunSayisi", new[] { "ONCEKI STAJ", "DAHA ONCE", "ONCEKI GUN" }),
        ("YurtdisiStaji", new[] { "YURTDISI", "YURT DISI" }),
        ("DevamEtmedigiGunler", new[] { "DEVAM ETMEDIGI", "DEVAMSIZ", "DEVAMSIZLIK" }),
        ("StajBaslangic", new[] { "STAJ BASLAMA", "BASLAMA TARIHI", "BASLANGIC TARIHI", "STAJ BASLANGIC" }),
        ("StajBitis",     new[] { "STAJ BITIS", "BITIS TARIHI" }),
        ("StajGunSayisi", new[] { "GUN SAYISI", "STAJ GUNU", "STAJ SURESI", "YAPTIGI GUN" }),
        // "T.C. No / Uyruğu" tek sütunsa (Ek-17'deki gibi) kimlik no ile uyruk birlikte gider
        ("TcUyruk",       new[] { "KIMLIK UYRUGU", "KIMLIK UYRUK", "TC UYRUGU", "TC UYRUK", "T C UYRUGU", "T C UYRUK", "NO UYRUGU" }),
        ("TcKimlikNo",    new[] { "KIMLIK", "TC NO", "TCKN", "T C NO", "T C" }),
        ("OgrenciNo",     new[] { "OGRENCI NO", "OGRENCI NUMARASI", "OKUL NO", "NUMARA" }),
        ("AdSoyad",       new[] { "AD SOYAD", "ADI SOYADI", "ISIM SOYISIM", "AD SOYADI" }),
        ("DogumTarihi",   new[] { "DOGUM TARIHI" }),
        ("OgretimYili",   new[] { "OGRETIM YILI", "EGITIM YILI", "AKADEMIK YIL", "DONEM" }),
        // Ek-17'deki "İşletme Adı-Adresi" tek sütun: ad ve adres birlikte
        ("IsletmeAdiAdresi", new[] { "ISLETME ADI ADRESI", "ISYERI ADI ADRESI", "FIRMA ADI ADRESI", "KURUM ADI ADRESI",
                                     "ISLETME ADI ADRES", "ISYERI ADI ADRES", "STAJ YERI ADI ADRESI" }),
        ("IsyeriAdresi",  new[] { "ISYERI ADRESI", "IS YERI ADRESI", "STAJ YERI ADRESI", "FIRMA ADRESI", "KURUM ADRESI", "ISLETME ADRESI",
                                  "ISYERI ADRES", "IS YERI ADRES", "STAJ YERI ADRES", "FIRMA ADRES", "KURUM ADRES", "ISLETME ADRES" }),
        ("IsyeriAdi",     new[] { "STAJ YERI", "ISYERI", "IS YERI", "FIRMA", "KURUM", "ISLETME" }),
        ("SaglikYardimiStatusu", new[] { "SAGLIK" }),
        ("Uyruk",         new[] { "UYRUK", "UYRUGU" }),
        ("Bolum",         new[] { "BOLUM" }),
        ("Email",         new[] { "E POSTA", "EPOSTA", "MAIL" }),
        ("Telefon",       new[] { "TELEFON", "GSM", "CEP", "ILETISIM" }),   // "İletişim numarası"
        ("Adres",         new[] { "ADRES", "ADRESI", "IKAMET", "IKAMETGAH", "IKAMETGAHI" }),
        // Ek-17'de ad ve soyad ayrı sütun; "Adı Soyadı" yukarıda AdSoyad'a eşlendiği için bunlar en sonda
        ("Soyad",         new[] { "SOYADI", "SOYAD", "SOYISIM" }),
        ("Ad",            new[] { "ADI", "AD", "ISIM" }),
    };

    /// <summary>Formda zorunluysa boş gönderilemeyen ama değeri henüz olmayan alanlar ("-" gider).</summary>
    private static readonly HashSet<string> BosGecilebilir = new() { "DevamEtmedigiGunler" };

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

                // Çoktan seçmeli / açılır liste / onay kutusu soruların seçenekleri: giris[1] = [[metin, ...], ...]
                var secenekler = new List<string>();
                if (giris.GetArrayLength() > 1 && giris[1].ValueKind == JsonValueKind.Array)
                {
                    foreach (var secenek in giris[1].EnumerateArray())
                    {
                        if (secenek.ValueKind == JsonValueKind.Array && secenek.GetArrayLength() > 0 &&
                            secenek[0].ValueKind == JsonValueKind.String && secenek[0].GetString() is { Length: > 0 } metin)
                        {
                            secenekler.Add(metin);
                        }
                    }
                }

                sorular.Add(new FormSorusu(baslik, giris[0].GetInt64(), tur, zorunlu, secenekler));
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
            string? deger = null;
            if (alan != null && degerler.TryGetValue(alan, out var d))
            {
                deger = d;
            }
            if (alan != null && deger == null && soru.Zorunlu && BosGecilebilir.Contains(alan))
            {
                deger = "-"; // örn. devam etmediği günler: staj başlamadan bilinmez
            }
            if (alan == null || deger == null)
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
        ["Ad"] = AdSoyadParcasi(b.AdSoyad, ad: true),
        ["Soyad"] = AdSoyadParcasi(b.AdSoyad, ad: false),
        ["TcUyruk"] = b.YabanciMi && !string.IsNullOrWhiteSpace(b.Uyruk) ? $"{b.TcKimlikNo} / {b.Uyruk}" : b.TcKimlikNo,
        ["YurtdisiStaji"] = b.YurtdisiStaji,
        ["DevamEtmedigiGunler"] = null,
        ["IsletmeAdiAdresi"] = string.Join(" - ", new[] { b.IsyeriAdi, b.IsyeriAdresi }.Where(x => !string.IsNullOrWhiteSpace(x))) is { Length: > 0 } ia ? ia : null,
        ["Adres"] = b.Adres,
        ["IsyeriAdresi"] = b.IsyeriAdresi,
        ["SaglikYardimiStatusu"] = b.SaglikYardimiStatusu,
        ["OncekiStajGunSayisi"] = b.OncekiStajGunSayisi?.ToString(CultureInfo.InvariantCulture)
    };

    /// <summary>"Mevlüt Alp Kılınç" → ad "Mevlüt Alp", soyad "Kılınç" (Ek-17 ile aynı kural: son kelime soyadı)</summary>
    private static string? AdSoyadParcasi(string? adSoyad, bool ad)
    {
        var parcalar = (adSoyad ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parcalar.Length == 0) return null;
        if (parcalar.Length == 1) return ad ? parcalar[0] : null;
        return ad ? string.Join(" ", parcalar[..^1]) : parcalar[^1];
    }

    /// <summary>
    /// Çoktan seçmeli soruda gönderilecek değer formdaki seçeneklerden biri olmalı (yoksa Google reddeder).
    /// Sırayla: aynı metin → sadeleştirilmiş aynı metin → E/H ↔ Evet/Hayır → aynı numarayla başlayan seçenek
    /// ("2" ↔ "2- Anne-Baba üzerinden …") → biri diğeriyle başlıyor. Bulunamazsa null.
    /// </summary>
    public static string? SecenekBul(IReadOnlyList<string> secenekler, string deger)
    {
        var d = deger.Trim();
        var sade = Sadelestir(d);

        var bulunan = secenekler.FirstOrDefault(s => string.Equals(s.Trim(), d, StringComparison.CurrentCultureIgnoreCase))
                      ?? secenekler.FirstOrDefault(s => Sadelestir(s) == sade);
        if (bulunan != null) return bulunan;

        if (sade is "E" or "EVET" or "H" or "HAYIR")
        {
            var evet = sade is "E" or "EVET";
            bulunan = secenekler.FirstOrDefault(s => Sadelestir(s) is var x && (evet ? x is "E" or "EVET" : x is "H" or "HAYIR"));
            if (bulunan != null) return bulunan;
        }

        var numara = Regex.Match(d, @"^\s*(\d+)(?!\d)");
        if (numara.Success)
        {
            bulunan = secenekler.FirstOrDefault(s => Regex.Match(s, @"^\s*(\d+)(?!\d)") is { Success: true } m &&
                                                     m.Groups[1].Value == numara.Groups[1].Value);
            if (bulunan != null) return bulunan;
        }

        return secenekler.FirstOrDefault(s => sade.Length > 0 && (Sadelestir(s).StartsWith(sade) || sade.StartsWith(Sadelestir(s))));
    }

    /// <summary>Tarih sorusu ise Google'ın beklediği _year/_month/_day parçalarına böler; seçmeli soruda seçeneği bulur.</summary>
    private static void AlanEkle(List<KeyValuePair<string, string>> alanlar, FormSorusu soru, string deger)
    {
        var anahtar = $"entry.{soru.EntryId}";
        if (soru.Secenekler is { Count: > 0 } secenekler && SecenekBul(secenekler, deger) is { } secenek)
        {
            alanlar.Add(new(anahtar, secenek));
            return;
        }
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
