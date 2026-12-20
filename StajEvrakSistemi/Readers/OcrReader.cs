using System.Text.RegularExpressions;

namespace StajEvrakSistemi.Readers;

/// <summary>OCR motorunun bulduğu bir kelime. Piksel koordinatları, y AŞAĞI doğru artar (resim düzeni).</summary>
public record OcrKelime(string Metin, int Sol, int Ust, int Sag, int Alt, float Guven);

/// <summary>Gri tonlu sayfa görüntüsü (çizgi ve mürekkep aramak için) ve OCR'ın bulduğu kelimeler.</summary>
public class OcrSayfasi
{
    public int Genislik { get; init; }
    public int Yukseklik { get; init; }

    /// <summary>Satır satır gri değerler (0 = siyah, 255 = beyaz). Uzunluk = Genislik * Yukseklik.</summary>
    public byte[] Gri { get; init; } = Array.Empty<byte>();

    public List<OcrKelime> Kelimeler { get; set; } = new();

    public bool KoyuMu(int x, int y) => Gri[y * Genislik + x] < OcrReader.KoyuEsigi;
}

/// <summary>OCR motoru soyutlaması. Uygulamada Tesseract kullanılır; testlerde başka bir motor verilebilir.</summary>
public interface IOcrMotoru
{
    /// <summary>Resmi açar, griye çevirir, eğikliğini düzeltir. (Kelimeler henüz boş.)</summary>
    OcrSayfasi Hazirla(byte[] goruntu);

    /// <summary>Verilen gri görüntüdeki kelimeleri ve konumlarını bulur.</summary>
    List<OcrKelime> KelimeleriBul(int genislik, int yukseklik, byte[] gri);
}

/// <summary>
/// Taranmış Ek-16 (JPEG / PNG ya da taranmış PDF içindeki resim) okuyucu.
///   1) OCR motoru resimdeki kelimeleri ve konumlarını bulur.
///   2) Resimdeki uzun koyu piksel dizileri tablo çizgileri olarak bulunur (PDF'teki çizgilerin karşılığı).
///   3) TabloKurucu, PDF okuyucusundaki gibi hücreleri kurar ve kelimeleri dağıtır.
///   4) Taranmış belgeye özgü kontroller:
///      - imza / kaşe: hücrede kelime dışında mürekkep var mı?
///      - sağlık statüsü kutucukları: hangi kutunun içinde daha çok mürekkep var?
///      - OCR'ın sık yaptığı hatalar düzeltilir ("@" → "(D", "+90" → "490" gibi).
/// </summary>
public class OcrReader : Ek16FormOkuyucu
{
    public const byte KoyuEsigi = 140;

    private readonly IOcrMotoru _motor;
    private readonly IElYazisiOkuyucu? _elYazisi;

    public OcrReader(IOcrMotoru motor, IElYazisiOkuyucu? elYazisi = null)
    {
        _motor = motor;
        _elYazisi = elYazisi;
    }

    protected override FormIcerigi TablolariOku(string dosyaYolu) => GoruntudenOku(File.ReadAllBytes(dosyaYolu));

    public FormIcerigi GoruntudenOku(byte[] goruntu)
    {
        var icerik = TablolariKur(goruntu);

        // El yazısı: Tesseract basılı metni okur, el yazısını okuyamaz. Görme modeli açıksa metin alanlarını o okur
        // (tablo, imza / kaşe ve onay kutuları yine yukarıdaki piksel analizinden gelir).
        if (_elYazisi is { EtkinMi: true })
        {
            foreach (var (alan, deger) in _elYazisi.Oku(goruntu))
            {
                icerik.ElYazisiAlanlari[alan] = deger;
            }
        }
        return icerik;
    }

