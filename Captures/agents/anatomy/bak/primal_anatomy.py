# Primal - Anatomi kiti: dogru ayaklar (catal toynak, tek toynak, sutun ayak, pati, kus ayagi, tembel hayvan ayagi),
# kil-parca (metaball) catal boynuz / boynuz, keratin kabuk (toynak, tirnak), kavisli pence, yumusak taban duzleme.
# primal_core, primal_assets, primal_creature, primal_kit'ten SONRA, bestiary dosyalarindan ONCE exec edilir.
#
# Bacak noktalari (5): [ust, diz/dirsek, bilek/topuk, ayak bilegi (fetlock / top), uc (zeminde, z=0)].
# Ayak kemigi HoofF_X / HoofB_X = pts[3] -> pts[4]; kuyruk ucu (pts[4]) her zaman ayak tabaninda (iz damgasi icin).

UPZ = Vector((0, 0, 1))


def foot_frame(pts):
    """(fetlock F, uc T, ileri f, yan s): s = f x up (+x, f=+y icin)."""
    F, T = Vector(pts[3]), Vector(pts[4])
    f = T - F
    f.z = 0.0
    if f.length < 1e-6:
        f = Vector((0, 1, 0))
    f.normalize()
    return F, T, f, f.cross(UPZ).normalized()


def _rotz_vec(v, deg):
    a = math.radians(deg)
    return Vector((v.x * math.cos(a) - v.y * math.sin(a), v.x * math.sin(a) + v.y * math.cos(a), v.z))


# ======================================================================
# Kil parca: ayri metaball hacmi -> puruzsuz tek parca mesh (catal boynuz, boynuz kokleri)

class Clay:
    def __init__(s, res=0.01):
        s.res = res
        s.els = []

    def ball(s, co, R, neg=False):
        s.els.append(('BALL', Vector(co), R, None, None, neg))

    def ellip(s, co, half, rot=None, neg=False):
        R = max(half)
        s.els.append(('ELLIPSOID', Vector(co), R, tuple(h / R for h in half), rot, neg))

    def chain(s, pts, radii, step=0.33):
        pts = [Vector(p) for p in pts]
        for i in range(len(pts) - 1):
            a, b = pts[i], pts[i + 1]
            ra, rb = radii[i], radii[i + 1]
            L = (b - a).length
            n = max(1, int(L / (max(min(ra, rb), s.res * 0.8) * step)))
            for k in range(n + (1 if i == len(pts) - 2 else 0)):
                t = k / n
                s.ball(a.lerp(b, t), ra + (rb - ra) * t)

    def curve(s, pts, radii, step=0.33):
        p, r = catmull([Vector(q) for q in pts], list(radii), sub=5)
        s.chain(p, r, step)

    def mesh(s, target_tris=4000, smooth_iter=4):
        mb = bpy.data.metaballs.new("_clay_mb")
        mb.resolution = s.res
        mb.render_resolution = s.res
        mb.threshold = 0.6
        for typ, co, R, size, rot, neg in s.els:
            el = mb.elements.new(type=typ)
            el.co = co
            el.radius = R / META_K
            el.stiffness = 2.0
            el.use_negative = neg
            if size:
                el.size_x, el.size_y, el.size_z = size
            if rot:
                el.rotation = rot
        ob = bpy.data.objects.new("_clay_mbobj", mb)
        work_collection().objects.link(ob)
        dg = bpy.context.evaluated_depsgraph_get()
        dg.update()
        me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg))
        bpy.data.objects.remove(ob, do_unlink=True)
        bpy.data.metaballs.remove(mb)
        cob = bpy.data.objects.new("_clay", me)
        work_collection().objects.link(cob)
        if smooth_iter:
            sm = cob.modifiers.new("Smooth", 'SMOOTH')
            sm.factor = 0.5
            sm.iterations = smooth_iter
            apply_mods(cob)
        tris = sum(len(p.vertices) - 2 for p in cob.data.polygons)
        if tris > target_tris:
            d = cob.modifiers.new("Dec", 'DECIMATE')
            d.ratio = target_tris / tris
            d.use_collapse_triangulate = True
            apply_mods(cob)
        return cob

    def to_part(s, b, col, target_tris=4000, gloss=None):
        cob = s.mesh(target_tris)
        n0 = len(b.bm.faces)
        b.bm.from_mesh(cob.data)
        me = cob.data
        bpy.data.objects.remove(cob, do_unlink=True)
        bpy.data.meshes.remove(me)
        b.cl = b.bm.loops.layers.float_color.get("Col") or b.bm.loops.layers.float_color.new("Col")
        b.bm.faces.ensure_lookup_table()
        for i in range(n0, len(b.bm.faces)):
            f = b.bm.faces[i]
            f.normal_update()
            for l in f.loops:
                l[b.cl] = col(l.vert.co, f.normal) if callable(col) else col
        if gloss is not None:
            b.gloss = max(getattr(b, 'gloss', 0.0), gloss)


# ======================================================================
# Eliptik kesitli tup (bicak gibi yassi dis, yassi boynuz, pence) - yuvarlak uclu

