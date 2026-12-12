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
# Keratin kabuk: toynak, catal toynak yarisi, genis tirnak (fil, gergedan, dinozor toynagi)

def _keratin_col(col, h):
    """Toynak rengi: koronete dogru koyulasan, dikey cizgili keratin."""
    dark = mul(col, 0.72)
    light = mix(col, hexc('8A7A66'), 0.22)

    def f(co, n):
        k = smoothstep(0.15 * h, 1.0 * h, co.z)
        c = mix(light, dark, k)
        st = noise.noise(Vector((co.x * 9.0 / max(h, 0.01), co.y * 9.0 / max(h, 0.01), 0.3)))
        return with_alpha(mul(c, 0.94 + 0.1 * st), 0.0)
    return f


def hoof_shell(b, origin, fwd, outline, h_toe, h_heel, col, lean=0.8, shrink=0.1, rings=6, sole_in=0.93, cap=1.12):
    """Toynak / tirnak kabugu. outline: zemindeki taban konturu [(x, y)] (x yana(+s), y ileri), ustten saat yonu tersine.
    Duvar yuksekligi topuktan (h_heel) uca (h_toe) artar, on duvar geriye yatar (lean * z), ust kenar (koronet) egik.
    Ust kapak deri hacminin icinde kalir. origin zeminde (z=0)."""
    O = Vector(origin)
    f = Vector((fwd[0], fwd[1], 0.0)).normalized()
    s = f.cross(UPZ).normalized()
    n = len(outline)
    ys = [p[1] for p in outline]
    y0, y1 = min(ys), max(ys)
    cx = sum(p[0] for p in outline) / n
    cy = (y0 + y1) * 0.5
    ly = max((y1 - y0) * 0.5, 1e-5)

    def h_at(y):
        return h_heel + (h_toe - h_heel) * smoothstep(0.0, 1.0, (y - y0) / (y1 - y0)) ** 0.85

    colf = _keratin_col(col, h_toe)
    R = []
    levels = [(-1, 0.0)] + [(i, i / (rings - 1)) for i in range(rings)]
    for idx, t in levels:
        ring = []
        for (x, y) in outline:
            dx, dy = x - cx, y - cy
            hz = h_at(y)
            if idx < 0:
                k, z = sole_in, 0.0
            else:
                k = 1.0 - shrink * t ** 1.4
                z = hz * (0.07 + 0.93 * t)
            fr = smoothstep(-0.8, 0.9, dy / ly)
            yy = cy + dy * k - lean * z * (0.3 + 0.7 * fr)
            xx = cx + dx * k
            ring.append(b.v(O + s * xx + f * yy + UPZ * z))
        R.append(ring)
    for i in range(len(R) - 1):
        for k in range(n):
            m = (k + 1) % n
            b.face((R[i][k], R[i][m], R[i + 1][m], R[i + 1][k]), colf)
    hm = (h_toe + h_heel) * 0.5
    top = b.v(O + s * cx + f * (cy - lean * hm * 0.6) + UPZ * h_toe * cap)
    for k in range(n):
        b.face((R[-1][k], R[-1][(k + 1) % n], top), colf)
    bot = b.v(O + s * cx + f * cy + UPZ * h_toe * 0.02)
    for k in range(n):
        b.face((R[0][(k + 1) % n], R[0][k], bot), colf)
    b.gloss = max(getattr(b, 'gloss', 0.0), 0.35)


# eski ad (geri uyum)
def shell(b, origin, fwd, outline, H, col, slope=0.55, shrink=0.18, rings=5, dome=0.3, sole_in=0.92):
    hoof_shell(b, origin, fwd, outline, H, H * 0.8, col, lean=slope, shrink=shrink, rings=rings, sole_in=sole_in, cap=1.0 + dome)


def outline_half_claw(a, L, tip_in=0.8, blunt=0.0, n=24):
    """Catal toynagin dis (+x) yarisi: ic duvar (x~0) duz, dis duvar kavisli, uc yariga dogru doner. a: genislik, L: boy.
    blunt 0 (geyik: sivri) .. 1 (domuz/Entelodon: kut, yuvarlak uc)."""
    out = []
    for i in range(n):
        ph = i / n * math.tau
        x = 0.5 * a * (1.0 + math.cos(ph))
        y = 0.5 * L * math.sin(ph)
        if y > 0:
            u = y / (0.5 * L)
            tipx = a * (0.12 + 0.3 * blunt)
            x += (tipx - x) * tip_in * (1.0 - blunt * 0.45) * u ** (2.2 - blunt * 0.8)
            y *= 1.0 + 0.06 * (1.0 - blunt)
        else:
            u = -y / (0.5 * L)
            x *= 1.0 + 0.06 * u                     # topuk biraz dolgun
        if x < 0.42 * a:                            # ic (yarik) duvari duzlesir
            x = 0.42 * a - (0.42 * a - x) * 0.3
        out.append((x - 0.29 * a, y))
    return out


def outline_claw(a, L, mirror=False, n=20, inner=0.32, tip_in=0.3, blunt=0.0):
    ol = outline_half_claw(a, L, blunt=blunt, n=n)
    if mirror:
        ol = [(-x, y) for (x, y) in reversed(ol)]
    return ol


def outline_hoof(a, L, n=26, notch=0.14):
    """Tek toynak (at): onu genis yuvarlak, topukta iki sislik ve ortada ok (frog) centigi."""
    out = []
    for i in range(n):
        ang = i / n * math.tau
        c, sn = math.cos(ang), math.sin(ang)
        x = a * c
        y = L * 0.5 * sn
        if sn > 0:
            x *= 1.0 + 0.05 * sn                      # on taraf genis
        else:
            x *= 1.0 - 0.1 * (-sn) ** 2
            y += L * notch * math.exp(-((ang - 1.5 * math.pi) / 0.35) ** 2)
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