    private FormIcerigi TablolariKur(byte[] goruntu)
    {
        var icerik = new FormIcerigi { OcrIle = true };
        var sayfa = _motor.Hazirla(goruntu);
        if (sayfa.Genislik == 0)
        {
            return icerik;
        }

        // Telefon fotoğrafı: masadaki kâğıdı bul, perspektifi düzelt, gölge / ışık farkını eşitle.
        sayfa = SayfaDuzeltici.Duzelt(sayfa);

        // Eğik taranmış sayfada tablo çizgileri tek satıra düşmez; önce düzelt.
        sayfa = EgiklikDuzelt(sayfa);

        // A4 genişliği 595 puntodur; çizgi toleransları buna göre piksele çevrilir.
        var pikselPerPunto = sayfa.Genislik / 595.0;
        var olcu = TabloOlculeri.Goruntu(pikselPerPunto);

        // 1) Tablo çizgilerini bul, 2) çizgileri silinmiş görüntüde OCR yap
        //    (kenarlık parçaları "|" ya da "İ" diye okunup kelimelere yapışmasın).
        var resimCizgileri = CizgileriBul(sayfa, pikselPerPunto);
        sayfa.Kelimeler = _motor.KelimeleriBul(sayfa.Genislik, sayfa.Yukseklik, CizgileriSil(sayfa, resimCizgileri));
        if (sayfa.Kelimeler.Count == 0)
        {
            return icerik;
        }

        // Resim koordinatı (y aşağı) → PDF koordinatı (y yukarı): y' = Yükseklik - y
        double Ters(double y) => sayfa.Yukseklik - y;

        var cizgiler = resimCizgileri.Select(c => new Cizgi(c.X1, Ters(c.Y1), c.X2, Ters(c.Y2)));
        var hucreler = TabloKurucu.Kur(cizgiler, icerik, olcu);

        var kelimeler = sayfa.Kelimeler.Select(k => new KonumluKelime(k.Metin, k.Sol, Ters(k.Alt), k.Sag, Ters(k.Ust)));
        TabloKurucu.KelimeleriYerlestir(hucreler, kelimeler, olcu);

        foreach (var h in hucreler)
        {
            OnayKutulariniOku(h, sayfa, Ters);
            h.Icerik.ResimVar = KelimeDisiMurekkepVar(h, sayfa, Ters, pikselPerPunto);
            h.Icerik.Metin = OcrMetinDuzeltici.Duzelt(h.Icerik.Metin);
        }

        return icerik;
    }

    // ------------------------------------------------------------------
    //  Çizgi bulma
    // ------------------------------------------------------------------

    /// <summary>
    /// Uzun koyu piksel dizilerini çizgi kabul eder (resim koordinatlarında döner).
    /// Yatay: sayfa genişliğinin en az %20'si (kaşe çerçevesi gibi kısa kutular sayılmaz).
    /// Dikey: en az 12 punto (harf gövdeleri daha kısadır); satırı boydan boya kesmeyenleri zaten TabloKurucu eler.
    /// Hafif eğik taramalar için komşu 3 satır/sütun birlikte değerlendirilir ve küçük boşluklar atlanır.
    /// </summary>
    public static List<Cizgi> CizgileriBul(OcrSayfasi s, double pikselPerPunto)
    {
        var sonuc = new List<Cizgi>();
        var minYatay = (int)(s.Genislik * 0.20);
        var minDikey = (int)(12 * pikselPerPunto);
        var bosluk = Math.Max(2, (int)(pikselPerPunto * 1.2));

        // Yatay
        for (var y = 1; y < s.Yukseklik - 1; y++)
        {
            int baslangic = -1, sonKoyu = -1;
            for (var x = 0; x <= s.Genislik; x++)
            {
                var koyu = x < s.Genislik && (s.KoyuMu(x, y) || s.KoyuMu(x, y - 1) || s.KoyuMu(x, y + 1));
                if (koyu)
                {
                    if (baslangic < 0) baslangic = x;
                    sonKoyu = x;
                }
                else if (baslangic >= 0 && x - sonKoyu > bosluk)
                {
                    if (sonKoyu - baslangic >= minYatay) sonuc.Add(new Cizgi(baslangic, y, sonKoyu, y));
                    baslangic = -1;
                }
            }
        }

        // Dikey
        for (var x = 1; x < s.Genislik - 1; x++)
        {
            int baslangic = -1, sonKoyu = -1;
            for (var y = 0; y <= s.Yukseklik; y++)
            {
                var koyu = y < s.Yukseklik && (s.KoyuMu(x, y) || s.KoyuMu(x - 1, y) || s.KoyuMu(x + 1, y));
                if (koyu)
                {
                    if (baslangic < 0) baslangic = y;
                    sonKoyu = y;
                }
                else if (baslangic >= 0 && y - sonKoyu > bosluk)
                {
                    if (sonKoyu - baslangic >= minDikey) sonuc.Add(new Cizgi(x, baslangic, x, sonKoyu));
                    baslangic = -1;
                }
            }
        }

        return sonuc;
    }

