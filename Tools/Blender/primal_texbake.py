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
    x = np.clip(x, 0.0, 1.0).astype(np.float32)
    return np.where(x <= 0.0031308, x * 12.92, 1.055 * np.power(x, 1.0 / 2.4) - 0.055)


def _upscale(a, n):
    """Bilinear buyutme (h,w,c) -> (n,n,c)."""
    h, w = a.shape[:2]
    ys = np.linspace(0, h - 1, n)
    xs = np.linspace(0, w - 1, n)
    y0 = np.floor(ys).astype(int); x0 = np.floor(xs).astype(int)
    y1 = np.minimum(y0 + 1, h - 1); x1 = np.minimum(x0 + 1, w - 1)
    fy = (ys - y0)[:, None, None].astype(np.float32); fx = (xs - x0)[None, :, None].astype(np.float32)
    a = a.astype(np.float32)
    a00 = a[y0][:, x0]; a01 = a[y0][:, x1]; a10 = a[y1][:, x0]; a11 = a[y1][:, x1]
    return (a00 * (1 - fx) + a01 * fx) * (1 - fy) + (a10 * (1 - fx) + a11 * fx) * fy


def _pp_fill(a, cov):
    """Itme-cekme (pull-push) dolgu: kapsanmayan TUM pikselleri en yakin adalarin renginden doldurur.
    Eski yol (8-10 piksel genisletme + siyah/ortalama arka plan) mip seviyelerinde ada kenarlarina siyah/koyu
    sizdiriyordu -> govdede UV dikisleri boyunca 'catlak / delik' gorunumu. a: (H,W,C) float, cov: (H,W) bool.
    Boyut 2'nin kuvveti olmali (1024/2048/4096)."""
    a = a.astype(np.float32)
    w = cov.astype(np.float32)
    if not cov.any():
        return a
    lv = []
    A = a * w[..., None]
    W = w
    while A.shape[0] > 1 and A.shape[1] > 1:
        lv.append((A, W))
        h2, w2 = A.shape[0] // 2, A.shape[1] // 2
        A = A[:h2 * 2, :w2 * 2].reshape(h2, 2, w2, 2, -1).sum(axis=(1, 3))
        W = W[:h2 * 2, :w2 * 2].reshape(h2, 2, w2, 2).sum(axis=(1, 3))
    est = A / np.maximum(W, 1e-6)[..., None]
    for A, W in reversed(lv):
        up = np.repeat(np.repeat(est, 2, axis=0), 2, axis=1)[:A.shape[0], :A.shape[1]]
        k = np.clip(W, 0.0, 1.0)[..., None]
        est = np.where(W[..., None] > 0, A / np.maximum(W, 1e-6)[..., None], up) * k + up * (1.0 - k)
    out = a.copy()
    out[~cov] = est[~cov]
    return out


def _cov_bake(ob, T, size):
    """Gercek UV kapsamasi: sabit beyaz isik, payi 0, 8 bit goruntu (temizleme siyah). Kayan noktali goruntulerde
    pisirme temizligi alfayi 1 birakiyordu -> alfa ile kapsama tum dokuyu 'kapsanmis' sayiyordu (dolgu calismadi)."""
    im = _img("_COV%d" % size, size, is_float=False)
    T.tex.image = im
    T.N.active = T.tex
    for l in list(T.out.inputs['Surface'].links):
        T.L.remove(l)
    for l in list(T.em.inputs['Color'].links):
        T.L.remove(l)
    T.em.inputs['Color'].default_value = (1.0, 1.0, 1.0, 1.0)
    T.link(T.em.outputs[0], T.out.inputs['Surface'])
    bpy.context.scene.cycles.samples = 1
    bpy.ops.object.bake(type='EMIT', margin=0, use_clear=True)
    cov = _arr(im)[..., 0] > 0.5
    bpy.data.images.remove(im)
    return cov


def _dilate(rgb, cov, it=6):
    """Kapsanmayan pikselleri komsu ortalamasiyla doldurur (dikis payi)."""
    rgb = rgb.astype(np.float32); cov = cov.astype(np.float32)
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


