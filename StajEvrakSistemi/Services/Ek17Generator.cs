using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using StajEvrakSistemi.Models;
using StajEvrakSistemi.Readers;

namespace StajEvrakSistemi.Services;

/// <summary>
/// Gereksinim 4.7 – Tamamlanmış Ek-16'dan Ek-17 (Staj Sicil Fişi) üretir.
///
/// Şablon: Sablonlar/Ek17_StajSicilFisi.docx (fakültenin formu; noktalı yerlere {{AD_SOYAD}} gibi yer tutucular konuldu).
/// .docx bir ZIP arşivi olduğu için word/document.xml içindeki yer tutucular değerlerle değiştirilip yeni bir
/// .docx yazılır. Ek-16'da karşılığı olmayan alanlar (doğum yeri, sınıf, çalışmadığı gün) noktalı bırakılır;
/// değerlendirme tablosu ve imza bölümü işveren tarafından doldurulur.
/// </summary>
public class Ek17Generator
{
    private const string Bos = "…………………………";
    private static readonly CultureInfo Tr = new("tr-TR");

    private readonly string _sablonYolu;

    public Ek17Generator(IWebHostEnvironment env)
    {
        _sablonYolu = Path.Combine(env.ContentRootPath, "Sablonlar", "Ek17_StajSicilFisi.docx");
    }

    /// <summary>Belgeden Ek-17 .docx üretir. Belgenin Student, StajBilgisi ve OkunanAlanlar'ı yüklü olmalı.</summary>
    public byte[] Olustur(Document belge)
    {
        if (belge.Durum != DocumentDurum.Tamamlandi)
        {
            throw new InvalidOperationException("Ek-17 yalnızca tamamlanmış belgeden üretilebilir.");
        }

        var degerler = Degerler(belge);

        using var cikti = new MemoryStream();
        using (var sablon = ZipFile.OpenRead(_sablonYolu))
        using (var yeni = new ZipArchive(cikti, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var giris in sablon.Entries)
            {
                var hedef = yeni.CreateEntry(giris.FullName, CompressionLevel.Optimal);
                using var okuma = giris.Open();
                using var yazma = hedef.Open();

                if (giris.FullName.StartsWith("word/") && giris.FullName.EndsWith(".xml"))
                {
                    using var sr = new StreamReader(okuma, Encoding.UTF8);
                    var xml = sr.ReadToEnd();
                    foreach (var (anahtar, deger) in degerler)
                    {
                        xml = xml.Replace("{{" + anahtar + "}}", SecurityElement.Escape(deger));
                    }
                    var bayt = new UTF8Encoding(false).GetBytes(xml);
                    yazma.Write(bayt, 0, bayt.Length);
                }
                else
                {
                    okuma.CopyTo(yazma);
                }
            }
        }

        return cikti.ToArray();
    }

    /// <summary>Birden çok tamamlanmış belgenin Ek-17'lerini tek ZIP dosyasında verir.</summary>
    public byte[] TopluOlustur(IEnumerable<Document> belgeler)
    {
        using var cikti = new MemoryStream();
        using (var zip = new ZipArchive(cikti, ZipArchiveMode.Create, leaveOpen: true))
        {
            var adlar = new HashSet<string>();
            foreach (var belge in belgeler)
            {
                // Aynı öğrencinin birden çok tamamlanmış belgesi varsa dosya adları çakışmasın
                var ad = DosyaAdi(belge);
                if (!adlar.Add(ad))
                {
                    ad = ad.Replace(".docx", $"_{belge.Id}.docx");
                    adlar.Add(ad);
                }
                var giris = zip.CreateEntry(ad, CompressionLevel.NoCompression);
                using var akis = giris.Open();
                var bayt = Olustur(belge);
                akis.Write(bayt, 0, bayt.Length);
            }
        }
        return cikti.ToArray();
    }

