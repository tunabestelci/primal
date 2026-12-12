# Primal - tas dokusu kaynak haritalari (bir kerelik on isleme; Blender gerektirmez).
# CC0 tarama dokularindan (Poly Haven: tiger_rock, lichen_rock) stilize, yumusatilmis, dosemeli 1024px kaynaklar uretir:
#   stone_granite_h.png  : asinmis granit yuzey yuksekligi (yumru, gozenek; catlak yok)  16 bit
#   stone_strata_h.png   : katmanli/pul pul asinmis tas yuksekligi (yatay katman)          16 bit
#   stone_lichen_m.png   : liken maskesi (soluk adaciklar)                                  8 bit
#   stone_mottle.png     : dogal renk dalgalanmasi (granit benek/leke, yuksek geciren)      8 bit
# primal_stonetex bu dosyalari kutu (triplanar) izdusumle obje uzayinda orneklemektedir -> UV dikisi yok.
# Kullanim:  python -I primal_stonesrc.py <tarama_doku_klasoru>
import sys, os
import numpy as np
from PIL import Image

Image.MAX_IMAGE_PIXELS = None
SRC = sys.argv[1] if len(sys.argv) > 1 else "D:/unity oyun/primal/Captures/agents/rocks/src/scans/textures"
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "source", "stone")
N = 1024


def load(name):
    im = Image.open(os.path.join(SRC, name))
    a = np.asarray(im).astype(np.float64)
    if a.ndim == 3:
        a = a[..., :3]
    return a


def down(a, n=N):
    """Kutu ortalamasi ile kucult (dosemelilik bozulmaz)."""
    k = a.shape[0] // n
    if a.ndim == 2:
        return a.reshape(n, k, n, k).mean(axis=(1, 3))
    return a.reshape(n, k, n, k, a.shape[2]).mean(axis=(1, 3))


def blur(a, sigma):
    """Dairesel (sarmali) Gauss bulaniklik: FFT ile, kenarlar dosemeli kalir."""
    if sigma <= 0:
        return a
    n = a.shape[0]
    f = np.fft.fftfreq(n)
    g = np.exp(-2.0 * (np.pi * sigma) ** 2 * (f[:, None] ** 2 + f[None, :] ** 2))
    if a.ndim == 2:
        return np.real(np.fft.ifft2(np.fft.fft2(a) * g))
    return np.stack([np.real(np.fft.ifft2(np.fft.fft2(a[..., i]) * g)) for i in range(a.shape[2])], -1)


def heal_row(a, row=918, fade=70):
    """tiger_rock taramasindaki yatay dikis (basamak) izi: sutun basina basamak farkini olc, dikisin altinda
    yumusakca sondurerek cikar -> keskin cizgi yerine fark edilmeyen hafif egim (dosemelilik korunur)."""
    up = a[row - 9:row - 2].mean(axis=0)
    dn = a[row + 2:row + 9].mean(axis=0)
    d = dn - up
    f = np.fft.fftfreq(d.shape[0])
    g1 = np.exp(-2.0 * (np.pi * 5.0) ** 2 * f ** 2)
    d = np.real(np.fft.ifft(np.fft.fft(d, axis=0) * (g1 if d.ndim == 1 else g1[:, None]), axis=0))
    y = np.arange(a.shape[0]) - row
    ramp = np.where(y < -2, 0.0, np.clip(1.0 - (y + 2) / float(fade), 0.0, 1.0)) * ss(-3.0, 1.0, y)
    out = a - (ramp[:, None] * d[None] if a.ndim == 2 else ramp[:, None, None] * d[None])
    # ince cizginin kendisi: dar bandi ayni dokunun baska bir yerinden yama ile ort (yumusak kenarli)
    w = ss(11.0, 5.0, np.abs(y + 1.0))
    patch = np.roll(np.roll(out, 301, 0), 517, 1)
    patch = patch - blur(patch, 14.0) + blur(out, 14.0)      # yamanin yerel ortalamasi cevreye uysun
    w = w[:, None] if a.ndim == 2 else w[:, None, None]
    return out * (1.0 - w) + patch * w


def norm01(a, lo=0.5, hi=99.5):
    p0, p1 = np.percentile(a, lo), np.percentile(a, hi)
    return np.clip((a - p0) / (p1 - p0 + 1e-9), 0.0, 1.0)


def ss(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def save16(a, name):
    Image.fromarray((np.clip(a, 0, 1) * 65535.0 + 0.5).astype(np.uint16)).save(os.path.join(OUT, name))


def save8(a, name):
    Image.fromarray((np.clip(a, 0, 1) * 255.0 + 0.5).astype(np.uint8)).save(os.path.join(OUT, name))


os.makedirs(OUT, exist_ok=True)

# granit: tiger_rock yuksekligi; cok ince tane yumusatilir, buyuk egim (tarama egimi) cikarilir
g = heal_row(down(load("tiger_rock_disp_4k.png")))
g = g - blur(g, 160.0) * 0.85                     # cok genis egimi bastir (form tasin kendi geometrisinden gelir)
g = blur(g, 1.4)                                  # stilize: kenarlari yumusat
save16(norm01(g), "stone_granite_h.png")

# katman: lichen_rock yuksekligi (yatay pul/katman); keskin basamaklar yumusatilir
s = load("lichen_rock_disp_4k.png")
s = s.mean(axis=2) if s.ndim == 3 else s
s = down(s)
s = s - blur(s, 200.0) * 0.8
s = blur(s, 2.2)
save16(norm01(s), "stone_strata_h.png")

# liken maskesi: lichen_rock renginde soluk yesil-gri adaciklar (koyu kirmizi-kahve taban uzerinde)
d = down(load("lichen_rock_diff_4k.jpg")) / 255.0
lum = blur(d.mean(axis=2), 1.5)
warm = blur(d[..., 0] - d[..., 2], 1.5)            # tas: kirmizi > mavi ; liken: notr/mavimsi
m = ss(0.21, 0.34, lum) * ss(0.095, 0.055, warm)
m = blur(m, 1.0)
save8(norm01(m, 1.0, 99.8), "stone_lichen_m.png")

# benek/leke: tiger_rock renk parlakligi, genis egim cikarilmis (yalnizca orta-ince dalgalanma)
t = heal_row(down(load("tiger_rock_diff_4k.jpg")) / 255.0)
tl = t @ np.array((0.3, 0.55, 0.15))
tl = tl - blur(tl, 90.0)
tl = blur(tl, 1.0)
save8(norm01(tl, 1.0, 99.0), "stone_mottle.png")
print("ok", OUT)
