# Primal - Tarih oncesi ada model kutuphanesi (Blender'da prosedurel)
# Once primal_core.py exec edilmis olmali.
# Her model: yumusak golgeli, vertex renkli (RGB palet, A ruzgar), FBX olarak Assets/_Game/Art/Models'a.
# Malzeme slotlari: PRIMAL_Solid (0), PRIMAL_Foliage (1, cift tarafli), PRIMAL_Glow (2, isik sacan)

MAT_NAMES = ('PRIMAL_Solid', 'PRIMAL_Foliage', 'PRIMAL_Glow')
UP = Vector((0, 0, 1))


def rnd(r, a, b):
    return a + r.random() * (b - a)


def get_mat(name):
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name)
    return m


class B:
    """bmesh + kose renkleri + malzeme indeksi."""

    def __init__(s):
        s.bm = bmesh.new()
        s.cl = s.bm.loops.layers.float_color.new("Col")

    def v(s, co):
        return s.bm.verts.new(co)

    def face(s, vs, col, mat=0):
        try:
            f = s.bm.faces.new(vs)
        except ValueError:
            return None
        f.material_index = mat
        f.normal_update()
        for l in f.loops:
            l[s.cl] = col(l.vert.co, f.normal) if callable(col) else col
        return f

    def tube(s, path, radii, sides, col, mat=0, cap_end=True, cap_start=False, twist=0.0, wobble=0.0, r=None):
        rings = []
        prev_t, b1 = None, None
        for i, p in enumerate(path):
            if i == 0:
                t = (path[1] - p).normalized()
            elif i == len(path) - 1:
                t = (p - path[i - 1]).normalized()
            else:
                t = (path[i + 1] - path[i - 1]).normalized()
            if b1 is None:
                ref = UP if abs(t.dot(UP)) < 0.9 else Vector((1, 0, 0))
                b1 = t.cross(ref).normalized()
            else:
                # paralel tasima: halka cercevesi donmesin (burulma/bogulma olmaz)
                b1 = (prev_t.rotation_difference(t) @ b1)
                b1 = (b1 - t * b1.dot(t)).normalized()
            prev_t = t
            b2 = t.cross(b1).normalized()
            ring = []
            for k in range(sides):
                a = k / sides * math.tau + twist
                rr = radii[i] * (1.0 + (rnd(r, -wobble, wobble) if r else 0.0))
                ring.append(s.v(p + (b1 * math.cos(a) + b2 * math.sin(a)) * rr))
            rings.append(ring)
        for i in range(len(rings) - 1):
            r0, r1 = rings[i], rings[i + 1]
            for k in range(sides):
                n = (k + 1) % sides
                s.face((r0[k], r0[n], r1[n], r1[k]), col, mat)
        if cap_end:
            c = s.v(path[-1] + (path[-1] - path[-2]).normalized() * radii[-1] * 0.3)
            ring = rings[-1]
            for k in range(sides):
                s.face((ring[k], ring[(k + 1) % sides], c), col, mat)
        if cap_start:
            c = s.v(path[0])
            ring = rings[0]
            for k in range(sides):
                s.face((ring[(k + 1) % sides], ring[k], c), col, mat)
        return rings

    def blob(s, center, scale, subdiv, noise_amt, seed, col, mat=0, noise_freq=1.6):
        ret = bmesh.ops.create_icosphere(s.bm, subdivisions=subdiv + 1, radius=1.0)  # Blender: 1 = 20 yuz
        verts = ret['verts']
        off = Vector((seed * 3.17, seed * 1.71, seed * 2.33))
        for v in verts:
            d = v.co.normalized()
            k = 1.0 + noise.fractal(d * noise_freq + off, 0.7, 2.0, 2) * noise_amt
            v.co = center + Vector((d.x * scale[0], d.y * scale[1], d.z * scale[2])) * k
        faces = set(f for v in verts for f in v.link_faces)
        for f in faces:
            f.material_index = mat
            f.normal_update()
            for l in f.loops:
                n = (l.vert.co - center)
                n = Vector((n.x / scale[0], n.y / scale[1], n.z / scale[2])).normalized()
                l[s.cl] = col(l.vert.co, n) if callable(col) else col
        return verts

    def lathe(s, center, profile, sides, col, mat=0, phase=0.0, radial=None):
        """profile: [(r, z), ...] ustten alta. r~0 ise kutup noktasi. radial(angle, i) -> carpan."""
        rings = []
        for i, (rad, z) in enumerate(profile):
            if rad < 1e-4:
                rings.append(s.v(center + Vector((0, 0, z))))
            else:
                ring = []
                for k in range(sides):
                    a = phase + k / sides * math.tau
                    m = radial(a, i) if radial else 1.0
                    ring.append(s.v(center + Vector((math.cos(a) * rad * m, math.sin(a) * rad * m, z))))
                rings.append(ring)
        for i in range(len(rings) - 1):
            A, Bv = rings[i], rings[i + 1]
            for k in range(sides):
                n = (k + 1) % sides
                if isinstance(A, list) and isinstance(Bv, list):
                    s.face((A[k], Bv[k], Bv[n], A[n]), col, mat)
                elif isinstance(Bv, list):      # ust kutup
                    s.face((A, Bv[k], Bv[n]), col, mat)
                elif isinstance(A, list):       # alt kutup
                    s.face((A[k], Bv, A[n]), col, mat)
        return rings

    def frond(s, base, yaw, pitch, length, width, droop, segs, c_base, c_tip, mat=1, wind0=0.25, leaflet=1.1, curl=0.0):
        """Egrelti yapragi: orta damar + iki yanda testere disli yaprakciklar."""
        d = Vector((math.cos(yaw) * math.cos(pitch), math.sin(yaw) * math.cos(pitch), math.sin(pitch)))
        side = Vector((-math.sin(yaw), math.cos(yaw), 0))
        pts = []
        for i in range(segs + 1):
            t = i / segs
            p = base + d * length * t - UP * droop * length * t * t
            if curl:
                p += side * curl * length * t * t
            pts.append(p)
        rv = [s.v(p) for p in pts]
        for i in range(segs):
            tm = (i + 0.5) / segs
            w = width * (math.sin(math.pi * min(1.0, tm * 1.08)) ** 0.6) * (1.0 - 0.3 * tm)
            if w < 0.012:
                continue
            T = pts[i + 1] - pts[i]
            seg = T.length
            Tn = T.normalized()
            upv = Tn.cross(side).normalized()
            if upv.z < 0:
                upv = -upv
            c = with_alpha(mix(c_base, c_tip, tm), wind0 + (1.0 - wind0) * tm)
            for sg in (1, -1):
                tip = pts[i] + Tn * seg * leaflet + side * sg * w + upv * w * 0.22
                mid = pts[i] + Tn * seg * 0.3 + side * sg * w * 0.55 + upv * w * 0.14
                vt, vm = s.v(tip), s.v(mid)
                if sg == 1:
                    s.face((rv[i], rv[i + 1], vt, vm), c, mat)
                else:
                    s.face((rv[i], vm, vt, rv[i + 1]), c, mat)

    def obj(s, name, smooth_angle=180.0, mats=None):
        me = bpy.data.meshes.new(name)
        for mn in (mats or MAT_NAMES):
            me.materials.append(get_mat(mn))
        s.bm.normal_update()
        s.bm.to_mesh(me)
        s.bm.free()
        ob = bpy.data.objects.new(name, me)
        work_collection().objects.link(ob)
        if "Col" in me.color_attributes:
            me.color_attributes.active_color = me.color_attributes["Col"]
        smooth(ob, smooth_angle)
        return ob


