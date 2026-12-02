using System.Globalization;
using System.Text.RegularExpressions;

namespace StajEvrakSistemi.Readers;

/// <summary>
/// Resmi Ek-16 formunun tablolarını alan sözlüğüne çevirir.
///
/// Formda 4 tablo var: ÖĞRENCİNİN, STAJ YAPILAN YERİN, İŞVEREN VEYA YETKİLİNİN, ONAYLAR.
/// İlk üç tabloda her satır "etiket | değer | etiket | değer" düzenindedir. Aynı etiket
/// ("Adı Soyadı", "Telefon No", "E-Posta") farklı tablolarda farklı anlama geldiği için
/// önce tablonun hangi bölüm olduğu bulunur, etiketler o bölümün listesinde aranır.
/// </summary>
public static class Ek16FormCozumleyici
{
    private static readonly CultureInfo Tr = new("tr-TR");

    private enum Bolum { Bilinmiyor, Ogrenci, Isyeri, Isveren, Onay }

    // Birden fazla alan içeren hücreler için iç anahtarlar (sözlüğe yazılmaz)
    private const string TcVeUyruk = "#TcVeUyruk";
    private const string EpostaVeTelefon = "#EpostaVeTelefon";

    // Etiketler sadeleştirilmiş halleriyle (büyük harf, Türkçe harf yok, noktalama yok)
    private static readonly (string Etiket, string Alan)[] OgrenciEtiketleri =
    {
        ("T C KIMLIK NO", TcVeUyruk),
        ("BOLUMU", Ek16Alanlari.Bolum),
        ("ADI SOYADI", Ek16Alanlari.AdSoyad),
        ("DAHA ONCE YAPTIGI STAJ GUN SAYISI", Ek16Alanlari.OncekiStajGunSayisi),
        ("DOGUM TARIHI", Ek16Alanlari.DogumTarihi),
        ("OGRETIM YILI", Ek16Alanlari.Ek16TeslimYili),
        ("OGRENCI NUMARASI", Ek16Alanlari.OgrenciNo),
        ("E POSTA ADRESI TELEFON NO", EpostaVeTelefon),
        ("IKAMETGAH ADRESI", Ek16Alanlari.Adres),
        ("SAGLIK YARDIM STATUSU", Ek16Alanlari.SaglikYardimiStatusu)
    };

    private static readonly (string Etiket, string Alan)[] IsyeriEtiketleri =
    {
        ("ADI", Ek16Alanlari.IsyeriAdi),
        ("HIZMET ALANI", Ek16Alanlari.HizmetAlani),
        ("TELEFON NO", Ek16Alanlari.IsyeriTelefon),
        ("FAX NO", Ek16Alanlari.IsyeriFax),
        ("E POSTA ADRESI", Ek16Alanlari.IsyeriEmail),
        ("WEB ADRESI", Ek16Alanlari.IsyeriWeb),
        ("MUHENDIS SAYISI", Ek16Alanlari.MuhendisSayisi),
        ("ADRES BILGISI", Ek16Alanlari.IsyeriAdresi),
        ("YURTDISI STAJIMI", Ek16Alanlari.YurtdisiStaji),
        ("STAJ BASLAMA TARIHI", Ek16Alanlari.StajBaslangic),
        ("STAJ BITIS TARIHI", Ek16Alanlari.StajBitis),
        ("STAJ GUN SAYISI", Ek16Alanlari.StajGunSayisi),
        ("HAFTA SONU CALISILIYOR MU", Ek16Alanlari.HaftaSonuCalisiliyor),
        ("CALISAN SAYISI", Ek16Alanlari.CalisanSayisi),
        ("UCRET ALIYOR MU", Ek16Alanlari.UcretAliyor)
    };

    private static readonly (string Etiket, string Alan)[] IsverenEtiketleri =
    {
        ("ADI SOYADI", Ek16Alanlari.IsverenAdSoyad),
        ("GOREV UNVANI", Ek16Alanlari.IsverenGorev),
        ("E POSTA ADRESI", Ek16Alanlari.IsverenEmail),
        ("TELEFON NO", Ek16Alanlari.IsverenTelefon)
    };

