# Primal - Av Tapinagi (takas sunagi v3).
# Megalitik: yontulmus koseli taslardan basamakli kaide, iki dikili tas + lento (trilithon), ust kemerde mamut kafatasi,
# post serili kurban tasi, iki ates canagi, boynuzlu cevre taslari, boyali deri sancaklar, yer halkasi.
# Once primal_core, primal_assets, primal_creature, primal_kit exec edilmeli.

PROP_DIR = MODEL_DIR + "/Actors"


def facet_rock(b, center, size, seed, col0, col1, moss=0.0, planes=16, subdiv=3, chip=0.035, rot=0.0,
               paint=None, mat=0):
    """Yontulmus/kirik tas: kureyi rastgele duzlemlerle kesip koseli yuzeyler uretir.
    Her yuz (kesik duzlemi) kendi tonunu alir, ust yuzlerde yosun, kenarlarda hafif koyulasma."""
    import bmesh as _bm
    r = random.Random(seed)
    pl = []
    for i in range(planes):
        n = Vector((r.gauss(0, 1), r.gauss(0, 1), r.gauss(0, 1) * 0.8)).normalized()
        pl.append((n, r.uniform(0.74, 0.95), r.uniform(-1, 1)))
    # ust ve alt duzlemi her zaman ekle (oturur, yassi ust)
    pl.append((Vector((0, 0, 1)), r.uniform(0.8, 0.92), r.uniform(-1, 1)))
    pl.append((Vector((0, 0, -1)), 0.7, 0.0))
    tmp = _bm.new()
    _bm.ops.create_icosphere(tmp, subdivisions=subdiv, radius=1.0)
    c = Vector(center)
    cr, sr = math.cos(rot), math.sin(rot)
    vmap = {}
    vplane = {}
    for v in tmp.verts:
        d = v.co.normalized()
        t, best = 1.0, -1
        for i, (n, off, _) in enumerate(pl):
            dn = d.dot(n)
            if dn > 1e-4 and off / dn < t:
                t, best = off / dn, i
        p = d * t
        p += Vector((noise.noise(p * 3.1 + Vector((seed, 0, 0))), noise.noise(p * 3.1 + Vector((0, seed, 0))),
                     noise.noise(p * 3.1 + Vector((0, 0, seed))))) * chip
        p = Vector((p.x * size[0], p.y * size[1], p.z * size[2]))
        p = Vector((p.x * cr - p.y * sr, p.x * sr + p.y * cr, p.z))
        vmap[v] = b.v(c + p)
        vplane[v] = best
    for f in tmp.faces:
        ids = [vplane[v] for v in f.verts]
        pid = max(set(ids), key=ids.count)
        tone = pl[pid][2] if pid >= 0 else 0.0
        fc = sum((vmap[v].co for v in f.verts), Vector()) / len(f.verts)

        def col(co, nn, tone=tone, fc=fc):
            k = noise.noise(co * 2.7 + Vector((seed * 0.3, 0, 0)))
            cc = mix(col0, col1, clamp01(0.5 + 0.35 * tone + 0.25 * k))
            # koyu catlak lekeleri ve acik toz
            cc = mix(cc, mul(col0, 0.7), smoothstep(0.35, 0.55, noise.noise(co * 7.0)) * 0.35)
            if moss > 0:
                m = smoothstep(0.45, 0.85, nn.z) * smoothstep(-0.2, 0.35, noise.noise(co * 1.8 + Vector((7, seed, 1))))
                cc = mix(cc, P['moss'], m * moss)
            if paint:
                cc = paint(co, nn, cc)
            return with_alpha(cc, 0.0)
        b.face([vmap[v] for v in f.verts], col, mat)
    tmp.free()
    return list(vmap.values())


def zr(vs):
    zs = [v.co.z for v in vs]
    return min(zs), max(zs)


def seat(vs, bottom):
    """Tasi tabani 'bottom' yuksekligine oturt; (alt, ust) doner."""
    lo, hi = zr(vs)
    for v in vs:
        v.co.z += bottom - lo
    return bottom, bottom + (hi - lo)


def _flat_alpha(b):
    """Tum kose renklerinde alfa = 0: M_Solid ruzgar maskesi (sunak suslemeleri sallanmasin)."""
    for f in b.bm.faces:
        for l in f.loops:
            c = l[b.cl]
            l[b.cl] = (c[0], c[1], c[2], 0.0)


