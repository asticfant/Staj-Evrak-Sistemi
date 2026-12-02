using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;

namespace StajEvrakSistemi.Readers;

/// <summary>
/// PDF okuyucu (PdfPig).
/// PDF'te "tablo" kavramı yoktur: sadece çizgiler ve belirli koordinatlara yazılmış kelimeler vardır.
/// Sayfadaki yatay/dikey çizgiler toplanır, TabloKurucu bunlardan hücreleri kurar ve kelimeleri dağıtır.
///
/// Taranmış PDF'te (sayfa tek bir resimden ibaret, metin yok) sayfadaki resim OCR okuyucusuna verilir.
/// </summary>
public class PdfReader : Ek16FormOkuyucu
{
    private readonly OcrReader _ocr;

    public PdfReader(OcrReader ocr)
    {
        _ocr = ocr;
    }

    protected override FormIcerigi TablolariOku(string dosyaYolu)
    {
        var icerik = new FormIcerigi();

        using var pdf = PdfDocument.Open(dosyaYolu);
        foreach (var sayfa in pdf.GetPages())
        {
            var kelimeler = sayfa.GetWords().ToList();

            if (kelimeler.Count == 0)
            {
                TaranmisSayfayiOku(sayfa, icerik);
                continue;
            }

            SayfayiOku(sayfa, kelimeler, icerik);
        }

        return icerik;
    }

    private static void SayfayiOku(Page sayfa, List<Word> kelimeler, FormIcerigi icerik)
    {
        var olcu = TabloOlculeri.Pdf;
        var hucreler = TabloKurucu.Kur(CizgileriTopla(sayfa), icerik, olcu);

        var konumlu = kelimeler.Select(k => new KonumluKelime(
            k.Text, k.BoundingBox.Left, k.BoundingBox.Bottom, k.BoundingBox.Right, k.BoundingBox.Top));
        TabloKurucu.KelimeleriYerlestir(hucreler, konumlu, olcu);

        // Resimleri (kaşe / imza) hücrelere işaretle
        foreach (var resim in sayfa.GetImages())
        {
            var r = resim.BoundingBox;
            var hedef = hucreler.FirstOrDefault(h => h.IcindeMi(r.Centroid.X, r.Centroid.Y));
            if (hedef != null)
            {
                hedef.Icerik.ResimVar = true;
            }
        }
    }

    /// <summary>Metni olmayan sayfa (taranmış belge): içindeki en büyük resmi OCR ile okur.</summary>
    private void TaranmisSayfayiOku(Page sayfa, FormIcerigi icerik)
    {
        var resim = sayfa.GetImages()
            .OrderByDescending(r => r.BoundingBox.Width * r.BoundingBox.Height)
            .FirstOrDefault();
        if (resim == null)
        {
            return;
        }

        // JPEG resimler PDF'te olduğu gibi saklanır (RawBytes = .jpg dosyası); diğerleri PNG'ye çevrilir.
        var baytlar = resim.TryGetPng(out var png) ? png : resim.RawBytes.ToArray();
        if (baytlar.Length == 0)
        {
            return;
        }

        var taranmis = _ocr.GoruntudenOku(baytlar);
        icerik.Tablolar.AddRange(taranmis.Tablolar);
        icerik.OcrIle = true;
    }

    /// <summary>
    /// Sayfadaki çizim yollarından çizgi parçalarını çıkarır.
    /// Kenarlık bazen çizgi (line), bazen ince dolu dikdörtgen olarak çizilir; ikisi de yakalanır.
    /// </summary>
    private static List<Cizgi> CizgileriTopla(Page sayfa)
    {
        var parcalar = new List<Cizgi>();

        foreach (var yol in sayfa.Paths.Where(p => !p.IsClipping))
        {
            foreach (var altYol in yol)
            {
                PdfPoint? baslangic = null, son = null;
                foreach (var komut in altYol.Commands)
                {
                    switch (komut)
                    {
                        case PdfSubpath.Move m:
                            baslangic = son = m.Location;
                            break;
                        case PdfSubpath.Line l:
                            parcalar.Add(new Cizgi(l.From.X, l.From.Y, l.To.X, l.To.Y));
                            son = l.To;
                            break;
                        case PdfSubpath.Close when baslangic.HasValue && son.HasValue:
                            parcalar.Add(new Cizgi(son.Value.X, son.Value.Y, baslangic.Value.X, baslangic.Value.Y));
                            son = baslangic;
                            break;
                    }
                }

                // İnce dolu dikdörtgen → ortasından geçen çizgi
                var kutu = altYol.GetBoundingRectangle();
                if (kutu.HasValue && yol.IsFilled)
                {
                    var b = kutu.Value;
                    if (b.Width <= 3 && b.Height > 4)
                    {
                        var x = (b.Left + b.Right) / 2;
                        parcalar.Add(new Cizgi(x, b.Bottom, x, b.Top));
                    }
                    else if (b.Height <= 3 && b.Width > 4)
                    {
                        var y = (b.Bottom + b.Top) / 2;
                        parcalar.Add(new Cizgi(b.Left, y, b.Right, y));
                    }
                }
            }
        }

        return parcalar;
    }
}
