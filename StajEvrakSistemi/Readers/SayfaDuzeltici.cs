namespace StajEvrakSistemi.Readers;

/// <summary>
/// Telefonla çekilmiş belge fotoğrafını OCR'dan önce taramaya benzetir:
///   1) Sayfayı bul ve perspektifi düzelt: kâğıt masadan açıktır. Küçültülmüş görüntüde en büyük açık bölge
///      (kâğıt) bulunur, dört köşesi alınır ve sayfa dikdörtgene "düzleştirilir" (perspektif dönüşümü / homografi).
///   2) Işığı eşitle: fotoğrafta sayfanın bir köşesi karanlık, bir yeri gölgeli olabilir. Her bölgenin kâğıt rengi
///      (arka plan) tahmin edilir ve piksel ona bölünür; kâğıt her yerde beyaz, yazı koyu olur.
/// Tarayıcıdan gelen belgede sayfa zaten görüntüyü kaplar ve ışık düzgündür; bu durumda görüntü neredeyse değişmez.
/// </summary>
public static class SayfaDuzeltici
{
    public static OcrSayfasi Duzelt(OcrSayfasi s)
    {
        if (s.Genislik < 200 || s.Yukseklik < 200) return s;
        var duz = PerspektifiDuzelt(s);
        var esit = IsigiEsitle(duz);

        // Fotoğrafsa (sayfa bulundu ya da ışık düzensizdi) ince tablo çizgileri bulanıklaşıp açık griye döner;
        // koyuluk eğrisiyle (gama 3) belirginleştir. Taramada iki adım da bir şey yapmaz, görüntü aynen kalır.
        return ReferenceEquals(duz, s) && ReferenceEquals(esit, duz) ? s : Koyulastir(esit);
    }

    private const double Gama = 3;

    /// <summary>v' = 255·(v/255)³: kâğıt beyaz kalır (250 → 240), açık gri çizgiler koyulaşır (200 → 123).</summary>
    public static OcrSayfasi Koyulastir(OcrSayfasi s)
    {
        var tablo = new byte[256];
        for (var i = 0; i < 256; i++) tablo[i] = (byte)Math.Round(255 * Math.Pow(i / 255.0, Gama));
        var yeni = new byte[s.Gri.Length];
        for (var i = 0; i < yeni.Length; i++) yeni[i] = tablo[s.Gri[i]];
        return new OcrSayfasi { Genislik = s.Genislik, Yukseklik = s.Yukseklik, Gri = yeni };
    }

    // ------------------------------------------------------------------
    //  1) Sayfa bulma ve perspektif düzeltme
    // ------------------------------------------------------------------