    public static string DosyaAdi(Document belge) =>
        $"Ek17_{belge.Student?.OgrenciNo ?? belge.Id.ToString()}_{DosyaAdinaUygun(belge.Student?.AdSoyad)}.docx";

    /// <summary>Şablondaki yer tutucuların değerleri. Önce belgeden okunan değer, yoksa formdaki/profildeki değer.</summary>
    public static Dictionary<string, string> Degerler(Document belge)
    {
        var ogrenci = belge.Student;
        var staj = belge.StajBilgisi;
        string? Okunan(string alan) =>
            belge.OkunanAlanlar.FirstOrDefault(a => a.AlanAdi == alan)?.Deger is { Length: > 0 } d ? d : null;

        var bolum = Okunan(Ek16Alanlari.Bolum) ?? ogrenci?.Bolum;
        var isyeriAdresi = Okunan(Ek16Alanlari.IsyeriAdresi) ?? staj?.IsyeriAdresi;

        return new Dictionary<string, string>
        {
            ["BOLUM"] = string.IsNullOrWhiteSpace(bolum) ? Bos : bolum.ToUpper(Tr),
            ["AD_SOYAD"] = ogrenci?.AdSoyad ?? Okunan(Ek16Alanlari.AdSoyad) ?? Bos,
            ["DOGUM_YERI"] = Bos,
            ["DOGUM_TARIHI"] = ogrenci?.DogumTarihi?.ToString("dd.MM.yyyy") ?? Okunan(Ek16Alanlari.DogumTarihi) ?? Bos,
            ["SINIF_NO"] = $"……… / {ogrenci?.OgrenciNo ?? Okunan(Ek16Alanlari.OgrenciNo)}",
            ["BASLAMA"] = Okunan(Ek16Alanlari.StajBaslangic) ?? staj?.StajBaslangic.ToString("dd.MM.yyyy") ?? Bos,
            ["AYRILMA"] = Okunan(Ek16Alanlari.StajBitis) ?? staj?.StajBitis.ToString("dd.MM.yyyy") ?? Bos,
            ["CALISILAN_GUN"] = Okunan(Ek16Alanlari.StajGunSayisi) ?? Bos,
            ["CALISILMAYAN_GUN"] = "………",
            ["ISYERI_ADI"] = Okunan(Ek16Alanlari.IsyeriAdi) ?? staj?.IsyeriAdi ?? Bos,
            ["IL"] = IlBul(isyeriAdresi) ?? Bos,
            ["ISCI_SAYISI"] = Okunan(Ek16Alanlari.CalisanSayisi) ?? Bos,
            ["MUHENDIS_SAYISI"] = Okunan(Ek16Alanlari.MuhendisSayisi) ?? staj?.MuhendisSayisi.ToString() ?? Bos
        };
    }

    /// <summary>Açık adresin son parçası ilçe/il'dir: "…, Daire No: 12, İzmit/Kocaeli" → "Kocaeli".</summary>
    public static string? IlBul(string? adres)
    {
        if (string.IsNullOrWhiteSpace(adres)) return null;
        var parcalar = adres.Split(new[] { ',', '/' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var son = parcalar.LastOrDefault();
        return string.IsNullOrEmpty(son) || Regex.IsMatch(son, @"\d") ? null : son;
    }

    private static string DosyaAdinaUygun(string? metin)
    {
        if (string.IsNullOrWhiteSpace(metin)) return "ogrenci";
        var s = metin.Replace('ı', 'i').Replace('İ', 'I').Replace('ş', 's').Replace('Ş', 'S').Replace('ğ', 'g')
            .Replace('Ğ', 'G').Replace('ü', 'u').Replace('Ü', 'U').Replace('ö', 'o').Replace('Ö', 'O')
            .Replace('ç', 'c').Replace('Ç', 'C');
        return Regex.Replace(s, @"[^A-Za-z0-9]+", "_").Trim('_');
    }
}
