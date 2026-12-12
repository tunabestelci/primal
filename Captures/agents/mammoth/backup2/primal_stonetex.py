# Primal - Stilize dogal tas dokusu (ada kayalari + sunak taslari).  v2
# "How to Fish" yumusak stiline uygun: catlak agi YOK. Asinmis, yumusak yuvarlak yuzey; hafif katmanlanma,
# genis ve yumusak renk dalgalanmasi, ust yuzlerde yirtik kenarli yosun, yanlarda liken kolonileri,
# su/demir lekesi, tabanda toprak. Oyuk/kivrimlar geometriden (AO) + asinma kabartisindan.
#
# Kaynak: Tools/Blender/source/stone/*.png  (primal_stonesrc.py ile CC0 taramalardan stilize edilmis 1024px dosemeli
#         haritalar). Bunlar obje uzayinda KUTU (triplanar) izdusumle orneklenir -> UV dikisi / gerilme olmaz.
#
# Akis:  UV (smart project + esit texel yogunlugu + paketle)
#        -> dusuk cozunurlukte (size/2) yumusak alanlar: konum, normal, gurultuler, AO, sivrilik
#        -> tam cozunurlukte ince alanlar: ince gurultu, tane, benek, tarama yuksekligi/liken/benek
#        -> numpy ile albedo (seritler halinde; bellek dostu)
#        -> yosun+liken maskesi + AO + tarama yuksekligi ile yukseklik grafigi -> Bump -> teget uzay NORMAL pisirme
#        -> <Ad>_A.png (sRGB) + <Ad>_N.png ; malzeme slotu PRIMAL_Tex_<Ad>
# Yalnizca primal_core'a (hexc, work_collection) dayanir; primal_texbake'e dokunmaz.
#
# Kullanim:  stone_bake(ob, "Boulder_1", kind='granite', size=4096, seed=1, tint=(r,g,b))
#   kind: 'granite' (iri kayalar) | 'basalt' (sutunlar) | 'sandstone' (kule, kemer) | 'altar' (vertex renkli sunak taslari)

import numpy as np

STONE_TEX_DIR = "D:/unity oyun/primal/Assets/_Game/Art/Textures/Props"
STONE_SRC_DIR = "D:/unity oyun/primal/Tools/Blender/source/stone"
STONE_PREVIEW_DIR = "D:/unity oyun/primal/Captures/agents/rocks"
STONE_PREVIEW = False     # True: her pisirmeden sonra Cycles onizleme PNG'si


def _sc3(h):
    c = hexc(h)
    return np.array(c[:3], np.float32)


# Tur tablosu. Dalga boylari metre (obje uzayi); genlikler metre (yukseklik).
#   scan: tarama yuksekligi ('granite' yumru-gozenek | 'strata' yatay pul/katman), lam_scan tekrar boyu
#   strata: katman ton farki (0 = yok), lam_band: katman kalinligi
STONE_KINDS = {
    'granite': dict(
        light=_sc3('C4BCAE'), mid=_sc3('A09A90'), dark=_sc3('77736D'),
        scan='granite', lam_scan=1.5, a_scan=0.03, scan_sq=1.0,
        lam_large=2.4, lam_mid=0.7, lam_fine=0.13, lam_grain=0.035, lam_speck=0.03, lam_band=0.55, warp=0.9,
        a_large=0.12, a_mid=0.03, a_fine=0.002, a_crev=0.04, a_band=0.0, a_vert=0.0,
        var=1.0, grain=0.035, speck=0.35, mottle=1.0, strata=0.5, form=1.0, ao_min=0.6, edge=1.0,
        streak=0.8, iron=0.6, lichen=1.0, moss=1.0, moss_bias=0.0, dirt=1.0),
    'basalt': dict(
        light=_sc3('7A7C80'), mid=_sc3('5F6268'), dark=_sc3('46494F'),
        scan='granite', lam_scan=1.1, a_scan=0.014, scan_sq=1.0,
        lam_large=2.0, lam_mid=0.55, lam_fine=0.09, lam_grain=0.03, lam_speck=0.025, lam_band=0.4, warp=0.5,
        a_large=0.05, a_mid=0.015, a_fine=0.002, a_crev=0.025, a_band=0.0, a_vert=0.006,
        var=0.8, grain=0.04, speck=0.2, mottle=0.8, strata=0.0, form=1.0, ao_min=0.62, edge=1.6,
        streak=1.0, iron=0.35, lichen=1.0, moss=0.85, moss_bias=0.12, dirt=0.8),
    'sandstone': dict(
        light=_sc3('DCC29C'), mid=_sc3('C3A07C'), dark=_sc3('9C785A'),
        bands=[_sc3('C9A57F'), _sc3('B88F6C'), _sc3('D6BB93'), _sc3('AE8566'), _sc3('CDAE88'), _sc3('BE9573')],
        scan='strata', lam_scan=3.0, a_scan=0.065, scan_sq=1.7,
        lam_large=3.2, lam_mid=0.9, lam_fine=0.16, lam_grain=0.05, lam_speck=0.05, lam_band=0.85, warp=0.7,
        a_large=0.18, a_mid=0.03, a_fine=0.003, a_crev=0.07, a_band=0.025, a_vert=0.0,
        var=0.75, grain=0.03, speck=0.12, mottle=0.7, strata=1.0, form=1.0, ao_min=0.62, edge=0.8,
        streak=0.9, iron=0.8, lichen=0.75, moss=0.9, moss_bias=0.06, dirt=0.6),
    'altar': dict(
        light=_sc3('B2ADA6'), mid=_sc3('928E89'), dark=_sc3('6F6C6A'),
        scan='granite', lam_scan=1.2, a_scan=0.012, scan_sq=1.0,
        lam_large=1.6, lam_mid=0.45, lam_fine=0.09, lam_grain=0.025, lam_speck=0.025, lam_band=0.3, warp=0.5,
        a_large=0.04, a_mid=0.01, a_fine=0.0015, a_crev=0.018, a_band=0.0, a_vert=0.0,
        var=0.45, grain=0.03, speck=0.25, mottle=0.6, strata=0.0, form=0.6, ao_min=0.66, edge=0.8,
        streak=0.4, iron=0.3, lichen=0.6, moss=0.45, moss_bias=0.1, dirt=0.5),
}

