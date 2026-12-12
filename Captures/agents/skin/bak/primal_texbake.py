# Primal - Yaratik doku pisirme hatti.
# Vertex rengi yerine gercek dokular:
#   _A.png : renk (desen piksel basina hesaplanir) + alfa = kurk uzunlugu maskesi
#   _N.png : teget uzay normal haritasi (pul, kirisik, kil, tuy, boynuz cizgileri)
# Akis: UV ac -> konum/normal/maske/AO'yu goruntuye pisir -> numpy ile tur boyama fonksiyonunu
#       her pikselde calistir -> prosedurel ince detayla carp -> PNG.
# Once primal_core, primal_assets, primal_creature exec edilmeli.

import numpy as np

TEX_DIR = "D:/unity oyun/primal/Assets/_Game/Art/Textures/Creatures"


def _img(name, size, is_float=True, color_space='Non-Color', alpha=True):
    old = bpy.data.images.get(name)
    if old:
        bpy.data.images.remove(old)
    im = bpy.data.images.new(name, size, size, alpha=alpha, float_buffer=is_float)
    im.colorspace_settings.name = color_space
    im.generated_color = (0, 0, 0, 0)
    return im


def _arr(im):
    a = np.empty(im.size[0] * im.size[1] * 4, dtype=np.float32)
    im.pixels.foreach_get(a)
    return a.reshape(im.size[1], im.size[0], 4)


def _lin2srgb(x):
    x = np.clip(x, 0.0, 1.0)
    return np.where(x <= 0.0031308, x * 12.92, 1.055 * np.power(x, 1.0 / 2.4) - 0.055)


def _upscale(a, n):
    """Bilinear buyutme (h,w,c) -> (n,n,c)."""
    h, w = a.shape[:2]
    ys = np.linspace(0, h - 1, n)
    xs = np.linspace(0, w - 1, n)
    y0 = np.floor(ys).astype(int); x0 = np.floor(xs).astype(int)
    y1 = np.minimum(y0 + 1, h - 1); x1 = np.minimum(x0 + 1, w - 1)
    fy = (ys - y0)[:, None, None]; fx = (xs - x0)[None, :, None]
    a00 = a[y0][:, x0]; a01 = a[y0][:, x1]; a10 = a[y1][:, x0]; a11 = a[y1][:, x1]
    return (a00 * (1 - fx) + a01 * fx) * (1 - fy) + (a10 * (1 - fx) + a11 * fx) * fy


def _dilate(rgb, cov, it=6):
    """Kapsanmayan pikselleri komsu ortalamasiyla doldurur (dikis payi)."""
    rgb = rgb.copy(); cov = cov.astype(np.float32)
    for _ in range(it):
        acc = np.zeros_like(rgb); cnt = np.zeros(cov.shape, np.float32)
        for dy, dx in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            acc += np.roll(np.roll(rgb * cov[..., None], dy, 0), dx, 1)
            cnt += np.roll(np.roll(cov, dy, 0), dx, 1)
        fill = (cov == 0) & (cnt > 0)
        rgb[fill] = acc[fill] / cnt[fill][:, None]
        cov = np.where(fill, 1.0, cov)
    return rgb


# ---------------------------------------------------------------- dugum yardimcilari
class _NT:
    def __init__(s, mat):
        s.nt = mat.node_tree
        s.N = s.nt.nodes
        s.L = s.nt.links

    def n(s, typ, **kw):
        nd = s.N.new(typ)
        for k, v in kw.items():
            if k.startswith('in_'):
                key = k[3:]
                key = int(key) if key.isdigit() else key
                nd.inputs[key].default_value = v
            else:
                setattr(nd, k, v)
        return nd

    def link(s, a, b):
        s.L.new(a, b)

    def math(s, op, a, b=None, clamp=False):
        m = s.n('ShaderNodeMath', operation=op, use_clamp=clamp)
        for i, x in enumerate((a, b)):
            if x is None:
                continue
            if isinstance(x, (int, float)):
                m.inputs[i].default_value = x
            else:
                s.link(x, m.inputs[i])
        return m.outputs[0]