def _orient(fwd, side=None):
    """Elipsoid donusu: yerel y = fwd, x = yan. (quaternion)"""
    fv = Vector(fwd).normalized()
    sv = Vector(side) if side is not None else fv.cross(UPZ)
    if sv.length < 1e-4:
        sv = Vector((1, 0, 0))
    sv = (sv - fv * sv.dot(fv)).normalized()
    zv = sv.cross(fv).normalized()
    return Matrix((sv, fv, zv)).transposed().to_quaternion()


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
                    band = max(r * 0.1, 0.004)
                    if v.co.z < band * 3.0:
                        dx = v.co.x - c.x
                        dy = v.co.y - c.y
                        if dx * dx + dy * dy < (r * 1.6) ** 2:
                            z = v.co.z
                            if z < band:
                                v.co.z = band * math.exp((z - band) / band)
                            break
            ob.data.update()
            pads = [(c, r, pc, ph) for (c, r, pc, ph) in C._feet if pc is not None]
            if pads and C.paint_fn is not None:
                f0 = C.paint_fn

                def fpaint(co, nn, f0=f0):
                    col = f0(co, nn)
                    for (c, r, pc, ph) in pads:
                        if co.z < ph:
                            dx, dy = co.x - c.x, co.y - c.y
                            if dx * dx + dy * dy < (r * 1.8) ** 2:
                                k = smoothstep(ph, ph * 0.45, co.z) * smoothstep(0.15, -0.5, nn.z)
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


# ======================================================================
# Bacak hacimleri (sosis bacak olmasin: kas karni ustte, eklem cikintilari, arkada tendon)

def hoof_leg(C, pts, radii, hind=False):
    """Toynakli bacak (geyik, at, Entelodon). pts 5 nokta, radii en az 4 (ust, diz/dirsek, bilek/topuk, fetlock)."""
    P = [Vector(p) for p in pts]
    F, T, f, s = foot_frame(pts)
    r0, r1, r2, r3 = radii[:4]
    C.chain([P[0], P[1]], [r0, r1])
    if hind:
        mid = P[1].lerp(P[2], 0.4)
        C.chain([P[1], mid, P[2]], [r1, r1 * 0.74, r2 * 0.95])
        C.ellip(P[1].lerp(P[2], 0.22) - f * r1 * 0.2, (r1 * 0.9, r1 * 1.05, r1 * 1.6),
                rot=_orient(P[1] - P[2], s))                        # incik kasi (gaskin)
        calc = P[2] - f * r2 * 1.25 + UPZ * r2 * 0.75                # topuk kemigi (calcaneus)
        C.chain([P[1].lerp(P[2], 0.35) - f * r1 * 0.6, calc], [r1 * 0.38, r2 * 0.42])   # Asil tendonu
        C.ball(calc, r2 * 0.5)
        C.ball(P[2], r2 * 1.05)
    else:
        mid = P[1].lerp(P[2], 0.38)
        C.chain([P[1], mid, P[2]], [r1, r1 * 0.8, r2 * 0.92])
        C.ball(P[1] - f * r1 * 0.45 + UPZ * r1 * 0.2, r1 * 0.8)      # dirsek (olecranon)
        C.ellip(P[2] + f * r2 * 0.12, (r2 * 1.12, r2 * 0.95, r2 * 1.25))   # on diz (karpus), hafif yassi
    # incik kemigi (cannon): on-arka derin, yandan ince (arkada buku tendonu)
    C.chain([P[2], P[3]], [r2 * 0.78, r3 * 0.82])
    C.chain([P[2] - f * r2 * 0.45, P[3] - f * r3 * 0.6], [r2 * 0.55, r3 * 0.62])


def paw_leg(C, pts, radii, hind=False, plantigrade=False):
    """Pencelilerin bacagi (kedi, kurt, ayi): kasli ust bacak, ince bilek, arkada topuk."""
    P = [Vector(p) for p in pts]
    F, T, f, s = foot_frame(pts)
    r0, r1, r2, r3 = radii[:4]
    C.chain([P[0], P[1]], [r0, r1])
    if hind:
        C.chain([P[1], P[1].lerp(P[2], 0.45), P[2]], [r1, r1 * 0.78, r2])
        C.ellip(P[1].lerp(P[2], 0.25) - f * r1 * 0.25, (r1 * 0.85, r1 * 1.0, r1 * 1.5), rot=_orient(P[1] - P[2], s))
        calc = P[2] - f * r2 * (0.9 if plantigrade else 1.15) + UPZ * r2 * 0.35
        C.chain([P[1].lerp(P[2], 0.4) - f * r1 * 0.55, calc], [r1 * 0.4, r2 * 0.5])
        C.ball(calc, r2 * 0.6)
    else:
        C.chain([P[1], P[1].lerp(P[2], 0.4), P[2]], [r1, r1 * 0.86, r2])
        C.ball(P[1] - f * r1 * 0.5 + UPZ * r1 * 0.15, r1 * 0.72)
    C.ball(P[2], r2 * 1.02)
    C.chain([P[2], P[3]], [r2 * 0.95, r3])


def pillar_leg(C, pts, radii, hind=False):
    """Fil / gergedan / buyuk dinozor bacagi: kalin sutun, dizde hafif sislik, bilekte hafif incelme."""
    P = [Vector(p) for p in pts]
    F, T, f, s = foot_frame(pts)
    r0, r1, r2, r3 = radii[:4]
    C.chain([P[0], P[1]], [r0, r1])
    C.chain([P[1], P[1].lerp(P[2], 0.5), P[2]], [r1, r1 * 0.9, r2])
    C.ball(P[1] + (-f * r1 * 0.25 if not hind else f * r1 * 0.2), r1 * 1.02)
    if hind:
        C.ball(P[2] - f * r2 * 0.55 + UPZ * r2 * 0.25, r2 * 0.72)   # topuk
    C.chain([P[2], P[3]], [r2, r3])


# ======================================================================
# Catal toynak (geyik, Entelodon)

