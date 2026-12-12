# Primal - Tur kutuphanesi 2 (kademe 1-5). Once core, assets, creature, kit, bestiary exec edilmeli.
# Eksen: +Y on, +Z yukari, metre. Her fonksiyon FBX'i Assets/_Game/Art/Models/Creatures'a yazar.

PREV_DIR = "D:/unity oyun/primal/Captures/blender"


def _prev(C, name, size, h):
    import os
    os.makedirs(PREV_DIR, exist_ok=True)
    preview(name, PREV_DIR + "/" + name + "_side.png", (size * 2.6, size * 0.4, h * 1.1), (0, 0, h * 0.75), lens=50)
    preview(name, PREV_DIR + "/" + name + "_34.png", (size * 1.5, size * 1.9, h * 1.6), (0, size * 0.1, h * 0.7), lens=50)


# ======================================================================
# COMPSOGNATHUS - kademe 1. ~1 m boy, 4 kg. Suru halinde, cevik, kucuk isiriklar.

def compsognathus():
    C = Creature("Compsognathus", res=0.0045)
    olive, back, belly = hexc('7E9A3E'), hexc('4F6B2A'), hexc('EBDD94')
    stripe, headc, crest = hexc('33421C'), hexc('5E7A30'), hexc('E2742B')

    C.ellip((0, 0.02, 0.34), (0.075, 0.15, 0.085))
    C.ball((0, 0.12, 0.37), 0.072)
    C.ball((0, -0.08, 0.355), 0.08)
    C.chain([(0, 0.15, 0.39), (0, 0.22, 0.46), (0, 0.27, 0.53)], [0.05, 0.036, 0.03])
    # bas: iri goz cukurlu, ince burun
    C.ellip((0, 0.31, 0.57), (0.046, 0.062, 0.047))
    C.chain([(0, 0.335, 0.562), (0, 0.405, 0.543)], [0.034, 0.019])
    for sx in (-1, 1):
        C.ball((sx * 0.024, 0.395, 0.556), 0.006, neg=True)       # burun deligi
    C.ellip((0, 0.36, 0.533), (0.022, 0.047, 0.013))           # alt cene
    C.ellip((0, 0.37, 0.545), (0.03, 0.05, 0.0035), neg=True)    # agiz cizgisi
    for sx in (-1, 1):
        C.bump((sx * 0.03, 0.315, 0.588), 0.012, 0.004)          # kas kemeri
    C.chain([(0, -0.12, 0.365), (0, -0.3, 0.352), (0, -0.5, 0.325), (0, -0.7, 0.29)], [0.066, 0.042, 0.022, 0.007])

    legs = {}
    for sx, side in ((-1, 'L'), (1, 'R')):
        bk = [(sx * 0.055, -0.06, 0.33), (sx * 0.068, 0.01, 0.2), (sx * 0.062, -0.065, 0.085), (sx * 0.06, -0.03, 0.02), (sx * 0.06, 0.04, 0.0)]
        paw_leg(C, bk, [0.052, 0.028, 0.016, 0.012], hind=True)
        C.ellip((sx * 0.06, -0.035, 0.275), (0.04, 0.062, 0.07))
        legs[side] = (None, bk)
    arms = {}
    for sx, side in ((-1, 'L'), (1, 'R')):
        a = [(sx * 0.045, 0.14, 0.33), (sx * 0.055, 0.17, 0.27), (sx * 0.048, 0.205, 0.255)]
        C.chain(a, [0.017, 0.011, 0.008])
        arms[side] = (a[0], a[2])

    eyes = [Vector((sx * 0.036, 0.322, 0.585)) for sx in (-1, 1)]

    def col(co, n):
        c = mix(olive, back, smoothstep(0.1, 0.8, n.z))
        c = mix(c, belly, smoothstep(-0.1, -0.65, n.z))
        if n.z > 0.0 and co.y < 0.2:
            band = 0.5 + 0.5 * math.sin(co.y * 75.0)
            c = mix(c, stripe, smoothstep(0.55, 0.8, band) * smoothstep(0.0, 0.5, n.z) * 0.85)
        if co.y > 0.25 and co.z > 0.5:
            c = mix(c, headc, 0.5)
        if co.y > 0.15 and n.z < -0.2:
            c = mix(c, hexc('F5ECC0'), 0.6)                     # acik girtlak
        for e in eyes:
            c = mix(c, hexc('F0D27A'), smoothstep(0.028, 0.02, (co - e).length))
        if co.z < 0.03:
            c = mix(c, hexc('3A3324'), 0.6)
        return with_alpha(c, 0.0)
    C.paint_fn = col

    for i, sx in enumerate((-1, 1)):
        b = B()
        eye_part(b, eyes[i], 0.02, (sx * 0.85, 0.45, 0.15), hexc('2B1A08'))
        C.part(b, 'Head')
        side = 'L' if sx < 0 else 'R'
        bk = legs[side][1]
        bird_foot(C, bk, sx, 'HoofB_' + side, toe_len=0.04, toe_r=0.0065, claw_len=0.011, claw_col=hexc('2E2A22'),
                  spread=22.0, hallux=0.28, as_parts=hexc('6E8A38'))
        b = B()
        claws(b, arms[side][1], (0, 0.5, -1), 2, 0.008, 0.015, 0.0035, hexc('2E2A22'))
        C.part(b, 'Arm_' + side)
    # kucuk tuy ibik
    b = B()
    tuft_part(b, (0, 0.3, 0.598), (0, -0.7, 1), 0.06, 0.008, crest, hexc('8A2E14'), n=6, spread=0.35, seed=3)
    C.part(b, 'Head')
    for k, (y, z, bone) in enumerate(((0.255, 0.53, 'Neck2'), (0.23, 0.49, 'Neck2'), (0.2, 0.455, 'Neck1'), (0.17, 0.425, 'Neck1'), (0.12, 0.415, 'Spine'), (0.06, 0.42, 'Spine'))):
        b = B()
        tuft_part(b, (0, y, z + 0.022), (0, -0.8, 0.7), 0.045 - k * 0.004, 0.007, crest, hexc('8A2E14'), n=4, spread=0.3, seed=4 + k)
        C.part(b, bone)

    skeleton(C, [(0, -0.1, 0.345), (0, 0.02, 0.35), (0, 0.14, 0.37)],
             [(0, 0.15, 0.39), (0, 0.22, 0.46), (0, 0.27, 0.53)], (0, 0.415, 0.54),
             tail=[(0, -0.12, 0.365), (0, -0.3, 0.352), (0, -0.5, 0.325), (0, -0.72, 0.285)],
             legs=legs, jaw=[(0, 0.32, 0.545), (0, 0.4, 0.528)], arms=arms)
    r = C.build(target_tris=9000, ao_strength=0.55, ao_dist=0.05)
    _prev(C, "Compsognathus", 0.9, 0.5)
    return r


# ======================================================================
# PROTOCERATOPS - kademe 1. ~1.8 m, 150 kg. Gagali, yakali kucuk boynuzsuz seratops. Sikistirinca tos vurur.

def protoceratops():
    """Protoceratops andrewsi: buyuk bas (gaga + derin burun + geriye-yukari kalkan yaka), kisa kalin boyun,
    yuksek kalca, sirt one dogru alcalir; yandan basik, derin (ust kenari kabarik) kuyruk; arka bacaklar uzun.
    Arka ayak 4 parmak (kurek gibi yassi toynak-tirnak), on ayak 5 kisa parmak, disa donuk."""
    C = Creature("Protoceratops", res=0.0075)
    sand, back, belly = hexc('CDA76C'), hexc('8C6644'), hexc('F1E3C4')
    rust, spot, beak = hexc('B5532F'), hexc('F2E1B8'), hexc('3A302C')

    # ---- govde: ustten fici, yandan kalcaya dogru yukselen sirt
    C.ellip((0, 0.04, 0.46), (0.19, 0.34, 0.18))
    C.ellip((0, 0.27, 0.44), (0.17, 0.18, 0.16))           # gogus
    C.ellip((0, -0.27, 0.52), (0.16, 0.2, 0.17))           # kalca (en yuksek nokta)
    C.ellip((0, -0.02, 0.36), (0.16, 0.27, 0.1))           # karin
    C.ellip((0, -0.12, 0.6), (0.09, 0.3, 0.06))            # sirt cizgisi (omurga)
    # ---- kuyruk: yandan basik, ustte yuksek omur dikeni sirti
    tpts = [(-0.4, 0.53, 0.1, 0.12), (-0.55, 0.5, 0.082, 0.125), (-0.7, 0.46, 0.066, 0.11), (-0.84, 0.41, 0.05, 0.09),
            (-0.98, 0.36, 0.04, 0.07), (-1.1, 0.3, 0.026, 0.045), (-1.2, 0.25, 0.014, 0.022)]
    for k in range(len(tpts) - 1):
        y0, z0, w0, h0 = tpts[k]
        y1, z1, w1, h1 = tpts[k + 1]
        for t in (0.0, 0.5):
            y, z = y0 + (y1 - y0) * t, z0 + (z1 - z0) * t
            C.ellip((0, y, z + (h0 + (h1 - h0) * t) * 0.15), (w0 + (w1 - w0) * t, 0.09, h0 + (h1 - h0) * t))
    # ---- boyun
    C.chain([(0, 0.36, 0.5), (0, 0.47, 0.53)], [0.12, 0.11])
    # ---- bas
    C.ellip((0, 0.58, 0.54), (0.11, 0.13, 0.12))           # kafatasi
    C.ellip((0, 0.71, 0.5), (0.062, 0.1, 0.095))           # derin, dar burun
    C.chain([(0, 0.66, 0.53), (0, 0.79, 0.52)], [0.075, 0.05])  # gagaya dogru incelen burun
    C.chain([(0, 0.63, 0.62), (0, 0.78, 0.565)], [0.045, 0.032])   # burun sirti
    C.ball((0, 0.74, 0.595), 0.028)                        # burun kemigi tumsegi
    C.ellip((0, 0.7, 0.4), (0.055, 0.13, 0.045))           # alt cene
    C.ellip((0, 0.74, 0.445), (0.065, 0.13, 0.005), neg=True)
    for sx in (-1, 1):
        C.ellip((sx * 0.095, 0.6, 0.46), (0.035, 0.045, 0.055), rot=roty(sx * 25))   # elmacik (jugal) cikintisi
        C.ball((sx * 0.11, 0.6, 0.42), 0.02)
        C.ball((sx * 0.03, 0.85, 0.53), 0.011, neg=True)                              # burun deligi
    # ---- yaka (frill): kafatasinin arkasindan geriye-yukari, ince, kenari kalin
    fb, ft = Vector((0, 0.52, 0.6)), Vector((0, 0.3, 0.75))
    fd = (ft - fb).normalized()
    for k, (t, w, th) in enumerate(((0.0, 0.1, 0.05), (0.3, 0.16, 0.03), (0.6, 0.21, 0.024), (0.88, 0.23, 0.022))):
        C.ellip(fb.lerp(ft, t), (w, 0.08, th), rot=_orient(fd, (1, 0, 0)))
    for sx in (-1, 1):                                      # yaka kenari (squamosal kemik)
        C.chain([(sx * 0.1, 0.55, 0.53), (sx * 0.18, 0.46, 0.6), (sx * 0.23, 0.37, 0.68), (sx * 0.16, 0.29, 0.77)],
                [0.02, 0.022, 0.022, 0.02])
    C.chain([(-0.16, 0.29, 0.77), (0, 0.27, 0.785), (0.16, 0.29, 0.77)], [0.02, 0.022, 0.02])

    front = [(0.14, 0.3, 0.4), (0.18, 0.25, 0.25), (0.175, 0.29, 0.11), (0.18, 0.31, 0.035), (0.18, 0.37, 0.0)]
    back_ = [(0.14, -0.28, 0.5), (0.165, -0.16, 0.31), (0.155, -0.32, 0.14), (0.155, -0.29, 0.045), (0.155, -0.2, 0.0)]
    legs = quad_legs(C, front, back_, [0.075, 0.05, 0.034, 0.03], [0.1, 0.062, 0.04, 0.034],
                     thigh=((0.14, -0.24, 0.42), (0.09, 0.15, 0.15)), upper=((0.15, 0.29, 0.36), (0.065, 0.08, 0.09)),
                     leg=paw_leg)

    eyes = [Vector((sx * 0.1, 0.65, 0.58)) for sx in (-1, 1)]

    def col(co, n):
        c = mix(sand, back, smoothstep(0.2, 0.85, n.z) * smoothstep(0.3, 0.6, co.z))
        c = mix(c, belly, smoothstep(-0.15, -0.65, n.z))
        if n.z > 0.2:
            c = mix(c, back, spots(co, 9.0, 0.25, 4.0) * 0.6)
        # yaka: kenari pas rengi, ic yuzde acik benekler
        if co.y < 0.56 and co.z > 0.6 and co.y > 0.28:
            rel = co - fb
            along = rel.dot(fd)
            r = max(abs(co.x) / 0.23, along / 0.3)
            c = mix(c, rust, smoothstep(0.55, 0.95, r) * 0.9)
            c = mix(c, spot, spots(co, 18.0, 0.3, 9.0) * smoothstep(0.85, 0.5, r) * 0.6)
        for e in eyes:
            c = mix(c, belly, smoothstep(0.045, 0.03, (co - e).length) * 0.6)
        if co.y > 0.8 and co.z < 0.6:
            c = mix(c, beak, smoothstep(0.8, 0.86, co.y) * 0.8)
        if co.z < 0.05:
            c = mix(c, hexc('5A4636'), 0.5)
        return with_alpha(c, 0.0)
    C.paint_fn = col

    nail = hexc('3D3028')
    for i, sx in enumerate((-1, 1)):
        side = 'L' if sx < 0 else 'R'
        b = B()
        eye_part(b, eyes[i], 0.026, (sx * 0.9, 0.35, 0.15), hexc("2B1A0C"))
        C.part(b, 'Head')
        f, bk = legs[side]
        # on: 5 kisa parmak, disa donuk, kut tirnakli (V. parmak tirnaksiz)
        digit_foot(C, f, sx, 'HoofF_' + side,
                   [dict(a=-42, L=0.03, r=0.013, nw=1.1, nl=1.2), dict(a=-18, L=0.04, r=0.014, nw=1.1, nl=1.3),
                    dict(a=6, L=0.045, r=0.014, nw=1.1, nl=1.3), dict(a=30, L=0.035, r=0.012, nw=1.0, nl=1.1),
                    dict(a=52, L=0.022, r=0.01, nail=None)],
                   (0.036, 0.03, 0.045, 0.012), nail, toe_in=-12.0, ankle_r=0.03)
        # arka: 4 parmak, I kisa ve ice-yukarida; yassi kurek tirnaklar
        digit_foot(C, bk, sx, 'HoofB_' + side,
                   [dict(a=-38, L=0.03, r=0.013, nw=1.0, nl=1.4, lift=0.006), dict(a=-14, L=0.06, r=0.017, nw=1.05, nl=1.6),
                    dict(a=4, L=0.072, r=0.019, nw=1.05, nl=1.7), dict(a=24, L=0.056, r=0.016, nw=1.0, nl=1.5)],
                   (0.045, 0.045, 0.055, 0.015), nail, toe_in=-4.0, ankle_r=0.034)
    # gaga: ust gaga asagi kivrik, keskin uclu; alt gaga icine oturur
    b = B()
    talon(b, (0, 0.77, 0.545), (0, 1, -0.3), 0.125, 0.05, beak, curl=1.0, flat=0.55, bend=(0, 0, -1), sides=10, segs=8,
          power=0.7, tip=0.06)
    C.part(b, 'Head', gloss=0.4)
    b = B()
    talon(b, (0, 0.78, 0.42), (0, 1, 0.2), 0.07, 0.03, beak, curl=0.4, flat=0.6, bend=(0, 0, 1), sides=8, segs=5,
          power=0.7, tip=0.1)
    C.part(b, 'Jaw', gloss=0.4)

    skeleton(C, [(0, -0.42, 0.56), (0, -0.05, 0.52), (0, 0.34, 0.48)],
             [(0, 0.38, 0.5), (0, 0.46, 0.52), (0, 0.54, 0.54)], (0, 0.9, 0.47),
             tail=[(0, -0.42, 0.57), (0, -0.66, 0.5), (0, -0.92, 0.38), (0, -1.2, 0.26)],
             legs=legs, jaw=[(0, 0.6, 0.46), (0, 0.85, 0.42)])
    r = C.build(target_tris=16000, ao_strength=0.6, ao_dist=0.12)
    _prev(C, "Protoceratops", 1.6, 0.8)
    return r


