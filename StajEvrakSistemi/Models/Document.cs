namespace StajEvrakSistemi.Models;

/// <summary>
/// Öğrencinin yüklediği Ek-16 belgesi.
/// Durum dışarıdan atanamaz; yalnızca aşağıdaki metotlarla değişir (kapsülleme).
/// </summary>
public class Document
{
    public int Id { get; set; }
    public int StudentId { get; set; }
    public Student? Student { get; set; }
    public string DosyaYolu { get; set; } = string.Empty;
    public DosyaTuru DosyaTuru { get; set; }
    public DocumentDurum Durum { get; private set; } = DocumentDurum.Yuklendi;
    public DateTime YuklenmeTarihi { get; set; } = DateTime.UtcNow;

    // Öğrencinin belgeyi sonradan değiştirmesi (onaylanmış olsa bile, Tamamlandı hariç)
    public int DegisiklikSayisi { get; private set; }
    public DateTime? SonDegisiklikTarihi { get; private set; }
    public string? DegisiklikNedeni { get; private set; }

    /// <summary>Belge bir kez Onaylandı olduktan sonra değiştirildiyse admin bunu ayrıca görür.</summary>
    public bool OnaydanSonraDegisti { get; private set; }

    // Gereksinim 4.6: Tamamlandı olunca bilgiler öğrencinin Google Form'una gönderilir
    public bool GoogleFormGonderildi { get; private set; }
    public string? GoogleFormDurumu { get; private set; }
    public DateTime? GoogleFormTarihi { get; private set; }

    /// <summary>
    /// Eşzamanlılık damgası: belgenin durumu ya da dosyası her değiştiğinde yenilenir. İki admin aynı belgeyi
    /// aynı anda tamamlamaya çalışırsa ikincinin kaydı "belge bu sırada değişti" hatası alır (AppDbContext'te concurrency token).
    /// </summary>
    public Guid Surum { get; private set; } = Guid.NewGuid();

    /// <summary>Belge arka plan kuyruğunda okunmayı bekliyor (OCR / karşılaştırma henüz bitmedi).</summary>
    public bool IslemBekliyor { get; private set; }

    /// <summary>Belge okunmak üzere kuyruğa alındı.</summary>
    public void IslemeAl() => IslemBekliyor = true;

    /// <summary>Okuma ve karşılaştırma bitti (sonuç ne olursa olsun).</summary>
    public void IslemBitti() => IslemBekliyor = false;

    /// <summary>Tamamlandı belgenin Google Form gönderimi kuyruğa alındı.</summary>
    public void GoogleFormSirayaAl()
    {
        GoogleFormGonderildi = false;
        GoogleFormDurumu = GoogleFormSirada;
        GoogleFormTarihi = null;
    }

    public const string GoogleFormSirada = "Gönderim sırada";

    /// <summary>Geçici bir hatadan sonra kuyruk yeniden deneyecek; sonuç tarihi henüz yazılmaz.</summary>
    public void GoogleFormTekrarDenenecek(string mesaj)
    {
        GoogleFormGonderildi = false;
        GoogleFormDurumu = "Tekrar denenecek: " + mesaj;
        GoogleFormTarihi = null;
    }

    /// <summary>Gönderim kuyrukta ya da tekrar denenmeyi bekliyor (sonuç henüz yok).</summary>
    public bool GoogleFormBekliyorMu =>
        Durum == DocumentDurum.Tamamlandi && GoogleFormTarihi is null && GoogleFormDurumu is not null;

    public void GoogleFormSonucuKaydet(bool basarili, string mesaj)
    {
        GoogleFormGonderildi = basarili;
        GoogleFormDurumu = mesaj;
        GoogleFormTarihi = DateTime.UtcNow;
    }

    public StajBilgisi? StajBilgisi { get; set; }
    public List<OkunanAlan> OkunanAlanlar { get; set; } = new();
    public List<ValidationIssue> Hatalar { get; set; } = new();

