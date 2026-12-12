# Primal - Terk edilmis magara (Blender, prosedurel)
# Once primal_core.py ve primal_assets.py exec edilmis olmali.
# Yerel koordinat: z=0 zemin seviyesi (Unity'de arazi bu bolgede z=0'a duzlenir).
# Giris -X tarafinda; tunel kivrilarak buyuk odaya acilir; odanin tavaninda isik bacasi var.

from mathutils.bvhtree import BVHTree
from mathutils import geometry

CAVE_MATS = ('PRIMAL_Solid', 'PRIMAL_Foliage', 'PRIMAL_Glow', 'PRIMAL_Cave', 'PRIMAL_Paint')

MASSIF_SCALE = Vector((42.0, 36.0, 26.0))
TUNNEL = [Vector((-58, -4, 1.0)), Vector((-44, -3, 1.0)), Vector((-32, 1, 0.8)), Vector((-20, 5, 0.6)),
          Vector((-9, 4, 0.8)), Vector((0, 1, 1.0))]
TUNNEL_R = 4.2
TUNNEL_ZS = 1.3
CHAMBER_C = Vector((7, 0, 1.5))
CHAMBER_R = Vector((14.0, 12.0, 8.5))
SHAFT_C = Vector((12, -2, 0))
SHAFT_R = 3.2
SHAFT_DIR = Vector((-0.60, -0.515, 0.62)).normalized()  # Blender yerel: gunese dogru


def _mats(me):
    for mn in CAVE_MATS:
        me.materials.append(get_mat(mn))


def _seg_dist(p, a, b):
    ab = b - a
    t = max(0.0, min(1.0, (p - a).dot(ab) / ab.length_squared))
    return (a + ab * t - p).length, t


def tunnel_dist(p):
    best, bt = 1e9, 0.0
    total = 0.0
    lens = [(TUNNEL[i + 1] - TUNNEL[i]).length for i in range(len(TUNNEL) - 1)]
    L = sum(lens)
    acc = 0.0
    q = Vector((p.x, p.y, (p.z - 1.0) / TUNNEL_ZS + 1.0))
    for i in range(len(TUNNEL) - 1):
        d, t = _seg_dist(q, TUNNEL[i], TUNNEL[i + 1])
        if d < best:
            best, bt = d, (acc + lens[i] * t) / L
        acc += lens[i]
    return best, bt


def chamber_k(p):
    d = p - CHAMBER_C
    return math.sqrt((d.x / CHAMBER_R.x) ** 2 + (d.y / CHAMBER_R.y) ** 2 + (d.z / CHAMBER_R.z) ** 2)


def build_cutters():
    objs = []
    # tunel
    b = B()
    pts = []
    for i in range(len(TUNNEL) - 1):
        for k in range(6):
            pts.append(TUNNEL[i].lerp(TUNNEL[i + 1], k / 6))
    pts.append(TUNNEL[-1])
    radii = [TUNNEL_R * (1.25 if i < 6 else 1.0) for i in range(len(pts))]
    b.tube(pts, radii, 18, (0.1, 0.1, 0.1, 0), 3, cap_end=True, cap_start=True)
    t = b.obj("CutTunnel", 180)
    for v in t.data.vertices:
        v.co.z = (v.co.z - 1.0) * TUNNEL_ZS + 1.0
    t.data.update()
    displace(t, 0.18, 0.9, 11)
    objs.append(t)
    # oda
    b = B()
    b.blob(CHAMBER_C, CHAMBER_R, 4, 0.18, 21, (0.1, 0.1, 0.1, 0), 3, noise_freq=2.2)
    objs.append(b.obj("CutChamber", 180))
    # isik bacasi
    b = B()
    s0 = SHAFT_C + UP * 5
    b.tube([s0, s0 + SHAFT_DIR * 14, s0 + SHAFT_DIR * 30, s0 + SHAFT_DIR * 46],
           [SHAFT_R, SHAFT_R * 1.1, SHAFT_R * 1.4, SHAFT_R * 2.2], 14, (0.1, 0.1, 0.1, 0), 3, cap_end=True, cap_start=True)
    s = b.obj("CutShaft", 180)
    displace(s, 0.4, 0.35, 5)
    objs.append(s)
    return objs


