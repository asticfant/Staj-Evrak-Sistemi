using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;

namespace StajEvrakSistemi.Readers;

/// <summary>
/// PDF okuyucu (PdfPig).
/// PDF'te "tablo" kavramı yoktur: sadece çizgiler ve belirli koordinatlara yazılmış kelimeler vardır.
/// Bu yüzden tablo şöyle geri kurulur:
///   1) Sayfadaki yatay ve dikey çizgiler toplanır (tablo kenarlıkları).
///   2) Art arda gelen iki yatay çizgi arası bir satır bandıdır; o bandı boydan boya kesen
///      dikey çizgiler hücre sınırlarıdır. Dikey çizgi yoksa band tablo dışıdır (tablolar arası boşluk).
///   3) Her kelime, orta noktası hangi hücrenin içindeyse o hücreye yazılır. Resimler (kaşe) de aynı şekilde.
/// Çıkan yapı DocxReader'ınkiyle aynıdır, etiket eşleme Ek16FormCozumleyici'de yapılır.
/// </summary>
public class PdfReader : Ek16FormOkuyucu
{
    private const double CizgiToleransi = 1.5; // pt – çizgi "yatay" sayılmak için en fazla eğim
    private const double BirlestirmeToleransi = 2.0; // pt – bu kadar yakın çizgiler aynı çizgidir
    private const double EnKisaCizgi = 4.0; // pt – daha kısa parçalar (harf süsleri vb.) yok sayılır
    private const double KirilmaPayi = 16.0; // pt – hücre iç boşlukları (sol + sağ) için pay

    private record Cizgi(double X1, double Y1, double X2, double Y2);

    private record Hucre(double Sol, double Sag, double Alt, double Ust, FormHucresi Icerik)
    {
        public bool IcindeMi(double x, double y) => x >= Sol && x <= Sag && y >= Alt && y <= Ust;
    }

    protected override FormIcerigi TablolariOku(string dosyaYolu)
    {
        var icerik = new FormIcerigi();

        using var pdf = PdfDocument.Open(dosyaYolu);
        foreach (var sayfa in pdf.GetPages())
        {
            SayfayiOku(sayfa, icerik);
        }

        return icerik;
    }

    private static void SayfayiOku(Page sayfa, FormIcerigi icerik)
    {
        var (yataylar, dikeyler) = CizgileriTopla(sayfa);

        // Yatay çizgilerin y değerleri, yukarıdan aşağıya (PDF'te y yukarı doğru artar)
        var satirSinirlari = Kumele(yataylar.Select(c => c.Y1)).OrderByDescending(y => y).ToList();

        var hucreler = new List<(Hucre Hucre, List<Word> Kelimeler)>();
        FormTablosu? tablo = null;

        for (var i = 0; i < satirSinirlari.Count - 1; i++)
        {
            var ust = satirSinirlari[i];
            var alt = satirSinirlari[i + 1];
            var orta = (ust + alt) / 2;

            // Bu bandı yukarıdan aşağı kesen dikey çizgiler → hücre sınırları
            var sutunSinirlari = Kumele(dikeyler
                    .Where(d => Math.Min(d.Y1, d.Y2) <= orta && Math.Max(d.Y1, d.Y2) >= orta)
                    .Select(d => d.X1))
                .OrderBy(x => x)
                .ToList();

            if (sutunSinirlari.Count < 2)
            {
                tablo = null; // tablo bitti (iki tablo arasındaki boşluk)
                continue;
            }

            if (tablo == null)
            {
                tablo = new FormTablosu();
                icerik.Tablolar.Add(tablo);
            }

            var satir = new List<FormHucresi>();
            for (var j = 0; j < sutunSinirlari.Count - 1; j++)
            {
                var h = new Hucre(sutunSinirlari[j], sutunSinirlari[j + 1], alt, ust, new FormHucresi());
                hucreler.Add((h, new List<Word>()));
                satir.Add(h.Icerik);
            }
            tablo.Satirlar.Add(satir);
        }

        // Kelimeleri hücrelere dağıt
        foreach (var kelime in sayfa.GetWords())
        {
            var k = kelime.BoundingBox;
            var hedef = hucreler.FirstOrDefault(h => h.Hucre.IcindeMi(k.Centroid.X, k.Centroid.Y));
            hedef.Kelimeler?.Add(kelime);
        }

        foreach (var (hucre, kelimeler) in hucreler)
        {
            hucre.Icerik.Metin = KelimeleriBirlestir(kelimeler, hucre.Sag - hucre.Sol);
        }

        // Resimleri (kaşe / imza) hücrelere işaretle
        foreach (var resim in sayfa.GetImages())
        {
            var r = resim.BoundingBox;
            var hedef = hucreler.FirstOrDefault(h => h.Hucre.IcindeMi(r.Centroid.X, r.Centroid.Y));
            if (hedef.Hucre != null)
            {
                hedef.Hucre.Icerik.ResimVar = true;
            }
        }
    }