def ell_tube(b, pts, rs, ru, col, sides=12, ref=None, cap=True, cap_start=True):
    """pts boyunca; rs = yan (ref yonu) yaricap, ru = dik yaricap. Uc yarim kure gibi kapanir."""
    pts = [Vector(p) for p in pts]
    rings = []
    b1 = None
    prev_t = None
    for i, p in enumerate(pts):
        if i == 0:
            t = (pts[1] - p).normalized()
        elif i == len(pts) - 1:
            t = (p - pts[i - 1]).normalized()
        else:
            t = (pts[i + 1] - pts[i - 1]).normalized()
        if b1 is None:
            r0 = Vector(ref) if ref is not None else t.cross(UPZ)
            if r0.length < 1e-4:
                r0 = Vector((1, 0, 0))
            b1 = (r0 - t * r0.dot(t)).normalized()
        else:
            b1 = prev_t.rotation_difference(t) @ b1
            b1 = (b1 - t * b1.dot(t)).normalized()
        prev_t = t
        b2 = t.cross(b1).normalized()
        ring = [b.v(p + b1 * math.cos(k / sides * math.tau) * rs[i] + b2 * math.sin(k / sides * math.tau) * ru[i])
                for k in range(sides)]
        rings.append((ring, p, t, b1, b2))
    if cap:
        ring, p, t, b1_, b2_ = rings[-1]
        for kk, (sc, adv) in enumerate(((0.62, 0.55), (0.25, 0.88))):
            q = p + t * max(rs[-1], ru[-1]) * adv
            rings.append(([b.v(q + b1_ * math.cos(k / sides * math.tau) * rs[-1] * sc + b2_ * math.sin(k / sides * math.tau) * ru[-1] * sc)
                           for k in range(sides)], q, t, b1_, b2_))
    for i in range(len(rings) - 1):
        r0, r1 = rings[i][0], rings[i + 1][0]
        for k in range(sides):
            n = (k + 1) % sides
            b.face((r0[k], r0[n], r1[n], r1[k]), col)
    if cap:
        ring, p, t, _, _ = rings[-1]
        c = b.v(p + t * max(rs[-1], ru[-1]) * 0.12)
        for k in range(sides):
            b.face((ring[k], ring[(k + 1) % sides], c), col)
    if cap_start:
        ring, p, t, _, _ = rings[0]
        c = b.v(p - t * max(rs[0], ru[0]) * 0.3)
        for k in range(sides):
            b.face((ring[(k + 1) % sides], ring[k], c), col)
    return rings


def talon(b, base, direction, length, r, col, curl=0.5, flat=0.6, bend=None, sides=8, segs=8, power=0.85, tip=0.1):
    """Kavisli pence / tirnak / kilic: kok base (gomulu), direction boyunca uzar ve 'bend' yonune (varsayilan asagi)
    toplam 'curl' radyan kivrilir. Kesit yanlardan basik (flat)."""
    d = Vector(direction).normalized()
    bv = Vector(bend) if bend is not None else -UPZ
    bv = bv - d * bv.dot(d)
    if bv.length < 1e-4:
        bv = Vector((0, 1, 0)) - d * d.y
    u = -bv.normalized()                 # sirt yonu
    s = d.cross(u).normalized()          # yan (basik eksen)
    pts, rs, ru = [], [], []
    p = Vector(base)
    step = length / segs
    for i in range(segs + 1):
        t = i / segs
        pts.append(p.copy())
        rr = r * ((1 - t) ** power) + r * tip
        rs.append(rr * flat)
        ru.append(rr)
        ang = curl * (t + 0.5 / segs)
        p = p + (d * math.cos(ang) - u * math.sin(ang)) * step
    b.gloss = max(getattr(b, 'gloss', 0.0), 0.45)
    ell_tube(b, pts, rs, ru, col, sides=sides, ref=s)


# ======================================================================
# Keratin kabuk: toynak, toynak yarisi (catal), tirnak

def shell(b, origin, fwd, outline, H, col, slope=0.55, shrink=0.18, rings=5, dome=0.3, sole_in=0.92):
    """outline: zemindeki taban konturu [(x, y)] (x yana(+dis), y ileri), ustten bakista saat yonu tersine.
    Yukari dogru daralir (shrink), on duvar geriye yatar (slope * z). origin zeminde."""
    O = Vector(origin)
    f = Vector(fwd)
    f.z = 0
    f.normalize()
    s = f.cross(UPZ).normalized()
    n = len(outline)
    cx = sum(p[0] for p in outline) / n
    cy = sum(p[1] for p in outline) / n
    ly = max(abs(p[1] - cy) for p in outline) or 1.0
    prof = [(sole_in, 0.0)] + [(1.0 - shrink * (i / (rings - 1)) ** 1.2, H * (0.07 + 0.93 * i / (rings - 1))) for i in range(rings)]
    R = []
    for k, z in prof:
        ring = []
        for (x, y) in outline:
            dx, dy = x - cx, y - cy
            fr = smoothstep(-0.6, 1.0, dy / ly)          # on taraf daha cok geri yatar
            yy = cy + dy * k - slope * z * fr
            xx = cx + dx * k
            ring.append(b.v(O + s * xx + f * yy + UPZ * z))
        R.append(ring)
    for i in range(len(R) - 1):
        for k in range(n):
            m = (k + 1) % n
            b.face((R[i][k], R[i][m], R[i + 1][m], R[i + 1][k]), col)
    top = b.v(O + s * cx + f * (cy - slope * H * 0.5) + UPZ * H * (1.0 + dome))
    for k in range(n):
        b.face((R[-1][k], R[-1][(k + 1) % n], top), col)
    bot = b.v(O + s * cx + f * cy + UPZ * H * 0.03)
    for k in range(n):
        b.face((R[0][(k + 1) % n], R[0][k], bot), col)
    b.gloss = max(getattr(b, 'gloss', 0.0), 0.35)