    /// <summary>
    /// Sayfanın eğikliğini bulur ve düzeltir (±3°). Yöntem: koyu piksellerin satırlara göre dağılımı (yatay izdüşüm)
    /// sayfa düz olduğunda en "keskin" olur — tablo çizgileri ve yazı satırları tek satırda toplanır.
    /// Her açı için izdüşümün kareler toplamı hesaplanır, en büyüğünü veren açı eğikliktir.
    /// </summary>
    public static OcrSayfasi EgiklikDuzelt(OcrSayfasi s)
    {
        const int adim = 4; // hız için 4 pikselde bir örnekle
        var koyular = new List<(int X, int Y)>();
        for (var y = 0; y < s.Yukseklik; y += adim)
            for (var x = 0; x < s.Genislik; x += adim)
                if (s.KoyuMu(x, y)) koyular.Add((x, y));
        if (koyular.Count < 100) return s;

        double Puan(double derece)
        {
            var tan = Math.Tan(derece * Math.PI / 180);
            var kova = new int[s.Yukseklik / adim + s.Genislik / adim + 2];
            var kaydir = s.Genislik / adim;
            foreach (var (x, y) in koyular)
            {
                var yy = (int)Math.Round((y - x * tan) / adim) + kaydir;
                if (yy >= 0 && yy < kova.Length) kova[yy]++;
            }
            return kova.Sum(k => (double)k * k);
        }

        var enIyi = 0.0;
        var enIyiPuan = Puan(0);
        for (var d = -3.0; d <= 3.0001; d += 0.1)
        {
            var p = Puan(d);
            if (p > enIyiPuan) { enIyiPuan = p; enIyi = d; }
        }
        if (Math.Abs(enIyi) < 0.05) return s;

        // Ters yönde döndür (en yakın komşu). Taşan yerler beyaz.
        var rad = enIyi * Math.PI / 180;
        double cos = Math.Cos(rad), sin = Math.Sin(rad);
        double cx = s.Genislik / 2.0, cy = s.Yukseklik / 2.0;
        var yeni = new byte[s.Gri.Length];
        for (var y = 0; y < s.Yukseklik; y++)
        {
            for (var x = 0; x < s.Genislik; x++)
            {
                // hedef (x,y) → kaynak: açı kadar döndürülmüş nokta
                var dx = x - cx; var dy = y - cy;
                var kx = (int)Math.Round(cx + dx * cos - dy * sin);
                var ky = (int)Math.Round(cy + dx * sin + dy * cos);
                yeni[y * s.Genislik + x] = kx >= 0 && kx < s.Genislik && ky >= 0 && ky < s.Yukseklik
                    ? s.Gri[ky * s.Genislik + kx] : (byte)255;
            }
        }
        return new OcrSayfasi { Genislik = s.Genislik, Yukseklik = s.Yukseklik, Gri = yeni };
    }

    /// <summary>Bulunan çizgilerin piksellerini beyaza boyar (komşu 1 piksel dahil).</summary>
    private static byte[] CizgileriSil(OcrSayfasi s, List<Cizgi> cizgiler)
    {
        var temiz = (byte[])s.Gri.Clone();
        foreach (var c in cizgiler)
        {
            int x0 = (int)Math.Min(c.X1, c.X2) - 1, x1 = (int)Math.Max(c.X1, c.X2) + 1;
            int y0 = (int)Math.Min(c.Y1, c.Y2) - 1, y1 = (int)Math.Max(c.Y1, c.Y2) + 1;
            for (var y = Math.Max(0, y0); y <= Math.Min(s.Yukseklik - 1, y1); y++)
                for (var x = Math.Max(0, x0); x <= Math.Min(s.Genislik - 1, x1); x++)
                    temiz[y * s.Genislik + x] = 255;
        }
        return temiz;
    }

    // ------------------------------------------------------------------
    //  İmza / kaşe ve kutucuklar
    // ------------------------------------------------------------------

