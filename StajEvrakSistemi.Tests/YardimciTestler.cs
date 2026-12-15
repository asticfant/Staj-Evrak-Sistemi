using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using StajEvrakSistemi.Models;
using StajEvrakSistemi.Services;
using StajEvrakSistemi.Validators;

namespace StajEvrakSistemi.Tests;

public class TarihVeKarsilastirmaTestleri
{
    private static readonly TimeZoneInfo Turkiye = TimeZoneInfo.CreateCustomTimeZone("TR", TimeSpan.FromHours(3), "TR", "TR");

    [Fact]
    public void Yerel_gun_UTC_araligina_cevrilir()
    {
        // 15 Aralık (Türkiye) = 14 Aralık 21:00 UTC ile 15 Aralık 21:00 UTC arası; bitiş günü dahil
        var (bas, bitis) = TarihAraligi.UtcAraligi(new DateTime(2026, 12, 15), new DateTime(2026, 12, 15), Turkiye);
        Assert.Equal(new DateTime(2026, 12, 14, 21, 0, 0), bas);
        Assert.Equal(new DateTime(2026, 12, 15, 21, 0, 0), bitis);

        // Gece 01:30'da (yerel) yüklenen belge, UTC'de önceki gün olsa da 15 Aralık filtresine girer
        var yuklenme = new DateTime(2026, 12, 14, 22, 30, 0);
        Assert.True(yuklenme >= bas && yuklenme < bitis);
    }

    [Fact]
    public void Bos_tarih_filtrelenmez()
    {
        var (bas, bitis) = TarihAraligi.UtcAraligi(null, null, Turkiye);
        Assert.Null(bas);
        Assert.Null(bitis);
    }

    [Theory]
    [InlineData("2- Anne-Baba üzerinden sağlık yardımı almaktayım", "2")]
    [InlineData("4", "4")]
    [InlineData("Bağ-Kur üzerinden", "4")]
    [InlineData("Genel sağlık sigortası", "1")]
    public void Saglik_secenegi_numaraya_indirgenir(string metin, string numara)
    {
        Assert.Equal(numara, ComparisonService.SaglikSecenegi(metin));
    }

    [Theory]
    [InlineData("kitten", "sitting", 3)]
    [InlineData("ahmet", "ahmet", 0)]
    [InlineData("", "abc", 3)]
    public void Levenshtein_uzakligi(string a, string b, int beklenen)
    {
        Assert.Equal(beklenen, ComparisonService.Levenshtein(a, b));
    }
}

public class KimlikVeBicimTestleri
{
    [Theory]
    [InlineData("15263478916", true)]
    [InlineData("01234567890", false)]
    [InlineData("15263478917", false)]
    public void TC_kimlik_algoritmasi(string tc, bool gecerli)
    {
        Assert.Equal(gecerli, KimlikKurali.TcAlgoritmasiGecerli(tc));
    }

    [Theory]
    [InlineData("T.C.", "15263478916", true)]
    [InlineData("T.C.", "01234567890", false)]
    [InlineData("Azerbaycan", "99623518947", true)]
    [InlineData("Azerbaycan", "98623518947", false)]
    public void Uyruga_gore_kimlik_dogrulayici(string uyruk, string no, bool gecerli)
    {
        Assert.Equal(gecerli, KimlikValidatorSecici.Sec(uyruk).Validate(no) is null);
    }

    [Theory]
    [InlineData("+90 530 111 22 33", true)]
    [InlineData("+905301112233", true)]
    [InlineData("0533 333 44 55", false)]
    public void Telefon_bicimi(string tel, bool gecerli)
    {
        Assert.Equal(gecerli, new TelefonValidator().Validate(tel) is null);
    }

    [Theory]
    [InlineData("ahmet.yilmaz@ogr.kou.edu.tr", true)]
    [InlineData("mustafa.kaya@ogr", false)]
    [InlineData("", false)]
    public void Eposta_bicimi(string eposta, bool gecerli)
    {
        Assert.Equal(gecerli, new EmailValidator().Validate(eposta) is null);
    }

    [Theory]
    [InlineData("Kozluk Mah., Teknopark Cad., Bina No: 3, Daire No: 12, İzmit/Kocaeli", true)]
    [InlineData("Kadıköy Mah., Bina No: 5, Karamürsel/Kocaeli", false)]
    public void Acik_adres_sirasi(string adres, bool gecerli)
    {
        Assert.Equal(gecerli, new AdresValidator().Validate(adres) is null);
    }
}

public class Ek17Testleri
{
    [Theory]
    [InlineData("Ahmet Yılmaz", "Ahmet", "Yılmaz")]
    [InlineData("Mevlüt Alp Kılınç", "Mevlüt Alp", "Kılınç")]
    [InlineData("Cher", "Cher", "")]
    [InlineData("", "", "")]
    public void Ad_soyad_son_kelimeden_ayrilir(string adSoyad, string ad, string soyad)
    {
        Assert.Equal((ad, soyad), Ek17Generator.AdSoyadAyir(adSoyad));
    }

