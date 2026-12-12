# Primal - yeni turler (3. dalga): Yunlu Gergedan, Magara Ayisi, Dev Kurt, Ankylosaurus, Velociraptor, Megatherium.
# Once primal_core, primal_assets, primal_creature, primal_texbake, primal_kit, primal_bestiary2 exec edilmeli.


def _side(sx):
    return 'L' if sx < 0 else 'R'


# ======================================================================
# YUNLU GERGEDAN (Coelodonta) - kademe 4. 2.5 ton, iki boynuzlu, yunlu. Saldirgan: bas egip hucum eder.

def woollyrhino():
    C = Creature("WoollyRhino", res=0.02)
    fur, back, belly = hexc('9C6238'), hexc('6A3E22'), hexc('BE9466')
    legc, skin, hornc, horn_tip = hexc('3E2A1C'), hexc('4A3C34'), hexc('3A3028'), hexc('A8988A')

    C.ellip((0, 0.0, 1.25), (0.74, 1.35, 0.7))
    C.ball((0, 0.72, 1.52), 0.62)                      # omuz kamburu
    C.ball((0, -0.92, 1.28), 0.62)                     # sagri
    C.ellip((0, 0.05, 0.92), (0.64, 1.1, 0.42))        # karin
    C.chain([(0, 1.2, 1.45), (0, 1.55, 1.22)], [0.55, 0.45])
    # bas: alcakta, one-asagi egik; agir burun
    C.ellip((0, 1.95, 1.0), (0.31, 0.6, 0.35), rot=rotx(-22))
    C.ellip((0, 2.38, 0.8), (0.27, 0.3, 0.27))
    C.ball((0, 2.55, 0.7), 0.17)
    C.ellip((0, 2.42, 0.6), (0.2, 0.2, 0.1))           # alt dudak
    C.ellip((0, 2.5, 0.66), (0.24, 0.18, 0.012), neg=True)
    for sx in (-1, 1):
        C.ball((sx * 0.12, 2.62, 0.74), 0.035, neg=True)     # burun delikleri
        C.bump((sx * 0.22, 2.05, 1.18), 0.1, 0.03)            # kas cikintisi
    C.chain([(0, -1.5, 1.4), (0, -1.68, 1.15), (0, -1.76, 0.9)], [0.1, 0.07, 0.045])

    front = [(0.45, 0.82, 1.0), (0.47, 0.9, 0.62), (0.45, 0.9, 0.36), (0.45, 0.92, 0.2), (0.45, 1.08, 0.0)]
    back_ = [(0.45, -0.95, 1.0), (0.47, -0.8, 0.62), (0.45, -0.98, 0.38), (0.45, -0.96, 0.2), (0.45, -0.8, 0.0)]
    legs = quad_legs(C, front, back_, [0.32, 0.24, 0.19, 0.17], [0.36, 0.25, 0.19, 0.17],
                     thigh=((0.42, -0.85, 0.98), (0.26, 0.42, 0.42)), upper=((0.45, 0.82, 0.98), (0.24, 0.32, 0.38)),
                     leg=pillar_leg)

    eyes = [Vector((sx * 0.26, 2.12, 1.1)) for sx in (-1, 1)]

    def col(co, n):
        c = mix(fur, back, smoothstep(0.2, 0.9, n.z) * 0.8)
        c = mix(c, belly, smoothstep(-0.1, -0.7, n.z) * 0.8)
        # omuz kamburunda koyu eyer, yanlarda acik yele
        c = mix(c, back, smoothstep(1.6, 1.95, co.z) * 0.6)
        c = mix(c, hexc('C08A56'), max(0.0, noise.noise(Vector((co.x * 2.0, co.y * 2.0, co.z * 5.0)))) * 0.45)
        if co.z < 0.6:
            c = mix(c, legc, smoothstep(0.6, 0.3, co.z))
        if co.y > 2.25:
            c = mix(c, skin, smoothstep(2.25, 2.45, co.y) * 0.85)    # ciplak burun
        for e in eyes:
            c = mix(c, hexc('2A1A10'), smoothstep(0.08, 0.05, (co - e).length) * 0.6)
        return with_alpha(c, 0.0)
    C.paint_fn = col

    ears = {}
    for i, sx in enumerate((-1, 1)):
        s = _side(sx)
        b = B()
        eye_part(b, eyes[i], 0.045, (sx * 0.85, 0.45, 0.1), hexc('22140A'))
        C.part(b, 'Head')
        ears[s] = ((sx * 0.2, 1.72, 1.36), (sx * 0.27, 1.6, 1.56))
        b = B()
        ear_part(b, ears[s][0], ears[s][1], 0.1, back, hexc('7A5040'), thick=0.025)
        C.part(b, 'Ear_' + s)
    # boynuzlar: on uzun yassi-kavisli, arka kisa
    hc = lambda co, nn: mix(hornc, horn_tip, clamp01((co.z - 0.85) / 1.2))
    # on boynuz: uzun, yandan basik (kilic gibi), burundan one-yukari egik, hafif geriye kavisli
    b = B()
    horn_sheath(b, [(0, 2.42, 0.86), (0, 2.6, 1.14), (0, 2.79, 1.42), (0, 2.95, 1.7), (0, 3.04, 1.93)],
                [0.165, 0.13, 0.095, 0.058, 0.014], hc, flat=0.55, sides=14, gloss=0.4)
    C.part(b, 'Head', gloss=0.4)
    # arka boynuz: alin uzerinde kisa
    b = B()
    horn_sheath(b, [(0, 2.02, 1.1), (0, 2.09, 1.32), (0, 2.12, 1.57)], [0.13, 0.085, 0.018], hc, flat=0.7, sides=12,
                gloss=0.4)
    C.part(b, 'Head', gloss=0.4)
    for side, (f, bk) in legs.items():
        sx = -1 if side == 'L' else 1
        # gergedan: uc parmak, her birinde genis toynak-tirnak; arkada yumusak taban yastigi
        for pts, bn, R0 in ((f, 'HoofF_', 0.2), (bk, 'HoofB_', 0.19)):
            column_foot(C, pts, sx, bn + side, R0, 0.2,
                        [(0, 0.46, 0.36, 0.42), (-58, 0.36, 0.3, 0.34), (58, 0.36, 0.3, 0.34)], hexc('2E241C'),
                        flare=1.0, oval=1.05, ankle_r=0.17, lobes=0.3)
    # yun: yanlarda sarkan, cene alti sakal, kambur ustu kabarik
    # yun: yanlarda govde boyunca uzanan iki kat (ust: kisa, deriye yatik; alt: uzun sarkan etek)
    for sx, sd in ((1, 21), (-1, 22)):
        fur_patch(C, 'Spine', (sx * 0.72, -0.1, 0.9), (sx, 0, -0.35), (1.0, 0.22), 34, 0.5, 0.08, fur, hexc('C89860'), sd, droop=0.9)
        fur_patch(C, 'Spine', (sx * 0.62, 0.3, 1.25), (sx, 0, 0.1), (0.75, 0.2), 16, 0.36, 0.075, fur, hexc('C89860'), sd + 10,
                  droop=0.85)
    fur_patch(C, 'Neck1', (0, 1.5, 0.85), (0, 0.3, -1), (0.3, 0.2), 14, 0.45, 0.07, back, fur, 25, droop=0.9)
    mane(C, [(1.35 - k * 0.22, 2.4) for k in range(7)], lambda y: 'Neck1' if y > 1.15 else 'Spine',
         lambda t: 0.3 - t * 0.12, 0.06, back, fur, back=(0, -1, 0), lift=0.55, n=4, spread=0.35, seed=26, xs=(-0.12, 0.12))
    b = B()
    tuft_part(b, (0, -1.76, 0.9), (0, -0.2, -1), 0.25, 0.04, back, legc, n=6, spread=0.25, seed=27)
    C.part(b, 'Tail2')

    skeleton(C, [(0, -1.25, 1.28), (0, -0.05, 1.32), (0, 1.0, 1.45)],
             [(0, 1.2, 1.45), (0, 1.45, 1.3), (0, 1.7, 1.15)], (0, 2.6, 0.75),
             tail=[(0, -1.5, 1.4), (0, -1.68, 1.15), (0, -1.8, 0.85)],
             legs=legs, jaw=[(0, 1.95, 0.82), (0, 2.5, 0.6)], ears=ears)
    rr = C.build(target_tris=26000, ao_strength=0.6, ao_dist=0.35)
    _prev(C, "WoollyRhino", 3.4, 2.0)
    return rr


