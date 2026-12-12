# Derici (deri/kurk) gelistirme kosucusu:
#   blender -b --factory-startup --python run_skin.py -- [--noprev] [--tag X] smilodon mammoth ...
# FBX + dokular Captures/agents/skin/out'a yazilir (Assets'e YAZMAZ); dokulu EEVEE onizlemeleri prev/ altina.
import sys, traceback, time, os, math, bpy
from mathutils import Vector

D = "D:/unity oyun/primal/Tools/Blender/"
OUTD = "D:/unity oyun/primal/Captures/agents/skin/"
for f in ("primal_core.py", "primal_assets.py", "primal_creature.py", "primal_texbake.py", "primal_kit.py", "primal_anatomy.py",
          "primal_bestiary.py", "primal_bestiary2.py", "primal_bestiary3.py"):
    if os.path.exists(D + f):
        exec(open(D + f, encoding="utf-8").read())
ALL = ['hipparion', 'compsognathus', 'protoceratops', 'smilodon', 'entelodon', 'glyptodon', 'megaloceros', 'gastornis',
       'parasaurolophus', 'mammoth', 'triceratops', 'stegosaurus', 'trex', 'woollyrhino', 'cavebear', 'direwolf',
       'ankylosaurus', 'velociraptor', 'megatherium']
args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
NOPREV = '--noprev' in args
TAG = ''
if '--tag' in args:
    TAG = args[args.index('--tag') + 1]
    args.remove(TAG)
NAMES = [a.lower() for a in args if not a.startswith('--')] or ALL

CRE_DIR = OUTD + "out"
TEX_DIR = OUTD + "out"
PREV = OUTD + "prev"
os.makedirs(CRE_DIR, exist_ok=True)
os.makedirs(PREV, exist_ok=True)
_prev = lambda *a, **k: None
LOG = OUTD + "skin%s.log" % TAG


def log(m):
    with open(LOG, "a", encoding="utf-8") as lf:
        lf.write(m + "\n")


def _sk_img(path, noncolor=False):
    im = bpy.data.images.load(path, check_existing=False)
    if noncolor:
        im.colorspace_settings.name = 'Non-Color'
    im.alpha_mode = 'NONE'
    return im


def sk_prev_material(name):
    m = bpy.data.materials.new("_prev_" + name)
    m.use_nodes = True
    nt = m.node_tree
    N, L = nt.nodes, nt.links
    bsdf = N.get('Principled BSDF')
    ta = N.new('ShaderNodeTexImage'); ta.image = _sk_img(TEX_DIR + "/" + name + "_A.png")
    tn = N.new('ShaderNodeTexImage'); tn.image = _sk_img(TEX_DIR + "/" + name + "_N.png", True)
    nm = N.new('ShaderNodeNormalMap'); nm.uv_map = "UVMap"
    for t in (ta, tn):
        uv = N.new('ShaderNodeUVMap'); uv.uv_map = "UVMap"
        L.new(uv.outputs[0], t.inputs[0])
    L.new(ta.outputs['Color'], bsdf.inputs['Base Color'])
    L.new(tn.outputs['Color'], nm.inputs['Color'])
    L.new(nm.outputs['Normal'], bsdf.inputs['Normal'])
    at = N.new('ShaderNodeAttribute'); at.attribute_name = "Col"
    rough = N.new('ShaderNodeMath'); rough.operation = 'MULTIPLY_ADD'
    rough.inputs[1].default_value = -0.62; rough.inputs[2].default_value = 0.72
    mp = TEX_DIR + "/" + name + "_M.png"
    if os.path.exists(mp):
        tm = N.new('ShaderNodeTexImage'); tm.image = _sk_img(mp, True)
        uv = N.new('ShaderNodeUVMap'); uv.uv_map = "UVMap"
        L.new(uv.outputs[0], tm.inputs[0])
        sp = N.new('ShaderNodeSeparateColor')
        L.new(tm.outputs['Color'], sp.inputs[0])
        mx = N.new('ShaderNodeMath'); mx.operation = 'MAXIMUM'
        L.new(sp.outputs[0], mx.inputs[0]); L.new(at.outputs['Alpha'], mx.inputs[1])
        L.new(mx.outputs[0], rough.inputs[0])
        sss = N.new('ShaderNodeMath'); sss.operation = 'MULTIPLY'; sss.inputs[1].default_value = 0.35
        L.new(sp.outputs[1], sss.inputs[0])
        if 'Subsurface Weight' in bsdf.inputs:
            L.new(sss.outputs[0], bsdf.inputs['Subsurface Weight'])
            bsdf.inputs['Subsurface Radius'].default_value = (1.0, 0.35, 0.2)
            bsdf.inputs['Subsurface Scale'].default_value = 0.03
    else:
        L.new(at.outputs['Alpha'], rough.inputs[0])
    L.new(rough.outputs[0], bsdf.inputs['Roughness'])
    return m


