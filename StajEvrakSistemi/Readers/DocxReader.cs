using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace StajEvrakSistemi.Readers;

/// <summary>
/// Word (.docx) okuyucu.
/// .docx dosyası aslında bir ZIP arşividir; belgenin içeriği "word/document.xml" dosyasındadır.
/// Bu XML'deki tablolar (w:tbl) → satırlar (w:tr) → hücreler (w:tc) sırasıyla gezilir.
///
/// Sağlık statüsü kutucukları Word içerik denetimi (checkbox) olarak durur; işaretli kutu
/// metinde "☒", boş kutu "☐" olarak görünür. Ek16FormCozumleyici bu işarete bakar.
/// </summary>
public class DocxReader : Ek16FormOkuyucu
{
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static readonly XNamespace W14 = "http://schemas.microsoft.com/office/word/2010/wordml";

    protected override FormIcerigi TablolariOku(string dosyaYolu)
    {
        using var zip = ZipFile.OpenRead(dosyaYolu);
        var giris = zip.GetEntry("word/document.xml")
            ?? throw new InvalidDataException("Word belgesinin içeriği (word/document.xml) bulunamadı.");

        XDocument xml;
        using (var akis = giris.Open())
        {
            xml = XDocument.Load(akis);
        }

        var icerik = new FormIcerigi();

        // Sadece en dıştaki tablolar (iç içe tablo formda yok ama olursa üst tablonun hücresinde kalsın)
        foreach (var tbl in xml.Descendants(W + "tbl").Where(t => !t.Ancestors(W + "tbl").Any()))
        {
            var tablo = new FormTablosu();
            foreach (var tr in tbl.Elements(W + "tr"))
            {
                var satir = tr.Elements(W + "tc")
                    .Select(tc => new FormHucresi
                    {
                        Metin = HucreMetni(tc),
                        ResimVar = tc.Descendants(W + "drawing").Any() || tc.Descendants(W + "pict").Any()
                    })
                    .ToList();
                tablo.Satirlar.Add(satir);
            }
            icerik.Tablolar.Add(tablo);
        }

        return icerik;
    }

    /// <summary>Hücredeki paragrafları boşlukla birleştirir.</summary>
    private static string HucreMetni(XElement tc)
    {
        var paragraflar = tc.Descendants(W + "p").Select(ParagrafMetni);
        return string.Join(" ", paragraflar).Trim();
    }

    private static string ParagrafMetni(XElement p)
    {
        var sb = new StringBuilder();
        foreach (var e in p.Descendants())
        {
            if (e.Name == W + "t")
            {
                // Kutucuk metni Word'de "☒/☐" olarak tutulur; yine de asıl işaret w14:checked değeridir.
                var kutu = e.Ancestors(W + "sdt").FirstOrDefault()?.Descendants(W14 + "checked").FirstOrDefault();
                if (kutu != null)
                {
                    var isaretli = (string?)kutu.Attribute(W14 + "val") is "1" or "true";
                    sb.Append(isaretli ? '☒' : '☐');
                }
                else
                {
                    sb.Append(e.Value);
                }
            }
            else if (e.Name == W + "tab" || e.Name == W + "br")
            {
                sb.Append(' ');
            }
        }
        return sb.ToString();
    }
}
