using StajEvrakSistemi.Models;
using StajEvrakSistemi.Readers;
using StajEvrakSistemi.Services;

namespace StajEvrakSistemi.Tests;

/// <summary>
/// Duyuru (4.6): Google Form'daki sütunlar = Ek-17'deki bilgiler + öğrenci numarası, iletişim numarası, e-posta.
/// Hocaların hazırlayacağı formu taklit eden bir sayfayla gönderim paketi denenir.
/// </summary>
public class Ek17GoogleFormTestleri
{
    // Tür: 0 kısa yanıt, 2 çoktan seçmeli, 3 açılır liste, 9 tarih. Hepsi zorunlu (… ,1]]).
    private const string Ek17Formu = """
        <script>var FB_PUBLIC_LOAD_DATA_ = [null,[null,[
          [1,"Adı",null,0,[[101,null,1]]],
          [2,"Soyadı",null,0,[[102,null,1]]],
          [3,"T.C. No / Uyruğu",null,0,[[103,null,1]]],
          [4,"Doğum Tarihi",null,9,[[104,null,1]]],
          [5,"Sağlık Yardım Statüsü",null,2,[[105,[["1- Genel Sağlık Sigortası"],["2- Anne-Baba üzerinden"],["3- SSK"],["4- Bağ-Kur"],["5- Emekli Sandığı"],["6- Sosyal güvencem yok"]],1]]],
          [6,"Staj Başlangıç Tarihi",null,9,[[106,null,1]]],
          [7,"Staj Bitiş Tarihi",null,9,[[107,null,1]]],
          [8,"Staj Yaptığı Gün Sayısı",null,0,[[108,null,1]]],
          [9,"Devam Etmediği Günler",null,0,[[109,null,1]]],
          [10,"Yurtdışı Stajı mı? (E/H)",null,2,[[110,[["Evet"],["Hayır"]],1]]],
          [11,"İşletme Adı-Adresi",null,1,[[111,null,1]]],
          [12,"Öğrenci Numarası",null,0,[[112,null,1]]],
          [13,"İletişim Numarası",null,0,[[113,null,1]]],
          [14,"E-posta Adresi",null,0,[[114,null,1]]]
        ]]];</script>
        """;

    private static Document Belge(string tc = "15263478916", string uyruk = "T.C.") => new()
    {
        Student = new Student("ahmet", "ahmet.yilmaz@ogr.kou.edu.tr", "h")
        {
            AdSoyad = "Mevlüt Alp Kılınç", OgrenciNo = "230000006", TcKimlikNo = tc, Uyruk = uyruk,
            DogumTarihi = new DateTime(2003, 4, 9), Telefon = "+90 530 111 22 33",
            SaglikYardimiStatusu = "2- Anne-Baba üzerinden sağlık yardımı almaktayım"
        },
        StajBilgisi = new StajBilgisi
        {
            Ek16TeslimYili = "2026-2027 Bahar", StajBaslangic = new DateTime(2027, 7, 5), StajBitis = new DateTime(2027, 8, 13),
            IsyeriAdi = "Marmara Yazılım A.Ş.", IsyeriAdresi = "Kozluk Mah., Teknopark Cad., İzmit/Kocaeli",
            CalisilanGunler = new() { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday }
        },
        OkunanAlanlar = new List<OkunanAlan>
        {
            new() { AlanAdi = Ek16Alanlari.StajGunSayisi, Deger = "29" },
            new() { AlanAdi = Ek16Alanlari.YurtdisiStaji, Deger = "H" },
            new() { AlanAdi = Ek16Alanlari.SaglikYardimiStatusu, Deger = "2" }
        }
    };

