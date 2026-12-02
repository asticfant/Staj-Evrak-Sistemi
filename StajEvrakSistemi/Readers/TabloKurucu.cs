using System.Text;

namespace StajEvrakSistemi.Readers;

/// <summary>Bir çizgi parçası (tablo kenarlığı). Koordinatlar: x sağa, y YUKARI doğru artar (PDF düzeni).</summary>
public record Cizgi(double X1, double Y1, double X2, double Y2);

/// <summary>Konumu bilinen kelime (PDF'ten ya da OCR'dan). y yukarı doğru artar.</summary>
public record KonumluKelime(string Metin, double Sol, double Alt, double Sag, double Ust)
{
    public double Genislik => Sag - Sol;
    public double Yukseklik => Ust - Alt;
    public double OrtaX => (Sol + Sag) / 2;
    public double OrtaY => (Alt + Ust) / 2;
}

/// <summary>Sayfadaki bir hücrenin dikdörtgeni ve içeriği.</summary>
public class HucreAlani
{
    public double Sol { get; init; }
    public double Sag { get; init; }
    public double Alt { get; init; }
    public double Ust { get; init; }
    public FormHucresi Icerik { get; } = new();
    public List<KonumluKelime> Kelimeler { get; } = new();

    public bool IcindeMi(double x, double y) => x >= Sol && x <= Sag && y >= Alt && y <= Ust;
}

/// <summary>Çizgi toleransları. PDF'te birim "punto", OCR'da "piksel" olduğu için ölçeklenir.</summary>
public record TabloOlculeri(double CizgiToleransi, double BirlestirmeToleransi, double EnKisaCizgi, double KirilmaPayi)
{
    /// <summary>PDF (1 birim = 1 punto).</summary>
    public static TabloOlculeri Pdf => new(1.5, 2.0, 4.0, 16.0);

    /// <summary>Taranmış görüntü: bir puntonun kaç piksel olduğuna göre (A4 genişliği 595 punto).</summary>
    public static TabloOlculeri Goruntu(double pikselPerPunto) =>
        new(1.5 * pikselPerPunto, 3.0 * pikselPerPunto, 4.0 * pikselPerPunto, 16.0 * pikselPerPunto);
}

/// <summary>
/// PDF ve OCR okuyucularının ortak adımı: çizgilerden tablo hücrelerini kurar, kelimeleri hücrelere dağıtır.
///   1) Art arda gelen iki yatay çizgi arası bir satır bandıdır.
///   2) O bandı boydan boya kesen dikey çizgiler hücre sınırlarıdır; dikey çizgi yoksa band tablo dışıdır.
///   3) Her kelime, orta noktası hangi hücredeyse oraya yazılır.
/// </summary>
public static class TabloKurucu
{
    public static List<HucreAlani> Kur(IEnumerable<Cizgi> parcalar, FormIcerigi icerik, TabloOlculeri o)
    {
        var liste = parcalar.ToList();
        var yataylar = liste
            .Where(c => Math.Abs(c.Y1 - c.Y2) <= o.CizgiToleransi && Math.Abs(c.X1 - c.X2) >= o.EnKisaCizgi)
            .ToList();
        var dikeyler = liste
            .Where(c => Math.Abs(c.X1 - c.X2) <= o.CizgiToleransi && Math.Abs(c.Y1 - c.Y2) >= o.EnKisaCizgi)
            .ToList();

        // Yatay çizgilerin y değerleri, yukarıdan aşağıya
        var satirSinirlari = Kumele(yataylar.Select(c => (c.Y1 + c.Y2) / 2), o.BirlestirmeToleransi)
            .OrderByDescending(y => y).ToList();

        var hucreler = new List<HucreAlani>();
        FormTablosu? tablo = null;

        for (var i = 0; i < satirSinirlari.Count - 1; i++)
        {
            var ust = satirSinirlari[i];
            var alt = satirSinirlari[i + 1];
            // Hücre kenarı, satırı boydan boya keser. Daha kısa dikey çizgiler (harf gövdeleri,
            // kaşe çerçevesi) satırı bölmesin diye iki uca da yakın olması istenir.
            var pay = Math.Min(2 * o.BirlestirmeToleransi, (ust - alt) * 0.2);

            var sutunSinirlari = Kumele(dikeyler
                    .Where(d => Math.Min(d.Y1, d.Y2) <= alt + pay && Math.Max(d.Y1, d.Y2) >= ust - pay)
                    .Select(d => (d.X1 + d.X2) / 2), o.BirlestirmeToleransi)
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
                var h = new HucreAlani { Sol = sutunSinirlari[j], Sag = sutunSinirlari[j + 1], Alt = alt, Ust = ust };
                hucreler.Add(h);
                satir.Add(h.Icerik);
            }
            tablo.Satirlar.Add(satir);
        }

