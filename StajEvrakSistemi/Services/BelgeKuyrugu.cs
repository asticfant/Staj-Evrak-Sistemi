using System.Threading.Channels;
using Microsoft.EntityFrameworkCore;
using StajEvrakSistemi.Data;
using StajEvrakSistemi.Models;

namespace StajEvrakSistemi.Services;

public enum KuyrukIsTuru
{
    /// <summary>Belgeyi oku (Word / PDF / OCR), karşılaştır, kuralları denetle, durumu belirle</summary>
    BelgeIsle,

    /// <summary>Tamamlanan belgenin bilgilerini öğrencinin Google Form'una gönder</summary>
    GoogleFormGonder
}

/// <param name="AdminId">Google Form gönderimini başlatan admin (işlem kaydı için); sistem başlattıysa null</param>
/// <param name="Deneme">Kaçıncı deneme (geçici Google hatalarında tekrar denenir)</param>
public sealed record KuyrukIsi(KuyrukIsTuru Tur, int DocumentId, int? AdminId = null, int Deneme = 1);

/// <summary>
/// Uzun süren işlerin kuyruğu. İstek (yükleme / tamamlama) işi kuyruğa bırakıp hemen döner;
/// <see cref="BelgeKuyruguIsleyici"/> arka planda sırayla işler. Böylece öğrenci OCR'ı, admin Google'ı beklemez.
/// </summary>
public interface IBelgeKuyrugu
{
    void Ekle(KuyrukIsi isi);
    ValueTask<KuyrukIsi> AlAsync(CancellationToken ct);
}

public class BelgeKuyrugu : IBelgeKuyrugu
{
    private readonly Channel<KuyrukIsi> _kanal = Channel.CreateUnbounded<KuyrukIsi>(
        new UnboundedChannelOptions { SingleReader = true });

    public void Ekle(KuyrukIsi isi) => _kanal.Writer.TryWrite(isi);

    public ValueTask<KuyrukIsi> AlAsync(CancellationToken ct) => _kanal.Reader.ReadAsync(ct);
}

/// <summary>
/// Kuyruktaki işleri tek tek yapan arka plan servisi.
/// - Açılışta yarım kalanları (uygulama kapanırken okunmayı / gönderilmeyi bekleyenler) yeniden kuyruğa alır.
/// - Google Form geçici bir hatayla (zaman aşımı, bağlantı, 5xx) başarısız olursa 30 sn ve 2 dk sonra tekrar dener.
/// - İşler sırayla yapılır: OCR motoru (Tesseract) aynı anda tek belge okur.
/// </summary>
public class BelgeKuyruguIsleyici : BackgroundService
{
    public const int EnFazlaDeneme = 3;

    private readonly IBelgeKuyrugu _kuyruk;
    private readonly IServiceScopeFactory _kapsamlar;
    private readonly ILogger<BelgeKuyruguIsleyici> _log;

    public BelgeKuyruguIsleyici(IBelgeKuyrugu kuyruk, IServiceScopeFactory kapsamlar, ILogger<BelgeKuyruguIsleyici> log)
    {
        _kuyruk = kuyruk;
        _kapsamlar = kapsamlar;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken durdur)
    {
        await YarimKalanlariKuyrugaAl(durdur);

        while (!durdur.IsCancellationRequested)
        {
            KuyrukIsi isi;
            try
            {
                isi = await _kuyruk.AlAsync(durdur);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            try
            {
                await Yap(isi, durdur);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Bir işin hatası kuyruğu durdurmasın
                _log.LogError(ex, "Kuyruk işi başarısız: {Tur} belge {Belge}", isi.Tur, isi.DocumentId);
            }
        }
    }

    private async Task Yap(KuyrukIsi isi, CancellationToken durdur)
    {
        using var kapsam = _kapsamlar.CreateScope();
        var sp = kapsam.ServiceProvider;

        switch (isi.Tur)
        {
            case KuyrukIsTuru.BelgeIsle:
                try
                {
                    await sp.GetRequiredService<BelgeIslemeService>().Isle(isi.DocumentId);
                }
                catch (DbUpdateConcurrencyException) when (isi.Deneme < EnFazlaDeneme)
                {
                    // Okuma sürerken öğrenci / admin belgeyi değiştirdi: güncel haliyle baştan oku
                    _log.LogInformation("Belge {Belge} okunurken değişti, yeniden okunacak", isi.DocumentId);
                    _kuyruk.Ekle(isi with { Deneme = isi.Deneme + 1 });
                }
                break;

            case KuyrukIsTuru.GoogleFormGonder:
                var sonuc = await sp.GetRequiredService<GoogleFormGonderimService>()
                    .GonderAsync(isi.DocumentId, isi.AdminId, isi.Deneme, durdur);
                if (sonuc is { Basarili: false, TekrarDenenebilir: true } && isi.Deneme < EnFazlaDeneme)
                {
                    TekrarDene(isi, durdur);
                }
                break;
        }
    }

    /// <summary>30 sn, ardından 2 dk bekleyip işi yeniden kuyruğa koyar.</summary>
    private void TekrarDene(KuyrukIsi isi, CancellationToken durdur)
    {
        var bekleme = isi.Deneme == 1 ? TimeSpan.FromSeconds(30) : TimeSpan.FromMinutes(2);
        _log.LogInformation("Google Form belge {Belge} için {Bekleme} sonra tekrar denenecek (deneme {Deneme})",
            isi.DocumentId, bekleme, isi.Deneme + 1);

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(bekleme, durdur);
                _kuyruk.Ekle(isi with { Deneme = isi.Deneme + 1 });
            }
            catch (OperationCanceledException)
            {
                // uygulama kapanıyor; açılışta YarimKalanlariKuyrugaAl yeniden alır
            }
        }, durdur);
    }

    private async Task YarimKalanlariKuyrugaAl(CancellationToken durdur)
    {
        using var kapsam = _kapsamlar.CreateScope();
        var db = kapsam.ServiceProvider.GetRequiredService<AppDbContext>();

        var okunacaklar = await db.Documents
            .Where(d => d.IslemBekliyor)
            .Select(d => d.Id)
            .ToListAsync(durdur);

        var gonderilecekler = await db.Documents
            .Where(d => d.Durum == DocumentDurum.Tamamlandi && d.GoogleFormTarihi == null && d.GoogleFormDurumu != null)
            .Select(d => d.Id)
            .ToListAsync(durdur);

        foreach (var id in okunacaklar) _kuyruk.Ekle(new KuyrukIsi(KuyrukIsTuru.BelgeIsle, id));
        foreach (var id in gonderilecekler) _kuyruk.Ekle(new KuyrukIsi(KuyrukIsTuru.GoogleFormGonder, id));

        if (okunacaklar.Count + gonderilecekler.Count > 0)
        {
            _log.LogInformation("Açılışta yarım kalan {Okuma} okuma ve {Form} Google Form işi kuyruğa alındı",
                okunacaklar.Count, gonderilecekler.Count);
        }
    }
}