# ======================================================================
# yardimci: dort ayakli bacak cifti + toynak/pence parcasi

def quad_legs(C, front, back, rf, rb, thigh=None, upper=None, foot=False, leg=None):
    """front/back: sx=+1 icin 5 nokta; L/R simetrik uretir. thigh/upper: (merkez, yari-eksen) kas elipsi.
    foot=True: hacim yalnizca pts[0..3]'e kadar (ayak primal_anatomy ile ayrica kurulur).
    leg: hoof_leg / paw_leg / pillar_leg (primal_anatomy) -> eklem ve tendon sekilli bacak (foot=True gibi)."""
    legs = {}
    lv = leg_upper if foot else leg_volume
    for sx, side in ((-1, 'L'), (1, 'R')):
        f = [(sx * p[0], p[1], p[2]) for p in front]
        bk = [(sx * p[0], p[1], p[2]) for p in back]
        if leg:
            leg(C, f, rf, hind=False)
            leg(C, bk, rb, hind=True)
        else:
            lv(C, f, rf)
            lv(C, bk, rb)
        if thigh:
            C.ellip((sx * thigh[0][0], thigh[0][1], thigh[0][2]), thigh[1])
        if upper:
            C.ellip((sx * upper[0][0], upper[0][1], upper[0][2]), upper[1])
        legs[side] = (f, bk)
    return legs


def paws(C, legs, r, col, claw_len=0.0, n=4, hoof=False, toes=0):
    for side, (f, bk) in legs.items():
        for pts, bone in ((f, 'HoofF_' + side), (bk, 'HoofB_' + side)):
            if pts is None:
                continue
            b = B()
            if hoof:
                hoof_part(b, (pts[3][0], pts[3][1], 0.0), r, r * 1.1, col, toes=toes)
            else:
                b.blob(Vector((pts[3][0], pts[3][1] + r * 0.3, r * 0.45)), (r * 1.0, r * 1.2, r * 0.5), 2, 0.0, 0, col[0] if isinstance(col, list) else col)
                if claw_len > 0:
                    C.part(b, bone)
                    b = B()
                    claws(b, (pts[3][0], pts[3][1] + r * 1.3, r * 0.3), (0, 1, 0), n, r * 0.45, claw_len, r * 0.18,
                          col[1] if isinstance(col, list) else hexc('2E2A22'))
            C.part(b, bone)


# ======================================================================
# SMILODON - kademe 3. 300 kg kilic disli kedi. Saldirgan: pusuya yatar, atilir, isirir.

def smilodon():
    C = Creature("Smilodon", res=0.011)
    tawny, back, belly = hexc('C99A5B'), hexc('9A6C3C'), hexc('F2E6CC')
    spotc, nose, sabre, mask = hexc('7E5630'), hexc('2E1E1C'), hexc('F2EAD6'), hexc('6E4A2A')

    # gogus kafesi + ince bel + kalca (kedi silueti)
    C.ball((0, 0.36, 0.86), 0.27)
    C.ellip((0, 0.12, 0.85), (0.23, 0.32, 0.26))
    C.ellip((0, -0.18, 0.84), (0.18, 0.25, 0.19))
    C.ball((0, -0.44, 0.84), 0.21)
    for sx in (-1, 1):
        C.ellip((sx * 0.14, 0.4, 0.99), (0.08, 0.15, 0.15))     # kurek kemikleri
    C.chain([(0, 0.5, 0.98), (0, 0.66, 1.08)], [0.17, 0.135])
    # bas (buyuk kedi): yuvarlak genis kafatasi, hafif alin kirilmasi, KISA-GENIS kutu burun, derin cene + cene flansi
    C.ellip((0, 0.79, 1.17), (0.19, 0.17, 0.155))             # kafatasi
    C.ellip((0, 0.8, 1.255), (0.12, 0.12, 0.07))              # alin kubbesi
    for sx in (-1, 1):
        C.ball((sx * 0.125, 0.85, 1.1), 0.09)                 # guclu elmacik / yanak
        C.ellip((sx * 0.08, 0.905, 1.215), (0.05, 0.04, 0.025))   # kas cikintisi (goz ustu)
    C.ellip((0, 0.94, 1.14), (0.065, 0.11, 0.05))             # burun kopru (alindan hafif kirilarak iner)
    C.ellip((0, 0.965, 1.085), (0.11, 0.085, 0.075))          # genis kutu burun
    for sx in (-1, 1):
        C.ball((sx * 0.05, 1.0, 1.065), 0.052)                # dolgun biyik yastiklari
    C.ellip((0, 1.03, 1.108), (0.042, 0.026, 0.028))          # burun derisi (ucgen boyanir)
    C.ellip((0, 0.92, 0.99), (0.085, 0.11, 0.048))            # derin alt cene
    C.ellip((0, 0.985, 0.955), (0.05, 0.042, 0.05))           # cene flansi (kilic dislerin yaslandigi)
    C.ellip((0, 0.985, 1.032), (0.1, 0.1, 0.005), neg=True)   # agiz cizgisi
    C.chain([(0, -0.6, 0.9), (0, -0.74, 0.85), (0, -0.84, 0.76)], [0.06, 0.045, 0.035])

    front = [(0.17, 0.4, 0.76), (0.19, 0.46, 0.46), (0.17, 0.44, 0.2), (0.17, 0.46, 0.065), (0.17, 0.53, 0.0)]
    back_ = [(0.15, -0.45, 0.8), (0.17, -0.28, 0.5), (0.16, -0.5, 0.22), (0.16, -0.47, 0.06), (0.16, -0.41, 0.0)]
    legs = quad_legs(C, front, back_, [0.13, 0.095, 0.058, 0.05], [0.15, 0.085, 0.05, 0.045],
                     thigh=((0.15, -0.38, 0.68), (0.1, 0.18, 0.2)), upper=((0.17, 0.4, 0.68), (0.1, 0.13, 0.17)),
                     leg=paw_leg)

    eyes = [Vector((sx * 0.083, 0.9, 1.19)) for sx in (-1, 1)]     # one bakan, kas altina gomulu

    def col(co, n):
        c = mix(tawny, back, smoothstep(0.25, 0.9, n.z) * smoothstep(0.75, 1.0, co.z))
        c = mix(c, belly, smoothstep(-0.1, -0.6, n.z))
        if co.y < 0.7 and co.z > 0.25:
            c = mix(c, spotc, spots(co, 12.0, 0.3, 2.0) * 0.6 * smoothstep(-0.3, 0.3, n.z))
        if co.y > 0.7:
            # alin cizgileri (ince tekir), beyaz biyik yastiklari + cene, koyu dudak
            if co.z > 1.2 and co.y < 0.95:
                c = mix(c, mask, smoothstep(0.6, 0.85, 0.5 + 0.5 * math.sin(co.x * 75.0)) * 0.55)
            for px in (-0.05, 0.05):
                d = (co - Vector((px, 1.0, 1.065))).length
                c = mix(c, belly, smoothstep(0.075, 0.04, d) * 0.8)
            d = (co - Vector((0.0, 0.97, 0.97))).length
            c = mix(c, belly, smoothstep(0.09, 0.045, d) * 0.8)
            # biyik noktalari (yastik ustunde siralar)
            if co.y > 0.99 and 1.05 < co.z < 1.1 and abs(co.x) > 0.02:
                c = mix(c, hexc('5A3E28'), smoothstep(0.55, 0.8, 0.5 + 0.5 * math.sin(co.z * 260.0) * math.sin(co.x * 220.0)) * 0.5)
            # ucgen burun derisi (koyu) + dikey filtrum
            if co.y > 0.995:
                hw = min(0.004 + max(0.0, co.z - 1.083) * 0.85, 0.04)
                c = mix(c, nose, smoothstep(hw + 0.004, hw - 0.002, abs(co.x)) * smoothstep(1.078, 1.088, co.z)
                        * smoothstep(1.136, 1.126, co.z) * smoothstep(1.0, 1.02, co.y) * 0.95)
                c = mix(c, nose, smoothstep(0.006, 0.002, abs(co.x)) * smoothstep(1.035, 1.045, co.z) * smoothstep(1.09, 1.08, co.z) * 0.8)
            # dudak cizgisi: filtrumdan yanlara asagi kivrilir
            lip = 1.042 - 3.0 * co.x * co.x
            c = mix(c, hexc('3A2A20'), smoothstep(0.01, 0.003, abs(co.z - lip)) * smoothstep(0.9, 0.97, co.y) * 0.7)
        for e in eyes:
            d = (co - e).length
            c = mix(c, hexc('2E2018'), smoothstep(0.036, 0.029, d) * 0.85)          # koyu goz kenari (kedi suru)
            dt = (co - (e + Vector((0.0, 0.015, -0.035)))).length                      # gozun altinda acik leke
            c = mix(c, belly, smoothstep(0.03, 0.012, dt) * 0.6)
        if co.y < -0.78:
            c = mix(c, hexc('2E2218'), smoothstep(-0.78, -0.86, co.y))
        if co.z < 0.08:
            c = mix(c, belly, 0.35)
        return with_alpha(c, 0.0)
    C.paint_fn = col

    ear = {}
    for i, sx in enumerate((-1, 1)):
        side = 'L' if sx < 0 else 'R'
        b = B()
        ed = Vector((sx * 0.38, 0.92, 0.04)).normalized()
        eye_part(b, eyes[i], 0.024, ed, hexc('D8A030'), highlight=False)
        b.blob(eyes[i] + ed * 0.021, (0.0085, 0.0085, 0.0085), 1, 0.0, 3, hexc('120C08'))   # yuvarlak goz bebegi
        b.blob(eyes[i] + ed * 0.02 + Vector((0, 0, 0.008)), (0.0035,) * 3, 1, 0.0, 4, hexc('FFFFFF'))
        C.part(b, 'Head')
        # kucuk yuvarlak kedi kulagi, yanlara konumlu; arkasi koyu
        ear[side] = ((sx * 0.135, 0.745, 1.255), (sx * 0.19, 0.725, 1.315))
        b = B()
        ear_part(b, ear[side][0], ear[side][1], 0.066, hexc('5A4028'), hexc('D8C2A0'), thick=0.016)
        C.part(b, 'Ear_' + side)
        b = B()
        # kilic dis: yandan basik bicak, hafif geriye kavisli, kok ust dudak altinda
        talon(b, (sx * 0.058, 0.985, 1.055), (sx * 0.07, 0.07, -1), 0.205, 0.027, sabre, curl=0.42, flat=0.42,
              bend=(0, -1, 0), sides=10, segs=9, power=0.6, tip=0.06)
        C.part(b, 'Head', gloss=0.45)
        b = B()
        teeth_row(b, [(sx * 0.028, 1.0, 0.99)], 0.018, 0.007, sabre, down=(0, 0, 1))
        C.part(b, 'Jaw')
        b = B()
        for k in range(4):
            tuft_part(b, (sx * 0.085, 1.025, 1.085 - k * 0.012), (sx * 1, 0.3, 0.08 - k * 0.04), 0.1, 0.0025, belly, belly, n=1, spread=0.04, seed=k + sx * 5)
        C.part(b, 'Head')
        # yanak favorisi: ayri tutam geometrisi yok (yaprak gibi okunuyordu); kabuk kurk boyu ile (texbake 'Smilodon' jaw)
    for side, (f, bk) in legs.items():
        sx = -1 if side == 'L' else 1
        # kedi: parmak ucunda, 4 parmak + onde mahmuz; pencelar kinda (sadece uclar)
        paw_foot(C, f, sx, 'HoofF_' + side, 0.074, 0.03, hexc('3A3026'), hexc('4A3A32'), toes=4, front=True, retract=True)
        paw_foot(C, bk, sx, 'HoofB_' + side, 0.062, 0.026, hexc('3A3026'), hexc('4A3A32'), toes=4, front=False,
                 retract=True)

    skeleton(C, [(0, -0.55, 0.85), (0, -0.05, 0.86), (0, 0.42, 0.92)],
             [(0, 0.5, 0.98), (0, 0.6, 1.04), (0, 0.7, 1.1)], (0, 1.08, 1.1),
             tail=[(0, -0.6, 0.9), (0, -0.74, 0.85), (0, -0.88, 0.72)],
             legs=legs, jaw=[(0, 0.8, 1.02), (0, 1.02, 0.98)], ears=ear)
    r = C.build(target_tris=24000, ao_strength=0.6, ao_dist=0.16)
    _prev(C, "Smilodon", 2.0, 1.1)
    return r