def cloven_foot(C, pts, sx, bone, L, a, H, col, r_past, splay=4.0, gap=0.08, dew=True, dew_h=0.5, dew_len=0.5,
                pig=False, skin_tip=None, heel=None, lean=None):
    """Iki parmakli catal toynak. L: toynak boyu, a: TEK yarinin genisligi, H: uc (on) duvar yuksekligi.
    r_past: bilek-toynak arasi (pastern) yaricapi. pts[4] = toynak ucu (zemin) = HoofX kemik ucu.
    dew: arkada iki kucuk mahmuz (geyik). pig: kut uclu, dik duvarli (Entelodon/domuz)."""
    F, T, f, s = foot_frame(pts)
    blunt = 0.85 if pig else 0.0
    hh = H * (heel if heel is not None else (0.5 if pig else 0.4))
    ln = lean if lean is not None else (0.5 if pig else 0.85)
    Hc = T - f * L * 0.5                                   # toynak taban ortasi
    g = gap * a
    b = B()
    for k in (-1, 1):
        ol = outline_half_claw(a, L, blunt=blunt)
        if k < 0:
            ol = [(-x, y) for (x, y) in reversed(ol)]
        ff = _rotz_vec(f, -k * splay)
        ss = ff.cross(UPZ).normalized()
        org = Hc + s * k * (g * 0.5) - ff * 0.0
        hoof_shell(b, org, ff, ol, H, hh, col, lean=ln, shrink=0.12 if pig else 0.16, rings=6)
        # topuk yastigi (her yarinin arkasinda yumusak sislik)
        C.ball(org - ff * L * 0.4 + ss * k * a * 0.22 + UPZ * hh * 0.95, a * (0.5 if pig else 0.42))
    # koronet (toynak ust kenarini saran deri): egik elipsoid
    top_f = Hc + f * (L * 0.5 - ln * H) + UPZ * H
    top_b = Hc - f * (L * 0.5 + ln * hh * 0.3) + UPZ * hh
    cor_c = (top_f + top_b) * 0.5 - UPZ * H * 0.08
    cdir = top_f - top_b
    wid = 2 * a + g
    C.ellip(cor_c, (wid * 0.41, cdir.length * 0.48, H * 0.27), rot=_orient(cdir, s))
    # pastern -> fetlock
    pm = F.lerp(cor_c, 0.5) + f * r_past * 0.1
    C.chain([F, pm, cor_c + UPZ * H * 0.15], [r_past * 1.0, r_past * 0.92, r_past * 0.95])
    C.ball(F - f * r_past * 0.3, r_past * 1.18)           # fetlock eklemi (arkaya tasan)
    if dew:
        for k in (-1, 1):
            base = F.lerp(cor_c, 0.3) - f * r_past * 1.0 + s * k * r_past * 0.42
            base.z = max(F.z * dew_h, hh * 1.6)
            d = (-f * 0.55 + s * k * 0.12 - UPZ * 1.0).normalized()
            C.ball(base + f * r_past * 0.25 + UPZ * r_past * 0.1, r_past * 0.34)
            talon(b, base - d * a * 0.05, d, L * dew_len * 0.3, a * 0.21, col, curl=0.3, flat=0.85, bend=-f,
                  sides=8, segs=4, power=0.55, tip=0.35)
    C.part(b, bone, gloss=0.35)
    _register_foot(C, Hc, max(L * 0.6, wid * 0.7))


# ======================================================================
# Tek toynak (at / Hipparion: iki kucuk yan parmak)

def horse_foot(C, pts, sx, bone, L, a, H, col, r_past, side_toes=True, lean=0.78):
    F, T, f, s = foot_frame(pts)
    Hc = T - f * L * 0.5
    hh = H * 0.45
    b = B()
    hoof_shell(b, Hc, f, outline_hoof(a, L), H, hh, col, lean=lean, shrink=0.1, rings=6)
    top_f = Hc + f * (L * 0.5 - lean * H) + UPZ * H
    top_b = Hc - f * (L * 0.5 + lean * hh * 0.3) + UPZ * hh
    cor_c = (top_f + top_b) * 0.5 - UPZ * H * 0.08
    cdir = top_f - top_b
    C.ellip(cor_c, (a * 0.98, cdir.length * 0.5, H * 0.3), rot=_orient(cdir, s))
    for k in (-1, 1):                                    # topuk sislikleri
        C.ball(Hc - f * L * 0.38 + s * k * a * 0.45 + UPZ * hh * 0.9, a * 0.42)
    pm = F.lerp(cor_c, 0.5) + f * r_past * 0.1
    C.chain([F, pm, cor_c + UPZ * H * 0.15], [r_past * 1.02, r_past * 0.95, r_past * 1.0])
    C.ball(F - f * r_past * 0.3, r_past * 1.15)
    if side_toes:     # Hipparion: ucu yere degmeyen iki kucuk yan toynak (II, IV)
        for k in (-1, 1):
            top = F - f * r_past * 0.55 + s * k * r_past * 0.62
            tip = Hc - f * L * 0.5 + s * k * a * 0.62
            tip.z = H * 0.75
            C.chain([top, top.lerp(tip, 0.55), top.lerp(tip, 0.85)], [r_past * 0.48, r_past * 0.42, r_past * 0.36])
            d = (tip - top).normalized()
            ol = outline_hoof(a * 0.36, L * 0.42, n=14, notch=0.0)
            org = tip - d * L * 0.05
            # kucuk toynak: dik duran kabuk, yerel taban tip noktasinda
            sub = B()
            hoof_shell(sub, Vector((0, 0, 0)), Vector((0, 1, 0)), ol, H * 0.5, H * 0.32, col, lean=0.5, shrink=0.15, rings=4)
            M = Matrix((s, (f * 0.6 + UPZ * 0.0).normalized(), UPZ)).transposed()
            tilt = Matrix.Rotation(math.radians(-35), 3, s)
            for v in sub.bm.verts:
                v.co = org + tilt @ (M @ v.co)
            _merge_b(b, sub)
    C.part(b, bone, gloss=0.35)
    _register_foot(C, Hc, max(L, 2 * a) * 0.6)


def _clamp_ground(b, z0=0.0):
    """Parca noktalari zeminin altina inmesin (pence/toynak ucu zemine oturur, gomulmez)."""
    for v in b.bm.verts:
        if v.co.z < z0:
            v.co.z = z0