    /// <summary>
    /// Hücrede, OCR'ın kelime olarak tanıdığı yerler dışında mürekkep var mı? (imza, kaşe, el yazısı)
    /// Kenarlıklara yakın şerit ve kelime kutuları sayılmaz. Ayrıca yalnızca harften büyük lekeler sayılır:
    /// telefon fotoğrafında OCR bazı basılı kelimeleri atlayabilir; atlanan harfler imza sanılmasın.
    /// İmza / kaşe ya satır yüksekliğinden uzundur ya da uzun ve seyrek bir çizgidir (paraf, zikzak).
    /// </summary>
    private static bool KelimeDisiMurekkepVar(HucreAlani h, OcrSayfasi s, Func<double, double> ters, double pikselPerPunto)
    {
        var kenar = (int)Math.Ceiling(2.5 * pikselPerPunto);
        int sol = Math.Max(0, (int)h.Sol + kenar), sag = Math.Min(s.Genislik, (int)h.Sag - kenar);
        int ust = Math.Max(0, (int)ters(h.Ust) + kenar), alt = Math.Min(s.Yukseklik, (int)ters(h.Alt) - kenar);
        if (sag <= sol || alt <= ust)
        {
            return false;
        }

        var pay = (int)pikselPerPunto;
        var kutular = h.Kelimeler
            .Select(k => (Sol: (int)k.Sol - pay, Sag: (int)k.Sag + pay, Ust: (int)ters(k.Ust) - pay, Alt: (int)ters(k.Alt) + pay))
            .ToList();

        // Harf boyu: hücredeki kelimelerin ortanca yüksekliği (kelime yoksa ~9 punto). İmzayı harf sanıp
        // okuyan OCR'ın kocaman "kelime" kutuları ölçüyü şişirmesin diye formdaki en büyük yazıyla (10 pt) sınırlanır.
        var harfBoyu = Math.Min(10 * pikselPerPunto,
            h.Kelimeler.Count > 0 ? Ortanca(h.Kelimeler.Select(k => k.Yukseklik)) : 9 * pikselPerPunto);

        int bw = sag - sol, bh = alt - ust;
        var gorulen = new bool[bw * bh];
        var kuyruk = new Queue<(int X, int Y)>();
        var parca = new List<(int X, int Y)>();
        var koyu = 0;
        for (var y = 0; y < bh; y++)
        {
            for (var x = 0; x < bw; x++)
            {
                if (gorulen[y * bw + x] || !s.KoyuMu(sol + x, ust + y)) continue;

                // Bağlı koyu bölgeyi topla
                parca.Clear();
                int pSol = x, pSag = x, pUst = y, pAlt = y;
                gorulen[y * bw + x] = true; kuyruk.Enqueue((x, y));
                while (kuyruk.Count > 0)
                {
                    var (cx, cy) = kuyruk.Dequeue();
                    parca.Add((cx, cy));
                    pSol = Math.Min(pSol, cx); pSag = Math.Max(pSag, cx); pUst = Math.Min(pUst, cy); pAlt = Math.Max(pAlt, cy);
                    for (var dy = -1; dy <= 1; dy++)
                        for (var dx = -1; dx <= 1; dx++)
                        {
                            int nx = cx + dx, ny = cy + dy;
                            if (nx < 0 || ny < 0 || nx >= bw || ny >= bh || gorulen[ny * bw + nx]) continue;
                            if (!s.KoyuMu(sol + nx, ust + ny)) continue;
                            gorulen[ny * bw + nx] = true; kuyruk.Enqueue((nx, ny));
                        }
                }

                double en = pSag - pSol + 1, boy = pAlt - pUst + 1;
                var yogunluk = parca.Count / (en * boy);
                var harftenBuyuk = boy > 1.6 * harfBoyu || (en > 4 * harfBoyu && yogunluk < 0.3);
                if (!harftenBuyuk) continue;

                foreach (var (px, py) in parca)
                {
                    int gx = sol + px, gy = ust + py;
                    if (!kutular.Any(k => gx >= k.Sol && gx <= k.Sag && gy >= k.Ust && gy <= k.Alt)) koyu++;
                }
            }
        }

        // Toz / tarama gürültüsü için küçük bir eşik: alanın %0,8'i ve en az 1 punto karelik mürekkep
        var toplam = bw * bh;
        return koyu > Math.Max(toplam * 0.008, pikselPerPunto * pikselPerPunto * 4);
    }

    private static readonly Regex KutuEtiketi = new(@"^([1-6])\s*-", RegexOptions.Compiled);

