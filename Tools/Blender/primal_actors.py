# Primal - Oyun icindeki "aktor" modelleri: mizrak, Neandertal kolu (birinci sahis), av hayvanlari.
# Once primal_core.py ve primal_assets.py exec edilmis olmali.
# Tek malzeme slotu: PRIMAL_Actor (ruzgarsiz). Unity ekseni: Blender +Y = Unity ileri (+Z), Blender +Z = yukari.
# Hayvanlar parcali uretilir (govde, bas, 4 bacak); pivotlar eklem noktalarinda -> Unity'de prosedurel animasyon + ragdoll.

ACTOR_MATS = ('PRIMAL_Actor',)
ACTOR_DIR = MODEL_DIR + "/Actors"

A = {
    'wood': hexc('9C7148'), 'wood_dark': hexc('6E4C30'), 'flint': hexc('6F7C88'), 'flint_light': hexc('A9B6C0'),
    'leather': hexc('5E3F2A'), 'sinew': hexc('C9B48E'),
    'skin': hexc('C98E64'), 'skin_dark': hexc('A86E4A'), 'fur': hexc('6E4C33'), 'fur_light': hexc('8C6644'),
    'coat': hexc('A06D43'), 'coat_dark': hexc('7A5233'), 'mane': hexc('694731'), 'cream': hexc('E2CFA6'),
    'muzzle': hexc('D8C29C'), 'nose': hexc('2E2622'), 'eye': hexc('1C1715'), 'eye_hi': hexc('FFFFFF'),
    'leg_dark': hexc('5C4130'), 'hoof': hexc('3A302A'), 'antler': hexc('CBB487'), 'antler_tip': hexc('EADDBA'),
}


def actor_obj(b, name, loc=(0, 0, 0), parent=None):
    ob = b.obj(name, 180.0, ACTOR_MATS)
    if parent is not None:
        ob.parent = parent
    ob.location = Vector(loc)
    return ob


# ======================================================================
# MIZRAK  (merkez pivot, uc +Y'de, toplam ~1.9 m)

def spear_model():
    b = B()
    r = random.Random(11)
    # sap: hafif dalgali el yapimi agac
    n = 14
    path = [Vector((math.sin(i * 0.9) * 0.004, -0.95 + i * (1.70 / (n - 1)), math.cos(i * 1.3) * 0.004)) for i in range(n)]
    radii = [0.019 + 0.004 * math.sin(i * 0.5) for i in range(n)]
    radii[0] = 0.016

    def wood(co, nn):
        k = noise.noise(Vector((co.x * 40, co.y * 6.0, co.z * 40)))
        c = mix(A['wood'], A['wood_dark'], 0.35 + 0.45 * k)
        return c
    b.tube(path, radii, 10, wood, 0, cap_end=False, cap_start=True)
    # tas uc: yaprak biciminde cakmaktasi
    tip_c, tip_l = 0.835, 0.125
    verts = b.blob(Vector((0, tip_c, 0)), (0.05, tip_l, 0.016), 3, 0.0, 3,
                   lambda co, nn: mix(A['flint'], A['flint_light'], max(0.0, min(1.0, abs(co.x) / 0.04))), 0)
    for v in verts:
        t = (v.co.y - tip_c) / tip_l
        if t > 0:
            f = max(0.0, 1.0 - t) ** 0.85
            v.co.x *= f
            v.co.z *= 0.4 + 0.6 * f
        else:
            v.co.x *= 1.0 - 0.25 * (-t) ** 2
    # baglama: deri sargi halkalari
    for i in range(6):
        y = 0.70 - i * 0.022
        b.tube([Vector((0, y - 0.011, 0)), Vector((0, y + 0.011, 0))], [0.027, 0.027], 10,
               A['leather'] if i % 2 == 0 else A['sinew'], 0, cap_end=False)
    # tutamak sargisi
    for i in range(5):
        y = -0.18 + i * 0.03
        b.tube([Vector((0, y - 0.014, 0)), Vector((0, y + 0.014, 0))], [0.024, 0.024], 10, A['leather'], 0, cap_end=False)
    ob = actor_obj(b, "Spear")
    smooth(ob, 50)
    export_fbx([ob], "Spear", ACTOR_DIR)
    return "Spear tris=%d" % sum(len(p.vertices) - 2 for p in ob.data.polygons)


# ======================================================================
# NEANDERTAL KOLU (birinci sahis). Pivot = yumruk merkezi; kol geriye-asagi uzanir.