def _skin_ellip(b, C, center, half, rotq, pad_col=None):
    """Govde rengini alan yumusak deri parcasi (cok kucuk turlerde parmak: metaball cozunurlugu yetmez)."""
    verts = b.blob(Vector((0, 0, 0)), half, 2, 0.0, 0, (0.5, 0.5, 0.5, 1.0))
    M = rotq.to_matrix()
    c = Vector(center)
    for v in verts:
        v.co = c + M @ v.co
    faces = set(f for v in verts for f in v.link_faces)
    for f in faces:
        f.normal_update()
        for l in f.loops:
            co, n = l.vert.co, f.normal
            col = C.paint_fn(co, n) if C.paint_fn else (0.5, 0.5, 0.5, 0.0)
            if pad_col is not None and n.z < -0.25:
                col = mix(col, pad_col, smoothstep(-0.25, -0.7, n.z))
            l[b.cl] = with_alpha(col, 0.0)
    return verts


def _merge_b(b, sub):
    """sub B() icerigini b'ye kopyalar (renkler korunur)."""
    me = bpy.data.meshes.new("_tmpm")
    sub.bm.to_mesh(me)
    sub.bm.free()
    b.bm.from_mesh(me)
    bpy.data.meshes.remove(me)
    b.cl = b.bm.loops.layers.float_color.get("Col") or b.cl
    b.gloss = max(getattr(b, 'gloss', 0.0), getattr(sub, 'gloss', 0.0))


# ======================================================================
# Sutun ayak (mamut, gergedan, Glyptodon): yuvarlak taban + on kenarda genis tirnaklar

def column_foot(C, pts, sx, bone, R, H, nails, nail_col, pad_col=None, flare=1.08, oval=1.0, ankle_r=None,
                lobes=0.0, heel=0.0, toe_in=0.0, pad_fwd=0.1):
    """R: taban yaricapi. H: ayak hacmi yuksekligi. nails: [(aci (0=ileri, +=dis), gen, boy, yuk)] R katlari.
    lobes>0: tirnak arkasinda parmak sisligi (gergedan). heel>0: taban arkaya uzar (arka ayak)."""
    F, T, f, s = foot_frame(pts)
    f = _rotz_vec(f, sx * toe_in)
    s = f.cross(UPZ).normalized()
    out = s * sx
    Pc = Vector((F.x, F.y, 0.0)) + f * R * pad_fwd
    ar = ankle_r or R * 0.85
    C.chain([F, Pc + UPZ * H * 0.75], [ar, R * 0.92])
    C.ellip(Pc + UPZ * H * 0.45 - f * R * heel * 0.45, (R * flare, R * flare * oval * (1.0 + heel * 0.45), H * 0.5),
            rot=_orient(f, s))
    b = B()
    for (ang, nw, nl, nh) in nails:
        d = (f * math.cos(math.radians(ang)) + out * math.sin(math.radians(ang))).normalized()
        rim = R * flare * (oval if abs(ang) < 45 else 1.0) * 0.98
        org = Pc + d * (rim - R * nl * 0.55)
        if lobes > 0:
            C.ball(org + d * R * nl * 0.1 + UPZ * R * nh * 0.75, R * lobes)
        hoof_shell(b, org, d, outline_nail(R * nw, R * nl, back=0.6), R * nh, R * nh * 0.75, nail_col, lean=0.35,
                   shrink=0.18, rings=5, cap=1.05)
    C.part(b, bone, gloss=0.3)
    _register_foot(C, Pc, R * flare * 1.05, pad_col, H * 0.2 if pad_col else 0.0)


# eski ad (geri uyum)
def toed_foot(C, pts, sx, bone, R, H, toes, nail_col, pad_col=None, heel=0.0, ankle_r=None, pad_fwd=0.15):
    nails = [(ang, nw, nl, nh) for (ang, reach, tr, (nw, nl, nh)) in toes]
    column_foot(C, pts, sx, bone, R, H, nails, nail_col, pad_col, heel=heel, ankle_r=ankle_r, pad_fwd=pad_fwd)


# ======================================================================
# Parmakli ayak (seratops, stegozor, ankilozor, hadrozor, Protoceratops, Glyptodon)

def digit_foot(C, pts, sx, bone, digits, palm, nail_col, pad_col=None, ankle_r=None, toe_in=0.0, sole_h=None):
    """Belirgin parmakli, toynak/pence uclu ayak.
    palm: (yari gen, yari boy, yukseklik, ileri kaydirma) -> etli taban yastigi.
    digits: [dict(a=aci, L=boy, r=yaricap, nail=('hoof'|'claw'|None), nw, nl, nh, curl)]  (aci: 0 ileri, + dis).
    Parmak tabanlari zemine, tirnak/toynak ucta, parmak ustunde eklem bogumlari."""
    F, T, f, s = foot_frame(pts)
    f = _rotz_vec(f, sx * toe_in)
    s = f.cross(UPZ).normalized()
    out = s * sx
    pw, pl, ph, pf = palm
    Pc = Vector((F.x, F.y, 0.0)) + f * pf
    ar = ankle_r or pw * 0.9
    C.chain([F, Pc + UPZ * ph * 0.8], [ar, pw * 0.85])
    C.ellip(Pc + UPZ * ph * 0.5, (pw, pl, ph * 0.5), rot=_orient(f, s))
    b = B()
    for dg in digits:
        ang = dg['a']
        d = (f * math.cos(math.radians(ang)) + out * math.sin(math.radians(ang))).normalized()
        L, r = dg['L'], dg['r']
        lift = dg.get('lift', 0.0)
        base = Pc + d * pl * 0.45 + UPZ * max(ph * 0.55, r)
        tipc = Pc + d * (pl * 0.45 + L) + UPZ * (r * 0.85 + lift)
        mid = base.lerp(tipc, 0.5) + UPZ * r * 0.15
        C.chain([base, mid, tipc], [r * 1.1, r * 1.0, r * 0.92])
        C.ball(mid + UPZ * r * 0.12, r * 1.06)                 # bogum
        kind = dg.get('nail', 'hoof')
        if kind == 'hoof':
            nw, nl, nh = dg.get('nw', 1.15), dg.get('nl', 1.1), dg.get('nh', 1.0)
            org = tipc + d * r * 0.45
            org.z = lift
            hoof_shell(b, org, d, outline_nail(r * nw, r * nl, back=0.75), r * nh * (1.0 + lift / max(r, 1e-3)),
                       r * nh * 0.6, nail_col, lean=0.45, shrink=0.2, rings=5, cap=1.1)
        elif kind == 'claw':
            cb = tipc + d * r * 0.55 + UPZ * r * 0.25
            talon(b, cb, (d - UPZ * 0.45).normalized(), dg.get('cl', r * 2.0), r * 0.6, nail_col,
                  curl=dg.get('curl', 0.6), flat=0.55, sides=8, segs=6)
    _clamp_ground(b)
    C.part(b, bone, gloss=0.3)
    _register_foot(C, Pc + f * pl * 0.3, max(pw, pl) * 1.3 + max(dg['L'] for dg in digits) * 0.5, pad_col,
                   (sole_h or ph * 0.35) if pad_col else 0.0)


