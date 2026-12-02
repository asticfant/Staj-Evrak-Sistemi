"""TestVerileri klasörünü yeniden üretir: Ek16/ altındaki 10 senaryo (docx + pdf) ve OgrenciVeriSeti.xlsx.
Kullanım: python3 veriseti.py <repo_kok_klasoru>
Gerekenler: python-docx, openpyxl, Pillow, LibreOffice (soffice, PDF dönüşümü için).
"""
import glob, os, subprocess, sys, tempfile
import openpyxl
from openpyxl.styles import Font, PatternFill, Alignment
from ogrenciler import senaryolar, SAGLIK, ISYERLERI
import uret

REPO = sys.argv[1]
TV = os.path.join(REPO, "TestVerileri")
EK16 = os.path.join(TV, "Ek16")
SABLON = os.path.join(EK16, "Ek16_Sablon.docx")  # boş resmi form (elle değiştirilmez)

for f in glob.glob(os.path.join(EK16, "Ek16_[0-9]*")):
    os.remove(f)

gorsel = tempfile.mkdtemp()  # kaşe görselleri belgeye gömülür, ayrıca saklanmaz
for ad, _, o in senaryolar():
    uret.doldur(SABLON, os.path.join(EK16, f"Ek16_{ad}.docx"), o["belge"], gorsel)
subprocess.run("soffice --headless --convert-to pdf --outdir . Ek16_[0-9]*.docx", shell=True, cwd=EK16,
               stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, check=True)

# ---- Veri seti ----
SUTUNLAR = ["AdSoyad", "TcKimlikNo", "Uyruk", "OgrenciNo", "DogumTarihi", "Adres", "Bolum",
            "Ek16TeslimYili", "OncekiStajGunSayisi", "Email", "Telefon", "SaglikYardimiStatusu"]
ESKI_SAGLIK = {"Var": SAGLIK[1], "Yok": SAGLIK[6]}

eski = openpyxl.load_workbook(os.path.join(TV, "OgrenciVeriSeti.xlsx")).active
senaryo_nolari = {o["dogru"]["OgrenciNo"] for _, _, o in senaryolar()}
eski_satirlar = [list(r) for r in eski.iter_rows(min_row=2, values_only=True)
                 if r[0] and str(r[3]) not in senaryo_nolari]

wb = openpyxl.Workbook()
ws = wb.active
ws.title = "Ogrenciler"
ws.append(SUTUNLAR)
for _, _, o in senaryolar():
    ws.append([o["dogru"][s] for s in SUTUNLAR])
for r in eski_satirlar:
    r[11] = ESKI_SAGLIK.get(r[11], SAGLIK[2])
    ws.append(r[:12])

baslik = Font(bold=True, color="FFFFFF")
dolgu = PatternFill("solid", fgColor="1F2B4D")
for c in ws[1]:
    c.font, c.fill = baslik, dolgu
for row in ws.iter_rows(min_row=2):
    row[4].number_format = "dd.mm.yyyy"
    for i in (1, 3):
        row[i].number_format = "@"
        row[i].value = str(row[i].value)
genislik = [22, 14, 10, 12, 12, 70, 26, 12, 10, 32, 20, 70]
for i, g in enumerate(genislik):
    ws.column_dimensions[chr(65 + i)].width = g
ws.freeze_panes = "A2"

ws2 = wb.create_sheet("Senaryolar")
ws2.append(["Belge", "Öğrenci no", "Senaryo"])
for c in ws2[1]:
    c.font, c.fill = baslik, dolgu
for ad, aciklama, o in senaryolar():
    ws2.append([f"Ek16_{ad}", o["dogru"]["OgrenciNo"], aciklama])
ws2.column_dimensions["A"].width = 28
ws2.column_dimensions["B"].width = 12
ws2.column_dimensions["C"].width = 110
wb.save(os.path.join(TV, "OgrenciVeriSeti.xlsx"))

# Hatalı test dosyasında sağlık sütununu da resmi seçeneklere çevir
hf = os.path.join(TV, "OgrenciVeriSeti_HataliTest.xlsx")
hw = openpyxl.load_workbook(hf)
for row in hw.active.iter_rows(min_row=2):
    if row[11].value in ESKI_SAGLIK:
        row[11].value = ESKI_SAGLIK[row[11].value]
hw.save(hf)
print("tamam", ws.max_row - 1, "kayıt")