def _detail_graph(T, skin, cell, coord, anat=None):
    """(yukseklik, renk carpani) ciktilari: ten turune gore prosedurel ince detay. coord: obje uzayi.
    anat: yaratiklarda anatomi soketleri (axial, big, scute, fold...) -> bolgeye gore pul boyu, karin plakalari."""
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

    def lerp(a, b, t):
        return T.math('ADD', a, T.math('MULTIPLY', T.math('SUBTRACT', b, a), t))

    if anat is not None and skin == 'scales':
        # Okunur pul deseni (gurultu degil): yuvarlak, duz tepeli cakil pullar + ince oluk.
        # Sirt/govde ustu iri pul, bas-bacak-karin yani ince pul (anat big); karinda enine plakalar (scute).
        # Canli deri: pullar yuvarlak, yumusak kubbeli; aralari genis ve sig oluk (ince koyu catlak agi = kuru camur)
        def pebble(scale, amp):
            e = voronoi(coord, scale, feature='DISTANCE_TO_EDGE').outputs['Distance']
            f1 = voronoi(coord, scale)
            sp = T.n('ShaderNodeSeparateColor')
            T.link(f1.outputs['Color'], sp.inputs[0])
            dome = T.math('MULTIPLY', T.math('POWER', T.math('MULTIPLY', e, 2.6, clamp=True), 0.8), amp)
            groove = T.math('MULTIPLY', T.math('SUBTRACT', 1.0, T.math('MULTIPLY', e, 6.5, clamp=True)), amp)
            return dome, groove, sp.outputs[0]
        dB, gB, rB = pebble(k * 0.7, 1.0)
        dS, gS, rS = pebble(k * 1.5, 0.45)
        big = anat['big']
        dome, groove, rnd = lerp(dS, dB, big), lerp(gS, gB, big), lerp(rS, rB, big)
        ax = T.math('ADD', anat['axial'], T.math('MULTIPLY', T.math('SUBTRACT', noise(coord, k * 0.3, 2.0), 0.5), cell * 0.5))
        band = T.math('MULTIPLY', T.math('ADD', T.math('SINE', T.math('MULTIPLY', ax, 2 * math.pi / (cell * 2.1))), 1.0), 0.5)
        sc_dome = T.math('POWER', band, 0.3)
        sc_groove = T.math('SUBTRACT', 1.0, T.math('MULTIPLY', band, 14.0, clamp=True))
        scute = anat['scute']
        h_p = T.math('ADD', T.math('MULTIPLY', dome, 0.7), T.math('MULTIPLY', rnd, 0.06))
        h_s = T.math('ADD', T.math('MULTIPLY', sc_dome, 0.7), T.math('MULTIPLY', dS, 0.08))
        h = lerp(h_p, h_s, scute)
        gr = lerp(groove, T.math('MULTIPLY', sc_groove, 0.6), scute)
        low = noise(coord, k * 0.22, 2.0)
        cm = T.math('ADD', 0.97, T.math('MULTIPLY', T.math('SUBTRACT', rnd, 0.5), 0.07))
        cm = T.math('SUBTRACT', cm, T.math('MULTIPLY', gr, 0.045))
        cm = T.math('ADD', cm, T.math('MULTIPLY', T.math('SUBTRACT', low, 0.5), 0.1))
        return h, cm
    if anat is not None and skin == 'fur':
        # kurk kabuklarinin altindaki deri/kil tabani: yumusak tutam kumeleri, cok hafif kil yonu (kuru cizgi yok)
        st = mapping((1.0, 1.0, 0.35))
        strands = noise(st, k * 1.2, 2.0, 0.5)
        clump = voronoi(mapping((1.0, 1.0, 0.6)), k * 0.5)
        cl = T.math('SUBTRACT', 1.0, T.math('MULTIPLY', clump.outputs['Distance'], 1.1, clamp=True))
        cl = T.math('POWER', cl, 1.5)
        h = T.math('ADD', T.math('MULTIPLY', strands, 0.08), T.math('MULTIPLY', cl, 0.35))
        cm = T.math('ADD', 0.96, T.math('MULTIPLY', T.math('SUBTRACT', strands, 0.5), 0.07))
        cm = T.math('ADD', cm, T.math('MULTIPLY', cl, 0.04))
        return h, cm
    if anat is not None and skin == 'hide':
        # kalin deri (fil/gergedan): uzun yumusak kirisiklar + ince poligon catlak agi (fil derisi), az gozenek
        st = mapping((1.0, 1.0, 3.2))
        nz = noise(st, k * 0.9, 4.0, 0.5, 0.3)
        crease = T.math('POWER', T.math('SUBTRACT', 1.0, T.math('MULTIPLY', T.math('ABSOLUTE', T.math('SUBTRACT', nz, 0.5)), 8.0, clamp=True)), 2.0)
        cr = voronoi(mapping((1.0, 1.0, 1.6)), k * 1.1, feature='DISTANCE_TO_EDGE')
        crack = T.math('SUBTRACT', 1.0, T.math('MULTIPLY', cr.outputs['Distance'], 10.0, clamp=True))
        soft = noise(coord, k * 0.4, 3.0)
        h = T.math('SUBTRACT', T.math('MULTIPLY', soft, 0.5), T.math('MULTIPLY', crease, 0.3))
        h = T.math('SUBTRACT', h, T.math('MULTIPLY', crack, 0.07))
        cm = T.math('ADD', 0.96, T.math('MULTIPLY', T.math('SUBTRACT', noise(coord, k * 0.25, 2.0), 0.5), 0.14))
        cm = T.math('SUBTRACT', cm, T.math('MULTIPLY', crease, 0.05))
        cm = T.math('SUBTRACT', cm, T.math('MULTIPLY', crack, 0.02))
        return h, cm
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