# ======================================================================
# Pati (kedi, kurt: parmak ucunda; ayi: tabanli)

def paw_foot(C, pts, sx, bone, R, claw_len, claw_col, pad_col, toes=4, front=True, dewclaw=True, plantigrade=False,
             heel=None, claw_r=None, spread=1.0, claw_curl=0.7, toe_in=0.0, retract=False):
    """R: pati yari genisligi. Onde yay cizen parmaklar (ayri ayri, aralarinda oluk), arkada ana yastik.
    plantigrade (ayi): uzun taban, heel = topuk noktasi (zemin). retract (kedi): pence kinda, sadece uc gorunur."""
    F, T, f, s = foot_frame(pts)
    f = _rotz_vec(f, sx * toe_in)
    s = f.cross(UPZ).normalized()
    out = s * sx
    toe_r = R * (0.3 if toes == 4 else 0.25)
    Pc = Vector((F.x, F.y, 0.0)) + f * R * 0.2
    if plantigrade:
        hp = Vector(heel) if heel is not None else Pc - f * R * 1.5
        hp.z = 0.0
        mid = (hp + Pc) * 0.5
        ln = (Pc - hp).length * 0.5 + R * 0.55
        C.chain([F, Pc + UPZ * R * 0.55 - f * R * 0.3], [R * 0.8, R * 0.78])
        C.ellip(mid + UPZ * R * 0.4, (R * 0.86, ln, R * 0.42), rot=_orient(f, s))
        C.ellip(hp + f * R * 0.5 + UPZ * R * 0.34, (R * 0.62, R * 0.55, R * 0.34), rot=_orient(f, s))   # topuk
    else:
        C.chain([F, Pc + UPZ * R * 0.62 - f * R * 0.15], [R * 0.74, R * 0.7])
        C.ellip(Pc + UPZ * R * 0.42, (R * 0.78, R * 0.62, R * 0.44), rot=_orient(f, s))
    b = B()
    tb = B()
    as_parts = toe_r < C.res * 3.2
    if toes == 4:
        lay = [(-1.5, 0.82), (-0.5, 1.0), (0.5, 0.98), (1.5, 0.8)]
        ang_step = 21.0 * spread
    else:
        lay = [(-2, 0.74), (-1, 0.95), (0, 1.0), (1, 0.96), (2, 0.84)]
        ang_step = 16.0 * spread
    for (k, reach) in lay:
        d = _rotz_vec(f, -k * ang_step * sx)
        tc = Pc + d * R * (0.88 * reach) + f * R * 0.12
        if toes == 5 and k == -2:
            pass
        tr = toe_r * (0.85 if (toes == 5 and k * sx < -1.5) else 1.0)
        if as_parts:
            _skin_ellip(tb, C, tc + UPZ * tr * 0.8, (tr * 0.92, tr * 1.2, tr * 0.82), _orient(d, None), pad_col)
            C.chain([Pc + UPZ * R * 0.48 + d * R * 0.15, tc + UPZ * tr * 1.0 - d * tr * 0.6], [tr * 0.9, tr * 0.75])
        else:
            C.ellip(tc + UPZ * tr * 0.82, (tr * 0.9, tr * 1.15, tr * 0.85), rot=_orient(d, None))
            C.chain([Pc + UPZ * R * 0.48 + d * R * 0.2, tc + UPZ * tr * 1.05 - d * tr * 0.3], [tr * 0.95, tr * 0.85])
        if claw_len > 0:
            if retract:
                cb = tc + d * tr * 0.7 + UPZ * tr * 0.95
                talon(b, cb, (d - UPZ * 0.9).normalized(), claw_len, claw_r or tr * 0.3, claw_col, curl=0.9,
                      flat=0.55, sides=7, segs=5)
            else:
                cb = tc + d * tr * 0.72 + UPZ * tr * 0.85
                talon(b, cb, (d - UPZ * 0.3).normalized(), claw_len * reach, claw_r or tr * 0.36, claw_col,
                      curl=claw_curl, flat=0.55, sides=8, segs=7)
    if dewclaw and front:
        inner = -out
        base = Vector((F.x, F.y, 0.0)) + inner * R * 0.6 - f * R * 0.05 + UPZ * R * 1.25
        C.ball(base, toe_r * 0.62)
        if claw_len > 0:
            talon(b, base + f * toe_r * 0.35 + UPZ * toe_r * 0.1, (f * 0.6 - UPZ * 0.8).normalized(), claw_len * 0.6,
                  toe_r * 0.25, claw_col, curl=0.8, flat=0.6, sides=7, segs=5)
    _clamp_ground(b)
    if b.bm.faces:
        C.part(b, bone, gloss=0.45)
    else:
        b.bm.free()
    if tb.bm.faces:
        C.part(tb, bone, gloss=0.0)
    else:
        tb.bm.free()
    _register_foot(C, Pc + (f * -R * 0.5 if plantigrade else f * R * 0.2), R * (1.7 if plantigrade else 1.1), pad_col,
                   toe_r * 0.9)