    // Boşluk bırakılmadan bölünebilen değerler (PDF'te uzun e-posta iki satıra kırılır: "ik@firma.co" + "m.tr")
    private static readonly HashSet<string> BosluksuzAlanlar = new()
    {
        Ek16Alanlari.IsyeriEmail, Ek16Alanlari.IsyeriWeb, Ek16Alanlari.IsverenEmail,
        Ek16Alanlari.OgrenciNo, Ek16Alanlari.DogumTarihi, Ek16Alanlari.StajBaslangic, Ek16Alanlari.StajBitis
    };

    // Sayı alanları: OCR'da kenarlık kırıntısı (")", "|") yapışabilir; ilk rakam grubu alınır.
    private static readonly HashSet<string> SayiAlanlari = new()
    {
        Ek16Alanlari.OncekiStajGunSayisi, Ek16Alanlari.StajGunSayisi,
        Ek16Alanlari.MuhendisSayisi, Ek16Alanlari.CalisanSayisi
    };

    public static Dictionary<string, string> Coz(FormIcerigi icerik)
    {
        var sonuc = new Dictionary<string, string>();

        foreach (var tablo in icerik.Tablolar)
        {
            switch (BolumBul(tablo))
            {
                case Bolum.Ogrenci:
                    EtiketliTabloyuOku(tablo, OgrenciEtiketleri, sonuc, icerik.OcrIle);
                    break;
                case Bolum.Isyeri:
                    EtiketliTabloyuOku(tablo, IsyeriEtiketleri, sonuc, icerik.OcrIle);
                    break;
                case Bolum.Isveren:
                    EtiketliTabloyuOku(tablo, IsverenEtiketleri, sonuc, icerik.OcrIle);
                    ImzaKaseOku(tablo, sonuc);
                    break;
                case Bolum.Onay:
                    OnaylariOku(tablo, sonuc);
                    break;
            }
        }

        if (sonuc.Count > 0)
        {
            sonuc[Ek16Alanlari.OkumaYontemi] = icerik.OcrIle ? "OCR" : "Metin";
        }
        return sonuc;
    }

    /// <summary>Tablonun hangi bölüm olduğunu içindeki tipik bir etiketten anlar.</summary>
    private static Bolum BolumBul(FormTablosu tablo)
    {
        var tumu = " " + string.Join(" ", tablo.Satirlar.SelectMany(s => s).Select(h => Sadelestir(h.Metin))) + " ";

        if (tumu.Contains(" KIMLIK NO ")) return Bolum.Ogrenci;
        if (tumu.Contains(" HIZMET ALANI ")) return Bolum.Isyeri;
        if (tumu.Contains(" GOREV UNVANI ")) return Bolum.Isveren;
        if (tumu.Contains(" ARZ EDERIM ")) return Bolum.Onay;
        return Bolum.Bilinmiyor;
    }

    /// <summary>"etiket | değer" çiftlerini okur. Etiketin sağındaki hücre değerdir.</summary>
    private static void EtiketliTabloyuOku(FormTablosu tablo, (string Etiket, string Alan)[] etiketler, Dictionary<string, string> sonuc, bool ocr)
    {
        foreach (var satir in tablo.Satirlar)
        {
            for (var i = 0; i < satir.Count - 1; i++)
            {
                var alan = EtiketiEsle(Sadelestir(satir[i].Metin), etiketler, ocr);
                if (alan == null)
                {
                    continue;
                }

                DegeriYaz(alan, satir[i + 1], sonuc, ocr);
                i++; // değer hücresini atla
            }
        }
    }

    private static string? EtiketiEsle(string sade, (string Etiket, string Alan)[] etiketler, bool ocr)
    {
        foreach (var (etiket, alan) in etiketler)
        {
            // "ADI" etiketi "ADI SOYADI" ile karışmasın diye: ya tam eşit ya da "etiket + boşluk" ile başlar
            if (sade == etiket || sade.StartsWith(etiket + " "))
            {
                return alan;
            }
        }

        if (!ocr)
        {
            return null;
        }

        // Taranmış belgede etiketin bir iki harfi okunmamış olabilir ("UHENDIS SAYISI").
        // Kısa etiketlerde ("ADI") yanlış eşleşme riski yüksek olduğu için sadece 6+ harflilerde.
        string? enIyi = null;
        var enAz = int.MaxValue;
        foreach (var (etiket, alan) in etiketler.Where(e => e.Etiket.Length >= 6))
        {
            var izin = etiket.Length >= 14 ? 2 : 1;
            for (var uzunluk = etiket.Length - izin; uzunluk <= etiket.Length + izin; uzunluk++)
            {
                if (uzunluk <= 0 || uzunluk > sade.Length) continue;
                var bas = sade[..uzunluk];
                if (uzunluk < sade.Length && sade[uzunluk] != ' ') continue; // kelime ortasında kesme
                var fark = Mesafe(bas, etiket);
                if (fark <= izin && fark < enAz)
                {
                    enAz = fark;
                    enIyi = alan;
                }
            }
        }
        return enIyi;
    }