    /// <summary>
    /// Sağlık statüsü hücresindeki "1- ☐ 2- ☒ ..." kutucukları. OCR işaret karakterlerini güvenilir okuyamaz
    /// ("2-01" gibi), bu yüzden her numaranın sağındaki kare içindeki mürekkep oranına bakılır:
    /// en koyu kutu diğerlerinden belirgin biçimde koyuysa işaretli sayılır.
    /// </summary>
    private static void OnayKutulariniOku(HucreAlani h, OcrSayfasi s, Func<double, double> ters)
    {
        var etiketler = h.Kelimeler
            .Select(k => (Kelime: k, Eslesme: KutuEtiketi.Match(k.Metin)))
            .Where(e => e.Eslesme.Success)
            .GroupBy(e => e.Eslesme.Groups[1].Value)
            .Select(g => g.OrderBy(e => e.Kelime.Sol).First())
            .ToList();

        // Kutucuk hücresinde kelimelerin çoğu "n-" etiketidir. (Seçenek açıklamalarının yazdığı
        // etiket hücresi de "1-Genel ..." gibi kelimeler içerir ama orada başka kelimeler çoğunluktadır.)
        if (etiketler.Count < 4 || etiketler.Count < h.Kelimeler.Count * 0.6)
        {
            // Telefon fotoğrafında "1-" … "6-" etiketleri çoğu zaman okunamaz; kutuları şekillerinden bul
            if (h.Kelimeler.Count > 0 && h.Kelimeler.Count <= 12)
            {
                KutulariSekildenOku(h, s, ters);
            }
            return;
        }

        // OCR bir numarayı hiç okuyamadıysa ("2-☒" → "2-K" gibi) yerini komşularından tahmin et:
        // kutular alt alta, eşit aralıklıdır → y = a + b·numara doğrusu, x ve boy ortanca değer.
        var bulunan = etiketler.ToDictionary(e => int.Parse(e.Eslesme.Groups[1].Value), e => e.Kelime);
        var nolar = bulunan.Keys.OrderBy(n => n).ToList();
        double ortaX = Ortanca(bulunan.Values.Select(k => k.Sol));
        double ortaBoy = Ortanca(bulunan.Values.Select(k => k.Yukseklik));
        double b = (bulunan[nolar[^1]].OrtaY - bulunan[nolar[0]].OrtaY) / Math.Max(1, nolar[^1] - nolar[0]);
        double a = bulunan[nolar[0]].OrtaY - b * nolar[0];

        var oranlar = new List<(string No, double Oran)>();
        for (var no = 1; no <= 6; no++)
        {
            double sol, ust, alt, boy;
            if (bulunan.TryGetValue(no, out var k))
            {
                sol = k.Sol; boy = k.Yukseklik; ust = k.Ust; alt = k.Alt;
            }
            else
            {
                var orta = a + b * no; // PDF koordinatı (y yukarı)
                sol = ortaX; boy = ortaBoy; ust = orta + boy / 2; alt = orta - boy / 2;
            }
            var x0 = (int)(sol + 0.9 * boy);
            var x1 = (int)(x0 + 1.1 * boy);
            oranlar.Add((no.ToString(), MurekkepOrani(s, x0, (int)ters(ust), x1, (int)ters(alt))));
        }

        var sirali = oranlar.Select(o => o.Oran).OrderBy(o => o).ToList();
        var ortanca = sirali[sirali.Count / 2];
        var enKoyu = oranlar.MaxBy(o => o.Oran);
        var isaretli = enKoyu.Oran > ortanca * 1.25 + 0.03 ? enKoyu.No : null;

        h.Icerik.Metin = string.Join(" ", oranlar.OrderBy(o => o.No).Select(o => $"{o.No}-{(o.No == isaretli ? '☒' : '☐')}"));
    }