def _detail_graph(T, skin, cell, coord):
    """(yukseklik, renk carpani) ciktilari: ten turune gore prosedurel ince detay. coord: obje uzayi."""
    def mapping(scale):
        mp = T.n('ShaderNodeMapping')
        mp.inputs['Scale'].default_value = scale
        T.link(coord, mp.inputs['Vector'])
        return mp.outputs[0]

    def noise(vec, scale, detail=4.0, rough=0.55, dist=0.0):
        nz = T.n('ShaderNodeTexNoise', in_Scale=scale, in_Detail=detail, in_Roughness=rough, in_Distortion=dist)
        T.link(vec, nz.inputs['Vector'])
        return nz.outputs['Fac']

    def voronoi(vec, scale, feature='F1', rnd=1.0):
        vo = T.n('ShaderNodeTexVoronoi', feature=feature, in_Scale=scale, in_Randomness=rnd)
        T.link(vec, vo.inputs['Vector'])
        return vo

    k = 1.0 / cell
    if skin in ('scales', 'shell'):
        big = 1.0 if skin == 'scales' else 0.45
        # buyuk pullar: hucre kubbeleri + aralarda oluk; ustune kucuk pul dokusu
        vo = voronoi(coord, k * big)
        vo_e = voronoi(coord, k * big, feature='DISTANCE_TO_EDGE')
        groove = T.math('SUBTRACT', 1.0, T.math('MULTIPLY', vo_e.outputs['Distance'], 9.0 if skin == 'scales' else 5.0, clamp=True))
        dome = T.math('SUBTRACT', 1.0, vo.outputs['Distance'])
        small = voronoi(coord, k * 3.2, feature='DISTANCE_TO_EDGE')
        sm = T.math('MULTIPLY', small.outputs['Distance'], 6.0, clamp=True)
        h = T.math('ADD', T.math('MULTIPLY', dome, 0.7), T.math('MULTIPLY', sm, 0.25))
        h = T.math('SUBTRACT', h, T.math('MULTIPLY', groove, 0.6))
        cellcol = T.n('ShaderNodeSeparateColor')
        T.link(vo.outputs['Color'], cellcol.inputs[0])
        cm = T.math('ADD', 0.86, T.math('MULTIPLY', cellcol.outputs[0], 0.22))
        cm = T.math('SUBTRACT', cm, T.math('MULTIPLY', groove, 0.28))
        cm = T.math('ADD', cm, T.math('MULTIPLY', T.math('SUBTRACT', noise(coord, k * 0.35), 0.5), 0.25))
        return h, cm
    if skin == 'hide':
        # kalin deri: uzun kirisiklar (cizgili gurultu sirti) + gozenek
        st = mapping((1.0, 1.0, 3.2))
        nz = noise(st, k * 0.9, 6.0, 0.6, 0.4)
        crease = T.math('SUBTRACT', 1.0, T.math('MULTIPLY', T.math('ABSOLUTE', T.math('SUBTRACT', nz, 0.5)), 7.0, clamp=True))
        pores = voronoi(coord, k * 5.0)
        pr = T.math('MULTIPLY', pores.outputs['Distance'], 1.0)
        h = T.math('SUBTRACT', T.math('ADD', T.math('MULTIPLY', noise(coord, k * 0.4, 3.0), 0.6), T.math('MULTIPLY', pr, 0.2)), T.math('MULTIPLY', crease, 0.55))
        cm = T.math('ADD', 0.9, T.math('MULTIPLY', T.math('SUBTRACT', noise(coord, k * 0.25, 3.0), 0.5), 0.35))
        cm = T.math('SUBTRACT', cm, T.math('MULTIPLY', crease, 0.18))
        return h, cm
    if skin == 'fur':
        # kil tutamlari: dikey uzamis ince gurultu (yanlarda asagi akar) + tutam kumelenmesi
        st = mapping((1.0, 1.0, 0.18))
        strands = noise(st, k * 2.2, 8.0, 0.75)
        clump = voronoi(mapping((1.0, 1.0, 0.45)), k * 0.7)
        cl = T.math('SUBTRACT', 1.0, T.math('MULTIPLY', clump.outputs['Distance'], 1.2, clamp=True))
        h = T.math('ADD', T.math('MULTIPLY', strands, 0.75), T.math('MULTIPLY', cl, 0.45))
        cm = T.math('ADD', 0.72, T.math('MULTIPLY', strands, 0.42))
        cm = T.math('ADD', cm, T.math('MULTIPLY', cl, 0.12))
        return h, cm
    if skin == 'feather':
        # ust uste binmis tuyler: geriye uzatilmis hucreler, hucre icinde koke dogru koyulasma
        st = mapping((1.0, 0.55, 1.0))
        vo = voronoi(st, k * 0.9)
        e = voronoi(st, k * 0.9, feature='DISTANCE_TO_EDGE')
        rim = T.math('MULTIPLY', e.outputs['Distance'], 7.0, clamp=True)
        vane = noise(mapping((1.0, 1.0, 0.12)), k * 4.0, 4.0, 0.6)
        h = T.math('ADD', T.math('MULTIPLY', rim, 0.6), T.math('MULTIPLY', vane, 0.35))
        cm = T.math('ADD', 0.74, T.math('MULTIPLY', rim, 0.26))
        cm = T.math('ADD', cm, T.math('MULTIPLY', T.math('SUBTRACT', vane, 0.5), 0.2))
        return h, cm
    if skin == 'stone':
        # kirik catlak aglari (iki olcek) + gozenek + tane + katman
        cr = voronoi(mapping((1.0, 1.0, 1.5)), k * 0.3, feature='DISTANCE_TO_EDGE')
        crack = T.math('SUBTRACT', 1.0, T.math('MULTIPLY', cr.outputs['Distance'], 16.0, clamp=True))
        cr2 = voronoi(coord, k * 1.0, feature='DISTANCE_TO_EDGE')
        crack2 = T.math('SUBTRACT', 1.0, T.math('MULTIPLY', cr2.outputs['Distance'], 9.0, clamp=True))
        pits = voronoi(coord, k * 3.5)
        pit = T.math('SUBTRACT', 1.0, T.math('MULTIPLY', pits.outputs['Distance'], 2.6, clamp=True))
        pit = T.math('POWER', pit, 3.0)
        grain = noise(coord, k * 2.6, 8.0, 0.72)
        big = noise(coord, k * 0.22, 5.0, 0.55, 0.3)
        strata = noise(mapping((0.08, 0.08, 1.0)), k * 0.6, 3.0, 0.5)
        h = T.math('ADD', T.math('MULTIPLY', big, 0.9), T.math('MULTIPLY', grain, 0.32))
        h = T.math('ADD', h, T.math('MULTIPLY', strata, 0.25))
        h = T.math('SUBTRACT', h, T.math('MULTIPLY', crack, 0.75))
        h = T.math('SUBTRACT', h, T.math('MULTIPLY', crack2, 0.3))
        h = T.math('SUBTRACT', h, T.math('MULTIPLY', pit, 0.3))
        cm = T.math('ADD', 0.92, T.math('MULTIPLY', T.math('SUBTRACT', big, 0.5), 0.4))
        cm = T.math('ADD', cm, T.math('MULTIPLY', T.math('SUBTRACT', grain, 0.5), 0.3))
        cm = T.math('ADD', cm, T.math('MULTIPLY', T.math('SUBTRACT', strata, 0.5), 0.2))
        cm = T.math('SUBTRACT', cm, T.math('MULTIPLY', crack, 0.42))
        cm = T.math('SUBTRACT', cm, T.math('MULTIPLY', crack2, 0.15))
        cm = T.math('SUBTRACT', cm, T.math('MULTIPLY', pit, 0.18))
        return h, cm
    # 'smooth'
    h = noise(coord, k * 0.5, 4.0)
    cm = T.math('ADD', 0.92, T.math('MULTIPLY', T.math('SUBTRACT', h, 0.5), 0.2))
    return h, cm


