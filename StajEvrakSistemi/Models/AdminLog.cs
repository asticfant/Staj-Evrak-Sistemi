namespace StajEvrakSistemi.Models;

/// <summary>
/// Bir adminin yaptığı işlemin kaydı (denetim izi): kim, ne zaman, hangi belgeye, ne yaptı.
/// Admin'e ve belgeye FK ile bağlı değil: belge silinse ya da ileride admin pasif yapılsa da kayıt kalır.
/// Bu yüzden admin kullanıcı adı ve belgenin özeti (öğrenci no + ad soyad) kayıt anında kopyalanır.
/// </summary>
public class AdminLog
{
    public int Id { get; set; }
    public int AdminId { get; set; }
    public string AdminKullaniciAdi { get; set; } = string.Empty;
    public AdminIslemTuru Islem { get; set; }

    /// <summary>İşlem bir belgeyle ilgiliyse belgenin Id'si (belge silinmiş olabilir).</summary>
    public int? DocumentId { get; set; }

    /// <summary>Kayıt anındaki "öğrenci no – ad soyad"; belge silinince de okunabilsin diye.</summary>
    public string? BelgeOzeti { get; set; }

    /// <summary>Örn. "Onaylandı → Tamamlandı", Google Form sonucu, indirilen listenin bölümü.</summary>
    public string? Aciklama { get; set; }

    public DateTime Tarih { get; set; } = DateTime.UtcNow;
}
