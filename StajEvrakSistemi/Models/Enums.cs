namespace StajEvrakSistemi.Models;

public enum UserRole
{
    Student,
    Admin
}

public enum DocumentDurum
{
    Yuklendi,
    Inceleniyor,
    HataliEksik,
    Onaylandi,
    Tamamlandi
}

/// <summary>Durumların kullanıcıya gösterilen adları (hata mesajlarında enum adı görünmesin diye).</summary>
public static class DocumentDurumAdlari
{
    public static string GorunenAd(this DocumentDurum durum) => durum switch
    {
        DocumentDurum.Yuklendi => "Yüklendi",
        DocumentDurum.Inceleniyor => "İnceleniyor",
        DocumentDurum.HataliEksik => "Hatalı / Eksik",
        DocumentDurum.Onaylandi => "Onaylandı",
        DocumentDurum.Tamamlandi => "Tamamlandı",
        _ => durum.ToString()
    };
}

public enum DosyaTuru
{
    Doc,
    Docx,
    Pdf,
    Jpeg,
    Png
}

public enum IssueTuru
{
    Uyusmazlik,
    Okunamadi,
    BosAlan,
    FormatHatasi,
    Uyari
}

/// <summary>Admin işlem kaydındaki (AdminLog) işlem türleri.</summary>
public enum AdminIslemTuru
{
    BelgeTamamlandi,
    DurumDegistirildi,
    BelgeSilindi,
    GoogleFormGonderildi,
    AdminOlusturuldu,
    VeriSetiYuklendi,
    Ek17Indirildi,
    CsvIndirildi,
    BelgeDosyasiAcildi,
    AdminPasifYapildi,
    AdminAktifYapildi
}

public static class AdminIslemAdlari
{
    public static string GorunenAd(this AdminIslemTuru islem) => islem switch
    {
        AdminIslemTuru.BelgeTamamlandi => "Belge tamamlandı",
        AdminIslemTuru.DurumDegistirildi => "Durum değiştirildi",
        AdminIslemTuru.BelgeSilindi => "Belge silindi",
        AdminIslemTuru.GoogleFormGonderildi => "Google Form'a gönderildi",
        AdminIslemTuru.AdminOlusturuldu => "Admin hesabı oluşturuldu",
        AdminIslemTuru.VeriSetiYuklendi => "Veri seti yüklendi",
        AdminIslemTuru.Ek17Indirildi => "Ek-17 indirildi",
        AdminIslemTuru.CsvIndirildi => "Belge listesi (CSV) indirildi",
        AdminIslemTuru.BelgeDosyasiAcildi => "Belge dosyası açıldı",
        AdminIslemTuru.AdminPasifYapildi => "Admin pasif yapıldı",
        AdminIslemTuru.AdminAktifYapildi => "Admin aktif yapıldı",
        _ => islem.ToString()
    };
}