    /// <summary>
    /// Etiketler okunamadığında: hücredeki koyu bağlı bölgelerden kare biçimli ve kutucuk boyutunda olanlar seçilir.
    /// Tam 6 tanesi alt alta, aynı hizada ise bunlar seçenek kutularıdır (yukarıdan aşağı 1-6); içleri karşılaştırılır.
    /// Rakamlar dar (en/boy ~0,5) olduğu için kare sayılmaz; bu yüzden başka hücrede yanlışlıkla tetiklenmez.
    /// </summary>
    private static void KutulariSekildenOku(HucreAlani h, OcrSayfasi s, Func<double, double> ters)
    {
        var ppp = s.Genislik / 595.0;
        int x0 = (int)h.Sol + 3, x1 = (int)h.Sag - 3, y0 = (int)ters(h.Ust) + 3, y1 = (int)ters(h.Alt) - 3;
        x0 = Math.Clamp(x0, 0, s.Genislik - 1); x1 = Math.Clamp(x1, 0, s.Genislik);
        y0 = Math.Clamp(y0, 0, s.Yukseklik - 1); y1 = Math.Clamp(y1, 0, s.Yukseklik);
        int bw = x1 - x0, bh = y1 - y0;
        if (bw < 10 || bh < 10) return;

        var gorulen = new bool[bw * bh];
        var kareler = new List<(int Sol, int Ust, int Sag, int Alt)>();
        var kuyruk = new Queue<(int X, int Y)>();
        for (var y = 0; y < bh; y++)
            for (var x = 0; x < bw; x++)
            {
                if (gorulen[y * bw + x] || !s.KoyuMu(x0 + x, y0 + y)) continue;
                int sol = x, sag = x, ust = y, alt = y;
                gorulen[y * bw + x] = true; kuyruk.Enqueue((x, y));
                while (kuyruk.Count > 0)
                {
                    var (cx, cy) = kuyruk.Dequeue();
                    sol = Math.Min(sol, cx); sag = Math.Max(sag, cx); ust = Math.Min(ust, cy); alt = Math.Max(alt, cy);
                    for (var dy = -1; dy <= 1; dy++)
                        for (var dx = -1; dx <= 1; dx++)
                        {
                            int nx = cx + dx, ny = cy + dy;
                            if (nx < 0 || ny < 0 || nx >= bw || ny >= bh || gorulen[ny * bw + nx]) continue;
                            if (!s.KoyuMu(x0 + nx, y0 + ny)) continue;
                            gorulen[ny * bw + nx] = true; kuyruk.Enqueue((nx, ny));
                        }
                }
                double hh = alt - ust + 1;
                if (hh < 4 * ppp || hh > 14 * ppp) continue;

                // Bulanık fotoğrafta "4-" etiketi (ya da yalnız tiresi) kutuya yapışabilir: kutu bölgenin sağ ucundaki karedir
                int kSol = x0 + sol, kSag = x0 + sag;
                if ((kSag - kSol + 1) / hh > 1.1)
                {
                    if ((kSag - kSol + 1) > 4 * hh) continue;
                    kSol = kSag - (int)hh + 1;
                }
                double w = kSag - kSol + 1;
                if (w / hh is < 0.75 or > 1.33) continue;

                // Kutu dört kenarı çizili bir karedir; "3-", "5-" gibi rakam+tire grupları kareye benzese de çerçevesi yoktur
                if (!CerceveliMi(s, kSol, y0 + ust, kSag, y0 + alt)) continue;
                kareler.Add((kSol, y0 + ust, kSag, y0 + alt));
            }

        // Aynı hizadaki (x merkezi ortancaya yakın) kareler, yukarıdan aşağı
        if (kareler.Count < 6) return;
        var ortaX = Ortanca(kareler.Select(k => (k.Sol + k.Sag) / 2.0));
        var boyut = Ortanca(kareler.Select(k => (double)(k.Sag - k.Sol)));
        var hizali = kareler.Where(k => Math.Abs((k.Sol + k.Sag) / 2.0 - ortaX) < boyut).OrderBy(k => k.Ust).ToList();
        if (hizali.Count != 6) return;

        // Kutunun içi (kenar çizgisi hariç) ne kadar mürekkepli?
        var oranlar = hizali.Select((k, i) =>
        {
            var pay = (int)Math.Ceiling((k.Sag - k.Sol) * 0.22);
            return ((i + 1).ToString(), MurekkepOrani(s, k.Sol + pay, k.Ust + pay, k.Sag - pay + 1, k.Alt - pay + 1));
        }).ToList();

        var sirali = oranlar.Select(o => o.Item2).OrderBy(o => o).ToList();
        var ortanca = sirali[sirali.Count / 2];
        var enKoyu = oranlar.MaxBy(o => o.Item2);
        var isaretli = enKoyu.Item2 > ortanca * 1.25 + 0.03 ? enKoyu.Item1 : null;

        h.Icerik.Metin = string.Join(" ", oranlar.Select(o => $"{o.Item1}-{(o.Item1 == isaretli ? '☒' : '☐')}"));
    }