def outline_claw(a, L, mirror=False, n=20, inner=0.32, tip_in=0.3, blunt=0.0):
    """Catal toynak yarisi: ic duvar duz (x=0 yakini), dis duvar yuvarlak, uc ice (yarik tarafina) doner.
    a: dis yari genislik, L: boy. blunt>0: domuz gibi kut uc."""
    out = []
    for i in range(n):
        ang = i / n * math.tau
        c, sn = math.cos(ang), math.sin(ang)
        x = a * c if c >= 0 else a * inner * c
        y = L * 0.5 * sn
        if sn > 0:
            x -= a * tip_in * sn ** 2 * (1.0 - blunt * 0.6)
            y *= 1.0 + 0.1 * sn ** 4 * (1.0 - blunt)
        else:
            x *= 1.0 + 0.08 * (-sn)                       # topuk sisligi
        x += a * inner
        out.append((x, y))
    if mirror:
        out = [(-x, y) for (x, y) in reversed(out)]
    return out


def outline_hoof(a, L, n=22, notch=0.16):
    """Tek toynak (at): onu yuvarlak, topukta iki sislik ve ortada ok (frog) centigi."""
    out = []
    for i in range(n):
        ang = i / n * math.tau
        c, sn = math.cos(ang), math.sin(ang)
        x = a * c
        y = L * 0.5 * sn
        if sn < 0:
            x *= 1.0 + 0.06 * (-sn)
            y += L * notch * math.exp(-((ang - 1.5 * math.pi) / 0.32) ** 2)
        out.append((x, y))
    return out


def outline_nail(a, l, n=16, back=0.45):
    """Genis tirnak (fil, gergedan, dinozor toynagi): onu yarim daire, arkasi basik (deriye gomulu)."""
    out = []
    for i in range(n):
        ang = i / n * math.tau
        c, sn = math.cos(ang), math.sin(ang)
        out.append((a * c, l * sn if sn > 0 else l * back * sn))
    return out


# ======================================================================
# Ayak kaydi + taban duzleme + taban boyasi (ertelenmis)

def _register_foot(C, center, radius, pad_col=None, pad_h=0.0):
    if not hasattr(C, '_feet'):
        C._feet = []

        def flatten(C):
            ob = bpy.data.objects.get(C.name)
            if ob is None or ob.type != 'MESH':
                return
            for v in ob.data.vertices:
                for (c, r, pc, ph) in C._feet:
                    band = r * 0.16
                    if v.co.z < band * 2.5:
                        dx = v.co.x - c.x
                        dy = v.co.y - c.y
                        if dx * dx + dy * dy < (r * 1.9) ** 2:
                            z = v.co.z
                            if z < band:
                                v.co.z = band * math.exp((z - band) / band)
                            break
            ob.data.update()
            # taban / pati yastigi boyasi
            pads = [(c, r, pc, ph) for (c, r, pc, ph) in C._feet if pc is not None]
            if pads and C.paint_fn is not None:
                f0 = C.paint_fn

                def fpaint(co, nn, f0=f0):
                    col = f0(co, nn)
                    for (c, r, pc, ph) in pads:
                        if co.z < ph:
                            dx, dy = co.x - c.x, co.y - c.y
                            if dx * dx + dy * dy < (r * 2.2) ** 2:
                                k = smoothstep(ph, ph * 0.35, co.z) * smoothstep(0.1, -0.45, nn.z)
                                col = mix(col, pc, k)
                    return col
                C.paint_fn = fpaint
        C.deferred.insert(0, flatten)
    C._feet.append((Vector((center[0], center[1], 0.0)), radius, pad_col, pad_h))


def leg_upper(C, pts, radii, joints=True):
    """Bacagin ust kismi: pts[0..3] (ayak hacmi ayri kurulur)."""
    C.chain(pts[:4], radii[:4])
    if joints:
        for i in (1, 2, 3):
            C.ball(pts[i], radii[i] * 1.04)


# ----------------------------------------------------------------- catal toynak (geyik, domuz, Entelodon)