def _bake_mat(ob, skin, cell, bump):
    mat = bpy.data.materials.new("PRIMAL_TexBake")
    mat.use_nodes = True
    T = _NT(mat)
    for nd in list(T.N):
        T.N.remove(nd)
    out = T.n('ShaderNodeOutputMaterial')
    tc = T.n('ShaderNodeTexCoord')
    geo = T.n('ShaderNodeNewGeometry')
    col = T.n('ShaderNodeAttribute', attribute_name="Col")
    msk = T.n('ShaderNodeAttribute', attribute_name="Mask")
    em = T.n('ShaderNodeEmission', in_Strength=1.0)
    bsdf = T.n('ShaderNodeBsdfPrincipled')
    sep = T.n('ShaderNodeSeparateColor')
    T.link(msk.outputs['Color'], sep.inputs[0])
    body = sep.outputs[0]

    h_skin, cm_skin = _detail_graph(T, skin, cell, tc.outputs['Object'])
    # parcalar (boynuz, dis, tirnak): boyuna ince cizgi; gozler (parlaklik>0.9) puruzsuz
    pn = T.n('ShaderNodeTexNoise', in_Scale=1.0 / cell * 1.6, in_Detail=6.0)
    T.link(tc.outputs['Object'], pn.inputs['Vector'])
    gl = col.outputs['Alpha']
    eye = T.math('GREATER_THAN', gl, 0.9)
    h_part = T.math('MULTIPLY', pn.outputs['Fac'], T.math('SUBTRACT', 1.0, eye))
    cm_part = T.math('ADD', 0.94, T.math('MULTIPLY', T.math('SUBTRACT', pn.outputs['Fac'], 0.5), T.math('MULTIPLY', T.math('SUBTRACT', 1.0, eye), 0.25)))

    def lerp(a, b, t):
        return T.math('ADD', a, T.math('MULTIPLY', T.math('SUBTRACT', b, a), t))
    h = lerp(T.math('MULTIPLY', h_part, 0.4), h_skin, body)
    coarse = None
    if skin != 'stone':
        # orta olcek kabartma: kas/yag kabarikliklari + derin deri kivrimlari (boyun, eklem, karin)
        kc = 1.0 / cell
        mn = T.n('ShaderNodeTexNoise', in_Scale=kc * 0.075, in_Detail=3.0, in_Roughness=0.5)
        T.link(tc.outputs['Object'], mn.inputs['Vector'])
        fm = T.n('ShaderNodeMapping')
        fm.inputs['Scale'].default_value = (1.0, 1.0, 2.6)
        T.link(tc.outputs['Object'], fm.inputs['Vector'])
        fn_ = T.n('ShaderNodeTexNoise', in_Scale=kc * 0.13, in_Detail=2.0, in_Roughness=0.45)
        T.link(fm.outputs[0], fn_.inputs['Vector'])
        fold = T.math('SUBTRACT', 1.0, T.math('MULTIPLY', T.math('ABSOLUTE', T.math('SUBTRACT', fn_.outputs['Fac'], 0.5)), 9.0, clamp=True))
        fold = T.math('POWER', fold, 2.0)
        h_mid = T.math('SUBTRACT', T.math('MULTIPLY', mn.outputs['Fac'], 0.9), T.math('MULTIPLY', fold, 0.55))
        h_mid = T.math('MULTIPLY', h_mid, body)
        coarse = T.n('ShaderNodeBump', in_Strength=min(1.0, bump * 0.9), in_Distance=cell * 1.8)
        T.link(h_mid, coarse.inputs['Height'])
        cm_mod = T.math('SUBTRACT', cm_skin, T.math('MULTIPLY', fold, 0.13))
        cm_mod = T.math('ADD', cm_mod, T.math('MULTIPLY', T.math('SUBTRACT', mn.outputs['Fac'], 0.5), 0.14))
        cm = lerp(cm_part, cm_mod, body)
    else:
        cm = lerp(cm_part, cm_skin, body)

    bp = T.n('ShaderNodeBump', in_Strength=min(1.0, bump * 1.25), in_Distance=cell * 0.5)
    T.link(h, bp.inputs['Height'])
    if coarse is not None:
        T.link(coarse.outputs['Normal'], bp.inputs['Normal'])
    T.link(bp.outputs['Normal'], bsdf.inputs['Normal'])

    tex = T.n('ShaderNodeTexImage')
    T.N.active = tex
    T.tex = tex
    T.out, T.em, T.bsdf = out, em, bsdf
    T.sockets = {
        'pos': tc.outputs['Object'], 'nrm': geo.outputs['Normal'],
        'col': col.outputs['Color'], 'msk': msk.outputs['Color'], 'gloss': gl, 'cm': cm,
    }
    return mat, T


