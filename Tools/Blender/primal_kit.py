# Primal - Yaratik parca kiti (boynuz, dis, pence, plaka, kurk, tuy) + iskelet ve onizleme yardimcilari.
# Once primal_core, primal_assets, primal_creature exec edilmeli.


def Vq(x, y, z):
    return Vector((x, y, z))


def rotx(deg):
    """Metaball elipsoidi icin X ekseni etrafinda donus (quaternion)."""
    return Matrix.Rotation(math.radians(deg), 4, 'X').to_quaternion()


def roty(deg):
    return Matrix.Rotation(math.radians(deg), 4, 'Y').to_quaternion()


def rotz(deg):
    return Matrix.Rotation(math.radians(deg), 4, 'Z').to_quaternion()


def grad_fn(base, tip, col0, col1, power=1.0):
    base, tip = Vector(base), Vector(tip)
    L = max((tip - base).length, 1e-6)
    return lambda co, n: mix(col0, col1, clamp01((co - base).length / L) ** power)


def horn_part(b, base, tip, r0, col0, col1, bend=(0, 0, 0), sides=10, segs=8, power=0.85, tip_r=0.04):
    """Sivrilen, istege bagli kavisli koni: boynuz, pence, dis, diken."""
    base, tip, bend = Vector(base), Vector(tip), Vector(bend)
    b.gloss = max(getattr(b, 'gloss', 0.0), 0.45)
    pts, radii = [], []
    for i in range(segs + 1):
        t = i / segs
        pts.append(base.lerp(tip, t) + bend * math.sin(math.pi * t * 0.9))
        radii.append(r0 * ((1 - t) ** power) + r0 * tip_r)
    b.tube(pts, radii, sides, grad_fn(base, tip, col0, col1), 0, cap_end=True, cap_start=True)


def catmull(pts, radii, sub=4):
    """Noktalar arasini Catmull-Rom ile yumusatir (koseli kiriklar olmasin)."""
    if len(pts) < 3:
        return pts, radii
    P = [pts[0] * 2 - pts[1]] + pts + [pts[-1] * 2 - pts[-2]]
    out, rr = [], []
    for i in range(1, len(P) - 2):
        for k in range(sub):
            t = k / sub
            p0, p1, p2, p3 = P[i - 1], P[i], P[i + 1], P[i + 2]
            t2, t3 = t * t, t * t * t
            out.append(0.5 * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2 + (-p0 + 3 * p1 - 3 * p2 + p3) * t3))
            rr.append(radii[i - 1] + (radii[i] - radii[i - 1]) * t)
    out.append(pts[-1])
    rr.append(radii[-1])
    return out, rr


def curve_part(b, pts, radii, col, sides=10):
    """Serbest kavisli tup (fil disi, boynuz govdesi, sac/yaprak kolu)."""
    pts = [Vector(p) for p in pts]
    pts, radii = catmull(pts, list(radii))
    b.tube(pts, radii, sides, col, 0, cap_end=True, cap_start=True)


def plate_part(b, base, height, width, thick, col0, col1, lean=0.0, sx=0.0):
    """Sirt plakasi (Stegosaurus): ust kismi sivrilen, yassi yaprak. base zemine (sirta) oturur."""
    base = Vector(base)
    c = base + Vector((sx * height * 0.15, -lean * height * 0.3, height * 0.45))
    verts = b.blob(c, (thick, width * 0.5, height * 0.55), 2, 0.0, 0, col0)
    for v in verts:
        rel = v.co - c
        t = rel.z / (height * 0.55)
        w = 1.0 - 0.75 * max(0.0, t) ** 1.3 if t > 0 else 1.0 - 0.35 * (-t) ** 2
        v.co = c + Vector((rel.x, rel.y * w - lean * rel.z * 0.4, rel.z))
    faces = set(f for v in verts for f in v.link_faces)
    for f in faces:
        for l in f.loops:
            t = clamp01((l.vert.co.z - base.z) / height)
            l[b.cl] = mix(col0, col1, t ** 1.3)


def teeth_row(b, pts, length, r, col, down=(0, 0, -1)):
    d = Vector(down).normalized()
    for p in pts:
        p = Vector(p)
        horn_part(b, p, p + d * length, r, col, col, sides=6, segs=3)


def claws(b, base, fwd, n, spread, length, r, col):
    """Ayak uclarinda pence/tirnak dizisi."""
    base, fwd = Vector(base), Vector(fwd).normalized()
    side = fwd.cross(Vector((0, 0, 1))).normalized()
    for i in range(n):
        o = (i - (n - 1) * 0.5) * spread
        p = base + side * o
        d = (fwd + side * o * 1.5).normalized()
        horn_part(b, p, p + d * length + Vector((0, 0, -length * 0.35)), r, col, mul(col, 0.7), sides=6, segs=4,
                  bend=(0, 0, length * 0.15))


