import bpy, glob, os, sys
from mathutils import Vector
root = sys.argv[sys.argv.index('--')+1]
for f in sorted(glob.glob(os.path.join(root,'*.fbx'))):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    try: bpy.ops.import_scene.fbx(filepath=f)
    except Exception as e: print('EYE', os.path.basename(f), 'ERR', e); continue
    for o in [o for o in bpy.data.objects if o.type=='MESH']:
        m=o.data
        if 'Head' not in o.vertex_groups: continue
        hi=o.vertex_groups['Head'].index
        # weld by position
        key={}; par=[]
        idx=[0]*len(m.vertices)
        for i,v in enumerate(m.vertices):
            k=(round(v.co.x,5),round(v.co.y,5),round(v.co.z,5))
            if k not in key: key[k]=len(par); par.append(len(par))
            idx[i]=key[k]
        def find(a):
            while par[a]!=a: par[a]=par[par[a]]; a=par[a]
            return a
        for e in m.edges:
            a,b=find(idx[e.vertices[0]]),find(idx[e.vertices[1]])
            if a!=b: par[a]=b
        col=m.color_attributes[0] if len(m.color_attributes) else None
        vc={}
        if col:
            if col.domain=='CORNER':
                for l in m.loops: vc[l.vertex_index]=tuple(col.data[l.index].color)
            else:
                for i in range(len(m.vertices)): vc[i]=tuple(col.data[i].color)
        isl={}
        for i in range(len(m.vertices)): isl.setdefault(find(idx[i]),[]).append(i)
        mw=o.matrix_world; c=[]
        for vs in isl.values():
            pts={idx[i]:mw@m.vertices[i].co for i in vs}
            n=len(pts)
            if n<30 or n>400: continue
            head=sum(1 for i in vs if any(g.group==hi and g.weight>0.6 for g in m.vertices[i].groups))/len(vs)
            if head<0.9: continue
            P=list(pts.values()); ce=sum(P,Vector())/n
            d=[(p-ce).length for p in P]; r=sum(d)/n
            dev=(max(d)-min(d))/r
            cc=[vc.get(i,(0,0,0,0)) for i in vs]; a=[sum(q[k] for q in cc)/len(cc) for k in range(4)]
            if dev<0.35: c.append((r,n,dev,ce,a))
        c.sort(key=lambda t:-t[0])
        print('EYE',os.path.basename(f),o.name,len(m.vertices),' || '.join('r%.3f n%d dev%.2f (%.2f %.2f %.2f) rgba %.2f %.2f %.2f %.2f'%(t[0],t[1],t[2],*t[3],*t[4]) for t in c[:6]))