def finish(ob, name, subsurf=0, smooth_angle=180.0, lod_ratio=0.0, displace_amt=0.0, displace_scale=1.0, seed=0, tex=None):
    """Opsiyonel yumusatma, LOD ve FBX disari aktarim. tex: dict -> tex_bake_static (dokulu tas)."""
    if displace_amt:
        displace(ob, displace_scale, displace_amt, seed)
    if subsurf:
        subdivide(ob, subsurf)
    smooth(ob, smooth_angle)
    if tex is not None:
        if 'kind' in tex and 'stone_bake' in globals():
            stone_bake(ob, name, **tex)          # primal_stonetex: stilize dogal tas
        elif 'kind' not in tex and 'tex_bake_static' in globals():
            tex_bake_static(ob, name, **tex)
    objs = [ob]
    if lod_ratio > 0:
        ob.name = name + "_LOD0"
        lod = ob.copy()
        lod.data = ob.data.copy()
        work_collection().objects.link(lod)
        lod.name = name + "_LOD1"
        mod = lod.modifiers.new("Dec", 'DECIMATE')
        mod.ratio = lod_ratio
        apply_mods(lod)
        smooth(lod, smooth_angle)
        objs.append(lod)
    else:
        ob.name = name
    path = export_fbx(objs, name)
    tris = sum(len(p.vertices) - 2 for p in ob.data.polygons)
    return "%s tris=%d" % (name, tris)


# ======================================================================
# AGACLAR

def conifer(seed, tall=1.0):
    """Yumusak katmanli cam (tarih oncesi ladin). ~9 m."""
    r = random.Random(seed)
    b = B()
    H = rnd(r, 8.5, 11.0) * tall
    lean = Vector((rnd(r, -0.25, 0.25), rnd(r, -0.25, 0.25), 0))
    trunk_col = lambda co, n: with_alpha(mix(P['bark_dark'], P['bark_red'], co.z / H + 0.3), 0.0)
    tiers = r.randint(6, 8)
    z = rnd(r, 1.6, 2.2) * tall
    R = rnd(r, 2.5, 3.0) * (0.8 + 0.2 * tall)
    greens = (P['pine'], P['pine_dark'], P['pine_light'])
    for t in range(tiers):
        frac = t / max(1, tiers - 1)
        h = R * rnd(r, 0.85, 1.05)
        off = lean * ((z / H) ** 2)
        base_col = greens[r.randint(0, 2)]
        top_col = mix(base_col, P['grass_tip'], 0.28)
        under_col = mul(base_col, 0.62)
        zc = z
        sides = 10
        c = off + UP * zc
        tip = b.v(c + UP * h)
        ring1, rim, under = [], [], []
        ph = r.random() * math.tau
        for k in range(sides):
            a = ph + k / sides * math.tau
            dv = Vector((math.cos(a), math.sin(a), 0))
            sc = 1.0 + (0.13 if k % 2 == 0 else -0.05) + rnd(r, -0.05, 0.05)
            ring1.append(b.v(c + dv * R * 0.52 * sc + UP * h * 0.5))
            rim.append(b.v(c + dv * R * sc - UP * R * (0.14 if k % 2 == 0 else 0.06)))
            under.append(b.v(c + dv * R * 0.5 + UP * h * 0.1))
        uc = b.v(c + UP * h * 0.2)
        w0 = 0.15 + 0.5 * frac
        def col(co, n, zc=zc, h=h, top_col=top_col, base_col=base_col, under_col=under_col, w0=w0, c=c, R=R):
            if n.z < -0.2:
                return with_alpha(under_col, w0)
            t2 = max(0.0, min(1.0, (co.z - zc) / h))
            radial = (co - c).xy.length / R
            cc = mix(base_col, top_col, t2 * 0.6 + radial * 0.4)
            return with_alpha(cc, w0 + radial * 0.4)
        for k in range(sides):
            n_ = (k + 1) % sides
            b.face((tip, ring1[k], ring1[n_]), col, 0)
            b.face((ring1[k], rim[k], rim[n_], ring1[n_]), col, 0)
            b.face((rim[k], under[k], under[n_], rim[n_]), col, 0)
            b.face((under[k], uc, under[n_]), col, 0)
        z += h * rnd(r, 0.5, 0.58)
        R *= rnd(r, 0.76, 0.83)
        if z > H:
            break
    top_z = z
    path = [Vector((0, 0, -0.4)) + lean * ((t * top_z / H) ** 2) + UP * (top_z * t) for t in [i / 6 for i in range(7)]]
    b.tube(path, [0.42 * (1 - t * 0.85) + 0.04 for t in [i / 6 for i in range(7)]], 8, trunk_col, 0)
    ob = b.obj("Conifer")
    return finish(ob, "Conifer_%d" % seed, subsurf=1, smooth_angle=75, lod_ratio=0.3)


