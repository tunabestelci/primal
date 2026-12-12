import bpy, numpy as np
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath="D:/unity oyun/primal/Captures/agents/art2/test/Hipparion.fbx")
ob = [o for o in bpy.data.objects if o.type == 'MESH'][0]
me = ob.data
print("UVLAYERS", [ (u.name, u.active_render) for u in me.uv_layers])
uv = np.zeros(len(me.loops)*2, np.float32); me.uv_layers[0].data.foreach_get('uv', uv); uv = uv.reshape(-1, 2)
cov = np.load("D:/unity oyun/primal/Captures/agents/art2/test/cov2048.npy")
ij = np.clip((uv * 2048).astype(int), 0, 2047)
hit = cov[ij[:, 1], ij[:, 0]]
print("HIT", hit.mean(), len(uv))