# ======================================================================
# ENTELODON - kademe 2. "Cehennem domuzu", 400 kg. Savunmaci: tos vurup ezer.

def entelodon():
    """Entelodon / Daeodon: yuksek omuz kamburu (uzun omur dikenleri), sirt kalcaya dogru alcalir; derin gogus, ince bel.
    Govdeye gore dev bas (~govde boyunun 1/3'u): uzun burun, goz arkasinda asagi sarkan elmacik kanatlari (jugal flans),
    alt cenede kemik yumrular, iri kopek disleri. Uzun, saglam bacaklar; iki parmakli kut catal toynak."""
    C = Creature("Entelodon", res=0.011)
    hide, back, belly = hexc('8E5E46'), hexc('5C3A2A'), hexc('C9A88E')
    snout, bristle, lip = hexc('C98F7E'), hexc('D8C2A0'), hexc('6A4436')

    # ---- govde: on kisim yuksek ve derin, arka kisim alcak ve dar
    C.ellip((0, 0.28, 1.0), (0.26, 0.42, 0.35))            # gogus kafesi
    C.ellip((0, 0.24, 1.2), (0.16, 0.34, 0.24))            # omuz kamburu (cidago)
    C.ellip((0, -0.2, 0.98), (0.24, 0.42, 0.28))           # bel
    C.ellip((0, -0.56, 1.02), (0.21, 0.26, 0.23))          # sagri / kalca
    C.ellip((0, -0.12, 0.8), (0.19, 0.36, 0.12))           # karin (yukari toplanmis)
    C.ball((0, 0.52, 0.8), 0.16)                           # gogus onu (brisket)
    for sx in (-1, 1):
        C.ellip((sx * 0.14, 0.38, 1.1), (0.1, 0.2, 0.2))   # kurek kemigi kasi
    # ---- boyun: kisa, kalin, alcakta
    C.chain([(0, 0.52, 1.14), (0, 0.68, 1.08), (0, 0.8, 1.03)], [0.24, 0.22, 0.19])
    C.ellip((0, 0.72, 0.86), (0.14, 0.16, 0.14))           # gerdan
    # ---- bas (y 0.78 .. 1.56)
    C.ellip((0, 0.9, 1.06), (0.15, 0.18, 0.16))            # kafatasi
    C.chain([(0, 0.84, 1.2), (0, 1.0, 1.14), (0, 1.14, 1.06)], [0.085, 0.09, 0.08])   # alin / kafatasi sirti
    C.chain([(0, 1.02, 0.99), (0, 1.25, 0.93), (0, 1.45, 0.89)], [0.125, 0.1, 0.085])  # uzun burun
    C.ellip((0, 1.52, 0.885), (0.078, 0.055, 0.07))        # burun ucu
    for sx in (-1, 1):
        C.ball((sx * 0.028, 1.565, 0.895), 0.016, neg=True)                            # burun delikleri
        C.ellip((sx * 0.15, 0.93, 0.9), (0.055, 0.11, 0.14), rot=rotx(-12))             # jugal flans (asagi sarkan)
        C.ellip((sx * 0.14, 0.97, 0.79), (0.045, 0.07, 0.05))                          # flans ucu
        C.ellip((sx * 0.07, 1.24, 0.75), (0.028, 0.04, 0.03))                          # cene yumrulari
        C.ball((sx * 0.06, 1.42, 0.86), 0.05)                                          # kopek disi kabarikligi
        C.bump((sx * 0.11, 1.0, 1.17), 0.04, 0.012)                                    # kas kemeri
    C.chain([(0, 0.88, 0.86), (0, 1.15, 0.79), (0, 1.42, 0.8)], [0.1, 0.075, 0.062])   # alt cene
    C.ellip((0, 1.25, 0.845), (0.11, 0.24, 0.006), neg=True)                         # agiz cizgisi
    # ---- kuyruk: kisa, puskullu
    C.chain([(0, -0.78, 1.12), (0, -0.88, 1.04), (0, -0.94, 0.9)], [0.05, 0.035, 0.024])

    front = [(0.19, 0.4, 0.95), (0.205, 0.36, 0.62), (0.19, 0.42, 0.31), (0.19, 0.43, 0.13), (0.19, 0.57, 0.0)]
    back_ = [(0.17, -0.55, 0.98), (0.195, -0.4, 0.63), (0.18, -0.62, 0.34), (0.18, -0.6, 0.13), (0.18, -0.46, 0.0)]
    legs = quad_legs(C, front, back_, [0.15, 0.085, 0.052, 0.046], [0.165, 0.092, 0.055, 0.046],
                     thigh=((0.17, -0.5, 0.82), (0.12, 0.22, 0.24)), upper=((0.19, 0.4, 0.8), (0.1, 0.16, 0.19)),
                     leg=hoof_leg)

    eyes = [Vector((sx * 0.128, 1.01, 1.12)) for sx in (-1, 1)]

    def col(co, n):
        c = mix(hide, back, smoothstep(0.1, 0.8, n.z))
        c = mix(c, belly, smoothstep(-0.2, -0.7, n.z))
        c = mix(c, back, spots(co, 7.0, 0.3, 3.0) * 0.3)
        for e in eyes:
            c = mix(c, belly, smoothstep(0.06, 0.04, (co - e).length) * 0.5)
        if co.y > 1.12:
            c = mix(c, snout, smoothstep(1.12, 1.42, co.y) * 0.8)
            if abs(co.z - 0.845) < 0.025 and co.y > 1.15:
                c = mix(c, lip, 0.6)
        if co.z < 0.36:
            c = mix(c, back, smoothstep(0.36, 0.2, co.z) * 0.6)
        return with_alpha(c, 0.0)
    C.paint_fn = col

    tooth = hexc('EDE3CC')
    for i, sx in enumerate((-1, 1)):
        side = 'L' if sx < 0 else 'R'
        b = B()
        eye_part(b, eyes[i], 0.026, (sx * 0.8, 0.55, 0.1), hexc('2A170C'))
        C.part(b, 'Head')
        b = B()
        ear_part(b, (sx * 0.1, 0.84, 1.2), (sx * 0.17, 0.78, 1.33), 0.055, hide, hexc('B98272'), thick=0.014)
        C.part(b, 'Ear_' + side)
        b = B()
        talon(b, (sx * 0.062, 1.43, 0.88), (sx * 0.15, 0.1, -1), 0.13, 0.021, tooth, curl=0.35, flat=0.8,
              bend=(0, -1, 0), sides=8, segs=6, power=0.75, tip=0.12)                    # ust kopek disi
        teeth_row(b, [(sx * 0.03, 1.535, 0.855), (sx * 0.012, 1.545, 0.855)], 0.022, 0.009, tooth)   # kesiciler
        C.part(b, 'Head', gloss=0.45)
        b = B()
        talon(b, (sx * 0.05, 1.38, 0.8), (sx * 0.2, 0.25, 1), 0.09, 0.018, tooth, curl=0.3, flat=0.8,
              bend=(0, -1, 0), sides=8, segs=5, power=0.75, tip=0.12)                    # alt kopek disi
        C.part(b, 'Jaw', gloss=0.45)
    # iki parmakli kut catal toynak; yan parmaklar kayip (didaktil)
    for side, (f, bk) in legs.items():
        sx = -1 if side == 'L' else 1
        for pts, bn in ((f, 'HoofF_'), (bk, 'HoofB_')):
            cloven_foot(C, pts, sx, bn + side, L=0.13, a=0.052, H=0.08, col=hexc('2E2620'), r_past=0.045, splay=5.0,
                        gap=0.14, pig=True, dew=False)
    # sirt kili (yele): ensede gur, sagriya dogru kisalir
    mane(C, [(0.82 - k * 0.11, 1.6) for k in range(12)],
         lambda y: 'Neck1' if y > 0.6 else ('Spine' if y > -0.1 else 'Hips'),
         lambda t: 0.16 - t * 0.09, 0.02, back, bristle, back=(0, -1, 0), lift=0.55, n=5, spread=0.35, seed=3, xs=(-0.04, 0.04))
    b = B()
    tuft_part(b, (0, -0.94, 0.9), (0, -0.2, -1), 0.1, 0.022, back, hexc('3A2418'), n=6, spread=0.3, seed=9)
    C.part(b, 'Tail2')

    skeleton(C, [(0, -0.72, 1.04), (0, -0.1, 1.06), (0, 0.5, 1.14)],
             [(0, 0.56, 1.13), (0, 0.68, 1.08), (0, 0.8, 1.04)], (0, 1.56, 0.89),
             tail=[(0, -0.78, 1.12), (0, -0.88, 1.04), (0, -0.96, 0.86)],
             legs=legs, jaw=[(0, 0.9, 0.88), (0, 1.45, 0.8)],
             ears={'L': ((-0.1, 0.84, 1.2), (-0.17, 0.78, 1.33)), 'R': ((0.1, 0.84, 1.2), (0.17, 0.78, 1.33))})
    r = C.build(target_tris=20000, ao_strength=0.6, ao_dist=0.2)
    _prev(C, "Entelodon", 2.3, 1.2)
    return r