def araucaria(seed):
    """Dev araucaria (anomali/simge): 28-36 m, cipiplak govde, tepede semsiye tac."""
    r = random.Random(seed)
    b = B()
    H = rnd(r, 28, 36)
    bend = Vector((rnd(r, -1.5, 1.5), rnd(r, -1.5, 1.5), 0))
    pts = [bend * (t * t) + UP * (H * t) - UP * 0.6 for t in [i / 12 for i in range(13)]]
    rad = [1.1 * (1 - t) ** 0.9 * 0.85 + 0.18 for t in [i / 12 for i in range(13)]]
    rad[0] *= 1.5
    def bark(co, n):
        band = 0.5 + 0.5 * math.sin(co.z * 2.2 + noise.noise(co * 0.6) * 2.0)
        return with_alpha(mix(P['bark_grey'], P['bark_dark'], band * 0.55), 0.0)
    b.tube(pts, rad, 12, bark, 0)
    # kok payandalari
    for k in range(5):
        a = k / 5 * math.tau + rnd(r, -0.3, 0.3)
        d = Vector((math.cos(a), math.sin(a), 0))
        rp = [d * 0.4 + UP * 3.0, d * 1.4 + UP * 1.0, d * 2.6 - UP * 0.6]
        b.tube(rp, [0.45, 0.35, 0.15], 6, bark, 0, cap_end=True)
    # tac: kat kat yatay dallar, uclarinda yesil obekler
    whorls = 6
    top = pts[-1]
    for w in range(whorls):
        frac = w / (whorls - 1)
        zc = H * (0.66 + 0.32 * frac) - 0.6
        cen = bend * ((zc / H) ** 2) + UP * zc
        L = rnd(r, 7.0, 8.5) * (1.0 - frac * 0.65)
        nb = 6 if frac < 0.7 else 5
        ph = r.random() * math.tau
        for k in range(nb):
            a = ph + k / nb * math.tau
            d = Vector((math.cos(a), math.sin(a), 0))
            bp = [cen, cen + d * L * 0.4 + UP * 0.3, cen + d * L * 0.85 + UP * 0.9, cen + d * L + UP * 1.6]
            b.tube(bp, [0.22, 0.16, 0.1, 0.06], 6, bark, 0)
            # yaprak obegi dalin dis kismi boyunca
            gcol = P['pine'] if r.random() < 0.5 else P['pine_light']
            for j, tt in enumerate((0.55, 0.85)):
                cc = cen + d * L * tt + UP * (0.5 + 1.2 * tt)
                sz = (1.7 if j else 2.1) * (1.0 - frac * 0.35)
                def gc(co, n, gcol=gcol, cc=cc):
                    return with_alpha(mix(mul(gcol, 0.7), mix(gcol, P['grass_tip'], 0.3), n.z * 0.5 + 0.5), 0.6)
                b.blob(cc, (sz * 1.4, sz * 1.4, sz * 0.62), 1, 0.18, seed * 10 + w * 7 + k + j, gc, 0)
    # en tepe
    def gc2(co, n):
        return with_alpha(mix(mul(P['pine'], 0.7), mix(P['pine'], P['grass_tip'], 0.3), n.z * 0.5 + 0.5), 0.5)
    b.blob(top + UP * 0.8, (2.0, 2.0, 1.5), 2, 0.15, seed, gc2, 0)
    ob = b.obj("Araucaria")
    return finish(ob, "Araucaria_%d" % seed, smooth_angle=80, lod_ratio=0.3)


