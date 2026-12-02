"""10 test öğrencisi ve Ek-16 senaryoları.

'dogru' sözlüğü veri setine (Excel) giden DOĞRU bilgilerdir.
'belge' sözlüğü Ek-16'ya yazılan bilgilerdir; senaryoya göre bilerek bozulmuş alanlar içerir.
"""
import copy
from datetime import date, timedelta


def tc_tamamla(dokuz):
    d = [int(c) for c in dokuz]
    d10 = ((d[0] + d[2] + d[4] + d[6] + d[8]) * 7 - (d[1] + d[3] + d[5] + d[7])) % 10
    d11 = (sum(d) + d10) % 10
    return dokuz + str(d10) + str(d11)


SAGLIK = {
    1: "1- Genel Sağlık sigortası kapsamındayım",
    2: "2- Anne-Baba üzerinden sağlık yardımı almaktayım",
    3: "3- Sosyal Sigortalar Kurumu’na tabi olarak çalıştığımdan kendi sağlık yardımım var",
    4: "4- Bağ-Kur’a tabi olarak çalıştığımdan kendi sağlık yardımım var",
    5: "5- Emekli Sandığı’na tabi olarak çalıştığımdan kendi sağlık yardımım var",
    6: "6- Herhangi bir sosyal güvencem olmadığından sağlık yardımı alamıyorum",
}

# 2027 yaz dönemi resmi tatilleri (staj aralığına düşenler): 15 Temmuz (Perşembe)
RESMI_TATILLER_2027 = {date(2027, 7, 15)}


def staj_gunu(bas, bit, gunler, tatiller=RESMI_TATILLER_2027):
    n, g = 0, bas
    while g <= bit:
        if g.weekday() in gunler and g not in tatiller:
            n += 1
        g += timedelta(days=1)
    return n


PZT_CUMA = {0, 1, 2, 3, 4}

ISYERLERI = {
    "marmara": dict(
        adi="Marmara Yazılım A.Ş.", hizmet="Yazılım geliştirme",
        isyeri_tel="+90 262 303 10 10", fax="", isyeri_email="ik@marmarayazilim.com.tr",
        web="www.marmarayazilim.com.tr", calisan=45, muhendis=8, yurtdisi="H", haftasonu="H", ucret="H",
        isyeri_adres="Kozluk Mah., Teknopark Cad., Bina No: 3, Daire No: 12, İzmit/Kocaeli",
        yetkili="Selim Aksoy", gorev="Yazılım Müdürü", yetkili_email="selim.aksoy@marmarayazilim.com.tr",
        yetkili_tel="+90 262 303 10 11"),
    "korfez": dict(
        adi="Körfez Otomasyon Ltd. Şti.", hizmet="Endüstriyel otomasyon",
        isyeri_tel="+90 262 528 44 00", fax="+90 262 528 44 01", isyeri_email="info@korfezotomasyon.com.tr",
        web="www.korfezotomasyon.com.tr", calisan=18, muhendis=3, yurtdisi="H", haftasonu="H", ucret="E",
        isyeri_adres="Yeni Mah., Sanayi Cad., Bina No: 14, Daire No: 2, Gebze/Kocaeli",
        yetkili="Derya Kurt", gorev="Proje Yöneticisi", yetkili_email="derya.kurt@korfezotomasyon.com.tr",
        yetkili_tel="+90 262 528 44 05"),
    "anadolu": dict(
        adi="Anadolu Veri Teknolojileri A.Ş.", hizmet="Veri analitiği ve bulut hizmetleri",
        isyeri_tel="+90 216 555 20 20", fax="", isyeri_email="kariyer@anadoluveri.com.tr",
        web="www.anadoluveri.com.tr", calisan=120, muhendis=35, yurtdisi="H", haftasonu="H", ucret="E",
        isyeri_adres="Barbaros Mah., Ihlamur Cad., Bina No: 8, Daire No: 21, Ataşehir/İstanbul",
        yetkili="Murat Eren", gorev="İnsan Kaynakları Uzmanı", yetkili_email="murat.eren@anadoluveri.com.tr",
        yetkili_tel="+90 216 555 20 25"),
}