# Kabuk kurkla (Unity PrimalCreatureFur) tamamen kaplanan turler: govde yunu / yele geometri kilidi URETILMEZ.
# Eski fur_patch kilitleri yalniz karin cevresinde yaprak/kozalak gibi sivri kumeler olarak okunuyordu; kurk artik
# _A.png alfa boy haritasi (etek, kambur, tepe, yele) + kabuklarla tum govdede. Kuyruk puskulleri (tuft_part) kalir.
SHELL_COAT = {'Mammoth', 'WoollyRhino', 'Megatherium', 'CaveBear', 'DireWolf'}


def fur_patch(C, bone, center, normal, area, n, length, radius, col_root, col_tip, seed, droop=0.6, spread=0.25):
    """Govdeye dagilmis kurk kumesi (mamut, gergedan, tembel hayvan yunu). Kokler alana titresimli izgara ile esit
    dagilir (rastgele kumelenme / kel bosluk yok); her kok iki genis, yassi kilit verir, kilitler deriye yatar ve
    ust sira alt siranin kokunu orter (kiremit gibi): ayri ayri 'sosis' degil, govdeye bagli yun kitlesi okunur.
    Kilit ucu zemine inmez (_grow_lock: yer siniri). Her kok disaridan iceri isinla deriye oturtulur."""
    if getattr(C, 'name', '') in SHELL_COAT:
        return
    center, normal = Vector(center), Vector(normal).normalized()

    def make(C):
        r = random.Random(seed)
        t1 = normal.cross(Vector((0, 0, 1)))
        if t1.length < 0.1:
            t1 = normal.cross(Vector((0, 1, 0)))
        t1.normalize()
        t2 = normal.cross(t1).normalized()
        # titresimli izgara: alan oranina gore satir/sutun
        ar = max(area[0], 1e-3) / max(area[1], 1e-3)
        cols = max(1, int(round(math.sqrt(n * ar))))
        rows = max(1, int(math.ceil(n / cols)))
        cells = [(i, j) for j in range(rows) for i in range(cols)]
        r.shuffle(cells)
        b = B()
        for k, (i, j) in enumerate(cells[:n]):
            u = ((i + r.uniform(0.15, 0.85)) / cols) * 2.0 - 1.0
            v = ((j + r.uniform(0.15, 0.85)) / rows) * 2.0 - 1.0
            p = center + t1 * (u * area[0]) + t2 * (v * area[1])
            h = C.surf(p + normal * 3.0, -normal, 6.0)
            if h is None:
                continue
            hp, hn = h
            d = (hn * (1 - droop) + Vector((0, 0, -1)) * droop).normalized()
            tuft_part(b, hp - hn * radius * 0.5, d, length * r.uniform(0.8, 1.15), radius * 1.25, col_root, col_tip, n=2,
                      spread=spread * 0.6, seed=seed * 31 + k, curl=0.15)
        C.part(b, bone)
    C.later(make)


def mane(C, pts, bones, length, radius, col_root, col_tip, back=(0, -1, 0), lift=0.7, n=4, spread=0.3, seed=0, xs=(0.0,)):
    """Sirt/boyun yelesi: her nokta icin yukaridan isin atilip deriye oturtulan tutam. pts: (y, yaklasik_z)."""
    if getattr(C, 'name', '') in SHELL_COAT:
        return
    def make(C):
        for k, (y, z) in enumerate(pts):
            b = B()
            for j, x in enumerate(xs):
                h = C.surf((x, y, z + 3.0), (0, 0, -1), 6.0)
                if h is None:
                    continue
                hp, hn = h
                d = (hn * lift + Vector(back) * (1 - lift)).normalized()
                t = k / max(1, len(pts) - 1)
                tuft_part(b, hp - hn * radius * 0.4, d, length(t) if callable(length) else length, radius,
                          col_root, col_tip, n=n, spread=spread, seed=seed + k * 7 + j)
            C.part(b, bones(y) if callable(bones) else bones)
    C.later(make)