# ======================================================================
# MAGARA AYISI - kademe 3. 500 kg. Saldirgan: arka ayaklarina kalkar, pencesiyle ezer.

def cavebear():
    C = Creature("CaveBear", res=0.014)
    fur, back, light = hexc('6E4A30'), hexc('4A3020'), hexc('A27A52')
    legc, nose, claw = hexc('34241A'), hexc('241A16'), hexc('3A3430')

    C.ellip((0, 0.0, 1.0), (0.55, 1.0, 0.55))
    C.ball((0, 0.5, 1.2), 0.5)                         # omuz kamburu
    C.ball((0, -0.62, 1.02), 0.48)
    C.ellip((0, 0.05, 0.76), (0.46, 0.75, 0.34))
    C.chain([(0, 0.85, 1.17), (0, 1.12, 1.12)], [0.4, 0.33])
    # bas: genis kubbe alin, kisa kalin burun
    C.ball((0, 1.33, 1.13), 0.29)
    C.ellip((0, 1.3, 1.28), (0.23, 0.24, 0.18))
    C.ellip((0, 1.6, 1.04), (0.14, 0.22, 0.13))
    C.ball((0, 1.78, 1.06), 0.075)
    C.ellip((0, 1.56, 0.94), (0.11, 0.17, 0.06))        # alt cene
    C.ellip((0, 1.62, 0.985), (0.13, 0.17, 0.006), neg=True)
    for sx in (-1, 1):
        C.ball((sx * 0.17, 1.4, 1.06), 0.16)            # yanaklar
        C.ball((sx * 0.035, 1.84, 1.07), 0.016, neg=True)
    C.chain([(0, -1.0, 1.1), (0, -1.1, 1.02)], [0.09, 0.06])

    front = [(0.3, 0.55, 0.88), (0.32, 0.62, 0.52), (0.3, 0.6, 0.24), (0.3, 0.64, 0.1), (0.3, 0.8, 0.0)]
    back_ = [(0.28, -0.7, 0.88), (0.3, -0.52, 0.52), (0.28, -0.72, 0.24), (0.28, -0.66, 0.1), (0.28, -0.46, 0.0)]
    legs = quad_legs(C, front, back_, [0.27, 0.2, 0.15, 0.13], [0.3, 0.2, 0.15, 0.13],
                     thigh=((0.27, -0.62, 0.85), (0.2, 0.3, 0.32)), upper=((0.3, 0.55, 0.85), (0.19, 0.25, 0.3)),
                     leg=lambda C, p, r, hind: paw_leg(C, p, r, hind, plantigrade=True))

    eyes = [Vector((sx * 0.135, 1.55, 1.19)) for sx in (-1, 1)]

    def col(co, n):
        c = mix(fur, back, smoothstep(0.2, 0.9, n.z) * 0.7)
        c = mix(c, light, max(0.0, noise.noise(Vector((co.x * 4.0, co.y * 4.0, co.z * 9.0)))) * 0.4)
        if co.z < 0.55:
            c = mix(c, legc, smoothstep(0.55, 0.25, co.z) * 0.85)
        if co.y > 1.45:
            c = mix(c, light, smoothstep(1.45, 1.6, co.y) * 0.7)       # acik burun
        if co.y > 1.74 and co.z > 1.0:
            c = mix(c, nose, 0.95)
        if abs(co.z - 0.985) < 0.012 and co.y > 1.5:
            c = mix(c, nose, 0.8)
        # gogus hilal lekesi
        if 0.6 < co.y < 1.0 and n.y > 0.3 and 0.75 < co.z < 1.05:
            c = mix(c, hexc('C8A47A'), 0.35 * smoothstep(0.3, 0.6, n.y))
        for e in eyes:
            c = mix(c, nose, smoothstep(0.06, 0.035, (co - e).length) * 0.6)
        return with_alpha(c, 0.0)
    C.paint_fn = col

    ears = {}
    for i, sx in enumerate((-1, 1)):
        s = _side(sx)
        b = B()
        eye_part(b, eyes[i], 0.03, (sx * 0.6, 0.8, 0.12), hexc('3A200E'))
        C.part(b, 'Head')
        ears[s] = ((sx * 0.18, 1.22, 1.4), (sx * 0.23, 1.18, 1.52))
        b = B()
        ear_part(b, ears[s][0], ears[s][1], 0.085, back, hexc('6E4A3A'), thick=0.025)
        C.part(b, 'Ear_' + s)
        b = B()
        teeth_row(b, [(sx * 0.07, 1.72, 0.99)], 0.07, 0.018, hexc('EEE4CC'))
        C.part(b, 'Head', gloss=0.45)
        b = B()
        tuft_part(b, (sx * 0.24, 1.38, 1.05), (sx * 1, -0.3, -0.4), 0.13, 0.04, fur, light, n=5, spread=0.3, seed=40 + i)
        C.part(b, 'Head')
    for side, (f, bk) in legs.items():
        sx = -1 if side == 'L' else 1
        # ayi: tabanina basar (plantigrad), 5 parmak hafif ice donuk; onde uzun kavisli pence
        paw_foot(C, f, sx, 'HoofF_' + side, 0.12, 0.1, claw, hexc('241A16'), toes=5, front=True, dewclaw=False,
                 plantigrade=True, heel=(f[2][0], f[2][1] - 0.02, 0.0), toe_in=10.0, claw_curl=0.75, spread=0.9)
        paw_foot(C, bk, sx, 'HoofB_' + side, 0.115, 0.065, claw, hexc('241A16'), toes=5, front=False, dewclaw=False,
                 plantigrade=True, heel=(bk[2][0], bk[2][1] - 0.06, 0.0), toe_in=8.0, claw_curl=0.6, spread=0.9)
    mane(C, [(0.95 - k * 0.16, 2.0) for k in range(8)], lambda y: 'Neck1' if y > 0.8 else 'Spine',
         lambda t: 0.2 - t * 0.08, 0.05, back, fur, back=(0, -1, 0), lift=0.6, n=4, spread=0.35, seed=41, xs=(-0.1, 0.1))
    fur_patch(C, 'Spine', (0.5, 0.35, 0.8), (1, 0, -0.4), (0.15, 0.35), 14, 0.22, 0.05, fur, light, 42, droop=0.85)
    fur_patch(C, 'Spine', (-0.5, 0.35, 0.8), (-1, 0, -0.4), (0.15, 0.35), 14, 0.22, 0.05, fur, light, 43, droop=0.85)

    skeleton(C, [(0, -0.85, 1.0), (0, 0.0, 1.05), (0, 0.75, 1.15)],
             [(0, 0.85, 1.15), (0, 1.0, 1.13), (0, 1.2, 1.12)], (0, 1.85, 1.04),
             tail=[(0, -1.0, 1.08), (0, -1.1, 1.02), (0, -1.18, 0.96)],
             legs=legs, jaw=[(0, 1.35, 0.98), (0, 1.72, 0.92)], ears=ears)
    rr = C.build(target_tris=24000, ao_strength=0.6, ao_dist=0.2)
    _prev(C, "CaveBear", 2.4, 1.4)
    return rr


