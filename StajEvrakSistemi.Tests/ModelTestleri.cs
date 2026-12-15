using StajEvrakSistemi.Models;

namespace StajEvrakSistemi.Tests;

/// <summary>Bölüm 5 durum geçişleri ve hesap kuralları (kilitleme, şifre, pasif yapma).</summary>
public class ModelTestleri
{
    private static Document YeniBelge() => new() { StudentId = 1, DosyaYolu = "x.pdf", DosyaTuru = DosyaTuru.Pdf };

    [Fact]
    public void Belge_normal_akista_tamamlanir()
    {
        var b = YeniBelge();
        b.IncelemeyeAl();
        b.Onayla();
        b.Tamamla();
        Assert.Equal(DocumentDurum.Tamamlandi, b.Durum);
    }

    [Fact]
    public void Onaylanmamis_belge_tamamlanamaz()
    {
        var b = YeniBelge();
        b.IncelemeyeAl();
        b.HataliOlarakIsaretle();
        Assert.Throws<InvalidOperationException>(() => b.Tamamla());
    }

    [Fact]
    public void Tamamlanan_belgenin_dosyasi_degistirilemez_ama_onaylanan_degistirilir()
    {
        var b = YeniBelge();
        b.IncelemeyeAl();
        b.Onayla();
        b.DosyaDegistir("y.pdf", DosyaTuru.Pdf, "yanlış dosya");
        Assert.Equal(DocumentDurum.Inceleniyor, b.Durum);
        Assert.True(b.OnaydanSonraDegisti);

        b.Onayla();
        b.Tamamla();
        Assert.Throws<InvalidOperationException>(() => b.DosyaDegistir("z.pdf", DosyaTuru.Pdf, "x"));
        Assert.False(b.DegistirilebilirMi(UserRole.Student));
        Assert.True(b.DegistirilebilirMi(UserRole.Admin));
    }

    [Fact]
    public void Durumu_elle_sadece_admin_degistirir()
    {
        var b = YeniBelge();
        Assert.Throws<UnauthorizedAccessException>(() => b.DurumAta(DocumentDurum.Onaylandi, UserRole.Student));
        b.DurumAta(DocumentDurum.Onaylandi, UserRole.Admin);
        Assert.Equal(DocumentDurum.Onaylandi, b.Durum);
    }

    [Fact]
    public void Her_durum_degisikliginde_surum_yenilenir()
    {
        // Eşzamanlılık: iki admin aynı belgeyi değiştirirse ikincisinin eski sürümü tutmaz
        var b = YeniBelge();
        var ilk = b.Surum;
        b.IncelemeyeAl();
        var ikinci = b.Surum;
        b.DurumAta(DocumentDurum.Onaylandi, UserRole.Admin);
        Assert.NotEqual(ilk, ikinci);
        Assert.NotEqual(ikinci, b.Surum);
    }

    [Fact]
    public void Google_Form_sirada_ve_sonuc_durumlari()
    {
        var b = YeniBelge();
        b.DurumAta(DocumentDurum.Tamamlandi, UserRole.Admin);
        b.GoogleFormSirayaAl();
        Assert.True(b.GoogleFormBekliyorMu);

        b.GoogleFormTekrarDenenecek("zaman aşımı");
        Assert.True(b.GoogleFormBekliyorMu);

        b.GoogleFormSonucuKaydet(true, "gönderildi");
        Assert.False(b.GoogleFormBekliyorMu);
        Assert.True(b.GoogleFormGonderildi);
    }

    [Fact]
    public void Bes_hatali_denemede_hesap_kilitlenir_basarili_giriste_sayac_sifirlanir()
    {
        var u = new Student("ali", "ali@x.com", "hash");
        for (var i = 0; i < User.MaxHataliGiris - 1; i++) u.HataliGirisKaydet();
        Assert.False(u.KilitliMi());

        u.HataliGirisKaydet();
        Assert.True(u.KilitliMi());

        u.SayaciSifirla();
        Assert.False(u.KilitliMi());
        Assert.Equal(0, u.HataliGirisSayisi);
    }

    [Fact]
    public void Sifre_degisince_ve_pasif_yapilinca_guvenlik_damgasi_degisir()
    {
        var a = new Admin("yonetici", "y@x.com", "eski");
        a.SifreDegistirmeyeZorla();
        var damga = a.GuvenlikDamgasi;

        a.SifreDegistir("yeni");
        Assert.NotEqual(damga, a.GuvenlikDamgasi);   // diğer oturumlar düşer
        Assert.False(a.SifreDegistirmeli);
        Assert.Equal("yeni", a.SifreHash);

        damga = a.GuvenlikDamgasi;
        a.PasifYap();
        Assert.False(a.AktifMi);
        Assert.NotEqual(damga, a.GuvenlikDamgasi);

        a.AktifYap();
        Assert.True(a.AktifMi);
    }

    [Theory]
    [InlineData("T.C.", false)]
    [InlineData("TC", false)]
    [InlineData("Türkiye", false)]
    [InlineData("Azerbaycan", true)]
    [InlineData("", false)]
    public void Yabanci_uyruk_tespiti(string uyruk, bool yabanci)
    {
        Assert.Equal(yabanci, Student.YabanciUyrukMu(uyruk));
    }
}