# ======================================================================
# Kus / teropod ayagi

def bird_foot(C, pts, sx, bone, toe_len, toe_r, claw_len, claw_col, spread=24.0, hallux=0.3, sickle=0.0,
              as_parts=None, pad_col=None, claw_r=None, blunt=0.0, pads=True):
    """Uc parmak (II ic, III orta, IV dis) + kucuk arka basparmak (hallux). Parmaklar zemine basar, alttan bogumlu.
    sickle>0: Velociraptor orak pencesi (II yerden kalkik). blunt: buyuk teropodda (T-Rex) kut, toynaksi tirnak.
    as_parts=(renk): cok kucuk turlerde parmaklar govdeye degil ayri tup parcaya yapilir."""
    F, T, f, s = foot_frame(pts)
    out = s * sx
    B0 = Vector((F.x, F.y, 0.0)) + f * toe_r * 0.3
    b = B()
    skin = B() if as_parts else None
    digits = [('II', -spread, 0.74, 3), ('III', 0.0, 1.0, 4), ('IV', spread * 0.95, 0.8, 5)]
    for nm, ang, k, nph in digits:
        d = (f * math.cos(math.radians(ang)) + out * math.sin(math.radians(ang))).normalized()
        Ld = toe_len * k
        cr = (claw_r or toe_r * 0.62) * (0.88 + 0.12 * k)
        if nm == 'II' and sickle > 0:
            p0 = B0 + UPZ * toe_r * 1.25 + d * toe_r * 0.3
            p1 = B0 + d * Ld * 0.32 + UPZ * toe_r * 1.55
            p2 = B0 + d * Ld * 0.5 + UPZ * toe_r * 2.0
            pts_ = [p0, p1, p2]
            rr = [toe_r * 1.1, toe_r * 0.95, toe_r * 0.88]
            cdir = (d * 0.5 + UPZ * 1.0).normalized()
            talon(b, p2 - cdir * toe_r * 0.2 - d * toe_r * 0.15, cdir, sickle, toe_r * 0.9, claw_col, curl=2.3, flat=0.45,
                  bend=d, sides=9, segs=12, power=0.9)
        else:
            # bogumlar: tabandan uca yere yakin, her phalanx altinda yastik
            pts_ = []
            rr = []
            for j in range(nph):
                t = j / (nph - 1)
                rj = toe_r * (1.12 - 0.3 * t)
                pts_.append(B0 + d * Ld * t + UPZ * rj * (1.0 if j else 1.15))
                rr.append(rj)
            tip = pts_[-1]
            if blunt > 0:
                # buyuk teropod: kalin, kut, asagi bakan tirnak (yere degen)
                talon(b, tip + d * rr[-1] * 0.35 - UPZ * rr[-1] * 0.05, (d - UPZ * 0.55).normalized(), claw_len * k,
                      cr * 1.05, claw_col, curl=0.55, flat=0.7, sides=9, segs=6, power=0.7, tip=0.22)
            else:
                talon(b, tip + d * rr[-1] * 0.3 + UPZ * rr[-1] * 0.1, (d - UPZ * 0.3).normalized(), claw_len * k, cr,
                      claw_col, curl=0.85, flat=0.55, sides=8, segs=7)
        if as_parts:
            ell_tube(skin, pts_, rr, [x * 0.9 for x in rr], as_parts, sides=8)
        else:
            C.chain(pts_, rr)
            if pads and nm != 'II' or (nm == 'II' and sickle <= 0):
                for q, r in zip(pts_[1:], rr[1:]):        # parmak yastiklari (alttan bogumlu)
                    C.ellip(q - UPZ * r * 0.15, (r * 1.08, r * 0.95, r * 0.95), rot=_orient(d, None))
    if hallux > 0:
        inner = -out
        hb = Vector((F.x, F.y, 0.0)) - f * toe_r * 0.5 + inner * toe_r * 0.55 + UPZ * (toe_r * 1.6 + F.z * 0.12)
        hd = (-f * 0.75 + inner * 0.35 - UPZ * 0.35).normalized()
        hl = toe_len * hallux
        hp = [hb, hb + hd * hl * 0.6]
        if as_parts:
            ell_tube(skin, hp, [toe_r * 0.7, toe_r * 0.55], [toe_r * 0.7, toe_r * 0.55], as_parts, sides=7)
        else:
            C.chain(hp, [toe_r * 0.72, toe_r * 0.55])
        talon(b, hp[-1], (hd - UPZ * 0.5).normalized(), claw_len * 0.5, (claw_r or toe_r * 0.62) * 0.7, claw_col, curl=0.8,
              flat=0.6, sides=7, segs=6)
    # ayak bilegi -> parmak koku (top) dolgusu
    if not as_parts:
        C.chain([F, B0 + UPZ * toe_r * 1.3], [toe_r * 1.25, toe_r * 1.3])
    else:
        # kucuk turde govde ucu (bilek) parmak kokune parca ile baglanir: kopuk 'kutuk' gorunmesin
        mid = F.lerp(B0 + UPZ * toe_r * 1.2, 0.55) + f * toe_r * 0.2
        ell_tube(skin, [F + UPZ * toe_r * 0.6, mid, B0 + UPZ * toe_r * 1.1 + f * toe_r * 0.4],
                 [toe_r * 1.45, toe_r * 1.35, toe_r * 1.2], [toe_r * 1.3, toe_r * 1.2, toe_r * 1.05], as_parts, sides=8)
    _clamp_ground(b)
    C.part(b, bone, gloss=0.45)
    if as_parts:
        _clamp_ground(skin)
        C.part(skin, bone, gloss=0.0)
    _register_foot(C, B0 + f * toe_len * 0.4, toe_len * 0.8, pad_col, toe_r * 0.8)


# ======================================================================
# Dev yer tembel hayvani (Megatherium)

