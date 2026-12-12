# Primal - Blender yardimcilari
# Unity'deki Primal/LowPolyLit shader'i ile uyumlu, yumusak golgeli modeller uretir.
# Vertex rengi (RGB) = yuzey rengi (Unity paletindeki ham degerler), vertex alfa = ruzgar maskesi.
# Kullanim: exec(open(CORE).read()) sonra fonksiyonlari cagir.

import bpy, bmesh, math, random
from mathutils import Vector, Matrix, noise

PROJECT = "D:/unity oyun/primal"
MODEL_DIR = PROJECT + "/Assets/_Game/Art/Models"
WORK_COLL = "PRIMAL_WORK"


def _lin(c):
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def hexc(h, a=1.0):
    """Hex (sRGB) -> dogrusal renk. Unity Linear uzayda calisiyor; ekranda hex'teki renk gorunur."""
    h = h.lstrip('#')
    return (_lin(int(h[0:2], 16) / 255.0), _lin(int(h[2:4], 16) / 255.0), _lin(int(h[4:6], 16) / 255.0), a)


def mix(c1, c2, t):
    t = max(0.0, min(1.0, t))
    return tuple(c1[i] + (c2[i] - c1[i]) * t for i in range(4))


def mul(c, f):
    return (c[0] * f, c[1] * f, c[2] * f, c[3])


def with_alpha(c, a):
    return (c[0], c[1], c[2], a)


# ---------------------------------------------------------------- palet
P = {
    'grass': hexc('6BAA3E'), 'grass_dark': hexc('4E8A34'), 'grass_tip': hexc('A6CF5E'),
    'dirt': hexc('9A7452'), 'dirt_dark': hexc('7A5A3E'), 'sand': hexc('E2D3A6'),
    'rock': hexc('9A968F'), 'rock_dark': hexc('7E7B76'), 'rock_warm': hexc('A8998A'), 'rock_cool': hexc('8C9096'),
    'basalt': hexc('4F5257'), 'basalt_top': hexc('6A6E70'),
    'moss': hexc('7AA545'), 'moss_dark': hexc('5C8A38'),
    'bark': hexc('7A5236'), 'bark_dark': hexc('5A3B28'), 'bark_red': hexc('8A4E34'), 'bark_grey': hexc('8A8378'),
    'pine': hexc('3E7C48'), 'pine_dark': hexc('2F6439'), 'pine_light': hexc('569A57'),
    'leaf': hexc('6FAE45'), 'leaf_light': hexc('8CC453'), 'leaf_dark': hexc('4F8C36'),
    'fern': hexc('5FA53E'), 'fern_light': hexc('8DCB55'), 'fern_dark': hexc('3F8034'),
    'cycad': hexc('4C8F45'), 'cycad_trunk': hexc('8A7148'),
    'horsetail': hexc('7FAE4A'), 'horsetail_ring': hexc('3D4A2C'),
    'bone': hexc('E8DCC0'), 'bone_dark': hexc('B8A888'),
    'shroom_stem': hexc('EDE3CF'), 'shroom_red': hexc('D9483B'), 'shroom_teal': hexc('3FC8C0'), 'shroom_violet': hexc('9A6BE0'),
    'crystal': hexc('7FE3F0'), 'ochre': hexc('B5462B'), 'ochre_dark': hexc('7A2E1E'),
    'snow': hexc('F2F5F7'), 'ash': hexc('5E5A58'),
}


# ---------------------------------------------------------------- sahne
def work_collection():
    coll = bpy.data.collections.get(WORK_COLL)
    if coll is None:
        coll = bpy.data.collections.new(WORK_COLL)
        bpy.context.scene.collection.children.link(coll)
    return coll


def clear_work():
    coll = bpy.data.collections.get(WORK_COLL)
    if coll:
        for o in list(coll.objects):
            bpy.data.objects.remove(o, do_unlink=True)
    for m in list(bpy.data.meshes):
        if m.users == 0:
            bpy.data.meshes.remove(m)


def obj_from_bm(name, bm):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    work_collection().objects.link(ob)
    return ob


def join(objs, name):
    """Nesneleri tek mesh'te birlestirir (transformlar uygulanir)."""
    bm = bmesh.new()
    for o in objs:
        tmp = o.data.copy()
        tmp.transform(o.matrix_world)
        bm.from_mesh(tmp)
        bpy.data.meshes.remove(tmp)
    for o in objs:
        bpy.data.objects.remove(o, do_unlink=True)
    return obj_from_bm(name, bm)


