# Primal - Oyun aksesuarlari 2: takas sunagi, et paketi.
# Once primal_core, primal_assets, primal_creature, primal_kit exec edilmeli.

PROP_DIR = MODEL_DIR + "/Actors"


def _stone(b, c, s, seed, col0, col1, flat=1.0):
    r = random.Random(seed)
    cc = Vector(c)
    vs = b.blob(cc, (s[0], s[1], s[2] * flat), 2, 0.22, seed, col0, noise_freq=1.3)
    faces = set(f for v in vs for f in v.link_faces)
    for f in faces:
        for l in f.loops:
            k = noise.noise(l.vert.co * 3.0 + Vector((seed, 0, 0)))
            top = smoothstep(cc.z, cc.z + s[2] * flat, l.vert.co.z)
            c2 = mix(col0, col1, 0.5 + 0.5 * k)
            l[b.cl] = with_alpha(mix(c2, P['moss'], smoothstep(0.55, 0.9, top) * smoothstep(0.1, 0.4, k) * 0.7), 0.0)


def trade_altar():
    """Takas sunagi: yassi kurban tasi, fil disi kemer, kafatasli totemler, aski ipleri, yer halkasi."""
    rock0, rock1 = hexc('8E8780'), hexc('B0A79A')
    ochre, ivory, ivory2 = hexc('B5462B'), hexc('EFE3C6'), hexc('CDBB92')
    wood, wood2, hide = hexc('6E4A30'), hexc('8F6844'), hexc('B98C5E')
    b = B()
    # basamak taslari ve sunak masasi
    for i, (x, y, sx, sy) in enumerate(((-0.9, -0.2, 0.7, 0.6), (0.85, -0.1, 0.65, 0.7), (-0.6, 0.6, 0.55, 0.5), (0.6, 0.7, 0.6, 0.5))):
        _stone(b, (x, y, 0.32), (sx, sy, 0.42), 10 + i, rock0, rock1)
    slab = b.blob(Vector((0, 0.2, 0.86)), (1.75, 1.15, 0.2), 3, 0.08, 3, rock1, noise_freq=0.9)
    for f in set(f for v in slab for f in v.link_faces):
        for l in f.loops:
            co = l.vert.co
            c = mix(rock1, rock0, 0.5 + 0.5 * noise.noise(co * 2.2))
            # okre el izleri ve cizgiler ustte
            if co.z > 0.95:
                hand = 0.5 + 0.5 * math.sin(co.x * 9.0) * math.sin(co.y * 9.0)
                c = mix(c, ochre, smoothstep(0.78, 0.9, hand) * 0.85)
            l[b.cl] = with_alpha(c, 0.0)
    # fil disi kemer (iki dev dis ust uste)
    for sx in (-1, 1):
        pts = [Vector((sx * 1.9, -0.4, 0.0)), Vector((sx * 2.0, -0.45, 1.4)), Vector((sx * 1.7, -0.5, 2.8)),
               Vector((sx * 1.0, -0.55, 3.75)), Vector((sx * 0.1, -0.6, 4.05))]
        curve_part(b, pts, [0.2, 0.18, 0.15, 0.11, 0.06],
                   lambda co, nn: with_alpha(mix(ivory2, ivory, clamp01(co.z / 3.0)), 0.0), sides=12)
        # kemer dibinde destek taslari
        _stone(b, (sx * 1.9, -0.4, 0.25), (0.45, 0.45, 0.4), 30 + sx, rock0, rock1)
        # deri bantlar
        for z in (1.2, 2.6):
            p = pts[1].lerp(pts[2], (z - 1.4) / 1.4) if z > 1.4 else pts[0].lerp(pts[1], z / 1.4)
            b.blob(p, (0.24, 0.24, 0.07), 1, 0.0, 0, hide)
    # tepedeki asili kafatasi (mamut kafatasi, stilize)
    sk = Vector((0, -0.6, 3.55))
    b.blob(sk, (0.42, 0.34, 0.32), 2, 0.06, 5, ivory)
    for sx in (-1, 1):
        b.blob(sk + Vector((sx * 0.17, 0.27, 0.05)), (0.09, 0.06, 0.08), 1, 0.0, 0, hexc('2A2018'))   # goz oyuklari
        curve_part(b, [sk + Vector((sx * 0.15, 0.2, -0.2)), sk + Vector((sx * 0.35, 0.55, -0.55)), sk + Vector((sx * 0.5, 0.8, -0.35)),
                       sk + Vector((sx * 0.42, 0.95, 0.0))], [0.07, 0.06, 0.045, 0.02],
                   lambda co, nn: with_alpha(ivory2, 0.0), sides=8)
    b.blob(sk + Vector((0, 0.32, -0.15)), (0.1, 0.1, 0.18), 1, 0.0, 0, hexc('2A2018'))
    # yan totemler: kazik + boynuz/kafatasi + tuy puskulu
    for i, (x, y) in enumerate(((-3.2, 1.6), (3.1, 1.8), (-2.8, -2.2), (2.9, -2.0))):
        h = 2.8 + (i % 2) * 0.5
        r = random.Random(i)
        pole = [Vector((x, y, -0.2)), Vector((x + 0.05, y, h * 0.5)), Vector((x + r.uniform(-0.1, 0.1), y, h))]
        curve_part(b, pole, [0.13, 0.11, 0.09], lambda co, nn: with_alpha(mix(wood, wood2, 0.5 + 0.5 * noise.noise(co * 6.0)), 0.0), sides=8)
        # okre halkalar
        for z in (0.9, 1.5):
            b.blob(Vector((x + 0.02, y, z)), (0.14, 0.14, 0.06), 1, 0.0, 0, ochre)
        top = pole[-1]
        b.blob(top + Vector((0, 0, 0.12)), (0.2, 0.25, 0.17), 2, 0.05, 7 + i, ivory)          # kucuk kafatasi
        for sx in (-1, 1):
            horn_part(b, top + Vector((sx * 0.12, 0.05, 0.2)), top + Vector((sx * 0.45, -0.05, 0.55)), 0.05, ivory2, ivory,
                      bend=(sx * 0.05, 0, 0.1), sides=8)
        tuft_part(b, top + Vector((0, 0, -0.25)), (0, 0.2, -1), 0.6, 0.04, hexc('C05A2E'), hexc('E8B24A'), n=5, spread=0.25, seed=i)
    # sunak ustu adaklar: kucuk kemikler ve cakmaktasi
    for k in range(6):
        r = random.Random(50 + k)
        p = Vector((r.uniform(-1.2, 1.2), r.uniform(-0.4, 0.8), 1.07))
        a = r.uniform(0, math.pi)
        d = Vector((math.cos(a), math.sin(a), 0)) * r.uniform(0.18, 0.3)
        curve_part(b, [p - d, p + d], [0.035, 0.035], lambda co, nn: with_alpha(ivory, 0.0), sides=6)
        b.blob(p - d, (0.05, 0.05, 0.04), 1, 0.0, 0, ivory)
        b.blob(p + d, (0.05, 0.05, 0.04), 1, 0.0, 0, ivory)
    for k in range(3):
        b.blob(Vector((-0.3 + k * 0.35, 0.0, 1.1)), (0.09, 0.07, 0.05), 1, 0.15, 60 + k, hexc('5F6B78'))
    # ates kasesi (isik kaynagi): tas kase + parlayan korlar
    bowl = Vector((0, 1.7, 0.0))
    b.lathe(bowl, [(0.0, 0.62), (0.45, 0.62), (0.6, 0.5), (0.62, 0.3), (0.5, 0.05), (0.0, 0.0)], 14, rock0)
    for k in range(9):
        r = random.Random(70 + k)
        b.blob(bowl + Vector((r.uniform(-0.3, 0.3), r.uniform(-0.3, 0.3), 0.66)), (0.12, 0.12, 0.08), 1, 0.2, k,
               hexc('FF9A3A'), mat=2)
    ob = b.obj("TradeAltar", 180.0, MAT_NAMES)

    # yer halkasi (ayri obje: Unity'de nabiz gibi atar). Okre boyali yassi taslar + parlayan cizgi.
    g = B()
    R = 6.2
    n = 28
    for k in range(n):
        a = k / n * math.tau
        p = Vector((math.cos(a) * R, math.sin(a) * R, 0.05))
        _stone(g, p, (0.38, 0.32, 0.16), 100 + k, rock0, rock1)
        if k % 2 == 0:
            g.blob(p + Vector((0, 0, 0.12)), (0.16, 0.16, 0.03), 1, 0.0, 0, ochre)
    ring = []
    for k in range(64):
        a = k / 64 * math.tau
        ring.append(Vector((math.cos(a) * (R - 0.55), math.sin(a) * (R - 0.55), 0.06)))
    ring.append(ring[0])
    g.tube(ring, [0.05] * len(ring), 5, hexc('FFC060'), mat=2, cap_end=False)
    rg = g.obj("Ring", 180.0, MAT_NAMES)
    export_fbx([ob, rg], "TradeAltar", PROP_DIR)
    tris = sum(len(p.vertices) - 2 for p in ob.data.polygons) + sum(len(p.vertices) - 2 for p in rg.data.polygons)
    return "TradeAltar tris=%d" % tris


