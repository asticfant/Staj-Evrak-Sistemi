using System.Runtime.InteropServices;
using Tesseract;

namespace StajEvrakSistemi.Readers;

/// <summary>
/// Tesseract OCR (NuGet: Tesseract 5.2.0). Türkçe dil dosyası: tessdata/tur.traineddata
/// (tessdata_fast, Apache-2.0; derlemede çıktı klasörüne kopyalanır).
///
/// Motor bir kez yüklenir (Singleton) ve aynı anda tek istek işler (Tesseract nesnesi thread-safe değildir).
/// </summary>
public sealed class TesseractOcrMotoru : IOcrMotoru, IDisposable
{
    private readonly object _kilit = new();
    private readonly ILogger<TesseractOcrMotoru> _log;
    private TesseractEngine? _motor;

    public TesseractOcrMotoru(ILogger<TesseractOcrMotoru> log)
    {
        _log = log;
    }

    public OcrSayfasi Hazirla(byte[] goruntu)
    {
        lock (_kilit)
        {
            using var ham = Pix.LoadFromMemory(goruntu);
            // 8 bit griye çevir (renkli tarama / paletli PNG), sonra hafif eğikliği düzelt
            using var gri = ham.Depth == 32 ? ham.ConvertRGBToGray() : ham.ConvertTo8(0);

            // Tesseract ~300 dpi'de en iyi sonucu verir. A4 300 dpi ≈ 2480 piksel genişlik;
            // daha küçük taramalar büyütülür (200 dpi'de "29" → "23" gibi hatalar azalır).
            var oran = gri.Width < 2200 ? 2480f / gri.Width : 1f;
            using var buyuk = oran > 1f ? gri.Scale(oran, oran) : gri.Clone();
            using var duz = buyuk.Deskew();

            return new OcrSayfasi
            {
                Genislik = duz.Width,
                Yukseklik = duz.Height,
                Gri = PikselleriOku(duz)
            };
        }
    }

    public List<OcrKelime> KelimeleriBul(int genislik, int yukseklik, byte[] gri)
    {
        lock (_kilit)
        {
            _motor ??= new TesseractEngine(Path.Combine(AppContext.BaseDirectory, "tessdata"), "tur", EngineMode.Default);

            using var pix = PikselleriYaz(genislik, yukseklik, gri);
            using var sonuc = _motor.Process(pix, PageSegMode.SparseText);
            using var it = sonuc.GetIterator();

            var kelimeler = new List<OcrKelime>();
            it.Begin();
            do
            {
                if (!it.TryGetBoundingBox(PageIteratorLevel.Word, out var kutu))
                {
                    continue;
                }

                var metin = it.GetText(PageIteratorLevel.Word)?.Trim();
                if (!string.IsNullOrEmpty(metin))
                {
                    kelimeler.Add(new OcrKelime(metin, kutu.X1, kutu.Y1, kutu.X2, kutu.Y2,
                        it.GetConfidence(PageIteratorLevel.Word)));
                }
            }
            while (it.Next(PageIteratorLevel.Word));

            _log.LogInformation("OCR: {Kelime} kelime, ortalama güven %{Guven:0}", kelimeler.Count,
                kelimeler.Count == 0 ? 0 : kelimeler.Average(k => k.Guven));
            return kelimeler;
        }
    }

    /// <summary>
    /// Leptonica 8 bit pikselleri 32 bitlik kelimelerde saklar; her kelimede 4 piksel vardır ve
    /// ilk piksel en anlamlı bayttadır.
    /// </summary>
    private static byte[] PikselleriOku(Pix pix)
    {
        var veri = pix.GetData();
        int w = pix.Width, h = pix.Height, wpl = veri.WordsPerLine;
        var gri = new byte[w * h];
        var satir = new int[wpl];

        for (var y = 0; y < h; y++)
        {
            Marshal.Copy(veri.Data + y * wpl * 4, satir, 0, wpl);
            for (var x = 0; x < w; x++)
            {
                gri[y * w + x] = (byte)((satir[x >> 2] >> (8 * (3 - (x & 3)))) & 0xFF);
            }
        }
        return gri;
    }

    /// <summary>Gri bayt dizisinden 8 bit Pix oluşturur (PikselleriOku'nun tersi).</summary>
    private static Pix PikselleriYaz(int w, int h, byte[] gri)
    {
        var pix = Pix.Create(w, h, 8);
        var veri = pix.GetData();
        var wpl = veri.WordsPerLine;
        var satir = new int[wpl];

        for (var y = 0; y < h; y++)
        {
            Array.Clear(satir);
            for (var x = 0; x < w; x++)
            {
                satir[x >> 2] |= gri[y * w + x] << (8 * (3 - (x & 3)));
            }
            Marshal.Copy(satir, 0, veri.Data + y * wpl * 4, wpl);
        }
        return pix;
    }

    public void Dispose() => _motor?.Dispose();
}