def cloven_foot(C, pts, sx, bone, L, a, H, col, r_past, splay=4.0, gap=0.08, dew=True, dew_h=0.5, dew_len=0.5,
                pig=False, skin_tip=None):
    """Iki parmakli catal toynak + arkada iki mahmuz (dewclaw). L: toynak boyu, a: tek yari dis genislik, H: duvar yuksekligi.
    r_past: bilek-toynak arasi (pastern) yaricapi. pts[4] = toynak ucu (zemin)."""
    F, T, f, s = foot_frame(pts)
    Hc = T - f * L * 0.5                          # toynak orta noktasi (zemin)
    wid = a * (1.0 + 0.32) * 2 + gap * a
    # deri hacmi: pastern -> koronet (toynagin ust kenarina gomulu)
    cor = Hc - f * L * 0.12 + UPZ * H * 0.72
    C.chain([F, F.lerp(cor, 0.5) - f * r_past * 0.15, cor], [r_past * 1.05, r_past * 0.95, r_past * 0.9])
    C.ellip(Hc - f * L * 0.1 + UPZ * H * 0.78, (wid * 0.42, L * 0.34, H * 0.36))
    C.ball(F - f * r_past * 0.2, r_past * 1.12)   # fetlock eklemi
    b = B()
    for side_k in (-1, 1):
        mirror = side_k < 0
        ol = outline_claw(a, L, mirror=mirror, blunt=0.7 if pig else 0.0, tip_in=0.22 if pig else 0.3)
        org = Hc + s * side_k * gap * a * 0.5
        ff = _rotz_vec(f, -side_k * splay)     # uclar hafif disa acilir
        shell(b, org, ff, ol, H, col, slope=0.42 if pig else 0.6, shrink=0.16, dome=0.25)
    if dew:
        for side_k in (-1, 1):
            base = F - f * r_past * 0.85 + s * side_k * r_past * 0.55
            base.z = max(F.z * dew_h, H * 0.9)
            d = (-f * 0.35 + s * side_k * 0.25 - UPZ * 1.0).normalized()
            talon(b, base + f * r_past * 0.25, d, L * dew_len * 0.6, a * 0.42, col, curl=0.35, flat=0.8, bend=-f, sides=8, segs=5,
                  power=0.6, tip=0.35)
            C.ball(base + f * r_past * 0.15 + UPZ * a * 0.15, a * 0.42)
    C.part(b, bone, gloss=0.35)
    _register_foot(C, Hc, max(L * 0.55, wid * 0.6))


# ----------------------------------------------------------------- tek toynak (at / Hipparion: yan parmaklar)

def horse_foot(C, pts, sx, bone, L, a, H, col, r_past, side_toes=True):
    F, T, f, s = foot_frame(pts)
    Hc = T - f * L * 0.5
    cor = Hc - f * L * 0.12 + UPZ * H * 0.75
    C.chain([F, F.lerp(cor, 0.5) - f * r_past * 0.12, cor], [r_past * 1.05, r_past * 0.95, r_past * 0.95])
    C.ellip(Hc - f * L * 0.08 + UPZ * H * 0.8, (a * 0.82, L * 0.36, H * 0.35))
    C.ball(F - f * r_past * 0.2, r_past * 1.1)
    b = B()
    shell(b, Hc, f, outline_hoof(a, L), H, col, slope=0.62, shrink=0.14, dome=0.25)
    if side_toes:     # Hipparion: ucu yere degmeyen iki kucuk yan toynak
        for side_k in (-1, 1):
            base = F - f * r_past * 0.5 + s * side_k * r_past * 0.75
            base.z = H * 1.35
            d = (f * 0.25 + s * side_k * 0.15 - UPZ).normalized()
            talon(b, base, d, H * 0.9, a * 0.32, col, curl=0.3, flat=0.85, bend=-f, sides=8, segs=4, power=0.5, tip=0.45)
            C.ball(base + UPZ * a * 0.2, a * 0.33)
    C.part(b, bone, gloss=0.35)
    _register_foot(C, Hc, max(L, 2 * a) * 0.55)


# ----------------------------------------------------------------- parmakli sutun ayak (fil, gergedan, dinozor)

def toed_foot(C, pts, sx, bone, R, H, toes, nail_col, pad_col=None, heel=0.0, ankle_r=None, pad_fwd=0.15):
    """Sutun/fil ayagi: zemine yayilan yuvarlak taban + parmak lobu + genis tirnak.
    toes: [(aci_derece (0=ileri, +dis), uzaklik (R kati), parmak yaricapi (R kati), tirnak (gen, boy, yuk) R kati)]."""
    F, T, f, s = foot_frame(pts)
    Pc = Vector((F.x, F.y, 0.0)) + f * R * pad_fwd
    ar = ankle_r or R * 0.8
    C.chain([F, Pc + UPZ * H * 0.6], [ar, R * 0.92])
    C.ellip(Pc + UPZ * H * 0.42 - f * R * heel * 0.5, (R * 0.98, R * (1.0 + heel * 0.5), H * 0.5))
    b = B()
    for (ang, reach, tr, (nw, nl, nh)) in toes:
        d = (f * math.cos(math.radians(ang)) + s * sx * math.sin(math.radians(ang))).normalized()
        tc = Pc + d * R * reach
        if tr > 0:
            C.ball(tc + UPZ * R * tr * 0.85, R * tr)
            C.chain([Pc + UPZ * H * 0.35, tc + UPZ * R * tr * 0.9], [R * tr * 1.15, R * tr])
        org = tc + d * R * (tr * 0.55 + 0.02)
        shell(b, org, d, outline_nail(R * nw, R * nl), R * nh, nail_col, slope=0.5, shrink=0.22, dome=0.2)
    C.part(b, bone, gloss=0.3)
    _register_foot(C, Pc, R * 1.1, pad_col, H * 0.22 if pad_col else 0.0)