def broadleaf(seed):
    """Ginkgo/genis yaprakli: yumusak kumelenmis tac."""
    r = random.Random(seed)
    b = B()
    H = rnd(r, 4.2, 5.5)
    lean = Vector((rnd(r, -0.6, 0.6), rnd(r, -0.6, 0.6), 0))
    bark = lambda co, n: with_alpha(mix(P['bark_dark'], P['bark'], co.z / H), 0.0)
    trunk = [lean * (t * t) + UP * (H * t) - UP * 0.4 for t in [i / 5 for i in range(6)]]
    b.tube(trunk, [0.5 - 0.3 * t for t in [i / 5 for i in range(6)]], 9, bark, 0, cap_end=False)
    top = trunk[-1]
    clusters = [top + UP * 1.6]
    for k in range(r.randint(3, 4)):
        a = k / 3.5 * math.tau + rnd(r, -0.4, 0.4)
        d = Vector((math.cos(a), math.sin(a), 0))
        end = top + d * rnd(r, 1.8, 2.6) + UP * rnd(r, 0.6, 1.6)
        mid = top.lerp(end, 0.5) + UP * 0.3
        b.tube([top - UP * 0.6, mid, end], [0.26, 0.17, 0.09], 6, bark, 0)
        clusters.append(end + UP * 0.4)
    hue = r.choice([(P['leaf'], P['leaf_light']), (P['leaf_dark'], P['leaf']), (P['leaf'], hexc('B5C94E'))])
    for i, c in enumerate(clusters):
        s_ = rnd(r, 1.7, 2.3) * (1.2 if i == 0 else 1.0)
        def lc(co, n, hue=hue):
            t = n.z * 0.5 + 0.5
            cc = mix(mul(hue[0], 0.62), mix(hue[0], hue[1], 0.5), t)
            return with_alpha(cc, min(1.0, 0.35 + co.z / (H + 4) * 0.65))
        b.blob(c, (s_, s_, s_ * 0.82), 2, 0.11, seed * 13 + i, lc, 0, noise_freq=1.2)
    ob = b.obj("Broadleaf")
    return finish(ob, "Broadleaf_%d" % seed, smooth_angle=180, lod_ratio=0.35)


def tree_fern(seed):
    """Agac egreltisi: lifli govde, kurumus etek, kemerlenen yapraklar."""
    r = random.Random(seed)
    b = B()
    H = rnd(r, 3.2, 5.0)
    bend = Vector((rnd(r, -0.7, 0.7), rnd(r, -0.7, 0.7), 0))
    pts = [bend * (t * t) + UP * (H * t) - UP * 0.3 for t in [i / 8 for i in range(9)]]
    def trunk_col(co, n):
        ring = 0.5 + 0.5 * math.sin(co.z * 9.0)
        return with_alpha(mix(P['bark_dark'], P['bark_red'], ring * 0.45), min(0.15, co.z / H * 0.15))
    b.tube(pts, [0.34 - 0.12 * t for t in [i / 8 for i in range(9)]], 9, trunk_col, 0, wobble=0.08, r=r)
    top = pts[-1]
    # kurumus kahverengi yapraklar sarkar
    for k in range(6):
        yaw = k / 6 * math.tau + rnd(r, -0.3, 0.3)
        b.frond(top - UP * 0.3, yaw, math.radians(rnd(r, -55, -35)), rnd(r, 1.3, 1.8), 0.28, 0.1, 7,
                hexc('7A5A35'), hexc('A5824F'), 1, wind0=0.05)
    n = r.randint(10, 13)
    for k in range(n):
        yaw = k / n * math.tau + rnd(r, -0.2, 0.2)
        b.frond(top, yaw, math.radians(rnd(r, 28, 52)), rnd(r, 2.6, 3.4), rnd(r, 0.42, 0.52), rnd(r, 0.55, 0.8), 13,
                P['fern_dark'], P['fern_light'], 1, wind0=0.2)
    # ortada kivrik genc yaprak (fiddlehead)
    def fc(co, n):
        return with_alpha(P['fern_light'], 0.3)
    for k in range(3):
        a = k / 3 * math.tau
        d = Vector((math.cos(a), math.sin(a), 0))
        p0 = top
        cp = [p0, p0 + d * 0.1 + UP * 0.45, p0 + d * 0.3 + UP * 0.7, p0 + d * 0.38 + UP * 0.55]
        b.tube(cp, [0.05, 0.045, 0.06, 0.07], 6, fc, 0)
    ob = b.obj("TreeFern")
    return finish(ob, "TreeFern_%d" % seed, smooth_angle=180)


def fern(seed):
    """Yer egreltisi obegi (~1.2 m)."""
    r = random.Random(seed)
    b = B()
    n = r.randint(8, 12)
    for k in range(n):
        yaw = k / n * math.tau + rnd(r, -0.25, 0.25)
        b.frond(Vector((0, 0, 0.02)), yaw, math.radians(rnd(r, 40, 70)), rnd(r, 0.9, 1.4), rnd(r, 0.17, 0.22),
                rnd(r, 0.6, 0.9), 10, P['fern_dark'], P['fern_light'], 1, wind0=0.1)
    ob = b.obj("Fern")
    return finish(ob, "Fern_%d" % seed, smooth_angle=180)


def cycad(seed):
    """Sikas: ananas govdeli, sert yaprakli."""
    r = random.Random(seed)
    b = B()
    H = rnd(r, 1.0, 1.8)
    prof = []
    steps = 9
    for i in range(steps + 1):
        t = i / steps
        z = H * (1 - t)
        rr = 0.42 + 0.12 * math.sin(t * math.pi) + 0.06 * (1 if i % 2 else -1)
        prof.append((rr * (0.75 if i == 0 else 1.0), z))
    prof = [(0.0, H + 0.05)] + prof + [(0.0, -0.2)]
    def tc(co, n):
        d = 0.5 + 0.5 * math.sin(co.z * 14.0 + math.atan2(co.y, co.x) * 5.0)
        return with_alpha(mix(P['cycad_trunk'], mul(P['cycad_trunk'], 0.7), d), 0.0)
    b.lathe(Vector((0, 0, 0)), prof, 12, tc, 0)
    n = r.randint(12, 16)
    top = Vector((0, 0, H))
    for k in range(n):
        yaw = k / n * math.tau + rnd(r, -0.15, 0.15)
        b.frond(top, yaw, math.radians(rnd(r, 25, 55)), rnd(r, 1.6, 2.2), 0.3, rnd(r, 0.25, 0.45), 14,
                mul(P['cycad'], 0.8), mix(P['cycad'], P['fern_light'], 0.4), 1, wind0=0.1, leaflet=1.6)
    ob = b.obj("Cycad")
    return finish(ob, "Cycad_%d" % seed, smooth_angle=180)


