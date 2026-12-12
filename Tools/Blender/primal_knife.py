# Primal - cakmaktasi bicak (birinci sahis + kemer). Headless:
#   D:/blender.exe -b --factory-startup --python Tools/Blender/primal_knife.py
# Pivot = sapin avuctaki merkezi; ag?z +Y (Unity +Z ileri), keskin kenarlar +-X, yassi yuz Z.
# Tek malzeme slotu PRIMAL_Actor (vertex renk, alfa 0 = ruzgarsiz).
import os, sys, math, random
HERE = "D:/unity oyun/primal/Tools/Blender"
for f in ("primal_core.py", "primal_assets.py", "primal_actors.py"):
    exec(open(os.path.join(HERE, f), encoding="utf-8").read())

K = {
    'flint': hexc('4F4A47'), 'flint_dark': hexc('2F2B2A'), 'flint_light': hexc('9A938A'), 'flint_edge': hexc('C9C1B2'),
    'cortex': hexc('D9CCB0'), 'wood': hexc('8A5E3A'), 'wood_dark': hexc('5C3C24'), 'bone': hexc('E6D9BC'),
    'bone_dark': hexc('B9A884'), 'sinew': hexc('CDB58A'), 'sinew_dark': hexc('9C8460'), 'leather': hexc('5E3F2A'),
}

HANDLE_LEN = 0.11      # sap boyu
BLADE_LEN = 0.15       # gorunen agiz boyu
Y0 = HANDLE_LEN * 0.5  # agiz baslangici (pivot sap ortasinda)


def clamp01(x):
    return max(0.0, min(1.0, x))


