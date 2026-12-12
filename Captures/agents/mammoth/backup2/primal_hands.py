# Primal - birinci sahis eller (viewmodel).
# Kaynak: Tools/Blender/source/Hand_LowPoly.obj (dusuk poligonlu karikatur sol el, iskeletsiz).
# Akis: ice aktar -> kanonik eksen (parmaklar +Y, avuc -Z, bilek orijinde) -> eklem noktalarini
#       geometriden bul -> kisa on kol uzat -> Catmull-Clark (tiknaz, yumusak) -> kurk manset + deri sargi
#       -> iskelet (Forearm > Hand > 5 parmak x 3 + uc kemikleri) + otomatik agirlik -> UV + doku pisirme
#       (numpy, piksel basina: ten, tirnak, eklem kirisikligi, kir, kol killari, kurk, deri) -> FBX.
#       Sag el aynalanarak uretilir (ayni UV, ayni doku).
# Calistirma (arka planda, kendi Blender sureci):
#   D:/blender.exe -b --factory-startup --python Tools/Blender/primal_hands.py
# Cikti: Assets/_Game/Art/Models/Hands/Hand_L.fbx, Hand_R.fbx
#        Assets/_Game/Art/Textures/Hands/Hands_A.png (renk), Hands_N.png (normal)
#        Captures/agents/hands/blender_*.png (onizleme)

import bpy
import bmesh
import math
import os
import sys
import time
import numpy as np
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree

ROOT = "D:/unity oyun/primal"
SRC = ROOT + "/Tools/Blender/source/Hand_LowPoly.obj"
MODEL_DIR = ROOT + "/Assets/_Game/Art/Models/Hands"
TEX_DIR = ROOT + "/Assets/_Game/Art/Textures/Hands"
PREVIEW_DIR = ROOT + "/Captures/agents/hands"

SCALE = 0.5          # kaynak el ~0.44 m -> ~0.22 m (karikatur, gercekten biraz iri)
TEX_SIZE = 2048
FINGERS = ["Index", "Middle", "Ring", "Pinky"]

ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
FAST = "fast" in ARGS          # doku pisirmeyi atla (iskelet/agirlik denemesi)


def log(*a):
    print("[hands]", *a, flush=True)


