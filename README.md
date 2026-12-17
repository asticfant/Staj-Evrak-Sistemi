# Staj Evrak Doğrulama ve Yönetim Sistemi

Programlama Laboratuvarı III – 2026-2027 Güz dönemi projesi.

Öğrencilerin Ek-16 staj başvuru belgesini yükleyip doğruladığı, adminin belgeleri incelediği web uygulaması.

## Teknolojiler
- ASP.NET Core MVC (.NET 10)
- Entity Framework Core + SQLite
- BCrypt (şifre hash), ClosedXML (Excel), PdfPig (PDF okuma), Tesseract 5 (taranmış belge için OCR, Türkçe model `tessdata/tur.traineddata`)

## Özellikler
| Gereksinim | Nerede |
|---|---|
| Ek-16 okuma: Word, PDF, taranmış JPEG/PNG/PDF (OCR) | `Readers/` – `DocxReader`, `PdfReader`, `OcrReader` → `Ek16FormCozumleyici` |
| Belge ↔ form ↔ veri seti karşılaştırması | `Services/ComparisonService` |
| 6.1–6.5 kuralları (adres/telefon/e-posta, kimlik, tarihler ve staj günü, onay/imza/kaşe, mühendis sayısı) | `Services/BelgeKurallari.cs`, resmi tatiller `appsettings.json` |
| Google Form: adres kontrolü (pop-up), Tamamlandı olunca otomatik gönderim | `Services/GoogleFormService.cs`, Profil sayfası |
| Ek-17 (MF-OGR-EK-17 Staj Başvuru Listesi) Excel üretimi: bölüm / öğretim yılı seçilerek toplu liste ya da tek öğrenci | `Services/Ek17Generator.cs`, şablon `Sablonlar/` |
| Admin raporları, filtreleme, CSV | `Admin/Raporlar`, `Admin/Belgeler` |
| Belge değiştirme (şifre ile) + 2. onay (admin) | Öğrenci rapor sayfası, admin belge detayı |
| Admin hesabı oluşturma | `Admin/Yoneticiler` |
| Admin işlem kayıtları (kim, ne zaman, hangi belgeye, ne yaptı) ve giriş denemeleri; belge detayında işlem geçmişi | `Services/AdminLogService.cs`, `Admin/IslemKayitlari` |
| Kurucu admin: diğer adminleri pasif / aktif yapar (kendi şifresiyle); pasif admin giriş yapamaz, açık oturumu hemen kapanır | `AuthService.AdminDurumuDegistir`, `Admin/Yoneticiler` |
| Belge okuma (OCR dahil) ve Google Form gönderimi arka planda; geçici Google hatalarında otomatik tekrar | `Services/BelgeKuyrugu.cs` (Channel + BackgroundService) |
| Yüklenen belgeyi açma (admin ve belgenin sahibi; dosyalar wwwroot dışında) | `Controllers/BelgeController.cs`, `Services/DosyaDeposu.cs` |
| Güvenlik: oturum her istekte doğrulanır, ilk girişte şifre değiştirme, IP başına giriş sınırı, eşzamanlı değişiklik koruması | `Guvenlik/`, `Document.Surum` |
| Birim testleri (10 Ek-16 senaryosu Word + PDF, durum geçişleri, Google Form, doğrulayıcılar, dosya deposu) | `StajEvrakSistemi.Tests/` |

## Çalıştırma
1. Projeyi Visual Studio ile aç (`StajEvrakSistemi/StajEvrakSistemi.slnx`).
2. Çalıştır (F5). Veritabanı (`stajevrak.db`) ilk açılışta kendiliğinden oluşur ve güncellenir.
   NuGet paketleri ilk derlemede indirilir. OCR (Tesseract) Windows'ta Visual C++ 2015-2022 x64 çalışma
   zamanını ister; Visual Studio kuruluysa zaten vardır.
3. Kurucu admin: `admin` / `Admin123!` (appsettings `VarsayilanAdmin`). **İlk girişte şifre değiştirmeniz istenir**;
   şifre varsayılana geri alınırsa bir sonraki açılışta yine istenir.
4. Testler: **Test → Tüm Testleri Çalıştır** (Test Gezgini). Senaryo testleri depodaki `TestVerileri/` klasörünü kullanır.

### Migration kuralı
- `Models` klasöründe değişiklik yapan kişi (Models sorumlusu) `Add-Migration <Ad>` komutunu çalıştırır ve `Migrations` klasörünü **aynı PR'da** gönderir.
- Diğerleri `Add-Migration` çalıştırmaz; sadece Pull yapıp F5'e basar.
- Herkes kendi migration'ını üretirse aynı tablolar için farklı migration'lar oluşur ve çakışır.

## Diyagramlar
`Diyagramlar/` klasöründe her diyagramın PlantUML kaynağı (`.puml`) ve resmi (`.png`) var. Kod değişince `.puml` güncellenip yeniden çizilir.