def meat_bundle():
    """Kasaplik paketi: deriye sarili et, iple bagli, ucundan kemik cikiyor. ~100 kg olcegi (Unity'de buyutulur)."""
    hide, hide2, rope = hexc('A87A50'), hexc('7A5434'), hexc('D7C08E')
    meat, fat, bone = hexc('B8423A'), hexc('F0D6B8'), hexc('EFE3C6')
    b = B()
    c = Vector((0, 0, 0.32))
    vs = b.blob(c, (0.42, 0.55, 0.3), 3, 0.12, 2, hide, noise_freq=1.1)
    for f in set(f for v in vs for f in v.link_faces):
        for l in f.loops:
            co = l.vert.co
            k = 0.5 + 0.5 * noise.noise(co * 5.0)
            col = mix(hide, hide2, k * 0.7)
            # kurk lekeleri
            col = mix(col, hexc('5E3F2A'), smoothstep(0.7, 0.85, k) * 0.6)
            l[b.cl] = with_alpha(col, 0.0)
    # acik ucta et ve yag (one bakan kesit)
    b.blob(c + Vector((0, 0.5, 0.02)), (0.3, 0.1, 0.22), 2, 0.1, 4, meat)
    b.blob(c + Vector((0.12, 0.55, 0.1)), (0.1, 0.05, 0.07), 1, 0.1, 5, fat)
    curve_part(b, [c + Vector((-0.05, 0.45, 0.0)), c + Vector((-0.08, 0.85, 0.05))], [0.05, 0.045],
               lambda co, nn: with_alpha(bone, 0.0), sides=8)
    b.blob(c + Vector((-0.08, 0.88, 0.05)), (0.08, 0.07, 0.09), 1, 0.0, 0, bone)
    # ip sargilari
    for y in (-0.3, 0.0, 0.28):
        w = math.sqrt(max(0.0, 1 - (y / 0.58) ** 2))
        pts = []
        for k in range(25):
            a = k / 24 * math.tau
            pts.append(c + Vector((math.cos(a) * 0.44 * w, y, math.sin(a) * 0.32 * w)))
        b.tube(pts, [0.022] * len(pts), 5, rope, cap_end=False)
    # tasima kulpu (ip halka ustte)
    arc = [c + Vector((0, -0.15 + t * 0.3, 0.3 + math.sin(t * math.pi) * 0.18)) for t in [i / 8 for i in range(9)]]
    b.tube(arc, [0.025] * len(arc), 6, rope)
    ob = b.obj("MeatBundle", 180.0, ('PRIMAL_Actor',))
    bake_ao(ob, 0.5, 0.15)
    export_fbx([ob], "MeatBundle", PROP_DIR)
    return "MeatBundle tris=%d" % sum(len(p.vertices) - 2 for p in ob.data.polygons)