BAS, BIT = date(2027, 7, 5), date(2027, 8, 13)


def ogrenci(no, ad, tc, uyruk, dogum, bolum, onceki, saglik, email, tel, adres, isyeri, **staj):
    i = copy.deepcopy(ISYERLERI[isyeri])
    i.update(staj)
    bas, bit = i.pop("bas", BAS), i.pop("bit", BIT)
    return {
        "dogru": dict(AdSoyad=ad, TcKimlikNo=tc, Uyruk=uyruk, OgrenciNo=no, DogumTarihi=dogum,
                      Adres=adres, Bolum=bolum, Ek16TeslimYili="2026-2027", OncekiStajGunSayisi=onceki,
                      Email=email, Telefon=tel, SaglikYardimiStatusu=SAGLIK[saglik]),
        "belge": dict(tc=tc, uyruk=uyruk, bolum=bolum, ad=ad, onceki=onceki, dogum=dogum.strftime("%d.%m.%Y"),
                      ogretim_yili="2026-2027 Bahar", no=no, email=email, tel=tel, adres=adres, saglik=saglik,
                      bas=bas.strftime("%d.%m.%Y"), bit=bit.strftime("%d.%m.%Y"),
                      gun=staj_gunu(bas, bit, PZT_CUMA), imza=True, ogrenci_onay="", danisman_onay="", **i),
    }