def _bake_emit(ob, T, im, socket):
    T.tex.image = im
    T.N.active = T.tex
    for l in list(T.out.inputs['Surface'].links):
        T.L.remove(l)
    for l in list(T.em.inputs['Color'].links):
        T.L.remove(l)
    s = T.sockets[socket]
    if s.type == 'VALUE':
        cc = T.n('ShaderNodeCombineColor')
        for i in range(3):
            T.link(s, cc.inputs[i])
        s = cc.outputs[0]
    T.link(s, T.em.inputs['Color'])
    T.link(T.em.outputs[0], T.out.inputs['Surface'])
    bpy.context.scene.cycles.samples = 1
    bpy.ops.object.bake(type='EMIT', margin=6, margin_type='EXTEND', use_clear=True)


def _bake_kind(ob, T, im, kind, samples):
    T.tex.image = im
    T.N.active = T.tex
    for l in list(T.out.inputs['Surface'].links):
        T.L.remove(l)
    T.link(T.bsdf.outputs[0], T.out.inputs['Surface'])
    bpy.context.scene.cycles.samples = samples
    if kind == 'NORMAL':
        bpy.ops.object.bake(type='NORMAL', normal_space='TANGENT', margin=8, margin_type='EXTEND', use_clear=True)
    else:
        bpy.ops.object.bake(type=kind, margin=6, margin_type='EXTEND', use_clear=True)