# ======================================================================
# GLYPTODON - kademe 2. 1500 kg zirhli dev armadillo. Kabuga mizrak islemez; kuyruk topuzu savurur.

def glyptodon():
    C = Creature("Glyptodon", res=0.016)
    shell0, shell1, rim = hexc('A4835A'), hexc('7A5C3C'), hexc('5C432C')
    skin, belly, tailc = hexc('6C6158'), hexc('9C9080'), hexc('8A6B48')

    # kubbe kabuk
    C.ellip((0, -0.05, 1.05), (0.85, 1.25, 0.72))
    C.ellip((0, -0.05, 0.62), (0.78, 1.15, 0.3))
    # bas (kisa, kaskli)
    C.chain([(0, 1.1, 0.78), (0, 1.3, 0.72)], [0.24, 0.2])
    C.ellip((0, 1.45, 0.69), (0.22, 0.24, 0.21))
    C.ellip((0, 1.62, 0.62), (0.15, 0.14, 0.14))
    C.ellip((0, 1.47, 0.82), (0.17, 0.2, 0.07))             # kask
    C.ellip((0, 1.5, 0.55), (0.12, 0.17, 0.06))
    C.ellip((0, 1.6, 0.6), (0.13, 0.13, 0.006), neg=True)
    # kuyruk + topuz
    C.chain([(0, -1.2, 0.75), (0, -1.6, 0.6), (0, -2.0, 0.5), (0, -2.3, 0.45)], [0.24, 0.17, 0.13, 0.11])
    C.ellip((0, -2.42, 0.45), (0.2, 0.24, 0.18))

    front = [(0.48, 0.7, 0.55), (0.52, 0.72, 0.35), (0.52, 0.74, 0.16), (0.52, 0.76, 0.05), (0.52, 0.85, 0.0)]
    back_ = [(0.5, -0.75, 0.58), (0.54, -0.65, 0.35), (0.53, -0.76, 0.16), (0.53, -0.76, 0.05), (0.53, -0.66, 0.0)]
    front[3] = (0.52, 0.76, 0.17)
    back_[3] = (0.53, -0.76, 0.17)
    legs = quad_legs(C, front, back_, [0.2, 0.17, 0.15, 0.14], [0.24, 0.19, 0.16, 0.14], leg=pillar_leg)

    sc = Vector((0, -0.05, 1.05))
    # kabuk yuzeyinde altigen pul deseni (Voronoi benzeri: noise hucreleri)
    for k in range(70):
        u = (k * 0.618034) % 1.0
        v = (k * 0.381966 + 0.13) % 1.0
        th = u * math.tau
        ph = 0.15 + v * 1.1
        d = Vector((math.cos(th) * math.sin(ph), math.sin(th) * math.sin(ph) * 1.0, math.cos(ph)))
        p = sc + Vector((d.x * 0.85, d.y * 1.25, d.z * 0.72))
        C.bump(p, 0.07, 0.018)

    def col(co, n):
        rel = co - sc
        on_shell = co.z > 0.55 and abs(rel.y) < 1.3 and co.y > -1.35
        if on_shell:
            dist, pts = noise.voronoi(co * 3.2, distance_metric='DISTANCE', exponent=2.5)
            edge = dist[1] - dist[0]
            groove = smoothstep(0.16, 0.02, edge)
            ros = smoothstep(0.45, 0.15, dist[0])                  # pul merkezi rozet
            k = noise.noise(pts[0] * 0.37)                          # her pul biraz farkli
            c = mix(shell0, shell1, 0.35 + 0.35 * k)
            c = mix(c, mul(shell0, 1.18), ros * 0.6)
            c = mix(c, rim, groove * 0.85)
            if co.z < 0.72:
                c = mix(c, rim, smoothstep(0.72, 0.6, co.z))      # kabuk alt kenari
            return with_alpha(c, 0.0)
        c = mix(skin, belly, smoothstep(-0.2, -0.7, n.z))
        if co.y < -1.3:
            ring = 0.5 + 0.5 * math.sin(co.y * 26.0)
            c = mix(tailc, rim, smoothstep(0.6, 0.85, ring))      # kuyruk halkalari
        if co.y > 1.3 and n.z > 0.25:
            dist, pts = noise.voronoi(co * 9.0, distance_metric='DISTANCE', exponent=2.5)
            c = mix(shell0, rim, smoothstep(0.08, 0.0, dist[1] - dist[0]) * 0.8)   # bas kaski
        return with_alpha(c, 0.0)
    C.paint_fn = col

    for i, sx in enumerate((-1, 1)):
        side = 'L' if sx < 0 else 'R'
        b = B()
        eye_part(b, (sx * 0.175, 1.55, 0.72), 0.028, (sx * 0.8, 0.5, 0.1), hexc('20150C'))
        C.part(b, 'Head')
        b = B()
        ear_part(b, (sx * 0.15, 1.36, 0.83), (sx * 0.22, 1.32, 0.9), 0.04, skin, hexc('9A7C70'))
        C.part(b, 'Ear_' + side)
    # kuyruk topuzu dikenleri
    b = B()
    for k in range(8):
        a = k / 8 * math.tau
        d = Vector((math.cos(a), 0.0, math.sin(a)))
        base = Vector((0, -2.42, 0.45)) + Vector((d.x * 0.18, 0, d.z * 0.15))
        horn_part(b, base, base + d * 0.12 + Vector((0, -0.03, 0)), 0.045, rim, hexc('D9C9A0'))
    C.part(b, 'Tail3')
    for side, (f, bk) in legs.items():
        sx = -1 if side == 'L' else 1
        # kisa, tiknaz, genis tirnakli ayaklar (on: 4 belirgin tirnak, arka: 5 toynaksi tirnak)
        digit_foot(C, f, sx, 'HoofF_' + side,
                   [dict(a=a, L=l, r=0.06, nw=1.15, nl=1.5, nh=1.0) for a, l in ((-48, 0.06), (-18, 0.09), (12, 0.09), (40, 0.07))],
                   (0.17, 0.13, 0.17, 0.03), hexc('3A3026'), toe_in=-8.0, ankle_r=0.14)
        digit_foot(C, bk, sx, 'HoofB_' + side,
                   [dict(a=a, L=l, r=0.065, nw=1.3, nl=1.2, nh=1.0) for a, l in ((-55, 0.05), (-27, 0.07), (0, 0.08), (27, 0.07), (55, 0.05))],
                   (0.18, 0.15, 0.17, 0.02), hexc('3A3026'), toe_in=-5.0, ankle_r=0.14)

    skeleton(C, [(0, -1.0, 0.9), (0, -0.05, 1.0), (0, 0.9, 0.85)],
             [(0, 1.1, 0.78), (0, 1.22, 0.75), (0, 1.33, 0.71)], (0, 1.75, 0.58),
             tail=[(0, -1.2, 0.75), (0, -1.6, 0.6), (0, -2.0, 0.5), (0, -2.6, 0.45)],
             legs=legs, jaw=[(0, 1.38, 0.58), (0, 1.66, 0.52)],
             ears={'L': ((-0.15, 1.36, 0.83), (-0.22, 1.32, 0.9)), 'R': ((0.15, 1.36, 0.83), (0.22, 1.32, 0.9))})
    r = C.build(target_tris=22000, ao_strength=0.65, ao_dist=0.25)
    _prev(C, "Glyptodon", 3.0, 1.4)
    return r


# ======================================================================
# MEGALOCEROS - kademe 2. 600 kg dev geyik, 3.5 m kurekli boynuz. Tetikte, hizli kacar.

def antler(b, root, sx, col0, col1, scale=1.0):
    """Kurek boynuz: kalin ana dal yana-yukari, ucunda dal ile kaynasik genis yassi kurek, kurek kenarinda parmaklar."""
    root = Vector(root)
    S = scale
    b.gloss = 0.3
    beam = [root, root + Vector((sx * 0.14, 0.04, 0.1)) * S, root + Vector((sx * 0.38, -0.02, 0.16)) * S,
            root + Vector((sx * 0.62, -0.1, 0.24)) * S]
    curve_part(b, beam, [0.055 * S, 0.05 * S, 0.047 * S, 0.05 * S], col0)
    # one kas catali
    curve_part(b, [beam[1], beam[1] + Vector((sx * 0.04, 0.16, 0.04)) * S, beam[1] + Vector((sx * 0.06, 0.26, 0.14)) * S],
               [0.032 * S, 0.022 * S, 0.006 * S], col0)
    # kurek: dal ucundan baslayan yassi yaprak (kalinligi z'de degil yerel normalde)
    pc = beam[3] + Vector((sx * 0.3, -0.12, 0.16)) * S
    nrm = Vector((sx * -0.35, -0.25, 1.0)).normalized()      # kurek yuzu yukari-ice bakar
    u = Vector((sx * 1.0, 0.0, 0.3)).normalized()            # kurek uzun ekseni (disa)
    w = nrm.cross(u).normalized()
    M = Matrix((u, w, nrm)).transposed()
    verts = b.blob(pc, (1, 1, 1), 2, 0.0, 0, col0)
    for v in verts:
        d = v.co - pc
        v.co = pc + M @ Vector((d.x * 0.42 * S, d.y * 0.27 * S, d.z * 0.045 * S))
    for f in set(f for v in verts for f in v.link_faces):
        f.normal_update()
        for l in f.loops:
            l[b.cl] = mix(col0, col1, clamp01((l.vert.co - root).length / (1.2 * S)))
    # dal ile kurek arasinda kaynak
    b.blob(beam[3] + Vector((sx * 0.08, -0.03, 0.04)) * S, (0.08 * S, 0.07 * S, 0.06 * S), 1, 0.0, 0, col0)
    # parmaklar: kuregin dis ve ust kenarindan
    for k in range(7):
        t = k / 6.0
        a_ = math.radians(-30 + t * 150)
        edge = pc + M @ Vector((math.cos(a_) * 0.4 * S, math.sin(a_) * 0.25 * S, 0.0))
        out = (M @ Vector((math.cos(a_), math.sin(a_), 0.0))).normalized()
        tip = edge + (out * 0.16 + nrm * 0.06) * S * (0.8 + 0.4 * math.sin(t * math.pi))
        horn_part(b, edge - out * 0.03 * S, tip, 0.035 * S, col0, col1, sides=6, segs=4)