def horsetail(seed):
    """Dev at kuyrugu (Equisetum): segmentli yesil saplar, halka halka igne dallar."""
    r = random.Random(seed)
    b = B()
    stalks = r.randint(5, 8)
    for s_ in range(stalks):
        a = rnd(r, 0, math.tau)
        base = Vector((math.cos(a), math.sin(a), 0)) * rnd(r, 0.0, 0.7)
        H = rnd(r, 3.0, 6.0)
        lean = Vector((math.cos(a), math.sin(a), 0)) * rnd(r, 0.2, 0.9)
        n = 10
        pts = [base + lean * (t * t) + UP * (H * t) - UP * 0.2 for t in [i / n for i in range(n + 1)]]
        rad = rnd(r, 0.09, 0.15)
        def sc(co, n_, H=H):
            seg = (co.z % 0.55) / 0.55
            c = P['horsetail_ring'] if seg < 0.12 else mix(P['horsetail'], P['fern_light'], seg * 0.3)
            return with_alpha(c, min(1.0, co.z / H))
        b.tube(pts, [rad * (1 - 0.4 * t) for t in [i / n for i in range(n + 1)]], 7, sc, 0)
        # ust kozalak
        tip = pts[-1]
        def cc(co, n_):
            return with_alpha(hexc('9C7B4A'), 1.0)
        b.blob(tip + UP * 0.18, (rad * 1.3, rad * 1.3, 0.3), 1, 0.05, s_, cc, 0)
        # igne halkalari
        for j in range(2, n - 1, 2):
            p = pts[j]
            L = 0.55 * (1 - j / n) + 0.15
            for k in range(8):
                aa = k / 8 * math.tau + j
                d = Vector((math.cos(aa), math.sin(aa), 0))
                v0 = b.v(p + d * rad * 0.8 - UP * 0.02)
                v1 = b.v(p + d * rad * 0.8 + UP * 0.03)
                v2 = b.v(p + d * L - UP * L * 0.35)
                b.face((v0, v1, v2), with_alpha(P['fern'], min(1.0, p.z / H + 0.2)), 1)
    ob = b.obj("Horsetail")
    return finish(ob, "Horsetail_%d" % seed, smooth_angle=70)


def bush(seed):
    r = random.Random(seed)
    b = B()
    hue = r.choice([(P['leaf_dark'], P['leaf']), (P['leaf'], P['leaf_light'])])
    berries = r.random() < 0.5
    for i in range(r.randint(3, 5)):
        c = Vector((rnd(r, -0.7, 0.7), rnd(r, -0.7, 0.7), rnd(r, 0.4, 0.8)))
        s_ = rnd(r, 0.6, 0.95)
        def lc(co, n, hue=hue):
            return with_alpha(mix(mul(hue[0], 0.7), hue[1], n.z * 0.5 + 0.5), max(0.0, co.z / 1.6))
        b.blob(c, (s_, s_, s_ * 0.8), 2, 0.12, seed * 5 + i, lc, 0, noise_freq=1.2)
    if berries:
        for i in range(14):
            a = rnd(r, 0, math.tau)
            p = Vector((math.cos(a) * rnd(r, 0.6, 1.2), math.sin(a) * rnd(r, 0.6, 1.2), rnd(r, 0.5, 1.2)))
            b.blob(p, (0.08, 0.08, 0.08), 1, 0.0, i, with_alpha(hexc('C8344A'), 0.4), 0)
    ob = b.obj("Bush")
    return finish(ob, "Bush_%d" % seed, smooth_angle=180)


# ======================================================================
# ANOMALILER / MANTARLAR

def mushroom(seed, kind):
    """Dev mantar. kind: 'teal' (parlayan), 'violet' (parlayan), 'red' (benekli)."""
    r = random.Random(seed)
    b = B()
    H = rnd(r, 3.5, 6.5)
    R = rnd(r, 1.8, 2.8)
    bend = Vector((rnd(r, -0.8, 0.8), rnd(r, -0.8, 0.8), 0))
    pts = [bend * math.sin(t * 1.4) + UP * H * t for t in [i / 8 for i in range(9)]]
    stem = lambda co, n: with_alpha(mix(mul(P['shroom_stem'], 0.82), P['shroom_stem'], co.z / H), 0.0)
    rads = [0.55 - 0.2 * t for t in [i / 8 for i in range(9)]]
    rads[0] = 0.8
    b.tube(pts, rads, 12, stem, 0, cap_end=False)
    top = pts[-1]
    capc = {'teal': P['shroom_teal'], 'violet': P['shroom_violet'], 'red': P['shroom_red']}[kind]
    glow = kind != 'red'
    prof = [(0.0, R * 0.62), (R * 0.45, R * 0.55), (R * 0.8, R * 0.33), (R * 1.0, R * 0.05), (R * 0.97, -R * 0.08),
            (R * 0.7, -R * 0.06), (R * 0.32, -R * 0.02), (0.0, 0.0)]
    tilt_off = top - UP * 0.1
    def capcol(co, n):
        if n.z < -0.3:
            return with_alpha(mix(capc, P['shroom_stem'], 0.5) if glow else hexc('E8D9B8'), 0.0)
        return with_alpha(mix(mul(capc, 0.8), mix(capc, (1, 1, 1, 1), 0.2), n.z), 0.0)
    rings = b.lathe(tilt_off, prof, 20, capcol, 0, radial=lambda a, i: 1.0 + 0.06 * math.sin(a * 3 + seed))
    if glow:
        # alt yuzeyi isik sacan malzemeye al
        for f in b.bm.faces:
            if f.normal.z < -0.3 and (f.calc_center_median() - tilt_off).length < R * 1.1 and f.calc_center_median().z < tilt_off.z + 0.1:
                f.material_index = 2
    # benekler
    for i in range(r.randint(7, 11)):
        a = rnd(r, 0, math.tau)
        t = rnd(r, 0.15, 0.8)
        rr = R * t
        z = R * 0.62 * (1 - t * t) * 0.92 + 0.05
        p = tilt_off + Vector((math.cos(a) * rr, math.sin(a) * rr, z))
        sz = rnd(r, 0.12, 0.26) * R
        spot = with_alpha(P['shroom_stem'] if not glow else mix(capc, (1, 1, 1, 1), 0.6), 0.0)
        b.blob(p, (sz, sz, sz * 0.35), 1, 0.1, i, spot, 2 if glow else 0)
    ob = b.obj("Mushroom")
    return finish(ob, "Mushroom_%s_%d" % (kind, seed), smooth_angle=70)