| Dosya | Tür | İçerik |
|---|---|---|
| `mimari-katmanlar` | Bileşen | Katmanlar: sunum, güvenlik, servisler, arka plan kuyruğu, okuyucular, veri; dış bağımlılıklar |
| `usecase-diyagrami` | Use case | Öğrenci ve admin işlemleri (UC1–UC22) |
| `sinif-1-modeller` | Sınıf | User / Student / Admin (kalıtım), Document, StajBilgisi, loglar, enumlar |
| `sinif-2-dogrulama` | Sınıf | Okuyucular (Template Method), OCR, doğrulayıcılar, Bölüm 6 kuralları (Strategy) |
| `sinif-3-giris-veriseti` | Sınıf | Kayıt / giriş / profil, AppDbContext, DbSeeder, güvenlik sınıfları, veri seti aktarımı |
| `sinif-4-belge-servisleri` | Sınıf | Belge servisleri, arka plan kuyruğu, dosya deposu, Google Form, Ek-17, sayfalama |
| `sinif-5-controllerlar` | Sınıf | Controller'lar ve kullandıkları servisler / formlar |
| `er-diyagrami` | ER | Veritabanı tabloları ve ilişkiler |
| `durum-diyagrami` | Durum | Belge statüleri (Bölüm 5) ve Google Form gönderim alt durumları |
| `akis-giris` | Aktivite | Giriş, hesap kilitleme, istek sınırı, zorunlu şifre değişimi, oturum doğrulama |
| `akis-belge-yukleme` | Aktivite | Yükleme kontrolleri, arka planda okuma, karşılaştırma ve kurallar |
| `sira-belge-yukleme` | Sıra | Yükleme isteği → kuyruk → okuma → sonuç |
| `sira-tamamlama-google-form` | Sıra | Admin tamamlama → eşzamanlılık kontrolü → Google Form gönderimi ve tekrar deneme |

## Test verileri
`TestVerileri/` klasöründe:
- `Ek16/` – **resmi Ek-16 formu** (`Ek16_Sablon.docx`) ile doldurulmuş 10 senaryo, her biri `.docx` + `.pdf`.
  Hangi belgede hangi hatanın olduğu ve beklenen sonuçlar `TestVerileri/Ek16/README.md` içinde.
- `OgrenciVeriSeti.xlsx` – 40 öğrencilik veri seti (admin paneline yüklenir). İlk 10 satır Ek-16 senaryolarındaki
  öğrencilerin **doğru** bilgileri (öğrenci no 230000001–230000010); `Senaryolar` sayfası belgeleri özetler.
- `OgrenciVeriSeti_HataliTest.xlsx` – içe aktarma kontrollerini denemek için 8 hatalı satır (`TestNotu` sütunu hatayı açıklar)

Belgeler `Araclar/ek16_uret/` altındaki Python betikleriyle yeniden üretilebilir.

### Sunum için demo senaryosu
1. Admin (`admin` / `Admin123!`, ilk girişte yeni şifre belirlenir) → **Veri seti** → `OgrenciVeriSeti.xlsx` yükle (40 eklendi).
2. Admin → **Yöneticiler** → yeni admin hesabı aç (kendi şifreni tekrar girerek). Kayıt sayfası sadece öğrenci açar.
3. Öğrenci olarak kayıt ol (e-posta `ahmet.yilmaz@ogr.kou.edu.tr`); profili Excel'deki 1. satırla doldur
   (Ahmet Yılmaz, 15263478916, T.C., 230000001, 01.01.2001, Yazılım Mühendisliği, +90 530 111 22 33,
   sağlık: "2- Anne-Baba üzerinden...", önceki staj 20, adres: Cumhuriyet Mah., İnönü Cad., Bina No: 1, Daire No: 1, İzmit/Kocaeli).
4. Profilde **Google Form adresi**: önce bozuk bir adres yaz → pop-up uyarı; sonra gerçek formun `…/viewform` adresi.
5. `Ek16_01_Ahmet_Yilmaz.pdf` yükle; staj formu: öğretim yılı 2026-2027 Bahar, 05.07.2027–13.08.2027, Pzt–Cum,
   Marmara Yazılım A.Ş. bilgileri, mühendis sayısı **4** (bilerek yanlış) → **Hatalı/Eksik**.
6. Staj bilgisini düzelt, mühendis sayısı 8 → **Onaylandı** (sistem onayı = 1. onay).
7. **Belgeyi değiştir**: `Taranmis/Ek16_01_Ahmet_Yilmaz_tarama.jpg` seç, şifreyi gir → OCR ile okunur, yine Onaylandı.
   Admin detayında "onaylanmışken değiştirildi" ve "OCR ile okundu" görünür.
