namespace StajEvrakSistemi.Readers;

/// <summary>
/// Okuyucunun belgeden çıkardığı ham tablo yapısı.
/// DocxReader bunu Word tablolarından, PdfReader sayfadaki çizgilerden (hücre sınırları) kurar.
/// Ek16FormCozumleyici bu yapıyı alan sözlüğüne çevirir; böylece iki okuyucu aynı kuralları paylaşır.
/// </summary>
public class FormIcerigi
{
    public List<FormTablosu> Tablolar { get; } = new();

    /// <summary>Tablolar OCR ile mi okundu? (taranmış belge; karşılaştırmada küçük yazım farkları tolere edilir)</summary>
    public bool OcrIle { get; set; }
}

public class FormTablosu
{
    public List<List<FormHucresi>> Satirlar { get; } = new();
}

public class FormHucresi
{
    public string Metin { get; set; } = string.Empty;

    /// <summary>Hücrede resim var mı? (kaşe / imza görseli)</summary>
    public bool ResimVar { get; set; }
}
