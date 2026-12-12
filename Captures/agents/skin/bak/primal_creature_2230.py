# Primal - Yaratik uretim hatti (Blender).
# Once primal_core.py ve primal_assets.py exec edilmeli.
#
# Akis:
#   1) Govde: metaball "kil" hacimleri (top, elipsoid, sivrilen zincir) -> tek parca, birlesimleri yumusak organik yuzey
#   2) Voxel remesh + seyreltme -> duzgun, puruzsuz ag (~10-16k ucgen)
#   3) Ince heykel: tumsek/cukur (kas, kas kemeri, burun delikleri)
#   4) Bolge bolge boyama (sirt koyu / karin acik, desenler, burun, toynak...)
#   5) Detay parcalari: goz (parlamali), kulak (ic rengi), toynak, yele, kuyruk puskulu, boynuz...
#   6) Cycles'ta ortam golgesi (AO) pisirme -> vertex rengine carpilir (How to Fish'teki yumusak derinlik)
#   7) Iskelet (armature) + otomatik agirlik; parcalar tek kemige sabitlenir
#   8) FBX -> Assets/_Game/Art/Models/Creatures (Unity: SkinnedMeshRenderer, kemiklerle prosedurel animasyon + ragdoll)
#
# Eksenler: Blender +Y = hayvanin onu (Unity +Z), +Z yukari. Birim metre.

CRE_DIR = MODEL_DIR + "/Creatures"
CRE_MATS = ('PRIMAL_Creature',)
META_K = 0.575          # stiffness=2'de yuzey yaricapi = radius * META_K


def clamp01(x):
    return max(0.0, min(1.0, x))


def smoothstep(a, b, x):
    t = clamp01((x - a) / (b - a)) if b != a else 0.0
    return t * t * (3 - 2 * t)


