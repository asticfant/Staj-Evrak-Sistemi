using StajEvrakSistemi.Models;
using StajEvrakSistemi.Readers;
using StajEvrakSistemi.Services;

namespace StajEvrakSistemi.Tests;

/// <summary>
/// TestVerileri/Ek16 klasöründeki 10 senaryo: belge okunur (Word ve PDF), öğrencinin girdiği bilgilerle karşılaştırılır,
/// Bölüm 6 kuralları uygulanır; sonuç ve hatalı bulunan alanlar TestVerileri/Ek16/README.md'deki tabloyla aynı olmalı.
/// </summary>
public class Ek16SenaryoTestleri
{
    private static readonly ComparisonService Karsilastirma = new(null!); // FormIleKarsilastir veritabanı kullanmaz

    private static readonly KuralDenetimi Kurallar = new(
        new IBelgeKurali[] { new ZorunluAlanKurali(), new IletisimKurali(), new KimlikKurali(), new TarihKurali(), new OnayKurali(), new MuhendisKurali() },
        ResmiTatilTakvimi.Olustur(new[] { "2027-03-09", "2027-03-10", "2027-03-11", "2027-05-16", "2027-05-17", "2027-05-18", "2027-05-19" }
            .Select(DateOnly.Parse)));

    public static IEnumerable<object[]> Senaryolar() =>
        TestYardimcilari.TumSenaryolar.SelectMany(s => new[] { new object[] { s, "docx" }, new object[] { s, "pdf" } });

    [Theory]
    [MemberData(nameof(Senaryolar))]
    public void Senaryo_beklenen_sonucu_verir(TestYardimcilari.Senaryo senaryo, string uzanti)
    {
        var yol = Path.Combine(TestYardimcilari.TestVerileri(), "Ek16", $"Ek16_{senaryo.Ad}.{uzanti}");
        IDocumentReader okuyucu = uzanti == "docx" ? new DocxReader() : new PdfReader(null!); // metinli PDF: OCR gerekmez

        var alanlar = okuyucu.Oku(yol);
        var okunan = alanlar.Select(a => new OkunanAlan { AlanAdi = a.Key, Deger = a.Value }).ToList();
        var (bulgular, hatali) = BelgeIslemeService.Degerlendir(Karsilastirma, Kurallar, alanlar,
            senaryo.Ogrenci, senaryo.Staj, okunan, new DateTime(2026, 12, 2));

        var engelleyenler = bulgular
            .Where(b => b.Tur is IssueTuru.Uyusmazlik or IssueTuru.BosAlan or IssueTuru.FormatHatasi)
            .Select(b => b.AlanAdi)
            .ToHashSet();

        Assert.Equal(senaryo.BeklenenDurum == DocumentDurum.HataliEksik, hatali);
        foreach (var alan in senaryo.HataliAlanlar)
        {
            Assert.Contains(alan, engelleyenler);
        }
    }

    [Fact]
    public void Word_ve_PDF_ayni_alanlari_okur()
    {
        var klasor = Path.Combine(TestYardimcilari.TestVerileri(), "Ek16");
        var docx = new DocxReader().Oku(Path.Combine(klasor, "Ek16_01_Ahmet_Yilmaz.docx"));
        var pdf = new PdfReader(null!).Oku(Path.Combine(klasor, "Ek16_01_Ahmet_Yilmaz.pdf"));

        foreach (var alan in new[] { Ek16Alanlari.TcKimlikNo, Ek16Alanlari.AdSoyad, Ek16Alanlari.OgrenciNo, Ek16Alanlari.StajBaslangic,
                     Ek16Alanlari.StajBitis, Ek16Alanlari.StajGunSayisi, Ek16Alanlari.IsyeriAdi, Ek16Alanlari.SaglikYardimiStatusu })
        {
            Assert.Equal(docx[alan], pdf[alan]);
        }
        Assert.Equal("15263478916", docx[Ek16Alanlari.TcKimlikNo]);
        Assert.Equal("29", docx[Ek16Alanlari.StajGunSayisi]);
    }
}
