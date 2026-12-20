using StajEvrakSistemi.Readers;

namespace StajEvrakSistemi.Tests;

/// <summary>
/// El yazısı (HTR) desteği:
///  - Gemini cevabının çözülmesi (ağa çıkmadan),
///  - el yazısı sonucunun Tesseract sonucuyla birleştirilmesi,
///  - tabletle doldurulmuş PDF'te (el yazısı sayfanın üstündeki notta) sayfanın OCR yoluna verilmesi.
/// </summary>
public class ElYazisiTestleri
{
    [Fact]
    public void Gemini_cevabi_alan_sozlugune_cevrilir()
    {
        const string cevap = """
            {"candidates":[{"content":{"parts":[{"text":"```json\n{\"TcKimlikNo\":\"51568084222\",\"AdSoyad\":\"Rümeysa  Gezer\",\"MuhendisSayisi\":3,\"SaglikYardimiStatusu\":\"1,2,3\",\"Uydurma\":\"x\",\"IsverenImzaKase\":\"var\"}\n```"}],"role":"model"}}]}
            """;

        var alanlar = GeminiElYazisiOkuyucu.YanitiCoz(cevap);

        Assert.Equal("51568084222", alanlar[Ek16Alanlari.TcKimlikNo]);
        Assert.Equal("Rümeysa Gezer", alanlar[Ek16Alanlari.AdSoyad]);       // boşluklar sadeleşir
        Assert.Equal("3", alanlar[Ek16Alanlari.MuhendisSayisi]);            // sayı da metne çevrilir
        Assert.Equal("1,2,3", alanlar[Ek16Alanlari.SaglikYardimiStatusu]);
        Assert.False(alanlar.ContainsKey("Uydurma"));                       // bilinmeyen anahtar atılır
        Assert.False(alanlar.ContainsKey(Ek16Alanlari.IsverenImzaKase));    // imza / kaşe piksel analizinde kalır
    }

    [Fact]
    public void Bos_ya_da_bozuk_cevap_bos_sozluk_verir()
    {
        Assert.Empty(GeminiElYazisiOkuyucu.YanitiCoz("""{"candidates":[]}"""));
        Assert.Empty(GeminiElYazisiOkuyucu.AlanlariCoz("bu bir json değil"));
    }

    [Fact]
    public void El_yazisi_sonucu_bos_olmayan_metin_alanlarinin_yerine_gecer()
    {
        var alanlar = new Dictionary<string, string>
        {
            [Ek16Alanlari.AdSoyad] = "Oimeyse Cazefr",          // Tesseract'ın el yazısından okuduğu
            [Ek16Alanlari.Bolum] = "Yazılım Mühendisliği",
            [Ek16Alanlari.IsverenImzaKase] = "[kaşe/imza görseli]",
            [Ek16Alanlari.SaglikYardimiStatusu] = "2"
        };
        var elYazisi = new Dictionary<string, string>
        {
            [Ek16Alanlari.AdSoyad] = "Rümeysa Gezer",
            [Ek16Alanlari.Bolum] = "",                          // boş: Tesseract değeri korunur
            [Ek16Alanlari.IsverenImzaKase] = "",                // imza alanına dokunulmaz
            [Ek16Alanlari.SaglikYardimiStatusu] = "iki"         // biçimsiz: alınmaz
        };

        Ek16FormOkuyucu.ElYazisiIleTamamla(alanlar, elYazisi);

        Assert.Equal("Rümeysa Gezer", alanlar[Ek16Alanlari.AdSoyad]);
        Assert.Equal("Yazılım Mühendisliği", alanlar[Ek16Alanlari.Bolum]);
        Assert.Equal("[kaşe/imza görseli]", alanlar[Ek16Alanlari.IsverenImzaKase]);
        Assert.Equal("2", alanlar[Ek16Alanlari.SaglikYardimiStatusu]);
    }

    /// <summary>Sahte el yazısı okuyucu: ağa çıkmaz, sabit sonuç verir.</summary>
    private sealed class SahteElYazisi : IElYazisiOkuyucu
    {
        public int CagrilmaSayisi { get; private set; }
        public bool EtkinMi => true;

        public Dictionary<string, string> Oku(byte[] goruntu)
        {
            CagrilmaSayisi++;
            Assert.True(goruntu.Length > 10_000, "sayfa resmi gelmeli");
            return new() { [Ek16Alanlari.TcKimlikNo] = "51568084222", [Ek16Alanlari.AdSoyad] = "Rümeysa Gezer" };
        }
    }

    [Fact]
    public void Tabletle_doldurulmus_pdf_ocr_yoluna_verilir_ve_el_yazisi_okunur()
    {
        var yol = Path.Combine(TestYardimcilari.TestVerileri(), "Ek16", "ElYazisi", "Ek16_el_yazisi_tablet.pdf");
        var elYazisi = new SahteElYazisi();
        var okuyucu = new PdfReader(new OcrReader(new TesseractOcrMotoru(Microsoft.Extensions.Logging.Abstractions.NullLogger<TesseractOcrMotoru>.Instance), elYazisi));

        var alanlar = okuyucu.Oku(yol);

        Assert.Equal(1, elYazisi.CagrilmaSayisi);
        Assert.Equal("OCR", alanlar[Ek16Alanlari.OkumaYontemi]);           // not katmanı resme çevrilip OCR'dan geçti
        Assert.Equal("51568084222", alanlar[Ek16Alanlari.TcKimlikNo]);
        Assert.Equal("Rümeysa Gezer", alanlar[Ek16Alanlari.AdSoyad]);
        Assert.False(string.IsNullOrWhiteSpace(alanlar.GetValueOrDefault(Ek16Alanlari.IsverenImzaKase)),
            "işveren imzası not katmanında; resme çevrilince bulunmalı");
    }

    [Fact]
    public void Metinli_pdf_el_yazisi_okuyucuya_gitmez()
    {
        var yol = Path.Combine(TestYardimcilari.TestVerileri(), "Ek16", "Ek16_01_Ahmet_Yilmaz.pdf");
        var elYazisi = new SahteElYazisi();
        var alanlar = new PdfReader(new OcrReader(new TesseractOcrMotoru(Microsoft.Extensions.Logging.Abstractions.NullLogger<TesseractOcrMotoru>.Instance), elYazisi)).Oku(yol);

        Assert.Equal(0, elYazisi.CagrilmaSayisi);
        Assert.Equal("Metin", alanlar[Ek16Alanlari.OkumaYontemi]);
    }
}