def _bake_mat(ob, skin, cell, bump, anat_on=False):
    """anat_on: yaratik (iskelet bilgisi var) -> 'Anat'/'Anat2' nokta ozniteliklerinden anatomik kirisik/pul bolgeleri.
    Statik dekor (tas) yolu eskisiyle aynidir."""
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

    anat = None
    sockets_extra = {}
    if anat_on:
        a1 = T.n('ShaderNodeAttribute', attribute_name="Anat")
        a2 = T.n('ShaderNodeAttribute', attribute_name="Anat2")
        s1 = T.n('ShaderNodeSeparateColor')
        s2 = T.n('ShaderNodeSeparateColor')
        T.link(a1.outputs['Color'], s1.inputs[0])
        T.link(a2.outputs['Color'], s2.inputs[0])
        anat = {'wet': s1.outputs[0], 'thin': s1.outputs[1], 'fold': s1.outputs[2],
                'axial': s2.outputs[0], 'big': s2.outputs[1], 'scute': s2.outputs[2]}
        sockets_extra = {'anat': a1.outputs['Color']}

    h_skin, cm_skin = _detail_graph(T, skin, cell, tc.outputs['Object'], anat)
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
    kc = 1.0 / cell
    if anat is not None:
        # Anatomik kirisiklar: bacak/hortum/boyun/kuyruk eksenine dik halka kivrimlari (fil hortumu, bilek, boyun alti)
        # + eklem kivrimlari. Agirlik (fold) Python'da kemiklerden hesaplanir; rastgele "kuru" kivrim yok.
        jn = T.n('ShaderNodeTexNoise', in_Scale=kc * 0.22, in_Detail=2.0, in_Roughness=0.5)
        T.link(tc.outputs['Object'], jn.inputs['Vector'])
        axd = T.math('ADD', anat['axial'], T.math('MULTIPLY', T.math('SUBTRACT', jn.outputs['Fac'], 0.5), cell * 1.5))
        wv = T.math('SINE', T.math('MULTIPLY', axd, 2 * math.pi / (cell * 1.7)))
        crease = T.math('POWER', T.math('SUBTRACT', 1.0, T.math('ABSOLUTE', wv)), 6.0)
        bn = T.n('ShaderNodeTexNoise', in_Scale=kc * 0.5, in_Detail=2.0)
        T.link(tc.outputs['Object'], bn.inputs['Vector'])
        crease = T.math('MULTIPLY', crease, T.math('MULTIPLY', T.math('SUBTRACT', bn.outputs['Fac'], 0.22), 3.0, clamp=True))
        cf = T.math('MULTIPLY', crease, anat['fold'])
        if skin in ('fur', 'feather'):
            cf = T.math('MULTIPLY', cf, 0.15)          # kurk altinda halka kirisik = tahta damari gorunumu
        mn = T.n('ShaderNodeTexNoise', in_Scale=kc * 0.075, in_Detail=3.0, in_Roughness=0.5)
        T.link(tc.outputs['Object'], mn.inputs['Vector'])
        h_mid = T.math('SUBTRACT', T.math('MULTIPLY', mn.outputs['Fac'], 0.5), T.math('MULTIPLY', cf, 0.9))
        h_mid = T.math('MULTIPLY', h_mid, body)
        k_soft = {'fur': 0.45, 'feather': 0.6, 'scales': 0.8}.get(skin, 0.9)
        coarse = T.n('ShaderNodeBump', in_Strength=min(1.0, bump * 0.75 * k_soft), in_Distance=cell * 1.6)
        T.link(h_mid, coarse.inputs['Height'])
        cm_mod = T.math('SUBTRACT', cm_skin, T.math('MULTIPLY', cf, 0.12))
        cm_mod = T.math('ADD', cm_mod, T.math('MULTIPLY', T.math('SUBTRACT', mn.outputs['Fac'], 0.5), 0.08))
        cm = lerp(cm_part, cm_mod, body)
        k_fine = {'fur': 0.2, 'feather': 0.5, 'scales': 0.62}.get(skin, 0.8)
        bp = T.n('ShaderNodeBump', in_Strength=min(1.0, bump * 0.85 * k_fine), in_Distance=cell * 0.4)
    elif skin != 'stone':
        # orta olcek kabartma: kas/yag kabarikliklari + derin deri kivrimlari (boyun, eklem, karin)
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
        bp = T.n('ShaderNodeBump', in_Strength=min(1.0, bump * 1.25), in_Distance=cell * 0.5)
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
    T.sockets.update(sockets_extra)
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


# ======================================================================
# Anatomi: kemiklerden bolge haritasi (kurk boyu, islak burun, ince/isik gecirgen kisimlar, kirisik bolgeleri,
# pul boyu, karin plakalari). Her nokta en yakin kemiklere yumusak agirlikla baglanir -> bolge sinirlari dikissiz.