def sloth_foot(C, pts, sx, bone, R, claw_len, claw_col, front=True):
    """On: el ice donuk, parmak eklemlerinin dis kenari uzerine basar; dev pencelar ice-geriye katlanmis, yere degmez.
    Arka: taban ice bakar, dis kenarina basar; buyuk topuk, buyuk III. parmak pencesi ice kivrik."""
    F, T, f, s = foot_frame(pts)
    out = s * sx
    inn = -out
    b = B()
    if front:
        Pc = Vector((F.x, F.y, 0.0)) + f * R * 0.25 + out * R * 0.1
        C.chain([F, Pc + UPZ * R * 0.7], [R * 0.82, R * 0.8])
        C.ellip(Pc + UPZ * R * 0.55, (R * 0.8, R * 0.95, R * 0.58), rot=_orient(f, s))
        C.ellip(Pc + out * R * 0.3 + UPZ * R * 0.28, (R * 0.5, R * 0.9, R * 0.3), rot=_orient(f, s))    # basma kenari
        # bogumlar: elin on-ust kenarinda uc buyuk parmak kokü
        for k, (off, ln, cr) in enumerate(((-0.42, 0.78, 0.17), (0.0, 1.0, 0.21), (0.42, 0.86, 0.19))):
            kb = Pc + f * R * 0.72 + inn * (off * R * 0.55) + UPZ * R * 0.62
            C.ball(kb, R * 0.26)
            # pence: once one-asagi, sonra ice ve geriye kivrilir (avuc altina katli)
            d = (f * 0.55 + inn * 0.35 - UPZ * 0.75).normalized()
            talon(b, kb + f * R * 0.12, d, claw_len * ln, R * cr, claw_col, curl=2.1, flat=0.42, bend=-f + inn * 0.6,
                  sides=9, segs=12, power=0.75, tip=0.07)
        _register_foot(C, Pc + out * R * 0.3, R * 1.05)
    else:
        heel = Vector((F.x, F.y, 0.0)) - f * R * 0.75
        toe = Vector((F.x, F.y, 0.0)) + f * R * 1.35
        mid = (heel + toe) * 0.5
        C.chain([F, mid + UPZ * R * 0.65 + out * R * 0.1], [R * 0.85, R * 0.78])
        phi = math.radians(45)
        za = (UPZ * math.cos(phi) + inn * math.sin(phi)).normalized()      # taban ice bakar
        xa = f.cross(za).normalized()
        rot = Matrix((xa, f, za)).transposed().to_quaternion()
        C.ellip(mid + out * R * 0.25 + UPZ * R * 0.5, (R * 0.45, (toe - heel).length * 0.5, R * 0.62), rot=rot)
        C.ball(heel + UPZ * R * 0.5 + out * R * 0.15, R * 0.55)            # dev topuk
        for k, (off, ln, cr) in enumerate(((0.1, 1.0, 0.18), (-0.25, 0.62, 0.13))):
            base = toe - f * R * 0.2 + inn * R * off + UPZ * R * 0.6
            C.ball(base, R * 0.22)
            d = (f * 0.7 + inn * 0.4 - UPZ * 0.45).normalized()
            talon(b, base + f * R * 0.1, d, claw_len * ln, R * cr, claw_col, curl=1.5, flat=0.45, bend=inn - UPZ * 0.4,
                  sides=9, segs=10, power=0.8, tip=0.08)
        _register_foot(C, mid + out * R * 0.3, R * 1.3)
    _clamp_ground(b)
    C.part(b, bone, gloss=0.4)

# ======================================================================
# Megaloceros kurekli catal boynuz (tek parca kil)

