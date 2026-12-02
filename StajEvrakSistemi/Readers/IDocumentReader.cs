namespace StajEvrakSistemi.Readers;

/// <summary>
/// Belge okuma sözleşmesi (soyutlama + çok biçimlilik).
/// Her okuyucu belgeyi "alan adı -> değer" sözlüğüne çevirir (anahtarlar: Ek16Alanlari).
/// Finalde OCR eklenince sadece yeni bir okuyucu sınıfı yazılır, başka kod değişmez.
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
        return Ek16FormCozumleyici.Coz(icerik);
    }

    protected abstract FormIcerigi TablolariOku(string dosyaYolu);
}
