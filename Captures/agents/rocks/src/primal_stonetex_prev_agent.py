# Primal - Stilize dogal tas dokusu (ada kayalari + sunak taslari).
# "How to Fish" yumusak stiline uygun: catlak agi YOK. Buyuk olcekli yumusak form golgesi, kayaya gore
# granit benegi / bazalt gozenegi / kumtasi katmanlari, hafif renk dalgalanmasi, ust yuzlerde yumusak yosun,
# yanlarda seyrek liken ve su izi, tabanda toprak. Kivrim/oyuklar sadece geometrinin katlandigi yerde (AO'dan).
#
# Akis:  UV (smart project + esit texel yogunlugu + paketle)
#        -> dusuk cozunurlukte (size/2) yumusak alanlar: konum, normal, gurultuler, AO (zemin duzlemiyle), sivrilik
#        -> tam cozunurlukte ince alanlar: ince gurultu, tane, benek
#        -> numpy ile albedo (Python piksel dongusu yok)
#        -> yosun maskesi + AO goruntusu ile yukseklik grafigi -> Bump -> teget uzay NORMAL pisirme
#        -> <Ad>_A.png (sRGB) + <Ad>_N.png ; malzeme slotu PRIMAL_Tex_<Ad>
# Yalnizca primal_core'a (hexc, work_collection) dayanir; primal_texbake'e dokunmaz.
#
# Kullanim:  stone_bake(ob, "Boulder_1", kind='granite', size=2048, seed=1, tint=(r,g,b))
#   kind: 'granite' (iri kayalar) | 'basalt' (sutunlar) | 'sandstone' (kule, kemer) | 'altar' (vertex renkli sunak taslari)

import numpy as np

STONE_TEX_DIR = "D:/unity oyun/primal/Assets/_Game/Art/Textures/Props"
STONE_PREVIEW_DIR = "D:/unity oyun/primal/Captures/agents/rocks"
STONE_PREVIEW = False     # True: her pisirmeden sonra Cycles onizleme PNG'si


def _sc3(h):
    c = hexc(h)
    return np.array(c[:3], np.float32)


# Tur tablosu. Dalga boylari metre (obje uzayi); genlikler metre (yukseklik).
STONE_KINDS = {
    'granite': dict(
        light=_sc3('BBB4A8'), mid=_sc3('9A958D'), dark=_sc3('75726E'),
        lam_large=2.4, lam_mid=0.7, lam_fine=0.13, lam_grain=0.035, lam_speck=0.02,
        a_large=0.16, a_mid=0.035, a_fine=0.004, a_crev=0.05, a_band=0.0, a_vert=0.0,
        var=1.0, grain=0.06, speck=0.85, form=1.0, ao_min=0.58, edge=1.0,
        streak=0.7, lichen=0.8, moss=1.0, moss_bias=0.0, dirt=1.0),
    'basalt': dict(
        light=_sc3('70737A'), mid=_sc3('595D64'), dark=_sc3('43464D'),
        lam_large=2.0, lam_mid=0.55, lam_fine=0.09, lam_grain=0.03, lam_speck=0.02,
        a_large=0.06, a_mid=0.02, a_fine=0.004, a_crev=0.03, a_band=0.0, a_vert=0.006,
        var=0.8, grain=0.07, speck=0.45, form=1.0, ao_min=0.6, edge=1.4,
        streak=1.0, lichen=1.0, moss=0.8, moss_bias=0.16, dirt=0.8),
    'sandstone': dict(
        light=_sc3('D9BE98'), mid=_sc3('C3A07C'), dark=_sc3('9E7A5C'),
        bands=[_sc3('C9A57F'), _sc3('B78F6C'), _sc3('D8BE97'), _sc3('A98064'), _sc3('CDAE88'), _sc3('BC9372')],
        lam_large=3.2, lam_mid=0.9, lam_fine=0.16, lam_grain=0.05, lam_speck=0.05, lam_band=0.85, warp=0.7,
        a_large=0.22, a_mid=0.045, a_fine=0.005, a_crev=0.08, a_band=0.045, a_vert=0.0,
        var=0.8, grain=0.05, speck=0.25, form=1.0, ao_min=0.6, edge=0.8,
        streak=0.8, lichen=0.6, moss=0.9, moss_bias=0.06, dirt=0.6),
    'altar': dict(
        light=_sc3('B2ADA6'), mid=_sc3('928E89'), dark=_sc3('6F6C6A'),
        lam_large=1.6, lam_mid=0.45, lam_fine=0.09, lam_grain=0.025, lam_speck=0.022,
        a_large=0.05, a_mid=0.012, a_fine=0.0025, a_crev=0.02, a_band=0.0, a_vert=0.0,
        var=0.5, grain=0.05, speck=0.6, form=0.6, ao_min=0.62, edge=0.8,
        streak=0.4, lichen=0.5, moss=0.0, moss_bias=0.0, dirt=0.5),
}

