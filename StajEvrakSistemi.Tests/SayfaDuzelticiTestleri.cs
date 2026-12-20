using StajEvrakSistemi.Readers;

namespace StajEvrakSistemi.Tests;

/// <summary>Telefon fotoğrafı ön işleme: sayfayı bulma, perspektif düzeltme, ışık eşitleme (sentetik görüntülerle).</summary>
public class SayfaDuzelticiTestleri
{
    // Masa (gri) üzerinde biraz döndürülmüş / yamuk beyaz sayfa; sayfada yatay çizgiler
    private static OcrSayfasi Fotograf(out (double X, double Y)[] koseler)
    {
        const int W = 900, H = 1200;
        koseler = new[] { (130.0, 120.0), (760.0, 95.0), (790.0, 1080.0), (110.0, 1100.0) };
        var gri = new byte[W * H];
        var k = koseler;
        for (var y = 0; y < H; y++)
            for (var x = 0; x < W; x++)
            {
                var icinde = true;
                for (var i = 0; i < 4; i++)
                {
                    var (ax, ay) = k[i]; var (bx, by) = k[(i + 1) % 4];
                    if ((bx - ax) * (y - ay) - (by - ay) * (x - ax) < 0) { icinde = false; break; }
                }
                // Formdaki gibi kenar boşluklu yatay çizgiler (sayfa kenarına değmez)
                var cizgi = y % 120 < 3 && x > 220 && x < 680;
                gri[y * W + x] = icinde ? (byte)(cizgi ? 40 : 235) : (byte)75;
            }
        return new OcrSayfasi { Genislik = W, Yukseklik = H, Gri = gri };
    }

    [Fact]
    public void Masadaki_sayfa_bulunur_ve_dikdortgene_duzlestirilir()
    {
        var foto = Fotograf(out var k);
        var duz = SayfaDuzeltici.PerspektifiDuzelt(foto);

        Assert.NotEqual(foto, duz);
        double Uz((double X, double Y) a, (double X, double Y) b) => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2));
        var beklenenGenislik = (Uz(k[0], k[1]) + Uz(k[3], k[2])) / 2;
        Assert.InRange(duz.Genislik, beklenenGenislik * 0.95, beklenenGenislik * 1.02);

        // Kenarlarda masa kalmamış: dört köşe pikseli kâğıt rengi
        foreach (var (x, y) in new[] { (2, 2), (duz.Genislik - 3, 2), (2, duz.Yukseklik - 3), (duz.Genislik - 3, duz.Yukseklik - 3) })
        {
            Assert.True(duz.Gri[y * duz.Genislik + x] > 150, $"({x},{y}) koyu kaldı");
        }
    }

    [Fact]
    public void Taranmis_sayfaya_dokunulmaz()
    {
        // Sayfa görüntünün tamamını kaplıyor, ışık düzgün
        const int W = 600, H = 850;
        var gri = new byte[W * H];
        for (var i = 0; i < gri.Length; i++) gri[i] = (byte)((i / W) % 100 < 2 ? 30 : 250);
        var tarama = new OcrSayfasi { Genislik = W, Yukseklik = H, Gri = gri };

        Assert.Same(tarama, SayfaDuzeltici.Duzelt(tarama));
    }

    [Fact]
    public void Golgeli_kagit_beyazlatilir_yazi_koyu_kalir()
    {
        // Soldan sağa kararan kâğıt (240 → 120), arada koyu "yazı" satırları (kâğıdın %35'i)
        const int W = 800, H = 1000;
        var gri = new byte[W * H];
        for (var y = 0; y < H; y++)
            for (var x = 0; x < W; x++)
            {
                var kagit = 240 - 120.0 * x / W;
                gri[y * W + x] = (byte)(y % 50 < 3 ? kagit * 0.35 : kagit);
            }
        var esit = SayfaDuzeltici.IsigiEsitle(new OcrSayfasi { Genislik = W, Yukseklik = H, Gri = gri });

        Assert.True(esit.Gri[520 * W + 700] > 225, "gölgeli kâğıt beyazlamadı");     // sağdaki koyu kâğıt (yazı satırı dışı)
        Assert.True(esit.Gri[520 * W + 50] > 225);                                    // soldaki açık kâğıt
        Assert.True(esit.Gri[501 * W + 700] < OcrReader.KoyuEsigi, "yazı silindi");   // y=500..502 yazı satırı
    }
}