class Creature:
    def __init__(s, name, res=0.012):
        s.name = name
        s.res = res
        s.balls = []        # (type, co, R, size, rot, neg)
        s.bumps = []        # (co, radius, amount)
        s.bones = []        # (name, head, tail, parent)
        s.parts = []        # (B, bone)
        s.paint_fn = None
        s.deferred = []     # govde olustuktan sonra calisan parca ureticileri (yuzeye oturan kurk vb.)
        s.bvh = None

    def later(s, fn):
        """fn(C) govde meshi hazir olunca cagrilir; C.surf ile yuzey noktasi bulunabilir."""
        s.deferred.append(fn)

    def surf(s, origin, direction, max_dist=20.0):
        """Govde yuzeyine isin: (nokta, normal) ya da None."""
        if s.bvh is None:
            return None
        hit = s.bvh.ray_cast(Vector(origin), Vector(direction).normalized(), max_dist)
        if hit[0] is None:
            return None
        return hit[0], hit[1]

    # ---------------------------------------------------------------- hacimler
    def ball(s, co, R, neg=False):
        """Yuzey yaricapi R olan yumusak top."""
        s.balls.append(('BALL', Vector(co), R, None, None, neg))

    def ellip(s, co, half, neg=False, rot=None):
        """Yari eksenleri half=(x,y,z) olan elipsoid (yuzey olculeri)."""
        R = max(half)
        size = tuple(h / R for h in half)
        s.balls.append(('ELLIPSOID', Vector(co), R, size, rot, neg))

    def chain(s, pts, radii, step=0.45):
        """Noktalar boyunca, yaricapi yumusakca degisen top zinciri (kol, bacak, boyun, kuyruk)."""
        pts = [Vector(p) for p in pts]
        for i in range(len(pts) - 1):
            a, b = pts[i], pts[i + 1]
            ra, rb = radii[i], radii[i + 1]
            L = (b - a).length
            n = max(1, int(L / (min(ra, rb) * step)))
            for k in range(n + (1 if i == len(pts) - 2 else 0)):
                t = k / n
                s.ball(a.lerp(b, t), ra + (rb - ra) * t)

    def bump(s, co, radius, amount):
        s.bumps.append((Vector(co), radius, amount))

    def bone(s, name, head, tail, parent=None):
        s.bones.append((name, Vector(head), Vector(tail), parent))

    def part(s, b, bone, gloss=None):
        """gloss: vertex alfasi (shader'da parlaklik). Bos ise parcanin kendi etiketi (eye/horn) ya da 0 (kurk)."""
        g = gloss if gloss is not None else getattr(b, 'gloss', 0.0)
        for f in b.bm.faces:
            for l in f.loops:
                c = l[b.cl]
                l[b.cl] = (c[0], c[1], c[2], g)
        s.parts.append((b, bone))

    # ---------------------------------------------------------------- uretim
    def _metaball_mesh(s):
        mb = bpy.data.metaballs.new(s.name + "_mb")
        mb.resolution = s.res
        mb.render_resolution = s.res
        mb.threshold = 0.6
        for typ, co, R, size, rot, neg in s.balls:
            el = mb.elements.new(type=typ)
            el.co = co
            el.radius = R / META_K
            el.stiffness = 2.0
            el.use_negative = neg
            if size:
                el.size_x, el.size_y, el.size_z = size
            if rot:
                el.rotation = rot
        ob = bpy.data.objects.new(s.name + "_mbobj", mb)
        work_collection().objects.link(ob)
        dg = bpy.context.evaluated_depsgraph_get()
        dg.update()
        me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg))
        bpy.data.objects.remove(ob, do_unlink=True)
        bpy.data.metaballs.remove(mb)
        body = bpy.data.objects.new(s.name, me)
        work_collection().objects.link(body)
        return body

    def _retopo(s, ob, target_tris):
        r = ob.modifiers.new("Remesh", 'REMESH')
        r.mode = 'VOXEL'
        r.voxel_size = s.res * 0.9
        r.use_smooth_shade = True
        apply_mods(ob)
        sm = ob.modifiers.new("Smooth", 'SMOOTH')
        sm.factor = 0.5
        sm.iterations = 4
        apply_mods(ob)
        tris = sum(len(p.vertices) - 2 for p in ob.data.polygons)
        if tris > target_tris:
            d = ob.modifiers.new("Dec", 'DECIMATE')
            d.ratio = target_tris / tris
            d.use_collapse_triangulate = True
            apply_mods(ob)

    def _apply_bumps(s, ob):
        if not s.bumps:
            return
        me = ob.data
        for v in me.vertices:
            off = 0.0
            for co, rad, amt in s.bumps:
                d2 = (v.co - co).length_squared
                if d2 < rad * rad * 4:
                    off += amt * math.exp(-d2 / (rad * rad))
            if off:
                v.co += v.normal * off

    def _relief(s, ob):
        """Geometrik kabartma: kas/yag kabariklari + derin kivrim sirtlari (dokudan once, silueti de bozar)."""
        me = ob.data
        size = max(ob.dimensions) or 1.0
        amp = size * 0.0042 * getattr(s, 'relief', 1.0)
        f = 1.0 / (size * 0.075)
        off0 = Vector((len(s.name) * 1.37, 3.1, 7.7))
        me.update()
        for v in me.vertices:
            q = v.co * f + off0
            bulge = noise.noise(q)
            r = 1.0 - abs(noise.noise(Vector((q.x * 2.2, q.y * 2.2, q.z * 5.5)) + Vector((5, 9, 1))))
            fold = r ** 6
            # rastgele derin kivrim sirtlari "kurumus/burusuk" gosteriyordu: kas kabarikligi baskin, kivrim hafif
            v.co += v.normal * (amp * (bulge * 0.8 - fold * 0.3))

    def build(s, target_tris=14000, ao_strength=0.68, ao_dist=0.25):
        body = s._metaball_mesh()
        s._retopo(body, target_tris)
        s._apply_bumps(body)
        s._relief(body)
        smooth(body, 180)
        if s.deferred:
            from mathutils.bvhtree import BVHTree
            bm0 = bmesh.new()
            bm0.from_mesh(body.data)
            s.bvh = BVHTree.FromBMesh(bm0)
            for fn in s.deferred:
                fn(s)
            bm0.free()
        # gozler deriye otursun: disaridan bakis yonunun tersine isin, goz yariçapinin %45'i gomulu
        eye_parts = [pb for pb, bone in s.parts if getattr(pb, 'eye_center', None) is not None]
        if eye_parts:
            from mathutils.bvhtree import BVHTree
            bm0 = bmesh.new()
            bm0.from_mesh(body.data)
            bvh = BVHTree.FromBMesh(bm0)
            for pb in eye_parts:
                c0, d, r = pb.eye_center, pb.eye_dir, pb.eye_r
                hit = bvh.ray_cast(c0 + d * (r * 12 + 0.5), -d, r * 30 + 1.0)
                if hit[0] is None:
                    continue
                target = hit[0] - d * r * 0.42
                off = target - c0
                for v in pb.bm.verts:
                    v.co += off
                pb.eye_center = c0 + off
            bm0.free()
            s.bvh = None
        # govde boyasi
        paint_vertex(body, s.paint_fn)
        nb = len(body.data.vertices)

        # parcalari ekle (renkleri kendi icinde)
        ranges = []
        s.sway = {}          # nokta indeksi -> (t, boy, kok)
        bm = bmesh.new()
        bm.from_mesh(body.data)
        for b, bone in s.parts:
            me = bpy.data.meshes.new("tmp_part")
            b.bm.normal_update()
            b.bm.to_mesh(me)
            b.bm.free()
            start = len(bm.verts)
            at = me.attributes
            if 'swl' in at:
                nv = len(me.vertices)
                cols = {}
                for nm in ('sway', 'swl', 'rx', 'ry', 'rz'):
                    arr = [0.0] * nv
                    at[nm].data.foreach_get('value', arr)
                    cols[nm] = arr
                for i in range(nv):
                    if cols['swl'][i] > 0.0:
                        s.sway[start + i] = (cols['sway'][i], cols['swl'][i],
                                             Vector((cols['rx'][i], cols['ry'][i], cols['rz'][i])))
                for nm in ('sway', 'swl', 'rx', 'ry', 'rz'):
                    at.remove(at[nm])
            bm.from_mesh(me)
            bpy.data.meshes.remove(me)
            ranges.append((start, len(bm.verts), bone))
        bm.to_mesh(body.data)
        bm.free()
        s.ranges = ranges
        me = body.data
        me.materials.clear()
        for mn in CRE_MATS:
            me.materials.append(get_mat(mn))
        for p in me.polygons:
            p.material_index = 0
        me.shade_smooth()
        if "Col" in me.color_attributes:
            me.color_attributes.active_color = me.color_attributes["Col"]

        tb = ""
        if not getattr(s, 'skin', None) and s.name in globals().get('SKIN_TABLE', {}):
            s.skin, s.cell, s.bump = SKIN_TABLE[s.name]
        if getattr(s, 'skin', None):
            tb = " " + tex_bake(s, body, nb, ao_strength=ao_strength, ao_dist=ao_dist)
        else:
            bake_ao(body, ao_strength, ao_dist)
        s._sway_uv(body)

        arm = s._armature()
        s._skin(body, arm, ranges)
        body.name = s.name + "_Mesh"
        arm.name = s.name
        path = export_creature(arm, body, s.name)
        tris = sum(len(p.vertices) - 2 for p in body.data.polygons)
        return "%s tris=%d verts=%d bones=%d%s" % (s.name, tris, len(body.data.vertices), len(s.bones), tb)

    def _armature(s):
        ad = bpy.data.armatures.new(s.name + "_arm")
        arm = bpy.data.objects.new(s.name + "_rig", ad)
        work_collection().objects.link(arm)
        bpy.context.view_layer.objects.active = arm
        for o in bpy.context.view_layer.objects:
            o.select_set(False)
        arm.select_set(True)
        bpy.ops.object.mode_set(mode='EDIT')
        eb = {}
        for name, head, tail, parent in s.bones:
            b = ad.edit_bones.new(name)
            b.head = head
            b.tail = tail
            b.roll = 0.0
            if parent:
                b.parent = eb[parent]
                b.use_connect = False
            eb[name] = b
        bpy.ops.object.mode_set(mode='OBJECT')
        return arm

    def _sway_uv(s, ob):
        """2. UV kanali 'Sway' (Unity uv2/TEXCOORD1): u = faz*1 + t (t: kil kokten uca 0..0.999, faz: tutam basina 0..7 tamsayi),
        v = tutam boyu (m). Govde ve sert parcalar (0, 0). Shader kil tutamlarini ruzgar + hareket ataletiyle sallar."""
        me = ob.data
        if not me.uv_layers:
            me.uv_layers.new(name="UVMap")
        if "Sway" in me.uv_layers:
            me.uv_layers.remove(me.uv_layers["Sway"])
        base_uv = me.uv_layers[0]
        sw = me.uv_layers.new(name="Sway")
        me.uv_layers.active = base_uv
        base_uv.active_render = True
        sway = getattr(s, 'sway', {})
        if not sway:
            return
        data = [0.0] * (len(me.loops) * 2)
        for li, lp in enumerate(me.loops):
            e = sway.get(lp.vertex_index)
            if e is None:
                continue
            t, L, root = e
            ph = float(int(abs(root.x * 73.1 + root.y * 37.7 + root.z * 19.3) * 7.0) % 8)
            data[li * 2] = ph + min(0.999, max(0.0, t))
            data[li * 2 + 1] = L
        sw.data.foreach_set('uv', data)

    def _skin(s, body, arm, ranges):
        for o in bpy.context.view_layer.objects:
            o.select_set(False)
        body.select_set(True)
        arm.select_set(True)
        bpy.context.view_layer.objects.active = arm
        # Isi cozumu kucuk olceklerde basarisiz olur: gecici olarak ~8 m boyuta buyut
        dims = max(body.dimensions)
        k = max(1.0, 8.0 / max(dims, 1e-3))
        body.scale = (k, k, k)
        arm.scale = (k, k, k)
        bpy.context.view_layer.update()
        bpy.ops.object.parent_set(type='ARMATURE_AUTO')
        body.scale = (1, 1, 1)
        arm.scale = (1, 1, 1)
        body.matrix_parent_inverse.identity()
        bpy.context.view_layer.update()
        # agirliksiz kalan govde noktasi var mi? (isi cozumu basarisizsa) en yakin kemige ver
        nbody0 = ranges[0][0] if ranges else len(body.data.vertices)
        lonely = [v.index for v in body.data.vertices[:nbody0] if len(v.groups) == 0]
        if lonely:
            # yumusak mesafe agirligi: en yakin 3 kemik, 1/d^4
            for i in lonely:
                co = body.data.vertices[i].co
                ds = sorted(((_seg_dist(co, h, t), name) for name, h, t, p in s.bones))[:3]
                ws = [(1.0 / max(d, 1e-4) ** 4, n) for d, n in ds]
                tot = sum(w for w, n in ws)
                for w, n in ws:
                    if w / tot > 0.04:
                        (body.vertex_groups.get(n) or body.vertex_groups.new(name=n)).add([i], w / tot, 'REPLACE')
        print("  agirliksiz nokta duzeltildi:", len(lonely))
        # sert parcalar (goz, boynuz, dis, tirnak) tek kemige sabit; kil tutamlari ise kok noktasindaki
        # derinin agirliklarini alir -> deri nereye esnerse tutam oraya gider (bacak sallaninca omuz
        # tutamlari govdeden kopmaz, etek govdeyle birlikte kivrilir)
        sway = getattr(s, 'sway', {})
        nbody = ranges[0][0] if ranges else len(body.data.vertices)
        kd = None
        if sway:
            from mathutils.kdtree import KDTree
            kd = KDTree(nbody)
            for v in body.data.vertices[:nbody]:
                kd.insert(v.co, v.index)
            kd.balance()
        gname = {vg.index: vg.name for vg in body.vertex_groups}
        for start, end, bone in ranges:
            idx = list(range(start, end))
            for vg in body.vertex_groups:
                vg.remove(idx)
            rigid = [i for i in idx if i not in sway]
            vg = body.vertex_groups.get(bone) or body.vertex_groups.new(name=bone)
            if rigid:
                vg.add(rigid, 1.0, 'REPLACE')
            cache = {}
            for i in idx:
                e = sway.get(i)
                if e is None:
                    continue
                key = tuple(round(c, 5) for c in e[2])
                ws = cache.get(key)
                if ws is None:
                    # kokun cevresindeki 6 deri noktasinin agirlik ortalamasi (tek nokta gurultusu olmasin)
                    acc = {}
                    near = kd.find_n(e[2], 6)
                    tot = 0.0
                    for co, j, d in near:
                        wj = 1.0 / (d + 1e-3)
                        tot += wj
                        for g in body.data.vertices[j].groups:
                            acc[g.group] = acc.get(g.group, 0.0) + g.weight * wj
                    ws = [(gname[g], w / tot) for g, w in acc.items() if w / tot > 0.02]
                    if not ws:
                        ws = [(bone, 1.0)]
                    cache[key] = ws
                for gn, w in ws:
                    (body.vertex_groups.get(gn) or body.vertex_groups.new(name=gn)).add([i], w, 'REPLACE')


