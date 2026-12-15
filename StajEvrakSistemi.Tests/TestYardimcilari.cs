using System.Text.Json;
using StajEvrakSistemi.Models;

namespace StajEvrakSistemi.Tests;

/// <summary>Testlerin ortak yardımcıları: depo klasörünü bulma, senaryoları okuma.</summary>
public static class TestYardimcilari
{
    /// <summary>Çalışma klasöründen yukarı çıkarak depodaki TestVerileri klasörünü bulur.</summary>
    public static string TestVerileri()
    {
        var klasor = new DirectoryInfo(AppContext.BaseDirectory);
        while (klasor is not null && !Directory.Exists(Path.Combine(klasor.FullName, "TestVerileri")))
        {
            klasor = klasor.Parent;
        }
        return klasor is null
            ? throw new DirectoryNotFoundException("TestVerileri klasörü bulunamadı")
            : Path.Combine(klasor.FullName, "TestVerileri");
    }

    public record Senaryo(string Ad, Student Ogrenci, StajBilgisi Staj, DocumentDurum BeklenenDurum, string[] HataliAlanlar)
    {
        public override string ToString() => Ad; // Test Explorer'da senaryo adı görünsün
    }

    private static readonly Lazy<List<Senaryo>> Senaryolar = new(() =>
    {
        using var js = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Senaryolar.json")));
        var liste = new List<Senaryo>();
        foreach (var s in js.RootElement.EnumerateArray())
        {
            var d = s.GetProperty("dogru");
            var i = s.GetProperty("isyeri");
            string G(string k) => d.GetProperty(k).ToString();

            var ogrenci = new Student("ogrenci", G("Email"), "hash")
            {
                AdSoyad = G("AdSoyad"), TcKimlikNo = G("TcKimlikNo"), Uyruk = G("Uyruk"), OgrenciNo = G("OgrenciNo"),
                DogumTarihi = DateTime.Parse(G("DogumTarihi")), Adres = G("Adres"), Bolum = G("Bolum"), Telefon = G("Telefon"),
                SaglikYardimiStatusu = G("SaglikYardimiStatusu"), OncekiStajGunSayisi = int.Parse(G("OncekiStajGunSayisi"))
            };
            var staj = new StajBilgisi
            {
                Ek16TeslimYili = "2026-2027 Bahar",
                StajBaslangic = new DateTime(2027, 7, 5),
                StajBitis = new DateTime(2027, 8, 13),
                CalisilanGunler = new() { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday },
                IsyeriAdi = i.GetProperty("adi").GetString()!,
                IsyeriAdresi = i.GetProperty("adres").GetString()!,
                IsyeriTelefon = i.GetProperty("tel").GetString()!,
                IsyeriEmail = i.GetProperty("email").GetString()!,
                MuhendisSayisi = i.GetProperty("muhendis").GetInt32(),
                MuhendisBolumu = "Bilgisayar Mühendisliği"
            };
            liste.Add(new Senaryo(
                s.GetProperty("ad").GetString()!, ogrenci, staj,
                Enum.Parse<DocumentDurum>(s.GetProperty("beklenenDurum").GetString()!),
                s.GetProperty("hataliAlanlar").EnumerateArray().Select(x => x.GetString()!).ToArray()));
        }
        return liste;
    });

    public static IReadOnlyList<Senaryo> TumSenaryolar => Senaryolar.Value;
}
