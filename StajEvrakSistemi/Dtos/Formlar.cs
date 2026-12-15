using System.ComponentModel.DataAnnotations;

namespace StajEvrakSistemi.Dtos;

/// <summary>Giriş sayfasındaki form.</summary>
public class GirisFormu
{
    [Required(ErrorMessage = "Kullanıcı adı veya e-posta zorunludur")]
    public string KullaniciAdiVeyaEmail { get; set; } = string.Empty;

    [Required(ErrorMessage = "Şifre zorunludur")]
    [DataType(DataType.Password)]
    public string Sifre { get; set; } = string.Empty;
}

/// <summary>Kayıt ol sayfasındaki form.</summary>
public class KayitFormu
{
    [Required(ErrorMessage = "Kullanıcı adı zorunludur")]
    public string KullaniciAdi { get; set; } = string.Empty;

    [Required(ErrorMessage = "E-posta zorunludur")]
    [EmailAddress(ErrorMessage = "Geçerli bir e-posta girin")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Şifre zorunludur")]
    [DataType(DataType.Password)]
    public string Sifre { get; set; } = string.Empty;

    [Required(ErrorMessage = "Şifre tekrarı zorunludur")]
    [DataType(DataType.Password)]
    public string SifreTekrar { get; set; } = string.Empty;
}

/// <summary>Admin'in yeni admin hesabı açtığı form (Admin/Yoneticiler).</summary>
public class AdminFormu
{
    [Required(ErrorMessage = "Kullanıcı adı zorunludur")]
    public string KullaniciAdi { get; set; } = string.Empty;

    [Required(ErrorMessage = "E-posta zorunludur")]
    [EmailAddress(ErrorMessage = "Geçerli bir e-posta girin")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Şifre zorunludur")]
    [MinLength(8, ErrorMessage = "Admin şifresi en az 8 karakter olmalı")]
    [DataType(DataType.Password)]
    public string Sifre { get; set; } = string.Empty;

    [Required(ErrorMessage = "Şifre tekrarı zorunludur")]
    [Compare(nameof(Sifre), ErrorMessage = "Şifreler eşleşmiyor")]
    [DataType(DataType.Password)]
    public string SifreTekrar { get; set; } = string.Empty;

    /// <summary>İşlemi yapan adminin kendi şifresi (ikinci doğrulama).</summary>
    [Required(ErrorMessage = "Onay için kendi şifrenizi girin")]
    [DataType(DataType.Password)]
    public string MevcutSifre { get; set; } = string.Empty;
}

/// <summary>Kullanıcının kendi şifresini değiştirdiği form (Account/SifreDegistir).</summary>
public class SifreDegistirFormu
{
    [Required(ErrorMessage = "Mevcut şifrenizi girin")]
    [DataType(DataType.Password)]
    public string MevcutSifre { get; set; } = string.Empty;

    [Required(ErrorMessage = "Yeni şifre zorunludur")]
    [MinLength(8, ErrorMessage = "Yeni şifre en az 8 karakter olmalı")]
    [DataType(DataType.Password)]
    public string YeniSifre { get; set; } = string.Empty;

    [Required(ErrorMessage = "Yeni şifrenin tekrarı zorunludur")]
    [Compare(nameof(YeniSifre), ErrorMessage = "Şifreler eşleşmiyor")]
    [DataType(DataType.Password)]
    public string YeniSifreTekrar { get; set; } = string.Empty;
}

/// <summary>Öğrencinin belgesini yeni dosyayla değiştirmesi (Student/BelgeDegistir).</summary>
public class BelgeDegistirFormu
{
    public int DocumentId { get; set; }

    [Required(ErrorMessage = "Onay için şifrenizi girin")]
    [DataType(DataType.Password)]
    public string Sifre { get; set; } = string.Empty;

    [Required(ErrorMessage = "Değişiklik nedenini kısaca yazın")]
    [StringLength(300, ErrorMessage = "En fazla 300 karakter")]
    public string Neden { get; set; } = string.Empty;
}
