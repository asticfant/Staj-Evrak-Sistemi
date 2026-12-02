namespace StajEvrakSistemi.Services;

/// <summary>
/// Resmi tatiller (staj gün sayısı hesabı, Gereksinim 6.3).
///  - Sabit tarihli milli bayramlar her yıl için kodda: 1 Ocak, 23 Nisan, 1 Mayıs, 19 Mayıs, 15 Temmuz, 30 Ağustos, 29 Ekim.
///  - Dini bayramlar her yıl değiştiği için appsettings.json → "ResmiTatiller:DiniBayramlar" listesinden okunur
///    (Diyanet takvimi). Arife günleri yarım gün olduğundan iş günü sayılır.
/// </summary>
public class ResmiTatilTakvimi
{
    private static readonly (int Ay, int Gun, string Ad)[] Sabit =
    {
        (1, 1, "Yılbaşı"), (4, 23, "Ulusal Egemenlik ve Çocuk Bayramı"), (5, 1, "Emek ve Dayanışma Günü"),
        (5, 19, "Atatürk'ü Anma, Gençlik ve Spor Bayramı"), (7, 15, "Demokrasi ve Milli Birlik Günü"),
        (8, 30, "Zafer Bayramı"), (10, 29, "Cumhuriyet Bayramı")
    };

    private readonly HashSet<DateOnly> _dini;

    public ResmiTatilTakvimi(IConfiguration config)
    {
        _dini = config.GetSection("ResmiTatiller:DiniBayramlar").Get<string[]>()?
            .Select(t => DateOnly.ParseExact(t, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture))
            .ToHashSet() ?? new HashSet<DateOnly>();
    }

    private ResmiTatilTakvimi(IEnumerable<DateOnly> diniBayramlar)
    {
        _dini = diniBayramlar.ToHashSet();
    }

    /// <summary>Testler için: yapılandırma dosyası olmadan, verilen dini bayram günleriyle.</summary>
    public static ResmiTatilTakvimi Olustur(IEnumerable<DateOnly> diniBayramlar) => new(diniBayramlar);

    public bool TatilMi(DateOnly gun) =>
        _dini.Contains(gun) || Sabit.Any(s => s.Ay == gun.Month && s.Gun == gun.Day);

    /// <summary>[bas, bit] aralığında, seçilen haftanın günlerine denk gelen ve tatil olmayan günleri sayar.</summary>
    public int IsGunuSay(DateOnly bas, DateOnly bit, IReadOnlyCollection<DayOfWeek> calisilanGunler, out List<DateOnly> dusulenTatiller)
    {
        dusulenTatiller = new List<DateOnly>();
        var sayi = 0;
        for (var g = bas; g <= bit; g = g.AddDays(1))
        {
            if (!calisilanGunler.Contains(g.DayOfWeek)) continue;
            if (TatilMi(g))
            {
                dusulenTatiller.Add(g);
                continue;
            }
            sayi++;
        }
        return sayi;
    }
}