def palmate_antlers(C, roots, S, col_base, col_mid, col_tip, seed=7, bone='Head', res=None):
    """roots: {'L': (x,y,z), 'R': ...} pedikul ust noktasi (burr). Gercek Megaloceros giganteus duzeni:
    kisa kalin govde (beam) yana-hafif geriye; hemen burr ustunden one uzanan, ucu kucuk kurekli kas catali (brow);
    govde ortasindan one-yukari ikinci catal (bez); sonra yana-geriye-yukari acilan, ustten hafif cukur genis kurek.
    Kuregin arka/dis kenarinda duzensiz araliklarla 6-7 parmak (snag), en uzunlari uca yakin; on kenarda 1-2 kisa parmak.
    S: olcek (1 -> tek taraf ~1.2 m yanal uzanti, toplam acikligi ~2.5 m)."""
    clay = Clay(res=res or 0.0085 * S)
    tips = []
    for side, root in roots.items():
        sx = -1 if side == 'L' else 1
        rng = random.Random(seed + (0 if sx < 0 else 17))
        root = Vector(root)

        def P(x, y, z):
            return root + Vector((sx * x, y, z)) * S

        def V(x, y, z):
            return Vector((sx * x, y, z))

        # burr: govdeye oturan, hafif puturlu bilezik
        ax = V(0.55, -0.1, 0.83).normalized()
        o1 = ax.cross(Vector((0, 1, 0))).normalized()
        o2 = ax.cross(o1).normalized()
        for k in range(12):
            an = k / 12 * math.tau
            clay.ball(root + ax * 0.008 * S + (o1 * math.cos(an) + o2 * math.sin(an)) * 0.045 * S,
                      0.017 * S * (1.0 + rng.uniform(-0.25, 0.25)))
        # ana govde (beam): kalin, yukari-disa kalkip yataya donen
        beam = [P(0, 0, -0.02), P(0.03, 0.0, 0.05), P(0.11, -0.02, 0.11), P(0.22, -0.05, 0.15), P(0.31, -0.08, 0.17)]
        clay.curve(beam, [0.047 * S, 0.044 * S, 0.04 * S, 0.037 * S, 0.04 * S])
        # kas catali (brow tine): one ve hafif disa, alnin uzerinden; ucu kucuk kurekcik + iki uc
        brow = [P(0.03, 0.0, 0.05), P(0.07, 0.1, 0.06), P(0.1, 0.21, 0.06), P(0.12, 0.3, 0.085)]
        clay.curve(brow, [0.03 * S, 0.026 * S, 0.022 * S, 0.016 * S])
        bf = (brow[3] - brow[2]).normalized()
        bside = bf.cross(Vector((0, 0, 1))).normalized()
        clay.ellip(brow[3] + bf * 0.02 * S, (0.042 * S, 0.05 * S, 0.012 * S), rot=_orient(bf, bside))
        for dv, ln in ((-1, 0.09), (1, 0.075)):
            dd = (bf + bside * dv * 0.55 * sx + Vector((0, 0, 0.25))).normalized()
            q0 = brow[3] + bf * 0.03 * S + bside * dv * sx * 0.02 * S
            clay.curve([q0, q0 + dd * ln * 0.55 * S, q0 + dd * ln * S + Vector((0, 0, 0.012)) * S],
                       [0.014 * S, 0.01 * S, 0.004 * S])
            tips.append(q0 + dd * ln * S)
        # bez (ikinci) catal: govdeden one-yukari
        bz = [P(0.17, -0.035, 0.13), P(0.19, 0.06, 0.2), P(0.2, 0.13, 0.29)]
        clay.curve(bz, [0.024 * S, 0.017 * S, 0.006 * S])
        tips.append(bz[-1])

        # ---- kurek cercevesi: U boy (disa-geriye-yukari), W en (arka-ust kenara), N yuzey normali (yukari-one)
        P0 = beam[-1]
        U = V(1.0, -0.38, 0.2).normalized()
        W0 = V(0.0, -1.0, 0.4)
        W = (W0 - U * W0.dot(U)).normalized()
        N = U.cross(W).normalized()
        if N.z < 0:
            N = -N
        Lp = 0.86
        th = 0.017                       # kurek yari kalinligi

        def ant_w(u):                    # on kenar yari genisligi
            return 0.035 + 0.06 * math.sin(math.pi * min(1.0, u * 1.1)) ** 0.9

        def post_w(u):                   # arka kenar yari genisligi
            return 0.045 + 0.24 * math.sin(math.pi * min(1.0, 0.06 + u * 0.9)) ** 0.7

        def fr(u):
            tw = math.radians(22) * u ** 1.2         # uca dogru yukari kivrilir
            ww = W * math.cos(tw) + N * math.sin(tw)
            nn = N * math.cos(tw) - W * math.sin(tw)
            return ww, nn

        def pp(u, v):
            ww, nn = fr(u)
            # cukur yuzey: ortasi asagi, kenarlari yukari; uca dogru yukselir
            return P0 + (U * Lp * u + ww * v + nn * (0.05 * u * u + 0.22 * v * v)) * S

        # dolgu: palm yuzeyine teget yassi elipsoidler
        nu, nv = 13, 7
        for i in range(nu + 1):
            u = i / nu
            a0, p0 = -ant_w(u), post_w(u)
            for j in range(nv + 1):
                v = a0 + (p0 - a0) * j / nv
                ww, nn = fr(u)
                edge = min(j, nv - j) / (nv * 0.5)
                tk = th * (0.75 + 0.5 * (1.0 - u) * 0.6 + 0.25 * edge)
                rr = max(Lp / nu * 0.85, (p0 - a0) / nv * 0.85)
                clay.ellip(pp(u, v), (rr * S, rr * S, tk * S), rot=_orient(U, ww))
        # govde -> kurek gecisi (kalin kok)
        clay.curve([beam[-2], P0, pp(0.12, 0.02)], [0.038 * S, 0.04 * S, 0.034 * S])

        # arka-dis kenar parmaklari (snags): duzensiz aralik, uca dogru uzar, yuzeyden hafif yukari kalkar
        us = [0.2, 0.33, 0.47, 0.6, 0.73, 0.86]
        for k, u in enumerate(us):
            u = u + rng.uniform(-0.03, 0.03)
            ww, nn = fr(u)
            e = pp(u, post_w(u) * 0.9)
            ln = (0.1 + 0.11 * (k / (len(us) - 1)) ** 1.2) * rng.uniform(0.85, 1.15)
            d = (ww * (1.0 - 0.45 * u) + U * (0.25 + 0.75 * u) + nn * 0.35).normalized()
            q1 = e + d * ln * 0.5 * S + nn * 0.012 * S
            q2 = e + d * ln * S + nn * 0.04 * S
            clay.curve([e - d * 0.03 * S, q1, q2], [0.028 * S, 0.018 * S, 0.0055 * S])
            tips.append(q2)
        # uc parmaklari (kuregin en uc kenari)
        for k, (dv, ln) in enumerate(((0.06, 0.16), (-0.03, 0.12))):
            ww, nn = fr(1.0)
            e = pp(1.0, dv)
            d = (U * 0.85 + ww * (0.35 if k == 0 else -0.25) + nn * 0.3).normalized()
            q2 = e + d * ln * S
            clay.curve([e - d * 0.04 * S, e + d * ln * 0.5 * S, q2], [0.028 * S, 0.017 * S, 0.0055 * S])
            tips.append(q2)
        # on kenar: iki kisa parmak (one-yukari)
        for u, ln in ((0.5, 0.09), (0.8, 0.075)):
            ww, nn = fr(u)
            e = pp(u, -ant_w(u) * 0.85)
            d = (-ww * 0.75 + U * 0.5 + nn * 0.45).normalized()
            q2 = e + d * ln * rng.uniform(0.85, 1.15) * S
            clay.curve([e - d * 0.02 * S, e + d * ln * 0.5 * S, q2], [0.022 * S, 0.014 * S, 0.005 * S])
            tips.append(q2)

    rootc = [Vector(r) for r in roots.values()]

    def col(co, nrm):
        dr = min((co - r).length for r in rootc)
        c = mix(col_base, col_mid, smoothstep(0.04 * S, 0.5 * S, dr))
        dt = min((co - t).length for t in tips)
        c = mix(c, col_tip, smoothstep(0.1 * S, 0.0, dt))
        g = noise.noise(co * (16.0 / S))                 # oluk/damar dokusu
        c = mul(c, 0.92 + 0.08 * g)
        c = mix(c, mul(col_base, 0.8), smoothstep(0.035 * S, 0.0, dr) * 0.6)   # burr koyu
        return with_alpha(c, 0.0)
    b = B()
    clay.to_part(b, col, target_tris=9000, gloss=0.25)
    C.part(b, bone, gloss=0.25)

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