    public static OcrSayfasi PerspektifiDuzelt(OcrSayfasi s)
    {
        // Hız için uzun kenarı ~1000 piksele küçült (alan ortalaması)
        var oran = Math.Max(1, Math.Max(s.Genislik, s.Yukseklik) / 1000);
        int kw = s.Genislik / oran, kh = s.Yukseklik / oran;
        var kucuk = new byte[kw * kh];
        for (var y = 0; y < kh; y++)
            for (var x = 0; x < kw; x++)
            {
                var top = 0;
                for (var dy = 0; dy < oran; dy++)
                {
                    var satir = (y * oran + dy) * s.Genislik + x * oran;
                    for (var dx = 0; dx < oran; dx++) top += s.Gri[satir + dx];
                }
                kucuk[y * kw + x] = (byte)(top / (oran * oran));
            }

        // Kâğıt = Otsu eşiğinin üstündeki (açık) en büyük bağlı bölge
        var esik = Otsu(kucuk);
        var etiket = new int[kucuk.Length];
        var enBuyuk = 0; var enBuyukEtiket = 0; var sayac = 0;
        var kuyruk = new Queue<int>();
        for (var i = 0; i < kucuk.Length; i++)
        {
            if (kucuk[i] <= esik || etiket[i] != 0) continue;
            sayac++;
            var alan = 0;
            etiket[i] = sayac; kuyruk.Enqueue(i);
            while (kuyruk.Count > 0)
            {
                var p = kuyruk.Dequeue(); alan++;
                int px = p % kw, py = p / kw;
                void Ekle(int q) { if (kucuk[q] > esik && etiket[q] == 0) { etiket[q] = sayac; kuyruk.Enqueue(q); } }
                if (px > 0) Ekle(p - 1);
                if (px < kw - 1) Ekle(p + 1);
                if (py > 0) Ekle(p - kw);
                if (py < kh - 1) Ekle(p + kw);
            }
            if (alan > enBuyuk) { enBuyuk = alan; enBuyukEtiket = sayac; }
        }

        var oranAlan = enBuyuk / (double)kucuk.Length;
        if (oranAlan < 0.2) return s; // kâğıt bulunamadı: dokunma

        // Dört köşe: sol üst = min(x+y), sağ alt = max(x+y), sağ üst = max(x-y), sol alt = min(x-y)
        (double X, double Y) su = default, sa = default, au = default, aa = default;
        double minT = double.MaxValue, maxT = double.MinValue, minF = double.MaxValue, maxF = double.MinValue;
        int minX = kw, maxX = 0, minY = kh, maxY = 0;
        for (var i = 0; i < etiket.Length; i++)
        {
            if (etiket[i] != enBuyukEtiket) continue;
            int x = i % kw, y = i / kw;
            minX = Math.Min(minX, x); maxX = Math.Max(maxX, x); minY = Math.Min(minY, y); maxY = Math.Max(maxY, y);
            double t = x + y, f = x - y;
            if (t < minT) { minT = t; su = (x, y); }
            if (t > maxT) { maxT = t; aa = (x, y); }
            if (f > maxF) { maxF = f; sa = (x, y); }
            if (f < minF) { minF = f; au = (x, y); }
        }

        // Sayfa görüntünün tamamını kaplıyorsa (tarayıcı) ya da kenarlara değiyorsa perspektif uygulanmaz
        var kenaraDegiyor = minX <= 1 && minY <= 1 && maxX >= kw - 2 && maxY >= kh - 2;
        if (kenaraDegiyor || oranAlan > 0.93) return s;

        // Kaba köşeleri kenarlara doğru oturtulmuş çizgilerle iyileştir (gölgede kalan köşe içeri kaçmasın)
        var kaba = new[] { su, sa, aa, au };
        var iyi = KoseleriIyilestir(kaba, etiket, enBuyukEtiket, kw, kh) ?? kaba;

        // Küçük ölçekten gerçek boyuta; masadan ince bir şerit kalmasın diye köşeleri merkeze %0,8 yaklaştır
        var kose = iyi.Select(k => ((k.X + 0.5) * oran, (k.Y + 0.5) * oran)).ToArray();
        double mx = kose.Average(k => k.Item1), my = kose.Average(k => k.Item2);
        kose = kose.Select(k => (k.Item1 + (mx - k.Item1) * 0.008, k.Item2 + (my - k.Item2) * 0.008)).ToArray();

        double Uzaklik((double, double) a, (double, double) b) => Math.Sqrt(Math.Pow(a.Item1 - b.Item1, 2) + Math.Pow(a.Item2 - b.Item2, 2));
        var w = (int)Math.Round((Uzaklik(kose[0], kose[1]) + Uzaklik(kose[3], kose[2])) / 2);
        var h = (int)Math.Round((Uzaklik(kose[0], kose[3]) + Uzaklik(kose[1], kose[2])) / 2);
        if (w < 200 || h < 200 || h < w * 0.9) return s; // dörtgen sayfa gibi değil (dikey A4 beklenir)

        // Hedef dikdörtgen (0,0)-(w,h) → kaynak dörtgen eşlemesi (ters eşleme: her hedef piksel için kaynak nokta)
        var H = Homografi(
            new[] { (0.0, 0.0), (w, 0.0), ((double)w, (double)h), (0.0, h) },
            kose);
        if (H is null) return s;

        var yeni = new byte[w * h];
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var z = H[6] * x + H[7] * y + 1;
                var kx = (H[0] * x + H[1] * y + H[2]) / z;
                var ky = (H[3] * x + H[4] * y + H[5]) / z;
                yeni[y * w + x] = Bilinear(s, kx, ky);
            }
        }
        return new OcrSayfasi { Genislik = w, Yukseklik = h, Gri = yeni };
    }

    /// <summary>
    /// Kâğıt bölgesinin kenar piksellerini dört kenara ayırır (kaba dörtgenin kenarına yakın, köşelere uzak olanlar),
    /// her kenara en küçük kareler doğrusu oturtur (sapan noktalar bir kez atılır) ve komşu doğruların kesişimini köşe alır.
    /// Bir köşe gölgede kalıp bölgeden kopsa bile o köşeye giden iki kenarın düz kalan kısımları gerçek köşeyi verir.
    /// </summary>
    private static (double X, double Y)[]? KoseleriIyilestir((double X, double Y)[] kaba, int[] etiket, int sayfa, int kw, int kh)
    {
        bool Sayfa(int x, int y) => x >= 0 && y >= 0 && x < kw && y < kh && etiket[y * kw + x] == sayfa;

        // Sadece DIŞ sınır: her sütunda en üst / en alt, her satırda en sol / en sağ sayfa pikseli.
        // (Sayfa içindeki koyu tablo çizgileri ve yazıların kenarları sayılmaz.)
        var ust = new List<(double X, double Y)>(); var alt = new List<(double X, double Y)>();
        var sol = new List<(double X, double Y)>(); var sag = new List<(double X, double Y)>();
        for (var x = 0; x < kw; x++)
        {
            var y0 = 0; while (y0 < kh && !Sayfa(x, y0)) y0++;
            if (y0 == kh) continue;
            var y1 = kh - 1; while (y1 > y0 && !Sayfa(x, y1)) y1--;
            ust.Add((x, y0)); alt.Add((x, y1));
        }
        for (var y = 0; y < kh; y++)
        {
            var x0 = 0; while (x0 < kw && !Sayfa(x0, y)) x0++;
            if (x0 == kw) continue;
            var x1 = kw - 1; while (x1 > x0 && !Sayfa(x1, y)) x1--;
            sol.Add((x0, y)); sag.Add((x1, y));
        }
        var kenarlar = new[] { ust, sag, alt, sol }; // kenar k: köşe k → köşe k+1 (üst, sağ, alt, sol)

        var tol = Math.Max(kw, kh) * 0.04;
        var dogrular = new (double A, double B, double C)[4]; // A·x + B·y + C = 0 (A²+B²=1)
        for (var k = 0; k < 4; k++)
        {
            var p = kaba[k]; var q = kaba[(k + 1) % 4];
            double dx = q.X - p.X, dy = q.Y - p.Y, uz = Math.Sqrt(dx * dx + dy * dy);
            if (uz < 10) return null;
            double nx = -dy / uz, ny = dx / uz;

            var secilen = kenarlar[k].Where(n =>
            {
                var t = ((n.X - p.X) * dx + (n.Y - p.Y) * dy) / (uz * uz);
                var d = Math.Abs((n.X - p.X) * nx + (n.Y - p.Y) * ny);
                return t > 0.12 && t < 0.88 && d < tol;
            }).ToList();
            if (secilen.Count < 20) return null;

            var dogru = DogruOtur(secilen);
            // Sapanları at (gölge sınırı gibi kenar olmayan noktalar), bir kez daha oturt
            var sapmalar = secilen.Select(n => Math.Abs(dogru.A * n.X + dogru.B * n.Y + dogru.C)).OrderBy(v => v).ToList();
            var sinir = Math.Max(1.5, 2.5 * sapmalar[sapmalar.Count / 2]);
            var temiz = secilen.Where(n => Math.Abs(dogru.A * n.X + dogru.B * n.Y + dogru.C) <= sinir).ToList();
            dogrular[k] = temiz.Count >= 20 ? DogruOtur(temiz) : dogru;
        }

        // Köşe k = (k-1). kenar ile k. kenarın kesişimi (kenar k: köşe k → köşe k+1)
        var yeni = new (double X, double Y)[4];
        for (var k = 0; k < 4; k++)
        {
            var a = dogrular[(k + 3) % 4]; var b = dogrular[k];
            var det = a.A * b.B - b.A * a.B;
            if (Math.Abs(det) < 1e-6) return null;
            yeni[k] = ((a.B * b.C - b.B * a.C) / det, (b.A * a.C - a.A * b.C) / det);
            // Kesişim makul değilse (kaba köşeden çok uzak ya da görüntü dışında) iyileştirme kullanılmaz
            if (Math.Abs(yeni[k].X - kaba[k].X) > kw * 0.15 || Math.Abs(yeni[k].Y - kaba[k].Y) > kh * 0.15 ||
                yeni[k].X < -2 || yeni[k].Y < -2 || yeni[k].X > kw + 1 || yeni[k].Y > kh + 1)
                return null;
        }
        return yeni;
    }

    /// <summary>Noktalara dik uzaklıkların kareleri toplamını en küçük yapan doğru (temel bileşen yönü).</summary>
    private static (double A, double B, double C) DogruOtur(List<(double X, double Y)> n)
    {
        double mx = n.Average(p => p.X), my = n.Average(p => p.Y);
        double sxx = 0, syy = 0, sxy = 0;
        foreach (var p in n) { var dx = p.X - mx; var dy = p.Y - my; sxx += dx * dx; syy += dy * dy; sxy += dx * dy; }
        var aci = 0.5 * Math.Atan2(2 * sxy, sxx - syy); // doğrunun yönü
        double A = -Math.Sin(aci), B = Math.Cos(aci);
        return (A, B, -(A * mx + B * my));
    }

    /// <summary>4 nokta eşleşmesinden 3x3 perspektif matrisi (h33 = 1); 8x8 doğrusal sistem Gauss eleme ile.</summary>
    private static double[]? Homografi((double X, double Y)[] kaynak, (double X, double Y)[] hedef)
    {
        var A = new double[8, 9];
        for (var i = 0; i < 4; i++)
        {
            var (x, y) = kaynak[i];
            var (u, v) = hedef[i];
            var r = 2 * i;
            A[r, 0] = x; A[r, 1] = y; A[r, 2] = 1; A[r, 6] = -u * x; A[r, 7] = -u * y; A[r, 8] = u;
            A[r + 1, 3] = x; A[r + 1, 4] = y; A[r + 1, 5] = 1; A[r + 1, 6] = -v * x; A[r + 1, 7] = -v * y; A[r + 1, 8] = v;
        }
        for (var c = 0; c < 8; c++)
        {
            var pivot = c;
            for (var r = c + 1; r < 8; r++) if (Math.Abs(A[r, c]) > Math.Abs(A[pivot, c])) pivot = r;
            if (Math.Abs(A[pivot, c]) < 1e-12) return null;
            if (pivot != c) for (var k = 0; k < 9; k++) (A[c, k], A[pivot, k]) = (A[pivot, k], A[c, k]);
            for (var r = 0; r < 8; r++)
            {
                if (r == c) continue;
                var f = A[r, c] / A[c, c];
                for (var k = c; k < 9; k++) A[r, k] -= f * A[c, k];
            }
        }
        var h = new double[8];
        for (var i = 0; i < 8; i++) h[i] = A[i, 8] / A[i, i];
        return h;
    }

    private static byte Bilinear(OcrSayfasi s, double x, double y)
    {
        if (x < 0 || y < 0 || x > s.Genislik - 1 || y > s.Yukseklik - 1) return 255;
        int x0 = (int)x, y0 = (int)y;
        int x1 = Math.Min(x0 + 1, s.Genislik - 1), y1 = Math.Min(y0 + 1, s.Yukseklik - 1);
        double fx = x - x0, fy = y - y0;
        var g = s.Gri; var w = s.Genislik;
        var ust = g[y0 * w + x0] * (1 - fx) + g[y0 * w + x1] * fx;
        var alt = g[y1 * w + x0] * (1 - fx) + g[y1 * w + x1] * fx;
        return (byte)Math.Round(ust * (1 - fy) + alt * fy);
    }

    private static int Otsu(byte[] g)
    {
        var hist = new int[256];
        foreach (var b in g) hist[b]++;
        double toplam = g.Length, toplamDeger = 0;
        for (var i = 0; i < 256; i++) toplamDeger += i * hist[i];
        double arkaToplam = 0, arkaAgirlik = 0, enIyi = -1; var esik = 128;
        for (var t = 0; t < 256; t++)
        {
            arkaAgirlik += hist[t];
            if (arkaAgirlik == 0) continue;
            var onAgirlik = toplam - arkaAgirlik;
            if (onAgirlik == 0) break;
            arkaToplam += t * hist[t];
            double ortArka = arkaToplam / arkaAgirlik, ortOn = (toplamDeger - arkaToplam) / onAgirlik;
            var varyans = arkaAgirlik * onAgirlik * (ortArka - ortOn) * (ortArka - ortOn);
            if (varyans > enIyi) { enIyi = varyans; esik = t; }
        }
        return esik;
    }

    // ------------------------------------------------------------------
    //  2) Işık eşitleme
    // ------------------------------------------------------------------

    /// <summary>
    /// Sayfa ~40x40 bloğa bölünür; her bloğun en açık tonları (yazı değil kâğıt) o bölgenin kâğıt rengidir.
    /// Bloklar yumuşatılıp tüm sayfaya yayılır, piksel bu renge bölünür: gölgeli bölgedeki kâğıt da beyaz olur.
    /// </summary>
    public static OcrSayfasi IsigiEsitle(OcrSayfasi s)
    {
        int w = s.Genislik, h = s.Yukseklik;
        var blok = Math.Max(16, Math.Min(w, h) / 40);
        int bw = (w + blok - 1) / blok, bh = (h + blok - 1) / blok;
        var arka = new double[bw * bh];

        for (var by = 0; by < bh; by++)
            for (var bx = 0; bx < bw; bx++)
            {
                // Bloğun %95'lik açıklık değeri (tek tük gürültü pikseline takılmamak için en açık %5 atlanır)
                var hist = new int[256]; var n = 0;
                for (var y = by * blok; y < Math.Min(h, (by + 1) * blok); y += 2)
                    for (var x = bx * blok; x < Math.Min(w, (bx + 1) * blok); x += 2) { hist[s.Gri[y * w + x]]++; n++; }
                int kalan = n / 20, d = 255;
                while (d > 0 && kalan - hist[d] > 0) { kalan -= hist[d]; d--; }
                arka[by * bw + bx] = d;
            }

        // Tamamen koyu bloklar (büyük logo / kaşe) komşularının değerini alır; sonra 3x3 yumuşatma
        var yumusak = new double[arka.Length];
        for (var by = 0; by < bh; by++)
            for (var bx = 0; bx < bw; bx++)
            {
                double top = 0; var n = 0;
                for (var dy = -1; dy <= 1; dy++)
                    for (var dx = -1; dx <= 1; dx++)
                    {
                        int x = bx + dx, y = by + dy;
                        if (x < 0 || y < 0 || x >= bw || y >= bh) continue;
                        top += arka[y * bw + x]; n++;
                    }
                yumusak[by * bw + bx] = Math.Max(arka[by * bw + bx], top / n);
            }

        // Işık zaten düzgünse (kâğıt her yerde ~beyaz) dokunma
        if (yumusak.Min() > 225) return s;

        var yeni = new byte[w * h];
        for (var y = 0; y < h; y++)
        {
            var fy = Math.Clamp((y + 0.5) / blok - 0.5, 0, bh - 1);
            int y0 = (int)fy, y1 = Math.Min(y0 + 1, bh - 1); var ty = fy - y0;
            for (var x = 0; x < w; x++)
            {
                var fx = Math.Clamp((x + 0.5) / blok - 0.5, 0, bw - 1);
                int x0 = (int)fx, x1 = Math.Min(x0 + 1, bw - 1); var tx = fx - x0;
                var a = (yumusak[y0 * bw + x0] * (1 - tx) + yumusak[y0 * bw + x1] * tx) * (1 - ty)
                      + (yumusak[y1 * bw + x0] * (1 - tx) + yumusak[y1 * bw + x1] * tx) * ty;
                var deger = s.Gri[y * w + x] * 255.0 / Math.Max(a, 40);
                yeni[y * w + x] = (byte)Math.Clamp(deger, 0, 255);
            }
        }
        return new OcrSayfasi { Genislik = w, Yukseklik = h, Gri = yeni };
    }
}
