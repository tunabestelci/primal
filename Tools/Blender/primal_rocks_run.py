# Primal - kaya/sunak dokularini basiz (headless) Blender ile yeniden uretir.
# Kullanim:
#   D:/blender.exe -b --factory-startup --python primal_rocks_run.py -- final boulder:1 boulder:2 spire:1 ...
#   D:/blender.exe -b --factory-startup --python primal_rocks_run.py -- test boulder:2      (Assets'e yazmaz, onizleme)
#   is adlari: boulder:N spire:N basalt:N rock_arch:N shrine_altar   | "rocks" = tum ada kayalari
import sys, os, time, traceback

D = "D:/unity oyun/primal/Tools/Blender/"
argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
mode = argv[0] if argv else "test"
jobs = argv[1:] or ["boulder:2"]
if "rocks" in jobs:
    jobs = [j for j in jobs if j != "rocks"] + ["boulder:1", "boulder:2", "boulder:3", "boulder:4", "spire:1", "spire:2",
                                                "basalt:1", "basalt:2", "rock_arch:1"]

need_altar = any(j.startswith("shrine_altar") for j in jobs)
files = ["primal_core.py", "primal_assets.py", "primal_stonetex.py"]
if need_altar:
    files = ["primal_core.py", "primal_assets.py", "primal_creature.py", "primal_texbake.py", "primal_kit.py",
             "primal_props2.py", "primal_props3.py", "primal_stonetex.py"]
for f in files:
    exec(open(D + f, encoding="utf-8").read())
# factory-startup varsayilan kup/kamera/isik: pisirmeyi ve onizlemeyi bozmasin -> bos sahne
bpy.ops.wm.read_factory_settings(use_empty=True)

TEST_DIR = "D:/unity oyun/primal/Captures/agents/rocks/test"
if 'PREV_DIR' not in globals():
    PREV_DIR = "D:/unity oyun/primal/Captures/blender"     # sunak onizlemeleri (primal_bestiary2 ile ayni)
if mode == "test":
    os.makedirs(TEST_DIR, exist_ok=True)
    STONE_TEX_DIR = TEST_DIR
    STONE_PREVIEW_DIR = TEST_DIR
    STONE_PREVIEW = True
    PREV_DIR = TEST_DIR

    def export_fbx(objs, name, folder=None):      # test: Assets'e FBX yazma
        return None

LOG = "D:/unity oyun/primal/Captures/agents/rocks/bake_%s.log" % mode
with open(LOG, "a", encoding="utf-8") as lf:
    lf.write("== %s %s\n" % (time.strftime("%H:%M:%S"), " ".join(jobs)))
for j in jobs:
    nm, _, arg = j.partition(":")
    clear_work()
    t0 = time.time()
    try:
        r = globals()[nm](int(arg)) if arg else globals()[nm]()
    except Exception:
        r = j + " HATA\n" + traceback.format_exc()
    with open(LOG, "a", encoding="utf-8") as lf:
        lf.write("%s  (%.0fs)\n" % (r, time.time() - t0))
    print(r)
