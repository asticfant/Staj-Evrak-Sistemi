using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StajEvrakSistemi.Data;
using StajEvrakSistemi.Models;
using StajEvrakSistemi.Services;

namespace StajEvrakSistemi.Controllers;

/// <summary>
/// Yüklenen belge dosyasını gösterir. Dosyalar wwwroot dışında saklandığı için doğrudan adresle açılamaz;
/// buradan yalnızca adminler ve belgenin sahibi öğrenci açabilir. Admin açışı işlem kaydına yazılır (kişisel veri erişimi).
/// </summary>
[Authorize]
// Kişisel veri içeren dosya tarayıcı önbelleğine yazılmasın: ortak bilgisayarda çıkış yapıldıktan sonra
// (ya da aynı tarayıcıda başka hesapla) önbellekten açılamasın
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class BelgeController : Controller
{
    private readonly AppDbContext _db;
    private readonly AuthService _auth;
    private readonly IDosyaDeposu _depo;
    private readonly AdminLogService _islemKaydi;

    public BelgeController(AppDbContext db, AuthService auth, IDosyaDeposu depo, AdminLogService islemKaydi)
    {
        _db = db;
        _auth = auth;
        _depo = depo;
        _islemKaydi = islemKaydi;
    }

    /// <summary>PDF ve resimler tarayıcıda açılır, Word dosyaları indirilir.</summary>
    [HttpGet]
    public async Task<IActionResult> Dosya(int id)
    {
        var kullanici = await _auth.AktifKullaniciGetir();
        var belge = await _db.Documents.Include(d => d.Student).FirstOrDefaultAsync(d => d.Id == id);

        // Başkasının belgesi için "yok" denir: belge numaralarını deneyerek varlık öğrenilemesin
        if (kullanici is null || belge is null || (kullanici is not Admin && belge.StudentId != kullanici.Id))
        {
            return NotFound();
        }

        var yol = _depo.TamYol(belge.DosyaYolu);
        if (!System.IO.File.Exists(yol))
        {
            return NotFound();
        }

        if (kullanici is Admin admin)
        {
            await _islemKaydi.KaydetAsync(admin, AdminIslemTuru.BelgeDosyasiAcildi, belge,
                belge.DosyaTuru.ToString().ToUpperInvariant());
        }

        var (icerikTuru, tarayicidaAcilir) = DosyaDeposu.IcerikTuru(belge.DosyaTuru);
        var ad = $"Ek16_{belge.Student?.OgrenciNo ?? belge.Id.ToString()}{Path.GetExtension(yol)}";
        return tarayicidaAcilir
            ? PhysicalFile(yol, icerikTuru, enableRangeProcessing: true)   // inline
            : PhysicalFile(yol, icerikTuru, ad);                            // indirilir
    }
}