MOSS_LIGHT = _sc3('8DB04E')
MOSS_DARK = _sc3('557E36')
LICHEN_SAGE = _sc3('A9B293')
LICHEN_OCHRE = _sc3('C9A253')
DIRT_COL = _sc3('6C5843')


# ---------------------------------------------------------------- goruntu / numpy yardimcilari
def _st_img(name, size, is_float=True, cs='Non-Color'):
    old = bpy.data.images.get(name)
    if old:
        bpy.data.images.remove(old)
    im = bpy.data.images.new(name, size, size, alpha=True, float_buffer=is_float)
    im.colorspace_settings.name = cs
    im.generated_color = (0, 0, 0, 0)
    return im


def _st_arr(im):
    a = np.empty(im.size[0] * im.size[1] * 4, dtype=np.float32)
    im.pixels.foreach_get(a)
    return a.reshape(im.size[1], im.size[0], 4)


def _st_srgb(x):
    x = np.clip(x, 0.0, 1.0)
    return np.where(x <= 0.0031308, x * 12.92, 1.055 * np.power(x, 1.0 / 2.4) - 0.055)


def _ss(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def _up(a, n):
    """Tek kanal (h,w) -> (n,n) bilineer; piksel merkezleri hizali."""
    h, w = a.shape
    ys = np.clip((np.arange(n) + 0.5) * (h / n) - 0.5, 0, h - 1)
    xs = np.clip((np.arange(n) + 0.5) * (w / n) - 0.5, 0, w - 1)
    y0 = np.floor(ys).astype(np.int32); x0 = np.floor(xs).astype(np.int32)
    y1 = np.minimum(y0 + 1, h - 1); x1 = np.minimum(x0 + 1, w - 1)
    fy = (ys - y0).astype(np.float32)[:, None]; fx = (xs - x0).astype(np.float32)[None, :]
    top = a[y0][:, x0] * (1 - fx) + a[y0][:, x1] * fx
    bot = a[y1][:, x0] * (1 - fx) + a[y1][:, x1] * fx
    return (top * (1 - fy) + bot * fy).astype(np.float32)


# ---------------------------------------------------------------- dugum yardimcisi
class _SNT:
    def __init__(s, mat):
        s.nt = mat.node_tree
        s.N = s.nt.nodes
        s.L = s.nt.links

    def n(s, typ, **kw):
        nd = s.N.new(typ)
        for k, v in kw.items():
            if k.startswith('in_'):
                nd.inputs[k[3:]].default_value = v
            else:
                setattr(nd, k, v)
        return nd

    def link(s, a, b):
        s.L.new(a, b)

    def m(s, op, a, b=None, clamp=False):
        nd = s.n('ShaderNodeMath', operation=op, use_clamp=clamp)
        for i, x in enumerate((a, b)):
            if x is None:
                continue
            if isinstance(x, (int, float)):
                nd.inputs[i].default_value = x
            else:
                s.link(x, nd.inputs[i])
        return nd.outputs[0]

    def noise(s, vec, lam, detail=2.0, rough=0.5, stretch=None, offset=0.0):
        if stretch is not None:
            mp = s.n('ShaderNodeMapping')
            mp.inputs['Scale'].default_value = stretch
            mp.inputs['Location'].default_value = (offset, offset * 0.7, offset * 1.3)
            s.link(vec, mp.inputs['Vector'])
            vec = mp.outputs[0]
        elif offset:
            mp = s.n('ShaderNodeMapping')
            mp.inputs['Location'].default_value = (offset, offset * 0.7, offset * 1.3)
            s.link(vec, mp.inputs['Vector'])
            vec = mp.outputs[0]
        nz = s.n('ShaderNodeTexNoise', in_Scale=1.0 / lam, in_Detail=detail, in_Roughness=rough)
        s.link(vec, nz.inputs['Vector'])
        return nz.outputs['Fac']

    def smooth(s, x, e0, e1):
        mr = s.n('ShaderNodeMapRange', interpolation_type='SMOOTHSTEP', clamp=True)
        mr.inputs['From Min'].default_value = e0
        mr.inputs['From Max'].default_value = e1
        s.link(x, mr.inputs['Value'])
        return mr.outputs['Result']

    def rgb(s, r, g, b):
        cc = s.n('ShaderNodeCombineColor')
        for i, x in enumerate((r, g, b)):
            if isinstance(x, (int, float)):
                cc.inputs[i].default_value = x
            else:
                s.link(x, cc.inputs[i])
        return cc.outputs[0]


class _StoneGraph:
    """Ortak gurultu alanlari: hem renk kanallari hem yukseklik ayni dugumlerden beslenir (birebir uyum)."""

    def __init__(s, mat, K, seed, lams):
        T = s.T = _SNT(mat)
        for nd in list(T.N):
            T.N.remove(nd)
        s.out = T.n('ShaderNodeOutputMaterial')
        s.em = T.n('ShaderNodeEmission', in_Strength=1.0)
        s.bsdf = T.n('ShaderNodeBsdfPrincipled')
        s.tex = T.n('ShaderNodeTexImage')
        T.N.active = s.tex
        tc = T.n('ShaderNodeTexCoord')
        geo = T.n('ShaderNodeNewGeometry')
        col = T.n('ShaderNodeAttribute', attribute_name="Col")
        sep = T.n('ShaderNodeSeparateXYZ')
        T.link(tc.outputs['Object'], sep.inputs[0])
        P = tc.outputs['Object']
        o = float(seed) * 7.31
        s.pos, s.nrm, s.col, s.z = P, geo.outputs['Normal'], col.outputs['Color'], sep.outputs['Z']
        s.pointy = geo.outputs['Pointiness']
        L, M, F, G = lams['large'], lams['mid'], lams['fine'], lams['grain']
        s.large = T.noise(P, L, 2.0, 0.5, offset=o)
        s.mid = T.noise(P, M, 3.0, 0.55, offset=o + 3.3)
        s.fine = T.noise(P, F, 2.0, 0.5, offset=o + 5.1)
        s.grain = T.noise(P, G, 1.0, 0.5, offset=o + 9.7)
        s.warp = T.noise(P, 3.0, 2.0, 0.5, offset=o + 1.9)
        s.mossn = T.noise(P, 0.8, 4.0, 0.6, offset=o + 12.2)
        s.streak = T.noise(P, 1.3, 2.0, 0.5, stretch=(3.2, 3.2, 0.22), offset=o + 4.4)
        s.lichen = T.noise(P, 0.32, 3.0, 0.55, offset=o + 15.5)
        # benek: yuvarlak tanecikler; R ile koyu (biyotit) / acik (feldispat) secimi
        vo = T.n('ShaderNodeTexVoronoi', feature='F1', in_Scale=1.0 / lams['speck'], in_Randomness=1.0)
        mp = T.n('ShaderNodeMapping')
        mp.inputs['Location'].default_value = (o, o, o)
        T.link(P, mp.inputs['Vector'])
        T.link(mp.outputs[0], vo.inputs['Vector'])
        spot = T.m('SUBTRACT', 1.0, T.smooth(vo.outputs['Distance'], 0.16, 0.34))
        sr = T.n('ShaderNodeSeparateColor')
        T.link(vo.outputs['Color'], sr.inputs[0])
        dark = T.m('MULTIPLY', spot, T.m('LESS_THAN', sr.outputs[0], 0.26))
        light = T.m('MULTIPLY', spot, T.m('GREATER_THAN', sr.outputs[0], 0.8))
        s.speck = T.m('ADD', 0.5, T.m('MULTIPLY', T.m('SUBTRACT', light, dark), 0.5))
        # kumtasi katmani: z/lam + warp -> yumusak basamak
        lb = K.get('lam_band', 1.0)
        s.bandc = T.m('ADD', T.m('DIVIDE', s.z, lb), T.m('MULTIPLY', T.m('SUBTRACT', s.warp, 0.5), K.get('warp', 0.0) * 2.0))
        s.vert = T.noise(P, 0.25, 2.0, 0.5, stretch=(4.0, 4.0, 0.12), offset=o + 21.0)

    def height(s, K, A, ao_img, moss_img):
        """Metre cinsinden yukseklik: yumusak dalgalanma + (kumtasi) katman basamaklari + geometri kivrimi + yosun."""
        T = s.T
        h = T.m('MULTIPLY', s.large, A['large'])
        h = T.m('ADD', h, T.m('MULTIPLY', s.mid, A['mid']))
        h = T.m('ADD', h, T.m('MULTIPLY', s.fine, A['fine']))
        if A['band'] > 0:
            fr = T.m('FRACT', s.bandc)
            fl = T.m('FLOOR', s.bandc)
            step = T.m('ADD', fl, T.smooth(fr, 0.62, 0.98))
            # basamaklar: ust katman bir oncekinden hafif geride (yumusak sirt), hep ayni yonde birikmesin
            step = T.m('SUBTRACT', step, T.m('MULTIPLY', s.bandc, 1.0))
            h = T.m('ADD', h, T.m('MULTIPLY', step, A['band']))
        if A['vert'] > 0:
            h = T.m('ADD', h, T.m('MULTIPLY', s.vert, A['vert']))
        if ao_img is not None and A['crev'] > 0:
            it = T.n('ShaderNodeTexImage', interpolation='Cubic', extension='EXTEND')
            it.image = ao_img
            occ = T.m('SUBTRACT', 1.0, it.outputs['Color'])
            h = T.m('SUBTRACT', h, T.m('MULTIPLY', T.m('MULTIPLY', occ, occ), A['crev']))
        if moss_img is not None:
            it = T.n('ShaderNodeTexImage', interpolation='Linear', extension='EXTEND')
            it.image = moss_img
            fz = T.m('ADD', 0.6, T.m('MULTIPLY', s.grain, 0.8))
            h = T.m('ADD', h, T.m('MULTIPLY', T.m('MULTIPLY', it.outputs['Color'], fz), A['moss']))
        return h


# ---------------------------------------------------------------- pisirme yardimcilari
def _st_bake_emit(G, im, socket, samples=1, margin=8):
    T = G.T
    G.tex.image = im
    T.N.active = G.tex
    for l in list(G.out.inputs['Surface'].links):
        T.L.remove(l)
    for l in list(G.em.inputs['Color'].links):
        T.L.remove(l)
    T.link(socket, G.em.inputs['Color'])
    T.link(G.em.outputs[0], G.out.inputs['Surface'])
    bpy.context.scene.cycles.samples = samples
    bpy.ops.object.bake(type='EMIT', margin=margin, margin_type='EXTEND', use_clear=True)


def _st_bake_kind(G, im, kind, samples, margin):
    T = G.T
    G.tex.image = im
    T.N.active = G.tex
    for l in list(G.out.inputs['Surface'].links):
        T.L.remove(l)
    T.link(G.bsdf.outputs[0], G.out.inputs['Surface'])
    bpy.context.scene.cycles.samples = samples
    if kind == 'NORMAL':
        bpy.ops.object.bake(type='NORMAL', normal_space='TANGENT', margin=margin, margin_type='EXTEND', use_clear=True)
    else:
        bpy.ops.object.bake(type=kind, margin=margin, margin_type='EXTEND', use_clear=True)


def stone_uv(ob, angle=66.0, margin=0.006):
    """Esit texel yogunluklu UV: smart project -> ada olcegi esitle -> paketle. (texel/m, yogunluk CV) doner."""
    import bmesh as _bm
    me = ob.data
    bpy.context.view_layer.update()
    for o in bpy.context.view_layer.objects:
        if o is not None:
            o.select_set(False)
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    while me.uv_layers:
        me.uv_layers.remove(me.uv_layers[0])
    me.uv_layers.new(name="UVMap")
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(angle), island_margin=margin, area_weight=0.0,
                             correct_aspect=True, scale_to_bounds=False)
    bpy.ops.uv.select_all(action='SELECT')
    try:
        bpy.ops.uv.average_islands_scale()
    except Exception as e:
        print("avg", e)
    try:
        bpy.ops.uv.pack_islands(rotate=True, margin=margin, shape_method='CONCAVE')
    except Exception:
        try:
            bpy.ops.uv.pack_islands(rotate=True, margin=margin)
        except Exception as e:
            print("pack", e)
    bpy.ops.object.mode_set(mode='OBJECT')
    # olcum
    bm = _bm.new()
    bm.from_mesh(me)
    uvl = bm.loops.layers.uv.active
    a3 = []; auv = []
    for f in bm.faces:
        A = f.calc_area()
        if A < 1e-9:
            continue
        uv = [l[uvl].uv for l in f.loops]
        s = 0.0
        for i in range(1, len(uv) - 1):
            e1 = uv[i] - uv[0]; e2 = uv[i + 1] - uv[0]
            s += abs(e1.x * e2.y - e1.y * e2.x) * 0.5
        a3.append(A); auv.append(s)
    bm.free()
    a3 = np.array(a3); auv = np.array(auv)
    dens = np.sqrt(auv / a3)
    w = a3 / a3.sum()
    mean = (dens * w).sum()
    cv = math.sqrt(((dens - mean) ** 2 * w).sum()) / max(mean, 1e-9)
    return mean, cv, auv.sum()