def tex_bake(C, ob, nb, size=2048, eval_size=1024, ao_strength=0.6, ao_dist=0.3):
    """C.skin: 'scales' | 'hide' | 'fur' | 'feather' | 'shell' | 'smooth'
       C.cell: detay hucre boyu (m). C.bump: normal gucu. C.fur_fn(co,n)->0..1 (kurk uzunlugu maskesi)."""
    import os, time
    t0 = time.time()
    os.makedirs(TEX_DIR, exist_ok=True)
    me = ob.data
    skin = C.skin
    cell = getattr(C, 'cell', None) or max(ob.dimensions) * 0.012
    bump = getattr(C, 'bump', 0.6)
    fur_fn = getattr(C, 'fur_fn', None)

    # --- UV
    for o in bpy.context.view_layer.objects:
        o.select_set(False)
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    while me.uv_layers:
        me.uv_layers.remove(me.uv_layers[0])
    me.uv_layers.new(name="UVMap")
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(58), island_margin=0.0035, area_weight=0.0, correct_aspect=True, scale_to_bounds=False)
    bpy.ops.object.mode_set(mode='OBJECT')
    # doku alaninin cogu govdeye: parca (tutam, dis, boynuz) adalarini kucult, sonra yeniden paketle
    import bmesh as _bm
    bmu = _bm.new()
    bmu.from_mesh(me)
    uvl = bmu.loops.layers.uv.active
    part_k = getattr(C, 'part_uv', 0.15)
    for f in bmu.faces:
        if all(v.index >= nb for v in f.verts):
            for l in f.loops:
                l[uvl].uv = l[uvl].uv * part_k
    bmu.to_mesh(me)
    bmu.free()
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.select_all(action='SELECT')
    try:
        bpy.ops.uv.pack_islands(rotate=True, margin=0.0035)
    except Exception as e:
        print("pack", e)
    bpy.ops.object.mode_set(mode='OBJECT')

    # --- maske: R = govde, G = kurk uzunlugu
    if "Mask" in me.color_attributes:
        me.color_attributes.remove(me.color_attributes["Mask"])
    mk = me.color_attributes.new("Mask", 'FLOAT_COLOR', 'POINT')
    eyes = [(pb.eye_center, pb.eye_r) for pb, bone in C.parts if getattr(pb, 'eye_center', None) is not None]
    for v in me.vertices:
        if v.index < nb:
            f = fur_fn(v.co, v.normal) if fur_fn else (1.0 if skin in ('fur', 'feather') else 0.0)
            for ec, er in eyes:      # goz cevresi kisa kil: kurk kabuklari gozu ortmesin
                f *= smoothstep(er * 1.3, er * 3.2, (v.co - ec).length)
            mk.data[v.index].color = (1.0, clamp01(f), 0.0, 1.0)
        else:
            mk.data[v.index].color = (0.0, 0.0, 0.0, 1.0)
    me.color_attributes.active_color = me.color_attributes["Col"]

    sc = bpy.context.scene
    prev_engine = sc.render.engine
    sc.render.engine = 'CYCLES'
    sc.cycles.device = 'CPU'
    if sc.world is None:
        sc.world = bpy.data.worlds.new("World")
    sc.world.light_settings.distance = ao_dist
    sc.render.bake.target = 'IMAGE_TEXTURES'

    old_mats = [m for m in me.materials]
    mat, T = _bake_mat(ob, skin, cell, bump)
    me.materials.clear()
    me.materials.append(mat)

    E = eval_size
    P = _img("_P", E); Nn = _img("_Nn", E); M = _img("_M", E); V = _img("_V", E); AO = _img("_AO", E)
    D = _img("_D", size)
    NM = _img("_NM", size, is_float=False)
    _bake_emit(ob, T, P, 'pos')
    _bake_emit(ob, T, Nn, 'nrm')
    _bake_emit(ob, T, M, 'msk')
    _bake_emit(ob, T, V, 'col')
    _bake_emit(ob, T, D, 'cm')
    _bake_kind(ob, T, AO, 'AO', 24)
    _bake_kind(ob, T, NM, 'NORMAL', 1)
    t1 = time.time()

    p = _arr(P); n = _arr(Nn); m = _arr(M); vc = _arr(V); ao = _arr(AO)
    cov = p[..., 3] > 0.5
    rgb = vc[..., :3].copy()
    body = cov & (m[..., 0] > 0.5)
    ys, xs = np.nonzero(body)
    fn = getattr(C, 'paint_fn', None)
    fn2 = getattr(C, 'paint_fn2', None)
    pv, nv = p[ys, xs, :3], n[ys, xs, :3]
    if fn2 is not None or fn is not None:
        base = vc[ys, xs, :3]
        out = np.empty((len(ys), 3), np.float32)
        for i in range(len(ys)):
            if fn2 is not None:
                c = fn2(Vector(pv[i]), Vector(nv[i]).normalized(), base[i])
            else:
                c = fn(Vector(pv[i]), Vector(nv[i]).normalized())
            out[i] = (c[0], c[1], c[2])
        rgb[ys, xs] = out
    a = ao[..., 0]
    rgb *= (1.0 - ao_strength + ao_strength * a)[..., None]
    rgb = _dilate(rgb, cov, 8)
    furm = _dilate(m[..., 1:2].repeat(3, axis=2), cov, 8)[..., 0]
    t2 = time.time()

    big = _upscale(rgb, size)
    fur_big = _upscale(furm[..., None], size)[..., 0]
    darr = _arr(D)
    d = darr[..., 0]
    cov2 = darr[..., 3] > 0.5
    big *= np.where(cov2, np.clip(d, 0.3, 1.6), 1.0)[..., None]
    # adalar arasi bosluklar: mip seviyelerinde siyah dikis olmasin
    big = _dilate(big, cov2, 10)
    mean = big[cov2].mean(axis=0) if cov2.any() else np.array([0.5, 0.5, 0.5])
    filled = _dilate(cov2.astype(np.float32)[..., None].repeat(3, 2), cov2, 10)[..., 0] > 0
    big[~filled] = mean
    out_a = np.empty((size, size, 4), np.float32)
    out_a[..., :3] = _lin2srgb(big)
    out_a[..., 3] = np.clip(fur_big, 0, 1)

    A = _img(C.name + "_A", size, is_float=False, color_space='sRGB')
    A.alpha_mode = 'STRAIGHT'
    A.pixels.foreach_set(out_a.ravel())
    tdir = getattr(C, 'tex_dir', None) or TEX_DIR
    os.makedirs(tdir, exist_ok=True)
    A.filepath_raw = tdir + "/" + C.name + "_A.png"
    A.file_format = 'PNG'
    A.save()
    NM.filepath_raw = tdir + "/" + C.name + "_N.png"
    NM.file_format = 'PNG'
    NM.save()

    # temizle, malzemeyi geri koy
    me.materials.clear()
    for om in old_mats:
        me.materials.append(om)
    bpy.data.materials.remove(mat)
    for im in (P, Nn, M, V, AO, D, A, NM):
        bpy.data.images.remove(im)
    if "Mask" in me.color_attributes:
        me.color_attributes.remove(me.color_attributes["Mask"])
    me.color_attributes.active_color = me.color_attributes["Col"]
    sc.render.engine = prev_engine
    return "bake %.0fs paint %.0fs px=%d" % (t1 - t0, t2 - t1, len(ys))


