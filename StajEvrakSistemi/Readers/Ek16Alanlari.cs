namespace StajEvrakSistemi.Readers;

/// <summary>
/// Okuyucular ve ComparisonService arasındaki ortak alan adları.
/// Okuyucu sözlüğe bu anahtarlarla yazar, karşılaştırma bu anahtarlarla okur.
/// Liste resmi Ek-16 formundaki (TestVerileri/Ek16/Ek16_Sablon.docx) dört bölüme göre düzenlendi.
/// </summary>
public static class Ek16Alanlari
{
    // ---- 1) ÖĞRENCİNİN ----
    public const string TcKimlikNo = "TcKimlikNo";             // "T.C. KİMLİK NO / UYRUĞU" hücresinin '/' öncesi
    public const string Uyruk = "Uyruk";                       // aynı hücrenin '/' sonrası
    public const string Bolum = "Bolum";
    public const string AdSoyad = "AdSoyad";
    public const string OncekiStajGunSayisi = "OncekiStajGunSayisi";
    public const string DogumTarihi = "DogumTarihi";
    public const string Ek16TeslimYili = "Ek16TeslimYili";     // formdaki adı: "ÖĞRETİM YILI" (örn. 2026-2027 Bahar)
    public const string OgrenciNo = "OgrenciNo";
    public const string Email = "Email";                       // "E-POSTA ADRESİ / TELEFON NO" hücresinin e-posta kısmı
    public const string Telefon = "Telefon";                   // aynı hücrenin telefon kısmı
    public const string Adres = "Adres";                       // "İKAMETGÂH ADRESİ"
    public const string SaglikYardimiStatusu = "SaglikYardimiStatusu"; // işaretli kutunun numarası (1-6)

    // ---- 2) STAJ YAPILAN YERİN ----
    public const string IsyeriAdi = "IsyeriAdi";
    public const string HizmetAlani = "HizmetAlani";
    public const string IsyeriTelefon = "IsyeriTelefon";
    public const string IsyeriFax = "IsyeriFax";               // boş olabilir (6.1)
    public const string IsyeriEmail = "IsyeriEmail";
    public const string IsyeriWeb = "IsyeriWeb";
    public const string MuhendisSayisi = "MuhendisSayisi";
    public const string IsyeriAdresi = "IsyeriAdresi";
    public const string YurtdisiStaji = "YurtdisiStaji";       // E / H
    public const string StajBaslangic = "StajBaslangic";
    public const string StajBitis = "StajBitis";
    public const string StajGunSayisi = "StajGunSayisi";
    public const string HaftaSonuCalisiliyor = "HaftaSonuCalisiliyor"; // E / H
    public const string CalisanSayisi = "CalisanSayisi";
    public const string UcretAliyor = "UcretAliyor";           // E / H

    // Formda yok, öğrenci staj formunda girer (6.5: mühendis sayısı 5'ten azsa sorulur)
    public const string MuhendisBolumu = "MuhendisBolumu";

    // ---- 3) İŞVEREN VEYA YETKİLİNİN ----
    public const string IsverenAdSoyad = "IsverenAdSoyad";
    public const string IsverenGorev = "IsverenGorev";
    public const string IsverenEmail = "IsverenEmail";
    public const string IsverenTelefon = "IsverenTelefon";
    public const string IsverenImzaKase = "IsverenImzaKase";   // dolu olmalı (6.4)

    // ---- Okuma bilgisi (formda yok) ----
    /// <summary>"Metin" (Word / metin içeren PDF) ya da "OCR" (taranmış belge).</summary>
    public const string OkumaYontemi = "OkumaYontemi";

    // ---- 4) ONAYLAR ----  (ikisi de BOŞ olmalı, 6.4)
    public const string OgrenciOnayi = "OgrenciOnayi";
    public const string DanismanOnayi = "DanismanOnayi";
}