# ======================================================================
# DEV KURT (Aenocyon) - kademe 2. 65 kg. Surude avlanir; yalnizken kacar, surusuyle saldirir.

def direwolf():
    C = Creature("DireWolf", res=0.0065)
    grey, back, belly = hexc('8C857A'), hexc('4E4A46'), hexc('E2DACB')
    dark, nose = hexc('2E2A28'), hexc('1E1A18')

    C.ball((0, 0.3, 0.67), 0.21)
    C.ellip((0, 0.1, 0.65), (0.17, 0.3, 0.21))
    C.ellip((0, -0.18, 0.66), (0.12, 0.18, 0.13))
    C.ball((0, -0.38, 0.66), 0.15)
    for sx in (-1, 1):
        C.ellip((sx * 0.1, 0.32, 0.77), (0.05, 0.1, 0.1))     # kurek kemikleri
    C.chain([(0, 0.42, 0.78), (0, 0.58, 0.88)], [0.15, 0.12])
    # bas: genis kafatasi, uzun burun
    C.ellip((0, 0.71, 0.925), (0.105, 0.12, 0.1))
    C.chain([(0, 0.8, 0.895), (0, 1.04, 0.86)], [0.06, 0.032])
    C.ball((0, 1.05, 0.868), 0.024)
    C.ellip((0, 0.9, 0.835), (0.04, 0.12, 0.022))         # alt cene
    C.ellip((0, 0.93, 0.85), (0.05, 0.12, 0.004), neg=True)
    for sx in (-1, 1):
        C.ball((sx * 0.075, 0.75, 0.885), 0.055)
        C.bump((sx * 0.06, 0.8, 0.97), 0.03, 0.01)           # kas kemeri
    tail = [(0, -0.5, 0.7), (0, -0.66, 0.6), (0, -0.8, 0.46), (0, -0.88, 0.32)]
    C.chain(tail, [0.05, 0.075, 0.075, 0.035])

    front = [(0.1, 0.3, 0.55), (0.11, 0.34, 0.33), (0.1, 0.32, 0.14), (0.1, 0.33, 0.04), (0.1, 0.39, 0.0)]
    back_ = [(0.1, -0.4, 0.6), (0.11, -0.26, 0.36), (0.1, -0.44, 0.15), (0.1, -0.42, 0.04), (0.1, -0.36, 0.0)]
    legs = quad_legs(C, front, back_, [0.095, 0.066, 0.04, 0.034], [0.12, 0.072, 0.04, 0.034],
                     thigh=((0.095, -0.36, 0.52), (0.085, 0.15, 0.15)), upper=((0.11, 0.3, 0.52), (0.07, 0.1, 0.12)),
                     leg=paw_leg)

    eyes = [Vector((sx * 0.066, 0.81, 0.955)) for sx in (-1, 1)]

    def col(co, n):
        c = mix(grey, back, smoothstep(0.2, 0.85, n.z) * smoothstep(0.55, 0.75, co.z) * 0.85)   # koyu eyer
        c = mix(c, belly, smoothstep(-0.05, -0.6, n.z))
        c = mix(c, hexc('B0A898'), max(0.0, noise.noise(Vector((co.x * 9.0, co.y * 9.0, co.z * 20.0)))) * 0.35)
        if co.y > 0.8:
            c = mix(c, belly, smoothstep(0.85, 0.95, co.y) * smoothstep(0.92, 0.8, co.z) * 0.8)   # acik burun alti
            if co.z > 0.88:
                c = mix(c, hexc('6A645C'), 0.4)
        if co.y > 1.035 and co.z > 0.855:
            c = mix(c, nose, 0.95)
        if abs(co.z - 0.85) < 0.005 and co.y > 0.88:
            c = mix(c, dark, 0.8)
        for e in eyes:
            d = (co - e).length
            c = mix(c, belly, smoothstep(0.04, 0.028, d) * 0.6)
            c = mix(c, dark, smoothstep(0.027, 0.023, d) * 0.8)
        if co.y < -0.8:
            c = mix(c, dark, smoothstep(-0.8, -0.88, co.y))     # kara kuyruk ucu
        if co.z < 0.05:
            c = mix(c, back, 0.4)
        return with_alpha(c, 0.0)
    C.paint_fn = col

    ears = {}
    for i, sx in enumerate((-1, 1)):
        s = _side(sx)
        b = B()
        eye_part(b, eyes[i], 0.021, (sx * 0.55, 0.82, 0.12), hexc('D8A030'))
        C.part(b, 'Head')
        ears[s] = ((sx * 0.07, 0.69, 1.0), (sx * 0.1, 0.65, 1.13))
        b = B()
        ear_part(b, ears[s][0], ears[s][1], 0.048, back, hexc('C8B0A0'), thick=0.012)
        C.part(b, 'Ear_' + s)
        b = B()
        teeth_row(b, [(sx * 0.022, 1.0, 0.853)], 0.022, 0.006, hexc('F2ECDA'))
        C.part(b, 'Head', gloss=0.45)
        b = B()
        tuft_part(b, (sx * 0.1, 0.72, 0.87), (sx * 1, -0.6, -0.3), 0.06, 0.016, grey, grey, n=4, spread=0.3, seed=60 + i)
        C.part(b, 'Head')
    # boyun yelesi (kis postu) ve kalin kuyruk
    mane(C, [(0.62 - k * 0.07, 1.4) for k in range(8)], lambda y: 'Neck2' if y > 0.5 else ('Neck1' if y > 0.38 else 'Spine'),
         lambda t: 0.1 - t * 0.04, 0.02, back, grey, back=(0, -1, 0), lift=0.5, n=4, spread=0.35, seed=62, xs=(-0.04, 0.04))
    for side, (f, bk) in legs.items():
        sx = -1 if side == 'L' else 1
        # kurt: parmak ucunda, oval pati, 4 parmak; kut, gorunur tirnaklar; onde mahmuz
        paw_foot(C, f, sx, 'HoofF_' + side, 0.04, 0.022, dark, hexc('201C1A'), toes=4, front=True, claw_curl=0.45,
                 spread=0.8)
        paw_foot(C, bk, sx, 'HoofB_' + side, 0.036, 0.02, dark, hexc('201C1A'), toes=4, front=False, claw_curl=0.45,
                 spread=0.8)

    skeleton(C, [(0, -0.45, 0.66), (0, -0.05, 0.67), (0, 0.32, 0.72)],
             [(0, 0.42, 0.78), (0, 0.52, 0.85), (0, 0.62, 0.9)], (0, 1.02, 0.87),
             tail=tail, legs=legs, jaw=[(0, 0.72, 0.85), (0, 0.98, 0.82)], ears=ears)
    rr = C.build(target_tris=18000, ao_strength=0.55, ao_dist=0.1)
    _prev(C, "DireWolf", 1.5, 0.9)
    return rr