    /// <summary>Düzenleme mesafesi (harf ekleme / silme / değiştirme sayısı).</summary>
    private static int Mesafe(string a, string b)
    {
        var onceki = Enumerable.Range(0, b.Length + 1).ToArray();
        for (var i = 1; i <= a.Length; i++)
        {
            var simdiki = new int[b.Length + 1];
            simdiki[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                simdiki[j] = Math.Min(Math.Min(simdiki[j - 1] + 1, onceki[j] + 1), onceki[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            }
            onceki = simdiki;
        }
        return onceki[b.Length];
    }

    private static void DegeriYaz(string alan, FormHucresi hucre, Dictionary<string, string> sonuc, bool ocr)
    {
        var deger = TekSatir(hucre.Metin);

        switch (alan)
        {
            case TcVeUyruk:
                // "12345678950 / T.C."
                var (tc, uyruk) = IkiyeBol(deger);
                if (!deger.Contains('/'))
                {
                    // "/" okunamadıysa: baştaki rakamlar kimlik no, kalanı uyruk
                    var m = Regex.Match(deger, @"^\s*(?<no>\d[\d\s]*\d)\s*(?<uyruk>.*)$");
                    if (m.Success)
                    {
                        tc = m.Groups["no"].Value;
                        uyruk = m.Groups["uyruk"].Value.Trim();
                    }
                }
                if (ocr)
                {
                    // Taramada "T.C." çoğu zaman "TE," / "T.C" / "dT.C." gibi okunur
                    uyruk = Regex.Replace(uyruk, @"^[^\p{L}]+|[^\p{L}.]+$", "");
                    if (Regex.IsMatch(uyruk, @"^[a-z]?\W*T\W{0,2}[CEÇ]\W*$", RegexOptions.IgnoreCase))
                    {
                        uyruk = "T.C.";
                    }
                }
                sonuc[Ek16Alanlari.TcKimlikNo] = Regex.Replace(tc, @"\s+", "");
                sonuc[Ek16Alanlari.Uyruk] = uyruk;
                break;

            case EpostaVeTelefon:
                // "ad.soyad@ogr.kou.edu.tr / +90 530 111 22 33" (telefon boş olabilir)
                var parcalar = deger.Split('/', StringSplitOptions.TrimEntries);
                var eposta = parcalar.FirstOrDefault(p => p.Contains('@')) ?? parcalar[0];
                var telefon = string.Join(" ", parcalar.Where(p => p != eposta && p.Length > 0));

                // Taramada "/" kaybolabilir: "ad@ogr.kou.edu.tr*905301112233" → sondaki telefonu ayır
                if (telefon.Length == 0)
                {
                    var sonTel = Regex.Match(eposta, @"^(?<e>.*?[A-Za-z])\s*(?<t>[+*#(4]?\s?90[\d\s]{10,14}|0\s?5[\d\s]{9,13})$");
                    if (sonTel.Success)
                    {
                        eposta = sonTel.Groups["e"].Value;
                        telefon = sonTel.Groups["t"].Value.Trim();
                    }
                }
                if (ocr)
                {
                    telefon = OcrMetinDuzeltici.Duzelt(telefon);
                }
                sonuc[Ek16Alanlari.Email] = Regex.Replace(eposta, @"\s+", "");
                sonuc[Ek16Alanlari.Telefon] = telefon;
                break;

            case Ek16Alanlari.SaglikYardimiStatusu:
                sonuc[alan] = IsaretliKutular(deger);
                break;

            default:
                if (SayiAlanlari.Contains(alan))
                {
                    var sayi = Regex.Match(deger, @"\d+");
                    deger = sayi.Success ? sayi.Value : deger;
                }
                sonuc[alan] = BosluksuzAlanlar.Contains(alan) ? Regex.Replace(deger, @"\s+", "") : deger;
                break;
        }
    }

    /// <summary>"1-☐ 2-☒ 3-☐ ..." → "2". Birden fazla kutu işaretliyse "2,4" döner.</summary>
    private static string IsaretliKutular(string metin)
    {
        var isaretliler = Regex.Matches(metin, @"([1-6])\s*-?\s*[☒☑✔✓■]")
                               .Select(m => m.Groups[1].Value);
        return string.Join(",", isaretliler);
    }

    /// <summary>
    /// İşveren tablosunda etiket/değer sütunlarının sağındaki birleştirilmiş hücre "İmza / Kaşe" alanıdır.
    /// İçinde resim ya da "İmza / Kaşe" yazısı dışında metin varsa dolu sayılır.
    /// </summary>
    private static void ImzaKaseOku(FormTablosu tablo, Dictionary<string, string> sonuc)
    {
        var resimVar = false;
        var metinler = new List<string>();

        foreach (var hucre in tablo.Satirlar.SelectMany(s => s.Skip(2)))
        {
            resimVar |= hucre.ResimVar;
            var kalan = Regex.Replace(hucre.Metin, @"[İI]mza\s*/\s*Ka[şs]e", "", RegexOptions.IgnoreCase).Trim();
            if (kalan.Count(char.IsLetterOrDigit) >= 2)
            {
                metinler.Add(kalan);
            }
        }

        var parcalar = new List<string>();
        if (resimVar) parcalar.Add("[kaşe/imza görseli]");
        parcalar.AddRange(metinler);
        sonuc[Ek16Alanlari.IsverenImzaKase] = TekSatir(string.Join(" ", parcalar));
    }

    /// <summary>
    /// Son tablo: solda öğrenci onayı ("... arz ederim  Tarih:  İmza:"), sağda danışman onayı
    /// ("Adı: Soyadı: Tarih: İmza:"). Hazır yazılar çıkarıldıktan sonra kalan bir şey varsa onay doludur.
    /// </summary>
    private static void OnaylariOku(FormTablosu tablo, Dictionary<string, string> sonuc)
    {
        foreach (var hucre in tablo.Satirlar.SelectMany(s => s))
        {
            var metin = TekSatir(hucre.Metin);
            string alan;

            var arzEderim = metin.IndexOf("arz ederim", StringComparison.OrdinalIgnoreCase);
            if (arzEderim >= 0)
            {
                alan = Ek16Alanlari.OgrenciOnayi;
                metin = metin[(arzEderim + "arz ederim".Length)..];
            }
            else
            {
                alan = Ek16Alanlari.DanismanOnayi;
            }

            var kalan = Regex.Replace(metin, @"(Ad[ıi]|Soyad[ıi]|Tarih|[İI]mza)\s*:?", "", RegexOptions.IgnoreCase);
            kalan = TekSatir(kalan.Trim(' ', '.', '…'));
            if (kalan.Count(char.IsLetterOrDigit) < 2)
            {
                kalan = string.Empty; // tarama kırıntısı ("(", "|") onay sayılmaz
            }
            if (hucre.ResimVar)
            {
                kalan = TekSatir("[imza görseli] " + kalan);
            }

            // Aynı alan iki hücreye bölünmüşse (PDF) değerleri birleştir
            sonuc[alan] = sonuc.TryGetValue(alan, out var onceki) ? TekSatir(onceki + " " + kalan) : kalan;
        }
    }

    // ---------------- Yardımcılar ----------------

    private static (string, string) IkiyeBol(string deger)
    {
        var bolu = deger.IndexOf('/');
        return bolu < 0 ? (deger.Trim(), string.Empty) : (deger[..bolu].Trim(), deger[(bolu + 1)..].Trim());
    }

    private static string TekSatir(string metin) => Regex.Replace(metin, @"\s+", " ").Trim();

    /// <summary>"T.C. KİMLİK NO/ UYRUĞU" → "T C KIMLIK NO UYRUGU"</summary>
    public static string Sadelestir(string metin)
    {
        var s = metin.ToUpper(Tr)
            .Replace('İ', 'I').Replace('Ş', 'S').Replace('Ğ', 'G').Replace('Ü', 'U')
            .Replace('Ö', 'O').Replace('Ç', 'C').Replace('Â', 'A').Replace('Î', 'I').Replace('Û', 'U');
        s = Regex.Replace(s, @"[^A-Z0-9]+", " ");
        return s.Trim();
    }
}