    /// <summary>Dikdörtgenin dört kenarının her biri en az %75 oranında koyu mu? (kenardan 3 piksel içeriye kadar)</summary>
    private static bool CerceveliMi(OcrSayfasi s, int sol, int ust, int sag, int alt)
    {
        bool Koyu(int x, int y) => x >= 0 && y >= 0 && x < s.Genislik && y < s.Yukseklik && s.KoyuMu(x, y);
        double Kenar(int uzunluk, Func<int, int, bool> koyuMu)
        {
            int bas = uzunluk * 15 / 100, son = uzunluk - bas, dolu = 0;
            for (var i = bas; i < son; i++)
                if (koyuMu(i, 0) || koyuMu(i, 1) || koyuMu(i, 2)) dolu++;
            return son > bas ? (double)dolu / (son - bas) : 0;
        }

        int w = sag - sol + 1, h = alt - ust + 1;
        return Kenar(w, (i, d) => Koyu(sol + i, ust + d)) >= 0.75
            && Kenar(w, (i, d) => Koyu(sol + i, alt - d)) >= 0.75
            && Kenar(h, (i, d) => Koyu(sol + d, ust + i)) >= 0.75
            && Kenar(h, (i, d) => Koyu(sag - d, ust + i)) >= 0.75;
    }

    private static double Ortanca(IEnumerable<double> degerler)
    {
        var l = degerler.OrderBy(d => d).ToList();
        return l.Count == 0 ? 0 : l[l.Count / 2];
    }

    private static double MurekkepOrani(OcrSayfasi s, int x0, int y0, int x1, int y1)
    {
        x0 = Math.Clamp(x0, 0, s.Genislik - 1); x1 = Math.Clamp(x1, 0, s.Genislik);
        y0 = Math.Clamp(y0, 0, s.Yukseklik - 1); y1 = Math.Clamp(y1, 0, s.Yukseklik);
        if (x1 <= x0 || y1 <= y0) return 0;

        var koyu = 0;
        for (var y = y0; y < y1; y++)
            for (var x = x0; x < x1; x++)
                if (s.KoyuMu(x, y)) koyu++;
        return (double)koyu / ((x1 - x0) * (y1 - y0));
    }
}

/// <summary>OCR'ın Ek-16'da sık yaptığı karakter hatalarını düzeltir.</summary>
public static class OcrMetinDuzeltici
{
    // "ahmet.yilmaz(Dogr.kou.edu.tr" → "ahmet.yilmaz@ogr.kou.edu.tr"
    private static readonly Regex Eposta = new(@"(?<=[\w.])\s?(\(©|\(®|\(&|\(D|\(d|\(@|\(a|\(Q|\(O|\(o|\(9|©|®)\s?(?=[\w-]+\.[\w.]+)", RegexOptions.Compiled);

    // "490 530 1112233" / "*90 ..." → "+90 ..."
    private static readonly Regex Ulke = new(@"(^|/\s*)(?:\*|4|\+|\(|#)\s?9[0O](?=\s*\d)", RegexOptions.Compiled);

    // "+90 2623031010" → "+90 262 303 10 10" (taramada rakam grupları arasındaki boşluk kaybolabiliyor)
    private static readonly Regex Telefon = new(@"\+90[\s\d]{10,16}", RegexOptions.Compiled);

    public static string Duzelt(string metin)
    {
        if (string.IsNullOrWhiteSpace(metin))
        {
            return metin;
        }

        if (!metin.Contains('@'))
        {
            metin = Eposta.Replace(metin, "@", 1);
        }

        metin = Ulke.Replace(metin, "$1+90");

        // Adres: "DaireNo:1" → "Daire No:1", "No: 3; Darıca" → "No: 3, Darıca" (Ek-16'da noktalı virgül kullanılmaz)
        metin = Regex.Replace(metin, @"(Daire|Bina)\s*No", "$1 No", RegexOptions.IgnoreCase);
        metin = metin.Replace(';', ',');
        metin = Telefon.Replace(metin, m =>
        {
            var rakam = new string(m.Value.Where(char.IsDigit).ToArray());
            if (rakam.Length != 12) return m.Value; // 90 + 10 hane değilse dokunma
            var n = rakam[2..];
            var son = m.Value.EndsWith(' ') ? " " : "";
            return $"+90 {n[..3]} {n[3..6]} {n[6..8]} {n[8..]}{son}";
        });

        return metin;
    }
}