# ---------------------------------------------------------------- renk
def paint(ob, fn):
    """fn(face_center, face_normal, vert_co, loop_vert_index) -> (r,g,b,a). Kose (corner) domaininde yazilir."""
    me = ob.data
    if "Col" in me.color_attributes:
        me.color_attributes.remove(me.color_attributes["Col"])
    attr = me.color_attributes.new("Col", 'FLOAT_COLOR', 'CORNER')
    me.color_attributes.active_color = attr
    for poly in me.polygons:
        fc = poly.center
        fn_ = poly.normal
        for li in poly.loop_indices:
            vi = me.loops[li].vertex_index
            attr.data[li].color = fn(fc, fn_, me.vertices[vi].co, vi)


def paint_vertex(ob, fn):
    """Kose degil kose-noktasina gore (yumusak gradyan): fn(co, normal) -> renk."""
    me = ob.data
    if "Col" in me.color_attributes:
        me.color_attributes.remove(me.color_attributes["Col"])
    attr = me.color_attributes.new("Col", 'FLOAT_COLOR', 'CORNER')
    me.color_attributes.active_color = attr
    for poly in me.polygons:
        for li in poly.loop_indices:
            v = me.vertices[me.loops[li].vertex_index]
            attr.data[li].color = fn(v.co, v.normal)


# ---------------------------------------------------------------- yumusatma
def smooth(ob, angle_deg=60.0):
    me = ob.data
    me.shade_smooth()
    if angle_deg < 180:
        me.set_sharp_from_angle(angle=math.radians(angle_deg))


def subdivide(ob, levels=1):
    mod = ob.modifiers.new("Sub", 'SUBSURF')
    mod.levels = levels
    mod.render_levels = levels
    apply_mods(ob)


def apply_mods(ob):
    dg = bpy.context.evaluated_depsgraph_get()
    ev = ob.evaluated_get(dg)
    me = bpy.data.meshes.new_from_object(ev)
    old = ob.data
    ob.modifiers.clear()
    ob.data = me
    bpy.data.meshes.remove(old)


def displace(ob, scale=1.0, strength=0.2, seed=0, axis_mask=(1, 1, 1), octaves=3):
    off = Vector((seed * 13.1, seed * 7.7, seed * 3.3))
    for v in ob.data.vertices:
        p = v.co * scale + off
        d = noise.fractal(p, 0.6, 2.0, octaves)
        n = v.normal
        v.co += Vector((n.x * axis_mask[0], n.y * axis_mask[1], n.z * axis_mask[2])) * d * strength


# ---------------------------------------------------------------- dis aktarma
def export_fbx(objs, name, folder=None):
    """Nesneleri tek FBX olarak Unity'ye yazar (Y yukari, olcek 1)."""
    import os
    folder = folder or MODEL_DIR
    os.makedirs(folder, exist_ok=True)
    path = folder + "/" + name + ".fbx"
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={'MESH'},
        apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
        axis_forward='-Z', axis_up='Y', bake_space_transform=True,
        use_mesh_modifiers=True, mesh_smooth_type='OFF', colors_type='LINEAR',
        prioritize_active_color=True, add_leaf_bones=False, use_custom_props=False)
    return path


# ---------------------------------------------------------------- sekil yardimcilari
def bm_tube(bm, path_pts, radii, sides=8, color_twist=0.0):
    """Bir yol boyunca tup (govde/dal). path_pts: Vector listesi, radii: ayni uzunlukta."""
    rings = []
    up = Vector((0, 0, 1))
    for i, p in enumerate(path_pts):
        if i == 0:
            t = (path_pts[1] - p).normalized()
        elif i == len(path_pts) - 1:
            t = (p - path_pts[i - 1]).normalized()
        else:
            t = (path_pts[i + 1] - path_pts[i - 1]).normalized()
        ref = up if abs(t.dot(up)) < 0.95 else Vector((1, 0, 0))
        b1 = t.cross(ref).normalized()
        b2 = t.cross(b1).normalized()
        ring = []
        for s in range(sides):
            a = s / sides * math.tau + color_twist
            ring.append(bm.verts.new(p + (b1 * math.cos(a) + b2 * math.sin(a)) * radii[i]))
        rings.append(ring)
    for i in range(len(rings) - 1):
        r0, r1 = rings[i], rings[i + 1]
        for s in range(sides):
            n = (s + 1) % sides
            bm.faces.new((r0[s], r0[n], r1[n], r1[s]))
    # uc kapak
    if radii[-1] > 0.0005:
        bm.faces.new(list(rings[-1]))
    return rings


def bm_sphere(bm, center, radius, subdiv=2, scale=(1, 1, 1)):
    ret = bmesh.ops.create_icosphere(bm, subdivisions=subdiv, radius=radius)
    m = Matrix.Translation(center) @ Matrix.Diagonal((scale[0], scale[1], scale[2], 1))
    bmesh.ops.transform(bm, matrix=m, verts=ret['verts'])
    return ret['verts']


def recalc(ob):
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(ob.data)
    bm.free()


def fix_normals_outward(ob):
    recalc(ob)