# ======================================================================
# ANKYLOSAURUS - kademe 4. 6 ton zirhli tank. Ustten mizrak sekip gider; kuyruk topuzuyla vurur.

def ankylosaurus():
    C = Creature("Ankylosaurus", res=0.03)
    hide, back, belly = hexc('A08A5C'), hexc('6A5A3A'), hexc('D4C49C')
    plate, plate_tip, band = hexc('C8B48A'), hexc('EEE0BE'), hexc('8A4A2A')

    C.ellip((0, 0.0, 1.15), (1.15, 2.0, 0.66))
    C.ellip((0, 0.0, 0.85), (0.95, 1.65, 0.42))
    C.ball((0, -1.4, 1.1), 0.72)
    C.chain([(0, 1.85, 1.05), (0, 2.3, 0.95)], [0.55, 0.45])
    # bas: genis, ucgen, gagali
    C.ellip((0, 2.72, 0.9), (0.46, 0.5, 0.3))
    C.ellip((0, 3.1, 0.8), (0.28, 0.22, 0.2))
    C.ellip((0, 3.02, 0.66), (0.24, 0.22, 0.08))
    C.ellip((0, 3.1, 0.71), (0.27, 0.22, 0.008), neg=True)
    for sx in (-1, 1):
        C.ball((sx * 0.12, 3.28, 0.84), 0.04, neg=True)
    tail = [(0, -1.9, 1.1), (0, -3.0, 0.95), (0, -4.0, 0.82), (0, -4.7, 0.74), (0, -5.25, 0.7)]
    C.chain(tail[:4], [0.5, 0.3, 0.17, 0.11])
    # kuyruk topuzu
    C.ellip((0, -5.1, 0.7), (0.55, 0.45, 0.3))
    for sx in (-1, 1):
        C.ball((sx * 0.36, -5.05, 0.7), 0.3)

    front = [(0.75, 1.3, 0.9), (0.82, 1.36, 0.55), (0.82, 1.34, 0.36), (0.82, 1.38, 0.2), (0.82, 1.55, 0.0)]
    back_ = [(0.75, -1.2, 0.95), (0.82, -1.0, 0.55), (0.82, -1.2, 0.38), (0.82, -1.17, 0.21), (0.82, -0.95, 0.0)]
    legs = quad_legs(C, front, back_, [0.32, 0.25, 0.2, 0.18], [0.38, 0.27, 0.21, 0.19],
                     thigh=((0.72, -1.15, 0.95), (0.3, 0.45, 0.42)), leg=pillar_leg)

    eyes = [Vector((sx * 0.38, 2.88, 0.98)) for sx in (-1, 1)]

    def col(co, n):
        c = mix(hide, back, smoothstep(0.2, 0.85, n.z))
        c = mix(c, belly, smoothstep(-0.1, -0.6, n.z))
        # sirtta enine koyu-kizil bantlar
        if n.z > 0.2:
            bnd = 0.5 + 0.5 * math.sin(co.y * 2.4 + noise.noise(co * 0.8) * 1.2)
            c = mix(c, band, smoothstep(0.6, 0.85, bnd) * 0.5 * smoothstep(0.2, 0.6, n.z))
        if co.y > 3.05:
            c = mix(c, hexc('4A3E2E'), smoothstep(3.05, 3.2, co.y) * 0.7)      # gaga
        if co.z < 0.15:
            c = mix(c, hexc('3E3426'), 0.5)
        return with_alpha(c, 0.0)
    C.paint_fn = col

    for i, sx in enumerate((-1, 1)):
        b = B()
        eye_part(b, eyes[i], 0.05, (sx * 0.85, 0.4, 0.15), hexc('C08A20'))
        C.part(b, 'Head')
        b = B()
        horn_part(b, (sx * 0.36, 2.48, 1.02), (sx * 0.62, 2.3, 1.12), 0.1, plate, plate_tip, sides=8, segs=4)
        C.part(b, 'Head')
        b = B()
        horn_part(b, (sx * 0.36, 2.6, 0.78), (sx * 0.58, 2.55, 0.68), 0.08, plate, plate_tip, sides=8, segs=4)
        C.part(b, 'Head')
    for side, (f, bk) in legs.items():
        sx = -1 if side == 'L' else 1
        # genis, kisa parmakli; on 5, arka 4 yuvarlak toynakli parmak
        digit_foot(C, f, sx, 'HoofF_' + side,
                   [dict(a=a, L=l, r=0.06, nail=('hoof' if k < 4 else None), nw=1.2, nl=1.25)
                    for k, (a, l) in enumerate(((-56, 0.07), (-27, 0.1), (0, 0.11), (27, 0.1), (54, 0.06)))],
                   (0.18, 0.15, 0.2, 0.0), hexc('3E3426'), toe_in=-10.0, ankle_r=0.17)
        digit_foot(C, bk, sx, 'HoofB_' + side,
                   [dict(a=a, L=l, r=0.07, nw=1.25, nl=1.3) for a, l in ((-40, 0.11), (-13, 0.16), (13, 0.16), (40, 0.12))],
                   (0.2, 0.18, 0.22, 0.04), hexc('3E3426'), toe_in=-5.0, ankle_r=0.18)

    # zirh: sirt boyunca sira sira kemik dugmeler, yanlarda sivri dikenler; kuyrukta bantlar
    def bone_at(y):
        if y > 1.8: return 'Neck1'
        if y > 0.2: return 'Spine'
        if y > -1.9: return 'Hips'
        if y > -3.0: return 'Tail1'
        if y > -4.0: return 'Tail2'
        return 'Tail3'

    def armor(C):
        for row, y in enumerate([1.8 - k * 0.34 for k in range(11)]):
            b = B()
            for x in [-0.84, -0.56, -0.28, 0.0, 0.28, 0.56, 0.84]:
                xx = x + (0.14 if row % 2 else 0.0)
                if abs(xx) > 0.95:
                    continue
                h = C.surf((xx, y, 4.0), (0, 0, -1), 6.0)
                if h is None or h[1].z < 0.25:
                    continue
                hp, hn = h
                big = 1.0 - abs(xx) * 0.35
                horn_part(b, hp - hn * 0.03, hp + hn * 0.1 * big, 0.11 * big, plate, plate_tip, sides=7, segs=3, power=0.55, tip_r=0.35)
            C.part(b, bone_at(y), gloss=0.15)
        for y in [1.4 - k * 0.42 for k in range(8)]:
            b = B()
            for sx in (-1, 1):
                h = C.surf((sx * 1.06, y, 4.0), (0, 0, -1), 6.0)
                if h is None:
                    continue
                hp, hn = h
                tip = hp + Vector((sx * 1.0, -0.3, 0.12)).normalized() * 0.34
                horn_part(b, hp - hn * 0.04, tip, 0.1, plate, plate_tip, sides=8, segs=4, power=0.8)
            C.part(b, bone_at(y), gloss=0.3)
        for y in (-2.3, -2.8, -3.3, -3.8, -4.3):
            b = B()
            for sx in (-1, 1):
                h = C.surf((sx * (0.42 + (y + 2.3) * 0.11), y, 4.0), (0, 0, -1), 6.0)
                if h is None:
                    continue
                hp, hn = h
                horn_part(b, hp - hn * 0.02, hp + hn * 0.13, 0.07, plate, plate_tip, sides=7, segs=3, power=0.7)
            C.part(b, bone_at(y), gloss=0.2)
    C.later(armor)

    skeleton(C, [(0, -1.6, 1.12), (0, 0.0, 1.2), (0, 1.6, 1.08)],
             [(0, 1.85, 1.05), (0, 2.1, 1.0), (0, 2.4, 0.95)], (0, 3.25, 0.82),
             tail=tail, legs=legs, jaw=[(0, 2.6, 0.75), (0, 3.15, 0.66)])
    rr = C.build(target_tris=34000, ao_strength=0.65, ao_dist=0.4)
    _prev(C, "Ankylosaurus", 6.0, 1.8)
    return rr


