namespace StajEvrakSistemi.Readers;

/// <summary>
/// Belge okuma sözleşmesi (soyutlama + çok biçimlilik).
/// Her okuyucu belgeyi "alan adı -> değer" sözlüğüne çevirir (anahtarlar: Ek16Alanlari).
/// OCR (OcrReader) da bu arayüzle eklendi: yeni bir okuyucu sınıfı yazmak yeterli oldu, başka kod değişmedi.
/// </summary>
public interface IDocumentReader
{
    Dictionary<string, string> Oku(string dosyaYolu);
}

/// <summary>
/// Resmi Ek-16 formunu okuyan okuyucuların ortak üst sınıfı (soyutlama + kalıtım).
/// Tasarım kalıbı: Template Method
///   Oku()          : iskelet – belgeden tabloları çıkar, sonra Ek16FormCozumleyici ile alanlara çevir.
///   TablolariOku() : değişen adım – Word'de tablo XML'inden, PDF'te çizgi koordinatlarından tablolar kurulur.
/// Etiket eşleme kuralları tek yerde (Ek16FormCozumleyici) olduğu için iki okuyucu aynı sonucu üretir.
/// </summary>
public abstract class Ek16FormOkuyucu : IDocumentReader
{
    public Dictionary<string, string> Oku(string dosyaYolu)
    {
        var icerik = TablolariOku(dosyaYolu);
        var alanlar = Ek16FormCozumleyici.Coz(icerik);
        ElYazisiIleTamamla(alanlar, icerik.ElYazisiAlanlari);
        return alanlar;
    }

    protected abstract FormIcerigi TablolariOku(string dosyaYolu);

    /// <summary>
    /// El yazısı okuyucunun bulduğu metin alanlarını sonuca yazar (boş olanlar Tesseract değerini bozmaz).
    /// İmza / kaşe ve onay alanlarına dokunulmaz: onlar piksel analizinden gelir.
    /// Sağlık statüsü sadece "2" ya da "1,2,3" biçimindeyse alınır.
    /// </summary>
    public static void ElYazisiIleTamamla(Dictionary<string, string> alanlar, IReadOnlyDictionary<string, string> elYazisi)
    {
        foreach (var (alan, deger) in elYazisi)
        {
            if (string.IsNullOrWhiteSpace(deger) || !GeminiElYazisiOkuyucu.OkunacakAlanlar.Contains(alan))
            {
                continue;
            }
            if (alan == Ek16Alanlari.SaglikYardimiStatusu &&
                !System.Text.RegularExpressions.Regex.IsMatch(deger, @"^[1-6](\s*,\s*[1-6])*$"))
            {
                continue;
            }
            alanlar[alan] = deger.Trim();
        }
    }
}