MOSS_LIGHT = _sc3('9DBE52')
MOSS_DARK = _sc3('4E7731')
MOSS_DRY = _sc3('A8A45C')
LICHEN_SAGE = _sc3('C3C9AA')
LICHEN_MINT = _sc3('A9BBA0')
LICHEN_OCHRE = _sc3('D3B25C')
LICHEN_ORANGE = _sc3('C98A4A')
DIRT_COL = _sc3('6C5843')
IRON_TINT = np.array((1.06, 0.93, 0.80), np.float32)
WARM_TINT = np.array((1.0, 0.35, -0.75), np.float32)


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


def _st_chan(im, chans):
    """Goruntu kanallarini ayri (h,w) dizileri olarak dondurur; buyuk RGBA kopyasi hemen birakilir."""
    a = _st_arr(im)
    out = [np.ascontiguousarray(a[..., c]) for c in chans]
    del a
    return out


def _st_srgb(x):
    x = np.clip(x, 0.0, 1.0)
    return np.where(x <= 0.0031308, x * 12.92, 1.055 * np.power(x, 1.0 / 2.4) - 0.055)


def _ss(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def _up(a, n, r0=0, r1=None):
    """Tek kanal (h,w) -> (n,n) bilineer (yalnizca [r0,r1) satirlari); piksel merkezleri hizali."""
    r1 = n if r1 is None else r1
    h, w = a.shape
    ys = np.clip((np.arange(r0, r1) + 0.5) * (h / n) - 0.5, 0, h - 1)
    xs = np.clip((np.arange(n) + 0.5) * (w / n) - 0.5, 0, w - 1)
    y0 = np.floor(ys).astype(np.int32); x0 = np.floor(xs).astype(np.int32)
    y1 = np.minimum(y0 + 1, h - 1); x1 = np.minimum(x0 + 1, w - 1)
    fy = (ys - y0).astype(np.float32)[:, None]; fx = (xs - x0).astype(np.float32)[None, :]
    top = a[y0][:, x0] * (1 - fx) + a[y0][:, x1] * fx
    bot = a[y1][:, x0] * (1 - fx) + a[y1][:, x1] * fx
    return (top * (1 - fy) + bot * fy).astype(np.float32)


def _zs(x, cov):
    """Gurultuyu standartlastir (Blender gurultusu 0.5 cevresinde dar dagilir)."""
    v = x[cov] if cov.any() else x.ravel()
    return np.clip((x - float(v.mean())) / (float(v.std()) + 1e-5), -3.0, 3.0).astype(np.float32)


def _st_fill(a, cov):
    """Itme-cekme dolgu: UV adalari disindaki tum pikselleri komsu adanin degeriyle doldurur. Eski yol (duz
    ortalama renk / sifir maske) mip seviyelerinde ve kabartma turevinde ada kenarlarinda koyu catlak cizgileri
    ve 'oyuk' gorunumu uretiyordu. a: (H,W,C) float32, cov: (H,W) bool; boyut 2'nin kuvveti."""
    a = a.astype(np.float32, copy=False)
    if not cov.any() or cov.all():
        return a
    lv = []
    W = cov.astype(np.float32)
    A = a * W[..., None]
    while A.shape[0] > 1:
        lv.append((A, W))
        h2 = A.shape[0] // 2
        A = A.reshape(h2, 2, h2, 2, -1).sum(axis=(1, 3))
        W = W.reshape(h2, 2, h2, 2).sum(axis=(1, 3))
    est = A / np.maximum(W, 1e-6)[..., None]
    for A, W in reversed(lv[1:]):
        up = np.repeat(np.repeat(est, 2, axis=0), 2, axis=1)
        est = np.where((W > 0)[..., None], A / np.maximum(W, 1e-6)[..., None], up)
        del up
    up = np.repeat(np.repeat(est, 2, axis=0), 2, axis=1)
    del lv, est
    a[~cov] = up[~cov]
    return a


def _hash1(i):
    """Tam sayi katman indeksi -> [-1,1] sozde rastgele."""
    return (np.mod(np.sin(i * 12.9898 + 4.1414) * 43758.5453, 1.0) * 2.0 - 1.0).astype(np.float32)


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
        if stretch is not None or offset:
            mp = s.n('ShaderNodeMapping')
            if stretch is not None:
                mp.inputs['Scale'].default_value = stretch
            mp.inputs['Location'].default_value = (offset, offset * 0.7, offset * 1.3)
            s.link(vec, mp.inputs['Vector'])
            vec = mp.outputs[0]
        nz = s.n('ShaderNodeTexNoise', in_Scale=1.0 / lam, in_Detail=detail, in_Roughness=rough)
        s.link(vec, nz.inputs['Vector'])
        return nz.outputs['Fac']

    def box(s, vec, path, lam, blend=0.4, offset=0.0, squash=1.0):
        """Dosemeli kaynak haritayi obje uzayinda kutu (triplanar) izdusumle ornekle. squash>1: yatayda uzat."""
        im = bpy.data.images.load(path, check_existing=True)
        im.colorspace_settings.name = 'Non-Color'
        mp = s.n('ShaderNodeMapping')
        mp.inputs['Scale'].default_value = (1.0 / (lam * squash), 1.0 / (lam * squash), 1.0 / lam)
        mp.inputs['Location'].default_value = (offset * 0.37, offset * 0.61, offset * 0.23)
        s.link(vec, mp.inputs['Vector'])
        it = s.n('ShaderNodeTexImage', interpolation='Cubic', extension='REPEAT', projection='BOX', projection_blend=blend)
        it.image = im
        s.link(mp.outputs[0], it.inputs['Vector'])
        return it.outputs['Color']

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
    """Ortak alanlar: hem renk kanallari hem yukseklik ayni dugumlerden beslenir (birebir uyum)."""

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
        s.lichen = T.noise(P, 0.55, 3.0, 0.55, offset=o + 15.5)
        # benek: yuvarlak, yumusak tanecikler; R ile koyu (biyotit) / acik (feldispat) secimi
        vo = T.n('ShaderNodeTexVoronoi', feature='F1', in_Scale=1.0 / lams['speck'], in_Randomness=1.0)
        mp = T.n('ShaderNodeMapping')
        mp.inputs['Location'].default_value = (o, o, o)
        T.link(P, mp.inputs['Vector'])
        T.link(mp.outputs[0], vo.inputs['Vector'])
        spot = T.m('SUBTRACT', 1.0, T.smooth(vo.outputs['Distance'], 0.08, 0.3))
        sr = T.n('ShaderNodeSeparateColor')
        T.link(vo.outputs['Color'], sr.inputs[0])
        dark = T.m('MULTIPLY', spot, T.m('LESS_THAN', sr.outputs[0], 0.18))
        light = T.m('MULTIPLY', spot, T.m('GREATER_THAN', sr.outputs[0], 0.72))
        s.speck = T.m('ADD', 0.5, T.m('MULTIPLY', T.m('SUBTRACT', light, dark), 0.5))
        # katman koordinati: z/lam + yumusak egrilik
        lb = K.get('lam_band', 1.0)
        s.bandc = T.m('ADD', T.m('DIVIDE', s.z, lb), T.m('MULTIPLY', T.m('SUBTRACT', s.warp, 0.5), K.get('warp', 0.0) * 2.0))
        s.vert = T.noise(P, 0.25, 2.0, 0.5, stretch=(4.0, 4.0, 0.12), offset=o + 21.0)
        # tarama haritalari (kutu izdusum): asinma kabartisi iki oktav, liken maskesi, renk benegi
        src = STONE_SRC_DIR + "/"
        hname = src + ("stone_strata_h.png" if K.get('scan') == 'strata' else "stone_granite_h.png")
        ls, sq = K.get('lam_scan', 1.5), K.get('scan_sq', 1.0)
        h1 = T.box(P, hname, ls, 0.45, offset=o + 0.0, squash=sq)
        h2 = T.box(P, hname, ls * 0.41, 0.45, offset=o + 2.7, squash=sq)
        s.scanh = T.m('ADD', T.m('MULTIPLY', h1, 0.68), T.m('MULTIPLY', h2, 0.32))
        s.scanl = T.box(P, src + "stone_lichen_m.png", 0.9, 0.35, offset=o + 5.3)
        s.scanm = T.box(P, src + "stone_mottle.png", 0.75, 0.4, offset=o + 8.9)

    def height(s, K, A, ao_img, mask_img):
        """Metre cinsinden yukseklik: yumusak dalgalanma + asinma kabartisi + katman + geometri kivrimi + yosun/liken."""
        T = s.T
        h = T.m('MULTIPLY', s.large, A['large'])
        h = T.m('ADD', h, T.m('MULTIPLY', s.mid, A['mid']))
        h = T.m('ADD', h, T.m('MULTIPLY', s.fine, A['fine']))
        h = T.m('ADD', h, T.m('MULTIPLY', s.scanh, A['scan']))
        if A['band'] > 0:
            # kumtasi: katman sirtlari cok yumusak basamak (keskin kenar yok)
            fr = T.m('FRACT', s.bandc)
            step = T.m('SUBTRACT', T.smooth(fr, 0.55, 0.95), fr)
            h = T.m('ADD', h, T.m('MULTIPLY', step, A['band']))
        if A['vert'] > 0:
            h = T.m('ADD', h, T.m('MULTIPLY', s.vert, A['vert']))
        if ao_img is not None and A['crev'] > 0:
            it = T.n('ShaderNodeTexImage', interpolation='Cubic', extension='EXTEND')
            it.image = ao_img
            occ = T.m('SUBTRACT', 1.0, it.outputs['Color'])
            h = T.m('SUBTRACT', h, T.m('MULTIPLY', T.m('MULTIPLY', occ, occ), A['crev']))
        if mask_img is not None:
            it = T.n('ShaderNodeTexImage', interpolation='Cubic', extension='EXTEND')
            it.image = mask_img
            sp = T.n('ShaderNodeSeparateColor')
            T.link(it.outputs['Color'], sp.inputs[0])
            # yosun: kabarik, topak topak (tane gurultusu ile)
            fz = T.m('ADD', 0.45, T.m('MULTIPLY', s.grain, 1.1))
            h = T.m('ADD', h, T.m('MULTIPLY', T.m('MULTIPLY', sp.outputs[0], fz), A['moss']))
            # liken: cok ince kabuk
            h = T.m('ADD', h, T.m('MULTIPLY', sp.outputs[1], A['lichen']))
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


def stone_uv(ob, angle=66.0, margin=0.004):
    """Esit texel yogunluklu UV: smart project -> ada olcegi esitle -> paketle. (texel/m, yogunluk CV, doluluk) doner."""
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


def stone_bake(ob, name, kind='granite', size=4096, seed=0, tint=None, vcol=0.0, moss=None, dirt=None,
               lichen=None, streak=None, ground_z=0.0, dirt_h=0.5, ao_dist=None, rough=1.0, tex_dir=None):
    """Statik tas mesh'i icin albedo + normal haritasi pisirir; ilk malzeme slotunu PRIMAL_Tex_<name> yapar."""
    import os, time, gc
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
               speck=max(K['lam_speck'], texel_m * 6.0))   # benek hucresi en az 6 texel: blok blok olmasin
    A = dict(large=K['a_large'] * rough, mid=K['a_mid'] * rough,
             fine=K['a_fine'] * rough * lam['fine'] / K['lam_fine'], scan=K['a_scan'] * rough,
             band=K['a_band'] * rough, vert=K['a_vert'] * rough, crev=K['a_crev'] * rough,
             moss=0.007, lichen=0.0012)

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

    n = size
    lo = size // 2
    mg_lo, mg_hi = max(4, lo // 128), max(8, size // 128)
    T = G.T
    # bellek: 0..1 araligindaki alanlar 8 bit (gurultu/AO icin yeterli); konum ve katman koordinati float
    P = _st_img("_sP", lo); Nn = _st_img("_sN", lo, is_float=False)
    F1 = _st_img("_sF1", lo); F2 = _st_img("_sF2", lo)
    F3 = _st_img("_sF3", lo); AO = _st_img("_sAO", lo, is_float=False)
    HI = _st_img("_sHI", n, is_float=False); HI2 = _st_img("_sHI2", n, is_float=False)
    _st_bake_emit(G, P, G.pos, 1, mg_lo)
    nmad = T.n('ShaderNodeVectorMath', operation='MULTIPLY_ADD')
    nmad.inputs[1].default_value = (0.5, 0.5, 0.5)
    nmad.inputs[2].default_value = (0.5, 0.5, 0.5)
    T.link(G.nrm, nmad.inputs[0])
    _st_bake_emit(G, Nn, nmad.outputs[0], 1, mg_lo)
    _st_bake_emit(G, F1, T.rgb(G.large, G.mid, G.warp), 2, mg_lo)
    _st_bake_emit(G, F2, T.rgb(G.mossn, G.streak, G.lichen), 2, mg_lo)
    _st_bake_emit(G, F3, T.rgb(G.pointy, G.bandc, 0.0), 1, mg_lo)
    _st_bake_emit(G, HI, T.rgb(G.fine, G.grain, G.speck), 4, mg_hi)
    _st_bake_emit(G, HI2, T.rgb(G.scanh, G.scanl, G.scanm), 4, mg_hi)
    # gercek UV kapsamasi (beyaz isik, pay 0): pisirme temizligi alfayi 1 biraktigi icin alfa kapsama olarak
    # kullanilamiyor (tum doku 'kapsanmis' gorunuyordu -> ada disi dolgu hic calismiyordu)
    CV = _st_img("_sCV", n, is_float=False)
    _st_bake_emit(G, CV, T.rgb(1.0, 1.0, 1.0), 1, 0)
    covr, = _st_chan(CV, (0,)); covr = covr > 0.5
    bpy.data.images.remove(CV)
    V = None
    if vcol > 0 and "Col" in me.color_attributes:
        V = _st_img("_sV", lo)
        _st_bake_emit(G, V, G.col, 1, mg_lo)
    # AO (yalnizca kendi geometrisi): kivrim/oyuk bilgisi; zemin temasi asagida yapay
    _st_bake_kind(G, AO, 'AO', 32, mg_lo)
    t1 = time.time()

    # --- dusuk cozunurluk alanlari (lo x lo), standartlastirilmis
    pz_l, cov_l = _st_chan(P, (2, 3)); cov_l = cov_l > 0.5
    nz_l, = _st_chan(Nn, (2,)); nz_l = nz_l * 2.0 - 1.0

    a, b, c = _st_chan(F1, (0, 1, 2)); Lz_l, Mz_l, Wz_l = _zs(a, cov_l), _zs(b, cov_l), _zs(c, cov_l)
    a, b, c = _st_chan(F2, (0, 1, 2)); MN_l, ST_l, LI_l = _zs(a, cov_l), _zs(b, cov_l), _zs(c, cov_l)
    a, b = _st_chan(F3, (0, 1)); PT_l, BC_l = _zs(a, cov_l), b
    ao_l, = _st_chan(AO, (0,)); ao_l = np.clip(ao_l, 0.0, 1.0)
    V_l = _st_chan(V, (0, 1, 2)) if V is not None else None
    del a, b, c
    for im in (P, Nn, F1, F2, F3, V):          # bellek: artik gerekmiyor
        if im is not None:
            bpy.data.images.remove(im)
    P = Nn = F1 = F2 = F3 = V = None
    # --- tam cozunurluk alanlari (n x n)
    Fh, GRh, SPh, covh = _st_chan(HI, (0, 1, 2, 3)); cov = covh > 0.5; del covh
    Fh = _zs(Fh, cov); GRh = _zs(GRh, cov)
    SHh, SLh, SMh = _st_chan(HI2, (0, 1, 2))
    SHh = _zs(SHh, cov); SMh = _zs(SMh, cov)
    SLh = np.clip(SLh, 0.0, 1.0)
    for im in (HI, HI2):
        bpy.data.images.remove(im)
    gc.collect()

    var = K['var']
    if tint is not None:
        tc = np.array(tint[:3], np.float32)
        c_light = tc * np.array((1.2, 1.17, 1.1), np.float32)
        c_mid = tc
        c_dark = tc * np.array((0.74, 0.75, 0.8), np.float32)
    else:
        c_light, c_mid, c_dark = K['light'], K['mid'], K['dark']
    BA = np.stack(K['bands']) if kind == 'sandstone' else None

    out = np.empty((n, n, 4), np.float32)
    out[..., 3] = 1.0
    MOSS = np.empty((n, n), np.float32)
    LICH = np.empty((n, n), np.float32)
    STRIP = 512
    for r0 in range(0, n, STRIP):
        r1 = min(n, r0 + STRIP)
        U = lambda x: _up(x, n, r0, r1)
        pz, nz, Lz, Mz, Wz = U(pz_l), U(nz_l), U(Lz_l), U(Mz_l), U(Wz_l)
        MNz, STz, LIz, PT, BC, ao = U(MN_l), U(ST_l), U(LI_l), U(PT_l), U(BC_l), np.clip(U(ao_l), 0.0, 1.0)
        Fz, GRz, SP = Fh[r0:r1], GRh[r0:r1], SPh[r0:r1]
        SHz, SL, SMz = SHh[r0:r1], SLh[r0:r1], SMh[r0:r1]
        occ = ao ** 0.85

        # 1) ana ton: genis lekeler + asinma kabartisi (cikinti acik, cukur koyu) + dogal benek
        t = 0.5 + var * (0.2 * Lz + 0.09 * Mz) + 0.07 * SHz + 0.05 * K['mottle'] * SMz
        t = np.clip(t, 0.0, 1.0)[..., None]
        base = np.where(t < 0.5, c_dark + (c_mid - c_dark) * (t * 2.0), c_mid + (c_light - c_mid) * (t * 2.0 - 1.0))
        # 2) katmanlar
        if BA is not None:
            nb = len(BA)
            fl = np.floor(BC)
            fr = (BC - fl)[..., None]
            i0 = np.mod(fl.astype(np.int64), nb)
            i1 = np.mod(i0 + 1, nb)
            bc = BA[i0] + (BA[i1] - BA[i0]) * _ss(0.55, 0.95, fr)
            bc = bc * (1.0 + 0.05 * _ss(0.85, 0.97, fr) - 0.05 * _ss(0.25, 0.0, fr))
            base = bc * (0.82 + 0.36 * t)
            del fl, fr, i0, i1, bc
        elif K['strata'] > 0:
            fl = np.floor(BC)
            fr = BC - fl
            sv = _hash1(fl) + (_hash1(fl + 1.0) - _hash1(fl)) * _ss(0.6, 1.0, fr)
            base *= (1.0 + K['strata'] * 0.055 * sv[..., None] * np.array((1.0, 0.92, 0.75), np.float32))
            del fl, fr, sv
        if V_l is not None:
            vcu = np.stack([U(V_l[i]) for i in range(3)], -1)
            base = base + (vcu * (0.86 + 0.28 * t) - base) * vcol
            del vcu
        del t
        # 3) sicak/soguk genis lekeler
        base *= (1.0 + 0.05 * var * Wz[..., None] * WARM_TINT)
        # 4) tane + yumusak benek (biber gibi nokta degil: soluk, kucuk)
        base *= (1.0 + K['grain'] * GRz + 0.02 * Fz)[..., None]
        sp = SP - 0.5
        dk = np.clip(-sp * 2.0, 0, 1) * K['speck']
        lt = np.clip(sp * 2.0, 0, 1) * K['speck']
        base *= (1.0 - 0.16 * dk)[..., None]
        base += ((base * 1.18 + 0.01) - base) * (0.45 * lt)[..., None]
        del sp, dk, lt
        # 5) form: ust yuz gunes/toz ile hafif acik-sicak, alt yuz serin-koyu; oyuklarda sicak koyuluk
        f = K['form']
        base *= (1.0 + f * 0.07 * nz)[..., None]
        base *= 1.0 + (np.clip(nz, 0, 1) * 0.03 * f)[..., None] * np.array((1, 0.45, -0.5), np.float32)
        base *= (K['ao_min'] + (1.0 - K['ao_min']) * occ)[..., None]
        base *= 1.0 - ((1.0 - occ) * 0.25)[..., None] * np.array((0.0, 0.08, 0.2), np.float32)
        if ground_z is not None:
            gocc = _ss(ground_z - 0.2, ground_z + max(0.5, dirt_h * 1.6), pz)
            base *= (0.76 + 0.24 * gocc)[..., None]
            del gocc
        # 6) asinmis kenarlar ve kabarti tepeleri hafif acik
        base *= (1.0 + np.clip(PT, -1.5, 2.0) * 0.03 * K['edge'] + np.clip(SHz, 0.0, 2.5) * 0.025)[..., None]
        # 7) yan yuzlerde su izi (koyu) ve demir lekesi (sicak), asagi dogru uzanan yumusak seritler
        side = 1.0 - np.abs(nz)
        wet = _ss(0.6, 1.8, STz) * side * K['streak']
        base *= (1.0 - 0.13 * wet)[..., None]
        iron = _ss(0.7, 1.9, Wz) * _ss(0.2, 1.2, -STz) * side * K['iron']
        base *= 1.0 + (iron * 0.6)[..., None] * (IRON_TINT - 1.0)
        del side, wet, iron
        # 8) liken: koloni gurultusu x tarama deseni (yirtik, dogal kenar); yukari ve yana bakan, acik yuzlerde
        colony = _ss(-0.2, 0.9, LIz + 0.35 * Mz)
        li = np.clip(SL * 1.7, 0, 1) * colony * K['lichen'] * _ss(-0.35, 0.25, nz) * _ss(0.35, 0.7, ao)
        li = np.clip(li * 1.15, 0, 1)
        pick = Wz + 0.6 * Mz
        lc = np.where((pick > 0.9)[..., None], LICHEN_OCHRE,
                      np.where((pick < -1.1)[..., None], LICHEN_MINT, LICHEN_SAGE))
        lc = np.where(((pick > 1.6) & (SMz > 0.8))[..., None], LICHEN_ORANGE, lc)
        lc = lc * (0.93 + 0.07 * GRz)[..., None]
        # 9) yosun: ust yuzlerde, kivrimlarda biraz daha asagi iner; kenarlari tane ile yirtik
        upw = _ss(0.05, 0.65, nz)        # gurultu katkisi yalnizca yukari bakan yuzlerde: yanlarda yama olmasin
        mf = nz * 0.8 + (0.3 * MNz + 0.08 * Lz) * upw + (1.0 - ao) * 0.2 * _ss(-0.2, 0.4, nz) - 0.05 * SHz - K['moss_bias']
        mf = mf + 0.045 * Fz + 0.03 * GRz
        mossm = _ss(0.72, 0.8, mf) * min(1.0, K['moss'])
        del upw
        li *= (1.0 - mossm)
        base += (lc - base) * (0.82 * li)[..., None]
        clump = np.clip(0.5 + 0.22 * GRz + 0.12 * Fz + 0.15 * MNz + 0.1 * SHz, 0, 1)[..., None]
        mc = MOSS_DARK + (MOSS_LIGHT - MOSS_DARK) * clump
        rim = (_ss(0.0, 0.5, mossm) * _ss(1.0, 0.5, mossm))[..., None]      # kenar: kuru, sarimsi
        mc = mc + (MOSS_DRY - mc) * rim * 0.45
        mc = mc * (0.72 + 0.28 * occ)[..., None]
        base += (mc - base) * (mossm * 0.96)[..., None]
        # 10) taban topragi
        if ground_z is not None:
            dz = (ground_z + dirt_h - pz) / max(dirt_h, 1e-3)
            dm = _ss(0.0, 1.0, dz + 0.25 * Mz + 0.1 * SHz) * K['dirt']
            dcol = DIRT_COL * (1.0 + 0.08 * Fz)[..., None]
            base += (dcol - base) * (0.7 * dm)[..., None]
            del dz, dm, dcol
        out[r0:r1, :, :3] = _st_srgb(np.clip(base, 0.0, 1.0))
        MOSS[r0:r1] = mossm
        LICH[r0:r1] = li
        del base, mc, lc, li, mossm, clump, rim, mf, colony, pick

    del pz_l, nz_l, Lz_l, Mz_l, Wz_l, MN_l, ST_l, LI_l, PT_l, BC_l, ao_l, V_l, Fh, GRh, SPh, SHh, SLh, SMh
    out[..., :3] = _st_fill(out[..., :3], covr)
    Aim = _st_img(name + "_A", n, is_float=False, cs='sRGB')
    Aim.pixels.foreach_set(out.ravel())
    del out
    gc.collect()
    Aim.filepath_raw = tdir + "/" + name + "_A.png"
    Aim.file_format = 'PNG'
    Aim.save()

    # --- yosun/liken maskesi -> yukseklik grafigi -> normal
    MM = _st_img("_sMM", n, is_float=False)
    mm4 = np.zeros((n, n, 4), np.float32)
    mm4[..., 0] = MOSS; mm4[..., 1] = LICH; mm4[..., 3] = 1.0
    del MOSS, LICH
    # kabartma (yosun/liken) maskesi UV ile orneklenir: ada disi 0 kalirsa dikis boyunca sahte basamak -> catlak cizgisi
    mm4[..., :2] = _st_fill(mm4[..., :2], covr)
    MM.pixels.foreach_set(mm4.ravel())
    del mm4
    gc.collect()
    h = G.height(K, A, AO, MM)
    bp = T.n('ShaderNodeBump', in_Strength=1.0, in_Distance=1.0)
    T.link(h, bp.inputs['Height'])
    T.link(bp.outputs['Normal'], G.bsdf.inputs['Normal'])
    NM = _st_img("_sNM", n, is_float=False)
    _st_bake_kind(G, NM, 'NORMAL', 4, mg_hi)
    nmA = _st_arr(NM)
    nmA[..., :3] = _st_fill(nmA[..., :3], covr)
    nmA[..., 3] = 1.0
    NM.pixels.foreach_set(nmA.ravel())
    del nmA, cov, covr
    gc.collect()
    NM.filepath_raw = tdir + "/" + name + "_N.png"
    NM.file_format = 'PNG'
    NM.save()
    t2 = time.time()

    me.materials.clear()
    for om in old_mats:
        me.materials.append(om)
    bpy.data.materials.remove(mat)
    for im in (AO, MM, NM, Aim):
        bpy.data.images.remove(im)
    gc.collect()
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
            stone_preview(ob, name, tdir, ground=ground_z)
        except Exception as e:
            r += " preview-hata " + str(e)
    print(r)
    return r


def stone_preview(ob, name, tdir=None, out_dir=None, ground=0.0):
    """Pisirilen dokularla Cycles onizlemesi (yalnizca gelistirme): sicak gunes, gokyuzu, cim rengi zemin."""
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
    bsdf.inputs['Roughness'].default_value = 0.85
    me.materials.clear()
    me.materials.append(mat)
    sc = bpy.context.scene
    pe = sc.render.engine
    sc.render.engine = 'CYCLES'
    sc.cycles.samples = 24
    sc.render.resolution_x, sc.render.resolution_y = 1200, 800
    sc.view_settings.view_transform = 'AgX'
    w = sc.world
    w.use_nodes = True
    bg = w.node_tree.nodes.get("Background")
    if bg:
        bg.inputs['Color'].default_value = (0.45, 0.6, 0.9, 1)
        bg.inputs['Strength'].default_value = 0.7
    sun = bpy.data.objects.get("_stSun")
    if sun is None:
        sun = bpy.data.objects.new("_stSun", bpy.data.lights.new("_stSun", 'SUN'))
        work_collection().objects.link(sun)
    sun.data.energy = 4.0
    sun.data.color = (1.0, 0.88, 0.7)
    sun.data.angle = math.radians(3)
    sun.rotation_euler = (math.radians(55), 0, math.radians(35))
    gnd = bpy.data.objects.get("_stGround")
    if gnd is None:
        gm = bpy.data.meshes.new("_stGround")
        gm.from_pydata([(-200, -200, 0), (200, -200, 0), (200, 200, 0), (-200, 200, 0)], [], [(0, 1, 2, 3)])
        gnd = bpy.data.objects.new("_stGround", gm)
        work_collection().objects.link(gnd)
        gmat = bpy.data.materials.new("_stGroundM")
        gmat.use_nodes = True
        gmat.node_tree.nodes.get("Principled BSDF").inputs['Base Color'].default_value = (0.14, 0.3, 0.06, 1)
        gm.materials.append(gmat)
    gnd.location.z = ground if ground is not None else -50.0
    cam = bpy.data.objects.get("_stCam")
    if cam is None:
        cam = bpy.data.objects.new("_stCam", bpy.data.cameras.new("_stCam"))
        work_collection().objects.link(cam)
    cam.data.lens = 40
    bb = [ob.matrix_world @ Vector(c) for c in ob.bound_box]
    ctr = sum(bb, Vector()) / 8
    rad = max((b - ctr).length for b in bb)
    for tag, d, el, az, lens in (("", 2.4, 0.35, 0.6, 40), ("_close", 1.45, 0.3, 2.2, 40), ("_macro", 1.1, 0.2, 3.6, 110)):
        eye = ctr + Vector((math.cos(az) * math.cos(el), math.sin(az) * math.cos(el), math.sin(el))) * rad * d
        look = ctr
        cam.data.lens = lens
        cam.location = eye
        cam.rotation_euler = (look - eye).to_track_quat('-Z', 'Y').to_euler()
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
