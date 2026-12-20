# Basılı Ek-16nın telefonla çekilmiş fotoğrafını taklit eder (masa, perspektif, gölge, bulanıklık, JPEG).
# Kullanım: pdftoppm -r 250 -png -singlefile Ek16_01_Ahmet_Yilmaz.pdf sayfa && python3 telefon_fotografi.py sayfa.png cikti_klasoru
import cv2, numpy as np, sys
src = cv2.imread('sys.argv[1]')
h, w = src.shape[:2]
rng = np.random.default_rng(7)

def foto(ad, persp, aci, golge, bulanik, kalite, kenar=0.12):
    # Masa (arka plan) üzerinde sayfa: perspektif + döndürme
    W, H = int(w*(1+2*kenar)), int(h*(1+2*kenar))
    masa = np.full((H, W, 3), (70, 85, 95), np.uint8)
    masa = cv2.add(masa, rng.integers(0, 25, (H, W, 3), dtype=np.uint8))
    ox, oy = w*kenar, h*kenar
    p = persp
    dst = np.float32([[ox + w*p*0.6, oy + h*p*0.3], [ox + w*(1-p*0.2), oy], [ox + w, oy + h*(1-p*0.4)], [ox + w*p, oy + h]])
    M = cv2.getPerspectiveTransform(np.float32([[0,0],[w,0],[w,h],[0,h]]), dst)
    R = np.vstack([cv2.getRotationMatrix2D((W/2, H/2), aci, 1.0), [0,0,1]])
    M = R @ M
    sayfa = cv2.warpPerspective(src, M, (W, H), borderValue=(0,0,0))
    maske = cv2.warpPerspective(np.full((h,w),255,np.uint8), M, (W,H))
    img = np.where(maske[...,None] > 0, sayfa, masa)
    # Işık: sol üstten sağ alta gradyan + yumuşak gölge
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
    isik = 1.0 - golge*(0.6*xx/W + 0.4*yy/H)
    golge_bolge = np.exp(-(((xx-W*0.8)/(W*0.25))**2 + ((yy-H*0.2)/(H*0.2))**2)) * golge * 0.8
    img = np.clip(img.astype(np.float32) * (isik - golge_bolge)[...,None] * np.array([1.0, 0.97, 0.92]), 0, 255).astype(np.uint8)
    if bulanik: img = cv2.GaussianBlur(img, (0,0), bulanik)
    img = cv2.add(img, rng.integers(0, 8, img.shape, dtype=np.uint8))
    cv2.imwrite(f'{sys.argv[2]}/{ad}.jpg', img, [cv2.IMWRITE_JPEG_QUALITY, kalite])

foto('t1_hafif', 0.02, 1.5, 0.15, 0.6, 88)
foto('t2_orta', 0.05, -3, 0.30, 1.0, 82)
foto('t3_zor', 0.09, 4, 0.45, 1.4, 75)
