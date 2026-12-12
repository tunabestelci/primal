# Blender'da sirayla tur uretir; ilerlemeyi Captures/blender/batch.log'a yazar.
# Kullanim: NAMES = [...]; exec(open(run_batch.py).read())
import traceback
D = "D:/unity oyun/primal/Tools/Blender/"
for f in ("primal_core.py", "primal_assets.py", "primal_creature.py", "primal_texbake.py", "primal_kit.py", "primal_bestiary.py",
          "primal_bestiary2.py", "primal_bestiary3.py", "primal_props2.py", "primal_props3.py"):
    exec(open(D + f, encoding="utf-8").read())
LOG = "D:/unity oyun/primal/Captures/blender/batch.log"
with open(LOG, "w", encoding="utf-8") as lf:
    lf.write("START\n")
for nm in NAMES:
    clear_work()
    for a in [o for o in bpy.data.objects if o.type == 'ARMATURE']:
        bpy.data.objects.remove(a, do_unlink=True)
    try:
        r = globals()[nm]()
    except Exception:
        r = nm + " HATA\n" + traceback.format_exc()
    with open(LOG, "a", encoding="utf-8") as lf:
        lf.write(str(r) + "\n")
with open(LOG, "a", encoding="utf-8") as lf:
    lf.write("DONE\n")