def arm_model():
    b = B()
    skin = lambda co, nn: mix(A['skin'], A['skin_dark'], max(0.0, min(1.0, 0.5 - nn.z * 0.6)))
    # yumruk: kalin, yuvarlak
    b.blob(Vector((0.0, 0.0, 0.0)), (0.062, 0.075, 0.066), 3, 0.04, 2, skin)
    # parmak bogumlari (sapin ustune kapanan)
    for i in range(4):
        y = 0.045 - i * 0.03
        b.blob(Vector((0.05, y, 0.035)), (0.03, 0.019, 0.03), 2, 0.0, i, skin)
    # basparmak
    b.tube([Vector((-0.045, -0.03, -0.02)), Vector((-0.05, 0.02, 0.025)), Vector((-0.03, 0.055, 0.04))],
           [0.024, 0.021, 0.017], 10, skin, 0)
    # on kol: tuylu, kaslı
    fpath = [Vector((0.0, -0.04, -0.02)), Vector((0.02, -0.18, -0.07)), Vector((0.045, -0.33, -0.14)), Vector((0.06, -0.48, -0.21))]
    hairy = lambda co, nn: mix(A['skin'], A['skin_dark'], 0.45 + 0.4 * noise.noise(co * 60.0))
    b.tube(fpath, [0.055, 0.068, 0.072, 0.075], 14, hairy, 0, cap_end=False)
    # bilekte deri bileklik
    b.tube([Vector((0.008, -0.085, -0.04)), Vector((0.014, -0.125, -0.055))], [0.064, 0.066], 14, A['leather'], 0, cap_end=False)
    # dirsekte post (kurk) manset
    fur = lambda co, nn: mix(A['fur'], A['fur_light'], 0.5 + 0.5 * noise.noise(co * 35.0))
    b.blob(Vector((0.058, -0.46, -0.2)), (0.11, 0.09, 0.105), 3, 0.18, 7, fur, 0, 5.0)
    ob = actor_obj(b, "ArmR")
    export_fbx([ob], "ArmR", ACTOR_DIR)
    return "ArmR tris=%d" % sum(len(p.vertices) - 2 for p in ob.data.polygons)


# ======================================================================
# MEGALOCEROS (dev geyik). Kok yerde; Body pivotu omuz-kalca ortasi (z=1.25).