def _seg_dist(p, a, b):
    ab = b - a
    t = clamp01((p - a).dot(ab) / max(ab.length_squared, 1e-9))
    return (p - (a + ab * t)).length


def bake_ao(ob, strength=0.55, dist=0.25, samples=48):
    """Cycles ile AO'yu kose renklerine pisirir ve Col'a carpar (RGB). Alfa (ruzgar maskesi) 0 kalir."""
    sc = bpy.context.scene
    prev_engine = sc.render.engine
    sc.render.engine = 'CYCLES'
    sc.cycles.samples = samples
    sc.cycles.device = 'CPU'
    if sc.world is None:
        sc.world = bpy.data.worlds.new("World")
    sc.world.light_settings.distance = dist
    me = ob.data
    if "AO" in me.color_attributes:
        me.color_attributes.remove(me.color_attributes["AO"])
    ao = me.color_attributes.new("AO", 'FLOAT_COLOR', 'CORNER')
    me.color_attributes.active_color = ao
    if not me.materials:
        me.materials.append(get_mat(CRE_MATS[0]))
    for o in bpy.context.view_layer.objects:
        o.select_set(False)
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.bake(type='AO', target='VERTEX_COLORS')
    col = me.color_attributes["Col"]
    for i in range(len(col.data)):
        a = ao.data[i].color[0]
        k = 1.0 - strength + strength * a
        c = col.data[i].color
        col.data[i].color = (c[0] * k, c[1] * k, c[2] * k, c[3])
    me.color_attributes.remove(ao)
    me.color_attributes.active_color = me.color_attributes["Col"]
    sc.render.engine = prev_engine