def skeleton(C, spine, neck, head_tip, tail=None, legs=None, jaw=None, ears=None, arms=None, trunk=None):
    """Ortak kemik adlari (Unity PrimalCreatureRig ile ayni).
    spine: [hips_start, hips_end, spine_end]; neck: [n0, n1, n2] (Head n2 -> head_tip)
    legs: {'L': (front_pts|None, back_pts), 'R': ...}; pts: 5 nokta (ust, diz, bilek, ayak, uc)."""
    C.bone('Hips', spine[0], spine[1])
    C.bone('Spine', spine[1], spine[2], 'Hips')
    C.bone('Neck1', neck[0], neck[1], 'Spine')
    C.bone('Neck2', neck[1], neck[2], 'Neck1')
    C.bone('Head', neck[2], head_tip, 'Neck2')
    if jaw:
        C.bone('Jaw', jaw[0], jaw[1], 'Head')
    if tail:
        parent = 'Hips'
        for i in range(len(tail) - 1):
            nm = 'Tail%d' % (i + 1)
            C.bone(nm, tail[i], tail[i + 1], parent)
            parent = nm
    if trunk:
        parent = 'Head'
        for i in range(len(trunk) - 1):
            nm = 'Trunk%d' % (i + 1)
            C.bone(nm, trunk[i], trunk[i + 1], parent)
            parent = nm
    for side in ('L', 'R'):
        if ears and side in ears:
            C.bone('Ear_' + side, ears[side][0], ears[side][1], 'Head')
        if arms and side in arms:
            C.bone('Arm_' + side, arms[side][0], arms[side][1], 'Spine')
        if not legs or side not in legs:
            continue
        f, bk = legs[side]
        if f:
            C.bone('UpperArm_' + side, f[0], f[1], 'Spine')
            C.bone('Forearm_' + side, f[1], f[2], 'UpperArm_' + side)
            C.bone('CannonF_' + side, f[2], f[3], 'Forearm_' + side)
            C.bone('HoofF_' + side, f[3], f[4], 'CannonF_' + side)
        C.bone('Thigh_' + side, bk[0], bk[1], 'Hips')
        C.bone('Shin_' + side, bk[1], bk[2], 'Thigh_' + side)
        C.bone('CannonB_' + side, bk[2], bk[3], 'Shin_' + side)
        C.bone('HoofB_' + side, bk[3], bk[4], 'CannonB_' + side)


def mirror_pts(pts, sx):
    return [(sx * abs(p[0]) if p[0] != 0 else 0.0, p[1], p[2]) for p in pts]


def leg_volume(C, pts, radii, joints=True):
    C.chain(pts, radii)
    if joints:
        for i in (1, 2, 3):
            C.ball(pts[i], radii[i] * 1.04)


# ----------------------------------------------------------------- boya yardimcilari

def counter_shade(back, side, belly, z_top=1.0):
    """Klasik hayvan renklenmesi: sirt koyu, yanlar ana renk, karin acik (yuzey normaline gore)."""
    def f(co, n):
        c = mix(side, back, smoothstep(0.15, 0.85, n.z))
        return mix(c, belly, smoothstep(-0.15, -0.7, n.z))
    return f


def spots(co, scale, thresh, seed=0.0):
    """0..1 benek maskesi (Perlin)."""
    v = noise.noise(Vector((co.x * scale + seed, co.y * scale + seed * 0.7, co.z * scale)))
    return smoothstep(thresh, thresh + 0.08, v)


# ----------------------------------------------------------------- onizleme

def preview(name, out_path, eye, target, lens=50, res=(960, 600)):
    """Workbench ile hizli onizleme (Unity'ye gerek kalmadan kontrol)."""
    sc = bpy.context.scene
    ob = bpy.data.objects.get(name + "_Mesh")
    prev_engine = sc.render.engine
    sc.render.engine = 'BLENDER_WORKBENCH'
    sh = sc.display.shading
    sh.light = 'STUDIO'
    sh.color_type = 'VERTEX'
    sh.show_shadows = True
    sh.show_cavity = False
    sc.render.resolution_x, sc.render.resolution_y = res
    sc.render.film_transparent = False
    if sc.world is None:
        sc.world = bpy.data.worlds.new("World")
    cam = bpy.data.objects.get("_PrevCam")
    if cam is None:
        cd = bpy.data.cameras.new("_PrevCam")
        cam = bpy.data.objects.new("_PrevCam", cd)
        work_collection().objects.link(cam)
    cam.data.lens = lens
    cam.location = Vector(eye)
    d = Vector(target) - Vector(eye)
    cam.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
    sc.camera = cam
    sc.render.filepath = out_path
    hidden = []
    for o in bpy.context.scene.objects:
        if o.type == 'MESH' and o != ob and not o.hide_render:
            o.hide_render = True
            hidden.append(o)
    bpy.ops.render.render(write_still=True)
    for o in hidden:
        o.hide_render = False
    sc.render.engine = prev_engine
    return out_path