def knife_model():
    b = B()
    rng = random.Random(7)

    # ---------------- agiz: yaprak bicimli, yontulmus (konkoidal kirik izleri)
    nu, nv = 26, 12
    base_y = Y0 - 0.022          # sap icine giren kok
    length = BLADE_LEN + 0.022

    def half_width(u):
        # kok dar (sapa girer), 0.38'de en genis (yaprak), uc sivri ama igne degil
        if u < 0.14:
            return 0.0105 + 0.0045 * (u / 0.14)
        if u < 0.38:
            k = (u - 0.14) / 0.24
            return 0.015 + 0.009 * math.sin(k * math.pi * 0.5)
        k = (u - 0.38) / 0.62
        return max(0.0009, 0.024 * (1.0 - k ** 1.7) * (1.0 - 0.25 * k))

    def half_thick(u):
        return 0.0068 * (1.0 - 0.5 * u ** 1.4)

    # kirik izleri: her yuzde, her kenarda bir dizi sig cukur
    flakes = []
    for side in (1, -1):          # yuz (z yonu)
        for edge in (1, -1):      # kenar (x yonu)
            u = 0.16 + rng.random() * 0.05
            while u < 0.97:
                flakes.append((side, u, edge * (0.62 + rng.random() * 0.22), 0.07 + rng.random() * 0.035, 0.45 + rng.random() * 0.25))
                u += 0.075 + rng.random() * 0.04
        # orta sirt boyunca birkac buyuk iz
        for i in range(3):
            flakes.append((side, 0.3 + i * 0.22 + rng.random() * 0.05, (rng.random() - 0.5) * 0.3, 0.11, 0.25))

    def dent(side, u, v):
        d = 0.0
        for (s, fu, fv, r, depth) in flakes:
            if s != side:
                continue
            du = (u - fu) / r
            dv = (v - fv) / (r * 4.0)
            q = du * du + dv * dv
            if q < 1.0:
                d = max(d, depth * (1.0 - q) ** 2)
        return d

    def flint_col(u, v, d, side):
        edge = abs(v) ** 3
        c = mix(K['flint'], K['flint_dark'], clamp01(d * 1.4))
        c = mix(c, K['flint_light'], clamp01((0.35 - d) * 0.9) * 0.55)
        c = mix(c, K['flint_edge'], clamp01(edge * 1.1) * 0.75)
        # kokte bir parca kabuk (korteks) kalmis
        if side > 0 and u < 0.3 and v > 0.05:
            c = mix(c, K['cortex'], clamp01((0.3 - u) / 0.12) * clamp01((v - 0.05) / 0.2))
        return c

    rows = {1: [], -1: []}
    edge_l, edge_r = [], []
    for i in range(nu + 1):
        u = i / nu
        y = base_y + length * u
        w = half_width(u)
        t = half_thick(u)
        el = b.v(Vector((-w, y, 0.0)))
        er = b.v(Vector((w, y, 0.0)))
        edge_l.append(el); edge_r.append(er)
        for side in (1, -1):
            row = [el]
            for j in range(1, nv):
                v = -1.0 + 2.0 * j / nv
                th = t * (1.0 - abs(v) ** 1.7) * (1.0 - dent(side, u, v))
                row.append(b.v(Vector((v * w, y, side * th))))
            row.append(er)
            rows[side].append(row)

    for side in (1, -1):
        R = rows[side]
        for i in range(nu):
            u = (i + 0.5) / nu
            for j in range(nv):
                v = -1.0 + 2.0 * (j + 0.5) / nv
                d = dent(side, u, v)
                c = flint_col(u, v, d, side)
                quad = (R[i][j], R[i][j + 1], R[i + 1][j + 1], R[i + 1][j])
                if side < 0:
                    quad = tuple(reversed(quad))
                b.face(quad, c)
    # kok kapagi (sap icinde, gorunmez ama kapali olsun)
    top0, bot0 = rows[1][0], rows[-1][0]
    for j in range(nv):
        b.face((top0[j + 1], top0[j], bot0[j], bot0[j + 1]), K['flint_dark'])

    # ---------------- sap: el yapimi agac, hafif kalinlasan; kemik topuz
    n = 8
    path = [Vector((math.sin(i * 1.3) * 0.0012, -Y0 + HANDLE_LEN * i / (n - 1), math.cos(i * 1.7) * 0.0012)) for i in range(n)]
    radii = [0.0195, 0.0205, 0.021, 0.0205, 0.020, 0.0195, 0.0185, 0.018]

    def wood(co, nn):
        k = noise.noise(Vector((co.x * 160, co.y * 18.0, co.z * 160)))
        return mix(K['wood'], K['wood_dark'], clamp01(0.4 + 0.5 * k))
    b.tube(path, radii, 12, wood, 0, cap_end=False, cap_start=False)
    # kemik topuz
    b.blob(Vector((0, -Y0 - 0.008, 0)), (0.024, 0.017, 0.023), 2, 0.05, 4,
           lambda co, nn: mix(K['bone'], K['bone_dark'], clamp01(0.5 - nn.z * 0.5 + nn.y * 0.3)))
    # sapin ust ucu (agzin girdigi yer): kemik bilezik
    b.tube([Vector((0, Y0 - 0.006, 0)), Vector((0, Y0 + 0.004, 0))], [0.0205, 0.017], 12,
           lambda co, nn: mix(K['bone'], K['bone_dark'], 0.3), 0, cap_end=True)

    # ---------------- sinir sargisi: agiz kokunu sapa baglar (capraz sarimlar)
    def band(y, rx, rz, r, col, tilt=0.0, seg=18):
        # kapali halka (torus): sargi serit/sinir, yumusak yuvarlak kesit
        pts = []
        for k in range(seg + 1):
            a = k / seg * math.tau
            pts.append(Vector((math.cos(a) * rx, y + math.sin(a) * tilt, math.sin(a) * rz)))
        b.tube(pts, [r] * len(pts), 6, col, 0, cap_end=False)
    for i in range(6):
        y = Y0 + 0.004 + i * 0.0048
        col = K['sinew'] if i % 3 else K['sinew_dark']
        uu = (y - base_y) / length
        band(y, half_width(uu) + 0.0022, 0.0085 - i * 0.0003, 0.0026, col, 0.0022 if i % 2 else -0.0022)
    for i in range(3):
        band(-0.03 + i * 0.03, 0.0208, 0.0208, 0.0032, K['leather'] if i != 1 else K['sinew_dark'], 0.003)

    ob = actor_obj(b, "Knife")
    import bmesh as _bm
    me = ob.data
    bmx = _bm.new(); bmx.from_mesh(me)
    _bm.ops.remove_doubles(bmx, verts=bmx.verts, dist=0.0002)
    bmx.to_mesh(me); bmx.free()
    smooth(ob, 180)
    path_out = export_fbx([ob], "Knife", ACTOR_DIR)
    tris = sum(len(p.vertices) - 2 for p in ob.data.polygons)
    return ob, path_out, tris


def preview(ob, out_png):
    scn = bpy.context.scene
    scn.render.engine = 'BLENDER_WORKBENCH'
    scn.display.shading.light = 'STUDIO'
    scn.display.shading.color_type = 'VERTEX'
    scn.render.resolution_x, scn.render.resolution_y = 900, 600
    scn.render.film_transparent = False
    cam_data = bpy.data.cameras.new("KCam")
    cam = bpy.data.objects.new("KCam", cam_data)
    scn.collection.objects.link(cam)
    cam.location = Vector((0.2, -0.05, 0.36))
    d = Vector((0.0, 0.05, 0.0)) - cam.location
    cam.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
    cam_data.lens = 50
    scn.camera = cam
    scn.render.filepath = out_png
    bpy.ops.render.render(write_still=True)


clear_work()
ob, p, tris = knife_model()
try:
    preview(ob, "D:/unity oyun/primal/Captures/agents/player/blender_knife.png")
except Exception as e:
    print("preview failed", e)
print("KNIFE_DONE", p, "tris=%d" % tris)
