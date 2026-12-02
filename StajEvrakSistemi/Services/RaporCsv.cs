using System.Text;
using StajEvrakSistemi.Models;
using StajEvrakSistemi.Readers;

namespace StajEvrakSistemi.Services;

/// <summary>
/// Belge listesini CSV'ye çevirir. Türkçe Excel ayırıcı olarak noktalı virgül bekler; Türkçe karakterler
/// düzgün görünsün diye dosyanın başına UTF-8 imzası (BOM) eklenir.
/// </summary>
public static class RaporCsv
{
    public static byte[] Olustur(IEnumerable<Document> belgeler)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(";", "Öğrenci no", "Ad soyad", "Bölüm", "Yüklenme", "Dosya", "Durum",
            "Uyuşmazlık", "Boş alan", "Kural ihlali", "Uyarı", "Değişiklik sayısı", "Google Form", "İşyeri", "Staj başlangıç", "Staj bitiş"));

        foreach (var b in belgeler)
        {
            int Say(IssueTuru t) => b.Hatalar.Count(h => h.Tur == t);
            sb.AppendLine(string.Join(";",
                Alan(b.Student?.OgrenciNo), Alan(b.Student?.AdSoyad), Alan(b.Student?.Bolum),
                b.YuklenmeTarihi.ToLocalTime().ToString("dd.MM.yyyy HH:mm"), b.DosyaTuru.ToString().ToUpperInvariant(),
                b.Durum.GorunenAd(),
                Say(IssueTuru.Uyusmazlik), Say(IssueTuru.BosAlan), Say(IssueTuru.FormatHatasi), Say(IssueTuru.Uyari),
                b.DegisiklikSayisi,
                b.GoogleFormGonderildi ? "Gönderildi" : Alan(b.GoogleFormDurumu ?? "-"),
                Alan(b.StajBilgisi?.IsyeriAdi),
                b.StajBilgisi?.StajBaslangic.ToString("dd.MM.yyyy") ?? "",
                b.StajBilgisi?.StajBitis.ToString("dd.MM.yyyy") ?? ""));
        }

        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }

    /// <summary>Noktalı virgül, tırnak ya da satır sonu içeren değer tırnak içine alınır.</summary>
    private static string Alan(string? deger)
    {
        if (string.IsNullOrEmpty(deger)) return "";
        return deger.IndexOfAny(new[] { ';', '"', '\n', '\r' }) >= 0
            ? "\"" + deger.Replace("\"", "\"\"") + "\""
            : deger;
    }
}