# ======================================================================
# VELOCIRAPTOR - kademe 2. 20 kg, tuylu, orak pencelidir. Suru halinde kusatir.

def velociraptor():
    C = Creature("Velociraptor", res=0.006)
    rust, back, belly = hexc('B8743E'), hexc('7A3E22'), hexc('EAD8AE')
    stripe, crest, crest2 = hexc('3A2016'), hexc('2E7290'), hexc('8ADAE8')

    C.ellip((0, 0.03, 0.58), (0.11, 0.24, 0.13))
    C.ball((0, 0.2, 0.6), 0.11)
    C.ball((0, -0.12, 0.59), 0.12)
    neck = [(0, 0.25, 0.64), (0, 0.34, 0.74), (0, 0.4, 0.82)]
    C.chain(neck, [0.07, 0.055, 0.045])
    C.ellip((0, 0.46, 0.86), (0.055, 0.08, 0.055))
    C.chain([(0, 0.5, 0.85), (0, 0.64, 0.83)], [0.045, 0.024])
    C.ellip((0, 0.56, 0.815), (0.03, 0.07, 0.017))
    C.ellip((0, 0.57, 0.828), (0.038, 0.075, 0.004), neg=True)
    for sx in (-1, 1):
        C.ball((sx * 0.018, 0.635, 0.838), 0.006, neg=True)
        C.bump((sx * 0.035, 0.46, 0.9), 0.014, 0.005)
    tail = [(0, -0.2, 0.6), (0, -0.45, 0.6), (0, -0.75, 0.58), (0, -1.05, 0.55), (0, -1.3, 0.52)]
    C.chain(tail, [0.09, 0.055, 0.035, 0.02, 0.008])

    legs = {}
    for sx, side in ((-1, 'L'), (1, 'R')):
        bk = [(sx * 0.08, -0.08, 0.55), (sx * 0.1, 0.03, 0.33), (sx * 0.09, -0.08, 0.14), (sx * 0.09, -0.04, 0.03), (sx * 0.09, 0.06, 0.0)]
        paw_leg(C, bk, [0.075, 0.042, 0.024, 0.018], hind=True)
        C.ellip((sx * 0.085, -0.05, 0.48), (0.06, 0.1, 0.11))
        legs[side] = (None, bk)
    arms = {}
    for sx, side in ((-1, 'L'), (1, 'R')):
        a = [(sx * 0.07, 0.2, 0.56), (sx * 0.09, 0.27, 0.47), (sx * 0.08, 0.33, 0.44)]
        C.chain(a, [0.025, 0.017, 0.012])
        arms[side] = (a[0], a[2])

    eyes = [Vector((sx * 0.042, 0.48, 0.875)) for sx in (-1, 1)]

    def col(co, n):
        c = mix(rust, back, smoothstep(0.1, 0.8, n.z))
        c = mix(c, belly, smoothstep(-0.1, -0.6, n.z))
        if n.z > -0.1 and co.y < 0.25:
            bnd = 0.5 + 0.5 * math.sin(co.y * 38.0 + noise.noise(co * 6.0) * 1.4)
            c = mix(c, stripe, smoothstep(0.6, 0.85, bnd) * 0.8 * smoothstep(-0.1, 0.4, n.z))
        if co.y > 0.42 and co.z > 0.86:
            c = mix(c, crest, smoothstep(0.86, 0.91, co.z) * 0.7)        # mavi tepe
        if co.y < -1.0:
            c = mix(c, stripe, 0.5)
        for e in eyes:
            c = mix(c, hexc('F0D070'), smoothstep(0.03, 0.02, (co - e).length))
        if co.z < 0.03:
            c = mix(c, hexc('3A3020'), 0.6)
        return with_alpha(c, 0.0)
    C.paint_fn = col

    for i, sx in enumerate((-1, 1)):
        s = _side(sx)
        b = B()
        eye_part(b, eyes[i], 0.017, (sx * 0.85, 0.45, 0.15), hexc('2B1A08'))
        C.part(b, 'Head')
        bk = legs[s][1]
        # III-IV parmaga basar; II. parmak yerden kalkik, ustunde buyuk orak pence; kucuk basparmak
        bird_foot(C, bk, sx, 'HoofB_' + s, toe_len=0.075, toe_r=0.011, claw_len=0.016, claw_col=hexc('2E2A22'),
                  spread=20.0, hallux=0.25, sickle=0.062, as_parts=hexc('8E5630'))
        b = B()
        claws(b, arms[s][1], (0, 0.5, -1), 3, 0.01, 0.03, 0.005, hexc('2E2A22'))
        C.part(b, 'Arm_' + s)
        b = B()
        teeth_row(b, [(sx * 0.027, 0.53 + k * 0.025, 0.826) for k in range(4)], 0.012, 0.0035, hexc('F2EAD2'))
        C.part(b, 'Head', gloss=0.45)
        # kol tuyleri (kanatcik)
        b = B()
        for k in range(5):
            t = k / 4.0
            root = Vector(arms[s][0]).lerp(Vector(arms[s][1]), t)
            tuft_part(b, root, (sx * 0.35, -0.6, -0.5), 0.09 + 0.02 * (1 - abs(t - 0.5) * 2), 0.009, back, stripe, n=2, spread=0.12, seed=80 + k + i * 10)
        C.part(b, 'Arm_' + s)
    # tepe ve sirt tuyleri, kuyruk yelpazesi
    b = B()
    tuft_part(b, (0, 0.45, 0.905), (0, -0.8, 0.8), 0.08, 0.011, crest, crest2, n=7, spread=0.35, seed=91)
    C.part(b, 'Head')
    mane(C, [(0.38 - k * 0.1, 1.6) for k in range(7)],
         lambda y: 'Neck2' if y > 0.33 else ('Neck1' if y > 0.24 else 'Spine'),
         lambda t: 0.07 - t * 0.02, 0.01, back, crest, back=(0, -1, 0), lift=0.45, n=3, spread=0.3, seed=92)
    for k, y in enumerate((-0.95, -1.08, -1.2, -1.3)):
        b = B()
        for sx in (-1, 1):
            tuft_part(b, (sx * 0.01, y, 0.53), (sx * 1.0, -0.6, 0.15), 0.1, 0.009, back, stripe, n=2, spread=0.15, seed=95 + k * 3 + sx)
        C.part(b, 'Tail4' if y < -1.05 else 'Tail3')

    skeleton(C, [(0, -0.15, 0.59), (0, 0.03, 0.59), (0, 0.2, 0.61)],
             neck, (0, 0.65, 0.83),
             tail=tail, legs=legs, jaw=[(0, 0.47, 0.83), (0, 0.63, 0.81)], arms=arms)
    rr = C.build(target_tris=16000, ao_strength=0.55, ao_dist=0.07)
    _prev(C, "Velociraptor", 1.5, 0.9)
    return rr


