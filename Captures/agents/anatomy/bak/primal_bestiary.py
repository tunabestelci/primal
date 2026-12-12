# Primal - Tur kutuphanesi (her tur bir fonksiyon). Once primal_core, primal_assets, primal_creature exec edilmeli.
# Kademeler (oyun verisi Unity tarafinda PreySpecies'te):
#   1 Hipparion (uc parmakli kucuk at, ceylan seviyesi)  ...  5 T-Rex / Sauropod

# Anatomi kiti (ayaklar, boynuzlar) kosucu listesinde yoksa burada yuklenir (primal_kit'ten sonra exec edilmeli)
if 'cloven_foot' not in globals():
    exec(open("D:/unity oyun/primal/Tools/Blender/primal_anatomy.py", encoding="utf-8").read())


def _mirror(x, sx):
    return x * sx


# ======================================================================
# HIPPARION  - kademe 1. Omuz ~1.05 m. Kum rengi, arka kalcada silik zebra cizgileri, cizgili bacaklar, dik yele.


def hipparion():
    C = Creature("Hipparion", res=0.011)
    tan, back, cream = hexc('CC9C62'), hexc('8E6440'), hexc('F2E6CA')
    stripe, sock, nose = hexc('573A22'), hexc('453426'), hexc('3B302B')
    mane, mane_tip = hexc('5C3C27'), hexc('35241A')

    # kafa: eski tasarim koordinatlarindan yeni yere tasinir ve buyutulur (daha sevimli oran)
    OLD, HC, HS = Vector((0, 0.70, 1.44)), Vector((0, 0.655, 1.335)), 1.17

    def H(x, y, z):
        return tuple(HC + (Vector((x, y, z)) - OLD) * HS)

    # ---- govde
    C.ellip((0, -0.04, 0.86), (0.19, 0.44, 0.2))
    C.ball((0, 0.27, 0.85), 0.19)           # gogus
    C.ball((0, 0.37, 0.75), 0.12)           # gogus onu
    C.ball((0, 0.24, 0.98), 0.125)          # cidago
    C.ball((0, -0.37, 0.92), 0.19)          # sagri
    C.ball((0, -0.29, 1.0), 0.125)
    C.ellip((0, 0.0, 0.77), (0.17, 0.3, 0.135))   # karin
    # ---- boyun: kisa, kalin, kemerli
    C.chain([(0, 0.34, 0.93), (0, 0.44, 1.06), (0, 0.53, 1.19), (0, 0.59, 1.27)], [0.15, 0.127, 0.108, 0.097])
    C.chain([(0, 0.38, 1.04), (0, 0.47, 1.17), (0, 0.55, 1.28)], [0.085, 0.072, 0.062])
    # ---- bas
    C.ellip(H(0, 0.70, 1.44), tuple(v * HS for v in (0.076, 0.12, 0.086)))
    for sx in (-1, 1):
        C.ball(H(sx * 0.045, 0.71, 1.385), 0.068 * HS)              # yanaklar (dolgun)
    C.chain([H(0, 0.78, 1.405), H(0, 0.9, 1.345)], [0.063 * HS, 0.05 * HS])  # burun kemeri
    C.ball(H(0, 0.935, 1.33), 0.047 * HS)
    C.ellip(H(0, 0.79, 1.35), tuple(v * HS for v in (0.056, 0.11, 0.05)))   # alt cene
    C.ball(H(0, 0.93, 1.325), 0.052 * HS)                                     # dudak
    C.ellip(H(0, 0.9, 1.322), tuple(v * HS for v in (0.06, 0.07, 0.006)), neg=True)  # agiz cizgisi
    for sx in (-1, 1):
        C.ball(H(sx * 0.021, 0.978, 1.335), 0.012 * HS, neg=True)   # burun delikleri
        C.bump(H(sx * 0.062, 0.745, 1.49), 0.02, 0.007)            # kas kemeri

    # ---- bacaklar
    legs = {}
    for sx, side in ((-1, 'L'), (1, 'R')):
        f = [(sx * 0.13, 0.3, 0.86), (sx * 0.13, 0.27, 0.62), (sx * 0.115, 0.31, 0.38), (sx * 0.11, 0.315, 0.125), (sx * 0.11, 0.39, 0.0)]
        C.chain(f[:4], [0.108, 0.068, 0.041, 0.033])
        C.ball(f[2], 0.045)
        C.ball(f[3], 0.037)
        C.ellip((sx * 0.13, 0.31, 0.72), (0.072, 0.1, 0.145))   # kol kasi
        bk = [(sx * 0.12, -0.42, 0.9), (sx * 0.14, -0.3, 0.62), (sx * 0.12, -0.48, 0.4), (sx * 0.11, -0.455, 0.125), (sx * 0.11, -0.38, 0.0)]
        C.chain(bk[:4], [0.128, 0.084, 0.045, 0.033])
        C.ball(bk[2], 0.047)
        C.ball(bk[3], 0.037)
        C.ellip((sx * 0.12, -0.39, 0.76), (0.09, 0.165, 0.185))  # but kasi
        legs[side] = (f, bk)
    C.chain([(0, -0.58, 0.99), (0, -0.66, 0.92), (0, -0.7, 0.84)], [0.047, 0.036, 0.027])

    # ---- boya
    eyes = [Vector(H(sx * 0.064, 0.745, 1.47)) for sx in (-1, 1)]
    muzzle_y = H(0, 0.80, 1.4)[1]
    tip_y = H(0, 0.93, 1.33)[1]

    def body_col(co, n):
        z = co.z
        c = mix(tan, back, smoothstep(0.2, 0.85, n.z) * smoothstep(0.72, 1.0, z))
        # sirt cizgisi
        if abs(co.x) < 0.05 and n.z > 0.5 and co.y < 0.4:
            c = mix(c, stripe, smoothstep(0.05, 0.015, abs(co.x)) * 0.8)
        if n.z < -0.1 and z < 1.0:
            c = mix(c, cream, smoothstep(-0.1, -0.6, n.z))
        # arka kalcada zebra cizgileri
        if co.y < 0.0 and z > 0.45:
            band = 0.5 + 0.5 * math.sin((co.y * 1.0 - z * 0.6) * 40.0)
            w = smoothstep(0.0, -0.3, co.y) * smoothstep(-0.45, 0.1, n.z)
            c = mix(c, stripe, smoothstep(0.45, 0.7, band) * 0.95 * w)
        # bacak cizgileri + koyu corap
        if z < 0.6:
            band = 0.5 + 0.5 * math.sin(z * 60.0)
            c = mix(c, stripe, smoothstep(0.5, 0.72, band) * 0.9 * smoothstep(0.62, 0.45, z))
            c = mix(c, sock, smoothstep(0.18, 0.11, z))
        # yuz
        if co.y > muzzle_y:
            c = mix(c, cream, smoothstep(muzzle_y, muzzle_y + 0.08, co.y) * 0.9)
            c = mix(c, nose, smoothstep(tip_y - 0.01, tip_y + 0.03, co.y) * 0.85)
        for e in eyes:
            c = mix(c, cream, smoothstep(0.07, 0.045, (co - e).length) * 0.85)
        # yele kemeri
        if 0.34 < co.y < 0.62 and z > 0.98 and n.z > 0.15 and abs(co.x) < 0.06:
            c = mix(c, mane, 0.75)
        return with_alpha(c, 0.0)
    C.paint_fn = body_col

    # ---- detaylar
    for i, sx in enumerate((-1, 1)):
        side = 'L' if sx < 0 else 'R'
        b = B()
        eye_part(b, eyes[i], 0.043, (sx * 0.85, 0.45, 0.1), hexc('2A170C'))
        C.part(b, 'Head')
        b = B()
        ear_part(b, H(sx * 0.045, 0.665, 1.515), H(sx * 0.15, 0.63, 1.64), 0.05 * HS,
                 lambda co, nn, e0=Vector(H(sx * 0.045, 0.665, 1.515)): mix(tan, stripe, smoothstep(0.09, 0.15, (co - e0).length)),
                 hexc('E9B9AE'))
        C.part(b, 'Ear_' + side)
        f, bk = legs[side]
        for leg, bn in ((f, 'HoofF_'), (bk, 'HoofB_')):
            # tek toynak + yere degmeyen iki kucuk yan parmak (Hipparion uc parmakli at)
            horse_foot(C, leg, sx, bn + side, L=0.072, a=0.03, H=0.052, col=hexc('2A221C'), r_past=0.027)
    # yele: gur, dik firca (iki sira)
    for row in (-1, 0, 1):
        for i in range(11):
            t = i / 10
            p = Vector((row * 0.02, 0.36 + 0.21 * t, 1.112 + 0.235 * t - (0.0 if row == 0 else 0.012)))
            bn = 'Neck1' if t < 0.5 else 'Neck2'
            b = B()
            tuft_part(b, p, (row * 0.35, -0.4, 1), 0.105 - 0.03 * t - 0.025 * abs(row), 0.026, mane, mane_tip,
                      n=5, spread=0.28, seed=i * 3 + row + 5)
            C.part(b, bn)
    b = B()
    tuft_part(b, H(0, 0.665, 1.53), (0, 0.7, 0.5), 0.07, 0.02, mane, mane_tip, n=7, spread=0.45, seed=20)
    C.part(b, 'Head')
    b = B()
    tuft_part(b, (0, -0.7, 0.83), (0, -0.35, -1), 0.4, 0.032, mane, mane_tip, n=15, spread=0.22, seed=31, curl=0.1)
    C.part(b, 'Tail2')

    # ---- iskelet
    C.bone('Hips', (0, -0.42, 0.92), (0, -0.05, 0.92))
    C.bone('Spine', (0, -0.05, 0.92), (0, 0.33, 0.93), 'Hips')
    C.bone('Neck1', (0, 0.35, 0.96), (0, 0.46, 1.1), 'Spine')
    C.bone('Neck2', (0, 0.46, 1.1), (0, 0.58, 1.27), 'Neck1')
    C.bone('Head', (0, 0.58, 1.27), H(0, 0.97, 1.33), 'Neck2')
    C.bone('Tail1', (0, -0.58, 0.99), (0, -0.67, 0.91), 'Hips')
    C.bone('Tail2', (0, -0.67, 0.91), (0, -0.74, 0.55), 'Tail1')
    for sx, side in ((-1, 'L'), (1, 'R')):
        C.bone('Ear_' + side, H(sx * 0.045, 0.665, 1.515), H(sx * 0.15, 0.63, 1.64), 'Head')
        f, bk = legs[side]
        C.bone('UpperArm_' + side, f[0], f[1], 'Spine')
        C.bone('Forearm_' + side, f[1], f[2], 'UpperArm_' + side)
        C.bone('CannonF_' + side, f[2], f[3], 'Forearm_' + side)
        C.bone('HoofF_' + side, f[3], (f[4][0], f[4][1], 0.0), 'CannonF_' + side)
        C.bone('Thigh_' + side, bk[0], bk[1], 'Hips')
        C.bone('Shin_' + side, bk[1], bk[2], 'Thigh_' + side)
        C.bone('CannonB_' + side, bk[2], bk[3], 'Shin_' + side)
        C.bone('HoofB_' + side, bk[3], (bk[4][0], bk[4][1], 0.0), 'CannonB_' + side)
    return C.build(target_tris=16000, ao_strength=0.62, ao_dist=0.22)