# tur -> (ten, hucre boyu m, normal gucu)
SKIN_TABLE = {
    'Hipparion': ('fur', 0.02, 0.5), 'Compsognathus': ('scales', 0.012, 0.7), 'Protoceratops': ('scales', 0.028, 0.8),
    'Smilodon': ('fur', 0.02, 0.5), 'Entelodon': ('fur', 0.026, 0.6), 'Glyptodon': ('shell', 0.05, 0.9),
    'Megaloceros': ('fur', 0.024, 0.5), 'Gastornis': ('feather', 0.035, 0.7), 'Parasaurolophus': ('scales', 0.06, 0.8),
    'Mammoth': ('fur', 0.05, 0.7), 'Triceratops': ('scales', 0.08, 0.9), 'Stegosaurus': ('scales', 0.065, 0.85),
    'TRex': ('scales', 0.075, 0.9),
    'WoollyRhino': ('fur', 0.04, 0.6), 'CaveBear': ('fur', 0.03, 0.6), 'DireWolf': ('fur', 0.016, 0.5),
    'Ankylosaurus': ('scales', 0.06, 1.0), 'Velociraptor': ('feather', 0.016, 0.7), 'Megatherium': ('fur', 0.045, 0.65),
}



# ======================================================================
# Statik dekor (kaya, sunak taslari): vertex rengi taban + tas detayi + liken/yosun/akinti boyamasi

