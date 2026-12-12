import bpy, sys
from mathutils import Vector
name = sys.argv[sys.argv.index('--')+1]; d = sys.argv[sys.argv.index('--')+2]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=d + "/" + name + ".fbx")
ob = [o for o in bpy.data.objects if o.type == 'MESH'][0]
mat = bpy.data.materials.new("m"); mat.use_nodes = True
nt = mat.node_tree; tex = nt.nodes.new('ShaderNodeTexImage'); tex.image = bpy.data.images.load(d + "/" + name + "_A.png")
nt.links.new(tex.outputs[0], nt.nodes['Principled BSDF'].inputs[0])
ob.data.materials.clear(); ob.data.materials.append(mat)
sc = bpy.context.scene; sc.render.engine = 'BLENDER_WORKBENCH'; sc.display.shading.color_type = 'TEXTURE'; sc.display.shading.light = 'STUDIO'
sc.render.resolution_x, sc.render.resolution_y = 800, 500
cd = bpy.data.cameras.new("c"); cam = bpy.data.objects.new("c", cd); sc.collection.objects.link(cam); sc.camera = cam
bb = [ob.matrix_world @ Vector(c) for c in ob.bound_box]; ctr = sum(bb, Vector()) / 8; sz = max((b - ctr).length for b in bb)
cam.location = ctr + Vector((sz * 2.6, 0, sz * 0.4)); cam.rotation_euler = (ctr - cam.location).to_track_quat('-Z', 'Y').to_euler()
sc.render.filepath = "D:/unity oyun/primal/Captures/agents/art2/test/_texprev_" + name + ".png"
bpy.ops.render.render(write_still=True)