def megaloceros():
    C = Creature("Megaloceros", res=0.013)
    coat, back, belly = hexc('A57A4E'), hexc('6E4C30'), hexc('E7D6B8')
    rump, neckmane, dark = hexc('EADCC4'), hexc('5A3C26'), hexc('3A281A')

    C.ellip((0, 0.0, 1.38), (0.3, 0.75, 0.34))
    C.ball((0, 0.5, 1.45), 0.36)
    C.ball((0, 0.48, 1.68), 0.24)            # omuz kamburu
    C.ball((0, -0.55, 1.42), 0.3)
    C.ellip((0, 0.0, 1.15), (0.25, 0.55, 0.2))
    C.chain([(0, 0.75, 1.6), (0, 0.95, 1.85), (0, 1.08, 2.02)], [0.24, 0.19, 0.15])
    C.ellip((0, 0.85, 1.55), (0.17, 0.2, 0.25))     # gerdan
    # bas
    C.ellip((0, 1.18, 2.05), (0.13, 0.17, 0.13))
    C.chain([(0, 1.3, 2.0), (0, 1.5, 1.88)], [0.1, 0.07])
    C.ellip((0, 1.53, 1.86), (0.065, 0.06, 0.06))
    C.ellip((0, 1.38, 1.86), (0.06, 0.12, 0.04))
    C.ellip((0, 1.45, 1.87), (0.07, 0.11, 0.004), neg=True)
    C.chain([(0, -0.82, 1.5), (0, -0.92, 1.42)], [0.06, 0.04])
    ant_roots = {'L': (-0.075, 1.12, 2.2), 'R': (0.075, 1.12, 2.2)}
    for side, r in ant_roots.items():           # pedikul: kafatasindan cikan deri kapli kisa kemik kaide
        C.chain([(r[0] * 0.55, r[1] + 0.01, r[2] - 0.08), (r[0], r[1], r[2] - 0.015)], [0.05, 0.042])

    front = [(0.19, 0.55, 1.22), (0.2, 0.56, 0.86), (0.18, 0.55, 0.48), (0.18, 0.555, 0.17), (0.18, 0.685, 0.0)]
    back_ = [(0.18, -0.58, 1.3), (0.2, -0.38, 0.88), (0.18, -0.66, 0.56), (0.18, -0.63, 0.17), (0.18, -0.5, 0.0)]
    legs = quad_legs(C, front, back_, [0.13, 0.075, 0.042, 0.036, 0.03], [0.16, 0.085, 0.046, 0.036, 0.03],
                     thigh=((0.17, -0.48, 1.18), (0.12, 0.24, 0.26)), upper=((0.18, 0.52, 1.18), (0.11, 0.18, 0.22)), leg=hoof_leg)

    eyes = [Vector((sx * 0.115, 1.26, 2.1)) for sx in (-1, 1)]

    def col(co, n):
        c = mix(coat, back, smoothstep(0.3, 0.9, n.z) * smoothstep(1.3, 1.7, co.z))
        c = mix(c, belly, smoothstep(-0.15, -0.6, n.z))
        if co.y < -0.6 and co.z > 1.2:
            c = mix(c, rump, smoothstep(-0.6, -0.8, co.y) * 0.9)      # beyaz sagri
        if 0.65 < co.y < 1.15 and co.z > 1.4:
            c = mix(c, neckmane, 0.55)
        if co.y > 1.42:
            c = mix(c, dark, smoothstep(1.42, 1.55, co.y))
        if co.z < 0.45:
            c = mix(c, back, 0.45)
        return with_alpha(c, 0.0)
    C.paint_fn = col

    for i, sx in enumerate((-1, 1)):
        side = 'L' if sx < 0 else 'R'
        b = B()
        eye_part(b, eyes[i], 0.028, (sx * 0.8, 0.5, 0.1), hexc('2A170C'))
        C.part(b, 'Head')
        b = B()
        ear_part(b, (sx * 0.1, 1.12, 2.16), (sx * 0.27, 1.05, 2.24), 0.055, coat, hexc('E3B8A2'))
        C.part(b, 'Ear_' + side)
    palmate_antlers(C, ant_roots, 1.12, hexc('6E5A42'), hexc('C2A982'), hexc('F3EAD6'))
    # ince, sivri catal toynak + yuksekte iki kucuk mahmuz (geyik)
    for side, (f, bk) in legs.items():
        sx = -1 if side == 'L' else 1
        for pts, bn in ((f, 'HoofF_'), (bk, 'HoofB_')):
            cloven_foot(C, pts, sx, bn + side, L=0.12, a=0.045, H=0.08, col=hexc('2A221C'), r_past=0.032, splay=3.5,
                        gap=0.12, dew_h=0.55, dew_len=0.45)
    # gerdan sakali: boynun altindan asagi sarkan tutamlar
    def beard(C):
        b = B()
        for k in range(9):
            t = k / 8
            o = Vector((0, 0.78 + t * 0.28, 1.45 + t * 0.4))
            h = C.surf(o + Vector((0, 0.6, -1.0)), (0, -0.6, 1.0), 3.0)
            if h:
                tuft_part(b, h[0] - h[1] * 0.01, (0, 0.1, -1), 0.22 - t * 0.06, 0.026, neckmane, dark, n=4, spread=0.35, seed=k)
        C.part(b, 'Neck1')
    C.later(beard)
    mane(C, [(0.6 + k * 0.07, 1.9) for k in range(7)], 'Neck1', 0.09, 0.02, neckmane, dark, back=(0, -1, 0), lift=0.5, n=3, seed=40)
    b = B()
    tuft_part(b, (0, -0.92, 1.42), (0, -0.4, -1), 0.12, 0.03, rump, dark, n=5, spread=0.3, seed=21)
    C.part(b, 'Tail2')

    skeleton(C, [(0, -0.7, 1.42), (0, 0.0, 1.45), (0, 0.65, 1.55)],
             [(0, 0.75, 1.6), (0, 0.95, 1.85), (0, 1.1, 2.03)], (0, 1.56, 1.86),
             tail=[(0, -0.82, 1.5), (0, -0.88, 1.46), (0, -0.98, 1.36)],
             legs=legs, jaw=[(0, 1.2, 1.9), (0, 1.48, 1.84)],
             ears={'L': ((-0.1, 1.12, 2.16), (-0.27, 1.05, 2.24)), 'R': ((0.1, 1.12, 2.16), (0.27, 1.05, 2.24))})
    r = C.build(target_tris=24000, ao_strength=0.6, ao_dist=0.2)
    _prev(C, "Megaloceros", 2.6, 1.9)
    return r


# ======================================================================
# GASTORNIS - kademe 3. 2 m boyunda ucamayan dev kus, 350 kg. Saldirgan: gaga darbesi.

def gastornis():
    C = Creature("Gastornis", res=0.01)
    plume, back, belly = hexc('5B6E7A'), hexc('384854'), hexc('B9C4C6')
    beak, beak2, legc, crest = hexc('E9C46A'), hexc('B8742E'), hexc('C9A15A'), hexc('2E3C48')
    face, culmen = hexc('8A9AA2'), hexc('7A5A34')

    C.ellip((0, 0.0, 1.2), (0.36, 0.48, 0.42))
    C.ball((0, 0.22, 1.32), 0.32)
    C.ball((0, -0.3, 1.2), 0.3)
    C.chain([(0, 0.3, 1.5), (0, 0.38, 1.75), (0, 0.42, 1.95)], [0.2, 0.15, 0.14])
    # dev bas + gaga: Gastornis'in imzasi -> kafadan buyuk, derin (yuksek), yanlardan basik balta gaga; hafif kanca uc
    C.ellip((0, 0.5, 2.05), (0.21, 0.25, 0.23))
    C.ellip((0, 0.6, 2.1), (0.17, 0.16, 0.2))               # alin: gagaya yumusak gecis
    C.ellip((0, 0.76, 2.0), (0.15, 0.3, 0.27))              # ust gaga (yuksek, basik)
    C.chain([(0, 0.92, 2.02), (0, 1.04, 1.97), (0, 1.1, 1.88), (0, 1.1, 1.81)], [0.17, 0.12, 0.07, 0.035])  # kanca
    C.ellip((0, 0.78, 1.84), (0.13, 0.26, 0.12))            # alt gaga
    C.ellip((0, 0.82, 1.905), (0.16, 0.3, 0.007), neg=True) # agiz cizgisi

    legs = {}
    for sx, side in ((-1, 'L'), (1, 'R')):
        bk = [(sx * 0.2, -0.05, 1.05), (sx * 0.24, 0.15, 0.7), (sx * 0.2, -0.05, 0.32), (sx * 0.2, 0.0, 0.05), (sx * 0.2, 0.15, 0.0)]
        paw_leg(C, bk, [0.17, 0.1, 0.06, 0.05], hind=True)
        C.ellip((sx * 0.2, 0.02, 0.92), (0.15, 0.2, 0.25))
        legs[side] = (None, bk)

    def col(co, n):
        c = mix(plume, back, smoothstep(0.1, 0.8, n.z))
        c = mix(c, belly, smoothstep(-0.1, -0.6, n.z) * smoothstep(1.5, 1.0, co.z))
        if co.z > 1.72 and co.y > 0.4:
            c = mix(c, face, smoothstep(0.45, 0.6, co.y) * 0.6)          # yuz: acik gri ciplak deri
        bk = smoothstep(0.62, 0.68, co.y) * smoothstep(1.7, 1.75, co.z)
        if bk > 0.0:
            b2 = mix(beak, beak2, smoothstep(0.85, 1.1, co.y) * 0.75)     # uc koyu, asinmis
            b2 = mix(b2, culmen, smoothstep(0.55, 0.9, n.z) * smoothstep(0.7, 0.8, co.y) * 0.35)  # sirt cizgisi
            b2 = mix(b2, beak2, smoothstep(1.93, 1.88, co.z) * smoothstep(1.86, 1.89, co.z) * 0.8)  # dudak kenari
            c = mix(c, b2, bk)
        if co.z < 0.78:
            c = legc
        return with_alpha(c, 0.3 * bk)
    C.paint_fn = col
    # gaga + ayaklar ciplak: tuy kabuklari gagayi tuylendirmesin
    C.fur_fn = lambda co, n: (1.0 - smoothstep(0.6, 0.67, co.y) * smoothstep(1.68, 1.74, co.z))
    C.horn_fn = lambda co, n: smoothstep(0.63, 0.7, co.y) * smoothstep(1.7, 1.76, co.z)   # gaga: keratin

    arms = {}
    for i, sx in enumerate((-1, 1)):
        side = 'L' if sx < 0 else 'R'
        b = B()
        eye_part(b, (sx * 0.15, 0.56, 2.12), 0.03, (sx * 0.85, 0.45, 0.1), hexc('E8C23A'))
        C.part(b, 'Head')
        # kucuk kanat
        arms[side] = ((sx * 0.3, 0.25, 1.38), (sx * 0.4, -0.05, 1.22))
        b = B()
        for k in range(6):
            tuft_part(b, (sx * (0.32 + k * 0.01), 0.22 - k * 0.05, 1.37 - k * 0.025), (sx * 0.3, -1, -0.3), 0.28, 0.035, back, crest, n=2, spread=0.15, seed=k + 9 * sx)
        C.part(b, 'Arm_' + side)
        bk = legs[side][1]
        # kalin, kisa parmakli guclu kus ayagi; kucuk arka basparmak
        bird_foot(C, bk, sx, 'HoofB_' + side, toe_len=0.23, toe_r=0.029, claw_len=0.06, claw_col=hexc('3A3026'),
                  spread=31.0, hallux=0.2, blunt=0.4)
    # tuy ortusu: sirt ve gogus tutamlari, kuyruk puskulu, ibik
    fur_patch(C, 'Spine', (0.3, -0.05, 1.3), (1, -0.3, 0.3), (0.3, 0.25), 22, 0.22, 0.035, plume, back, 4, droop=0.55)
    fur_patch(C, 'Spine', (-0.3, -0.05, 1.3), (-1, -0.3, 0.3), (0.3, 0.25), 22, 0.22, 0.035, plume, back, 5, droop=0.55)
    fur_patch(C, 'Hips', (0, -0.3, 1.45), (0, -0.4, 1), (0.25, 0.2), 16, 0.22, 0.035, plume, back, 6, droop=0.4)
    b = B()
    tuft_part(b, (0, -0.5, 1.3), (0, -1, 0.4), 0.45, 0.05, back, crest, n=9, spread=0.35, seed=31, curl=0.2)
    C.part(b, 'Tail1')
    b = B()
    tuft_part(b, (0, 0.44, 2.24), (0, -1, 0.6), 0.22, 0.04, crest, plume, n=7, spread=0.4, seed=41)
    C.part(b, 'Head')

    skeleton(C, [(0, -0.35, 1.2), (0, 0.0, 1.25), (0, 0.25, 1.4)],
             [(0, 0.3, 1.5), (0, 0.38, 1.75), (0, 0.44, 1.98)], (0, 1.08, 1.92),
             tail=[(0, -0.45, 1.25), (0, -0.7, 1.35)],
             legs=legs, jaw=[(0, 0.6, 1.86), (0, 1.0, 1.82)], arms=arms)
    rr = C.build(target_tris=22000, ao_strength=0.6, ao_dist=0.18)
    _prev(C, "Gastornis", 2.2, 1.6)
    return rr