# ----------------------------------------------------------------- pati (kurt, kedi: parmak ucunda; ayi: tabanli)

def paw_foot(C, pts, sx, bone, R, claw_len, claw_col, pad_col, toes=4, front=True, dewclaw=True, plantigrade=False,
             heel=None, claw_r=None, spread=1.0, claw_curl=0.7):
    """R: pati yari genisligi. Dort (ya da bes) parmak yastigi onde yay cizer, arkada ana yastik.
    plantigrade (ayi): uzun taban, heel = topuk noktasi (zemin)."""
    F, T, f, s = foot_frame(pts)
    toe_r = R * (0.34 if toes == 4 else 0.27)
    Pc = Vector((F.x, F.y, 0.0)) + f * R * 0.15
    # ana yastik / taban
    if plantigrade:
        hp = Vector(heel) if heel is not None else Pc - f * R * 1.4
        hp.z = 0.0
        C.chain([F, Pc + UPZ * R * 0.5], [R * 0.85, R * 0.75])
        mid = (hp + Pc) * 0.5
        ln = (Pc - hp).length * 0.5 + R * 0.6
        C.ellip(mid + UPZ * R * 0.36, (R * 0.9, ln, R * 0.4))
    else:
        C.chain([F, Pc + UPZ * R * 0.55], [R * 0.78, R * 0.72])
        C.ellip(Pc + UPZ * R * 0.42, (R * 0.8, R * 0.72, R * 0.45))
    b = B()
    if toes == 4:
        lay = [(-1.5, 0.8), (-0.5, 1.0), (0.5, 1.0), (1.5, 0.8)]
        ang_step = 22.0 * spread
    else:
        lay = [(-2, 0.78), (-1, 0.93), (0, 1.0), (1, 0.95), (2, 0.82)]
        ang_step = 17.0 * spread
    for (k, reach) in lay:
        d = _rotz_vec(f, -k * ang_step)
        tc = Pc + d * R * 0.95 * reach + f * R * 0.15
        C.ball(tc + UPZ * toe_r * 0.95, toe_r)
        C.chain([Pc + UPZ * R * 0.5, tc + UPZ * toe_r * 1.05], [toe_r * 1.1, toe_r * 0.95])
        if claw_len > 0:
            cb = tc + d * toe_r * 0.55 + UPZ * toe_r * 1.0
            talon(b, cb, (d - UPZ * 0.35).normalized(), claw_len, claw_r or toe_r * 0.42, claw_col, curl=claw_curl,
                  flat=0.6, sides=8, segs=7)
    if dewclaw and front:
        inner = -s * sx
        base = Vector((F.x, F.y, 0.0)) + inner * R * 0.62 - f * R * 0.15 + UPZ * R * 1.55
        C.ball(base, toe_r * 0.7)
        if claw_len > 0:
            talon(b, base + f * toe_r * 0.3, (f * 0.5 - UPZ).normalized(), claw_len * 0.55, toe_r * 0.3, claw_col, curl=0.6,
                  flat=0.6, sides=7, segs=5)
    if b.bm.faces:
        C.part(b, bone, gloss=0.45)
    else:
        b.bm.free()
    _register_foot(C, Pc, R * (1.6 if plantigrade else 1.15), pad_col, toe_r * 0.9)


# ----------------------------------------------------------------- kus / teropod ayagi