def export_creature(arm, body, name):
    import os
    os.makedirs(CRE_DIR, exist_ok=True)
    path = CRE_DIR + "/" + name + ".fbx"
    for o in bpy.context.view_layer.objects:
        o.select_set(False)
    arm.select_set(True)
    body.select_set(True)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={'ARMATURE', 'MESH'},
        apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
        axis_forward='-Z', axis_up='Y', bake_space_transform=False,
        use_mesh_modifiers=True, mesh_smooth_type='OFF', colors_type='LINEAR',
        prioritize_active_color=True, add_leaf_bones=False, use_armature_deform_only=True,
        primary_bone_axis='Y', secondary_bone_axis='X', armature_nodetype='NULL',
        bake_anim=False, use_custom_props=False)
    return path


# ======================================================================
# Ortak detay parcalari

def eye_part(b, center, radius, look_dir, col_iris, col_pupil=None, highlight=True):
    """Parlak, sevimli goz: koyu kure + one bakan buyuk ve kucuk isik noktasi."""
    d = Vector(look_dir).normalized()
    b.gloss = 1.0
    b.eye_center, b.eye_dir, b.eye_r = Vector(center), Vector((d.x, d.y * 0.4, d.z * 0.3)).normalized(), radius
    b.blob(Vector(center), (radius, radius, radius), 2, 0.0, 0, col_iris)
    if highlight:
        up = Vector((0, 0, 1))
        side = d.cross(up).normalized()
        p1 = Vector(center) + d * radius * 0.78 + up * radius * 0.38 + side * radius * 0.25
        b.blob(p1, (radius * 0.28,) * 3, 1, 0.0, 1, hexc('FFFFFF'))
        p2 = Vector(center) + d * radius * 0.85 - up * radius * 0.25 - side * radius * 0.3
        b.blob(p2, (radius * 0.12,) * 3, 1, 0.0, 2, hexc('F4F8FF'))


