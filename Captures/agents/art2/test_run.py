import sys, os, time, traceback
import bpy
D = "D:/unity oyun/primal/Tools/Blender/"
OUT = "D:/unity oyun/primal/Captures/agents/art2/test"
for f in ("primal_core.py", "primal_assets.py", "primal_creature.py", "primal_texbake.py", "primal_kit.py", "primal_anatomy.py",
          "primal_bestiary.py", "primal_bestiary2.py", "primal_bestiary3.py"):
    exec(open(D + f, encoding="utf-8").read())
CRE_DIR = OUT; TEX_DIR = OUT; PREV_DIR = OUT
names = sys.argv[sys.argv.index('--') + 1:]
for nm in names:
    clear_work()
    for a in [o for o in bpy.data.objects if o.type == 'ARMATURE']:
        bpy.data.objects.remove(a, do_unlink=True)
    t0 = time.time()
    try:
        r = globals()[nm]()
    except Exception:
        r = nm + " HATA\n" + traceback.format_exc()
    with open(OUT + "/test.log", "a", encoding="utf-8") as lf:
        lf.write("%s (%.0fs)\n" % (r, time.time() - t0))
