# Ek-16 test belgeleri

Bu klasördeki belgeler **resmi Ek-16 formu** (`Ek16_Sablon.docx`, Kocaeli Üni. Mühendislik Fakültesi) doldurularak üretildi.
Her senaryo hem Word (`.docx`) hem PDF olarak var; iki okuyucu (DocxReader, PdfReader) aynı belgeden aynı 34 alanı okur.

Öğrencilerin **doğru** bilgileri `../OgrenciVeriSeti.xlsx` dosyasındadır (ilk 10 satır, öğrenci no 230000001–230000010).
Belgelerdeki hatalar bilerek konmuştur; hangi alanın bozulduğu aşağıdaki tabloda ve Excel'in `Senaryolar` sayfasında yazıyor.

## Form yapısı ve okunan alanlar
| Bölüm | Alanlar |
|---|---|
| ÖĞRENCİNİN | T.C. kimlik no / uyruk (tek hücre, `/` ile ayrılır), bölüm, ad soyad, önceki staj günü, doğum tarihi, öğretim yılı, öğrenci no, e-posta / telefon (tek hücre), ikametgâh adresi, sağlık statüsü (6 kutudan işaretli olan, 1–6) |
| STAJ YAPILAN YERİN | adı, hizmet alanı, telefon, faks (boş olabilir), e-posta, web, mühendis sayısı, adres, yurt dışı stajı (E/H), başlama / bitiş tarihi, staj gün sayısı, hafta sonu çalışma (E/H), çalışan sayısı, ücret (E/H) |
| İŞVEREN VEYA YETKİLİNİN | ad soyad, görev, e-posta, telefon, imza / kaşe (görsel ya da yazı varsa dolu) |
| ONAYLAR | öğrenci onayı, staj danışmanı onayı (ikisi de **boş** olmalı) |

## Senaryolar
| Belge | Öğrenci no | Belgede ne var | Şu anki sonuç (form karşılaştırması) | Final kurallarıyla (Bölüm 6) |
|---|---|---|---|---|
| `Ek16_01_Ahmet_Yilmaz` | 230000001 | Tam ve doğru belge. Tüm alanlar dolu, kurallara uygun; Onaylandı olmalı. | Onaylandı | Onaylandı |
| `Ek16_02_Fatma_Demir` | 230000002 | Doğru belge; kurumda 3 mühendis var (6.5: 5'in altında, mühendisin bölümü sorulmalı). Faks dolu. | Onaylandı | Onaylandı + uyarı: mühendisin bölümü sorulur (6.5) |
| `Ek16_03_Mehmet_Sahin` | 230000003 | Öğrenci telefonu +90 biçiminde değil (6.1). | Onaylandı | Hatalı: telefon biçimi (6.1) |
| `Ek16_04_Ayse_Ozturk` | 230000004 | Yabancı uyruklu öğrenci, 99 ile başlayan kimlik numarası; doğru belge. | Onaylandı | Onaylandı |
| `Ek16_05_Mustafa_Kaya` | 230000005 | Adreste cadde ve daire no eksik; e-posta biçimi geçersiz (6.1). | Hatalı/Eksik (e-posta, adres) | Hatalı: adres sırası, e-posta biçimi (6.1) |
| `Ek16_06_Mevlut_Alp_Kilinc` | 230000006 | Öğrenci onayı ve staj danışmanı onayı dolu; ikisi de boş olmalı (6.4). | Onaylandı | Hatalı: onay alanları dolu (6.4) |
| `Ek16_07_Ayca_Celik` | 230000007 | Kimlik numarası 0 ile başlıyor ve algoritmaya uymuyor (6.2); veri setiyle de uyuşmaz. | Hatalı/Eksik (kimlik no) | Hatalı: kimlik 0 ile başlıyor (6.2) |
| `Ek16_08_Burak_Yildiz` | 230000008 | Öğrenci telefonu yok (e-posta + telefon zorunlu) ve işveren imza/kaşe alanı boş (6.4). | Hatalı/Eksik (telefon boş) | Hatalı: telefon yok (6.1), imza/kaşe boş (6.4) |
| `Ek16_09_Cem_Arslan` | 230000009 | Doğum tarihi veri setiyle uyuşmuyor; öğretim yılı ardışık değil; staj gün sayısı tarihlerle uyuşmuyor (6.3). | Hatalı/Eksik (doğum tarihi, öğretim yılı) | Hatalı: öğretim yılı ardışık değil, gün sayısı 25 ≠ 29 (6.3) |
| `Ek16_10_Zeynep_Dogan` | 230000010 | Yabancı kimlik no 99 ile başlamıyor (6.2); kurumda mühendis yok, en az 1 olmalı (6.5). | Hatalı/Eksik (kimlik no) | Hatalı: yabancı kimlik 99 ile başlamıyor (6.2), mühendis 0 (6.5) |

## Elle test etme
1. Admin → **Veri seti** → `TestVerileri/OgrenciVeriSeti.xlsx` yükle (40 kayıt).
2. Öğrenci olarak kayıt ol, **Profil**'i Excel'deki ilgili satırla doldur (sağlık statüsü listeden aynı seçenek).
3. **Evrak yükle**: belgeyi seç ve staj formunu şöyle doldur:
   - Öğretim yılı `2026-2027 Bahar`, başlangıç `05.07.2027`, bitiş `13.08.2027`, günler Pazartesi–Cuma
   - İşyeri bilgileri belgedeki firmanınki (aşağıdaki tablo), mühendis bölümü `Bilgisayar Mühendisliği`
4. Sonuç yukarıdaki tabloyla aynı olmalı. Admin belge detayında **Veri seti ile farklar** bölümü de dolar.

| Firma | Kullanan senaryolar | Adres | Telefon | E-posta | Mühendis |
|---|---|---|---|---|---|
| Marmara Yazılım A.Ş. | 01, 04, 06, 09 | Kozluk Mah., Teknopark Cad., Bina No: 3, Daire No: 12, İzmit/Kocaeli | +90 262 303 10 10 | ik@marmarayazilim.com.tr | 8 |
| Körfez Otomasyon Ltd. Şti. | 02, 07, 10 | Yeni Mah., Sanayi Cad., Bina No: 14, Daire No: 2, Gebze/Kocaeli | +90 262 528 44 00 | info@korfezotomasyon.com.tr | 3 (Zeynep: 0) |
| Anadolu Veri Teknolojileri A.Ş. | 03, 05, 08 | Barbaros Mah., Ihlamur Cad., Bina No: 8, Daire No: 21, Ataşehir/İstanbul | +90 216 555 20 20 | kariyer@anadoluveri.com.tr | 35 |

Staj gün sayısı: 05.07.2027–13.08.2027 arası hafta içi 30 gün, 15 Temmuz (Demokrasi ve Milli Birlik Günü) resmi tatil düşülünce **29**.
Kimlik numaraları T.C. algoritmasına uygun uydurma numaralardır (yabancılar 99 ile başlar); gerçek kişilere ait değildir.

## Yeniden üretme
Belgeler `Araclar/ek16_uret/` altındaki Python betikleriyle üretildi (python-docx, openpyxl, Pillow; PDF için LibreOffice):
```
cd Araclar/ek16_uret
python3 veriseti.py ../..        # TestVerileri/Ek16 ve OgrenciVeriSeti.xlsx yeniden oluşur
```