    [Theory]
    [InlineData("3", "2- Anne-Baba üzerinden", 3)]  // belgede işaretli kutu öncelikli
    [InlineData(null, "2- Anne-Baba üzerinden", 2)]
    [InlineData(null, null, null)]
    public void Saglik_rakami(string? okunan, string? profil, int? beklenen)
    {
        Assert.Equal(beklenen, Ek17Generator.SaglikRakami(okunan, profil));
    }

    [Fact]
    public void Ogretim_yili_donem_bilgisinden_ayiklanir()
    {
        var belge = new Document { StajBilgisi = new StajBilgisi { Ek16TeslimYili = "2026-2027 Bahar" } };
        Assert.Equal("2026-2027", Ek17Generator.OgretimYili(belge));
    }

    [Fact]
    public void Dosya_adi_Turkce_karakter_icermez()
    {
        Assert.Equal("Ek17_Yazilim_Muhendisligi_2026-2027.xlsx", Ek17Generator.DosyaAdi("Yazılım Mühendisliği", "2026-2027"));
        Assert.Equal("Ek17_Tum_Bolumler.xlsx", Ek17Generator.DosyaAdi(null, null));
    }
}

/// <summary>Dosya deposu: uzantı / içerik imzası / boyut kontrolü, göreli ad, klasör dışına çıkamama.</summary>
public class DosyaDeposuTestleri : IDisposable
{
    private readonly string _klasor = Path.Combine(Path.GetTempPath(), "stajevrak-test-" + Guid.NewGuid().ToString("N"));
    private readonly DosyaDeposu _depo;

    public DosyaDeposuTestleri()
    {
        var ayarlar = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Depolama:Klasor"] = _klasor })
            .Build();
        _depo = new DosyaDeposu(new SahteOrtam(), ayarlar);
    }

    public void Dispose()
    {
        if (Directory.Exists(_klasor)) Directory.Delete(_klasor, true);
    }

    private static IFormFile Dosya(string ad, byte[] icerik) =>
        new FormFile(new MemoryStream(icerik), 0, icerik.Length, "dosya", ad);

    private static readonly byte[] PdfIcerik = Encoding.ASCII.GetBytes("%PDF-1.7 deneme");

    [Fact]
    public void Gecerli_PDF_kabul_edilir()
    {
        Assert.Null(_depo.Dogrula(Dosya("ek16.pdf", PdfIcerik)));
    }

    [Fact]
    public void Uzantisi_degistirilmis_dosya_reddedilir()
    {
        // adı .pdf yapılmış düz metin
        Assert.NotNull(_depo.Dogrula(Dosya("ek16.pdf", Encoding.ASCII.GetBytes("merhaba"))));
    }

    [Theory]
    [InlineData("ek16.exe")]
    [InlineData("ek16.txt")]
    public void Izin_verilmeyen_uzanti_reddedilir(string ad)
    {
        Assert.NotNull(_depo.Dogrula(Dosya(ad, PdfIcerik)));
    }

    [Fact]
    public void Bos_ve_cok_buyuk_dosya_reddedilir()
    {
        Assert.NotNull(_depo.Dogrula(Dosya("bos.pdf", Array.Empty<byte>())));
        Assert.NotNull(_depo.Dogrula(new FormFile(new MemoryStream(PdfIcerik), 0, DosyaDeposu.MaxDosyaBoyutu + 1, "dosya", "buyuk.pdf")));
    }

    [Fact]
    public async Task Kayitta_sadece_dosya_adi_doner_ve_silinebilir()
    {
        var (ad, tur) = await _depo.KaydetAsync(Dosya("Ek16.PDF", PdfIcerik));

        Assert.Equal(DosyaTuru.Pdf, tur);
        Assert.False(Path.IsPathRooted(ad));
        Assert.Equal(Path.Combine(_klasor, ad), _depo.TamYol(ad));
        Assert.True(File.Exists(_depo.TamYol(ad)));

        _depo.Sil(ad);
        Assert.False(File.Exists(_depo.TamYol(ad)));
    }

    [Fact]
    public void Kayitli_ad_klasor_disina_cikamaz()
    {
        Assert.Equal(Path.Combine(_klasor, "gizli.txt"), _depo.TamYol(Path.Combine("..", "..", "gizli.txt")));
    }

    [Fact]
    public void Eski_tam_yol_dosya_artik_orada_degilse_depo_klasorunde_aranir()
    {
        var eski = Path.Combine(Path.GetTempPath(), "baska-bilgisayar", "uploads", "abc.pdf");
        Assert.Equal(Path.Combine(_klasor, "abc.pdf"), _depo.TamYol(eski));
    }

    private sealed class SahteOrtam : IWebHostEnvironment
    {
        public string WebRootPath { get; set; } = "";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string ApplicationName { get; set; } = "Test";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        public string ContentRootPath { get; set; } = Path.GetTempPath();
        public string EnvironmentName { get; set; } = "Test";
    }
}
