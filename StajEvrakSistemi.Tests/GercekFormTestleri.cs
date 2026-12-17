using StajEvrakSistemi.Services;

namespace StajEvrakSistemi.Tests;

/// <summary>
/// Ekibin sunumda kullanacağı Google Form'un soru yapısı (17.12.2026): başlıklar formdaki gibi
/// (baştaki/sondaki boşluklar, ASCII yazımlar dahil). Her soru doğru alana eşleşmeli, eksik zorunlu kalmamalı.
/// </summary>
public class GercekFormTestleri
{
    private static readonly string[] SaglikSecenekleri =
    {
        "1- Genel Sağlık sigortası kapsamındayım",
        "2- Anne-Baba üzerinden sağlık yardımı almaktayım",
        "3- Sosyal Sigortalar Kurumu'na tabi olarak çalıştığımdan kendi sağlık yardımım var",
        "4- Bağ-Kur'a tabi olarak çalıştığımdan kendi sağlık yardımım var",
        "5- Emekli Sandığı'na tabi olarak çalıştığımdan kendi sağlık yardımım var",
        "6- Herhangi bir sosyal güvencem olmadığından sağlık yardımı alamıyorum"
    };

    private static List<FormSorusu> Sorular() => new()
    {
        new("Ad ", 1, 0, true),
        new("Soyad", 2, 0, false),
        new("T.C. Kimlik No ", 3, 0, true),
        new("Ogrenci Numarasi", 4, 0, true),
        new("Doğum Tarihi", 5, FormSorusu.TurTarih, false),
        new("Bolum", 6, 0, true),
        new("E-posta ", 7, 0, true),
        new("  Telefon  ", 8, 0, true),
        new("Sağlık Yardım Statüsü ", 9, 2, true, SaglikSecenekleri),
        new("  Yurtdışı Stajı  ", 10, 2, true, new[] { "Evet", "Hayır" }),
        new("Öğretim Yılı ", 11, 0, true),
        new("İşletme Adı-Adresi", 12, 0, true),
        new("Staj Gün Sayısı ", 13, 0, true),
        new("Staj Baslangic Tarihi", 14, FormSorusu.TurTarih, true),
        new("Staj Bitis Tarihi", 15, FormSorusu.TurTarih, true),
        new("  Devam Etmediği Günler  ", 16, 0, false),
    };

    private static StajBasvuru Basvuru() => new()
    {
        AdSoyad = "Ahmet Yılmaz", OgrenciNo = "230000001", TcKimlikNo = "15263478916", Uyruk = "T.C.",
        Bolum = "Yazılım Mühendisliği", Email = "ahmet.yilmaz@ogr.kou.edu.tr", Telefon = "+90 530 111 22 33",
        DogumTarihi = new DateTime(2001, 1, 1), OgretimYili = "2026-2027 Bahar",
        IsyeriAdi = "Marmara Yazılım A.Ş.", IsyeriAdresi = "Kozluk Mah., Teknopark Cad., Bina No: 3, Daire No: 12, İzmit/Kocaeli",
        StajBaslangic = new DateTime(2027, 7, 5), StajBitis = new DateTime(2027, 8, 13), StajGunSayisi = 29,
        SaglikYardimiStatusu = "2", YurtdisiStaji = "H"
    };

    [Fact]
    public void Tum_sorular_dogru_alana_eslesir_ve_zorunlu_eksik_kalmaz()
    {
        var (alanlar, eslesen, eksik) = GoogleFormAyristirici.GonderimPaketi(Sorular(), Basvuru());
        string Deger(string anahtar) => alanlar.Single(a => a.Key == anahtar).Value;

        Assert.Empty(eksik);
        Assert.Equal("Ahmet", Deger("entry.1"));
        Assert.Equal("Yılmaz", Deger("entry.2"));
        Assert.Equal("15263478916", Deger("entry.3"));
        Assert.Equal("230000001", Deger("entry.4"));
        Assert.Equal("2001", Deger("entry.5_year"));
        Assert.Equal("Yazılım Mühendisliği", Deger("entry.6"));
        Assert.Equal("ahmet.yilmaz@ogr.kou.edu.tr", Deger("entry.7"));
        Assert.Equal("+90 530 111 22 33", Deger("entry.8"));
        Assert.Equal(SaglikSecenekleri[1], Deger("entry.9"));
        Assert.Equal("Hayır", Deger("entry.10"));
        Assert.Equal("2026-2027 Bahar", Deger("entry.11"));
        Assert.Equal("Marmara Yazılım A.Ş. - Kozluk Mah., Teknopark Cad., Bina No: 3, Daire No: 12, İzmit/Kocaeli", Deger("entry.12"));
        Assert.Equal("29", Deger("entry.13"));
        Assert.Equal("7", Deger("entry.14_month"));
        Assert.Equal("13", Deger("entry.15_day"));
        Assert.False(alanlar.Any(a => a.Key == "entry.16"));
        Assert.Equal(15, eslesen.Count);
    }
}