def build_massif():
    b = B()
    b.blob(Vector((0, 0, -4)), MASSIF_SCALE, 5, 0.0, 1, (0.5, 0.5, 0.5, 0), 0)
    ob = b.obj("CaveMassif", 180)
    # kayalik, katmanli dag: buyuk olcek yumru + yatay katman cikintilari
    for v in ob.data.vertices:
        n = v.normal
        p = v.co
        big = noise.fractal(p * 0.035 + Vector((3, 1, 7)), 0.6, 2.0, 4) * 7.0
        ledge = math.sin(p.z * 0.55 + noise.noise(p * 0.08) * 2.5) * 0.5
        side = max(0.0, 1.0 - abs(n.z))
        v.co = p + n * (big + ledge * side)
    # tabani yassilt (zemine otursun)
    for v in ob.data.vertices:
        if v.co.z < -2.0:
            v.co.z = -2.0 + (v.co.z + 2.0) * 0.25
    ob.data.update()
    return ob


def boolean(ob, cutter):
    m = ob.modifiers.new("Bool", 'BOOLEAN')
    m.operation = 'DIFFERENCE'
    m.solver = 'MANIFOLD'  # EXACT, gurultulu dagda ve kivrimli tunelde dagi silebiliyor; MANIFOLD kararli
    m.object = cutter
    apply_mods(ob)


def color_cave(ob):
    me = ob.data
    me.materials.clear()
    _mats(me)
    if "Col" in me.color_attributes:
        me.color_attributes.remove(me.color_attributes["Col"])
    attr = me.color_attributes.new("Col", 'FLOAT_COLOR', 'CORNER')
    me.color_attributes.active_color = attr
    for poly in me.polygons:
        c = poly.center
        n = poly.normal
        td, tt = tunnel_dist(c)
        ck = chamber_k(c)
        s0 = SHAFT_C + UP * 5
        t_ = max(0.0, (c - s0).dot(SHAFT_DIR))
        sd = (c - (s0 + SHAFT_DIR * t_)).length
        interior = td < TUNNEL_R * 1.6 or ck < 1.3 or (sd < SHAFT_R * 2.4 and c.z > 3)
        if interior:
            depth = tt if ck > 1.3 else 1.0
            nz = noise.noise(c * 0.6) * 0.06
            base = mix(P['rock'], hexc('5E5852'), depth)
            if n.z > 0.5:
                base = mix(base, hexc('8A7E70'), 0.35)
            # isik bacasi etrafi yosunlu
            if sd < SHAFT_R * 1.7 and c.z > 2 and ck > 1.0:
                base = mix(base, P['moss_dark'], 0.5)
            col = with_alpha(mul(base, 1.0 + nz), 0.0)
            poly.material_index = 3
        else:
            nz = noise.noise(c * 0.15) * 0.08
            rockc = mix(P['rock_warm'], P['rock'], 0.5 + 0.5 * math.sin(c.z * 0.7))
            grass = max(0.0, min(1.0, (n.z - 0.62) / 0.15))
            col = mix(mul(rockc, 1.0 + nz), mix(P['grass'], P['grass_dark'], 0.5 + nz * 4), grass)
            if 0.35 < n.z <= 0.62:
                col = mix(col, P['moss'], 0.35)
            col = with_alpha(col, 0.0)
            poly.material_index = 0
        for li in poly.loop_indices:
            attr.data[li].color = col


# ---------------------------------------------------------------- resimler
def _ellipse(cx, cy, rx, ry, n=14, rot=0.0):
    pts = []
    for i in range(n):
        a = i / n * math.tau
        x, y = math.cos(a) * rx, math.sin(a) * ry
        pts.append((cx + x * math.cos(rot) - y * math.sin(rot), cy + x * math.sin(rot) + y * math.cos(rot)))
    return pts


