using Microsoft.EntityFrameworkCore;

namespace StajEvrakSistemi.Dtos;

/// <summary>Sayfa gezintisi (_Sayfalama partial'ı) için listenin türünden bağımsız bilgisi.</summary>
public interface ISayfaBilgisi
{
    int Toplam { get; }
    int Sayfa { get; }
    int SayfaSayisi { get; }
}

/// <summary>Sayfalara bölünmüş liste: veritabanından sadece istenen sayfa çekilir (Skip/Take), toplam ayrıca sayılır.</summary>
public class SayfaliListe<T> : ISayfaBilgisi
{
    public List<T> Kayitlar { get; init; } = new();
    public int Toplam { get; init; }
    public int Sayfa { get; init; } = 1;
    public int SayfaBoyutu { get; init; } = 25;

    public int SayfaSayisi => Math.Max(1, (int)Math.Ceiling(Toplam / (double)SayfaBoyutu));
    public int Count => Kayitlar.Count;

    public static SayfaliListe<T> Bos => new();

    public static async Task<SayfaliListe<T>> OlusturAsync(IQueryable<T> sorgu, int? sayfa, int sayfaBoyutu)
    {
        var toplam = await sorgu.CountAsync();
        var sayfaSayisi = Math.Max(1, (int)Math.Ceiling(toplam / (double)sayfaBoyutu));
        var s = Math.Clamp(sayfa ?? 1, 1, sayfaSayisi); // olmayan sayfa istenirse en yakın sayfa

        return new SayfaliListe<T>
        {
            Kayitlar = await sorgu.Skip((s - 1) * sayfaBoyutu).Take(sayfaBoyutu).ToListAsync(),
            Toplam = toplam,
            Sayfa = s,
            SayfaBoyutu = sayfaBoyutu
        };
    }
}
