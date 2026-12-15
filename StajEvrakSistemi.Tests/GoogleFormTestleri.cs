using StajEvrakSistemi.Services;

namespace StajEvrakSistemi.Tests;

/// <summary>Google Form'un ağa çıkmayan kısmı: adres kontrolü, soru çözme, başlık eşleme, gönderim paketi.</summary>
public class GoogleFormTestleri
{
    private const string Id = "1FAIpQLScszzZnggAvBL8-dvpAIYcLsoMLgLbBqfK5qX2dtQymA4V2kw";

    [Theory]
    [InlineData("https://docs.google.com/forms/d/e/" + Id + "/viewform?usp=dialog", true)]
    [InlineData("https://docs.google.com/forms/d/e/" + Id + "/viewform", true)]
    [InlineData("http://docs.google.com/forms/d/e/" + Id + "/viewform", false)]      // https değil
    [InlineData("https://example.com/forms/d/e/" + Id + "/viewform", false)]         // Google değil
    [InlineData("https://docs.google.com/forms/d/abc123/edit", false)]               // düzenleme linki
    [InlineData("", false)]
    public void Adres_kontrolu(string url, bool gecerli)
    {
        Assert.Equal(gecerli, GoogleFormAyristirici.UrlGecerliMi(url, out var post, out var hata));
        if (gecerli)
        {
            Assert.Equal($"https://docs.google.com/forms/d/e/{Id}/formResponse", post!.ToString());
        }
        else
        {
            Assert.False(string.IsNullOrEmpty(hata));
        }
    }

    // Google'ın sayfaya gömdüğü yapının sadeleştirilmiş hali: [.., [.., [ [itemId, başlık, açıklama, tür, [[entryId, null, zorunlu]]], ... ]]]
    private const string OrnekSayfa = """
        <html><script>var FB_PUBLIC_LOAD_DATA_ = [null,[null,[
          [1,"Adı Soyadı",null,0,[[1001,null,1]]],
          [2,"Öğrenci Numarası",null,0,[[1002,null,1]]],
          [3,"Staj Başlama Tarihi",null,9,[[1003,null,0]]],
          [4,"İkinci sayfa",null,8],
          [5,"Sevdiğiniz renk",null,0,[[1005,null,0]]]
        ]]];</script></html>
        """;

    [Fact]
    public void Sorular_sayfadan_cozulur()
    {
        var sorular = GoogleFormAyristirici.SorulariAyristir(OrnekSayfa);

        Assert.NotNull(sorular);
        Assert.Equal(5, sorular!.Count);
        Assert.Equal(1002, sorular[1].EntryId);
        Assert.True(sorular[0].Zorunlu);
        Assert.Equal(FormSorusu.TurTarih, sorular[2].Tur);
    }

    [Fact]
    public void Yapisi_bozuk_sayfa_null_doner()
    {
        Assert.Null(GoogleFormAyristirici.SorulariAyristir("<html>giriş yapın</html>"));
    }

    [Theory]
    [InlineData("Adı Soyadı", "AdSoyad")]
    [InlineData("ÖĞRENCİ NUMARASI", "OgrenciNo")]
    [InlineData("T.C. Kimlik No", "TcKimlikNo")]
    [InlineData("Staj başlama tarihi", "StajBaslangic")]
    [InlineData("Staj yeri (firma)", "IsyeriAdi")]
    [InlineData("Sevdiğiniz renk", null)]
    public void Baslik_esleme(string baslik, string? alan)
    {
        Assert.Equal(alan, GoogleFormAyristirici.BasligaGoreAlan(baslik));
    }

    [Fact]
    public void Gonderim_paketi_tarihi_boler_ve_sayfa_gecmisini_ekler()
    {
        var sorular = GoogleFormAyristirici.SorulariAyristir(OrnekSayfa)!;
        var basvuru = new StajBasvuru
        {
            AdSoyad = "Ahmet Yılmaz", OgrenciNo = "230000001",
            StajBaslangic = new DateTime(2027, 7, 5), StajBitis = new DateTime(2027, 8, 13)
        };

        var (alanlar, eslesen, eksik) = GoogleFormAyristirici.GonderimPaketi(sorular, basvuru);
        var sozluk = alanlar.ToDictionary(a => a.Key, a => a.Value);

        Assert.Empty(eksik);
        Assert.Equal("Ahmet Yılmaz", sozluk["entry.1001"]);
        Assert.Equal("2027", sozluk["entry.1003_year"]);
        Assert.Equal("7", sozluk["entry.1003_month"]);
        Assert.Equal("5", sozluk["entry.1003_day"]);
        Assert.Equal("0,1", sozluk["pageHistory"]);       // bölüm başlığı = 2 sayfa
        Assert.DoesNotContain("entry.1005", sozluk.Keys); // eşleşmeyen isteğe bağlı soru gönderilmez
        Assert.Equal(3, eslesen.Count);
    }

    [Fact]
    public void Eslesmeyen_zorunlu_soru_bildirilir()
    {
        var sorular = GoogleFormAyristirici.SorulariAyristir(OrnekSayfa.Replace("[[1005,null,0]]", "[[1005,null,1]]"))!;
        var (_, _, eksik) = GoogleFormAyristirici.GonderimPaketi(sorular, new StajBasvuru { AdSoyad = "A", OgrenciNo = "1" });
        Assert.Contains("Sevdiğiniz renk", eksik);
    }

    [Theory]
    [InlineData("<div class=\"vHW8K\">Yanıtınız kaydedildi.</div>", true)]
    [InlineData("Your response has been recorded.", true)]
    [InlineData("<html>FB_PUBLIC_LOAD_DATA_ = []</html>", false)]
    public void Onay_sayfasi_tanima(string html, bool onay)
    {
        Assert.Equal(onay, GoogleFormAyristirici.OnaySayfasiMi(html));
    }
}