def _stroke(x0, y0, x1, y1, w):
    dx, dy = x1 - x0, y1 - y0
    L = math.hypot(dx, dy) or 1
    nx, ny = -dy / L * w, dx / L * w
    return [(x0 + nx, y0 + ny), (x1 + nx, y1 + ny), (x1 - nx, y1 - ny), (x0 - nx, y0 - ny)]


def shape_hand(r):
    polys = [_ellipse(0, 0, 0.2, 0.24, 16)]
    fingers = [(-0.17, 0.2, -0.28, 0.48), (-0.07, 0.25, -0.09, 0.62), (0.04, 0.25, 0.05, 0.66), (0.13, 0.22, 0.19, 0.58),
               (0.18, -0.02, 0.4, 0.16)]
    for f in fingers:
        polys.append(_stroke(f[0], f[1], f[2], f[3], 0.05))
        polys.append(_ellipse(f[2], f[3], 0.05, 0.05, 8))
    return polys


SAUROPOD = [(-1.6, 0.25), (-1.0, 0.45), (-0.5, 0.65), (0.1, 0.75), (0.6, 0.65), (0.9, 0.85), (1.15, 1.35), (1.35, 1.75),
            (1.6, 1.85), (1.62, 1.72), (1.45, 1.62), (1.25, 1.2), (1.05, 0.55), (0.95, 0.2), (0.85, -0.35), (0.7, -0.35),
            (0.6, 0.05), (0.2, 0.0), (0.05, -0.35), (-0.1, -0.35), (-0.15, 0.05), (-0.55, 0.15), (-1.1, 0.2)]
REX = [(-1.3, 0.55), (-0.6, 0.6), (-0.1, 0.7), (0.3, 0.95), (0.55, 1.2), (0.95, 1.25), (1.15, 1.1), (0.95, 0.98),
       (0.7, 0.98), (0.55, 0.85), (0.6, 0.7), (0.45, 0.6), (0.3, 0.45), (0.25, 0.1), (0.35, -0.4), (0.15, -0.4),
       (0.05, 0.05), (-0.1, 0.2), (-0.2, -0.4), (-0.4, -0.4), (-0.3, 0.3), (-0.7, 0.45)]
MAMMOTH = [(-0.9, 0.2), (-0.8, 0.7), (-0.4, 0.95), (0.2, 0.95), (0.6, 0.85), (0.85, 0.6), (0.95, 0.25), (1.1, -0.1),
           (1.3, -0.05), (1.2, -0.25), (0.95, -0.25), (0.75, 0.05), (0.7, -0.5), (0.5, -0.5), (0.45, -0.05),
           (-0.3, -0.05), (-0.35, -0.5), (-0.55, -0.5), (-0.6, 0.0), (-0.85, 0.05)]
DEER = [(-0.7, 0.2), (-0.2, 0.3), (0.35, 0.3), (0.55, 0.55), (0.6, 0.85), (0.75, 0.8), (0.72, 0.55), (0.62, 0.3),
        (0.5, 0.05), (0.5, -0.5), (0.4, -0.5), (0.35, 0.0), (-0.4, 0.0), (-0.45, -0.5), (-0.55, -0.5), (-0.6, 0.05)]


def shape_animal(pts, scale=1.0, flip=False):
    poly = [((-x if flip else x) * scale, y * scale) for (x, y) in pts]
    if flip:
        poly.reverse()
    return [poly]


def shape_hunter(flip=False):
    s = -1 if flip else 1
    polys = [_ellipse(0, 0.62, 0.07, 0.08, 8)]
    polys.append(_stroke(0, 0.55, 0, 0.15, 0.035))
    polys.append(_stroke(0, 0.15, -0.12 * s, -0.25, 0.03))
    polys.append(_stroke(0, 0.15, 0.14 * s, -0.25, 0.03))
    polys.append(_stroke(0, 0.45, 0.2 * s, 0.32, 0.03))
    polys.append(_stroke(-0.35 * s, 0.2, 0.55 * s, 0.6, 0.018))  # mizrak
    return polys


