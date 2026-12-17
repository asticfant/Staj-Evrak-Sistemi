using StajEvrakSistemi.Models;
using StajEvrakSistemi.Readers;
using StajEvrakSistemi.Services;

namespace StajEvrakSistemi.Tests;

/// <summary>Final düzeltme listesindeki maddelerin testleri.</summary>
public class TarihKuraliTestleri
{
    private static readonly ResmiTatilTakvimi Tatiller = ResmiTatilTakvimi.Olustur(Array.Empty<DateOnly>());

    private static List<ValidationIssue> Denetle(string ogretimYili, List<DayOfWeek>? gunler = null, DateTime? teslim = null)
    {
        var alanlar = new Dictionary<string, string>
        {
            [Ek16Alanlari.Ek16TeslimYili] = ogretimYili,
            [Ek16Alanlari.StajBaslangic] = "05.07.2027",
            [Ek16Alanlari.StajBitis] = "13.08.2027",
            [Ek16Alanlari.StajGunSayisi] = "30"
        };
        var staj = new StajBilgisi
        {
            Ek16TeslimYili = ogretimYili,
            StajBaslangic = new DateTime(2027, 7, 5),
            StajBitis = new DateTime(2027, 8, 13),
            CalisilanGunler = gunler ?? new() { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday }
        };
        return new TarihKurali().Denetle(new KuralBaglami
        {
            Alanlar = alanlar,
            Ogrenci = new Student("o", "o@x.com", "h"),
            Staj = staj,
            TeslimTarihi = teslim ?? new DateTime(2026, 12, 1),
            Tatiller = Tatiller
        }).ToList();
    }

    [Theory]
    [InlineData("2026-2027 Bahar", true)]
    [InlineData("2026-2027 Güz", true)]
    [InlineData("2026-2027 Yaz", true)]
    [InlineData("2026-2027", false)]          // yarıyıl yazılmamış (6.3)
    [InlineData("2026-2027 Kış", false)]
    public void Ogretim_yilinda_yariyil_zorunlu(string deger, bool gecerli)
    {
        var hata = Denetle(deger).Any(h => h.AlanAdi == Ek16Alanlari.Ek16TeslimYili);
        Assert.Equal(!gecerli, hata);
    }

    [Fact]
    public void Calisma_gunu_secilmemisse_gun_sayisi_bos_alan_olur()
    {
        var bulgular = Denetle("2026-2027 Bahar", new List<DayOfWeek>());
        var bulgu = bulgular.Single(h => h.AlanAdi == Ek16Alanlari.StajGunSayisi);
        Assert.Equal(IssueTuru.BosAlan, bulgu.Tur);
    }

    [Fact]
    public void Otuz_gun_kuralinda_onerilen_teslim_ve_en_erken_baslangic_yazilir()
    {
        // Teslim 20.06.2027, başlangıç 05.07.2027: 15 gün kalmış
        var bulgu = Denetle("2026-2027 Bahar", teslim: new DateTime(2027, 6, 20))
            .Single(h => h.AlanAdi == Ek16Alanlari.StajBaslangic);
        Assert.Contains("05.06.2027", bulgu.Mesaj);  // önerilen en geç teslim (başlangıç - 30)
        Assert.Contains("20.07.2027", bulgu.Mesaj);  // bugün teslimde en erken başlangıç (teslim + 30)
    }
}

public class StajFormuVeGoogleFormTestleri
{
    [Fact]
    public void Staj_formu_sunucuda_da_kontrol_edilir()
    {
        var staj = new StajBilgisi { StajBaslangic = new DateTime(2027, 7, 5), StajBitis = new DateTime(2027, 8, 13) };
        Assert.NotNull(DocumentService.StajFormuHatasi(staj));        // gün seçilmemiş

        staj.CalisilanGunler.Add(DayOfWeek.Monday);
        Assert.Null(DocumentService.StajFormuHatasi(staj));

        staj.StajBitis = new DateTime(2027, 7, 1);
        Assert.NotNull(DocumentService.StajFormuHatasi(staj));        // bitiş başlangıçtan önce
    }

    [Theory]
    [InlineData("İkametgâh adresi", "Adres")]
    [InlineData("İşyeri adresi", "IsyeriAdresi")]
    [InlineData("İşletme Adı", "IsyeriAdi")]
    [InlineData("Sağlık yardım statüsü", "SaglikYardimiStatusu")]
    [InlineData("Önceki staj gün sayısı", "OncekiStajGunSayisi")]
    [InlineData("Staj gün sayısı", "StajGunSayisi")]
    [InlineData("E-posta adresi", "Email")]
    public void Yeni_alanlar_basliklarla_eslesir(string baslik, string alan)
    {
        Assert.Equal(alan, GoogleFormAyristirici.BasligaGoreAlan(baslik));
    }

    [Theory]
    [InlineData("https://forms.gle/AbC123xyz", true)]
    [InlineData("https://forms.gle/AbC123xyz/", true)]
    [InlineData("http://forms.gle/AbC123xyz", false)]
    [InlineData("https://forms.gle/", false)]
    [InlineData("https://docs.google.com/forms/d/e/x/viewform", false)]
    public void Kisa_baglanti_tanima(string url, bool kisa)
    {
        Assert.Equal(kisa, GoogleFormAyristirici.KisaLinkMi(url));
    }

    [Fact]
    public void Okunamayan_belgede_gun_sayisi_staj_formundan_hesaplanir()
    {
        // 05.07.2027 Pazartesi – 13.08.2027 Cuma, hafta içi: 30 iş günü; 15 Temmuz resmi tatil → 29
        var belge = new Document
        {
            Student = new Student("o", "o@x.com", "h") { AdSoyad = "A B", OgrenciNo = "1", TcKimlikNo = "1", Adres = "Ev", SaglikYardimiStatusu = "2- Anne-Baba", OncekiStajGunSayisi = 20 },
            StajBilgisi = new StajBilgisi
            {
                StajBaslangic = new DateTime(2027, 7, 5), StajBitis = new DateTime(2027, 8, 13), IsyeriAdresi = "Teknopark",
                CalisilanGunler = new() { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday }
            }
        };
        var b = GoogleFormGonderimService.BasvuruOlustur(belge, ResmiTatilTakvimi.Olustur(Array.Empty<DateOnly>()));

        Assert.Equal(29, b.StajGunSayisi);
        Assert.Equal("Ev", b.Adres);
        Assert.Equal("Teknopark", b.IsyeriAdresi);
        Assert.Equal("2", b.SaglikYardimiStatusu); // Ek-17 notu: işaretlenen rakam
        Assert.Equal(20, b.OncekiStajGunSayisi);
    }

    [Fact]
    public void Belgeden_okunan_gun_sayisi_oncelikli()
    {
        var belge = new Document
        {
            Student = new Student("o", "o@x.com", "h"),
            StajBilgisi = new StajBilgisi { StajBaslangic = new DateTime(2027, 7, 5), StajBitis = new DateTime(2027, 8, 13), CalisilanGunler = new() { DayOfWeek.Monday } },
            OkunanAlanlar = new List<OkunanAlan> { new() { AlanAdi = Ek16Alanlari.StajGunSayisi, Deger = "29" } }
        };
        Assert.Equal(29, GoogleFormGonderimService.BasvuruOlustur(belge, ResmiTatilTakvimi.Olustur(Array.Empty<DateOnly>())).StajGunSayisi);
    }
}
