using StajEvrakSistemi.Models;

namespace StajEvrakSistemi.Readers;

/// <summary>
/// Dosya türüne göre doğru okuyucuyu seçer. Okunamayan türlerde null döner.
/// Dönüş tipi arayüzdür; çağıran taraf hangi okuyucuyla çalıştığını bilmez (çok biçimlilik).
/// </summary>
public class OkuyucuSecici
{
    private readonly DocxReader _docx;
    private readonly PdfReader _pdf;
    private readonly OcrReader _ocr;

    public OkuyucuSecici(DocxReader docx, PdfReader pdf, OcrReader ocr)
    {
        _docx = docx;
        _pdf = pdf;
        _ocr = ocr;
    }

    public IDocumentReader? Sec(DosyaTuru tur)
    {
        // .doc (eski Word ikili biçimi) okunmaz; null dönünce belge İnceleniyor'da kalır ve admin elle inceler.
        return tur switch
        {
            DosyaTuru.Pdf => _pdf,       // taranmış PDF'i kendi içinde OCR'a yönlendirir
            DosyaTuru.Docx => _docx,
            DosyaTuru.Jpeg or DosyaTuru.Png => _ocr,
            _ => null
        };
    }
}