def shape_dots(n, spacing):
    return [_ellipse(i * spacing - n * spacing * 0.5, 0, 0.05, 0.05, 8) for i in range(n)]


def shape_spiral():
    polys = []
    prev = None
    for i in range(40):
        a = i * 0.45
        rr = 0.02 + i * 0.012
        p = (math.cos(a) * rr, math.sin(a) * rr)
        if prev:
            polys.append(_stroke(prev[0], prev[1], p[0], p[1], 0.025))
        prev = p
    return polys


def project_painting(b, bvh, origin, direction, polys, size, color, rot=0.0):
    """Duvara isin at, yuzeyin teget duzlemine 2B sekilleri yerlestir ve duvara oturt."""
    hit = bvh.ray_cast(origin, direction.normalized(), 60.0)
    if hit[0] is None:
        return False
    loc, nrm = hit[0], hit[1]
    if nrm.dot(direction) > 0:
        nrm = -nrm
    ref = UP if abs(nrm.dot(UP)) < 0.9 else Vector((1, 0, 0))
    tx = ref.cross(nrm).normalized()
    ty = nrm.cross(tx).normalized()
    cr, sr = math.cos(rot), math.sin(rot)
    for k, poly in enumerate(polys):
        world = []
        for (x, y) in poly:
            x2, y2 = (x * cr - y * sr) * size, (x * sr + y * cr) * size
            p = loc + tx * x2 + ty * y2
            h2 = bvh.ray_cast(p + nrm * 1.5, -nrm, 4.0)
            if h2[0] is not None:
                p = h2[0]
            world.append(p + nrm * (0.04 + k * 0.002))
        tris = geometry.tessellate_polygon([[Vector((x, y, 0)) for (x, y) in poly]])
        vs = [b.v(w) for w in world]
        for (i0, i1, i2) in tris:
            f = b.face((vs[i0], vs[i1], vs[i2]), color, 4)
            if f is not None:
                f.normal_update()
                if f.normal.dot(nrm) < 0:
                    f.normal_flip()
    return True


def build_paintings(cave_ob):
    me = cave_ob.data
    bm = bmesh.new()
    bm.from_mesh(me)
    bvh = BVHTree.FromBMesh(bm)
    bm.free()
    b = B()
    r = random.Random(77)
    ochre = P['ochre']
    dark = hexc('3A2A22')
    yellow = hexc('C9932E')
    eye = CHAMBER_C + Vector((0, 0, 0.6))
    # buyuk duvar: odanin +Y ve -Y yanlari, arka duvar +X
    jobs = [
        (Vector((0.15, 1, 0.05)), shape_animal(SAUROPOD), 1.9, ochre, 0.0),
        (Vector((0.6, 1, 0.12)), shape_animal(REX, flip=True), 1.5, dark, 0.0),
        (Vector((-0.35, 1, 0.1)), shape_hunter(), 1.6, ochre, 0.0),
        (Vector((-0.5, 1, 0.02)), shape_hunter(), 1.5, ochre, 0.05),
        (Vector((-0.2, 1, 0.3)), shape_dots(7, 0.22), 1.5, ochre, 0.0),
        (Vector((1, 0.15, 0.1)), shape_animal(MAMMOTH), 1.7, dark, 0.0),
        (Vector((1, -0.3, 0.05)), shape_animal(DEER, flip=True), 1.4, ochre, 0.0),
        (Vector((1, 0.5, 0.35)), shape_spiral(), 1.6, yellow, 0.0),
        (Vector((0.3, -1, 0.08)), shape_animal(SAUROPOD, flip=True), 1.6, dark, 0.0),
        (Vector((-0.1, -1, 0.15)), shape_animal(DEER), 1.3, ochre, 0.0),
        (Vector((0.7, -1, 0.0)), shape_hunter(True), 1.5, ochre, 0.0),
    ]
    placed = 0
    for d, polys, size, col, rot in jobs:
        if project_painting(b, bvh, eye, d, polys, size, with_alpha(col, 0.0), rot):
            placed += 1
    # el izleri: girise yakin tunel duvarlarinda ve odada
    for i in range(16):
        if i < 8:
            p0 = TUNNEL[3].lerp(TUNNEL[5], r.random()) + Vector((0, 0, 1.2))
            d = Vector((rnd(r, -0.2, 0.2), r.choice((-1, 1)), rnd(r, 0.0, 0.35)))
        else:
            p0 = eye
            d = Vector((rnd(r, -0.6, 1), rnd(r, -1, 1), rnd(r, -0.05, 0.25)))
        col = ochre if r.random() < 0.7 else (dark if r.random() < 0.5 else yellow)
        if project_painting(b, bvh, p0, d, shape_hand(r), rnd(r, 0.85, 1.05), with_alpha(mul(col, rnd(r, 0.85, 1.1)), 0.0), rnd(r, -0.5, 0.5)):
            placed += 1
    ob = b.obj("CavePaint", 180, mats=CAVE_MATS)
    return ob, placed