# ======================================================================
# MAMMOTH - kademe 4. 6 ton yunlu mamut. Savunmaci suru: hortum, fil disi tos, ezme.

def mammoth():
    C = Creature("Mammoth", res=0.03)
    fur, dark, tip = hexc('7A4A2A'), hexc('4A2C1A'), hexc('A86E40')
    skin, ivory = hexc('4A3A32'), hexc('EEE2C6')

    C.ellip((0, -0.1, 2.35), (1.0, 1.75, 1.1))
    C.ball((0, 0.85, 2.85), 0.95)            # omuz kamburu
    C.ball((0, -1.15, 2.2), 0.88)            # sagri (alcak)
    C.ellip((0, 0.0, 1.7), (0.85, 1.35, 0.6))
    C.chain([(0, 1.6, 2.75), (0, 1.95, 2.85)], [0.75, 0.68])
    # bas: yuksek kubbe
    C.ellip((0, 2.25, 2.85), (0.55, 0.55, 0.7))
    C.ball((0, 2.1, 3.45), 0.42)
    C.ellip((0, 2.55, 2.45), (0.38, 0.32, 0.42))
    # hortum
    trunk_pts = [(0, 2.72, 2.4), (0, 2.95, 1.85), (0, 3.02, 1.2), (0, 2.92, 0.55)]
    C.chain(trunk_pts, [0.3, 0.22, 0.16, 0.11])
    C.ball((0, 2.97, 0.48), 0.12)
    C.ellip((0, 2.6, 2.05), (0.22, 0.2, 0.12))              # alt dudak
    C.chain([(0, -1.9, 2.4), (0, -2.15, 2.0), (0, -2.25, 1.6)], [0.13, 0.09, 0.06])

    front = [(0.6, 0.95, 2.0), (0.62, 1.0, 1.25), (0.6, 1.05, 0.62), (0.6, 1.06, 0.3), (0.6, 1.2, 0.0)]
    back_ = [(0.58, -1.2, 1.95), (0.6, -1.1, 1.2), (0.58, -1.2, 0.6), (0.58, -1.18, 0.3), (0.58, -1.05, 0.0)]
    legs = quad_legs(C, front, back_, [0.52, 0.4, 0.34, 0.33], [0.55, 0.42, 0.34, 0.33], leg=pillar_leg)

    def col(co, n):
        c = mix(fur, dark, smoothstep(0.0, 0.8, n.z) * 0.6)
        c = mix(c, tip, max(0.0, noise.noise(Vector((co.x * 3.0, co.y * 3.0, co.z * 6.0)))) * 0.6)
        if co.y > 2.55 and co.z < 2.3:
            c = mix(c, skin, 0.7)                                   # hortum
        if co.z < 0.35:
            c = mix(c, skin, 0.8)
        return with_alpha(c, 0.0)
    C.paint_fn = col

    for i, sx in enumerate((-1, 1)):
        side = 'L' if sx < 0 else 'R'
        b = B()
        eye_part(b, (sx * 0.45, 2.45, 2.85), 0.085, (sx * 0.85, 0.45, 0.1), hexc('20140C'))
        C.part(b, 'Head')
        b = B()
        ear_part(b, (sx * 0.5, 2.0, 3.05), (sx * 0.78, 1.85, 2.7), 0.22, dark, hexc('6A4434'), thick=0.04)
        C.part(b, 'Ear_' + side)
        b = B()
        # fil disi (woolly mamut): ~3.3 m yay; soketten asagi-one cikar, disa acilir, yukari kalkar ve uclar ice-geri
        # kivrilir (sarmal). Kokte kalin, uca dogru incelir. Renk: dudak/kok sari-kahve lekeli, govde krem fildisi,
        # uc asinmis (koyu, hafif gri-kahve).
        tp = [(sx * 0.27, 2.5, 2.48), (sx * 0.37, 2.8, 1.92), (sx * 0.58, 3.22, 1.44), (sx * 0.92, 3.72, 1.3),
              (sx * 1.14, 4.2, 1.58), (sx * 1.08, 4.52, 2.06), (sx * 0.84, 4.6, 2.44), (sx * 0.5, 4.48, 2.62)]
        tr = [0.165, 0.158, 0.148, 0.132, 0.112, 0.088, 0.062, 0.03]
        cp, _cr = catmull([Vector(q) for q in tp], list(tr), sub=6)
        acc = [0.0]
        for k in range(1, len(cp)):
            acc.append(acc[-1] + (cp[k] - cp[k - 1]).length)
        tot = max(acc[-1], 1e-6)

        def tusk_col(co, nn, cp=cp, acc=acc, tot=tot):
            v = Vector(co)
            k = min(range(len(cp)), key=lambda i: (cp[i] - v).length_squared)
            u = acc[k] / tot                                     # 0 kok .. 1 uc
            c = mix(hexc('C9A66B'), ivory, smoothstep(0.03, 0.3, u))           # kok/dudak: sari-kahve leke
            c = mix(c, hexc('F4EBD4'), smoothstep(0.45, 0.8, u) * 0.6)       # govde: acik krem
            c = mix(c, hexc('8C7A62'), smoothstep(0.86, 0.99, u) * 0.75)     # asinmis uc
            band = 0.5 + 0.5 * math.sin(u * 60.0 + v.z * 3.0)                 # ince buyume halkalari
            c = mix(c, hexc('D8C7A2'), band * 0.12 * (1.0 - smoothstep(0.8, 0.95, u)))
            return with_alpha(c, 0.0)
        horn_sheath(b, tp, tr, tusk_col, sides=16, gloss=0.5, sub=6)
        C.part(b, 'Head', gloss=0.5)
    for side, (f, bk) in legs.items():
        sx = -1 if side == 'L' else 1
        # sutun ayak: on yuvarlak, 5 tirnak; arka oval, 4 tirnak
        column_foot(C, f, sx, 'HoofF_' + side, 0.38, 0.34,
                    [(a, 0.2, 0.17, 0.2) for a in (-62, -31, 0, 31, 62)], hexc('3A3026'), flare=1.06, ankle_r=0.33, lobes=0.12)
        column_foot(C, bk, sx, 'HoofB_' + side, 0.36, 0.32,
                    [(a, 0.19, 0.16, 0.18) for a in (-48, -16, 16, 48)], hexc('3A3026'), flare=1.04, oval=1.12, heel=0.25,
                    ankle_r=0.32, lobes=0.11)
    # yun: yanlarda sarkan uzun tutamlar (etek), sirtta ve kafada kabarik
    for sx, sd in ((1, 1), (-1, 2)):
        # alt kat: govde boyunca uzun sarkan etek; ust kat: omuz/yan, kisa ve deriye yatik (kiremit gibi orter)
        fur_patch(C, 'Spine', (sx * 0.88, -0.1, 1.6), (sx, 0, -0.3), (1.3, 0.3), 32, 0.85, 0.13, fur, tip, sd, droop=0.9)
        fur_patch(C, 'Spine', (sx * 0.85, 0.3, 2.3), (sx, 0, 0.15), (1.0, 0.3), 18, 0.6, 0.12, fur, tip, sd + 2, droop=0.85)
    fur_patch(C, 'Neck1', (0, 1.75, 2.1), (0, 0.4, -1), (0.45, 0.2), 16, 0.8, 0.1, dark, fur, 5, droop=0.9)
    fur_patch(C, 'Head', (0, 2.05, 3.8), (0, 0, 1), (0.25, 0.25), 10, 0.35, 0.08, dark, tip, 6, droop=0.0, spread=0.5)
    for k, (sx, y) in enumerate(((1, 1.0), (-1, 1.0), (1, -1.2), (-1, -1.2))):
        fur_patch(C, ('UpperArm_' if y > 0 else 'Thigh_') + ('R' if sx > 0 else 'L'), (sx * 0.82, y, 1.4), (sx, 0, -0.5), (0.25, 0.15), 8, 0.55, 0.09, fur, dark, 10 + k, droop=0.9)
    b = B()
    tuft_part(b, (0, -2.25, 1.6), (0, -0.2, -1), 0.42, 0.03, dark, hexc('2A1A10'), n=14, spread=0.2, seed=12, curl=0.2)
    C.part(b, 'Tail2')

    skeleton(C, [(0, -1.5, 2.3), (0, -0.1, 2.5), (0, 1.3, 2.75)],
             [(0, 1.6, 2.75), (0, 1.8, 2.8), (0, 2.0, 2.85)], (0, 2.6, 3.0),
             tail=[(0, -1.9, 2.4), (0, -2.15, 2.0), (0, -2.3, 1.5)],
             legs=legs, jaw=[(0, 2.3, 2.2), (0, 2.65, 2.0)], trunk=trunk_pts,
             ears={'L': ((-0.5, 2.0, 3.05), (-0.78, 1.85, 2.7)), 'R': ((0.5, 2.0, 3.05), (0.78, 1.85, 2.7))})
    rr = C.build(target_tris=23400, ao_strength=0.65, ao_dist=0.5)
    _prev(C, "Mammoth", 5.5, 3.4)
    return rr


# ======================================================================
# TRICERATOPS - kademe 4. 7 ton. Yaka zirhli, 3 boynuz. Tehdit eder, sonra hucum.