PROP_TEX_DIR = "D:/unity oyun/primal/Assets/_Game/Art/Textures/Props"


def stone_paint(seed=0.0, lichen=1.0, streak=1.0, dirt=1.0):
    def f(co, n, base):
        c = Vector((float(base[0]), float(base[1]), float(base[2])))
        q = co + Vector((seed * 3.1, seed * 1.7, 0))
        # renk dalgalanmasi (mineral damarlari, sicak/soguk lekeler)
        tone = noise.noise(q * 0.9)
        c = c * (1.0 + tone * 0.12)
        vein = abs(noise.noise(q * Vector((0.6, 0.6, 2.4)) + Vector((9, 0, 0))))
        c = c.lerp(c * 1.25, smoothstep(0.03, 0.0, vein) * 0.5)
        # dikey su akintisi izleri (yan yuzlerde koyu seritler)
        side = 1.0 - abs(n.z)
        st = noise.noise(Vector((q.x * 3.0, q.y * 3.0, q.z * 0.25)))
        c = c * (1.0 - smoothstep(0.15, 0.45, st) * side * 0.22 * streak)
        # alt kisimlarda toprak/kir
        c = c.lerp(Vector((0.24, 0.19, 0.14)), smoothstep(0.35, 0.0, co.z) * 0.45 * dirt)
        # kabuk likeni: sari-turuncu ve soluk yesil lekeler (ust ve yan yuzler)
        up = smoothstep(-0.2, 0.7, n.z)
        l1 = smoothstep(0.38, 0.5, noise.noise(q * 4.2 + Vector((3, 1, 7)))) * smoothstep(0.1, 0.4, noise.noise(q * 0.8))
        l2 = smoothstep(0.42, 0.52, noise.noise(q * 6.5 + Vector((11, 5, 2))))
        c = c.lerp(Vector((0.62, 0.48, 0.18)), l1 * up * 0.55 * lichen)
        c = c.lerp(Vector((0.58, 0.62, 0.52)), l2 * up * 0.4 * lichen)
        # kucuk koyu benekler
        sp = noise.noise(q * 22.0)
        c = c * (1.0 - smoothstep(0.55, 0.7, sp) * 0.25)
        return (max(0.0, c.x), max(0.0, c.y), max(0.0, c.z))
    return f


class _StaticBake:
    pass


def tex_bake_static(ob, name, skin='stone', cell=0.06, bump=0.9, size=2048, eval_size=1024, seed=0.0,
                    lichen=1.0, streak=1.0, dirt=1.0, ao_strength=0.55, ao_dist=0.5):
    """Statik mesh: tum yuzey 'govde'; vertex rengi uzerine tas detayi. Malzemeyi PRIMAL_Tex_<name> yapar."""
    C = _StaticBake()
    C.name = name
    C.skin = skin
    C.cell = cell
    C.bump = bump
    C.parts = []
    C.part_uv = 1.0
    C.fur_fn = lambda co, n: 0.0
    C.paint_fn = None
    C.paint_fn2 = stone_paint(seed, lichen, streak, dirt) if skin == 'stone' else None
    C.tex_dir = PROP_TEX_DIR
    if "Col" not in ob.data.color_attributes:
        return "%s: renk yok" % name
    r = tex_bake(C, ob, len(ob.data.vertices), size=size, eval_size=eval_size, ao_strength=ao_strength, ao_dist=ao_dist)
    # ilk slot (PRIMAL_Solid) -> dokulu malzeme adi (Unity'de M_<name> ile eslenir)
    mname = "PRIMAL_Tex_" + name
    m = bpy.data.materials.get(mname) or bpy.data.materials.new(mname)
    if len(ob.data.materials) == 0:
        ob.data.materials.append(m)
    else:
        ob.data.materials[0] = m
    return r
