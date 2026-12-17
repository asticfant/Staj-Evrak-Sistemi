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
| Belge | Öğrenci no | Belgede ne var | Beklenen sonuç | Sistemin bulduğu |
|---|---|---|---|---|
| `Ek16_01_Ahmet_Yilmaz` | 230000001 | Tam ve doğru belge. Tüm alanlar dolu, kurallara uygun; Onaylandı olmalı. | Onaylandı | — |
| `Ek16_02_Fatma_Demir` | 230000002 | Doğru belge; kurumda 3 mühendis var (6.5: 5'in altında, mühendisin bölümü sorulmalı). Faks dolu. | Onaylandı | Uyarı: kurumda 3 mühendis var, mühendisin bölümü gösterilir (6.5) |
| `Ek16_03_Mehmet_Sahin` | 230000003 | Öğrenci telefonu +90 biçiminde değil (6.1). | Hatalı / Eksik | Telefon +90 biçiminde değil (6.1) |
| `Ek16_04_Ayse_Ozturk` | 230000004 | Yabancı uyruklu öğrenci, 99 ile başlayan kimlik numarası; doğru belge. | Onaylandı | — |
| `Ek16_05_Mustafa_Kaya` | 230000005 | Adreste cadde ve daire no eksik; e-posta biçimi geçersiz (6.1). | Hatalı / Eksik | Adres ve e-posta girilenle uyuşmuyor; adres sırası ve e-posta biçimi hatalı (6.1) |
| `Ek16_06_Mevlut_Alp_Kilinc` | 230000006 | Öğrenci onayı ve staj danışmanı onayı dolu; ikisi de boş olmalı (6.4). | Hatalı / Eksik | Öğrenci ve danışman onayı dolu (6.4) |
| `Ek16_07_Ayca_Celik` | 230000007 | Kimlik numarası 0 ile başlıyor ve algoritmaya uymuyor (6.2); veri setiyle de uyuşmaz. | Hatalı / Eksik | Kimlik no uyuşmuyor ve 0 ile başlıyor (6.2) |
| `Ek16_08_Burak_Yildiz` | 230000008 | Öğrenci telefonu yok (e-posta + telefon zorunlu) ve işveren imza/kaşe alanı boş (6.4). | Hatalı / Eksik | Telefon boş (6.1), işveren kaşe/imza yok (6.4) |
| `Ek16_09_Cem_Arslan` | 230000009 | Doğum tarihi veri setiyle uyuşmuyor; öğretim yılı ardışık değil; staj gün sayısı tarihlerle uyuşmuyor (6.3). | Hatalı / Eksik | Doğum tarihi uyuşmuyor; öğretim yılı ardışık değil; staj günü 25 ≠ 29 (6.3) |
| `Ek16_10_Zeynep_Dogan` | 230000010 | Yabancı kimlik no 99 ile başlamıyor (6.2); kurumda mühendis yok, en az 1 olmalı (6.5). | Hatalı / Eksik | Yabancı kimlik no 99 ile başlamıyor (6.2); mühendis sayısı 0 (6.5) |

Sonuçlar hem `.docx` hem `.pdf` için aynıdır (karşılaştırma + Bölüm 6 kuralları). Staj günü hesabında
15 Temmuz 2027 (resmi tatil) düşülür: 05.07–13.08.2027 arası hafta içi 30 gün − 1 = **29**.

## Taranmış belgeler (OCR)
`Taranmis/` klasöründe aynı senaryoların taranmış hâli var (200 dpi, hafif eğik):

| Dosya | Beklenen |
|---|---|
| `Ek16_01_Ahmet_Yilmaz_tarama.jpg` | Onaylandı (OCR'ın küçük okuma farkları "Uyarı" olarak görünür) |
| `Ek16_06_Mevlut_Alp_Kilinc_tarama.jpg` / `.pdf` | Hatalı / Eksik: onay alanları dolu. PDF'in içinde metin yok, sayfa resmi OCR ile okunur |
| `Ek16_08_Burak_Yildiz_tarama.jpg` | Hatalı / Eksik: telefon boş, kaşe/imza yok (kaşe mürekkep olarak aranır) |

OCR ile okunan belgede admin detayında "Belge taranmış; OCR ile okundu" yazar. Ad, adres, e-posta gibi serbest metin
alanlarında 1-2 harflik farklar belgeyi reddetmez, uyarı olarak gösterilir; kimlik no, tarih ve sayılarda tolerans yoktur.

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

## Telefon fotoğrafları (`Telefon/`)
Senaryo 01'in basılı halinin telefonla çekilmiş fotoğrafı taklit edilerek üretildi (`Araclar/telefon_fotografi/`):
masa arka planı, perspektif, döndürme, ışık farkı / gölge, bulanıklık ve JPEG sıkıştırması.
Sunumda hocaların vereceği basılı belge için prova amaçlıdır.

| Dosya | Koşul | Okunan alan (35 üzerinden doğru) |
|---|---|---|
| `Ek16_01_Ahmet_Yilmaz_telefon_hafif.jpg` | %2 perspektif, 1,5° dönme, hafif gölge | 34 (yalnız web adresinde 1 karakter) |
| `Ek16_01_Ahmet_Yilmaz_telefon_orta.jpg` | %5 perspektif, -3° dönme, orta gölge | 35 |
| `Ek16_01_Ahmet_Yilmaz_telefon_zor.jpg` | %9 perspektif, 4° dönme, koyu gölge, bulanık | 27 (e-posta, gün sayısı, sağlık kutusu vb. hatalı) |

En iyi sonuç için kâğıdı bir tarama uygulamasıyla (Google Drive tarama, Adobe Scan) ya da sayfanın tamamı kadrajda,
düz ve gölgesiz çekin.