def hoof_part(b, base, r, h, col, toes=0, fwd=Vector((0, 1, 0))):
    """Toynak: yuvarlak tabanli kesik koni; toes>0 ise yanlarda kucuk yan parmaklar (Hipparion: 3 parmak)."""
    prof = [(r * 0.86, h), (r * 0.96, h * 0.6), (r, h * 0.15), (r * 0.9, 0.0), (0.0, 0.0)]
    rings = b.lathe(Vector(base), [(0.0, h + 0.002)] + prof, 12, col)
    for sx in ((-1, 1) if toes else ()):
        c = Vector(base) + Vector((sx * r * 0.85, -r * 0.4, h * 0.55))
        b.blob(c, (r * 0.32, r * 0.38, r * 0.42), 1, 0.0, 3, col)


def ear_part(b, base, tip, width, col_out, col_in, thick=0.012):
    """Yaprak kulak: dis yuz kurk rengi, ic yuz pembe; hafif kasik bicimli."""
    base, tip = Vector(base), Vector(tip)
    axis = (tip - base)
    L = axis.length
    a = axis.normalized()
    side = a.cross(Vector((0, 1, 0)))
    if side.length < 0.1:
        side = a.cross(Vector((1, 0, 0)))
    side.normalize()
    nrm = side.cross(a).normalized()
    rows = 7
    left, right, mid_f, mid_b = [], [], [], []
    for i in range(rows + 1):
        t = i / rows
        w = width * math.sin(math.pi * min(1.0, t * 0.95 + 0.05)) ** 0.7 * (1 - 0.15 * t)
        c = base + a * L * t
        cup = nrm * w * 0.35
        left.append(b.v(c + side * w + cup * 0.2))
        right.append(b.v(c - side * w + cup * 0.2))
        mid_f.append(b.v(c - cup + nrm * thick * 0.2))
        mid_b.append(b.v(c + nrm * thick * 2.5))
    for i in range(rows):
        b.face((left[i], left[i + 1], mid_f[i + 1], mid_f[i]), col_in)
        b.face((mid_f[i], mid_f[i + 1], right[i + 1], right[i]), col_in)
        b.face((mid_b[i], mid_b[i + 1], left[i + 1], left[i]), col_out)
        b.face((right[i], right[i + 1], mid_b[i + 1], mid_b[i]), col_out)