# ======================================================================
# MEGATHERIUM - kademe 4. 4 ton dev yer tembel hayvani. Savunmaci: arka ayaklarina kalkar, pencelerini savurur.

def megatherium():
    C = Creature("Megatherium", res=0.026)
    fur, back, light = hexc('7A6A54'), hexc('54463A'), hexc('A8967A')
    skin, claw = hexc('3E342C'), hexc('2E2824')

    C.ball((0, -0.6, 1.5), 0.95)                       # dev kalca
    C.ellip((0, 0.3, 1.55), (0.8, 1.2, 0.8))
    C.ellip((0, 1.0, 1.65), (0.62, 0.6, 0.6))
    C.ellip((0, -0.1, 1.05), (0.72, 1.0, 0.5))
    C.chain([(0, 1.45, 1.8), (0, 1.8, 1.92)], [0.45, 0.33])
    # kucuk bas, uzun burun
    C.ellip((0, 2.15, 1.92), (0.24, 0.36, 0.25))
    C.ellip((0, 2.5, 1.84), (0.16, 0.24, 0.16))
    C.ball((0, 2.7, 1.83), 0.1)
    C.ellip((0, 2.45, 1.7), (0.12, 0.2, 0.07))
    C.ellip((0, 2.52, 1.76), (0.15, 0.22, 0.006), neg=True)
    tail = [(0, -1.45, 1.25), (0, -1.9, 0.8), (0, -2.2, 0.35)]
    C.chain(tail, [0.42, 0.3, 0.15])

    front = [(0.55, 1.0, 1.3), (0.6, 1.15, 0.75), (0.6, 1.05, 0.4), (0.62, 1.05, 0.25), (0.62, 1.3, 0.0)]
    back_ = [(0.6, -0.7, 1.2), (0.65, -0.45, 0.7), (0.62, -0.7, 0.38), (0.6, -0.7, 0.25), (0.6, -0.38, 0.0)]
    legs = quad_legs(C, front, back_, [0.32, 0.24, 0.19, 0.17], [0.5, 0.34, 0.24, 0.21],
                     thigh=((0.55, -0.6, 1.15), (0.35, 0.5, 0.55)), leg=pillar_leg)

    eyes = [Vector((sx * 0.2, 2.3, 2.0)) for sx in (-1, 1)]

    def col(co, n):
        c = mix(fur, back, smoothstep(0.3, 0.9, n.z) * 0.6)
        c = mix(c, light, max(0.0, noise.noise(Vector((co.x * 2.5, co.y * 2.5, co.z * 6.0)))) * 0.5)
        if co.z < 0.45:
            c = mix(c, skin, smoothstep(0.45, 0.2, co.z) * 0.7)
        if co.y > 2.4:
            c = mix(c, skin, smoothstep(2.4, 2.6, co.y) * 0.85)
        for e in eyes:
            c = mix(c, back, smoothstep(0.08, 0.05, (co - e).length) * 0.7)
        return with_alpha(c, 0.0)
    C.paint_fn = col

    for i, sx in enumerate((-1, 1)):
        s = _side(sx)
        b = B()
        eye_part(b, eyes[i], 0.035, (sx * 0.85, 0.45, 0.12), hexc('2A1A10'))
        C.part(b, 'Head')
        f, bk = legs[s]
        # on: parmak eklemlerinin dis kenarina basar, dev pencelar ice-geriye katli; arka: tabanin dis kenari
        sloth_foot(C, f, sx, 'HoofF_' + s, 0.2, 0.34, claw, front=True)
        sloth_foot(C, bk, sx, 'HoofB_' + s, 0.22, 0.22, claw, front=False)
    # yun: govde boyunca iki kat (ust kisa yatik, alt uzun sarkan); dikey serit degil
    for sx, sd in ((1, 100), (-1, 101)):
        fur_patch(C, 'Spine', (sx * 0.8, -0.15, 1.05), (sx, 0, -0.3), (1.0, 0.3), 30, 0.42, 0.08, fur, light, sd, droop=0.9)
        fur_patch(C, 'Spine', (sx * 0.75, 0.1, 1.45), (sx, 0, 0.1), (0.85, 0.25), 16, 0.32, 0.075, fur, light, sd + 2, droop=0.85)
    fur_patch(C, 'Neck1', (0, 1.6, 1.5), (0, 0.3, -1), (0.3, 0.2), 12, 0.35, 0.07, back, fur, 105, droop=0.9)
    for k, (sx, y, bone) in enumerate(((1, 1.05, 'UpperArm_R'), (-1, 1.05, 'UpperArm_L'), (1, -0.6, 'Thigh_R'), (-1, -0.6, 'Thigh_L'))):
        fur_patch(C, bone, (sx * 0.7, y, 0.95), (sx, 0, -0.4), (0.2, 0.12), 8, 0.35, 0.07, fur, back, 110 + k, droop=0.9)

    skeleton(C, [(0, -1.1, 1.4), (0, 0.2, 1.6), (0, 1.25, 1.75)],
             [(0, 1.45, 1.8), (0, 1.65, 1.86), (0, 1.85, 1.92)], (0, 2.75, 1.84),
             tail=tail, legs=legs, jaw=[(0, 2.1, 1.75), (0, 2.6, 1.7)])
    rr = C.build(target_tris=26000, ao_strength=0.6, ao_dist=0.35)
    _prev(C, "Megatherium", 4.0, 2.6)
    return rr
