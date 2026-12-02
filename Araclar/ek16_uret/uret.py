"""Resmi Ek-16 şablonunu 10 senaryoya göre doldurur (docx), kaşe görseli ekler.
Kullanım: python3 uret.py <sablon.docx> <cikti_klasoru>
"""
import os, sys
from docx import Document
from docx.shared import Cm, Pt
from docx.oxml.ns import qn
from PIL import Image, ImageDraw, ImageFont
from ogrenciler import senaryolar

W14 = "http://schemas.microsoft.com/office/word/2010/wordml"
FONT_ADAYLARI = ["/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf", "C:/Windows/Fonts/arialbd.ttf",
                 "/Library/Fonts/Arial Bold.ttf"]
FONT = next((f for f in FONT_ADAYLARI if os.path.exists(f)), None)


def kase_gorseli(yol, firma, yetkili):
    img = Image.new("RGBA", (420, 240), (255, 255, 255, 0))
    d = ImageDraw.Draw(img)
    mavi = (40, 60, 160, 255)
    d.rounded_rectangle((8, 8, 412, 160), radius=18, outline=mavi, width=6)
    f1, f2 = (ImageFont.truetype(FONT, 26), ImageFont.truetype(FONT, 20)) if FONT else (ImageFont.load_default(), ImageFont.load_default())
    d.text((210, 60), firma, font=f1, fill=mavi, anchor="mm")
    d.text((210, 112), "KAŞE", font=f2, fill=mavi, anchor="mm")
    # basit imza çizgisi
    d.line([(60, 215), (120, 180), (160, 225), (210, 185), (260, 222), (330, 190)], fill=(20, 20, 20, 255), width=5)
    img.save(yol)


def hucre_yaz(cell, metin):
    p = cell.paragraphs[0]
    for r in p.runs:
        r.text = ""
    r = p.runs[0] if p.runs else p.add_run()
    r.text = metin
    r.font.size = Pt(9)


def saglik_isaretle(cell, secim):
    sdts = cell._tc.findall(".//" + qn("w:sdt"))
    for i, sdt in enumerate(sdts, start=1):
        cb = sdt.find(".//{%s}checked" % W14)
        t = sdt.find(".//" + qn("w:t"))
        isaretli = i == secim
        cb.set("{%s}val" % W14, "1" if isaretli else "0")
        t.text = "☒" if isaretli else "☐"


def onay_yaz(cell, metin):
    """'Tarih: ... İmza:' satırının (son paragraf) yerine metni yazar."""
    if not metin:
        return
    p = [p for p in cell.paragraphs if "Tarih" in p.text][-1]
    for r in p.runs:
        r.text = ""
    p.runs[0].text = metin


def doldur(sablon, cikti, b, gorsel_klasoru):
    d = Document(sablon)
    t0, t1, t2, t3 = d.tables
    yaz = lambda t, r, c, v: hucre_yaz(t.rows[r].cells[c], str(v))

    yaz(t0, 0, 1, f"{b['tc']} / {b['uyruk']}")
    yaz(t0, 0, 3, b["bolum"])
    yaz(t0, 1, 1, b["ad"])
    yaz(t0, 1, 3, b["onceki"])
    yaz(t0, 2, 1, b["dogum"])
    yaz(t0, 2, 3, b["ogretim_yili"])
    yaz(t0, 3, 1, b["no"])
    yaz(t0, 3, 3, f"{b['email']} / {b['tel']}" if b["tel"] else b["email"])
    yaz(t0, 4, 1, b["adres"])
    saglik_isaretle(t0.rows[4].cells[3], b["saglik"])

    yaz(t1, 0, 1, b["adi"]);     yaz(t1, 0, 3, b["yurtdisi"])
    yaz(t1, 1, 1, b["hizmet"]);  yaz(t1, 1, 3, b["bas"])
    yaz(t1, 2, 1, b["isyeri_tel"])
    yaz(t1, 2, 3, b["bit"])
    yaz(t1, 3, 1, b["fax"]);     yaz(t1, 3, 3, b["gun"])
    yaz(t1, 4, 1, b["isyeri_email"]); yaz(t1, 4, 3, b["haftasonu"])
    yaz(t1, 5, 1, b["web"]);     yaz(t1, 5, 3, b["calisan"])
    yaz(t1, 6, 1, b["muhendis"]); yaz(t1, 6, 3, b["ucret"])
    yaz(t1, 7, 1, b["isyeri_adres"])

    yaz(t2, 0, 1, b["yetkili"])
    yaz(t2, 1, 1, b["gorev"])
    yaz(t2, 2, 1, b["yetkili_email"])
    yaz(t2, 3, 1, b["yetkili_tel"])
    if b["imza"]:
        png = os.path.join(gorsel_klasoru, f"kase_{b['adi'].split()[0]}.png")
        kase_gorseli(png, b["adi"].split(" A.Ş.")[0].split(" Ltd.")[0].upper(), b["yetkili"])
        imza = t2.rows[1].cells[2]
        imza.add_paragraph().add_run().add_picture(png, width=Cm(3.4))

    onay_yaz(t3.rows[0].cells[0], b["ogrenci_onay"])
    onay_yaz(t3.rows[0].cells[1], b["danisman_onay"])
    d.save(cikti)


if __name__ == "__main__":
    sablon, klasor = sys.argv[1], sys.argv[2]
    os.makedirs(klasor, exist_ok=True)
    gorsel = os.path.join(os.path.dirname(os.path.abspath(__file__)), "gorseller")
    os.makedirs(gorsel, exist_ok=True)
    for ad, _, o in senaryolar():
        b = o["belge"]
        doldur(sablon, os.path.join(klasor, f"Ek16_{ad}.docx"), b, gorsel)
    print("tamam")