def smoothstep(a, b, x):
    t = np.clip((x - a) / (b - a), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


# ====================================================================== 1. ice aktar + kanonik eksen
def import_hand():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.wm.obj_import(filepath=SRC)
    ob = bpy.context.selected_objects[0]
    ob.name = "HandSkin"
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    # OBJ (Blender'a gelince): parmaklar -Z, avuc +Y, basparmak -X  (sol el)
    # -> Rx(+90): parmaklar +Y, avuc +Z ; Ry(180): avuc -Z, basparmak +X
    m = Matrix.Rotation(math.radians(180), 4, 'Y') @ Matrix.Rotation(math.radians(90), 4, 'X')
    m = Matrix.Scale(SCALE, 4) @ m
    ob.data.transform(m)
    ob.data.update()
    # bilek halkasinin merkezi orijine
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    ring = {v for e in bm.edges if e.is_boundary for v in e.verts}
    c = sum((v.co for v in ring), Vector()) / len(ring)
    bm.free()
    ob.data.transform(Matrix.Translation(-c))
    ob.data.update()
    return ob


# ====================================================================== 2. eklem noktalari (geometriden)
def find_landmarks(ob):
    """Parmaklar +Y yonunde neredeyse paralel: uc bolgesini X'e gore 4 kumeye ayir, her parmagin
    kesit merkezlerinden (y kutulari) orta hatti cikar, eklemleri bu egri uzerine diz."""
    P = np.array([tuple(v.co) for v in ob.data.vertices])
    hand_len = float(P[:, 1].max())
    web_y = hand_len * 0.615                     # parmak aralarinin (perde) hizasi
    far = np.nonzero(P[:, 1] > hand_len * 0.75)[0]
    # 1B k-ortalama (parmaklar birbirine yakin; bosluk esigi guvenilmez)
    cent = np.array([0.21, 0.03, -0.1, -0.22]) * hand_len
    xs = P[far, 0]
    for _ in range(20):
        lab = np.argmin(np.abs(xs[:, None] - cent[None, :]), axis=1)
        cent = np.array([xs[lab == i].mean() if np.any(lab == i) else cent[i] for i in range(4)])
    clusters = [list(far[lab == i]) for i in range(4)]
    clusters.sort(key=lambda c: -np.mean(P[c, 0]))        # isaret (+X, basparmak yani) -> serce
    cx = [float(np.mean(P[c, 0])) for c in clusters]
    log("finger x", [round(x, 3) for x in cx], "web", round(web_y, 3))
    lm = {"hand_len": hand_len}
    for k, name in enumerate(FINGERS):
        lo = (cx[k] + cx[k + 1]) * 0.5 if k < 3 else cx[k] - 0.03
        hi = (cx[k] + cx[k - 1]) * 0.5 if k > 0 else cx[k] + 0.03
        sel = np.nonzero((P[:, 0] > lo) & (P[:, 0] < hi) & (P[:, 1] > web_y - 0.004))[0]
        tip = P[clusters[k]][np.argmax(P[clusters[k], 1])]
        ys = P[sel, 1]
        bins = np.linspace(ys.min(), ys.max(), 6)
        pts = []
        for i in range(len(bins) - 1):
            s = sel[(ys >= bins[i]) & (ys <= bins[i + 1])]
            if len(s) >= 3:
                pts.append(P[s].mean(axis=0))
        p0 = pts[0]
        d = pts[min(2, len(pts) - 1)] - p0
        d /= np.linalg.norm(d)
        flen = tip[1] - web_y
        mcp = p0 - d * flen * 0.38
        tip_in = np.array([tip[0], tip[1] - 0.006, pts[-1][2]])
        poly = [mcp] + pts + [tip_in]
        lm[name] = _joints_on_poly(poly, (0.0, 0.44, 0.73, 1.0))
    # basparmak: +X tarafinda, isaret parmaginin disinda kalan serbest kisim
    sel = np.nonzero((P[:, 0] > cx[0] + 0.022) & (P[:, 1] > hand_len * 0.3))[0]
    Q = P[sel]
    c = Q.mean(axis=0)
    u, sv, vt = np.linalg.svd(Q - c)
    ax = vt[0] if vt[0][1] > 0 else -vt[0]
    tproj = (Q - c) @ ax
    t_tip = Q[np.argmax(tproj)]
    bins = np.linspace(tproj.min(), tproj.max(), 5)
    tpts = []
    for i in range(len(bins) - 1):
        m = (tproj >= bins[i]) & (tproj <= bins[i + 1])
        if m.sum() >= 3:
            tpts.append(Q[m].mean(axis=0))
    t_mcp = tpts[0] - ax * 0.006
    cmc = np.array([t_mcp[0] * 0.42, hand_len * 0.16, t_mcp[2] * 0.6 - 0.004])
    tip_in = t_tip - ax * 0.005
    tip_in[2] = tpts[-1][2]
    th = _joints_on_poly([t_mcp] + tpts[1:] + [tip_in], (0.0, 0.52, 1.0))
    lm["Thumb"] = [cmc] + th
    return lm


def _joints_on_poly(poly, fracs):
    poly = [np.array(p, dtype=float) for p in poly]
    seg = [np.linalg.norm(poly[i + 1] - poly[i]) for i in range(len(poly) - 1)]
    total = sum(seg)
    out = []
    for f in fracs:
        s = f * total
        acc = 0.0
        for i, L in enumerate(seg):
            if acc + L >= s - 1e-9 or i == len(seg) - 1:
                t = 0.0 if L < 1e-9 else min(1.0, (s - acc) / L)
                out.append(poly[i] + (poly[i + 1] - poly[i]) * t)
                break
            acc += L
    return out


# ====================================================================== 3. on kol
FOREARM_LEN = 0.42     # viewmodel: dirsek tarafi her pozda ekran disinda kalsin


def extend_forearm(ob):
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    ring_edges = [e for e in bm.edges if e.is_boundary]
    rings = [(-0.025, 1.04, 1.05), (-0.07, 1.12, 1.16), (-0.14, 1.22, 1.32),
             (-0.21, 1.27, 1.40), (-0.28, 1.31, 1.45), (-0.35, 1.30, 1.44),
             (-FOREARM_LEN + 0.02, 1.24, 1.38)]
    cur = ring_edges
    base = {v: v.co.copy() for e in ring_edges for v in e.verts}
    c0 = sum(base.values(), Vector()) / len(base)
    cur_map = {v: v for v in base}
    for (y, sx, sz) in rings:
        res = bmesh.ops.extrude_edge_only(bm, edges=cur)
        new_verts = [g for g in res["geom"] if isinstance(g, bmesh.types.BMVert)]
        new_edges = [g for g in res["geom"] if isinstance(g, bmesh.types.BMEdge)]
        new_map = {}
        for nv in new_verts:
            src = min(cur_map.keys(), key=lambda b: (b.co - nv.co).length)
            new_map[nv] = cur_map[src]
        for nv, b in new_map.items():
            p = base[b] - c0
            nv.co = Vector((p.x * sx, y, p.z * sz))
        cur_map = new_map
        cur = [e for e in new_edges if e.is_boundary]
    # kapak
    bmesh.ops.holes_fill(bm, edges=cur, sides=0)
    bm.to_mesh(ob.data)
    bm.free()
    ob.data.update()


# ====================================================================== 4. yumusatma
def smooth_subdivide(ob, levels=2):
    bpy.context.view_layer.objects.active = ob
    md = ob.modifiers.new("Sub", 'SUBSURF')
    md.levels = levels
    md.render_levels = levels
    md.quality = 3
    bpy.ops.object.modifier_apply(modifier=md.name)
    for p in ob.data.polygons:
        p.use_smooth = True


def fatten_fingers(ob, lm, amount=0.0025):
    """Parmaklari biraz tombullastir (karikatur, tiknaz)."""
    me = ob.data
    pts = []
    for n in FINGERS + ["Thumb"]:
        J = lm[n]
        for i in range(len(J) - 1):
            pts.append((Vector(J[i]), Vector(J[i + 1])))
    for v in me.vertices:
        if v.co.y < 0.06:
            continue
        best = 9.0
        for a, b in pts:
            ab = b - a
            t = max(0.0, min(1.0, (v.co - a).dot(ab) / ab.length_squared))
            d = (v.co - (a + ab * t)).length
            best = min(best, d)
        k = max(0.0, 1.0 - best / 0.03)
        v.co += v.normal * amount * k
    me.update()


# ====================================================================== 5. kurk manset + deri sargi
def surface_radius_fn(ob):
    bvh = BVHTree.FromObject(ob, bpy.context.evaluated_depsgraph_get())

    def f(y, theta):
        d = Vector((math.cos(theta), 0.0, math.sin(theta)))
        o = Vector((0.0, y, 0.0))
        hit = bvh.ray_cast(o + d * 0.2, -d, 0.4)
        if hit[0] is None:
            return o + d * 0.05, d
        return hit[0], hit[1]
    return f


def build_cuff(skin):
    """Bilegin gerisinde iki sira tiknaz kurk tutami + bilekte capraz deri sargi."""
    surf = surface_radius_fn(skin)
    surf_skin = surf
    bm = bmesh.new()
    reg = bm.loops.layers.float_color.new("Region")
    rnd = np.random.default_rng(11)

    def blob(center, axis, length, radius, region):
        res = bmesh.ops.create_icosphere(bm, subdivisions=2, radius=1.0)
        q = axis.to_track_quat('Y', 'Z')
        M = Matrix.Translation(center) @ q.to_matrix().to_4x4() @ Matrix.Diagonal((radius, length, radius * 0.8, 1.0))
        for v in res["verts"]:
            co = v.co.copy()
            # damla/tutam: uca dogru incelir
            t = (co.y + 1.0) * 0.5
            co.x *= (1.0 - 0.55 * t * t)
            co.z *= (1.0 - 0.55 * t * t)
            v.co = M @ co
        for f in {f for v in res["verts"] for f in v.link_faces}:
            for l in f.loops:
                l[reg] = region

    FUR = (0.0, 1.0, 0.0, 1.0)
    LEA = (0.0, 0.0, 1.0, 1.0)
    # kurk kol: on kolu saran kalin, topak topak bir post; bilek tarafindaki kenar sivri tutamlara ayrilir
    cols, rows = 48, 14
    y_back, y_front = -0.19, -0.072
    tufts = 9
    phase = rnd.uniform(0, 1, tufts + 1)
    grid = []
    for r in range(rows + 1):
        u = r / rows                                   # 0 dirsek tarafi, 1 bilek tarafi
        ring = []
        for c in range(cols):
            th = c / cols * math.tau
            # tutam ucu: bilek tarafinda aciya gore ileri uzanan sivri saçak
            tt = th / math.tau * tufts
            k = int(tt) % tufts
            f = tt - int(tt)
            spike = (0.5 + 0.5 * math.cos(math.tau * (f - 0.5))) ** 0.9 * (0.7 + 0.6 * phase[k])
            y_end = y_front + 0.03 * spike
            y = y_back + (y_end - y_back) * u
            p, nrm = surf(y, th)
            outward = Vector((nrm.x, 0.0, nrm.z)).normalized()
            lump = 0.5 + 0.5 * math.sin(th * 7.0 + u * 5.0 + phase[k] * 6.0) * math.sin(th * 3.0 - u * 2.0)
            lump2 = 0.5 + 0.5 * math.sin(th * 13.0 + phase[k] * 9.0 + u * 8.0)
            thick = 0.011 + 0.006 * lump + 0.003 * lump2
            # uclarda deriye yatar (kenar gorunmesin), ortada kabarik
            env = min(1.0, u / 0.12) ** 0.7 * (1.0 - u) ** 0.32
            thick *= env
            ring.append(bm.verts.new(p + outward * (0.0012 + thick)))
        grid.append(ring)
    for r in range(rows):
        for c in range(cols):
            f = bm.faces.new((grid[r][c], grid[r][(c + 1) % cols], grid[r + 1][(c + 1) % cols], grid[r + 1][c]))
            for l in f.loops:
                l[reg] = FUR
    # deri sargi: kurkun ustunden bagli (kurk tutamlari sargidan bilege tasar)
    bm.verts.ensure_lookup_table()
    sleeve_bvh = BVHTree.FromBMesh(bm)

    def surf(y, theta):
        d = Vector((math.cos(theta), 0.0, math.sin(theta)))
        o = Vector((0.0, y, 0.0))
        hit = sleeve_bvh.ray_cast(o + d * 0.2, -d, 0.4)
        if hit[0] is None:
            return surf_skin(y, theta)
        n = hit[1] if hit[1].dot(d) > 0 else -hit[1]
        return hit[0], n
    segs = 28
    ring_pts = []
    for i in range(segs):
        th = i / segs * math.tau
        y = -0.112 + 0.009 * math.sin(th)
        p, nrm = surf(y, th)
        ring_pts.append((p, Vector((nrm.x, 0, nrm.z)).normalized(), y))
    sides = 8
    tube_r = 0.0068
    loops = []
    for (p, outw, y) in ring_pts:
        center = p + outw * 0.0035
        ring = []
        for s in range(sides):
            a = s / sides * math.tau
            off = outw * math.cos(a) * tube_r * 0.7 + Vector((0, 1, 0)) * math.sin(a) * tube_r * 1.4
            ring.append(bm.verts.new(center + off))
        loops.append(ring)
    for i in range(segs):
        r0, r1 = loops[i], loops[(i + 1) % segs]
        for s in range(sides):
            f = bm.faces.new((r0[s], r0[(s + 1) % sides], r1[(s + 1) % sides], r1[s]))
            for l in f.loops:
                l[reg] = LEA
    # sargi dugumu (bilegin dis/ust tarafinda) + sarkan iki uc
    top, n_top = surf(-0.118, math.radians(80))
    blob(top + n_top * 0.008, (n_top + Vector((0, -0.4, 0))).normalized(), 0.018, 0.011, LEA)
    blob(top + n_top * 0.006 + Vector((0.006, -0.02, 0)), Vector((0.25, -1, 0.3)).normalized(), 0.032, 0.006, LEA)
    blob(top + n_top * 0.006 + Vector((-0.006, -0.022, 0)), Vector((-0.2, -1, 0.35)).normalized(), 0.028, 0.0055, LEA)

    me = bpy.data.meshes.new("Cuff")
    bm.normal_update()
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new("Cuff", me)
    bpy.context.collection.objects.link(ob)
    for p in me.polygons:
        p.use_smooth = True
    return ob


# ====================================================================== 6. iskelet
def build_armature(lm, name, mirror=False):
    sx = -1.0 if mirror else 1.0

    def V(p):
        return Vector((float(p[0]) * sx, float(p[1]), float(p[2])))

    arm_data = bpy.data.armatures.new(name + "_Arm")
    arm = bpy.data.objects.new(name, arm_data)
    bpy.context.collection.objects.link(arm)
    bpy.context.view_layer.objects.active = arm
    for o in bpy.context.view_layer.objects:
        o.select_set(False)
    arm.select_set(True)
    bpy.ops.object.mode_set(mode='EDIT')
    eb = arm_data.edit_bones

    def bone(n, h, t, parent=None, connect=False, roll_up=Vector((0, 0, 1))):
        b = eb.new(n)
        b.head = h
        b.tail = t
        if (t - h).length < 1e-4:
            b.tail = h + Vector((0, 0.01, 0))
        b.align_roll(roll_up)
        if parent:
            b.parent = parent
            b.use_connect = connect
        return b

    fa = bone("Forearm", Vector((0, -FOREARM_LEN, 0)), Vector((0, 0, 0)))
    mid = V(lm["Middle"][0])
    hand = bone("Hand", Vector((0, 0, 0)), mid, fa)
    for n in ["Thumb"] + FINGERS:
        J = [V(p) for p in lm[n]]
        parent = hand
        for i in range(3):
            b = bone("%s%d" % (n, i + 1), J[i], J[i + 1], parent, connect=i > 0)
            parent = b
        d = (J[3] - J[2]).normalized()
        bone(n + "Tip", J[3], J[3] + d * 0.01, parent, connect=True)
    bpy.ops.object.mode_set(mode='OBJECT')
    return arm


def skin_to(arm, ob):
    for o in bpy.context.view_layer.objects:
        o.select_set(False)
    # uc kemikleri agirlik almasin
    for b in arm.data.bones:
        b.use_deform = not b.name.endswith("Tip")
    ob.select_set(True)
    arm.select_set(True)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.parent_set(type='ARMATURE_AUTO')
    for b in arm.data.bones:
        b.use_deform = True


def weight_cuff(cuff):
    vg = cuff.vertex_groups.new(name="Forearm")
    vg.add(list(range(len(cuff.data.vertices))), 1.0, 'REPLACE')


# ====================================================================== 7. UV + doku
def unwrap(ob):
    me = ob.data
    while me.uv_layers:
        me.uv_layers.remove(me.uv_layers[0])
    me.uv_layers.new(name="UVMap")
    for o in bpy.context.view_layer.objects:
        o.select_set(False)
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(62), island_margin=0.004, area_weight=0.0, correct_aspect=True, scale_to_bounds=False)
    bpy.ops.uv.select_all(action='SELECT')
    try:
        bpy.ops.uv.pack_islands(rotate=True, margin=0.004)
    except Exception as e:
        log("pack", e)
    bpy.ops.object.mode_set(mode='OBJECT')


