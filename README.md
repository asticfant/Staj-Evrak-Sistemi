# Staj Evrak Doğrulama ve Yönetim Sistemi

Programlama Laboratuvarı III – 2026-2027 Güz dönemi projesi.

Öğrencilerin Ek-16 staj başvuru belgesini yükleyip doğruladığı, adminin belgeleri incelediği web uygulaması.

## Teknolojiler
- ASP.NET Core MVC (.NET 10)
- Entity Framework Core + SQLite
- BCrypt (şifre hash), ClosedXML (Excel), PdfPig (PDF okuma), DocumentFormat.OpenXml (finalde Ek-17 üretimi)

## Çalıştırma
1. Projeyi Visual Studio ile aç (`StajEvrakSistemi/StajEvrakSistemi.slnx`).
2. Çalıştır (F5). Veritabanı (`stajevrak.db`) ilk açılışta kendiliğinden oluşur.
3. Varsayılan admin: `admin` / `Admin123!`

### Migration kuralı
- `Models` klasöründe değişiklik yapan kişi (Models sorumlusu) `Add-Migration <Ad>` komutunu çalıştırır ve `Migrations` klasörünü **aynı PR'da** gönderir.
- Diğerleri `Add-Migration` çalıştırmaz; sadece Pull yapıp F5'e basar.
- Herkes kendi migration'ını üretirse aynı tablolar için farklı migration'lar oluşur ve çakışır.

## Test verileri
`TestVerileri/` klasöründe:
- `Ek16/` – **resmi Ek-16 formu** (`Ek16_Sablon.docx`) ile doldurulmuş 10 senaryo, her biri `.docx` + `.pdf`.
  Hangi belgede hangi hatanın olduğu ve beklenen sonuçlar `TestVerileri/Ek16/README.md` içinde.
- `OgrenciVeriSeti.xlsx` – 40 öğrencilik veri seti (admin paneline yüklenir). İlk 10 satır Ek-16 senaryolarındaki
  öğrencilerin **doğru** bilgileri (öğrenci no 230000001–230000010); `Senaryolar` sayfası belgeleri özetler.
- `OgrenciVeriSeti_HataliTest.xlsx` – içe aktarma kontrollerini denemek için 8 hatalı satır (`TestNotu` sütunu hatayı açıklar)

Belgeler `Araclar/ek16_uret/` altındaki Python betikleriyle yeniden üretilebilir.

### Sunum için demo senaryosu
1. Admin (`admin` / `Admin123!`) → **Veri seti** → `OgrenciVeriSeti.xlsx` yükle (40 eklendi).
2. Admin → **Yöneticiler** → yeni admin hesabı aç (kendi şifreni tekrar girerek). Kayıt sayfası sadece öğrenci açar.
3. Öğrenci olarak kayıt ol; profili Excel'deki 1. satırla doldur (Ahmet Yılmaz, 15263478916, T.C., 230000001, 01.01.2001,
   Yazılım Mühendisliği, +90 530 111 22 33, sağlık: "2- Anne-Baba üzerinden...", önceki staj 20,
   adres: Cumhuriyet Mah., İnönü Cad., Bina No: 1, Daire No: 1, İzmit/Kocaeli).
4. `Ek16_01_Ahmet_Yilmaz.pdf` yükle; staj formu: öğretim yılı 2026-2027 Bahar, 05.07.2027–13.08.2027, Pzt–Cum,
   Marmara Yazılım A.Ş. bilgileri, mühendis sayısı **4** (bilerek yanlış) → **Hatalı/Eksik**.
5. Staj bilgisini düzelt, mühendis sayısı 8 → **Onaylandı** (sistem onayı = 1. onay).
6. Rapor sayfasında **Belgeyi değiştir**: `Ek16_01_Ahmet_Yilmaz.docx` seç, neden yaz, şifreyi gir → belge yeniden kontrol edilir.
   Admin detayında "onaylanmışken değiştirildi" uyarısı görünür.
7. Admin → belge detayı → **Onayla ve tamamla** (2. onay) → Tamamlananlar. Öğrenci artık dosyayı değiştiremez.
8. Aynı öğrenciyle `Ek16_09_Cem_Arslan.pdf` yükle → uyuşmazlıklar; admin detayında veri setindeki "Cem Arslan" kaydıyla farklar.
9. Güvenlik: adı `.pdf` yapılmış `.txt` dosyası reddedilir; öğrenci `/Admin/Belgeler` açınca 403; 5 yanlış şifrede hesap kilitlenir.

## Sayfalar
| Rol | Sayfa | Adres |
|---|---|---|
| Herkes | Ana sayfa, giriş, kayıt, 403 | `/`, `/Account/Giris`, `/Account/Kayit`, `/Account/ErisimEngellendi` |
| Öğrenci | Profil | `/Student/Profil` |
| Öğrenci | Ek-16 yükleme (dosya + staj formu) | `/Student/EvrakYukle` |
| Öğrenci | Belgelerim, kontrol raporu, staj bilgisi düzeltme, belgeyi değiştirme | `/Student/Belgelerim`, `/Student/Rapor?documentId=..` |
| Admin | Belgeler (filtreli), Tamamlananlar, belge detayı | `/Admin/Belgeler`, `/Admin/Tamamlananlar`, `/Admin/BelgeDetay?documentId=..` |
| Admin | Test veri seti yükleme | `/Admin/VeriSetiYukle` |
| Admin | Yöneticiler (admin hesabı oluşturma) | `/Admin/Yoneticiler` |

Tasarım `wwwroot/css/site.css` (Bootstrap üzerine), tarayıcı tarafı kontroller `wwwroot/js/site.js`.
Yazı tipleri (IBM Plex) ve Bootstrap Icons `wwwroot/lib` içinde; internet olmadan da çalışır.

## Klasör yapısı
| Klasör | İçerik |
|---|---|
| `Models` | Veritabanı sınıfları ve enumlar |
| `Data` | `AppDbContext`, `DbSeeder` |
| `Services` | İş mantığı (giriş, belge, karşılaştırma, veri seti) |
| `Readers` | Belge okuyucular: Word ve PDF'ten tabloları çıkarır, `Ek16FormCozumleyici` alanlara çevirir (finalde OCR) |
| `Validators` | Alan biçim kuralları (TC / yabancı kimlik, telefon, e-posta, adres) |
| `Dtos` | Form ve sonuç nesneleri |
| `Controllers` / `Views` | Sayfalar |
| `../Diyagramlar` | UML, ER, durum ve use case diyagramları |
| `../Araclar` | Test belgelerini üreten yardımcı betikler (uygulamanın parçası değil) |

Tasarım kararları ve görev dağılımı için `NOTLAR.md`.
