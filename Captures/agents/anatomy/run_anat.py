# Anatomi ajani kosucusu: blender -b --factory-startup --python run_anat.py -- [--full] [--tag X] tur1 tur2 ...
# --fast (varsayilan): AO / doku / deri agirligi / FBX yok; sadece sekil + vertex rengi + iskelet -> onizleme kareleri
# --full: AO + otomatik agirlik + FBX (Captures/agents/anatomy/fbx'e; Assets'e YAZMAZ), doku pisirme yok
import sys, time, traceback, os, math, json
import bpy
from mathutils import Vector

D = "D:/unity oyun/primal/Tools/Blender/"
OUT = "D:/unity oyun/primal/Captures/agents/anatomy/"
for f in ("primal_core.py", "primal_assets.py", "primal_creature.py", "primal_texbake.py", "primal_kit.py",
          "primal_anatomy.py", "primal_bestiary.py", "primal_bestiary2.py", "primal_bestiary3.py"):
    exec(open(D + f, encoding="utf-8").read())

ALL = ['hipparion', 'compsognathus', 'protoceratops', 'smilodon', 'entelodon', 'glyptodon', 'megaloceros', 'gastornis',
       'parasaurolophus', 'mammoth', 'triceratops', 'stegosaurus', 'trex', 'woollyrhino', 'cavebear', 'direwolf',
       'ankylosaurus', 'velociraptor', 'megatherium']
args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
FULL = '--full' in args
TAG = ''
if '--tag' in args:
    TAG = args[args.index('--tag') + 1]
    args.remove(TAG)
NAMES = [a.lower() for a in args if not a.startswith('--')] or ALL

# --- yonlendirmeler
CRE_DIR = OUT + "fbx"
SKIN_TABLE = {}
_prev = lambda *a, **k: None
if not FULL:
    bake_ao = lambda *a, **k: None
    Creature._skin = lambda s, body, arm, ranges: None
    export_creature = lambda arm, body, name: ""

LOG = OUT + "run%s.log" % TAG
TIMES = {}


def _timed(cls, nm):
    fn = getattr(cls, nm)

    def w(*a, **k):
        t = time.time()
        r = fn(*a, **k)
        TIMES[nm] = TIMES.get(nm, 0.0) + time.time() - t
        return r
    setattr(cls, nm, w)


for _nm in ('_metaball_mesh', '_retopo', '_apply_bumps', '_relief', '_armature', '_sway_uv'):
    _timed(Creature, _nm)
_pv0 = paint_vertex


def paint_vertex(ob, fn):
    """Ayni sonuc, nokta basina tek cagri (hizli)."""
    t = time.time()
    me = ob.data
    if "Col" in me.color_attributes:
        me.color_attributes.remove(me.color_attributes["Col"])
    attr = me.color_attributes.new("Col", 'FLOAT_COLOR', 'CORNER')
    me.color_attributes.active_color = attr
    vc = [fn(v.co, v.normal) for v in me.vertices]
    lv = [0] * len(me.loops)
    me.loops.foreach_get('vertex_index', lv)
    flat = []
    for i in lv:
        flat.extend(vc[i])
    attr.data.foreach_set('color', flat)
    TIMES['paint'] = TIMES.get('paint', 0.0) + time.time() - t


def log(msg):
    with open(LOG, "a", encoding="utf-8") as lf:
        lf.write(msg + "\n")


def ground():
    ob = bpy.data.objects.get("_Ground")
    if ob is None:
        me = bpy.data.meshes.new("_Ground")
        S = 60.0
        me.from_pydata([(-S, -S, 0), (S, -S, 0), (S, S, 0), (-S, S, 0)], [], [(0, 1, 2, 3)])
        ob = bpy.data.objects.new("_Ground", me)
        bpy.context.scene.collection.objects.link(ob)
        col = me.color_attributes.new("Col", 'FLOAT_COLOR', 'CORNER')
        for d in col.data:
            d.color = (0.5, 0.47, 0.42, 1)
    return ob


def shot(name, path, eye, target, lens=50, res=(800, 560)):
    sc = bpy.context.scene
    sc.render.engine = 'BLENDER_WORKBENCH'
    sh = sc.display.shading
    sh.light = 'STUDIO'
    sh.color_type = 'VERTEX'
    sh.show_shadows = True
    sh.shadow_intensity = 0.45
    sh.show_cavity = True
    sh.cavity_type = 'WORLD'
    sh.cavity_ridge_factor = 0.6
    sh.cavity_valley_factor = 0.8
    sh.show_specular_highlight = True
    sc.display.light_direction = (0.45, -0.35, 0.82)
    sc.render.resolution_x, sc.render.resolution_y = res
    sc.render.resolution_percentage = 100
    sc.render.film_transparent = False
    if sc.world is None:
        sc.world = bpy.data.worlds.new("World")
    sc.world.color = (0.55, 0.58, 0.62)
    cam = bpy.data.objects.get("_AnCam")
    if cam is None:
        cd = bpy.data.cameras.new("_AnCam")
        cam = bpy.data.objects.new("_AnCam", cd)
        bpy.context.scene.collection.objects.link(cam)
    cam.data.lens = lens
    cam.data.clip_start = 0.01
    cam.data.clip_end = 500
    cam.location = Vector(eye)
    d = Vector(target) - Vector(eye)
    cam.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
    sc.camera = cam
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)