    private static Dictionary<string, string> Paket(Document belge, out List<string> eksik)
    {
        var sorular = GoogleFormAyristirici.SorulariAyristir(Ek17Formu)!;
        var (alanlar, _, e) = GoogleFormAyristirici.GonderimPaketi(sorular,
            GoogleFormGonderimService.BasvuruOlustur(belge, ResmiTatilTakvimi.Olustur(Array.Empty<DateOnly>())));
        eksik = e;
        return alanlar.ToDictionary(a => a.Key, a => a.Value);
    }

    [Fact]
    public void Ek17_sutunlu_formun_butun_zorunlu_sorulari_doldurulur()
    {
        var p = Paket(Belge(), out var eksik);

        Assert.Empty(eksik);
        Assert.Equal("Mevlüt Alp", p["entry.101"]);                 // Adı
        Assert.Equal("Kılınç", p["entry.102"]);                     // Soyadı
        Assert.Equal("15263478916", p["entry.103"]);                // T.C. vatandaşında sadece no
        Assert.Equal("2003", p["entry.104_year"]);
        Assert.Equal("2- Anne-Baba üzerinden", p["entry.105"]);     // rakam → formdaki seçenek
        Assert.Equal("5", p["entry.106_day"]);
        Assert.Equal("13", p["entry.107_day"]);
        Assert.Equal("29", p["entry.108"]);
        Assert.Equal("-", p["entry.109"]);                          // devam etmediği günler henüz yok
        Assert.Equal("Hayır", p["entry.110"]);                      // H → "Hayır" seçeneği
        Assert.Equal("Marmara Yazılım A.Ş. - Kozluk Mah., Teknopark Cad., İzmit/Kocaeli", p["entry.111"]);
        Assert.Equal("230000006", p["entry.112"]);
        Assert.Equal("+90 530 111 22 33", p["entry.113"]);          // iletişim numarası
        Assert.Equal("ahmet.yilmaz@ogr.kou.edu.tr", p["entry.114"]);
    }

    [Fact]
    public void Yabanci_uyruklu_ogrencide_uyruk_da_yazilir()
    {
        var p = Paket(Belge("99623518947", "Azerbaycan"), out _);
        Assert.Equal("99623518947 / Azerbaycan", p["entry.103"]);
    }

    [Theory]
    [InlineData("2", "2- Anne-Baba")]
    [InlineData("2- Anne-Baba üzerinden sağlık yardımı almaktayım", "2- Anne-Baba")]
    [InlineData("E", "Evet")]
    [InlineData("H", "Hayır")]
    [InlineData("hayır", "Hayır")]
    [InlineData("6", "6) Güvencem yok")]
    public void Secenek_eslestirme(string deger, string beklenen)
    {
        var secenekler = new[] { "1- GSS", "2- Anne-Baba", "Evet", "Hayır", "6) Güvencem yok", "16 gün" };
        Assert.Equal(beklenen, GoogleFormAyristirici.SecenekBul(secenekler, deger));
    }

    [Theory]
    [InlineData("Adı", "Ad")]
    [InlineData("Soyadı", "Soyad")]
    [InlineData("Adı Soyadı", "AdSoyad")]
    [InlineData("İşletme Adı", "IsyeriAdi")]
    [InlineData("İşletme Adı-Adresi", "IsletmeAdiAdresi")]
    [InlineData("* T.C. No Uyruğu", "TcUyruk")]
    [InlineData("T.C. No", "TcKimlikNo")]
    [InlineData("Uyruğu", "Uyruk")]
    [InlineData("Devam Etmediği Günler", "DevamEtmedigiGunler")]
    [InlineData("Staj Yaptığı Gün Sayısı", "StajGunSayisi")]
    [InlineData("***Yurtdışı Stajı mı? (E/H)", "YurtdisiStaji")]
    [InlineData("İletişim Numarası", "Telefon")]
    [InlineData("Öğrenci Numarası", "OgrenciNo")]
    public void Ek17_basliklari(string baslik, string alan)
    {
        Assert.Equal(alan, GoogleFormAyristirici.BasligaGoreAlan(baslik));
    }
}