        return hucreler;
    }

    /// <summary>Kelimeleri orta noktalarına göre hücrelere yerleştirir ve hücre metinlerini oluşturur.</summary>
    public static void KelimeleriYerlestir(List<HucreAlani> hucreler, IEnumerable<KonumluKelime> kelimeler, TabloOlculeri o)
    {
        foreach (var k in kelimeler)
        {
            hucreler.FirstOrDefault(h => h.IcindeMi(k.OrtaX, k.OrtaY))?.Kelimeler.Add(k);
        }

        foreach (var h in hucreler)
        {
            h.Icerik.Metin = KelimeleriBirlestir(h.Kelimeler, h.Sag - h.Sol, o.KirilmaPayi);
        }
    }

    /// <summary>
    /// Hücredeki kelimeleri satır satır (yukarıdan aşağı, soldan sağa) birleştirir.
    /// Hücreye sığmayan tek bir kelime (uzun e-posta, "Karamürsel/Kocaeli") harfin ortasından
    /// alt satıra kırılır. Bir satırda tek kelime varsa ve bu kelime hücreyi neredeyse dolduruyorsa
    /// alt satırla boşluksuz birleştirilir.
    /// </summary>
    public static string KelimeleriBirlestir(List<KonumluKelime> kelimeler, double hucreGenisligi, double kirilmaPayi)
    {
        var satirlar = new List<List<KonumluKelime>>();
        foreach (var k in kelimeler.OrderByDescending(k => k.OrtaY))
        {
            var satir = satirlar.FirstOrDefault(s => Math.Abs(s[0].OrtaY - k.OrtaY) <= Math.Max(k.Yukseklik, s[0].Yukseklik) / 2);
            if (satir == null)
            {
                satirlar.Add(new List<KonumluKelime> { k });
            }
            else
            {
                satir.Add(k);
            }
        }

        var sonuc = new StringBuilder();
        List<KonumluKelime>? onceki = null;
        foreach (var satir in satirlar)
        {
            var sirali = satir.OrderBy(k => k.Sol).ToList();
            if (onceki != null)
            {
                var kirilmis = onceki.Count == 1 && onceki[0].Genislik >= hucreGenisligi - kirilmaPayi;
                if (!kirilmis)
                {
                    sonuc.Append(' ');
                }
            }
            sonuc.Append(string.Join(" ", sirali.Select(k => k.Metin)));
            onceki = sirali;
        }
        return sonuc.ToString();
    }

    /// <summary>Birbirine çok yakın koordinatları tek değere indirir (çift çizilmiş / kalın kenarlıklar).</summary>
    public static List<double> Kumele(IEnumerable<double> degerler, double tolerans)
    {
        var sonuc = new List<double>();
        var grup = new List<double>();
        foreach (var d in degerler.OrderBy(v => v))
        {
            if (grup.Count > 0 && d - grup[^1] > tolerans)
            {
                sonuc.Add(grup.Average());
                grup.Clear();
            }
            grup.Add(d);
        }
        if (grup.Count > 0)
        {
            sonuc.Add(grup.Average());
        }
        return sonuc;
    }
}
