namespace StajEvrakSistemi.Services;

/// <summary>
/// Filtre formlarındaki gün seçimlerini (yerel saat, Türkiye) veritabanındaki UTC zamanlarla karşılaştırılabilir aralığa çevirir.
/// Örn. 15.12.2026 – 15.12.2026 → [14.12.2026 21:00 UTC, 15.12.2026 21:00 UTC).
/// Önceden gün doğrudan UTC ile karşılaştırılıyordu; gece 00:00–03:00 arası yüklenen belge önceki güne düşüyordu.
/// </summary>
public static class TarihAraligi
{
    public static (DateTime? Bas, DateTime? Bitis) UtcAraligi(DateTime? baslangicGunu, DateTime? bitisGunu, TimeZoneInfo? saatDilimi = null)
    {
        var dilim = saatDilimi ?? TimeZoneInfo.Local;
        DateTime? bas = baslangicGunu is { } b ? GununBasiUtc(b.Date, dilim) : null;
        DateTime? bitis = bitisGunu is { } e ? GununBasiUtc(e.Date.AddDays(1), dilim) : null; // bitiş günü dahil
        return (bas, bitis);
    }

    private static DateTime GununBasiUtc(DateTime gun, TimeZoneInfo dilim) =>
        TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(gun, DateTimeKind.Unspecified), dilim);
}