def triceratops():
    C = Creature("Triceratops", res=0.03)
    hide, back, belly = hexc('7C8A5E'), hexc('4F5C3B'), hexc('D9CFA8')
    frill_rim, frill_spot, horn = hexc('C8572E'), hexc('F0C45A'), hexc('EDE2C6')
    beak = hexc('3A332C')

    C.ellip((0, -0.2, 2.05), (1.1, 2.1, 1.05))
    C.ball((0, -1.15, 2.3), 1.0)
    C.ball((0, 1.15, 1.8), 0.95)
    C.ellip((0, 0.0, 1.45), (0.95, 1.6, 0.6))
    C.chain([(0, 1.95, 1.8), (0, 2.45, 1.85)], [0.78, 0.7])
    # bas
    C.ellip((0, 3.0, 1.82), (0.62, 0.8, 0.58))
    C.chain([(0, 3.6, 1.65), (0, 4.15, 1.35)], [0.4, 0.14])
    C.ellip((0, 3.45, 1.25), (0.42, 0.62, 0.26))
    C.ellip((0, 3.6, 1.4), (0.42, 0.6, 0.02), neg=True)
    for sx in (-1, 1):
        C.ball((sx * 0.55, 3.0, 1.55), 0.25)                    # yanak cikintisi
        C.bump((sx * 0.4, 3.05, 2.25), 0.12, 0.04)
    # yaka
    C.ellip((0, 2.3, 2.75), (1.3, 0.14, 1.15), rot=rotx(55))
    C.chain([(0, -2.2, 2.2), (0, -3.4, 1.8), (0, -4.6, 1.3), (0, -5.6, 0.9)], [0.62, 0.42, 0.22, 0.08])

    front = [(0.8, 1.3, 1.6), (0.95, 1.35, 0.95), (0.9, 1.4, 0.5), (0.9, 1.45, 0.26), (0.9, 1.68, 0.0)]
    back_ = [(0.75, -1.3, 2.05), (0.85, -0.9, 1.2), (0.82, -1.25, 0.6), (0.8, -1.18, 0.3), (0.8, -0.85, 0.0)]
    legs = quad_legs(C, front, back_, [0.45, 0.33, 0.27, 0.25], [0.65, 0.42, 0.3, 0.27],
                     thigh=((0.75, -1.1, 1.75), (0.38, 0.65, 0.65)), leg=pillar_leg)

    fc = Vector((0, 2.3, 2.75))
    fax = Matrix.Rotation(math.radians(-55), 3, 'X')   # dunya -> yaka yerel

    def col(co, n):
        c = mix(hide, back, smoothstep(0.1, 0.85, n.z))
        c = mix(c, belly, smoothstep(-0.15, -0.6, n.z))
        if n.z > 0.0:
            band = 0.5 + 0.5 * math.sin(co.y * 3.2 + noise.noise(co * 0.8) * 2.0)
            c = mix(c, back, smoothstep(0.6, 0.85, band) * 0.6 * smoothstep(0.0, 0.6, n.z))
        lc = fax @ (co - fc)
        r = Vector((lc.x / 1.3, 0, lc.z / 1.15)).length
        if abs(lc.y) < 0.3 and r < 1.15 and lc.z > -0.6:
            c = mix(c, frill_rim, smoothstep(0.6, 0.92, r))
            for sx in (-1, 1):
                e = Vector((sx * 0.55, 0, 0.25))
                d = (Vector((lc.x, 0, lc.z)) - e).length
                c = mix(c, frill_spot, smoothstep(0.26, 0.2, d))
                c = mix(c, back, smoothstep(0.12, 0.08, d))
        if co.y > 3.85:
            c = mix(c, beak, smoothstep(3.85, 4.0, co.y))
        if co.z < 0.25:
            c = mix(c, hexc('3E3A30'), 0.5)
        return with_alpha(c, 0.0)
    C.paint_fn = col

    for i, sx in enumerate((-1, 1)):
        b = B()
        eye_part(b, (sx * 0.5, 3.15, 2.1), 0.1, (sx * 0.85, 0.45, 0.15), hexc('C8901E'))
        C.part(b, 'Head')
        b = B()
        # kas boynuzlari: goz ustunden one-yukari, uca dogru hafif one-asagi kivrilir, hafif disa acik
        hb = Vector((sx * 0.31, 3.02, 2.2))
        horn_sheath(b, [hb, (sx * 0.36, 3.36, 2.56), (sx * 0.41, 3.8, 2.8), (sx * 0.43, 4.22, 2.86), (sx * 0.43, 4.42, 2.8)],
                    [0.165, 0.13, 0.095, 0.05, 0.012], grad_fn(hb, (sx * 0.43, 4.42, 2.8), hexc('B8A57E'), horn, 1.2),
                    sides=14, gloss=0.4)
        C.part(b, 'Head', gloss=0.4)
    b = B()
    nb = Vector((0, 3.82, 1.86))
    horn_sheath(b, [nb, (0, 3.92, 2.08), (0, 3.98, 2.24), (0, 3.99, 2.32)], [0.12, 0.085, 0.04, 0.01],
                grad_fn(nb, (0, 3.99, 2.32), hexc('B8A57E'), horn, 1.2), flat=0.75, sides=12, gloss=0.4)
    C.part(b, 'Head', gloss=0.4)
    # yaka kenar dikenleri (epoksipital)
    b = B()
    for k in range(13):
        a = math.radians(-10 + k * 200 / 12)
        lp = Vector((math.cos(a) * 1.26, 0.0, math.sin(a) * 1.11))
        wp = fc + fax.transposed() @ lp
        d = fax.transposed() @ Vector((math.cos(a), 0, math.sin(a)))
        horn_part(b, wp, wp + d * 0.22, 0.09, frill_rim, horn, sides=8, segs=4)
    C.part(b, 'Head')
    hoofc = hexc('3E3A30')
    for side, (f, bk) in legs.items():
        sx = -1 if side == 'L' else 1
        # on: 5 parmak, ilk uc toynakli, IV-V kucuk ve tirnaksiz; el disa donuk
        digit_foot(C, f, sx, 'HoofF_' + side,
                   [dict(a=-38, L=0.17, r=0.08, nw=1.2, nl=1.3), dict(a=-10, L=0.22, r=0.088, nw=1.2, nl=1.35),
                    dict(a=18, L=0.2, r=0.085, nw=1.2, nl=1.3), dict(a=44, L=0.12, r=0.065, nail=None),
                    dict(a=66, L=0.07, r=0.055, nail=None)],
                   (0.24, 0.19, 0.24, 0.0), hoofc, toe_in=-18.0, ankle_r=0.24)
        # arka: 4 parmak, I kisa ve yukarida; genis yuvarlak toynaklar
        digit_foot(C, bk, sx, 'HoofB_' + side,
                   [dict(a=-40, L=0.12, r=0.075, lift=0.03, nw=1.1, nl=1.2), dict(a=-13, L=0.26, r=0.1, nw=1.25, nl=1.4),
                    dict(a=8, L=0.3, r=0.105, nw=1.25, nl=1.45), dict(a=30, L=0.24, r=0.095, nw=1.2, nl=1.35)],
                   (0.27, 0.24, 0.3, 0.05), hoofc, toe_in=-4.0, ankle_r=0.26)

    skeleton(C, [(0, -1.9, 2.25), (0, -0.2, 2.1), (0, 1.6, 1.85)],
             [(0, 1.95, 1.8), (0, 2.2, 1.82), (0, 2.5, 1.85)], (0, 4.15, 1.4),
             tail=[(0, -2.2, 2.2), (0, -3.4, 1.8), (0, -4.6, 1.3), (0, -5.7, 0.85)],
             legs=legs, jaw=[(0, 2.9, 1.35), (0, 3.95, 1.2)])
    rr = C.build(target_tris=28000, ao_strength=0.65, ao_dist=0.5)
    _prev(C, "Triceratops", 7.0, 3.0)
    return rr


# ======================================================================
# STEGOSAURUS - kademe 4. 5 ton. Plakalari zirh, kuyruk dikenleriyle savurur.

def stegosaurus():
    C = Creature("Stegosaurus", res=0.028)
    hide, back, belly = hexc('6E8C4A'), hexc('4A6334'), hexc('DCD4A2')
    plate0, plate1, spike = hexc('B5532F'), hexc('EBA44A'), hexc('E9DDBF')

    C.ellip((0, -0.3, 2.0), (0.85, 1.95, 0.95))
    C.ball((0, -0.75, 2.4), 0.95)
    C.ball((0, 0.95, 1.65), 0.72)
    C.ellip((0, -0.2, 1.45), (0.75, 1.5, 0.5))
    neck = [(0, 1.55, 1.55), (0, 2.15, 1.25), (0, 2.6, 1.05)]
    C.chain(neck, [0.46, 0.3, 0.24])
    C.ellip((0, 2.88, 1.0), (0.2, 0.34, 0.2))
    C.chain([(0, 3.1, 0.95), (0, 3.3, 0.86)], [0.14, 0.07])
    C.ellip((0, 3.05, 0.86), (0.13, 0.25, 0.07))
    C.ellip((0, 3.1, 0.9), (0.14, 0.26, 0.006), neg=True)
    tail = [(0, -2.0, 2.35), (0, -3.2, 2.1), (0, -4.3, 1.65), (0, -5.3, 1.2)]
    C.chain(tail, [0.6, 0.38, 0.2, 0.08])

    front = [(0.55, 1.0, 1.4), (0.62, 1.05, 0.85), (0.58, 1.1, 0.45), (0.57, 1.12, 0.24), (0.57, 1.32, 0.0)]
    back_ = [(0.6, -0.8, 2.2), (0.68, -0.5, 1.25), (0.65, -0.85, 0.55), (0.63, -0.8, 0.27), (0.63, -0.5, 0.0)]
    legs = quad_legs(C, front, back_, [0.32, 0.24, 0.19, 0.18], [0.55, 0.36, 0.23, 0.2],
                     thigh=((0.6, -0.65, 1.85), (0.32, 0.55, 0.6)), leg=pillar_leg)

    def col(co, n):
        c = mix(hide, back, smoothstep(0.1, 0.8, n.z))
        c = mix(c, belly, smoothstep(-0.15, -0.6, n.z))
        c = mix(c, back, spots(co, 2.6, 0.2, 7.0) * 0.5 * smoothstep(-0.2, 0.4, n.z))
        if co.z < 0.25:
            c = mix(c, hexc('3E3A30'), 0.5)
        return with_alpha(c, 0.0)
    C.paint_fn = col

    for i, sx in enumerate((-1, 1)):
        b = B()
        eye_part(b, (sx * 0.18, 2.92, 1.08), 0.055, (sx * 0.85, 0.45, 0.15), hexc('2A170C'))
        C.part(b, 'Head')
    # sirt plakalari: omurga egrisi boyunca iki sira, sasirtmali
    spine_curve = [(-4.6, 1.55, 0.12, 'Tail3'), (-3.9, 1.85, 0.3, 'Tail2'), (-3.2, 2.2, 0.5, 'Tail2'), (-2.5, 2.55, 0.72, 'Tail1'),
                   (-1.8, 2.85, 0.92, 'Tail1'), (-1.1, 3.15, 1.1, 'Hips'), (-0.4, 3.2, 1.15, 'Hips'), (0.3, 3.0, 1.0, 'Spine'),
                   (0.9, 2.6, 0.8, 'Spine'), (1.45, 2.2, 0.55, 'Spine'), (1.95, 1.75, 0.38, 'Neck1'), (2.35, 1.45, 0.25, 'Neck2')]
    for k, (y, z, h, bone) in enumerate(spine_curve):
        for sx in (-1, 1):
            yy = y + (0.25 if sx > 0 else -0.05) * (1 if k % 2 else -1)
            b = B()
            plate_part(b, (sx * 0.12, yy, z - 0.25 - h * 0.15), h * 1.05 + 0.15, h * 0.9 + 0.2, 0.05 + h * 0.03, plate0, plate1, lean=0.15, sx=sx)
            C.part(b, bone)
    # thagomizer
    b = B()
    for sx in (-1, 1):
        for k in range(2):
            p = Vector((sx * 0.1, -4.7 - k * 0.45, 1.45 - k * 0.15))
            horn_part(b, p, p + Vector((sx * 0.85, -0.35 - k * 0.2, 0.35)), 0.09, hexc('C9B890'), spike, bend=(0, 0, 0.08))
    C.part(b, 'Tail3')
    hoofc = hexc('3E3A30')
    for side, (f, bk) in legs.items():
        sx = -1 if side == 'L' else 1
        # on: sutun gibi el, 5 kisa parmak yarim daire; I-II kucuk toynakli
        digit_foot(C, f, sx, 'HoofF_' + side,
                   [dict(a=a, L=l, r=0.062, nail=('hoof' if k < 4 else None), nw=1.15, nl=1.2)
                    for k, (a, l) in enumerate(((-62, 0.06), (-30, 0.09), (0, 0.1), (30, 0.09), (60, 0.06)))],
                   (0.18, 0.15, 0.22, 0.0), hoofc, ankle_r=0.17)
        # arka: 3 kisa genis toynakli parmak
        digit_foot(C, bk, sx, 'HoofB_' + side,
                   [dict(a=-26, L=0.2, r=0.085, nw=1.25, nl=1.35), dict(a=0, L=0.25, r=0.095, nw=1.25, nl=1.4),
                    dict(a=26, L=0.2, r=0.085, nw=1.25, nl=1.35)],
                   (0.21, 0.19, 0.26, 0.05), hoofc, ankle_r=0.19)

    skeleton(C, [(0, -1.6, 2.35), (0, -0.3, 2.3), (0, 1.25, 1.7)],
             [neck[0], neck[1], neck[2]], (0, 3.3, 0.88),
             tail=tail[:3] + [(0, -5.4, 1.15)],
             legs=legs, jaw=[(0, 2.8, 0.9), (0, 3.25, 0.82)])
    rr = C.build(target_tris=28000, ao_strength=0.65, ao_dist=0.45)
    _prev(C, "Stegosaurus", 6.0, 3.2)
    return rr