def bird_foot(C, pts, sx, bone, toe_len, toe_r, claw_len, claw_col, spread=26.0, hallux=0.3, sickle=0.0,
              as_parts=None, pad_col=None, claw_r=None):
    """Uc parmak (II ic, III orta, IV dis) + kucuk arka basparmak (hallux). sickle>0: Velociraptor orak pencesi (II yukarda).
    as_parts=(renk): cok kucuk turlerde parmaklar govdeye degil ayri tup parcaya yapilir."""
    F, T, f, s = foot_frame(pts)
    out = s * sx
    B0 = Vector((F.x, F.y, 0.0)) + f * toe_r * 0.4
    b = B()
    skin = B() if as_parts else None
    digits = [('II', -spread, 0.78), ('III', 0.0, 1.0), ('IV', spread * 0.92, 0.82)]
    for nm, ang, k in digits:
        d = (f * math.cos(math.radians(ang)) + out * math.sin(math.radians(ang))).normalized()
        Ld = toe_len * k
        cr = claw_r or toe_r * 0.62
        if nm == 'II' and sickle > 0:
            p0 = B0 + UPZ * toe_r * 1.2 + d * toe_r * 0.2
            p1 = B0 + d * Ld * 0.28 + UPZ * toe_r * 1.7
            p2 = B0 + d * Ld * 0.45 + UPZ * toe_r * 2.3
            pts_ = [p0, p1, p2]
            rr = [toe_r * 1.1, toe_r * 0.95, toe_r * 0.85]
            tip = p2
            cdir = (d * 0.55 + UPZ * 1.0).normalized()
            talon(b, tip - cdir * toe_r * 0.3, cdir, sickle, toe_r * 0.95, claw_col, curl=2.0, flat=0.5,
                  bend=f, sides=8, segs=10, power=0.9)
        else:
            pts_ = [B0 + UPZ * toe_r * 1.15, B0 + d * Ld * 0.35 + UPZ * toe_r * 0.95, B0 + d * Ld * 0.7 + UPZ * toe_r * 0.85,
                    B0 + d * Ld + UPZ * toe_r * 0.7]
            rr = [toe_r * 1.15, toe_r * 1.0, toe_r * 0.9, toe_r * 0.75]
            tip = pts_[-1]
            talon(b, tip - d * toe_r * 0.25 + UPZ * toe_r * 0.1, (d - UPZ * 0.25).normalized(), claw_len * k, cr * (0.9 + 0.1 * k),
                  claw_col, curl=0.75, flat=0.55, sides=8, segs=7)
        if as_parts:
            ell_tube(skin, pts_, rr, rr, as_parts, sides=8)
        else:
            C.chain(pts_, rr)
            for q, r in zip(pts_[1:], rr[1:]):        # parmak bogumlari / yastiklari
                C.ball(q, r * 1.08)
    if hallux > 0:
        inner = -out
        hb = Vector((F.x, F.y, 0.0)) - f * toe_r * 0.4 + inner * toe_r * 0.6 + UPZ * (F.z * 0.35 + toe_r * 1.2)
        hd = (-f * 0.7 + inner * 0.35 - UPZ * 0.45).normalized()
        hl = toe_len * hallux
        hp = [hb, hb + hd * hl * 0.6]
        if as_parts:
            ell_tube(skin, hp, [toe_r * 0.75, toe_r * 0.6], [toe_r * 0.75, toe_r * 0.6], as_parts, sides=7)
        else:
            C.chain(hp, [toe_r * 0.75, toe_r * 0.6])
        talon(b, hp[-1], (hd - UPZ * 0.3).normalized(), claw_len * 0.55, (claw_r or toe_r * 0.62) * 0.7, claw_col, curl=0.7,
              flat=0.6, sides=7, segs=6)
    C.part(b, bone, gloss=0.45)
    if as_parts:
        C.part(skin, bone, gloss=0.0)
    _register_foot(C, B0 + f * toe_len * 0.35, toe_len * 0.75, pad_col, toe_r * 0.8)


# ----------------------------------------------------------------- dev yer tembel hayvani (Megatherium)

def sloth_foot(C, pts, sx, bone, R, claw_len, claw_col, front=True):
    """On: parmak eklemleri/dis kenar uzerinde yurur, dev pencelar ice-geriye katlanmis.
    Arka: tabani ice donuk, dis kenarina basar; uzun topuk, iki buyuk pence one-ice kivrik."""
    F, T, f, s = foot_frame(pts)
    out = s * sx
    b = B()
    if front:
        Pc = Vector((F.x, F.y, 0.0)) + f * R * 0.3 + out * R * 0.15
        C.chain([F, Pc + UPZ * R * 0.65], [R * 0.85, R * 0.8])
        C.ellip(Pc + UPZ * R * 0.5, (R * 0.75, R * 0.95, R * 0.55))
        C.ellip(Pc + out * R * 0.35 + UPZ * R * 0.3, (R * 0.45, R * 0.85, R * 0.32))   # dis kenar (basma yuzu)
        for k, (off, ln) in enumerate(((-0.45, 0.82), (0.0, 1.0), (0.42, 0.88))):
            base = Pc + f * R * 0.75 + out * (-R * 0.25 + off * R * 0.6) + UPZ * R * 0.55
            d = (f * 0.8 - out * 0.45 - UPZ * 0.55).normalized()
            talon(b, base, d, claw_len * ln, R * 0.2, claw_col, curl=2.3, flat=0.45, bend=-f - UPZ * 0.3,
                  sides=9, segs=12, power=0.8, tip=0.08)
        _register_foot(C, Pc + out * R * 0.35, R * 1.0)
    else:
        heel = Vector((F.x, F.y, 0.0)) - f * R * 0.6
        toe = Vector((F.x, F.y, 0.0)) + f * R * 1.5
        mid = (heel + toe) * 0.5
        C.chain([F, mid + UPZ * R * 0.6 + out * R * 0.1], [R * 0.85, R * 0.75])
        # basik ayak, tabani ice bakar: dis kenar zeminde
        phi = math.radians(50)
        za = (UPZ * math.cos(phi) + out * math.sin(phi)).normalized()
        xa = f.cross(za).normalized()
        rot = Matrix((xa, f, za)).transposed().to_quaternion()
        C.ellip(mid + out * R * 0.2 + UPZ * R * 0.5, (R * 0.42, (toe - heel).length * 0.5, R * 0.62), rot=rot)
        C.ball(heel + UPZ * R * 0.45 + out * R * 0.15, R * 0.5)
        for k, (off, ln) in enumerate(((-0.1, 1.0), (0.25, 0.75))):
            base = toe - f * R * 0.15 + out * R * (0.1 + off) + UPZ * R * 0.55
            d = (f * 0.85 - out * 0.4 - UPZ * 0.2).normalized()
            talon(b, base, d, claw_len * ln, R * 0.17, claw_col, curl=1.5, flat=0.45, bend=-out - UPZ * 0.5,
                  sides=9, segs=10, power=0.8, tip=0.1)
        _register_foot(C, mid + out * R * 0.3, R * 1.3)
    C.part(b, bone, gloss=0.4)