def sk_setup_scene():
    sc = bpy.context.scene
    sc.render.engine = 'BLENDER_EEVEE'
    try:
        sc.eevee.taa_render_samples = 32
    except Exception:
        pass
    sc.view_settings.view_transform = 'AgX'
    try:
        sc.view_settings.look = 'AgX - Medium High Contrast'
    except Exception:
        pass
    if sc.world is None:
        sc.world = bpy.data.worlds.new("World")
    w = sc.world
    w.use_nodes = True
    bg = w.node_tree.nodes.get('Background')
    bg.inputs[0].default_value = (0.42, 0.55, 0.75, 1)
    bg.inputs[1].default_value = 0.9
    sun = bpy.data.objects.get("_Sun")
    if sun is None:
        ld = bpy.data.lights.new("_Sun", 'SUN')
        sun = bpy.data.objects.new("_Sun", ld)
        sc.collection.objects.link(sun)
    sun.data.energy = 4.0
    sun.data.color = (1.0, 0.88, 0.72)
    sun.data.angle = math.radians(3)
    sun.rotation_euler = (math.radians(50), 0, math.radians(140))
    g = bpy.data.objects.get("_Ground")
    if g is None:
        me = bpy.data.meshes.new("_Ground")
        S = 80.0
        me.from_pydata([(-S, -S, 0), (S, -S, 0), (S, S, 0), (-S, S, 0)], [], [(0, 1, 2, 3)])
        g = bpy.data.objects.new("_Ground", me)
        sc.collection.objects.link(g)
        gm = bpy.data.materials.new("_ground")
        gm.use_nodes = True
        gm.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = (0.2, 0.33, 0.09, 1)
        gm.node_tree.nodes['Principled BSDF'].inputs['Roughness'].default_value = 0.9
        me.materials.append(gm)


def sk_shot(path, eye, target, lens=50, res=(900, 600)):
    sc = bpy.context.scene
    sc.render.resolution_x, sc.render.resolution_y = res
    sc.render.resolution_percentage = 100
    cam = bpy.data.objects.get("_SkCam")
    if cam is None:
        cam = bpy.data.objects.new("_SkCam", bpy.data.cameras.new("_SkCam"))
        sc.collection.objects.link(cam)
    cam.data.lens = lens
    cam.data.clip_start = 0.01
    cam.data.clip_end = 500
    cam.location = Vector(eye)
    cam.rotation_euler = (Vector(target) - Vector(eye)).to_track_quat('-Z', 'Y').to_euler()
    sc.camera = cam
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)


def sk_previews(name):
    ob = bpy.data.objects.get(name + "_Mesh")
    arm = bpy.data.objects.get(name)
    sk_setup_scene()
    for o in bpy.data.objects:
        if o.type == 'MESH' and o is not ob and o.name != "_Ground":
            o.hide_render = True
    ob.hide_render = False
    ob.data.materials.clear()
    ob.data.materials.append(sk_prev_material(name))
    vs = [v.co for v in ob.data.vertices]
    mn = Vector((min(v.x for v in vs), min(v.y for v in vs), min(v.z for v in vs)))
    mx = Vector((max(v.x for v in vs), max(v.y for v in vs), max(v.z for v in vs)))
    c = (mn + mx) * 0.5
    Ls = max(mx.y - mn.y, mx.z * 1.1, 0.3)
    H = mx.z
    p = PREV + "/%s_%s%s.png"
    sk_shot(p % (name, "34", TAG), (c.x + Ls * 1.2, c.y + Ls * 1.35, H * 1.05), (c.x, c.y + Ls * 0.05, H * 0.5))
    sk_shot(p % (name, "side", TAG), (c.x + Ls * 2.0, c.y - Ls * 0.1, H * 0.6), (c.x, c.y, H * 0.5))
    sk_shot(p % (name, "back", TAG), (c.x - Ls * 1.3, c.y - Ls * 1.3, H * 1.4), (c.x, c.y, H * 0.45))
    bones = {b.name: (Vector(b.head_local), Vector(b.tail_local)) for b in arm.data.bones}
    hh, ht = bones['Head']
    hc = (hh + ht) * 0.5
    hs = max((ht - hh).length, 0.15)
    sk_shot(p % (name, "head", TAG), (hc.x + hs * 2.6, hc.y + hs * 2.2, hc.z + hs * 0.9), (hc.x, hc.y, hc.z), lens=55)
    sp = bones['Spine'][0]
    sk_shot(p % (name, "flank", TAG), (sp.x + Ls * 0.55, sp.y + Ls * 0.15, sp.z * 0.95), (sp.x, sp.y, sp.z * 0.85), lens=45)


log("START %s %s" % (time.strftime("%H:%M:%S"), NAMES))
for nm in NAMES:
    clear_work()
    for a in [o for o in bpy.data.objects if o.type == 'ARMATURE']:
        bpy.data.objects.remove(a, do_unlink=True)
    t0 = time.time()
    try:
        r = globals()[nm]()
        t1 = time.time()
        if not NOPREV:
            sk_previews(r.split()[0])
        r += "  prev %.0fs" % (time.time() - t1)
    except Exception:
        r = nm + " HATA\n" + traceback.format_exc()
    log("%s  (%.0fs)" % (r, time.time() - t0))
log("DONE %s" % time.strftime("%H:%M:%S"))
