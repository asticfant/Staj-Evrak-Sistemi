using StajEvrakSistemi.Models;

namespace StajEvrakSistemi.Readers;

/// <summary>
/// Final: JPEG/PNG (taranmış form) için OCR okuyucu.
/// OCR çıktısındaki kelime koordinatlarından FormIcerigi kurulacak; eşleme yine Ek16FormCozumleyici'de.
/// </summary>
public class OcrReader : IDocumentReader
{
    public Dictionary<string, string> Oku(string dosyaYolu)
    {
        throw new NotSupportedException("OCR okuma final kapsamında.");
    }
}

/// <summary>
/// Dosya türüne göre doğru okuyucuyu seçer. Okunamayan türlerde null döner.
/// Dönüş tipi arayüzdür; çağıran taraf hangi okuyucuyla çalıştığını bilmez (çok biçimlilik).
/// </summary>
public class OkuyucuSecici
{
    private readonly DocxReader _docx;
    private readonly PdfReader _pdf;

    public OkuyucuSecici(DocxReader docx, PdfReader pdf)
    {
        _docx = docx;
        _pdf = pdf;
    }

    public IDocumentReader? Sec(DosyaTuru tur)
    {
        // .doc (eski Word), JPEG ve PNG henüz okunmaz; null dönünce belge
        // İnceleniyor'da kalır ve admin elle inceler.
        return tur switch
        {
            DosyaTuru.Pdf => _pdf,
            DosyaTuru.Docx => _docx,
            _ => null
        };
    }
}