# ======================================================================
# Megaloceros kurekli catal boynuz (tek parca kil)

def palmate_antlers(C, roots, S, col_base, col_mid, col_tip, seed=7, bone='Head'):
    """roots: {'L': (x,y,z), 'R': ...} pedikul ust noktasi. Kalin kisa govde + kas catali + on (trez) catal,
    sonra disa-geriye-yukari acilan, hafif cukur ve kivrik genis kurek; kurek arka/dis kenarinda dizi halinde parmaklar."""
    clay = Clay(res=0.0085 * S)
    tips = []
    for side, root in roots.items():
        sx = -1 if side == 'L' else 1
        rng = random.Random(seed + (0 if sx < 0 else 17))
        root = Vector(root)

        def P(x, y, z):
            return root + Vector((sx * x, y, z)) * S

        def jit(v, a=0.03):
            return v * (1.0 + rng.uniform(-a, a))
        # burr (kok halkasi): govdeye oturan pütürlü bilezik
        ax = (P(0.1, -0.02, 0.08) - root).normalized()
        o1 = ax.cross(Vector((0, 1, 0))).normalized()
        o2 = ax.cross(o1).normalized()
        for k in range(10):
            an = k / 10 * math.tau
            clay.ball(root + ax * 0.012 * S + (o1 * math.cos(an) + o2 * math.sin(an)) * 0.048 * S, jit(0.02, 0.25) * S)
        # ana govde (beam)
        beam = [P(0, 0, -0.03), P(0.05, -0.005, 0.03), P(0.15, -0.03, 0.085), P(0.29, -0.06, 0.125), P(0.42, -0.085, 0.15)]
        clay.curve(beam, [0.05 * S, 0.046 * S, 0.042 * S, 0.039 * S, 0.042 * S])
        # kas catali (brow tine): one-disa, ucu hafif yassi kurekcik
        brow = [P(0.045, 0.0, 0.03), P(0.07, 0.11, 0.025), P(0.1, 0.22, 0.06), P(0.115, jit(0.3), 0.13)]
        clay.curve(brow, [0.03 * S, 0.026 * S, 0.02 * S, 0.01 * S])
        fx = (brow[2] - brow[1]).normalized()
        bz = (Vector((0, 0, 1)) - fx * fx.z).normalized()          # kurekcik yuzu yukari
        bxa = fx.cross(bz).normalized()
        clay.ellip(brow[2] - fx * 0.01 * S, (0.034 * S, 0.055 * S, 0.012 * S),
                   rot=Matrix((bxa, fx, bxa.cross(fx))).transposed().to_quaternion())
        tips += [brow[-1], brow[2] + Vector((sx * 0.06, 0.05, 0.01)) * S]
        clay.curve([brow[2], brow[2] + Vector((sx * 0.04, 0.03, 0.0)) * S, brow[2] + Vector((sx * 0.07, 0.06, 0.02)) * S],
                   [0.016 * S, 0.012 * S, 0.006 * S])
        # trez (on) catal: govdenin ortasindan one-yukari
        tz = [P(0.27, -0.05, 0.13), P(0.3, 0.05, 0.2), P(0.31, jit(0.11), 0.31)]
        clay.curve(tz, [0.026 * S, 0.019 * S, 0.008 * S])
        tips.append(tz[-1])
        # kurek cercevesi
        P0 = P(0.4, -0.085, 0.15)
        u = Vector((sx * 1.0, -0.28, 0.3)).normalized()
        w = Vector((0.0, -1.0, 0.55))
        w = (w - u * w.dot(u)).normalized()                # arka-ust kenar yonu
        n = u.cross(w).normalized()
        if n.z < 0:
            n = -n
        Lp = 0.92
        N = 9

        def hw(t):      # (on kenar, arka kenar) yari genislik
            fr = 0.045 + 0.075 * math.sin(math.pi * min(1.0, t * 1.15)) ** 0.8
            bk = 0.05 + 0.27 * math.sin(math.pi * min(1.0, 0.12 + t * 0.92)) ** 0.75
            return fr, bk

        def frame(t):
            tw = math.radians(28) * t              # kurek ucta yukari kivrilir
            ww = w * math.cos(tw) + n * math.sin(tw)
            nn = n * math.cos(tw) - w * math.sin(tw)
            return ww, nn

        def ppos(t, v):
            ww, nn = frame(t)
            return P0 + u * Lp * t * S + ww * v * S + nn * (0.09 * t * t) * S - nn * 0.035 * S * (v / 0.3) ** 2

        for k in range(N):
            t = k / (N - 1)
            fr, bk = hw(t)
            ww, nn = frame(t)
            c = ppos(t, (bk - fr) * 0.5)
            M = Matrix((u, ww, u.cross(ww).normalized())).transposed()
            clay.ellip(c, (Lp / N * 0.95 * S, (fr + bk) * 0.5 * S, 0.02 * S), rot=M.to_quaternion())
        # arka-dis kenar parmaklari (snags)
        nt = 7 + rng.randint(0, 1)
        for k in range(nt):
            t = 0.16 + 0.84 * k / (nt - 1) + rng.uniform(-0.025, 0.025)
            t = min(t, 1.0)
            fr, bk = hw(min(t, 0.98))
            ww, nn = frame(t)
            e = ppos(t, bk * 0.86)
            mid_k = math.sin(math.pi * (0.25 + 0.7 * k / (nt - 1)))
            ln = (0.12 + 0.2 * mid_k) * rng.uniform(0.85, 1.12)
            d = (ww * (1.0 - t * 0.55) + u * (0.15 + t * 0.95) + nn * 0.32).normalized()
            q1 = e + d * ln * 0.5 * S + nn * 0.02 * S
            q2 = e + d * ln * S + nn * 0.05 * S
            clay.curve([e - d * 0.03 * S, q1, q2], [0.034 * S, 0.022 * S, 0.0075 * S])
            tips.append(q2)
        # uc parmaklari
        for k, (dv, ln) in enumerate(((-0.05, 0.2), (0.1, 0.16))):
            ww, nn = frame(1.0)
            e = ppos(1.0, dv)
            d = (u * 0.9 + nn * 0.35 - ww * 0.25 * (k == 0)).normalized()
            q2 = e + d * ln * S
            clay.curve([e - d * 0.04 * S, e + d * ln * 0.5 * S, q2], [0.032 * S, 0.02 * S, 0.007 * S])
            tips.append(q2)
        # on kenar: iki kisa parmak
        for t, ln in ((0.5, 0.12), (0.78, 0.1)):
            fr, bk = hw(t)
            ww, nn = frame(t)
            e = ppos(t, -fr * 0.85)
            d = (-ww * 0.8 + u * 0.45 + nn * 0.35).normalized()
            q2 = e + d * ln * rng.uniform(0.85, 1.15) * S
            clay.curve([e - d * 0.02 * S, e + d * ln * 0.5 * S, q2], [0.026 * S, 0.017 * S, 0.0065 * S])
            tips.append(q2)

    rootc = [Vector(r) for r in roots.values()]

    def col(co, nrm):
        dr = min((co - r).length for r in rootc)
        c = mix(col_base, col_mid, smoothstep(0.03 * S, 0.45 * S, dr))
        dt = min((co - t).length for t in tips)
        c = mix(c, col_tip, smoothstep(0.13 * S, 0.0, dt))
        # oluk/damar: ust yuzde hafif koyu cizgiler
        g = noise.noise(co * (18.0 / S))
        c = mul(c, 0.93 + 0.07 * g)
        return with_alpha(c, 0.0)
    b = B()
    clay.to_part(b, col, target_tris=9000, gloss=0.28)
    C.part(b, bone, gloss=0.28)