def _sway_layers(b):
    """Kil tutami noktalarina yazilan veri: sway = kokten uca 0..1, swl = tutam boyu (m), rx/ry/rz = kok noktasi.
    build(): kok noktasina en yakin deri noktasinin kemik agirliklari kopyalanir (tutam deriyle birlikte esner,
    tek kemige cakili kalip govdeden kopmaz); sway Unity'ye 2. UV kanali olarak gider (ruzgar + hareket ataleti)."""
    L = b.bm.verts.layers.float
    return tuple(L.get(nm) or L.new(nm) for nm in ('sway', 'swl', 'rx', 'ry', 'rz'))


def tuft_part(b, root, direction, length, radius, col_root, col_tip, n=7, spread=0.5, seed=0, curl=0.0):
    """Puskul / yele kumesi: koklerde birlesen, uclari yuvarlak, yassi kil kilitleri.
    Kesit elips (genis yuzu yana yatik), kok deriye gomulu ve kabarik, uc yuvarlak (sivri diken degil).
    Cok ince olanlar (biyik) ince uclu kalir."""
    r = random.Random(seed)
    d0 = Vector(direction).normalized()
    ly_s, ly_l, ly_x, ly_y, ly_z = _sway_layers(b)
    whisker = radius < 0.008
    sides = 6 if whisker else 9
    tip_k = 0.1 if whisker else 0.3
    down = Vector((0, 0, -1))
    for i in range(n):
        jit = Vector((r.uniform(-1, 1), r.uniform(-1, 1), r.uniform(-1, 1))) * spread
        d = (d0 + jit).normalized()
        ln = length * r.uniform(0.8, 1.1)
        base = Vector(root) + Vector((r.uniform(-1, 1), r.uniform(-1, 1), r.uniform(-1, 1))) * radius * 0.5
        rr = radius * r.uniform(0.75, 1.0)
        # yumusak egri: once disari, sonra yercekimi/curl ile asagi
        segs = 6
        pts, rad = [], []
        bend = curl + 0.05
        for k in range(segs + 1):
            t = k / segs
            pts.append(base + d * ln * t + down * (bend * ln * t * t))
            prof = (1.0 - t ** 2.2) ** 0.55          # kok dolgun, uca dogru yuvarlak incelme
            rad.append(rr * (1.12 if k == 0 else 1.0) * max(tip_k, prof))
        rings = _lock_tube(b, pts, rad, sides, 1.0 if whisker else 1.45, r)
        nr = len(rings)
        for k, ring in enumerate(rings):
            t = k / (nr - 1)
            for v in ring:
                v[ly_s] = t
                v[ly_l] = ln
                v[ly_x], v[ly_y], v[ly_z] = base
        b0, L = base, ln
        for f in set(f for ring in rings for v in ring for f in v.link_faces):
            for l in f.loops:
                l[b.cl] = mix(col_root, col_tip, clamp01((l.vert.co - b0).length / L) ** 0.8)