def shroom_cluster(seed, kind):
    """Kucuk mantar kumesi (yerde, parlayan)."""
    r = random.Random(seed)
    b = B()
    capc = {'teal': P['shroom_teal'], 'violet': P['shroom_violet'], 'red': P['shroom_red']}[kind]
    for i in range(r.randint(4, 7)):
        a = rnd(r, 0, math.tau)
        base = Vector((math.cos(a), math.sin(a), 0)) * rnd(r, 0, 0.5)
        H = rnd(r, 0.25, 0.6)
        R = rnd(r, 0.12, 0.25)
        b.tube([base - UP * 0.05, base + UP * H * 0.5, base + UP * H], [0.05, 0.04, 0.035], 6,
               with_alpha(P['shroom_stem'], 0.0), 0, cap_end=False)
        prof = [(0.0, R * 0.7), (R * 0.7, R * 0.5), (R, 0.0), (R * 0.4, -0.02), (0.0, 0.0)]
        b.lathe(base + UP * H, prof, 10, with_alpha(capc, 0.0), 2 if kind != 'red' else 0)
    ob = b.obj("ShroomCluster")
    return finish(ob, "ShroomCluster_%s_%d" % (kind, seed), smooth_angle=70)


def crystal_cluster(seed):
    r = random.Random(seed)
    b = B()
    for i in range(r.randint(5, 9)):
        h = rnd(r, 0.6, 2.2)
        w = h * rnd(r, 0.15, 0.22)
        prof = [(0.0, h), (w, h * 0.72), (w, 0.0), (0.0, -0.05)]
        tilt = Vector((rnd(r, -0.5, 0.5), rnd(r, -0.5, 0.5), 1)).normalized()
        rings = b.lathe(Vector((0, 0, 0)), prof, 6, lambda co, n: with_alpha(mix(P['crystal'], (1, 1, 1, 1), max(0.0, co.z) * 0.15), 0.0), 2)
        # bu kristalin koselerini egik eksene dondur
        q = Vector((0, 0, 1)).rotation_difference(tilt)
        vs = set()
        for rg in rings:
            if isinstance(rg, list):
                vs.update(rg)
            else:
                vs.add(rg)
        off = Vector((rnd(r, -0.35, 0.35), rnd(r, -0.35, 0.35), 0))
        for v in vs:
            v.co = q @ v.co + off
    ob = b.obj("Crystal")
    return finish(ob, "Crystal_%d" % seed, smooth_angle=30)


# ======================================================================
# KAYALAR

def boulder(seed):
    r = random.Random(seed)
    b = B()
    base = r.choice([P['rock'], P['rock_warm'], P['rock_cool']])
    sc = (rnd(r, 1.0, 1.4), rnd(r, 0.9, 1.2), rnd(r, 0.65, 0.9))
    def rc(co, n):
        moss = max(0.0, min(1.0, (n.z - 0.55) / 0.2))
        var = noise.noise(co * 2.0 + Vector((seed, 0, 0))) * 0.06
        c = mix(mul(base, 0.82 + var), mul(base, 1.0 + var), n.z * 0.5 + 0.5)
        return with_alpha(mix(c, P['moss'], moss * 0.9), 0.0)
    b.blob(Vector((0, 0, sc[2] * 0.55)), sc, 4, 0.28, seed, rc, 0, noise_freq=1.3)
    ob = b.obj("Boulder")
    # yuvarlak, puruzsuz golgeli granit; Unity'de s*0.3 gomulur -> zemin ~ z=0.3
    return finish(ob, "Boulder_%d" % seed, smooth_angle=180, lod_ratio=0.3,
                  tex=dict(kind='granite', size=2048, seed=seed, tint=base[:3], ground_z=0.3, dirt_h=0.35))