def _paved_disc(top, R, z, seeds, colfn, rings=48):
    prev = None
    for i in range(rings + 1):
        rad = R * i / rings
        seg = max(6, int(rad * 40))
        cur = []
        for k in range(seg):
            a = k / seg * math.tau
            p = Vector((math.cos(a) * rad, math.sin(a) * rad, z + noise.noise(Vector((math.cos(a) * rad, math.sin(a) * rad, 0)) * 1.3) * 0.01))
            cur.append(top.v(p))
        if prev is not None:
            na, nb_ = len(prev), len(cur)
            ia = ib = 0
            while ia < na or ib < nb_:
                if ia < na and (ib >= nb_ or ia / na <= ib / nb_):
                    top.face((prev[ia % na], prev[(ia + 1) % na], cur[ib % nb_]), colfn)
                    ia += 1
                else:
                    top.face((prev[ia % na], cur[(ib + 1) % nb_], cur[ib % nb_]), colfn)
                    ib += 1
        prev = cur


def _plank(b, a, z0, z1, r, col):
    curve_part(b, [Vector(a) + Vector((0, 0, z0)), Vector(a) + Vector((0, 0, z1))], [r, r * 0.9], col, sides=7)


def shrine_altar():
    stone0, stone1 = hexc('857E74'), hexc('B4AB9C')
    dark0, dark1 = hexc('5E5A55'), hexc('8A847A')
    ochre, ochre2, chalk = hexc('B5462B'), hexc('D27A3A'), hexc('EDE6D6')
    ivory, ivory2 = hexc('F0E4C8'), hexc('C9B48C')
    wood, wood2 = hexc('5E3E28'), hexc('8A6040')
    hide, hide2 = hexc('C49A66'), hexc('8E6440')
    fur0, fur1 = hexc('C99A5B'), hexc('7E5630')
    ember = hexc('FF9A3A')

    S = B()       # taslar (koseli golgeleme)
    O = B()       # kemik, ahsap, deri, post (yumusak)

    # ---- 1) kaide: dis duvar bloklari (iki sira) + kaldirim tasi ust yuzey + on basamaklar
    R0 = 4.3
    for course, (zc, h, n, rr) in enumerate(((0.0, 0.42, 26, R0), (0.42, 0.26, 24, R0 - 0.25))):
        for k in range(n):
            a = (k + course * 0.5) / n * math.tau
            if course == 1 and abs(math.atan2(math.sin(a - math.pi / 2), math.cos(a - math.pi / 2))) < 0.42:
                continue                     # onde basamak boslugu
            p = (math.cos(a) * rr, math.sin(a) * rr, zc)
            w = rr * math.tau / n * 0.62
            vs = facet_rock(S, p, (0.44, w, h), 200 + course * 50 + k, stone0, stone1, moss=0.35, rot=a, chip=0.02)
            seat(vs, -0.45 if course == 0 else 0.17)
    # kaldirim: voronoi hucreli duz tas yuzey (derz cizgileri koyu)
    top = B()
    seeds = []
    rs = random.Random(5)
    for i in range(120):
        rad = (R0 - 0.35) * math.sqrt(rs.random())
        ang = rs.random() * math.tau
        seeds.append(Vector((math.cos(ang) * rad, math.sin(ang) * rad, 0)))

    def pave(co, nn):
        d = sorted(((co.xy - s.xy).length, i) for i, s in enumerate(seeds))[:2]
        edge = d[1][0] - d[0][0]
        rr2 = random.Random(d[0][1])
        cc = mix(stone0, stone1, rr2.uniform(0.2, 0.9))
        cc = mix(cc, mul(stone0, 0.45), smoothstep(0.09, 0.02, edge))
        cc = mix(cc, P['moss_dark'], smoothstep(0.05, 0.0, edge) * smoothstep(0.0, 0.5, noise.noise(co * 1.5)) * 0.8)
        return with_alpha(cc, 0.0)
    rings = 56
    prev = None
    for i in range(rings + 1):
        rad = (R0 - 0.2) * i / rings
        seg = max(6, int(rad * 56))
        cur = []
        for k in range(seg):
            a = k / seg * math.tau
            p = Vector((math.cos(a) * rad, math.sin(a) * rad, 0.56 + noise.noise(Vector((math.cos(a) * rad, math.sin(a) * rad, 0)) * 1.3) * 0.012))
            cur.append(top.v(p))
        if prev is not None:
            # iki halkayi uclarla bagla
            na, nb_ = len(prev), len(cur)
            ia = ib = 0
            while ia < na or ib < nb_:
                if ia < na and (ib >= nb_ or ia / na <= ib / nb_):
                    top.face((prev[ia % na], prev[(ia + 1) % na], cur[ib % nb_]), pave)
                    ia += 1
                else:
                    top.face((prev[ia % na], cur[(ib + 1) % nb_], cur[ib % nb_]), pave)
                    ib += 1
        prev = cur
    # basamaklar (onde, +Y)
    for k in range(3):
        y = R0 + 0.35 - k * 0.42
        vs = facet_rock(S, (0, y, 0.09 + k * 0.17), (1.45 - k * 0.12, 0.32, 0.13 + k * 0.06), 300 + k, stone0, stone1, moss=0.2, chip=0.015)
        seat(vs, -0.25)
        lo, hi = zr(vs)
        for v in vs:      # basamak ust yuzu: 0.19 / 0.37 / 0.55
            if v.co.z > lo + (hi - lo) * 0.5:
                v.co.z += (0.19 + k * 0.18) - hi

    # ---- 2) trilithon: iki dikili tas + lento; okre spiral ve el izleri
    def carve(co, nn, cc):
        # yan yuzlerde okre spiraller, el izleri, beyaz nokta dizileri
        ang = math.atan2(co.z - 2.0, co.x)
        rr = math.hypot(co.x - math.copysign(1.65, co.x), co.z - 1.9)
        sp = 0.5 + 0.5 * math.sin(rr * 26.0 - ang * 2.0)
        m = smoothstep(0.75, 0.92, sp) * smoothstep(0.45, 0.2, rr) * smoothstep(0.3, 0.7, abs(nn.y))
        cc = mix(cc, ochre, m * 0.85)
        dots = 0.5 + 0.5 * math.sin(co.z * 30.0) * math.sin(co.x * 30.0)
        cc = mix(cc, chalk, smoothstep(0.93, 0.98, dots) * smoothstep(0.3, 0.7, abs(nn.y)) * smoothstep(0.9, 1.3, co.z) * 0.7)
        return cc
    mtop = 99.0
    for sx in (-1, 1):
        vs = facet_rock(S, (sx * 1.65, -1.6, 2.0), (0.62, 0.48, 1.75), 400 + sx, dark0, dark1, moss=0.25, planes=20, subdiv=4,
                        rot=sx * 0.08, chip=0.03, paint=carve)
        lo, hi = seat(vs, 0.4)
        mtop = min(mtop, hi)
    def lintel_paint(co, nn, cc):
        # on yuzde cizgisel av sahnesi: okre hayvan bicimleri (soyut seritler)
        if nn.y > 0.4:
            band = smoothstep(0.82, 0.95, 0.5 + 0.5 * math.sin(co.x * 5.0 + math.sin(co.z * 9.0) * 1.2))
            cc = mix(cc, ochre, band * smoothstep(3.6, 3.75, co.z) * smoothstep(4.3, 4.15, co.z) * 0.8)
            cc = mix(cc, chalk, smoothstep(0.96, 0.99, 0.5 + 0.5 * math.sin(co.x * 23.0)) * 0.5 * smoothstep(3.55, 3.6, co.z) * smoothstep(3.7, 3.65, co.z))
        return cc
    vs = facet_rock(S, (0, -1.6, 3.95), (2.65, 0.6, 0.48), 410, dark0, dark1, moss=0.5, planes=18, subdiv=4, chip=0.03,
                    paint=lintel_paint)
    llo, lhi = seat(vs, mtop - 0.1)
    lz = (llo + lhi) * 0.5
    lfront = max(v.co.y for v in vs if abs(v.co.x) < 0.6 and abs(v.co.z - lz) < 0.2)

    # ---- 3) mamut kafatasi lentonun onunde, dev disler kemer gibi one-asagi kivrilir
    sk = Vector((0, lfront + 0.34, lz - 0.05))
    rope = hexc('B89A68')
    for rx in (-0.3, 0.3):
        ry = -1.6
        path = [sk + Vector((rx, -0.1, 0.5)), Vector((rx, lfront - 0.05, lhi + 0.03)), Vector((rx, ry, lhi + 0.05)),
                Vector((rx, ry - 0.62, lhi + 0.02)), Vector((rx, ry - 0.66, llo - 0.02)), Vector((rx, ry, llo - 0.05)),
                Vector((rx, lfront - 0.02, llo - 0.03)), sk + Vector((rx * 0.8, 0.05, -0.15))]
        curve_part(O, path, [0.035] * len(path), lambda co, nn: with_alpha(mix(rope, mul(rope, 0.7), 0.5 + 0.5 * math.sin(co.z * 60.0 + co.y * 60.0)), 0.0), sides=6)
    hole = hexc('5A4632')
    def bone_c(co, nn):
        # yipranmis kemik: catlaklar, kirli oyuklar, acik cikintilar
        k = noise.noise(co * 9.0)
        crack = smoothstep(0.42, 0.5, abs(noise.noise(co * 3.3 + Vector((4, 0, 0)))))
        c = mix(ivory, ivory2, clamp01(0.45 + k * 0.6))
        c = mix(c, hexc('7A6448'), (1.0 - crack) * 0.55)
        return with_alpha(c, 0.0)
    O.blob(sk + Vector((0, -0.08, 0.24)), (0.44, 0.36, 0.58), 3, 0.07, 11, bone_c)        # yuksek kubbe
    O.blob(sk + Vector((0, 0.18, 0.0)), (0.39, 0.24, 0.48), 3, 0.06, 12, bone_c)          # yassi alin
    O.blob(sk + Vector((0, 0.39, 0.06)), (0.22, 0.05, 0.08), 2, 0.05, 0, hole)            # burun boslugu (yatay yarik)
    O.blob(sk + Vector((0, 0.36, 0.36)), (0.25, 0.08, 0.07), 2, 0.05, 21, bone_c)        # burun ustu sirt
    for sx in (-1, 1):
        O.blob(sk + Vector((sx * 0.21, 0.27, -0.52)), (0.18, 0.19, 0.44), 3, 0.05, 13 + sx, bone_c)  # dis kini
        O.blob(sk + Vector((sx * 0.43, 0.02, 0.0)), (0.035, 0.09, 0.08), 2, 0.0, 0, hole)          # goz cukuru (yanda)
        O.blob(sk + Vector((sx * 0.35, -0.05, -0.25)), (0.12, 0.22, 0.1), 2, 0.05, 15 + sx, bone_c)  # elmacik
        pts = [sk + Vector((sx * 0.2, 0.36, -0.82)), sk + Vector((sx * 0.35, 0.75, -1.5)), sk + Vector((sx * 0.85, 1.35, -1.75)),
               sk + Vector((sx * 1.3, 1.85, -1.35)), sk + Vector((sx * 1.25, 2.05, -0.75))]
        curve_part(O, pts, [0.15, 0.14, 0.11, 0.07, 0.02],
                   lambda co, nn: with_alpha(mix(ivory2, ivory, clamp01((co.y + 0.5) / 2.0)), 0.0), sides=14)
        p = pts[1].lerp(pts[2], 0.5)
        O.blob(p, (0.17, 0.17, 0.07), 2, 0.0, 0, hide2)
    # kafatasindan sarkan tuy/kemik puskulleri
    for k, sx in enumerate((-0.6, 0.0, 0.6)):
        root = sk + Vector((sx, 0.15, -0.5))
        tuft_part(O, root, (0, 0.15, -1), 0.55, 0.035, hexc('C05A2E'), hexc('E8B24A'), n=4, spread=0.2, seed=20 + k)

    # ---- 4) kurban tasi + serili Smilodon postu + adaklar
    ttop = 99.0
    for sx in (-1, 1):
        vs = facet_rock(S, (sx * 0.85, -0.2, 0.85), (0.3, 0.45, 0.32), 500 + sx, stone0, stone1, chip=0.02)
        ttop = min(ttop, seat(vs, 0.5)[1])
    vs = facet_rock(S, (0, -0.2, 1.22), (1.35, 0.75, 0.16), 510, stone0, stone1, moss=0.15, planes=12, chip=0.015)
    slab_top = seat(vs, ttop - 0.05)[1]
    pz = slab_top - 1.37      # post/adak yukseklik duzeltmesi
    # post: tasin ustune serili, kenarlardan sarkan izgara (deri altta, kurk ustte)
    nx, ny = 22, 14
    grid = []
    for j in range(ny + 1):
        row = []
        for i in range(nx + 1):
            u, v = i / nx - 0.5, j / ny - 0.5
            x, y = u * 2.6, v * 1.7 - 0.2
            z = 1.39 + pz
            ox = max(0.0, abs(x) - 1.15)
            oy = max(0.0, abs(y + 0.2) - 0.68)
            z -= (ox + oy) * 1.6 + noise.noise(Vector((x * 2, y * 2, 0))) * 0.015
            x = math.copysign(min(abs(x), 1.2 + ox * 0.15), x)
            row.append(O.v(Vector((x, y, z))))
        grid.append(row)

    def pelt(co, nn):
        k = spots(co, 7.0, 0.32, 3.0)
        cc = mix(fur0, fur1, smoothstep(0.0, 0.8, noise.noise(co * 4.0)) * 0.4)
        cc = mix(cc, hexc('5A3A22'), k * 0.65)
        edge = max(abs(co.x) / 1.25, abs(co.y + 0.2) / 0.85)
        cc = mix(cc, hexc('E8D6B0'), smoothstep(0.86, 1.0, edge) * 0.5)
        return with_alpha(cc, 0.0)
    for j in range(ny):
        for i in range(nx):
            O.face((grid[j][i], grid[j][i + 1], grid[j + 1][i + 1], grid[j + 1][i]), pelt)
    # adaklar: et parcasi, kemikler, cakmaktaslari, ochre kase
    for k in range(5):
        rr = random.Random(60 + k)
        p = Vector((rr.uniform(-0.9, 0.9), rr.uniform(-0.55, 0.2), 1.45 + pz))
        a = rr.uniform(0, math.pi)
        d = Vector((math.cos(a), math.sin(a), 0)) * rr.uniform(0.14, 0.24)
        curve_part(O, [p - d, p + d], [0.03, 0.03], lambda co, nn: with_alpha(ivory, 0.0), sides=6)
        O.blob(p - d, (0.045, 0.045, 0.04), 1, 0.0, 0, ivory)
        O.blob(p + d, (0.045, 0.045, 0.04), 1, 0.0, 0, ivory)
    O.blob(Vector((0.25, 0.05, 1.5 + pz)), (0.26, 0.18, 0.11), 2, 0.15, 61, hexc('A8403A'))      # et
    O.blob(Vector((0.25, 0.05, 1.58 + pz)), (0.22, 0.14, 0.04), 2, 0.1, 62, hexc('F0D6B8'))     # yag
    O.lathe(Vector((-0.55, 0.1, 1.4 + pz)), [(0.0, 0.14), (0.14, 0.14), (0.17, 0.08), (0.12, 0.0), (0.0, 0.0)], 12, stone1)
    O.blob(Vector((-0.55, 0.1, 1.53 + pz)), (0.12, 0.12, 0.02), 1, 0.0, 0, ochre)

    # ---- 5) iki ates canagi: tas kase, uclu ahsap ayak, korlar (parlak malzeme)
    for sx in (-1, 1):
        base = Vector((sx * 2.7, 0.9, 0.56))
        for k in range(3):
            a = k / 3 * math.tau + 0.4
            foot = base + Vector((math.cos(a) * 0.55, math.sin(a) * 0.55, 0.0))
            curve_part(O, [foot, base + Vector((math.cos(a) * 0.18, math.sin(a) * 0.18, 0.95)), base + Vector((math.cos(a) * 0.3, math.sin(a) * 0.3, 1.35))],
                       [0.05, 0.045, 0.04], lambda co, nn: with_alpha(mix(wood, wood2, 0.5 + 0.5 * noise.noise(co * 8.0)), 0.0), sides=7)
        bowl = base + Vector((0, 0, 0.95))
        O.lathe(bowl, [(0.0, 0.2), (0.42, 0.22), (0.5, 0.38), (0.58, 0.36), (0.56, 0.15), (0.4, 0.02), (0.0, 0.0)], 18,
                lambda co, nn: with_alpha(mix(dark0, dark1, 0.5 + 0.5 * noise.noise(co * 5.0)), 0.0))
        for k in range(10):
            rr = random.Random(700 + k + sx * 20)
            O.blob(bowl + Vector((rr.uniform(-0.28, 0.28), rr.uniform(-0.28, 0.28), 0.28)), (0.11, 0.11, 0.07), 1, 0.25, k,
                   ember, mat=2)
        # alev dilleri
        for k in range(6):
            rr = random.Random(760 + k + sx * 20)
            a2 = rr.random() * math.tau
            p0 = bowl + Vector((math.cos(a2) * rr.uniform(0, 0.22), math.sin(a2) * rr.uniform(0, 0.22), 0.3))
            h = rr.uniform(0.4, 0.75)
            tip = p0 + Vector((rr.uniform(-0.08, 0.08), rr.uniform(-0.08, 0.08), h))
            O.tube([p0, p0.lerp(tip, 0.45) + Vector((0.03, 0, 0)), tip], [0.11, 0.08, 0.008], 8,
                   lambda co, nn, p0=p0, h=h: with_alpha(mix(hexc('FF7A1E'), hexc('FFE27A'), clamp01((co.z - p0.z) / h)), 0.0), mat=2)
        # baglama ipi
        O.blob(base + Vector((0, 0, 0.92)), (0.22, 0.22, 0.05), 1, 0.0, 0, hexc('D7C08E'))

    # ---- 6) cevre dikili taslari, ustlerinde boynuz/geyik catal; arada boyali deri sancaklar
    n_st = 8
    for k in range(n_st):
        a = (k + 0.5) / n_st * math.tau
        if abs(math.atan2(math.sin(a - math.pi / 2), math.cos(a - math.pi / 2))) < 0.5:
            continue
        rad = 5.55
        h = 0.75 + (k % 3) * 0.22
        p = Vector((math.cos(a) * rad, math.sin(a) * rad, h * 0.92))
        vs = facet_rock(S, p, (0.36, 0.3, h), 800 + k, dark0, dark1, moss=0.4, planes=14, rot=a, chip=0.025)
        _, stop = seat(vs, -0.35)
        topp = Vector((p.x, p.y, stop - 0.03))
        if k % 2 == 0:
            # kucuk kafatasi + kivrik boynuzlar
            O.blob(topp + Vector((0, 0, 0.12)), (0.17, 0.2, 0.14), 2, 0.04, 30 + k, ivory)
            for sx in (-1, 1):
                horn_part(O, topp + Vector((sx * 0.1, 0.0, 0.2)), topp + Vector((sx * 0.42, -0.1, 0.55)), 0.05, ivory2, ivory,
                          bend=(sx * 0.08, 0, 0.12), sides=8)
        else:
            # cakil kulesi
            zb = topp.z
            for j in range(3):
                vs = facet_rock(S, topp + Vector((0, 0, 0.1 + j * 0.15)), (0.16 - j * 0.03, 0.14 - j * 0.03, 0.08), 900 + k * 3 + j,
                                stone0, stone1, chip=0.01, planes=10, subdiv=2)
                zb = seat(vs, zb - 0.02)[1]
    for sx in (-1, 1):
        fx, fy = sx * 3.4, -2.6
        pole_c = lambda co, nn: with_alpha(mix(wood, wood2, 0.5 + 0.5 * noise.noise(co * 6.0)), 0.0)
        for dx in (-0.65, 0.65):
            curve_part(O, [Vector((fx + dx, fy, -0.1)), Vector((fx + dx * 1.02, fy, 1.6)), Vector((fx + dx * 0.95, fy, 3.0))],
                       [0.075, 0.065, 0.055], pole_c, sides=7)
        curve_part(O, [Vector((fx - 0.8, fy, 2.75)), Vector((fx + 0.8, fy, 2.8))], [0.05, 0.05], pole_c, sides=7)
        # gerili deri: hafif bombeli, kenarda bag dugumleri; ustune okre mamut silueti
        hw, z0, z1 = 0.62, 1.0, 2.74
        for (kx, kz) in ((-0.64, 2.72), (0.64, 2.72), (-0.64, 1.02), (0.64, 1.02), (-0.32, 2.76), (0.0, 2.77), (0.32, 2.76)):
            O.blob(Vector((fx + kx, fy, kz)), (0.06, 0.06, 0.06), 1, 0.1, int(kx * 10 + kz * 7) % 50, with_alpha(hexc('B89A68'), 0.0))
        cols = 10
        rws = 12
        gv = []
        for j in range(rws + 1):
            row = []
            for i in range(cols + 1):
                u, v = i / cols, j / rws
                x = fx - hw + u * hw * 2
                z = z0 + v * (z1 - z0)
                bulge = math.sin(u * math.pi) * math.sin(v * math.pi) * 0.12
                row.append(O.v(Vector((x, fy + bulge, z))))
            gv.append(row)

        def banner(co, nn, fx=fx):
            u = (co.x - fx) / 0.62
            v = (co.z - 1.83) / 0.8
            cc = mix(hide, hide2, smoothstep(0.0, 0.8, noise.noise(co * 3.0)) * 0.5)
            # mamut: govde elips + bas + hortum + disler
            body = (u / 0.62) ** 2 + ((v + 0.05) / 0.38) ** 2
            head = ((u - 0.45) / 0.26) ** 2 + ((v - 0.22) / 0.3) ** 2
            trunk = abs(u - 0.62) < 0.07 and -0.45 < v < 0.1
            legs = any(abs(u - lx) < 0.08 for lx in (-0.4, -0.15, 0.15, 0.35)) and -0.7 < v < -0.25
            tusk = ((u - 0.78) ** 2 + (v + 0.05) ** 2) < 0.03 and v < 0.0
            if body < 1 or head < 1 or trunk or legs:
                cc = mix(cc, ochre, 0.9)
            if tusk:
                cc = mix(cc, chalk, 0.9)
            # kenar dikis noktalari
            if abs(u) > 0.9 or abs(v) > 0.93:
                cc = mix(cc, hexc('3A2818'), 0.5)
            return with_alpha(cc, 0.0)
        # arka yuz icin ayri koseler (cift tarafli deri)
        gb = [[O.v(v.co + Vector((0, -0.012, 0))) for v in row] for row in gv]
        for j in range(rws):
            for i in range(cols):
                O.face((gv[j][i], gv[j][i + 1], gv[j + 1][i + 1], gv[j + 1][i]), banner)
                O.face((gb[j][i], gb[j + 1][i], gb[j + 1][i + 1], gb[j][i + 1]), banner)
        for i in range(0, cols + 1, 2):
            tuft_part(O, Vector((fx - hw + i / cols * hw * 2, fy, z0 - 0.02)), (0, 0, -1), 0.28, 0.02, hide2, hexc('3A2818'),
                      n=2, spread=0.1, seed=40 + i + (sx > 0) * 30)
    # dagilmis cakil ve kemikler
    for k in range(26):
        rr = random.Random(1000 + k)
        a = math.pi * 1.5 + (rr.random() - 0.5) * math.pi * 1.4     # arkada ve yanlarda
        rad = rr.uniform(4.6, 7.2)
        facet_rock(S, (math.cos(a) * rad, math.sin(a) * rad, 0.03), (rr.uniform(0.1, 0.3), rr.uniform(0.1, 0.25), rr.uniform(0.06, 0.14)),
                   1100 + k, stone0, stone1, moss=0.5, planes=10, subdiv=2, rot=a)

    # ---- 7) ADAK ALANI: kaidenin onunde genis, bos, duz tas zemin. Les buraya birakilir.
    OY, RF = 10.0, 5.0
    fl = B()
    rs2 = random.Random(77)
    fseeds = []
    for i in range(150):
        rad = RF * math.sqrt(rs2.random())
        ang = rs2.random() * math.tau
        fseeds.append(Vector((math.cos(ang) * rad, math.sin(ang) * rad, 0)))

    def offer_pave(co, nn):
        q = co.xy.copy()
        d = sorted(((q - sd.xy).length, i) for i, sd in enumerate(fseeds))[:2]
        edge = d[1][0] - d[0][0]
        rr2 = random.Random(d[0][1] + 500)
        cc = mix(stone0, stone1, rr2.uniform(0.25, 0.95))
        cc = mix(cc, mul(stone0, 0.5), smoothstep(0.1, 0.02, edge))
        # okre adak isareti: dis halka, ic halka ve 8 isin
        r = q.length
        ring = smoothstep(0.1, 0.0, abs(r - 3.9)) + smoothstep(0.08, 0.0, abs(r - 1.3))
        ang = math.atan2(q.y, q.x)
        ray = smoothstep(0.9, 0.97, math.cos(ang * 8.0)) * smoothstep(1.45, 1.6, r) * smoothstep(3.75, 3.6, r)
        cc = mix(cc, ochre, clamp01(ring + ray) * 0.75)
        cc = mix(cc, ochre2, smoothstep(0.55, 0.0, r) * 0.6)
        return with_alpha(cc, 0.0)
    _paved_disc(fl, RF, 0.2, fseeds, offer_pave, rings=44)
    for v in fl.bm.verts:
        v.co.y += OY
    # kenar taslari (zemine gomulu temel)
    n_k = 34
    for k in range(n_k):
        a = (k + 0.5) / n_k * math.tau
        p = (math.cos(a) * (RF + 0.15), OY + math.sin(a) * (RF + 0.15), 0.0)
        vs = facet_rock(S, p, (0.3, RF * math.tau / n_k * 0.58, 0.32), 1300 + k, stone0, stone1, moss=0.3, rot=a, chip=0.02)
        lo, hi = seat(vs, -0.5)
        for v in vs:
            v.co.z += 0.27 - hi
    # dort kose mesalesi
    for k in range(4):
        a = math.radians(45 + 90 * k)
        base = Vector((math.cos(a) * (RF + 1.1), OY + math.sin(a) * (RF + 1.1), -0.2))
        curve_part(O, [base, base + Vector((0.03, 0, 1.4)), base + Vector((0, 0.02, 2.5))], [0.11, 0.095, 0.085],
                   lambda co, nn: with_alpha(mix(wood, wood2, 0.5 + 0.5 * noise.noise(co * 6.0)), 0.0), sides=8)
        top_c = base + Vector((0, 0, 2.5))
        O.blob(top_c + Vector((0, 0, 0.05)), (0.2, 0.2, 0.22), 2, 0.15, 90 + k, with_alpha(hide2, 0.0))
        for j in range(3):
            O.blob(top_c + Vector((0, 0, -0.18 + j * 0.13)), (0.215, 0.215, 0.03), 1, 0.0, 0, with_alpha(hexc('B89A68'), 0.0))
        for j in range(5):
            rr = random.Random(950 + k * 7 + j)
            p0 = top_c + Vector((rr.uniform(-0.08, 0.08), rr.uniform(-0.08, 0.08), 0.2))
            h = rr.uniform(0.35, 0.6)
            tip = p0 + Vector((rr.uniform(-0.05, 0.05), rr.uniform(-0.05, 0.05), h))
            O.tube([p0, p0.lerp(tip, 0.45) + Vector((0.02, 0, 0)), tip], [0.09, 0.06, 0.006], 8,
                   lambda co, nn, p0=p0, h=h: with_alpha(mix(hexc('FF7A1E'), hexc('FFE27A'), clamp01((co.z - p0.z) / h)), 0.0), mat=2)
    # kaide basamaklari ile adak zemini arasinda yassi gecis taslari
    for k in range(1):
        vs = facet_rock(S, (0.0, R0 + 0.62 + k * 0.0, 0.0), (1.1, 0.25, 0.1), 1400 + k, stone0, stone1, moss=0.2, chip=0.01)
        lo, hi = seat(vs, -0.15)

    # tum parcalari kaydir: adak alani merkezi = obje merkezi (Unity'de satis noktasi)
    for bb in (S, O, top, fl):
        for v in bb.bm.verts:
            v.co.y -= OY
        _flat_alpha(bb)

    st = S.obj("AltarStone", 34.0, MAT_NAMES)
    tp = top.obj("AltarFloor", 180.0, MAT_NAMES)
    import bmesh
    _bm = bmesh.new(); _bm.from_mesh(tp.data)
    for _f in _bm.faces:
        _f.normal_update()
        if _f.normal.z < 0: _f.normal_flip()
    _bm.to_mesh(tp.data); _bm.free(); tp.data.update()
    og = O.obj("AltarOrnament", 180.0, MAT_NAMES)
    ofl = fl.obj("OfferingFloor", 180.0, MAT_NAMES)
    _bm = bmesh.new(); _bm.from_mesh(ofl.data)
    for _f in _bm.faces:
        _f.normal_update()
        if _f.normal.z < 0: _f.normal_flip()
    _bm.to_mesh(ofl.data); _bm.free(); ofl.data.update()
    bake_ao(og, 0.6, 0.6, samples=32)
    # tas dokulari: primal_stonetex (yumusak asinmis tas, catlak agi yok); vertex renkleri (okre resimler, derzler) korunur
    if 'stone_bake' in globals():
        stone_bake(st, "AltarStone", kind='altar', size=4096, seed=3, vcol=1.0, ground_z=0.0, dirt_h=0.3)
        stone_bake(tp, "AltarFloor", kind='altar', size=2048, seed=5, vcol=1.0, ground_z=None, moss=0.0, streak=0.0, lichen=0.8)
        stone_bake(ofl, "OfferingFloor", kind='altar', size=2048, seed=7, vcol=1.0, ground_z=None, moss=0.0, streak=0.0, lichen=0.7)
    else:
        tex_bake_static(st, "AltarStone", cell=0.05, bump=1.0, size=4096, eval_size=2048, seed=3.0)
        tex_bake_static(tp, "AltarFloor", cell=0.045, bump=0.8, size=2048, eval_size=1024, seed=5.0, streak=0.0, dirt=0.0, lichen=0.6)
        tex_bake_static(ofl, "OfferingFloor", cell=0.05, bump=0.8, size=2048, eval_size=1024, seed=7.0, streak=0.0, dirt=0.0, lichen=0.5)

    # yer halkasi: kaidenin cevresinde parlayan okre cizgi (satis alani)
    g = B()
    R = RF + 0.75
    ring = []
    for k in range(96):
        a = k / 96 * math.tau
        ring.append(Vector((math.cos(a) * R, math.sin(a) * R, 0.06)))
    ring.append(ring[0])
    g.tube(ring, [0.055] * len(ring), 5, hexc('FFC060'), mat=2, cap_end=False)
    for k in range(16):
        a = k / 16 * math.tau
        p = Vector((math.cos(a) * R, math.sin(a) * R, 0.0))
        g.blob(p + Vector((0, 0, 0.05)), (0.2, 0.2, 0.05), 1, 0.0, 0, hexc('FFB050'), mat=2)
    rg = g.obj("Ring", 180.0, MAT_NAMES)
    export_fbx([st, tp, og, ofl, rg], "TradeAltar", PROP_DIR)
    tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in (st, tp, og, ofl, rg))
    # onizleme (Workbench, vertex rengi)
    import os
    os.makedirs(PREV_DIR, exist_ok=True)
    sc = bpy.context.scene
    pe = sc.render.engine
    sc.render.engine = 'BLENDER_WORKBENCH'
    sh = sc.display.shading
    sh.light = 'STUDIO'; sh.color_type = 'VERTEX'; sh.show_shadows = True
    sc.render.resolution_x, sc.render.resolution_y = 1280, 800
    cam = bpy.data.objects.get("_PrevCam")
    if cam is None:
        cam = bpy.data.objects.new("_PrevCam", bpy.data.cameras.new("_PrevCam"))
        work_collection().objects.link(cam)
    cam.data.lens = 35
    for nm, eye, look in (("_front", (9.0, 13.0, 6.0), (0, -5.0, 1.0)), ("_top", (0.5, 2.0, 26.0), (0, -4.0, 0.0)),
                          ("_close", (3.5, -4.5, 3.2), (0, -11.6, 3.3))):
        cam.location = Vector(eye)
        cam.rotation_euler = (Vector(look) - Vector(eye)).to_track_quat('-Z', 'Y').to_euler()
        sc.camera = cam
        sc.render.filepath = PREV_DIR + "/TradeAltar" + nm + ".png"
        bpy.ops.render.render(write_still=True)
    sc.render.engine = pe
    return "TradeAltar v3 tris=%d" % tris



def rocks_tex():
    """Ada kayalari: dokulu (tas detayi + normal haritasi) yeniden uretim."""
    out = []
    for j in (lambda: boulder(1), lambda: boulder(2), lambda: boulder(3), lambda: boulder(4),
              lambda: spire(1), lambda: spire(2), lambda: basalt(1), lambda: basalt(2), lambda: rock_arch(1)):
        clear_work()
        try:
            out.append(j())
        except Exception:
            import traceback
            out.append("HATA " + traceback.format_exc())
    return chr(10).join(out)