# ---------------------------------------------------------------- dekor
def build_decor(cave_ob):
    me = cave_ob.data
    bm = bmesh.new()
    bm.from_mesh(me)
    bvh = BVHTree.FromBMesh(bm)
    bm.free()
    b = B()
    r = random.Random(5)
    stone = lambda co, n: with_alpha(mix(hexc('6E6760'), hexc('9A9188'), max(0.0, min(1.0, co.z / 8.0))), 0.0)
    count = 0
    # sarkitlar: oda ve tunel tavanindan
    for i in range(150):
        if i < 110:
            p = CHAMBER_C + Vector((rnd(r, -0.85, 0.85) * CHAMBER_R.x, rnd(r, -0.85, 0.85) * CHAMBER_R.y, 0))
        else:
            p = TUNNEL[2].lerp(TUNNEL[5], r.random()) + Vector((rnd(r, -2, 2), rnd(r, -2, 2), 0))
        p.z = 1.0
        if (Vector((p.x, p.y)) - Vector((SHAFT_C.x, SHAFT_C.y))).length < SHAFT_R * 2.5:
            continue
        if i < 110 and chamber_k(p) > 0.85:
            continue
        if i >= 110 and tunnel_dist(p)[0] > TUNNEL_R * 0.8:
            continue
        hit = bvh.ray_cast(p, UP, 30)
        if hit[0] is None:
            continue
        top = hit[0]
        L = rnd(r, 0.5, 1.9)
        rad = L * rnd(r, 0.14, 0.22)
        b.lathe(top + UP * 0.3, [(rad, 0.0), (rad * 0.55, -L * 0.5), (0.0, -L)], 7, stone, 3)
        count += 1
    # dikitler: zemin z=0
    for i in range(70):
        p = CHAMBER_C + Vector((rnd(r, -0.9, 0.9) * CHAMBER_R.x, rnd(r, -0.9, 0.9) * CHAMBER_R.y, 0))
        p.z = 0.0
        if chamber_k(Vector((p.x, p.y, 1.0))) > 0.92 and r.random() < 0.8:
            pass
        elif (Vector((p.x, p.y)) - Vector((CHAMBER_C.x, CHAMBER_C.y))).length < 6:
            continue
        L = rnd(r, 0.4, 2.2)
        rad = L * rnd(r, 0.22, 0.32)
        b.lathe(p - UP * 0.2, [(0.0, L), (rad * 0.5, L * 0.55), (rad, 0.0)], 8, stone, 3)
    # kristal kumeleri (isik sacar)
    crystal_spots = []
    for i in range(14):
        a = rnd(r, 0, math.tau)
        p = CHAMBER_C + Vector((math.cos(a) * CHAMBER_R.x * 0.95, math.sin(a) * CHAMBER_R.y * 0.95, 0))
        p.z = 0
        crystal_spots.append(p)
        for k in range(r.randint(3, 6)):
            h = rnd(r, 0.5, 1.8)
            w = h * rnd(r, 0.16, 0.22)
            tilt = Vector((rnd(r, -0.6, 0.6), rnd(r, -0.6, 0.6), 1)).normalized()
            q = UP.rotation_difference(tilt)
            col = mix(P['crystal'], P['shroom_violet'], 0.0 if i % 3 else 0.7)
            rings = b.lathe(Vector((0, 0, 0)), [(0.0, h), (w, h * 0.72), (w, 0.0), (0.0, -0.3)], 6, with_alpha(col, 0.0), 2)
            vs = set()
            for rg in rings:
                vs.update(rg if isinstance(rg, list) else [rg])
            off = p + Vector((rnd(r, -0.4, 0.4), rnd(r, -0.4, 0.4), -0.1))
            for v in vs:
                v.co = q @ v.co + off
    # terk edilmis ates yeri: kararmis kul halkasi, yanik cubuklar, kemikler
    fire = CHAMBER_C + Vector((-4.5, -2.0, 0))
    fire.z = 0.0
    for k in range(9):
        a = k / 9 * math.tau
        b.blob(fire + Vector((math.cos(a) * 1.0, math.sin(a) * 1.0, 0.08)), (0.26, 0.22, 0.17), 1, 0.25, k,
               lambda co, n: with_alpha(mix(hexc('3A3633'), hexc('6B645D'), max(0.0, n.z)), 0.0), 3)
    b.blob(fire + UP * 0.0, (0.85, 0.85, 0.06), 2, 0.1, 3, with_alpha(hexc('2B2826'), 0.0), 3)
    for k in range(4):
        a = k / 4 * math.tau + 0.4
        d = Vector((math.cos(a), math.sin(a), 0))
        b.tube([fire + d * 0.7 + UP * 0.08, fire - d * 0.3 + UP * 0.16], [0.07, 0.05], 6, with_alpha(hexc('2E2420'), 0.0), 3)
    bone = lambda co, n: with_alpha(mix(P['bone_dark'], P['bone'], 0.6), 0.0)
    for k in range(12):
        a = rnd(r, 0, math.tau)
        p = fire + Vector((math.cos(a), math.sin(a), 0)) * rnd(r, 1.6, 4.0)
        d = Vector((math.cos(a + 1.3), math.sin(a + 1.3), 0)) * rnd(r, 0.25, 0.5)
        b.tube([p - d + UP * 0.06, p + d + UP * 0.06], [0.05, 0.05], 6, bone, 0)
        b.blob(p - d + UP * 0.06, (0.09, 0.09, 0.07), 1, 0.0, k, bone, 0)
        b.blob(p + d + UP * 0.06, (0.09, 0.09, 0.07), 1, 0.0, k + 50, bone, 0)
    # kafatasi
    b.blob(fire + Vector((2.6, 1.8, 0.35)), (0.45, 0.32, 0.35), 2, 0.05, 9, bone, 0)
    ob = b.obj("CaveDecor", 70, mats=CAVE_MATS)
    return ob, count


def build_cave():
    clear_work()
    massif = build_massif()
    for c in build_cutters():
        boolean(massif, c)
        bpy.data.objects.remove(c, do_unlink=True)
    color_cave(massif)
    smooth(massif, 66)
    massif.name = "Cave_Rock"
    paint, n_paint = build_paintings(massif)
    paint.name = "Cave_Paintings"
    decor, n_st = build_decor(massif)
    decor.name = "Cave_Decor"
    export_fbx([massif, paint, decor], "Cave")
    tris = sum(len(p.vertices) - 2 for p in massif.data.polygons)
    return "Cave rock tris=%d, resim=%d, sarkit=%d" % (tris, n_paint, n_st)