def spire(seed):
    """Katmanli kaya kulesi / dengede duran kaya (anomali)."""
    r = random.Random(seed)
    b = B()
    H = rnd(r, 9, 16)
    prof = [(0.0, H + 0.3)]
    n = 26
    for i in range(n + 1):
        t = i / n
        z = H * (1 - t)
        rr = 1.0 + 0.9 * t ** 1.8 + 0.25 * math.sin(t * 17 + seed) + (0.6 if t < 0.12 else 0.0)
        prof.append((rr, z))
    prof.append((0.0, -1.0))
    strata = [P['rock_warm'], hexc('B49A7E'), P['rock'], hexc('C2A585'), P['rock_warm']]
    def sc(co, n_):
        band = strata[int((co.z * 0.9 + noise.noise(co * 0.3) * 0.8) % len(strata))]
        if n_.z > 0.7:
            return with_alpha(P['moss'], 0.0)
        return with_alpha(band, 0.0)
    b.lathe(Vector((0, 0, 0)), prof, 22, sc, 0, phase=seed,
            radial=lambda a, i: 1.0 + 0.18 * math.sin(a * 3 + i * 0.7 + seed) + 0.1 * math.sin(a * 7 + seed))
    # tepede dengede duran yuvarlak kaya
    if r.random() < 0.7:
        cs = rnd(r, 1.6, 2.4)
        b.blob(Vector((0, 0, H + cs * 0.55)), (cs * 1.2, cs * 1.1, cs * 0.75), 2, 0.2, seed,
               lambda co, n: with_alpha(mix(P['rock_dark'], P['moss'], max(0.0, n.z - 0.5) * 2.0), 0.0), 0)
    ob = b.obj("Spire")
    return finish(ob, "Spire_%d" % seed, subsurf=1, smooth_angle=180, displace_amt=0.25, displace_scale=0.5, seed=seed, lod_ratio=0.4,
                  tex=dict(kind='sandstone', size=2048, seed=seed, ground_z=0.8, dirt_h=0.8))


def basalt(seed):
    """Volkanik bazalt sutun kumesi."""
    r = random.Random(seed)
    b = B()
    cells = []
    rad = 0.55
    for q in range(-3, 4):
        for s_ in range(-3, 4):
            x = rad * 1.75 * (q + s_ * 0.5)
            y = rad * 1.52 * s_
            d = math.hypot(x, y)
            if d > 3.2 + rnd(r, -0.5, 0.5):
                continue
            h = max(0.4, 4.5 - d * 1.1 + rnd(r, -0.8, 0.8))
            cells.append((x, y, h))
    for (x, y, h) in cells:
        prof = [(0.0, h), (rad * 0.78, h), (rad * 0.88, h - 0.12), (rad * 0.9, -0.8)]
        def bc(co, n, h=h):
            if n.z > 0.6:
                return with_alpha(P['basalt_top'], 0.0)
            return with_alpha(mix(mul(P['basalt'], 0.85), P['basalt'], co.z / max(h, 0.1)), 0.0)
        b.lathe(Vector((x, y, 0)), prof, 6, bc, 0, phase=math.pi / 6)
    ob = b.obj("Basalt")
    return finish(ob, "Basalt_%d" % seed, smooth_angle=40,
                  tex=dict(kind='basalt', size=2048, seed=seed, ground_z=0.8, dirt_h=0.6))


def rock_arch(seed):
    r = random.Random(seed)
    b = B()
    span = rnd(r, 14, 20)
    hgt = rnd(r, 10, 14)
    pts = []
    radii = []
    n = 22
    for i in range(n + 1):
        t = i / n
        a = math.pi * t
        pts.append(Vector((-math.cos(a) * span * 0.5, 0, math.sin(a) * hgt - 1.5)))
        radii.append(2.4 - 1.0 * math.sin(a) + 0.3 * math.sin(t * 13 + seed))
    def ac(co, n_):
        band = 0.5 + 0.5 * math.sin(co.z * 1.3 + noise.noise(co * 0.25) * 2)
        c = mix(P['rock_warm'], hexc('B9A184'), band)
        if n_.z > 0.65:
            c = mix(c, P['moss'], 0.85)
        return with_alpha(c, 0.0)
    b.tube(pts, radii, 12, ac, 0, cap_end=True, cap_start=True)
    ob = b.obj("Arch")
    return finish(ob, "Arch_%d" % seed, subsurf=1, smooth_angle=180, displace_amt=0.45, displace_scale=0.35, seed=seed, lod_ratio=0.3,
                  tex=dict(kind='sandstone', size=2048, seed=seed, ground_z=1.0, dirt_h=0.9))


def fallen_log(seed):
    r = random.Random(seed)
    b = B()
    L = rnd(r, 6, 10)
    pts = [Vector((-L / 2 + L * t, 0, 0.55 + 0.15 * math.sin(t * 3))) for t in [i / 8 for i in range(9)]]
    def lc(co, n):
        c = mix(P['bark_dark'], P['bark'], 0.5 + 0.5 * math.sin(co.x * 3))
        if n.z > 0.55:
            c = mix(c, P['moss'], 0.9)
        return with_alpha(c, 0.0)
    b.tube(pts, [0.6 - 0.15 * t for t in [i / 8 for i in range(9)]], 10, lc, 0, cap_end=True, cap_start=True)
    ob = b.obj("Log")
    return finish(ob, "Log_%d" % seed, smooth_angle=60)


# ======================================================================
# FOSIL (dinozor kaburgasi)