    /// <summary>
    /// Sayfadaki çizim yollarından yatay ve dikey çizgileri çıkarır.
    /// Kenarlık bazen çizgi (line), bazen ince dolu dikdörtgen olarak çizilir; ikisi de yakalanır.
    /// </summary>
    private static (List<Cizgi> Yataylar, List<Cizgi> Dikeyler) CizgileriTopla(Page sayfa)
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
                    if (b.Width <= CizgiToleransi * 2 && b.Height > EnKisaCizgi)
                    {
                        var x = (b.Left + b.Right) / 2;
                        parcalar.Add(new Cizgi(x, b.Bottom, x, b.Top));
                    }
                    else if (b.Height <= CizgiToleransi * 2 && b.Width > EnKisaCizgi)
                    {
                        var y = (b.Bottom + b.Top) / 2;
                        parcalar.Add(new Cizgi(b.Left, y, b.Right, y));
                    }
                }
            }
        }

        var yataylar = parcalar
            .Where(c => Math.Abs(c.Y1 - c.Y2) <= CizgiToleransi && Math.Abs(c.X1 - c.X2) >= EnKisaCizgi)
            .ToList();
        var dikeyler = parcalar
            .Where(c => Math.Abs(c.X1 - c.X2) <= CizgiToleransi && Math.Abs(c.Y1 - c.Y2) >= EnKisaCizgi)
            .ToList();
        return (yataylar, dikeyler);
    }

    /// <summary>Birbirine çok yakın koordinatları tek değere indirir (çift çizilmiş kenarlıklar).</summary>
    private static List<double> Kumele(IEnumerable<double> degerler)
    {
        var sonuc = new List<double>();
        foreach (var d in degerler.OrderBy(v => v))
        {
            if (sonuc.Count == 0 || d - sonuc[^1] > BirlestirmeToleransi)
            {
                sonuc.Add(d);
            }
        }
        return sonuc;
    }

    /// <summary>
    /// Hücredeki kelimeleri satır satır (yukarıdan aşağı, soldan sağa) birleştirir.
    /// Hücreye sığmayan tek bir kelime (uzun e-posta, "Karamürsel/Kocaeli") PDF'te harfin ortasından
    /// alt satıra kırılır. Bir satırda tek kelime varsa ve bu kelime hücreyi neredeyse dolduruyorsa
    /// alt satırla boşluksuz birleştirilir.
    /// </summary>
    private static string KelimeleriBirlestir(List<Word> kelimeler, double hucreGenisligi)
    {
        var satirlar = new List<List<Word>>();
        foreach (var k in kelimeler.OrderByDescending(k => k.BoundingBox.Bottom))
        {
            var satir = satirlar.FirstOrDefault(s =>
                Math.Abs(s[0].BoundingBox.Bottom - k.BoundingBox.Bottom) <= k.BoundingBox.Height / 2);
            if (satir == null)
            {
                satirlar.Add(new List<Word> { k });
            }
            else
            {
                satir.Add(k);
            }
        }

        var sonuc = new System.Text.StringBuilder();
        List<Word>? onceki = null;
        foreach (var satir in satirlar)
        {
            var sirali = satir.OrderBy(k => k.BoundingBox.Left).ToList();
            if (onceki != null)
            {
                var kirilmis = onceki.Count == 1 && onceki[0].BoundingBox.Width >= hucreGenisligi - KirilmaPayi;
                if (!kirilmis)
                {
                    sonuc.Append(' ');
                }
            }
            sonuc.Append(string.Join(" ", sirali.Select(k => k.Text)));
            onceki = sirali;
        }
        return sonuc.ToString();
    }
}