def megaloceros():
    BODY_Z = 1.25

    def coat(co, nn):
        # sirt koyu, yanlar sicak kahve, karin krem
        c = mix(A['coat'], A['coat_dark'], max(0.0, min(1.0, nn.z * 1.4 - 0.2)))
        if nn.z < -0.35:
            c = mix(c, A['cream'], min(1.0, (-nn.z - 0.35) * 2.5))
        # kuyruk etrafi beyaz leke
        if co.y < -0.62 and co.z > -0.18:
            c = mix(c, A['cream'], min(1.0, (-0.62 - co.y) * 6.0))
        return c

    def hump(co, nn):
        c = mix(A['coat'], A['mane'], max(0.0, min(1.0, nn.z * 1.2 + 0.3)))
        if nn.z < -0.4:
            c = mix(c, A['cream'], min(1.0, (-nn.z - 0.4) * 2.0))
        return c

    # ---- govde
    b = B()
    b.blob(Vector((0, 0.0, 0.0)), (0.42, 0.74, 0.42), 3, 0.03, 1, coat)
    b.blob(Vector((0, 0.36, 0.1)), (0.40, 0.42, 0.48), 3, 0.03, 2, hump)
    b.blob(Vector((0, -0.42, 0.03)), (0.40, 0.40, 0.41), 3, 0.03, 3, coat)
    # kuyruk
    b.tube([Vector((0, -0.78, 0.2)), Vector((0, -0.88, 0.12)), Vector((0, -0.92, 0.0))], [0.065, 0.055, 0.03], 10, A['cream'], 0)
    body = actor_obj(b, "Body", (0, 0, BODY_Z))

    # ---- boyun + bas (pivot boyun dibi)
    h = B()
    h.tube([Vector((0, -0.05, -0.08)), Vector((0, 0.18, 0.25)), Vector((0, 0.34, 0.52)), Vector((0, 0.42, 0.62))],
           [0.25, 0.2, 0.15, 0.13], 16, hump, 0, cap_end=False)
    hc = Vector((0, 0.52, 0.66))
    h.blob(hc, (0.155, 0.235, 0.165), 3, 0.02, 4, lambda co, nn: mix(A['coat'], A['coat_dark'], max(0.0, nn.z)))
    h.blob(Vector((0, 0.7, 0.6)), (0.095, 0.13, 0.09), 3, 0.0, 5, A['muzzle'])
    h.blob(Vector((0, 0.815, 0.62)), (0.045, 0.03, 0.035), 2, 0.0, 6, A['nose'])
    for sx in (1, -1):
        # iri sevimli gozler + parlama
        h.blob(Vector((sx * 0.128, 0.565, 0.715)), (0.045, 0.045, 0.05), 2, 0.0, 7, A['eye'])
        h.blob(Vector((sx * 0.162, 0.585, 0.742)), (0.013, 0.013, 0.013), 1, 0.0, 8, A['eye_hi'])
        # kulaklar
        h.tube([Vector((sx * 0.1, 0.44, 0.75)), Vector((sx * 0.19, 0.41, 0.82)), Vector((sx * 0.27, 0.39, 0.86))],
               [0.035, 0.05, 0.012], 10, lambda co, nn: mix(A['coat'], A['cream'], 0.3), 0)
        # boynuz: govde kolu + kurek + catallar
        ac = lambda co, nn: mix(A['antler'], A['antler_tip'], max(0.0, min(1.0, (co.z - 0.95) * 2.5)))
        beam = [Vector((sx * 0.07, 0.46, 0.78)), Vector((sx * 0.18, 0.43, 0.86)), Vector((sx * 0.32, 0.37, 0.9)), Vector((sx * 0.47, 0.32, 0.94))]
        h.tube(beam, [0.045, 0.041, 0.038, 0.036], 10, ac, 0)
        # alin catali (one-yukari)
        h.tube([Vector((sx * 0.14, 0.44, 0.83)), Vector((sx * 0.2, 0.58, 0.88)), Vector((sx * 0.22, 0.68, 0.97))], [0.024, 0.018, 0.008], 8, ac, 0)
        # kurek: genis, yatik yelpaze; dis kenar yukari kalkik
        pc = Vector((sx * 0.72, 0.3, 1.0))
        PX, PY = 0.32, 0.21
        tilt = lambda lx, ly: lx * 0.5 + ly * 0.25
        pv = h.blob(pc, (PX, PY, 0.035), 3, 0.04, 9 + (sx > 0), ac)
        for v in pv:
            lx = (v.co.x - pc.x) * sx
            ly = v.co.y - pc.y
            v.co.z += tilt(lx, ly)
        # catallar: arka ve dis kenar boyunca, geriye-disa-yukari
        for i, th in enumerate((-150, -118, -86, -55, -24, 8, 38)):
            a = math.radians(th)
            lx, ly = math.cos(a) * PX * 0.9, math.sin(a) * PY * 0.9
            base = Vector((pc.x + sx * lx, pc.y + ly, pc.z + tilt(lx, ly)))
            dirv = Vector((sx * math.cos(a), math.sin(a), 0.55)).normalized()
            ln = 0.2 + 0.05 * math.sin(i * 1.7)
            tip = base + dirv * ln + Vector((0, 0, 0.04))
            h.tube([base, base + dirv * ln * 0.55, tip], [0.034, 0.022, 0.008], 8, ac, 0)
    head = actor_obj(h, "Head", (0, 0.66, 0.32), body)

    # ---- bacaklar (pivot omuz/kalca)
    def leg(name, loc, front):
        l = B()

        def lc(co, nn):
            t = max(0.0, min(1.0, (-co.z - 0.55) * 2.2))
            return mix(A['coat'], A['leg_dark'], t)
        if front:
            path = [Vector((0, 0, 0.08)), Vector((0, 0.03, -0.42)), Vector((0, 0.0, -0.78)), Vector((0, 0.03, -1.03)), Vector((0, 0.05, -1.08))]
            radii = [0.15, 0.085, 0.058, 0.05, 0.05]
            l.blob(Vector((0, 0.0, -0.08)), (0.12, 0.17, 0.26), 3, 0.0, 1, coat)
        else:
            path = [Vector((0, 0, 0.06)), Vector((0, 0.06, -0.38)), Vector((0, -0.12, -0.7)), Vector((0, -0.07, -1.05)), Vector((0, -0.05, -1.1))]
            radii = [0.17, 0.1, 0.062, 0.05, 0.05]
            l.blob(Vector((0, -0.02, -0.12)), (0.14, 0.23, 0.3), 3, 0.0, 2, coat)
        l.tube(path, radii, 12, lc, 0, cap_end=False)
        e = path[-1]
        l.blob(Vector((0, e.y + 0.02, e.z - 0.02)), (0.058, 0.075, 0.045), 2, 0.0, 3, A['hoof'])
        return actor_obj(l, name, loc, body)

    legs = [leg("LegFL", (-0.23, 0.46, -0.13), True), leg("LegFR", (0.23, 0.46, -0.13), True),
            leg("LegBL", (-0.23, -0.5, -0.11), False), leg("LegBR", (0.23, -0.5, -0.11), False)]

    objs = [body, head] + legs
    export_fbx(objs, "Megaloceros", ACTOR_DIR)
    tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in objs)
    return "Megaloceros tris=%d" % tris


def build_actors():
    clear_work()
    out = [spear_model()]
    clear_work()
    out.append(arm_model())
    clear_work()
    out.append(megaloceros())
    return out