    // Bölüm 5: hangi durumdan hangisine geçilebilir?
    private static readonly Dictionary<DocumentDurum, DocumentDurum[]> IzinliGecisler = new()
    {
        [DocumentDurum.Yuklendi] = new[] { DocumentDurum.Inceleniyor },
        [DocumentDurum.Inceleniyor] = new[] { DocumentDurum.HataliEksik, DocumentDurum.Onaylandi },
        [DocumentDurum.HataliEksik] = new[] { DocumentDurum.Inceleniyor },
        [DocumentDurum.Onaylandi] = new[] { DocumentDurum.Tamamlandi },
        [DocumentDurum.Tamamlandi] = Array.Empty<DocumentDurum>()
    };

    /// <summary>Sistem: yüklenen belgeyi kontrole alır.</summary>
    public void IncelemeyeAl()
    {
        if (Durum != DocumentDurum.Yuklendi)
        {
            throw new InvalidOperationException("Sadece yeni yüklenen belge incelemeye alınabilir.");
        }
        DurumDegistir(DocumentDurum.Inceleniyor);
    }

    /// <summary>Sistem: uyuşmazlık bulundu.</summary>
    public void HataliOlarakIsaretle() => DurumDegistir(DocumentDurum.HataliEksik);

    /// <summary>Sistem: uyuşmazlık yok, belge otomatik onaylanır.</summary>
    public void Onayla() => DurumDegistir(DocumentDurum.Onaylandi);

    /// <summary>Admin: onaylanmış belgeyi tamamlar.</summary>
    public void Tamamla() => DurumDegistir(DocumentDurum.Tamamlandi);

    /// <summary>Öğrenci formu düzelttikten sonra belge tekrar kontrole girer.</summary>
    public void YenidenKontrolEt()
    {
        if (Durum != DocumentDurum.HataliEksik)
        {
            throw new InvalidOperationException("Sadece Hatalı/Eksik belge yeniden kontrol edilebilir.");
        }
        DurumDegistir(DocumentDurum.Inceleniyor);
    }

    /// <summary>
    /// Öğrenci belgesini yeni bir dosyayla değiştirir. Onaylandı belge de değiştirilebilir;
    /// ancak yeni dosya otomatik kontrolden yeniden geçer ve Tamamlandı olması için admin onayı (2. onay) gerekir.
    /// Tamamlandı belge öğrenci tarafından değiştirilemez.
    /// </summary>
    public void DosyaDegistir(string yeniYol, DosyaTuru yeniTur, string neden)
    {
        if (Durum == DocumentDurum.Tamamlandi)
        {
            throw new InvalidOperationException("Tamamlanmış belge değiştirilemez; değişiklik için admin ile iletişime geçin.");
        }

        if (Durum == DocumentDurum.Onaylandi)
        {
            OnaydanSonraDegisti = true;
        }

        DosyaYolu = yeniYol;
        DosyaTuru = yeniTur;
        DegisiklikSayisi++;
        SonDegisiklikTarihi = DateTime.UtcNow;
        DegisiklikNedeni = neden;
        Durum = DocumentDurum.Inceleniyor; // yeni dosya yeniden kontrol edilecek
        Surum = Guid.NewGuid();
    }

    /// <summary>Tamamlandı belgeyi yalnızca Admin değiştirebilir / silebilir.</summary>
    public bool DegistirilebilirMi(UserRole rol)
    {
        return Durum != DocumentDurum.Tamamlandi || rol == UserRole.Admin;
    }

    /// <summary>
    /// Admin'in elle durum düzeltmesi. Geçiş kurallarına bağlı değildir
    /// (hocanın cevabı: admin tamamlanmış belgeyi de güncelleyebilir).
    /// </summary>
    public void DurumAta(DocumentDurum yeni, UserRole yapanRol)
    {
        if (yapanRol != UserRole.Admin)
        {
            throw new UnauthorizedAccessException("Durumu elle sadece Admin değiştirebilir.");
        }
        Durum = yeni;
        Surum = Guid.NewGuid();
    }

    private void DurumDegistir(DocumentDurum yeni)
    {
        if (!IzinliGecisler[Durum].Contains(yeni))
        {
            throw new InvalidOperationException($"\"{Durum.GorunenAd()}\" durumundaki belge \"{yeni.GorunenAd()}\" durumuna geçirilemez.");
        }
        Durum = yeni;
        Surum = Guid.NewGuid();
    }
}