def _img(name, size, is_float=True, cs='Non-Color'):
    old = bpy.data.images.get(name)
    if old:
        bpy.data.images.remove(old)
    im = bpy.data.images.new(name, size, size, alpha=True, float_buffer=is_float)
    im.colorspace_settings.name = cs
    im.generated_color = (0, 0, 0, 0)
    return im


def _arr(im):
    a = np.empty(im.size[0] * im.size[1] * 4, dtype=np.float32)
    im.pixels.foreach_get(a)
    return a.reshape(im.size[1], im.size[0], 4)


def _dilate(img, cov, it=8):
    img = img.copy()
    cov = cov.astype(np.float32)
    for _ in range(it):
        acc = np.zeros_like(img)
        cnt = np.zeros(cov.shape, np.float32)
        for dy, dx in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            acc += np.roll(np.roll(img * cov[..., None], dy, 0), dx, 1)
            cnt += np.roll(np.roll(cov, dy, 0), dx, 1)
        fill = (cov == 0) & (cnt > 0)
        img[fill] = acc[fill] / cnt[fill][:, None]
        cov = np.where(fill, 1.0, cov)
    return img, cov > 0


def bake_maps(ob, size):
    sc = bpy.context.scene
    sc.render.engine = 'CYCLES'
    sc.cycles.device = 'CPU'
    sc.render.bake.target = 'IMAGE_TEXTURES'
    if sc.world is None:
        sc.world = bpy.data.worlds.new("World")
    sc.world.light_settings.distance = 0.04
    mat = bpy.data.materials.new("HandBake")
    mat.use_nodes = True
    N = mat.node_tree.nodes
    L = mat.node_tree.links
    for nd in list(N):
        N.remove(nd)
    out = N.new('ShaderNodeOutputMaterial')
    tc = N.new('ShaderNodeTexCoord')
    geo = N.new('ShaderNodeNewGeometry')
    reg = N.new('ShaderNodeAttribute')
    reg.attribute_name = "Region"
    em = N.new('ShaderNodeEmission')
    bsdf = N.new('ShaderNodeBsdfDiffuse')
    tex = N.new('ShaderNodeTexImage')
    N.active = tex
    ob.data.materials.clear()
    ob.data.materials.append(mat)
    for o in bpy.context.view_layer.objects:
        o.select_set(False)
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob

    def emit(sock, im):
        tex.image = im
        for l in list(out.inputs['Surface'].links):
            L.remove(l)
        for l in list(em.inputs['Color'].links):
            L.remove(l)
        L.new(sock, em.inputs['Color'])
        L.new(em.outputs[0], out.inputs['Surface'])
        sc.cycles.samples = 1
        bpy.ops.object.bake(type='EMIT', margin=4, margin_type='EXTEND', use_clear=True)
        return _arr(im)

    P = emit(tc.outputs['Object'], _img("_P", size))
    Nn = emit(geo.outputs['Normal'], _img("_N", size))
    R = emit(reg.outputs['Color'], _img("_R", size))
    ao_im = _img("_AO", size // 2)
    tex.image = ao_im
    for l in list(out.inputs['Surface'].links):
        L.remove(l)
    L.new(bsdf.outputs[0], out.inputs['Surface'])
    sc.cycles.samples = 48
    bpy.ops.object.bake(type='AO', margin=6, margin_type='EXTEND', use_clear=True)
    AO = _arr(ao_im)
    ob.data.materials.clear()
    bpy.data.materials.remove(mat)
    return P, Nn, R, AO


# ---- numpy gurultu
def _hash(ix, iy, iz):
    h = (ix.astype(np.int64) * 73856093) ^ (iy.astype(np.int64) * 19349663) ^ (iz.astype(np.int64) * 83492791)
    h = (h ^ (h >> 13)) * 1274126177
    h = h ^ (h >> 16)
    return (h & 0xFFFF).astype(np.float32) / 65535.0


def vnoise(p, freq):
    q = p * freq
    i = np.floor(q)
    f = q - i
    f = f * f * (3 - 2 * f)
    ix, iy, iz = i[..., 0], i[..., 1], i[..., 2]
    out = 0.0
    for dx in (0, 1):
        wx = f[..., 0] if dx else 1 - f[..., 0]
        for dy in (0, 1):
            wy = f[..., 1] if dy else 1 - f[..., 1]
            for dz in (0, 1):
                wz = f[..., 2] if dz else 1 - f[..., 2]
                out = out + _hash(ix + dx, iy + dy, iz + dz) * wx * wy * wz
    return out


def fbm(p, freq, octaves=4, gain=0.5):
    s, a, norm = 0.0, 1.0, 0.0
    for o in range(octaves):
        s = s + vnoise(p + o * 17.3, freq * (2.0 ** o)) * a
        norm += a
        a *= gain
    return s / norm


def lin(c):
    c = np.array(c, dtype=np.float32)
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


def to_srgb(x):
    x = np.clip(x, 0.0, 1.0)
    return np.where(x <= 0.0031308, x * 12.92, 1.055 * np.power(x, 1.0 / 2.4) - 0.055)


def seg_param(p, a, b):
    ab = b - a
    t = np.clip(((p - a) @ ab) / max(1e-9, ab @ ab), 0.0, 1.0)
    q = a + t[:, None] * ab
    return t, np.linalg.norm(p - q, axis=1), q


def paint(P, Nn, R, AO, lm, size, meters_per_uv):
    """Piksel basina renk + yukseklik. Donus: albedo (dogrusal RGB), yukseklik (m)."""
    cov = P[..., 3] > 0.5
    ys, xs = np.nonzero(cov)
    p = P[ys, xs, :3].astype(np.float32)
    n = Nn[ys, xs, :3].astype(np.float32)
    n /= np.maximum(1e-6, np.linalg.norm(n, axis=1))[:, None]
    reg = R[ys, xs, :3]
    fur = np.clip(reg[:, 1], 0, 1)
    lea = np.clip(reg[:, 2], 0, 1)
    skin = np.clip(1.0 - fur - lea, 0, 1)
    cnt = len(p)
    h = np.zeros(cnt, np.float32)

    # ---------------------------------------------------- ten
    base = lin([0.80, 0.55, 0.41])
    palm_c = lin([0.88, 0.66, 0.53])
    red_c = lin([0.82, 0.44, 0.36])
    dirt_c = lin([0.36, 0.25, 0.16])
    back = np.clip(n[:, 2], -1, 1)                       # +Z = el ustu, -Z = avuc
    hand_zone = smoothstep(-0.03, 0.02, p[:, 1])         # bilekten ileri
    palm_k = smoothstep(0.15, 0.65, -back) * hand_zone
    lo = fbm(p, 18.0, 3)
    col = base[None, :] * (0.92 + 0.16 * lo[:, None])
    col = col * (1 - palm_k[:, None]) + palm_c[None, :] * palm_k[:, None]

    # parmak bolumleri: eklem kizarikligi, eklem kirisikliklari, tirnak, parmak ucu
    nail = np.zeros(cnt, np.float32)
    redness = np.zeros(cnt, np.float32)
    crease = np.zeros(cnt, np.float32)
    nail_edge = np.zeros(cnt, np.float32)
    for name in FINGERS + ["Thumb"]:
        J = [np.array(j, np.float32) for j in lm[name]]
        first = 1 if name == "Thumb" else 0
        L_total = sum(np.linalg.norm(J[i + 1] - J[i]) for i in range(first, 3))
        rad = 0.0105 if name != "Pinky" else 0.009
        if name == "Thumb":
            rad = 0.0125
        for ji in range(first, 3):
            a, b = J[ji], J[ji + 1]
            t, d, q = seg_param(p, a, b)
            seg_l = np.linalg.norm(b - a)
            near = smoothstep(rad * 2.0, rad * 1.0, d)
            axis = (b - a) / seg_l
            s = t * seg_l                                      # eklemden uzaklik (m)
            # eklem ustu (el sirti tarafi): kirisik cizgileri + kizariklik
            if ji > first or name != "Thumb":
                jt = np.abs(s)
                k_line = np.zeros(cnt, np.float32)
                for off in (-0.0035, 0.0, 0.0035):
                    k_line += np.exp(-((s - 0.004 - off) / 0.0009) ** 2) * (1.0 - abs(off) / 0.007)
                side = smoothstep(0.0, 0.6, back) * near
                crease = np.maximum(crease, k_line * side * (1.0 if ji > 0 else 0.6))
                redness = np.maximum(redness, np.exp(-(jt / 0.008) ** 2) * side)
                # avuc tarafi: eklem cizgisi tek, derin
                pside = smoothstep(0.1, 0.6, -back) * near
                crease = np.maximum(crease, np.exp(-((s - 0.001) / 0.0011) ** 2) * pside * 0.8)
            if ji == 2:
                # tirnak: uc bolumun sirt tarafi, ucun %55'i
                tail = seg_l * 0.55
                along = smoothstep(seg_l - tail, seg_l - tail + 0.002, s) * smoothstep(seg_l + 0.004, seg_l - 0.0005, s)
                v = p - q
                lateral = np.abs(v @ np.cross(axis, np.array([0, 0, 1], np.float32)) / max(1e-6, np.linalg.norm(np.cross(axis, [0, 0, 1]))))
                top = smoothstep(0.25, 0.55, (v / np.maximum(1e-6, np.linalg.norm(v, axis=1))[:, None]) @ np.array([0, 0, 1], np.float32))
                if name == "Thumb":
                    top = smoothstep(0.1, 0.45, back)
                wide = smoothstep(rad * 0.85, rad * 0.55, lateral)
                m = along * top * wide * near
                nail = np.maximum(nail, m)
                nail_edge = np.maximum(nail_edge, m * smoothstep(seg_l - 0.003, seg_l + 0.002, s))
                # parmak ucu pembe + kirli
                redness = np.maximum(redness, smoothstep(seg_l - 0.012, seg_l, s) * near * 0.6)
    col = col * (1 - 0.45 * redness[:, None]) + red_c[None, :] * (0.45 * redness[:, None])

    # kir: catlak/kivrim, avuc, parmak uclari, lekeler
    blot = fbm(p + 3.1, 45.0, 4)
    dirt = smoothstep(0.55, 0.78, blot) * 0.35 + crease * 0.5 + palm_k * smoothstep(0.5, 0.7, fbm(p, 70.0, 3)) * 0.35
    dirt = np.clip(dirt, 0, 0.75) * skin
    col = col * (1 - dirt[:, None] * 0.55) + dirt_c[None, :] * (dirt[:, None] * 0.55)
    h -= crease * 0.00035 * skin

    # tirnak: acik krem, kenari kirli
    nail_c = lin([0.93, 0.80, 0.70])
    nm = np.clip(nail * skin, 0, 1)
    nail_col = nail_c[None, :] * (0.94 + 0.1 * fbm(p, 220.0, 2))[:, None]
    nail_col = nail_col * (1 - nail_edge[:, None] * 0.7) + dirt_c[None, :] * (nail_edge[:, None] * 0.7)
    col = col * (1 - nm[:, None]) + nail_col * nm[:, None]
    h += smoothstep(0.0, 0.35, nm) * 0.0005

    # on kol killari: sirt/dis taraf, bilekten geriye; ince koyu cizgiler (kola paralel)
    arm_zone = smoothstep(0.02, -0.03, p[:, 1]) * smoothstep(-0.25, 0.4, n[:, 2] + 0.3 * np.abs(n[:, 0]))
    ph = p * np.array([1.0, 0.12, 1.0], np.float32)
    strand = smoothstep(0.62, 0.8, vnoise(ph + 5.0, 420.0)) * smoothstep(0.4, 0.7, fbm(p, 30.0, 2))
    hair = strand * arm_zone * skin
    col = col * (1 - hair[:, None] * 0.55) + lin([0.28, 0.17, 0.10])[None, :] * (hair[:, None] * 0.55)
    h += hair * 0.00012
    # el sirti da hafif killi
    hb = smoothstep(0.62, 0.82, vnoise(p * np.array([1.0, 0.18, 1.0], np.float32) + 9.0, 520.0)) * smoothstep(0.3, 0.8, back) * smoothstep(0.12, 0.02, p[:, 1]) * hand_zone * skin
    col = col * (1 - hb[:, None] * 0.3) + lin([0.32, 0.2, 0.12])[None, :] * (hb[:, None] * 0.3)

    # gozenek / ince deri
    h += (fbm(p, 900.0, 2) - 0.5) * 0.00008 * skin
    h += (fbm(p, 160.0, 3) - 0.5) * 0.00018 * skin

    # ---------------------------------------------------- kurk (tutamlar)
    fur_dark = lin([0.30, 0.19, 0.11])
    fur_lite = lin([0.62, 0.45, 0.28])
    fs = p * np.array([1.0, 0.10, 1.0], np.float32)
    s1 = vnoise(fs + 1.7, 380.0)
    s2 = vnoise(fs + 8.1, 190.0)
    streak = np.clip(0.6 * s1 + 0.4 * s2, 0, 1)
    tone = fbm(p, 25.0, 3)
    fc = fur_dark[None, :] * (1 - streak[:, None]) + fur_lite[None, :] * streak[:, None]
    fc *= (0.85 + 0.3 * tone)[:, None]
    col = col * (1 - fur[:, None]) + fc * fur[:, None]
    h += (streak - 0.5) * 0.0012 * fur

    # ---------------------------------------------------- deri sargi
    lea_c = lin([0.40, 0.24, 0.13])
    grain = fbm(p, 300.0, 3)
    wear = smoothstep(0.55, 0.75, fbm(p, 60.0, 3))
    lc = lea_c[None, :] * (0.8 + 0.35 * grain)[:, None]
    lc = lc * (1 - wear[:, None] * 0.35) + lin([0.62, 0.45, 0.3])[None, :] * (wear[:, None] * 0.35)
    col = col * (1 - lea[:, None]) + lc * lea[:, None]
    h += (grain - 0.5) * 0.00025 * lea

    # ortam kapanmasi
    ao = AO[..., 0]
    ao_full = np.repeat(np.repeat(ao, size // ao.shape[0], 0), size // ao.shape[1], 1) if ao.shape[0] != size else ao
    a = ao_full[ys, xs]
    col *= (0.45 + 0.55 * np.clip(a, 0, 1))[:, None]

    img = np.zeros((size, size, 3), np.float32)
    img[ys, xs] = col
    himg = np.zeros((size, size, 1), np.float32)
    himg[ys, xs, 0] = h
    return img, himg, cov


def write_textures(P, Nn, R, AO, lm, meters_per_uv):
    os.makedirs(TEX_DIR, exist_ok=True)
    size = P.shape[0]
    t0 = time.time()
    col, himg, cov = paint(P, Nn, R, AO, lm, size, meters_per_uv)
    log("paint %.1fs" % (time.time() - t0))
    col, filled = _dilate(col, cov, 12)
    mean = col[cov].mean(axis=0)
    col[~filled] = mean
    himg, _ = _dilate(himg, cov, 12)
    h = himg[..., 0]
    mpp = meters_per_uv / size
    gx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * 0.5 / mpp
    gy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * 0.5 / mpp
    nts = np.stack([-gx, -gy, np.ones_like(h)], -1)
    nts /= np.linalg.norm(nts, axis=-1, keepdims=True)
    A = np.ones((size, size, 4), np.float32)
    A[..., :3] = to_srgb(col)
    A[..., 3] = 0.0
    Nimg = np.ones((size, size, 4), np.float32)
    Nimg[..., :3] = nts * 0.5 + 0.5
    for arr, name, cs in ((A, "Hands_A", 'sRGB'), (Nimg, "Hands_N", 'Non-Color')):
        im = _img(name, size, is_float=False, cs=cs)
        im.alpha_mode = 'STRAIGHT'
        im.pixels.foreach_set(arr.ravel())
        im.filepath_raw = TEX_DIR + "/" + name + ".png"
        im.file_format = 'PNG'
        im.save()
    log("textures written")


def uv_meters(ob):
    me = ob.data
    uvl = me.uv_layers.active.data
    area3, area2 = 0.0, 0.0
    for poly in me.polygons:
        area3 += poly.area
        uv = [uvl[li].uv for li in poly.loop_indices]
        a = 0.0
        for i in range(1, len(uv) - 1):
            e1 = uv[i] - uv[0]
            e2 = uv[i + 1] - uv[0]
            a += abs(e1.x * e2.y - e1.y * e2.x) * 0.5
        area2 += a
    return math.sqrt(area3 / max(1e-9, area2))


# ====================================================================== 8. dis aktarma + aynalama
def export(arm, ob, name):
    os.makedirs(MODEL_DIR, exist_ok=True)
    path = MODEL_DIR + "/" + name + ".fbx"
    for o in bpy.context.view_layer.objects:
        o.select_set(False)
    arm.select_set(True)
    ob.select_set(True)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={'ARMATURE', 'MESH'},
        apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
        axis_forward='-Z', axis_up='Y', bake_space_transform=False,
        use_mesh_modifiers=True, mesh_smooth_type='OFF', colors_type='NONE',
        add_leaf_bones=False, use_armature_deform_only=False,
        primary_bone_axis='Y', secondary_bone_axis='X', armature_nodetype='NULL',
        bake_anim=False, use_custom_props=False)
    log("exported", path)


def mirrored_copy(ob, lm, name):
    me = ob.data.copy()
    me.name = name + "_Mesh"
    me.transform(Matrix.Scale(-1, 4, Vector((1, 0, 0))))
    bm = bmesh.new()
    bm.from_mesh(me)
    bmesh.ops.reverse_faces(bm, faces=bm.faces[:], flip_multires=False)
    bm.to_mesh(me)
    bm.free()
    me.update()
    m2 = bpy.data.objects.new(name + "Mesh", me)
    bpy.context.collection.objects.link(m2)
    for vg in ob.vertex_groups:
        m2.vertex_groups.new(name=vg.name)
    # vertex gruplari mesh verisiyle kopyalandi (deform agirliklari me icinde)
    arm = build_armature(lm, name, mirror=True)
    m2.parent = arm
    md = m2.modifiers.new("Armature", 'ARMATURE')
    md.object = arm
    return arm, m2


# ====================================================================== onizleme
def preview(objs, path, pose=None, textured=True):
    sc = bpy.context.scene
    sc.render.engine = 'BLENDER_EEVEE' if 'BLENDER_EEVEE' in [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties['engine'].enum_items] else 'BLENDER_EEVEE_NEXT'
    sc.render.resolution_x = 900
    sc.render.resolution_y = 700
    sc.render.film_transparent = False
    if sc.world is None:
        sc.world = bpy.data.worlds.new("World")
    sc.world.use_nodes = True
    bg = sc.world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs[0].default_value = (0.55, 0.65, 0.8, 1)
        bg.inputs[1].default_value = 0.8
    cam = bpy.data.objects.get("PrevCam") or bpy.data.objects.new("PrevCam", bpy.data.cameras.new("PrevCam"))
    if cam.name not in sc.collection.objects:
        sc.collection.objects.link(cam)
    sc.camera = cam
    cam.data.lens = 50
    sun = bpy.data.objects.get("PrevSun") or bpy.data.objects.new("PrevSun", bpy.data.lights.new("PrevSun", 'SUN'))
    if sun.name not in sc.collection.objects:
        sc.collection.objects.link(sun)
    sun.data.energy = 3.5
    sun.rotation_euler = (math.radians(40), math.radians(-20), math.radians(30))
    for o in bpy.context.view_layer.objects:
        if o.type == 'MESH':
            o.hide_render = o not in objs
    target = Vector((0.0, 0.0, 0.0))
    views = [("top", Vector((0.0, 0.0, 0.8)), 'Y'), ("palm", Vector((0.0, 0.0, -0.8)), 'Y'),
             ("side", Vector((0.8, -0.15, 0.15)), 'Z'), ("persp", Vector((0.32, -0.55, 0.5)), 'Z')]
    cam.data.type = 'ORTHO'
    cam.data.ortho_scale = 0.62
    for nm, off, up in views:
        cam.location = target + off
        cam.rotation_euler = (-off).to_track_quat('-Z', up).to_euler()
        sc.render.filepath = path.replace(".png", "_" + nm + ".png")
        bpy.ops.render.render(write_still=True)


def textured_material(ob):
    mat = bpy.data.materials.new("PRIMAL_Hands")
    mat.use_nodes = True
    N = mat.node_tree.nodes
    L = mat.node_tree.links
    bsdf = N.get("Principled BSDF")
    ta = N.new('ShaderNodeTexImage')
    ta.image = bpy.data.images.load(TEX_DIR + "/Hands_A.png", check_existing=False)
    tn = N.new('ShaderNodeTexImage')
    tn.image = bpy.data.images.load(TEX_DIR + "/Hands_N.png", check_existing=False)
    tn.image.colorspace_settings.name = 'Non-Color'
    nm = N.new('ShaderNodeNormalMap')
    L.new(ta.outputs['Color'], bsdf.inputs['Base Color'])
    L.new(tn.outputs['Color'], nm.inputs['Color'])
    L.new(nm.outputs['Normal'], bsdf.inputs['Normal'])
    bsdf.inputs['Roughness'].default_value = 0.6
    try:
        bsdf.inputs['Subsurface Weight'].default_value = 0.15
        bsdf.inputs['Subsurface Radius'].default_value = (0.02, 0.008, 0.004)
    except Exception:
        pass
    ob.data.materials.clear()
    ob.data.materials.append(mat)
    return mat


def fist_pose(arm, amount=1.0):
    for pb in arm.pose.bones:
        pb.rotation_mode = 'XYZ'
        pb.rotation_euler = (0, 0, 0)
        for n in FINGERS:
            if pb.name.startswith(n) and pb.name[-1] in "123":
                pb.rotation_euler = (math.radians(-80 * amount), 0, 0)
        if pb.name in ("Thumb2", "Thumb3"):
            pb.rotation_euler = (math.radians(-40 * amount), 0, 0)


# ====================================================================== ana akis
def main():
    t0 = time.time()
    skin = import_hand()
    lm = find_landmarks(skin)
    for k in ["Thumb"] + FINGERS:
        log(k, [tuple(round(float(c), 3) for c in j) for j in lm[k]])
    extend_forearm(skin)
    smooth_subdivide(skin, 2)
    fatten_fingers(skin, lm, 0.0032)
    # bolge rengi: ten
    reg = skin.data.color_attributes.new("Region", 'FLOAT_COLOR', 'CORNER')
    for d in reg.data:
        d.color = (1.0, 0.0, 0.0, 1.0)
    cuff = build_cuff(skin)
    arm = build_armature(lm, "Hand_L")
    skin_to(arm, skin)
    weight_cuff(cuff)
    # birlestir
    for o in bpy.context.view_layer.objects:
        o.select_set(False)
    cuff.select_set(True)
    skin.select_set(True)
    bpy.context.view_layer.objects.active = skin
    bpy.ops.object.join()
    ob = skin
    ob.name = "Hand_LMesh"
    unwrap(ob)
    mpu = uv_meters(ob)
    log("verts", len(ob.data.vertices), "m/uv", round(mpu, 4))
    if not FAST:
        P, Nn, R, AO = bake_maps(ob, TEX_SIZE)
        write_textures(P, Nn, R, AO, lm, mpu)
    if os.path.exists(TEX_DIR + "/Hands_A.png"):
        textured_material(ob)
    # sag el
    arm_r, ob_r = mirrored_copy(ob, lm, "Hand_R")
    ob_r.data.materials.clear()
    for m in ob.data.materials:
        ob_r.data.materials.append(m)
    # Unity malzeme eslemesi: tek slot "PRIMAL_Hands"
    export(arm, ob, "Hand_L")
    export(arm_r, ob_r, "Hand_R")
    # onizleme: iki el yan yana, sag el yumruk
    os.makedirs(PREVIEW_DIR, exist_ok=True)
    arm.location = (0.16, 0, 0)
    arm_r.location = (-0.16, 0, 0)
    fist_pose(arm_r, 1.0)
    extra = []
    if FAST:
        for k in ["Thumb"] + FINGERS:
            for j in lm[k]:
                bpy.ops.mesh.primitive_uv_sphere_add(radius=0.004, location=Vector((float(j[0]) + 0.16, float(j[1]), float(j[2]) + 0.0)))
                extra.append(bpy.context.active_object)
        for o in (ob, ob_r):
            o.show_in_front = False
        ob.hide_render = False
    preview([ob, ob_r] + extra, PREVIEW_DIR + ("/blender_hands_fast.png" if FAST else "/blender_hands.png"))
    log("done %.0fs" % (time.time() - t0))


if __name__ == "__main__":
    main()