8. Admin → belge detayı → **Onayla ve tamamla** (2. onay) → bilgiler Google Form'a gönderilir; **Ek-17 indir**; bölümün toplu listesi **Tamamlananlar** sayfasından (bölüm, öğretim yılı, düzenleyen) Excel olarak indirilir.
9. Kural örnekleri: `Ek16_09_Cem_Arslan.pdf` (öğretim yılı, staj günü 25 ≠ 29), `Ek16_06_Mevlut_Alp_Kilinc.pdf`
   (onaylar dolu), `Ek16_08_Burak_Yildiz.pdf` (kaşe yok), `Ek16_02_Fatma_Demir.pdf` (5'ten az mühendis uyarısı).
10. Admin → **Raporlar**: durum, bölüm, en sık hatalar; **Belgeler** → filtrele → CSV.
11. Güvenlik: adı `.pdf` yapılmış `.txt` dosyası reddedilir; öğrenci `/Admin/Belgeler` açınca 403; 5 yanlış şifrede hesap kilitlenir.
12. Admin → **İşlem kayıtları**: yukarıdaki tamamlama, Google Form ve Ek-17 işlemleri adminin adıyla listelenir; **Giriş denemeleri** sekmesinde 11. adımdaki hatalı girişler görünür.

## Sayfalar
| Rol | Sayfa | Adres |
|---|---|---|
| Herkes | Ana sayfa, giriş, kayıt, 403 | `/`, `/Account/Giris`, `/Account/Kayit`, `/Account/ErisimEngellendi` |
| Öğrenci | Profil | `/Student/Profil` |
| Öğrenci | Ek-16 yükleme (dosya + staj formu) | `/Student/EvrakYukle` |
| Öğrenci | Belgelerim, kontrol raporu, staj bilgisi düzeltme, belgeyi değiştirme | `/Student/Belgelerim`, `/Student/Rapor?documentId=..` |
| Admin | Belgeler (filtreli), Tamamlananlar, belge detayı | `/Admin/Belgeler`, `/Admin/Tamamlananlar`, `/Admin/BelgeDetay?documentId=..` |
| Admin | Test veri seti yükleme | `/Admin/VeriSetiYukle` |
| Admin | Yöneticiler (admin hesabı oluşturma; kurucu admin pasif / aktif yapar) | `/Admin/Yoneticiler` |
| Admin | Raporlar, belge listesini CSV'ye aktarma | `/Admin/Raporlar`, `/Admin/BelgelerCsv` |
| Admin | Ek-17 listesi (tek öğrenci / bölüm), Google Form'a tekrar gönderme | `/Admin/Ek17?documentId=..`, `/Admin/Ek17Liste?bolum=..&ogretimYili=..` |
| Admin | İşlem kayıtları ve giriş denemeleri | `/Admin/IslemKayitlari`, `/Admin/IslemKayitlari?Sekme=giris` |
| Admin + belgenin sahibi | Yüklenen belge dosyası (PDF/resim tarayıcıda, Word indirilir) | `/Belge/Dosya/{id}` |
| Giriş yapan herkes | Şifre değiştirme | `/Account/SifreDegistir` |

Tasarım `wwwroot/css/site.css` (Bootstrap üzerine), tarayıcı tarafı kontroller `wwwroot/js/site.js`.
Yazı tipleri (IBM Plex) ve Bootstrap Icons `wwwroot/lib` içinde; internet olmadan da çalışır.

## Klasör yapısı
| Klasör | İçerik |
|---|---|
| `Models` | Veritabanı sınıfları ve enumlar |
| `Data` | `AppDbContext`, `DbSeeder` |
| `Services` | İş mantığı (giriş, belge, karşılaştırma, Bölüm 6 kuralları, veri seti, rapor, Ek-17, Google Form, işlem kayıtları) |
| `Readers` | Belge okuyucular: Word, PDF ve OCR (taranmış belge) tabloları çıkarır, `Ek16FormCozumleyici` alanlara çevirir |
| `Sablonlar` | Ek-17 (Staj Başvuru Listesi) Excel şablonu |
| `tessdata` | OCR Türkçe dil modeli |
| `Validators` | Alan biçim kuralları (TC / yabancı kimlik, telefon, e-posta, adres) |
| `Dtos` | Form ve sonuç nesneleri, sayfalı liste |
| `Guvenlik` | Oturum doğrulama, zorunlu şifre değişimi filtresi, istek sınırları |
| `Controllers` / `Views` | Sayfalar |
| `../StajEvrakSistemi.Tests` | xUnit birim testleri |
| `../Diyagramlar` | UML (sınıf, use case, durum, aktivite, sıra, bileşen) ve ER diyagramları |
| `../Araclar` | Test belgelerini üreten yardımcı betikler (uygulamanın parçası değil) |

Tasarım kararları ve görev dağılımı için `NOTLAR.md`.