def _ss(a, b, x):
    t = np.clip((x - a) / (b - a), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def _bone_class(nm):
    if nm in ('Hips', 'Spine'):
        return 'torso'
    for pre, c in (('Neck', 'neck'), ('Head', 'head'), ('Jaw', 'jaw'), ('Tail', 'tail'), ('Trunk', 'trunk'),
                   ('Ear', 'ear'), ('Arm_', 'arm'), ('UpperArm', 'leg_up'), ('Thigh', 'leg_up'),
                   ('Forearm', 'leg_mid'), ('Shin', 'leg_mid'), ('Cannon', 'leg_low'), ('Hoof', 'foot')):
        if nm.startswith(pre):
            return c
    return 'torso'


_CHAIN = {'torso': 'torso', 'neck': 'neck', 'head': 'neck', 'jaw': 'jaw', 'tail': 'tail', 'trunk': 'trunk',
          'ear': 'ear', 'arm': 'arm', 'leg_up': 'leg', 'leg_mid': 'leg', 'leg_low': 'leg', 'foot': 'leg'}

# kurk boyu profili (1 = Unity'deki _FurLength). sinif: (kemik basinda, kemik ucunda)
_FUR_DEFAULT = {'torso': (1.0, 1.0), 'neck': (1.0, 0.95), 'head': (0.75, 0.1), 'jaw': (0.6, 0.15), 'tail': (0.9, 0.7),
                'trunk': (0.18, 0.04), 'ear': (0.45, 0.3), 'arm': (0.6, 0.4), 'leg_up': (0.9, 0.75),
                'leg_mid': (0.7, 0.45), 'leg_low': (0.45, 0.25), 'foot': (0.12, 0.0),
                'skirt': 0.0, 'back': 0.0, 'belly': 1.0, 'hump': 0.0, 'crown': 0.0, 'ruff': 0.0, 'shag': 0.12, 'eyeclear': 0.0}
FUR_PROFILE = {
    # 1 = Unity'deki _FurLength (PrimalSkinSetup: Mammoth 0.34 m, WoollyRhino 0.26, Megatherium 0.28, CaveBear 0.13).
    # Kabuk kurk tum govdeyi kaplar: etek (karin/yan alti) en uzun, omuz kamburu + bas tepesi kabarik,
    # yuz/hortum/alt bacak kisa, tirnak/ayak tabani bos. shag = dusuk frekansli boy dalgalanmasi (dagnik yun).
    # Mamut (_FurLength 0.85 m, _FurHang: uzun kil deriye teget sarkar): etek (yan alti) 0.85 m, govde 0.33, karin ortasi
    # kisa (belly/belly_nz: etek kenarinda boy egimi -> kabuklar dik perde olur), boyun/omuz kamburu 0.4, bas tepesi kabarik,
    # yuz/hortum/alt bacak kisa; eyeclear = goz cevresi aciklik (x goz yaricapi).
    'Mammoth': {'torso': (0.39, 0.39), 'neck': (0.45, 0.42), 'head': (0.2, 0.04), 'jaw': (0.2, 0.06), 'trunk': (0.065, 0.016),
                'ear': (0.13, 0.1), 'leg_up': (0.58, 0.48), 'leg_mid': (0.42, 0.29), 'leg_low': (0.23, 0.11),
                'foot': (0.05, 0.0), 'tail': (0.2, 0.18), 'skirt': 0.61, 'back': 0.05, 'hump': 0.24, 'crown': 0.2,
                'shag': 0.3, 'eyeclear': 0.0, 'belly': 0.22, 'belly_nz': (-0.62, -0.93)},
    'WoollyRhino': {'torso': (0.55, 0.55), 'neck': (0.65, 0.6), 'head': (0.45, 0.06), 'jaw': (0.4, 0.1), 'ear': (0.35, 0.3),
                    'leg_up': (0.6, 0.5), 'leg_mid': (0.45, 0.3), 'leg_low': (0.3, 0.15), 'foot': (0.04, 0.0),
                    'tail': (0.4, 0.3), 'skirt': 0.45, 'back': 0.1, 'hump': 0.3, 'crown': 0.12, 'shag': 0.28},
    'Megatherium': {'torso': (0.65, 0.65), 'neck': (0.75, 0.7), 'head': (0.5, 0.08), 'jaw': (0.4, 0.1), 'arm': (0.7, 0.5),
                    'leg_up': (0.8, 0.7), 'leg_mid': (0.6, 0.45), 'leg_low': (0.4, 0.2), 'foot': (0.05, 0.0),
                    'tail': (0.6, 0.4), 'skirt': 0.35, 'hump': 0.1, 'shag': 0.32},
    'CaveBear': {'torso': (0.85, 0.85), 'neck': (0.95, 0.9), 'head': (0.6, 0.08), 'jaw': (0.5, 0.1), 'ear': (0.5, 0.45),
                 'leg_up': (0.9, 0.8), 'leg_mid': (0.8, 0.6), 'leg_low': (0.55, 0.4), 'foot': (0.3, 0.05),
                 'skirt': 0.15, 'back': 0.1, 'belly': 0.9, 'hump': 0.15, 'ruff': 0.15, 'shag': 0.2},
    'Smilodon': {'head': (0.75, 0.35), 'jaw': (0.65, 0.4), 'leg_low': (0.6, 0.45), 'foot': (0.35, 0.15),
                 'tail': (0.9, 0.8), 'belly': 0.8, 'muzzle': 0.55},
    'DireWolf': {'torso': (0.75, 0.75), 'neck': (0.95, 0.9), 'head': (0.55, 0.1), 'leg_low': (0.4, 0.3),
                 'foot': (0.25, 0.08), 'back': 0.12, 'tail': (1.0, 1.0), 'ruff': 0.3, 'shag': 0.15},
    'Hipparion': {'head': (0.65, 0.12), 'leg_low': (0.35, 0.2), 'foot': (0.0, 0.0)},
    'Megaloceros': {'neck': (1.0, 1.0), 'head': (0.6, 0.1), 'leg_low': (0.35, 0.2), 'foot': (0.0, 0.0), 'belly': 0.8},
    'Entelodon': {'head': (0.45, 0.05), 'jaw': (0.4, 0.08), 'leg_low': (0.4, 0.25), 'foot': (0.0, 0.0), 'back': 0.3},
    'Gastornis': {'neck': (0.95, 0.7), 'head': (0.55, 0.0), 'jaw': (0.2, 0.0), 'leg_up': (0.9, 0.5), 'leg_mid': (0.3, 0.0),
                  'leg_low': (0.0, 0.0), 'foot': (0.0, 0.0)},
    'Velociraptor': {'head': (0.6, 0.05), 'jaw': (0.3, 0.0), 'arm': (1.0, 1.0), 'leg_up': (0.9, 0.6), 'leg_mid': (0.4, 0.0),
                     'leg_low': (0.0, 0.0), 'foot': (0.0, 0.0), 'tail': (1.0, 0.9)},
}

# canli deri katmani: cs = karin acik/sirt koyu, mott = lekelenme, flush = ince yerlerde sicak/pembe kan rengi,
# wet = burun/dudak islakligi, wrinkle = kirisik yogunlugu, blotch = koyu benek (dinozor)
_LOOK_DEFAULT = {
    'fur': {'cs': 0.35, 'mott': 0.09, 'flush': 0.35, 'wet': 1.0, 'wrinkle': 0.35, 'blotch': 0.0},
    'hide': {'cs': 0.22, 'mott': 0.11, 'flush': 0.25, 'wet': 0.8, 'wrinkle': 1.0, 'blotch': 0.0},
    'scales': {'cs': 0.3, 'mott': 0.12, 'flush': 0.18, 'wet': 0.35, 'wrinkle': 0.55, 'blotch': 0.14},
    'feather': {'cs': 0.3, 'mott': 0.07, 'flush': 0.2, 'wet': 0.3, 'wrinkle': 0.3, 'blotch': 0.0},
    'shell': {'cs': 0.15, 'mott': 0.1, 'flush': 0.1, 'wet': 0.3, 'wrinkle': 0.6, 'blotch': 0.0},
    'smooth': {'cs': 0.25, 'mott': 0.08, 'flush': 0.2, 'wet': 0.5, 'wrinkle': 0.4, 'blotch': 0.0},
}
SKIN_LOOK = {
    'Mammoth': {'wrinkle': 1.0, 'flush': 0.25},
    'WoollyRhino': {'wrinkle': 0.9},
    'Megatherium': {'wrinkle': 0.7},
    'TRex': {'blotch': 0.16, 'wrinkle': 0.65},
    'Triceratops': {'wrinkle': 0.7},
    'Ankylosaurus': {'blotch': 0.08},
}


def _vnoise(P, seed=0):
    """Vektorlu 3B deger gurultusu (0..1)."""
    P = np.asarray(P, np.float64)
    Pi = np.floor(P).astype(np.int64)
    f = P - Pi
    u = f * f * (3.0 - 2.0 * f)
    x, y, z = Pi[:, 0], Pi[:, 1], Pi[:, 2]
    res = np.zeros(len(P))
    for dx in (0, 1):
        wx = u[:, 0] if dx else 1.0 - u[:, 0]
        for dy in (0, 1):
            wy = u[:, 1] if dy else 1.0 - u[:, 1]
            for dz in (0, 1):
                wz = u[:, 2] if dz else 1.0 - u[:, 2]
                n = ((x + dx) * 73856093) ^ ((y + dy) * 19349663) ^ ((z + dz) * 83492791) ^ (seed * 2654435761)
                n = n & 0xFFFFFFFF
                n = ((n ^ (n >> 13)) * 1274126177) & 0xFFFFFFFF
                n = n ^ (n >> 16)
                res += wx * wy * wz * ((n & 0xFFFF) / 65535.0)
    return res


def _fbm(P, octaves=3, seed=0):
    tot, amp, acc = 0.0, 0.5, np.zeros(len(P))
    for o in range(octaves):
        acc += amp * _vnoise(P * (2.0 ** o) + o * 17.31, seed + o)
        tot += amp
        amp *= 0.5
    return acc / tot


def _anatomy(C, ob, nb, skin):
    """Govde noktalari (ilk nb) icin bolge dizileri. Doner: dict(fur, wet, thin, fold, axial, big, scute, H)."""
    me = ob.data
    V = np.empty(len(me.vertices) * 3, np.float32)
    me.vertices.foreach_get('co', V)
    V = V.reshape(-1, 3)[:nb].astype(np.float64)
    Nn = np.empty(len(me.vertices) * 3, np.float32)
    me.vertices.foreach_get('normal', Nn)
    Nn = Nn.reshape(-1, 3)[:nb].astype(np.float64)
    nz = Nn[:, 2]
    H = max(float(V[:, 2].max()), 0.1)
    bones = C.bones
    names = [b[0] for b in bones]
    cls = [_bone_class(n) for n in names]
    hd = np.array([tuple(b[1]) for b in bones], np.float64)
    tl = np.array([tuple(b[2]) for b in bones], np.float64)
    ab = tl - hd
    L2 = np.maximum((ab * ab).sum(1), 1e-9)
    Lb = np.sqrt(L2)
    rel = V[:, None, :] - hd[None]
    t = np.clip((rel * ab[None]).sum(2) / L2[None], 0.0, 1.0)
    D = np.linalg.norm(rel - ab[None] * t[..., None], axis=2)
    Dmin = D.min(1)
    sig = 0.035 * H
    W = np.exp(-(D - Dmin[:, None]) / sig)
    W /= W.sum(1, keepdims=True)
    # zincir boyunca birikimli eksen (halka kirisikleri kemik sinirlarinda kopmasin)
    idx = {n: i for i, n in enumerate(names)}
    off = np.zeros(len(bones))
    for i, b in enumerate(bones):
        par = b[3]
        if par and par in idx and _CHAIN[cls[idx[par]]] == _CHAIN[cls[i]]:
            off[i] = off[idx[par]] + Lb[idx[par]]
    axial = (W * (off[None] + t * Lb[None])).sum(1)

    def by_class(table, default=0.0):
        """table[class] = sayi ya da (t=0, t=1) -> noktalar icin yumusak agirlikli deger"""
        out = np.zeros(len(V))
        for i, c in enumerate(cls):
            v = table.get(c, default)
            if isinstance(v, tuple):
                k = _ss(0.45, 0.95, t[:, i]) if c in ('head', 'jaw') else t[:, i]
                val = v[0] + (v[1] - v[0]) * k
            else:
                val = v
            out += W[:, i] * val
        return out

    def cls_w(*cs):
        return sum((W[:, i] for i, c in enumerate(cls) if c in cs), np.zeros(len(V)))

    # --- kurk boyu
    prof = dict(_FUR_DEFAULT)
    prof.update(FUR_PROFILE.get(C.name, {}))
    fur = by_class(prof)
    body_w = cls_w('torso', 'neck', 'leg_up')
    fur += prof['skirt'] * body_w * _ss(0.15, -0.55, nz) * _ss(0.05 * H, 0.3 * H, V[:, 2])
    fur += prof['back'] * cls_w('torso', 'neck') * _ss(0.4, 0.9, nz)
    bz = prof.get('belly_nz', (-0.2, -0.8))     # mamut: yalniz karin ortasi kisa -> etek kenarinda boy egimi (perde)
    fur *= 1.0 + (prof['belly'] - 1.0) * _ss(bz[0], bz[1], nz) * (cls_w('torso', 'leg_up') if 'belly_nz' in prof else cls_w('torso'))
    # kambur (boyun ustu/omuz), bas tepesi perçemi, boyun yelesi (her yonde)
    fur += prof['hump'] * cls_w('neck') * _ss(0.2, 0.8, nz)
    fur += prof['crown'] * cls_w('head') * _ss(0.35, 0.85, nz)
    fur += prof['ruff'] * cls_w('neck')
    # dagnik yun: dusuk frekansli boy dalgalanmasi (kurk her yerde ayni boyda 'kesilmis' gorunmesin)
    if prof['shag'] > 0.0:
        fur *= 1.0 + prof['shag'] * 2.0 * (_fbm(V / (0.09 * H), 3, 71) - 0.5)
    fur *= _ss(0.0, 0.05 * H, V[:, 2])
    if skin not in ('fur', 'feather'):
        fur[:] = 0.0

    # --- islak burun / dudak
    wet = np.zeros(len(V))
    trunks = [n for n in names if n.startswith('Trunk')]
    if 'Head' in idx and not trunks:
        i = idx['Head']
        hdir = ab[i] / Lb[i]
        front = _ss(-0.2, 0.7, (Nn * hdir[None]).sum(1))
        sproj = ((V - hd[i][None]) * hdir[None]).sum(1)
        sel = W[:, i] > 0.5
        if sel.any():
            smax = float(np.percentile(sproj[sel], 99.5))
            wet += W[:, i] * _ss(smax - 0.2 * Lb[i], smax - 0.02 * Lb[i], sproj) * front
    if 'Jaw' in idx:
        i = idx['Jaw']
        wet += W[:, i] * _ss(0.75, 1.0, t[:, i]) * 0.6
    if trunks:
        i = idx[trunks[-1]]
        wet += W[:, i] * _ss(0.65, 1.0, t[:, i]) * 0.8
    for pb, bone in C.parts:
        if getattr(pb, 'eye_center', None) is not None:
            d = np.linalg.norm(V - np.array(tuple(pb.eye_center)), axis=1)
            wet = np.maximum(wet, _ss(pb.eye_r * 2.0, pb.eye_r * 1.1, d) * 0.6)
    wet = np.clip(wet, 0, 1)
    # islak burun / dudak / goz cevresi: ciplak deri. 'muzzle' > 0: kediler gibi kisa killi agiz (ciplak bant gibi durmasin)
    fur *= 1.0 - _ss(0.12, 0.45, wet) * (1.0 - prof.get('muzzle', 0.0))
    if prof.get('eyeclear', 0.0) > 0.0:         # uzun kurk goze sarkmasin (mamut)
        for pb, bone in C.parts:
            if getattr(pb, 'eye_center', None) is not None:
                d = np.linalg.norm(V - np.array(tuple(pb.eye_center)), axis=1)
                fur *= _ss(pb.eye_r * 1.4, pb.eye_r * prof['eyeclear'], d)

    # --- ince / isik geciren (kulak, burun ucu, hortum, kuyruk ucu, karin)
    thin = by_class({'ear': 1.0, 'trunk': (0.3, 0.5), 'head': (0.0, 0.45), 'jaw': (0.1, 0.3), 'tail': (0.05, 0.35),
                     'leg_low': 0.08, 'foot': 0.1, 'arm': 0.15})
    thin += 0.15 * _ss(-0.3, -0.85, nz) * cls_w('torso')
    thin = np.clip(thin, 0, 1)

    # --- kirisik bolgeleri: hortum/bilek/boyun alti/kuyruk halkalari + eklem cevresi
    fold = by_class({'trunk': 1.0, 'leg_low': 0.75, 'foot': 0.7, 'leg_mid': 0.45, 'neck': 0.15, 'leg_up': 0.12,
                     'torso': 0.08, 'tail': 0.3, 'head': 0.08, 'jaw': 0.35, 'arm': 0.5})
    fold += 0.5 * cls_w('neck') * _ss(0.2, -0.6, nz)
    near = D.argmin(1)
    for i, c in enumerate(cls):
        if c in ('leg_mid', 'leg_low', 'foot', 'arm') or names[i] == 'Neck1':
            sel = near == i
            rad = float(np.median(D[sel, i])) if sel.any() else 0.05 * H
            d = np.linalg.norm(V - hd[i][None], axis=1)
            fold += 0.55 * np.exp(-(d / (1.5 * rad + 1e-4)) ** 2)
    look = dict(_LOOK_DEFAULT.get(skin, _LOOK_DEFAULT['smooth']))
    look.update(SKIN_LOOK.get(C.name, {}))
    fold = np.clip(fold * look['wrinkle'], 0, 1)

    # --- pul boyu ve karin plakalari
    big = by_class({'torso': 1.0, 'tail': (1.0, 0.5), 'neck': 0.8, 'head': 0.3, 'jaw': 0.2, 'arm': 0.2,
                    'leg_up': 0.6, 'leg_mid': 0.35, 'leg_low': 0.25, 'foot': 0.2})
    big *= _ss(-0.55, 0.05, nz)
    scute = cls_w('torso', 'neck', 'tail', 'jaw') * _ss(-0.4, -0.78, nz)
    if skin != 'scales':
        scute[:] = 0.0
    return {'fur': np.clip(fur, 0, 1), 'wet': wet, 'thin': thin, 'fold': fold, 'axial': axial,
            'big': np.clip(big, 0, 1), 'scute': np.clip(scute, 0, 1), 'H': H, 'look': look}


def _alive(rgb, pos, nrm, an, look, H):
    """Canli deri renk katmani (dogrusal RGB, govde pikselleri): karin acik / sirt koyu, yumusak lekelenme,
    ince yerlerde kan sicakligi, kirisiklarda hafif koyulasma, islak burunda koyu-doygun ton."""
    nz = nrm[:, 2]
    wet, thin, fold = an[:, 0], an[:, 1], an[:, 2]
    lum = rgb @ np.array([0.2126, 0.7152, 0.0722])
    belly = _ss(-0.15, -0.75, nz) * look['cs']
    light = (rgb * 0.85 + lum[:, None] * 0.15) * 1.2 + np.array([0.018, 0.012, 0.004])
    out = rgb + (light - rgb) * belly[:, None]
    out *= (1.0 - _ss(0.35, 0.95, nz) * 0.25 * look['cs'])[:, None]
    m1 = _fbm(pos / (0.22 * H), 3, 11) - 0.5
    m2 = _fbm(pos / (0.06 * H), 2, 23) - 0.5
    tint = np.array([1.0, 0.92, 0.82])
    out *= 1.0 + (m1 * 2.0 * look['mott'])[:, None] * tint + (m2 * 0.7 * look['mott'])[:, None]
    if look.get('blotch', 0.0) > 0.0:
        bl = _ss(0.57, 0.68, _fbm(pos / (0.09 * H), 3, 37)) * _ss(-0.3, 0.4, nz)
        out *= (1.0 - bl * look['blotch'])[:, None]
    fl = (thin * look['flush'])[:, None]
    out = out * (1.0 - fl) + (out * np.array([1.18, 0.84, 0.8]) + np.array([0.03, 0.006, 0.006])) * fl
    out *= (1.0 - fold * 0.08)[:, None]
    out *= (1.0 - 0.22 * wet * look['wet'])[:, None]
    return np.clip(out, 0.0, 1.5)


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
    horn_fn = getattr(C, 'horn_fn', None)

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
    creature = bool(getattr(C, 'bones', None))
    A_ = None
    if creature:
        # anatomiye gore kurk boyu + bolge ozellikleri (kemiklerden)
        A_ = _anatomy(C, ob, nb, skin)
        for nm in ("Anat", "Anat2"):
            if nm in me.color_attributes:
                me.color_attributes.remove(me.color_attributes[nm])
        an1 = me.color_attributes.new("Anat", 'FLOAT_COLOR', 'POINT')
        an2 = me.color_attributes.new("Anat2", 'FLOAT_COLOR', 'POINT')
        nv = len(me.vertices)
        a1 = np.zeros((nv, 4), np.float32); a1[:, 3] = 1.0
        a2 = np.zeros((nv, 4), np.float32); a2[:, 3] = 1.0
        a1[:nb, 0], a1[:nb, 1], a1[:nb, 2] = A_['wet'], A_['thin'], A_['fold']
        a2[:nb, 0], a2[:nb, 1], a2[:nb, 2] = A_['axial'], A_['big'], A_['scute']
        # parcalar: kulak ince (isik gecirir), kil tutami yari ince, boynuz/dis/goz kalin
        sway = getattr(C, 'sway', {}) or {}
        for start, end, bone in getattr(C, 'ranges', []):
            th = 0.9 if bone.startswith('Ear') else 0.05
            a1[start:end, 1] = th
            for i in range(start, end):
                if i in sway:
                    a1[i, 1] = 0.45
        an1.data.foreach_set('color', a1.ravel())
        an2.data.foreach_set('color', a2.ravel())
    for v in me.vertices:
        if v.index < nb:
            if creature:
                f = float(A_['fur'][v.index])
                if fur_fn:
                    f *= fur_fn(v.co, v.normal)
            else:
                f = fur_fn(v.co, v.normal) if fur_fn else (1.0 if skin in ('fur', 'feather') else 0.0)
            for ec, er in eyes:      # goz cevresi kisa kil: kurk kabuklari gozu ortmesin
                f *= smoothstep(er * 1.3, er * 3.2, (v.co - ec).length)
            # C.horn_fn: deriden boynuz/gaga dokusuna (keratin: ince boyuna cizgi, deri hucresi yok) gecis 0..1
            hr = clamp01(horn_fn(v.co, v.normal)) if horn_fn else 0.0
            mk.data[v.index].color = (1.0 - hr, clamp01(f) * (1.0 - hr), 0.0, 1.0)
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
    mat, T = _bake_mat(ob, skin, cell, bump, anat_on=creature)
    me.materials.clear()
    me.materials.append(mat)

    hid = _bake_isolate(ob)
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
    AN = None
    if creature:
        AN = _img("_AN", E)
        _bake_emit(ob, T, AN, 'anat')
    cov = _cov_bake(ob, T, E)
    cov2 = _cov_bake(ob, T, size)
    t1 = time.time()

    p = _arr(P); n = _arr(Nn); m = _arr(M); vc = _arr(V); ao = _arr(AO)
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
    if creature:
        an = _arr(AN)
        rgb[ys, xs] = _alive(rgb[ys, xs].astype(np.float64), pv.astype(np.float64), nv.astype(np.float64),
                             an[ys, xs, :3].astype(np.float64), A_['look'], A_['H']).astype(np.float32)
        # AO'nun cogu artik shader'da (_M.b: ortam isigina); albedoda yalniz hafif derinlik -> "kirli/kuru" gorunmez
        rgb *= (1.0 - ao_strength * 0.4 + ao_strength * 0.4 * a)[..., None]
    else:
        rgb *= (1.0 - ao_strength + ao_strength * a)[..., None]
    # kapsanmayan alan tamamen komsu adalarin rengiyle dolar (siyah arka plan / koyu halka kalmaz)
    rgb = _pp_fill(rgb, cov)
    furm = _pp_fill(m[..., 1:2], cov)[..., 0]
    t2 = time.time()

    big = _upscale(rgb, size)
    fur_big = _upscale(furm[..., None], size)[..., 0]
    darr = _arr(D)
    d = darr[..., 0]
    big *= np.where(cov2, np.clip(d, 0.3, 1.6), 1.0)[..., None]
    # adalar arasi bosluklar: tum mip seviyelerinde ada kenari kendi rengini gorsun (koyu dikis / delik yok)
    big = _pp_fill(big, cov2)
    fur_big = _pp_fill(fur_big[..., None], cov2)[..., 0]
    out_a = np.empty((size, size, 4), np.float32)
    out_a[..., :3] = _lin2srgb(big)
    out_a[..., 3] = np.clip(fur_big, 0, 1)
    # normal haritasi: pay disi duz mavi yerine komsu adanin normali (mip'te dikis boyunca sahte oyuk olmasin)
    nmA = _arr(NM)
    nmA[..., :3] = _pp_fill(nmA[..., :3], cov2)
    nmA[..., 3] = 1.0
    NM.pixels.foreach_set(nmA.ravel())
    del nmA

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
    MK = None
    if creature:
        # _M.png (dogrusal): R = islaklik (burun, dudak, goz cevresi), G = incelik (isik gecirgenligi), B = AO
        an = _arr(AN)
        mm = np.zeros((E, E, 3), np.float32)
        mm[..., 0] = an[..., 0]
        mm[..., 1] = an[..., 1]
        mm[..., 2] = a
        mm = _pp_fill(mm, cov)
        MK = _img(C.name + "_M", E, is_float=False, color_space='Non-Color')
        mo = np.ones((E, E, 4), np.float32)
        mo[..., :3] = np.clip(mm, 0, 1)
        MK.pixels.foreach_set(mo.ravel())
        MK.filepath_raw = tdir + "/" + C.name + "_M.png"
        MK.file_format = 'PNG'
        MK.save()

    # temizle, malzemeyi geri koy
    me.materials.clear()
    for om in old_mats:
        me.materials.append(om)
    bpy.data.materials.remove(mat)
    for im in (P, Nn, M, V, AO, D, A, NM, AN, MK):
        if im is not None:
            bpy.data.images.remove(im)
    for nm in ("Mask", "Anat", "Anat2"):
        if nm in me.color_attributes:
            me.color_attributes.remove(me.color_attributes[nm])
    me.color_attributes.active_color = me.color_attributes["Col"]
    for o in hid:
        o.hide_render = False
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