def fossil_ribs(seed):
    r = random.Random(seed)
    b = B()
    L = 22.0
    n = 16
    spine = []
    for i in range(n + 1):
        t = i / n
        z = 5.2 * math.sin(math.pi * min(1.0, t * 1.15)) ** 0.8 - 1.2
        spine.append(Vector((t * L - L * 0.5, 0.25 * math.sin(t * 5), z)))
    bone = lambda co, n_: with_alpha(mix(P['bone_dark'], P['bone'], max(0.0, min(1.0, co.z / 3.0 + 0.4))), 0.0)
    b.tube(spine, [0.35 + 0.15 * math.sin(math.pi * i / n) for i in range(n + 1)], 8, bone, 0)
    for i in range(1, n, 1):
        p = spine[i]
        b.blob(p + UP * 0.35, (0.5, 0.35, 0.55), 1, 0.1, i, bone, 0)
        if 2 <= i <= 11:
            hgt = p.z + 1.2
            for sg in (1, -1):
                rib = []
                for j in range(9):
                    th = j / 8 * math.radians(118)
                    rib.append(p + Vector((-0.3 * j / 8, sg * math.sin(th) * hgt * 0.75, math.cos(th) * hgt - hgt * 0.06 * j / 8 * 3)))
                b.tube(rib, [0.2 - 0.12 * j / 8 for j in range(9)], 6, bone, 0)
    # kafatasi (yarisi gomulu)
    head = spine[-1] + Vector((2.2, 0, -0.3))
    b.blob(head, (2.2, 1.0, 1.1), 2, 0.12, seed, bone, 0)
    b.blob(head + Vector((1.2, 0, -0.65)), (1.6, 0.7, 0.35), 2, 0.1, seed + 1, bone, 0)
    # disler
    for k in range(7):
        for sg in (1, -1):
            tp = head + Vector((0.2 + k * 0.35, sg * 0.55, -0.5))
            v0 = b.v(tp + Vector((-0.08, 0, 0)))
            v1 = b.v(tp + Vector((0.08, 0, 0)))
            v2 = b.v(tp + Vector((0, sg * 0.05, -0.38)))
            v3 = b.v(tp + Vector((0, sg * 0.12, 0)))
            b.face((v0, v1, v2), bone, 0)
            b.face((v1, v3, v2), bone, 0)
            b.face((v3, v0, v2), bone, 0)
    ob = b.obj("FossilRibs")
    return finish(ob, "FossilRibs_%d" % seed, smooth_angle=70)


# ======================================================================
# UZAK VOLKAN ADASI

def volcano(seed):
    r = random.Random(seed)
    b = B()
    prof = [(0.0, 52.0), (14.0, 52.0), (20.0, 60.0), (24.0, 62.0), (34.0, 52.0), (55.0, 34.0), (85.0, 16.0), (115.0, 4.0), (135.0, -3.0), (150.0, -10.0)]
    def vc(co, n):
        h = co.z
        if co.z < 58.5 and math.hypot(co.x, co.y) < 21:
            return with_alpha(hexc('FF6A1F'), 0.0)
        if h < 1.5:
            return with_alpha(P['sand'], 0.0)
        g = mix(P['grass_dark'], P['pine'], 0.5)
        c = mix(g, P['dirt_dark'], max(0.0, min(1.0, (h - 14) / 18)))
        c = mix(c, P['ash'], max(0.0, min(1.0, (h - 36) / 14)))
        return with_alpha(c, 0.0)
    rings = b.lathe(Vector((0, 0, 0)), prof, 96, vc, 0,
                    radial=lambda a, i: 1.0 + (0.0 if i <= 2 else 0.07 * math.sin(a * 9 + seed) + 0.05 * math.sin(a * 23 + i)))
    for f in b.bm.faces:
        c = f.calc_center_median()
        if c.z < 58 and math.hypot(c.x, c.y) < 21:
            f.material_index = 2
    ob = b.obj("Volcano")
    return finish(ob, "Volcano_%d" % seed, smooth_angle=50, displace_amt=1.8, displace_scale=0.06, seed=seed)


def cloud(seed):
    """Yumusak, tombul bulut."""
    r = random.Random(seed)
    b = B()
    x = 0.0
    n = r.randint(4, 6)
    for i in range(n):
        mid = 1.0 - abs(i - (n - 1) / 2) / n
        s_ = rnd(r, 6, 9) * (0.7 + 0.5 * mid)
        c = Vector((x, rnd(r, -2.5, 2.5), s_ * 0.25 * mid))
        def cc(co, nn):
            return with_alpha(mix(hexc('C9D3E3'), hexc('FFFFFF'), nn.z * 0.6 + 0.55), 0.0)
        b.blob(c, (s_, s_ * 0.85, s_ * 0.6), 2, 0.1, seed * 9 + i, cc, 0, noise_freq=1.0)
        x += s_ * rnd(r, 0.9, 1.2)
    ob = b.obj("Cloud")
    return finish(ob, "Cloud_%d" % seed, smooth_angle=180)


def build_all():
    out = []
    jobs = [
        lambda: conifer(1), lambda: conifer(2), lambda: conifer(3), lambda: conifer(4, 1.35),
        lambda: araucaria(1), lambda: araucaria(2),
        lambda: broadleaf(1), lambda: broadleaf(2), lambda: broadleaf(3),
        lambda: tree_fern(1), lambda: tree_fern(2), lambda: tree_fern(3),
        lambda: fern(1), lambda: fern(2), lambda: fern(3),
        lambda: cycad(1), lambda: cycad(2),
        lambda: horsetail(1), lambda: horsetail(2),
        lambda: bush(1), lambda: bush(2), lambda: bush(3),
        lambda: mushroom(1, 'teal'), lambda: mushroom(2, 'violet'), lambda: mushroom(3, 'red'),
        lambda: shroom_cluster(1, 'teal'), lambda: shroom_cluster(2, 'violet'), lambda: shroom_cluster(3, 'red'),
        lambda: crystal_cluster(1), lambda: crystal_cluster(2),
        lambda: boulder(1), lambda: boulder(2), lambda: boulder(3), lambda: boulder(4),
        lambda: spire(1), lambda: spire(2),
        lambda: basalt(1), lambda: basalt(2),
        lambda: rock_arch(1),
        lambda: fallen_log(1),
        lambda: fossil_ribs(1),
        lambda: volcano(1),
        lambda: cloud(1), lambda: cloud(2), lambda: cloud(3), lambda: cloud(4),
    ]
    for j in jobs:
        clear_work()
        try:
            out.append(j())
        except Exception as e:
            import traceback
            out.append("HATA: " + traceback.format_exc())
    clear_work()
    return out
