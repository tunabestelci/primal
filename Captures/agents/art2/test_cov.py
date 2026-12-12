import sys
exec(open("D:/unity oyun/primal/Captures/agents/art2/test_run.py", encoding="utf-8").read().split("names = sys.argv")[0])
import numpy as np
_orig = _cov_bake
def _cov_bake(ob, T, size):
    c = _orig(ob, T, size)
    print("COV", size, c.mean())
    np.save(OUT + "/cov%d.npy" % size, c)
    return c
r = hipparion()
print("RES", r)