# ======================================================================
# T-REX - kademe 5. 8 ton, iki ayakli. Saldirgan: kukrer, kovalar, isirir.

def trex():
    C = Creature("TRex", res=0.035)
    hide, back, belly = hexc('6A6440'), hexc('3C3A26'), hexc('D1C08E')
    stripe, accent, tooth = hexc('2A2A1C'), hexc('A6452E'), hexc('F1E8CF')

    C.ellip((0, 0.3, 3.25), (0.95, 1.8, 1.15), rot=rotx(-8))
    C.ball((0, -0.6, 3.45), 0.98)
    C.ball((0, 1.3, 3.05), 0.95)
    C.ellip((0, 0.6, 2.55), (0.8, 1.15, 0.75))
    neck = [(0, 1.95, 3.55), (0, 2.55, 4.05), (0, 3.0, 4.25)]
    C.chain(neck, [0.78, 0.62, 0.55])
    # bas
    C.ellip((0, 3.55, 4.25), (0.56, 0.9, 0.56))
    C.chain([(0, 4.2, 4.15), (0, 4.85, 3.98)], [0.42, 0.3])
    C.ellip((0, 4.05, 3.72), (0.45, 0.88, 0.26))
    C.ellip((0, 4.2, 3.92), (0.48, 0.9, 0.035), neg=True)
    for sx in (-1, 1):
        C.bump((sx * 0.35, 3.55, 4.75), 0.14, 0.07)             # kas boynuzu
        C.ball((sx * 0.42, 3.4, 3.95), 0.3)                     # cene kasi
        for k in range(5):
            C.bump((sx * 0.08, 3.8 + k * 0.22, 4.55 - k * 0.07), 0.07, 0.025)   # burun puruzu
    tail = [(0, -1.5, 3.55), (0, -3.2, 3.35), (0, -5.0, 2.95), (0, -6.8, 2.5), (0, -8.3, 2.15)]
    C.chain(tail, [0.85, 0.6, 0.38, 0.2, 0.06])

    legs = {}
    for sx, side in ((-1, 'L'), (1, 'R')):
        bk = [(sx * 0.62, -0.35, 3.1), (sx * 0.78, 0.45, 1.8), (sx * 0.72, -0.3, 0.7), (sx * 0.7, 0.0, 0.16), (sx * 0.7, 0.7, 0.0)]
        paw_leg(C, bk, [0.75, 0.42, 0.26, 0.2], hind=True)
        C.ellip((sx * 0.62, -0.05, 2.7), (0.45, 0.85, 0.95))
        legs[side] = (None, bk)
    arms = {}
    for sx, side in ((-1, 'L'), (1, 'R')):
        a = [(sx * 0.6, 2.0, 3.05), (sx * 0.74, 2.3, 2.75), (sx * 0.68, 2.55, 2.7)]
        C.chain(a, [0.16, 0.1, 0.07])
        arms[side] = (a[0], a[2])

    def col(co, n):
        c = mix(hide, back, smoothstep(0.1, 0.8, n.z))
        c = mix(c, belly, smoothstep(-0.1, -0.6, n.z))
        if n.z > -0.1 and co.y < 3.0:
            band = 0.5 + 0.5 * math.sin(co.y * 2.6 + noise.noise(co * 0.6) * 1.5)
            c = mix(c, stripe, smoothstep(0.62, 0.86, band) * smoothstep(-0.1, 0.5, n.z) * 0.8)
        if co.y > 3.2 and co.z > 4.35:
            c = mix(c, accent, smoothstep(4.35, 4.7, co.z) * 0.7)
        if co.z < 0.25:
            c = mix(c, hexc('2E2A22'), 0.5)
        return with_alpha(c, 0.0)
    C.paint_fn = col

    for i, sx in enumerate((-1, 1)):
        side = 'L' if sx < 0 else 'R'
        b = B()
        eye_part(b, (sx * 0.5, 3.45, 4.42), 0.11, (sx * 0.75, 0.6, 0.15), hexc('D8A21E'))
        C.part(b, 'Head')
        b = B()
        teeth_row(b, [(sx * (0.47 - k * 0.022), 3.62 + k * 0.17, 3.99 - k * 0.012) for k in range(8)], 0.17, 0.045, tooth)
        C.part(b, 'Head')
        b = B()
        teeth_row(b, [(sx * (0.44 - k * 0.022), 3.72 + k * 0.17, 3.88) for k in range(7)], 0.12, 0.04, tooth, down=(0, 0, 1))
        C.part(b, 'Jaw')
        bk = legs[side][1]
        # uc kalin parmak (II-IV), alttan bogumlu yastiklar, kut ve kalin tirnaklar; kucuk basparmak
        bird_foot(C, bk, sx, 'HoofB_' + side, toe_len=0.66, toe_r=0.12, claw_len=0.2, claw_col=hexc('2E2A22'),
                  spread=24.0, hallux=0.24, blunt=1.0)
        b = B()
        claws(b, arms[side][1], (0, 0.6, -1), 2, 0.05, 0.12, 0.03, hexc('2E2A22'))
        C.part(b, 'Arm_' + side)
    # sirt boyunca kucuk tuy/pul tutamlari
    mane(C, [(3.2 - k * 0.55, 5.0) for k in range(16)],
         lambda y: 'Neck2' if y > 2.6 else ('Neck1' if y > 1.9 else ('Spine' if y > 0.4 else ('Hips' if y > -1.5 else ('Tail1' if y > -3.2 else 'Tail2')))),
         lambda t: 0.4 - t * 0.25, 0.06, back, accent, back=(0, -1, 0), lift=0.6, n=3, spread=0.25, seed=5)

    skeleton(C, [(0, -1.0, 3.45), (0, 0.4, 3.3), (0, 1.6, 3.3)],
             neck, (0, 4.9, 3.95),
             tail=tail,
             legs=legs, jaw=[(0, 3.15, 3.85), (0, 4.8, 3.65)], arms=arms)
    rr = C.build(target_tris=30000, ao_strength=0.65, ao_dist=0.55)
    _prev(C, "TRex", 8.0, 5.0)
    return rr


# ======================================================================
# PARASAUROLOPHUS - kademe 3. 2.5 ton otcul suru, tupsu ibikli. Tetikte; tehlikede boru gibi oter.

def parasaurolophus():
    C = Creature("Parasaurolophus", res=0.025)
    hide, back, belly = hexc('C79A4C'), hexc('8A5A30'), hexc('EFE2BE')
    stripe, crest0, crest1 = hexc('5A3A20'), hexc('B84A2E'), hexc('E9C46A')

    C.ellip((0, 0.0, 2.0), (0.72, 1.55, 0.82))
    C.ball((0, -0.6, 2.2), 0.78)
    C.ball((0, 0.85, 1.85), 0.62)
    C.ellip((0, 0.1, 1.55), (0.6, 1.1, 0.45))
    neck = [(0, 1.35, 2.05), (0, 1.8, 2.45), (0, 2.1, 2.75)]
    C.chain(neck, [0.42, 0.3, 0.24])
    C.ellip((0, 2.35, 2.85), (0.22, 0.34, 0.24))
    C.chain([(0, 2.6, 2.78), (0, 2.95, 2.6)], [0.17, 0.12])
    C.ellip((0, 2.75, 2.55), (0.15, 0.3, 0.07))
    C.ellip((0, 2.8, 2.62), (0.16, 0.3, 0.006), neg=True)
    tail = [(0, -1.4, 2.3), (0, -2.6, 2.2), (0, -3.8, 1.9), (0, -4.9, 1.55)]
    C.chain(tail, [0.55, 0.38, 0.2, 0.07])

    front = [(0.42, 0.95, 1.55), (0.48, 1.05, 1.0), (0.44, 1.05, 0.5), (0.43, 1.08, 0.14), (0.43, 1.26, 0.0)]
    back_ = [(0.48, -0.6, 2.0), (0.56, -0.2, 1.2), (0.52, -0.62, 0.55), (0.5, -0.56, 0.2), (0.5, -0.22, 0.0)]
    legs = quad_legs(C, front, back_, [0.18, 0.13, 0.1, 0.085], [0.45, 0.28, 0.17, 0.14],
                     thigh=((0.5, -0.45, 1.75), (0.28, 0.5, 0.55)), leg=paw_leg)

    def col(co, n):
        c = mix(hide, back, smoothstep(0.1, 0.8, n.z))
        c = mix(c, belly, smoothstep(-0.15, -0.6, n.z))
        if n.z > 0.0 and co.y < 1.5:
            band = 0.5 + 0.5 * math.sin(co.y * 4.5 - co.z * 1.5)
            c = mix(c, stripe, smoothstep(0.65, 0.85, band) * smoothstep(0.0, 0.5, n.z) * 0.75)
        if co.z < 0.25:
            c = mix(c, hexc('3E3A30'), 0.5)
        return with_alpha(c, 0.0)
    C.paint_fn = col

    for i, sx in enumerate((-1, 1)):
        b = B()
        eye_part(b, (sx * 0.2, 2.36, 2.95), 0.065, (sx * 0.85, 0.45, 0.15), hexc('2A170C'))
        C.part(b, 'Head')
    b = B()
    # ibik: burun kemiginden cikan, kafatasi uzerinden geriye uzanan, yandan hafif basik ici bos boru
    horn_sheath(b, [(0, 2.58, 2.96), (0, 2.32, 3.16), (0, 2.0, 3.36), (0, 1.62, 3.5), (0, 1.26, 3.56), (0, 1.02, 3.52)],
                [0.09, 0.115, 0.12, 0.115, 0.1, 0.072], crest0, flat=0.68, sides=14, gloss=0.25)
    for fc in b.bm.faces:
        for l in fc.loops:
            c0 = l[b.cl]
            cc = mix(crest0, crest1, smoothstep(2.3, 1.2, l.vert.co.y))
            l[b.cl] = (cc[0], cc[1], cc[2], c0[3])
    C.part(b, 'Head')
    hoofc = hexc('3E3A30')
    for side, (f, bk) in legs.items():
        sx = -1 if side == 'L' else 1
        # on: II-IV parmaklar etli bir "eldiven" icinde bitisik, kucuk toynakli; V. parmak ayri ve tirnaksiz
        digit_foot(C, f, sx, 'HoofF_' + side,
                   [dict(a=-9, L=0.11, r=0.042, nw=1.1, nl=1.2), dict(a=0, L=0.13, r=0.045, nw=1.1, nl=1.25),
                    dict(a=9, L=0.11, r=0.042, nw=1.1, nl=1.2), dict(a=55, L=0.06, r=0.032, nail=None)],
                   (0.08, 0.07, 0.11, 0.01), hoofc, ankle_r=0.08)
        # arka: uc parmak, genis toynaksi uclar (kus ayagina benzer ama kut)
        digit_foot(C, bk, sx, 'HoofB_' + side,
                   [dict(a=-24, L=0.24, r=0.065, nw=1.35, nl=1.3), dict(a=0, L=0.3, r=0.075, nw=1.4, nl=1.4),
                    dict(a=24, L=0.25, r=0.065, nw=1.35, nl=1.3)],
                   (0.12, 0.12, 0.17, 0.05), hoofc, ankle_r=0.13)

    skeleton(C, [(0, -1.1, 2.25), (0, 0.0, 2.15), (0, 1.2, 1.95)],
             neck, (0, 2.95, 2.62),
             tail=tail,
             legs=legs, jaw=[(0, 2.3, 2.6), (0, 2.9, 2.5)])
    rr = C.build(target_tris=26000, ao_strength=0.6, ao_dist=0.4)
    _prev(C, "Parasaurolophus", 5.5, 3.0)
    return rr