def sheet(name):
    ob = bpy.data.objects.get(name + "_Mesh")
    arm = bpy.data.objects.get(name)
    ground()
    for o in bpy.data.objects:
        if o.type == 'MESH' and o not in (ob,) and o.name != "_Ground":
            o.hide_render = True
    vs = [v.co for v in ob.data.vertices]
    mn = Vector((min(v.x for v in vs), min(v.y for v in vs), min(v.z for v in vs)))
    mx = Vector((max(v.x for v in vs), max(v.y for v in vs), max(v.z for v in vs)))
    c = (mn + mx) * 0.5
    L = max(mx.y - mn.y, mx.z * 1.1, 0.3)
    H = mx.z
    bones = {b.name: (Vector(b.head_local), Vector(b.tail_local)) for b in arm.data.bones}
    tiles = []
    p = OUT + "t_%s_%d.png"
    # 1 yan
    shot(name, p % (name, 0), (c.x + L * 2.15, c.y, H * 0.55), (c.x, c.y, H * 0.45), lens=50)
    # 2 on 3/4
    shot(name, p % (name, 1), (c.x + L * 1.25, c.y + L * 1.45, H * 0.95), (c.x, c.y + L * 0.05, H * 0.45), lens=50)
    # 3 arka 3/4 (biraz yukaridan)
    shot(name, p % (name, 2), (c.x - L * 1.35, c.y - L * 1.35, H * 1.5), (c.x, c.y, H * 0.4), lens=50)
    # 4 on ayak yakin (dis yan, hafif on)
    fk = 'HoofF_R' if 'HoofF_R' in bones else 'HoofB_R'
    ft = bones[fk][1]
    fs = max(0.09, bones[fk][0].z * 2.6, H * 0.075)
    shot(name, p % (name, 3), (ft.x + fs * 2.2, ft.y + fs * 1.3, fs * 0.9), (ft.x, ft.y - fs * 0.1, fs * 0.45), lens=60)
    # 5 arka ayak yakin (dis-arka)
    bt = bones['HoofB_R'][1]
    shot(name, p % (name, 4), (bt.x + fs * 2.0, bt.y - fs * 1.6, fs * 1.0), (bt.x, bt.y + fs * 0.1, fs * 0.45), lens=60)
    # 6 bas yakin
    hh, ht = bones['Head']
    hc = (hh + ht) * 0.5
    hs = max((ht - hh).length, 0.15)
    shot(name, p % (name, 5), (hc.x + hs * 2.4, hc.y + hs * 2.0, hc.z + hs * 1.2), (hc.x, hc.y, hc.z + hs * 0.15), lens=50)
    return [p % (name, i) for i in range(6)]


def contact_check(name):
    """Ayak kemigi ucu z=0 mi, mesh tabani zeminde mi"""
    ob = bpy.data.objects.get(name + "_Mesh")
    arm = bpy.data.objects.get(name)
    out = []
    zmin = min(v.co.z for v in ob.data.vertices)
    lows = [v.co for v in ob.data.vertices if v.co.z < -0.01]
    if lows:
        c = sum((Vector(q) for q in lows), Vector()) / len(lows)
        out.append("LOW n=%d at=(%.2f,%.2f,%.2f)" % (len(lows), c.x, c.y, c.z))
    for b in arm.data.bones:
        if b.name.startswith('Hoof'):
            t = b.tail_local
            near = [v.co.z for v in ob.data.vertices if (v.co.x - t.x) ** 2 + (v.co.y - t.y) ** 2 < 0.0004 + (0.03 * max(ob.dimensions)) ** 2]
            out.append("%s tail=(%.3f,%.3f,%.3f) solez=%.3f" % (b.name, t.x, t.y, t.z, min(near) if near else 9))
    return "zmin=%.4f " % zmin + "; ".join(out)


log("START %s %s full=%s" % (time.strftime("%H:%M:%S"), NAMES, FULL))
for nm in NAMES:
    clear_work()
    for a in [o for o in bpy.data.objects if o.type == 'ARMATURE']:
        bpy.data.objects.remove(a, do_unlink=True)
    t0 = time.time()
    try:
        r = globals()[nm]()
        CN = r.split()[0]
        files = sheet(CN)
        r += "  " + contact_check(CN) + "  T:" + " ".join("%s=%.0f" % kv for kv in TIMES.items())
        TIMES.clear()
        with open(OUT + "tiles_%s.json" % CN, "w") as jf:
            json.dump(files, jf)
    except Exception:
        r = nm + " HATA\n" + traceback.format_exc()
    log("%s  (%.0fs)" % (r, time.time() - t0))
log("DONE %s" % time.strftime("%H:%M:%S"))