def senaryolar():
    s = []

    o = ogrenci("230000001", "Ahmet Yılmaz", tc_tamamla("152634789"), "T.C.", date(2001, 1, 1),
                "Yazılım Mühendisliği", 20, 2, "ahmet.yilmaz@ogr.kou.edu.tr", "+90 530 111 22 33",
                "Cumhuriyet Mah., İnönü Cad., Bina No: 1, Daire No: 1, İzmit/Kocaeli", "marmara")
    s.append(("01_Ahmet_Yilmaz", "Tam ve doğru belge. Tüm alanlar dolu, kurallara uygun; Onaylandı olmalı.", o))

    o = ogrenci("230000002", "Fatma Demir", tc_tamamla("263748591"), "T.C.", date(2002, 2, 2),
                "Bilgisayar Mühendisliği", 30, 1, "fatma.demir@ogr.kou.edu.tr", "+90 532 222 33 44",
                "Atatürk Mah., Gazi Cad., Bina No: 2, Daire No: 2, Gebze/Kocaeli", "korfez")
    s.append(("02_Fatma_Demir", "Doğru belge; kurumda 3 mühendis var (6.5: 5'in altında, mühendisin bölümü sorulmalı). Faks dolu.", o))

    o = ogrenci("230000003", "Mehmet Şahin", tc_tamamla("374859162"), "T.C.", date(2003, 3, 3),
                "Yazılım Mühendisliği", 0, 3, "mehmet.sahin@ogr.kou.edu.tr", "+90 533 333 44 55",
                "Fatih Mah., İstiklal Cad., Bina No: 3, Daire No: 3, Darıca/Kocaeli", "anadolu")
    o["belge"]["tel"] = "0533 333 44 55"
    s.append(("03_Mehmet_Sahin", "Öğrenci telefonu +90 biçiminde değil (6.1).", o))

    o = ogrenci("230000004", "Ayşe Öztürk", "99" + "512407836", "Yabancı", date(2004, 4, 4),
                "Bilgisayar Mühendisliği", 40, 6, "ayse.ozturk@ogr.kou.edu.tr", "+90 534 444 55 66",
                "Yenişehir Mah., Vatan Cad., Bina No: 4, Daire No: 4, Gölcük/Kocaeli", "marmara")
    s.append(("04_Ayse_Ozturk", "Yabancı uyruklu öğrenci, 99 ile başlayan kimlik numarası; doğru belge.", o))

    o = ogrenci("230000005", "Mustafa Kaya", tc_tamamla("485961273"), "T.C.", date(2005, 5, 5),
                "Yazılım Mühendisliği", 20, 2, "mustafa.kaya@ogr.kou.edu.tr", "+90 535 555 66 77",
                "Kadıköy Mah., Millet Cad., Bina No: 5, Daire No: 5, Karamürsel/Kocaeli", "anadolu")
    o["belge"]["adres"] = "Kadıköy Mah., Bina No: 5, Karamürsel/Kocaeli"
    o["belge"]["email"] = "mustafa.kaya@ogr"
    s.append(("05_Mustafa_Kaya", "Adreste cadde ve daire no eksik; e-posta biçimi geçersiz (6.1).", o))

    o = ogrenci("230000006", "Mevlüt Alp Kılınç", tc_tamamla("596172384"), "T.C.", date(2001, 6, 6),
                "Yazılım Mühendisliği", 20, 2, "mevlut.kilinc@ogr.kou.edu.tr", "+90 536 666 77 88",
                "Cumhuriyet Mah., İnönü Cad., Bina No: 6, Daire No: 6, İzmit/Kocaeli", "marmara")
    o["belge"]["ogrenci_onay"] = "Tarih: 01.12.2026 İmza: M. Kılınç"
    o["belge"]["danisman_onay"] = "Tarih: 02.12.2026      İmza: E. Yurt"
    s.append(("06_Mevlut_Alp_Kilinc", "Öğrenci onayı ve staj danışmanı onayı dolu; ikisi de boş olmalı (6.4).", o))

    o = ogrenci("230000007", "Ayça Çelik", tc_tamamla("617283495"), "T.C.", date(2002, 7, 7),
                "Bilgisayar Mühendisliği", 30, 4, "ayca.celik@ogr.kou.edu.tr", "+90 537 777 88 99",
                "Atatürk Mah., Gazi Cad., Bina No: 7, Daire No: 7, Gebze/Kocaeli", "korfez")
    o["belge"]["tc"] = "01234567890"
    s.append(("07_Ayca_Celik", "Kimlik numarası 0 ile başlıyor ve algoritmaya uymuyor (6.2); veri setiyle de uyuşmaz.", o))

    o = ogrenci("230000008", "Burak Yıldız", tc_tamamla("728394506"), "T.C.", date(2003, 8, 8),
                "Yazılım Mühendisliği", 0, 1, "burak.yildiz@ogr.kou.edu.tr", "+90 538 888 99 00",
                "Fatih Mah., İstiklal Cad., Bina No: 8, Daire No: 8, Darıca/Kocaeli", "anadolu")
    o["belge"]["tel"] = ""
    o["belge"]["imza"] = False
    s.append(("08_Burak_Yildiz", "Öğrenci telefonu yok (e-posta + telefon zorunlu) ve işveren imza/kaşe alanı boş (6.4).", o))

    o = ogrenci("230000009", "Cem Arslan", tc_tamamla("839405617"), "T.C.", date(2004, 9, 9),
                "Bilgisayar Mühendisliği", 40, 2, "cem.arslan@ogr.kou.edu.tr", "+90 539 999 00 11",
                "Kadıköy Mah., Millet Cad., Bina No: 9, Daire No: 9, Karamürsel/Kocaeli", "marmara")
    o["belge"]["dogum"] = "19.09.2004"
    o["belge"]["ogretim_yili"] = "2026-2028 Bahar"
    o["belge"]["gun"] = 25
    s.append(("09_Cem_Arslan", "Doğum tarihi veri setiyle uyuşmuyor; öğretim yılı ardışık değil; staj gün sayısı tarihlerle uyuşmuyor (6.3).", o))

    o = ogrenci("230000010", "Zeynep Doğan", "99" + "623518947", "Yabancı", date(2005, 10, 10),
                "Yazılım Mühendisliği", 20, 6, "zeynep.dogan@ogr.kou.edu.tr", "+90 540 000 11 22",
                "Yenişehir Mah., Vatan Cad., Bina No: 10, Daire No: 10, Gölcük/Kocaeli", "korfez", muhendis=0)
    o["belge"]["tc"] = "98623518947"
    s.append(("10_Zeynep_Dogan", "Yabancı kimlik no 99 ile başlamıyor (6.2); kurumda mühendis yok, en az 1 olmalı (6.5).", o))

    return s