def stone_bake(ob, name, kind='granite', size=2048, seed=0, tint=None, vcol=0.0, moss=None, dirt=None,
               lichen=None, streak=None, ground_z=0.0, dirt_h=0.5, ao_dist=None, rough=1.0, tex_dir=None):
    """Statik tas mesh'i icin albedo + normal haritasi pisirir; ilk malzeme slotunu PRIMAL_Tex_<name> yapar."""
    import os, time
    t0 = time.time()
    K = dict(STONE_KINDS[kind])
    for k, v in (('moss', moss), ('dirt', dirt), ('lichen', lichen), ('streak', streak)):
        if v is not None:
            K[k] = K[k] * v
    me = ob.data
    tdir = tex_dir or STONE_TEX_DIR
    os.makedirs(tdir, exist_ok=True)

    # --- UV ve texel yogunlugu
    dens, cv, uvfill = stone_uv(ob)
    texel_m = 1.0 / max(dens * size, 1e-6)          # bir texelin metre karsiligi
    lam = dict(large=K['lam_large'], mid=K['lam_mid'],
               fine=max(K['lam_fine'], texel_m * 10.0),     # ince gurultu en az ~10 texel
               grain=max(K['lam_grain'], texel_m * 5.0),
               speck=max(K['lam_speck'], texel_m * 5.0))   # benek hucresi en az 5 texel: blok blok olmasin
    # genlikleri dalga boyuyla olcekle (egim sabit kalsin)
    A = dict(large=K['a_large'] * rough, mid=K['a_mid'] * rough,
             fine=K['a_fine'] * rough * lam['fine'] / K['lam_fine'],
             band=K['a_band'] * rough, vert=K['a_vert'] * rough, crev=K['a_crev'] * rough, moss=0.006)

    sc = bpy.context.scene
    prev_engine = sc.render.engine
    sc.render.engine = 'CYCLES'
    sc.cycles.device = 'CPU'
    if sc.world is None:
        sc.world = bpy.data.worlds.new("World")
    dims = ob.dimensions
    sc.world.light_settings.distance = ao_dist if ao_dist else min(2.5, max(0.35, max(dims) * 0.18))
    sc.render.bake.target = 'IMAGE_TEXTURES'

    # calisma koleksiyonu disindaki nesneler (varsayilan kup vb.) AO'yu/pisirmeyi bozmasin
    wc = work_collection()
    hidden = [o for o in sc.objects if o.type == 'MESH' and o.name not in wc.objects and not o.hide_render]
    for o in hidden:
        o.hide_render = True
    old_mats = [m for m in me.materials]
    mat = bpy.data.materials.new("PRIMAL_StoneBake")
    mat.use_nodes = True
    G = _StoneGraph(mat, K, seed, lam)
    me.materials.clear()
    me.materials.append(mat)
    if "Col" in me.color_attributes:
        me.color_attributes.active_color = me.color_attributes["Col"]

    lo = size // 2
    mg_lo, mg_hi = max(4, lo // 128), max(8, size // 128)
    T = G.T
    P = _st_img("_sP", lo); Nn = _st_img("_sN", lo); F1 = _st_img("_sF1", lo); F2 = _st_img("_sF2", lo)
    F3 = _st_img("_sF3", lo); AO = _st_img("_sAO", lo); HI = _st_img("_sHI", size)
    _st_bake_emit(G, P, G.pos, 1, mg_lo)
    _st_bake_emit(G, Nn, G.nrm, 1, mg_lo)
    _st_bake_emit(G, F1, T.rgb(G.large, G.mid, G.warp), 2, mg_lo)
    _st_bake_emit(G, F2, T.rgb(G.mossn, G.streak, G.lichen), 2, mg_lo)
    _st_bake_emit(G, F3, T.rgb(G.pointy, G.bandc, 0.0), 1, mg_lo)
    _st_bake_emit(G, HI, T.rgb(G.fine, G.grain, G.speck), 4, mg_hi)
    V = None
    if vcol > 0 and "Col" in me.color_attributes:
        V = _st_img("_sV", lo)
        _st_bake_emit(G, V, G.col, 1, mg_lo)
    # AO (yalnizca kendi geometrisi + varsa sunak komsulari): kivrim/oyuk bilgisi; zemin temasi asagida yapay
    _st_bake_kind(G, AO, 'AO', 32, mg_lo)
    t1 = time.time()

    # --- numpy: albedo
    n = size
    pa = _st_arr(P)
    cov_lo = pa[..., 3] > 0.5
    pz = _up(pa[..., 2], n); del pa
    na = _st_arr(Nn); nz = _up(na[..., 2], n); del na

    def zs(x):
        """Gurultuyu standartlastir (Blender gurultusu 0.5 cevresinde dar dagilir)."""
        v = x[cov_lo] if cov_lo.any() else x.ravel()
        return np.clip((x - float(v.mean())) / (float(v.std()) + 1e-5), -3.0, 3.0).astype(np.float32)
    f1 = _st_arr(F1)
    Lz = _up(zs(f1[..., 0]), n); Mz = _up(zs(f1[..., 1]), n); Wz = _up(zs(f1[..., 2]), n); del f1
    f2 = _st_arr(F2)
    MNz = _up(zs(f2[..., 0]), n); STz = _up(zs(f2[..., 1]), n); LIz = _up(zs(f2[..., 2]), n); del f2
    f3 = _st_arr(F3)
    PT = _up(zs(f3[..., 0]), n)
    BC = _up(f3[..., 1], n); del f3
    ao = np.clip(_up(_st_arr(AO)[..., 0], n), 0.0, 1.0)
    hi = _st_arr(HI)
    cov = hi[..., 3] > 0.5
    Fz, GRz, SP = hi[..., 0].copy(), hi[..., 1].copy(), hi[..., 2].copy()
    del hi
    cov_lo_full = cov

    def zs_hi(x):
        v = x[cov_lo_full]
        return np.clip((x - float(v.mean())) / (float(v.std()) + 1e-5), -3.0, 3.0).astype(np.float32)
    Fz = zs_hi(Fz); GRz = zs_hi(GRz)

    var = K['var']
    t = np.clip(0.5 + 0.2 * var * Lz + 0.1 * var * Mz, 0.0, 1.0)[..., None]
    if tint is not None:
        tc = np.array(tint[:3], np.float32)
        light = tc * np.array((1.2, 1.17, 1.1), np.float32)
        mid = tc
        dark = tc * np.array((0.72, 0.74, 0.8), np.float32)
    else:
        light, mid, dark = K['light'], K['mid'], K['dark']
    base = np.where(t < 0.5, dark + (mid - dark) * (t * 2.0), mid + (light - mid) * (t * 2.0 - 1.0))
    if kind == 'sandstone':
        bands = K['bands']
        nb = len(bands)
        fl = np.floor(BC)
        fr = (BC - fl)[..., None]
        i0 = np.mod(fl.astype(np.int64), nb)
        i1 = np.mod(i0 + 1, nb)
        BA = np.stack(bands)
        bc = BA[i0] + (BA[i1] - BA[i0]) * _ss(0.62, 0.98, fr)
        # katman sirtinda ince acik cizgi, dibinde hafif golge (yumusak)
        bc = bc * (1.0 + 0.06 * _ss(0.88, 0.98, fr) - 0.07 * _ss(0.22, 0.0, fr))
        base = bc * (0.84 + 0.32 * t)
        del bands, BA, bc, fr, fl, i0, i1
    if V is not None:
        vc = _st_arr(V)
        vcu = np.stack([_up(vc[..., i], n) for i in range(3)], -1); del vc
        base = base + (vcu * (0.88 + 0.24 * t) - base) * vcol
        del vcu
    del t, BC
    # sicak/soguk genis lekeler (cok hafif)
    base *= (1.0 + 0.035 * var * Wz[..., None] * np.array((1.0, 0.25, -0.8), np.float32))
    del Wz

    # tane + benek
    base *= (1.0 + 0.5 * K['grain'] * GRz + 0.03 * Fz)[..., None]
    sp = SP - 0.5
    dk = np.clip(-sp * 2.0, 0, 1) * K['speck']
    lt = np.clip(sp * 2.0, 0, 1) * K['speck']
    base *= (1.0 - 0.3 * dk)[..., None]
    base += ((base * 1.25 + 0.015) - base) * (0.5 * lt)[..., None]
    del sp, dk, lt, SP, GRz

    # form golgesi: ust yuz hafif acik/sicak, alt yuz koyu/serin; geometri kivrimlarinda yumusak koyuluk
    f = K['form']
    base *= (1.0 + f * 0.08 * nz)[..., None]
    base *= 1.0 + (np.clip(nz, 0, 1) * 0.03 * f)[..., None] * np.array((1, 0.4, -0.6), np.float32)
    occ = ao ** 0.85
    base *= (K['ao_min'] + (1.0 - K['ao_min']) * occ)[..., None]
    # zemin temasi: zemine yaklastikca yumusak koyulasma
    if ground_z is not None:
        gocc = _ss(ground_z - 0.2, ground_z + max(0.5, dirt_h * 1.6), pz)
        base *= (0.74 + 0.26 * gocc)[..., None]
        del gocc
    # kenar asinmasi: disbukey kenarlarda hafif acik
    base *= (1.0 + np.clip(PT, -1.5, 2.0) * 0.03 * K['edge'])[..., None]
    del PT

    # su izi (yan yuzlerde dikey, cok yumusak)
    side = 1.0 - np.abs(nz)
    s_ = _ss(0.6, 1.8, STz) * side * K['streak']
    base *= (1.0 - 0.12 * s_)[..., None]
    del s_, STz

    # liken: seyrek soluk adacik
    up_ok = _ss(-0.15, 0.35, nz)
    li = _ss(1.35, 1.85, LIz) * up_ok * K['lichen'] * _ss(0.3, 0.6, ao)
    lc = np.where((Mz > 0.4)[..., None], LICHEN_OCHRE, LICHEN_SAGE) * (1.0 + 0.06 * Fz)[..., None]
    base += (lc - base) * (0.5 * li)[..., None]
    del li, lc, LIz

    # yosun: ust yuzlerde yamali, yumusak kenarli; kivrimlarda biraz daha asagi iner
    mf = nz * 0.7 + 0.22 * MNz + 0.08 * Lz + (1.0 - ao) * 0.3 - K['moss_bias']
    mossm = _ss(0.6, 0.8, mf) * min(1.0, K['moss'])
    mt = np.clip(0.5 + 0.22 * Fz + 0.15 * MNz, 0, 1)[..., None]
    mc = MOSS_DARK + (MOSS_LIGHT - MOSS_DARK) * mt
    mc = mc * (0.75 + 0.25 * occ)[..., None] * (1.0 - 0.22 * _ss(0.6, 0.0, mossm))[..., None]
    base += (mc - base) * (mossm * 0.95)[..., None]
    del mf, mt, mc, MNz

    # taban topragi
    if ground_z is not None:
        dz = (ground_z + dirt_h - pz) / max(dirt_h, 1e-3)
        dm = _ss(0.0, 1.0, dz + 0.25 * Mz) * K['dirt']
        dcol = DIRT_COL * (1.0 + 0.08 * Fz)[..., None]
        base += (dcol - base) * (0.7 * dm)[..., None]
        del dz, dm, dcol
    del pz, nz, Mz, Lz, Fz, ao, occ

    base = np.clip(base, 0.0, 1.0)
    if cov.any():
        mean = base[cov].mean(axis=0)
        base[~cov] = mean
    out = np.empty((n, n, 4), np.float32)
    out[..., :3] = _st_srgb(base)
    out[..., 3] = 1.0
    del base
    Aim = _st_img(name + "_A", n, is_float=False, cs='sRGB')
    Aim.pixels.foreach_set(out.ravel())
    del out
    Aim.filepath_raw = tdir + "/" + name + "_A.png"
    Aim.file_format = 'PNG'
    Aim.save()

    # --- yosun maskesi -> yukseklik grafigi -> normal
    MM = _st_img("_sMM", n)
    mm4 = np.zeros((n, n, 4), np.float32)
    mm4[..., 0] = mossm; mm4[..., 1] = mossm; mm4[..., 2] = mossm; mm4[..., 3] = 1.0
    MM.pixels.foreach_set(mm4.ravel())
    del mm4, mossm
    h = G.height(K, A, AO, MM)
    bp = T.n('ShaderNodeBump', in_Strength=1.0, in_Distance=1.0)
    T.link(h, bp.inputs['Height'])
    T.link(bp.outputs['Normal'], G.bsdf.inputs['Normal'])
    NM = _st_img("_sNM", n, is_float=False)
    _st_bake_kind(G, NM, 'NORMAL', 4, mg_hi)
    NM.filepath_raw = tdir + "/" + name + "_N.png"
    NM.file_format = 'PNG'
    NM.save()
    t2 = time.time()

    me.materials.clear()
    for om in old_mats:
        me.materials.append(om)
    bpy.data.materials.remove(mat)
    imgs = [P, Nn, F1, F2, F3, AO, HI, MM, NM, Aim] + ([V] if V is not None else [])
    for im in imgs:
        bpy.data.images.remove(im)
    if "Col" in me.color_attributes:
        me.color_attributes.active_color = me.color_attributes["Col"]
    for o in hidden:
        o.hide_render = False
    sc.render.engine = prev_engine
    mname = "PRIMAL_Tex_" + name
    m = bpy.data.materials.get(mname) or bpy.data.materials.new(mname)
    if len(me.materials) == 0:
        me.materials.append(m)
    else:
        me.materials[0] = m
    r = "%s stone[%s] %dpx texel=%.1fmm cv=%.2f uvfill=%.2f bake %.0fs paint+nrm %.0fs" % (
        name, kind, size, texel_m * 1000, cv, uvfill, t1 - t0, t2 - t1)
    if STONE_PREVIEW:
        try:
            stone_preview(ob, name, tdir)
        except Exception as e:
            r += " preview-hata " + str(e)
    print(r)
    return r


def stone_preview(ob, name, tdir=None, out_dir=None):
    """Pisirilen dokularla Cycles onizlemesi (yalnizca gelistirme)."""
    import os
    tdir = tdir or STONE_TEX_DIR
    out_dir = out_dir or STONE_PREVIEW_DIR
    os.makedirs(out_dir, exist_ok=True)
    me = ob.data
    old = [m for m in me.materials]
    mat = bpy.data.materials.new("_stPrev")
    mat.use_nodes = True
    T = _SNT(mat)
    bsdf = T.N.get("Principled BSDF")
    ia = T.n('ShaderNodeTexImage')
    ia.image = bpy.data.images.load(tdir + "/" + name + "_A.png", check_existing=False)
    inn = T.n('ShaderNodeTexImage')
    inn.image = bpy.data.images.load(tdir + "/" + name + "_N.png", check_existing=False)
    inn.image.colorspace_settings.name = 'Non-Color'
    nm = T.n('ShaderNodeNormalMap')
    T.link(ia.outputs['Color'], bsdf.inputs['Base Color'])
    T.link(inn.outputs['Color'], nm.inputs['Color'])
    T.link(nm.outputs['Normal'], bsdf.inputs['Normal'])
    bsdf.inputs['Roughness'].default_value = 0.8
    me.materials.clear()
    me.materials.append(mat)
    sc = bpy.context.scene
    pe = sc.render.engine
    sc.render.engine = 'CYCLES'
    sc.cycles.samples = 24
    sc.render.resolution_x, sc.render.resolution_y = 1200, 800
    w = sc.world
    w.use_nodes = True
    bg = w.node_tree.nodes.get("Background")
    if bg:
        bg.inputs['Color'].default_value = (0.55, 0.65, 0.85, 1)
        bg.inputs['Strength'].default_value = 0.6
    sun = bpy.data.objects.get("_stSun")
    if sun is None:
        sun = bpy.data.objects.new("_stSun", bpy.data.lights.new("_stSun", 'SUN'))
        work_collection().objects.link(sun)
    sun.data.energy = 3.5
    sun.rotation_euler = (math.radians(50), 0, math.radians(35))
    cam = bpy.data.objects.get("_stCam")
    if cam is None:
        cam = bpy.data.objects.new("_stCam", bpy.data.cameras.new("_stCam"))
        work_collection().objects.link(cam)
    cam.data.lens = 40
    bb = [ob.matrix_world @ Vector(c) for c in ob.bound_box]
    ctr = sum(bb, Vector()) / 8
    rad = max((b - ctr).length for b in bb)
    for tag, d, el, az in (("", 2.4, 0.35, 0.6), ("_close", 1.45, 0.3, 2.2)):
        eye = ctr + Vector((math.cos(az) * math.cos(el), math.sin(az) * math.cos(el), math.sin(el))) * rad * d
        cam.location = eye
        cam.rotation_euler = (ctr - eye).to_track_quat('-Z', 'Y').to_euler()
        sc.camera = cam
        sc.render.filepath = out_dir + "/blender_" + name + tag + ".png"
        bpy.ops.render.render(write_still=True)
    ima, imn = ia.image, inn.image
    me.materials.clear()
    for m in old:
        me.materials.append(m)
    bpy.data.materials.remove(mat)
    bpy.data.images.remove(ima)
    bpy.data.images.remove(imn)
    sc.render.engine = pe