# ======================================================================
# Boynuz kilifi / fil disi / kilic dis: Catmull ile yumusatilmis eliptik tup, kok deriye gomulu

def horn_sheath(b, pts, radii, col, flat=1.0, ref=(1, 0, 0), sides=14, gloss=0.4, sub=5):
    """flat<1: yanlardan basik (gergedan boynuzu, kilic dis). ref: basik eksen (genelde dunya x)."""
    p, r = catmull([Vector(q) for q in pts], list(radii), sub=sub)
    ell_tube(b, p, [x * flat for x in r], r, col, sides=sides, ref=Vector(ref), cap=True, cap_start=True)
    b.gloss = max(getattr(b, 'gloss', 0.0), gloss)


def spiral_tusk(b, socket, sx, length, r0, col, down=0.35, out=0.55, up=1.0, twist=0.9, sides=14, steps=14):
    """Mamut disi: soketten asagi-one-disa cikar, sonra yukari ve ice kivrilan sarmal. socket: kok (kafatasi icinde)."""
    socket = Vector(socket)
    pts, rr = [], []
    for i in range(steps + 1):
        t = i / steps
        th = t * math.pi * twist
        y = length * (0.55 * math.sin(th * 0.95) + 0.12 * t)
        x = sx * length * (out * math.sin(th * 0.8) * (1.0 - 0.55 * t * t) + 0.04 * t)
        z = -length * down * math.sin(th * 1.15) + length * up * 0.42 * (1 - math.cos(th * 0.75)) * t
        pts.append(socket + Vector((x, y, z)))
        rr.append(r0 * (1.0 - 0.72 * t ** 1.3) * (1.0 + 0.08 * math.exp(-t * 18)))
    ell_tube(b, pts, rr, rr, col, sides=sides, ref=Vector((1, 0, 0)), cap=True, cap_start=True)
    b.gloss = max(getattr(b, 'gloss', 0.0), 0.5)
    return pts