def _lock_tube(b, path, radii, sides, flat, r):
    """Elips kesitli tup (kil kilidi). flat>1: yanlara genis, derinlige ince. Uc yuvarlak kapakli.
    Donen halkalarin son elemani tek noktali uc kapagidir."""
    rings = []
    prev_t, b1 = None, None
    UPv = Vector((0, 0, 1))
    tw = r.uniform(-0.15, 0.15)
    for i, p in enumerate(path):
        if i == 0:
            t = (path[1] - p).normalized()
        elif i == len(path) - 1:
            t = (p - path[i - 1]).normalized()
        else:
            t = (path[i + 1] - path[i - 1]).normalized()
        if b1 is None:
            ref = UPv if abs(t.dot(UPv)) < 0.9 else Vector((1, 0, 0))
            b1 = t.cross(ref).normalized()
        else:
            b1 = (prev_t.rotation_difference(t) @ b1)
            b1 = (b1 - t * b1.dot(t)).normalized()
        prev_t = t
        b2 = t.cross(b1).normalized()
        ring = []
        for k in range(sides):
            a = k / sides * math.tau + tw
            ring.append(b.v(p + (b1 * math.cos(a) * flat + b2 * math.sin(a) / flat) * radii[i]))
        rings.append(ring)
    blank = (0.0, 0.0, 0.0, 0.0)
    for i in range(len(rings) - 1):
        r0, r1 = rings[i], rings[i + 1]
        for k in range(sides):
            n = (k + 1) % sides
            b.face((r0[k], r0[n], r1[n], r1[k]), blank, 0)
    tdir = (path[-1] - path[-2]).normalized()
    c = b.v(path[-1] + tdir * radii[-1] * 0.9)
    ring = rings[-1]
    for k in range(sides):
        b.face((ring[k], ring[(k + 1) % sides], c), blank, 0)
    rings.append([c])
    return rings
