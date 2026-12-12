# Primal - yaratik son uretim kosucusu (FBX + dokular dogrudan Assets'e).
#   D:/blender.exe -b --factory-startup --python Tools/Blender/run_creatures.py -- [tur ...] [--parallel N]
# Tur adi verilmezse 19 turun hepsi. --parallel N: turlari N ayri Blender surecine paylastirir (her biri bu betigi
# kendi alt kumesiyle calistirir) ve hepsini bekler. Ilerleme + sure: Captures/blender/creatures.log
# Cikti: Assets/_Game/Art/Models/Creatures/<Tur>.fbx, Assets/_Game/Art/Textures/Creatures/<Tur>_A/_N/_M.png
# Unity'de sonra: PrimalHuntSetup (yaratik kurulumu) ardindan Primal.EditorTools.PrimalSkinSetup.Apply()
import sys, os, time, traceback, subprocess
import bpy

D = os.path.dirname(os.path.abspath(__file__)).replace("\\", "/") + "/"
LOG = "D:/unity oyun/primal/Captures/blender/creatures.log"
ALL = ['hipparion', 'compsognathus', 'protoceratops', 'smilodon', 'entelodon', 'glyptodon', 'megaloceros', 'gastornis',
       'parasaurolophus', 'mammoth', 'triceratops', 'stegosaurus', 'trex', 'woollyrhino', 'cavebear', 'direwolf',
       'ankylosaurus', 'velociraptor', 'megatherium']
# yaklasik sure (s, tek surec, 8 cekirdek): agir turler once baslasin diye paralel dagitimda kullanilir
COST = {'mammoth': 300, 'woollyrhino': 260, 'megatherium': 260, 'cavebear': 240, 'trex': 240, 'triceratops': 240,
        'ankylosaurus': 240, 'stegosaurus': 220, 'parasaurolophus': 220, 'smilodon': 220, 'megaloceros': 220,
        'gastornis': 200, 'entelodon': 200, 'direwolf': 200, 'glyptodon': 200, 'hipparion': 180,
        'protoceratops': 180, 'velociraptor': 170, 'compsognathus': 150}

args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
par = 0
if '--parallel' in args:
    i = args.index('--parallel')
    par = int(args[i + 1])
    del args[i:i + 2]
names = [a.lower() for a in args if not a.startswith('--')] or list(ALL)
bad = [n for n in names if n not in ALL]
if bad:
    raise SystemExit("bilinmeyen tur: %s" % bad)
os.makedirs(os.path.dirname(LOG), exist_ok=True)


def log(m):
    with open(LOG, "a", encoding="utf-8") as lf:
        lf.write(m + "\n")


if par > 1 and len(names) > 1:
    # agir turden hafife, en bos kovaya
    buckets = [[] for _ in range(min(par, len(names)))]
    load = [0] * len(buckets)
    for n in sorted(names, key=lambda n: -COST.get(n, 200)):
        k = load.index(min(load))
        buckets[k].append(n)
        load[k] += COST.get(n, 200)
    log("PARALEL %s %s" % (time.strftime("%H:%M:%S"), buckets))
    t0 = time.time()
    procs = [subprocess.Popen([bpy.app.binary_path, "-b", "--factory-startup", "--python", os.path.abspath(__file__), "--"] + b,
                              stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL) for b in buckets]
    for p in procs:
        p.wait()
    log("PARALEL BITTI %s  (%.0fs)" % (time.strftime("%H:%M:%S"), time.time() - t0))
    raise SystemExit(0)

for f in ("primal_core.py", "primal_assets.py", "primal_creature.py", "primal_texbake.py", "primal_kit.py", "primal_anatomy.py",
          "primal_bestiary.py", "primal_bestiary2.py", "primal_bestiary3.py"):
    if os.path.exists(D + f):
        exec(open(D + f, encoding="utf-8").read())

log("START %s %s" % (time.strftime("%H:%M:%S"), names))
for nm in names:
    clear_work()
    for a in [o for o in bpy.data.objects if o.type == 'ARMATURE']:
        bpy.data.objects.remove(a, do_unlink=True)
    t0 = time.time()
    try:
        r = globals()[nm]()
    except Exception:
        r = nm + " HATA\n" + traceback.format_exc()
    log("%s  (%.0fs)" % (r, time.time() - t0))
log("DONE %s" % time.strftime("%H:%M:%S"))
