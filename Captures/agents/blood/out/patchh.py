p='Assets/_Game/Art/Shaders/PrimalCreatureCommon.hlsl'
s=open('Captures/agents/blood/backup/PrimalCreatureCommon.hlsl',encoding='utf-8-sig').read().replace('\r\n','\n')
def cut(a,b,new):
    global s
    i=s.index(a); j=s.index(b,i+1); s=s[:i]+new+s[j:]
def rep(a,b):
    global s
    assert a in s, a[:70]
    s=s.replace(a,b,1)
rep('//   _WoundDir[i]  xyz kesik yonu (dinlenme, birim), w uzama (kesik boyu / yaricap)','//   _WoundDir[i]  xyz desenin yan ekseni (dinlenme, birim), w siddet 0..1 (eksi: deri acilmadi, yalniz ezik); isirikta uzama')
rep('y tur (0 kesik, 1 isirik)','y tur (0 saldiri deseni, 1 les isirigi, 2 goz, 3 kirik morlugu)')
rep('float4 _SkinState;\n','''float4 _WoundNrm[PRIMAL_MAX_WOUNDS];     // xyz deri normali (dinlenme), w desen dilimi (PrimalWoundMarks.Mark)
float4 _WoundFlow[PRIMAL_MAX_WOUNDS];    // xyz yaranin acildigi andaki yercekimi (dinlenme), w acilis ani (sn)
float4 _WoundRunA[PRIMAL_MAX_WOUNDS];    // akinti cikislari: yan0, asagi0, yan1, asagi1 (dinlenme birimi; asagi > 1e5 = yok)
float4 _WoundRunB[PRIMAL_MAX_WOUNDS];    // yan2, asagi2, iz yaricapi, ana akinti boyu
float _PrimalNow;
TEXTURE2D_ARRAY(_WoundMarks); SAMPLER(sampler_WoundMarks);      // R kesik uzakligi, G derinlik, B ezik, A siyrik
#define MARK_RANGE 0.16                  // PrimalWoundMarks.Range
float4 _SkinState;
''')
rep('float PrimalTeeth(float3 D, float4 wdir, float r, float seed);\n','''float PrimalTeeth(float3 D, float4 wdir, float r, float seed);

// Saldiri deseni: yaranin teget duzlemindeki doku. x: kesik uzakligi (-1..1, MARK_RANGE * r biriminde), y derinlik, z ezik, w siyrik
float4 PrimalMark(float3 D, float3 U, float4 N, float r, float lod)
{
    float2 q = float2(dot(D, U), dot(D, cross(N.xyz, U))) / r;
    float pn = dot(D, N.xyz) / r;
    if (max(abs(q.x), abs(q.y)) >= 1.0 || pn < -1.0 || pn > 0.8) return float4(-1, 0, 0, 0);
    float4 k = SAMPLE_TEXTURE2D_ARRAY_LOD(_WoundMarks, sampler_WoundMarks, q * 0.5 + 0.5, N.w, lod);
    float f = smoothstep(-1.0, -0.65, pn);          // uzvun arka yuzune tasmasin
    return float4(lerp(-1.0, k.x * 2.0 - 1.0, f), k.y, k.z * f, k.w * f);
}
// Siddet: hafif vurusta yalniz en derin elemanlar deriyi acar
float PrimalMarkOpen(float depth, float sev) { return smoothstep(-0.08, 0.06, depth - (1.0 - max(sev, 0.0) * 1.15)) * step(0.001, sev); }

// Deri ustunde akan kan. Sabitler ve yol PrimalWounds.Marks.cs (RunHash, RunDelay, RunTau, RunLen, RunMeander) ile AYNI.
float PrimalRunX(float t, float delay, float tau, float ph)
{
    float x = max(0.0, t - delay) / tau;
    x += 0.12 * (sin(x * 7.0 + ph) - sin(ph));
    return 1.0 - exp(-1.15 * max(0.0, x));
}
float PrimalMeander(float s, float w, float h) { return w * 1.5 * sin(s / (w * 9.0) + h * 6.28) * saturate(s / (w * 8.0)); }

// x: kaplama 0..1, y: kalinlik (w birimi)
float2 PrimalRuns(float3 D, float3 N, float4 fl, float4 ra, float4 rb, float seed)
{
    float w = rb.z, L = rb.w;
    if (w <= 0.0 || L <= 0.0) return 0;
    float3 dn = fl.xyz;
    float dy = dot(D, dn);
    float3 nh = normalize(N - dn * dot(N, dn)), ax = cross(dn, nh);
    float ac = dot(D, ax), pc = dot(D, nh);
    float lim = max(L * 0.12, w * 8.0) + max(dy, 0.0) * 0.9;
    if (abs(pc) > lim) return 0;                    // govdenin icinden gecip karsi yana cikmasin
    float t = _PrimalNow - fl.w;
    float h0 = frac(seed * 0.731);
    float2 res = 0;
    [unroll] for (int k = 0; k < 3; k++)
    {
        float a0 = k == 0 ? ra.x : (k == 1 ? ra.z : rb.x), y0 = k == 0 ? ra.y : (k == 1 ? ra.w : rb.y);
        if (y0 > 1e5) continue;
        float h = frac(seed * 0.731 + k * 0.377), Lk = L * (k == 0 ? 1.0 : 0.5 + 0.35 * h), s = dy - y0;
        if (s < -w * 2.0 || s > Lk + w * 3.0) continue;
        float delay = 0.4 + 0.6 * h + 0.35 * k;
        float head = Lk * PrimalRunX(t, delay, 2.0 + 1.6 * h, h * 6.28), fill = smoothstep(0.0, delay, t);
        float c = a0 + PrimalMeander(s, w, h);
        if (k > 0 && abs(a0 - ra.x) < 0.3 * L)
            c = lerp(c, ra.x + PrimalMeander(max(0.0, s + y0 - ra.y), w, h0), smoothstep(0.3, 0.8, s / Lk));
        float x = abs(ac - c);
        float kw = k == 0 ? 1.0 : 0.72;               // yan akintilar ince (PrimalWounds.BuildRuns ile ayni)
        float ww = w * kw * (0.60 + 0.20 * sin(s / (w * 5.0) + h * 20.0) + 0.45 * exp(-max(s, 0.0) / (w * 7.0))) * lerp(0.4, 1.0, fill);
        float body = smoothstep(ww * 1.25, ww * 0.7, x) * smoothstep(-w, 0.0, s) * step(s, head);
        float e = length(float2(x, s < head ? (s - head) * 0.5 : s - head)) / (w * kw * 1.3 * max(fill, 0.05));        // basta yuvarlak boncuk
        float bead = smoothstep(1.1, 0.75, e);
        res = max(res, float2(max(body, bead), max(body * saturate(1.0 - x * x / (ww * ww)) * 0.5, sqrt(saturate(1.0 - e * e)) * 0.8)));
    }
    return res;
}
''')
# kose itmesi: goz
cut('            // goz cukuru: goz kosesi dahil iceri coker','        }\n        else if (wd.y > 0.5)','''            // bos goz cukuru: goz kuresi (agirligi 0 olan sert ada) hic cizilmez, deri dik kenarla iceri coker
            float d = length(D) / r;
            if (wk <= 0.0001 && d < 0.56) return float3(asfloat(0x7fc00000), asfloat(0x7fc00000), asfloat(0x7fc00000));
            off -= nWS * wd.z * (1.0 - smoothstep(0.3, 0.74, d)) * hk;
''')
cut('            float3 dir = _WoundDir[i].xyz;\n            float al = dot(D, dir);\n            float len = r * max(_WoundDir[i].w, 1.0);\n            float pr','        }\n    }\n    // curume: once','''            // saldiri deseni: derin yerler coker, ezik siser, enfeksiyonda cevre siser
            float4 mk = PrimalMark(D, _WoundDir[i].xyz, _WoundNrm[i], r, 3.0);
            float open = PrimalMarkOpen(mk.y, _WoundDir[i].w) * smoothstep(-0.25, 0.4, mk.x);
            off -= nWS * wd.z * open * mk.y * saturate(1.0 - wd.x * 2.0) * hk;
            off += nWS * wd.z * 0.5 * mk.z * saturate(1.0 - wd.x * 1.6) * abs(_WoundDir[i].w) * hk;
            float sw = saturate(1.0 - length(D) / (r * 1.3));
            off += nWS * wd.z * 1.3 * inf * sw * sw * saturate(1.0 - wd.x * 1.2) * hk;
''')
# golgeleme
s=s.replace('inout half gloss, half hard)','inout half gloss, half hard, inout float hgt)')
s=s.replace('''    half g = 0;
    PrimalWoundShadeG(rp, albedo, wet, furCut, matt, g, 0);''','''    half g = 0; float hg = 0;
    PrimalWoundShadeG(rp, albedo, wet, furCut, matt, g, 0, hg);''')
rep('''    half bleed = (half)_SkinState.w;
    [loop]''','''    half bleed = (half)_SkinState.w;
    float mpr = max(_SkinState.y, 1e-5);
    float pxR = length(fwidth(rp));             // piksel basina dinlenme birimi (mip ve kenar yumusakligi)
    [loop]''')
rep('''        float L = r * (2.5 + 4.5 * bleed);
        if (dot(D, D) > max(r * r * 16.0, L * L * 1.2)) continue;''','''        float L = r * 3.0, reach = _WoundRunB[i].w * 1.35 + r * 1.6;
        if (dot(D, D) > max(r * r * 9.0, reach * reach)) continue;''')
cut('            // ---- goz cukuru: bos koyu','            continue;\n        }\n        if (hard > 0.5h) continue;','''            // ---- goz cukuru: bos, karanlik, cokuk; kenarda dar ve duzensiz yirtik goz kapagi; tazeyken kan gozyasi
            float d = length(D) / r;
            float n2 = PrimalVNoise(D / (r * 0.13) + wd.w * 5.0), e0 = 0.64 + (nz - 0.5) * 0.12 + (n2 - 0.5) * 0.07;
            half pit = (half)smoothstep(e0 + 0.03, e0 - 0.05, d), deep = (half)smoothstep(e0 - 0.02, e0 - 0.34, d);
            float band = 0.05 + 0.15 * nz * n2 + 0.05 * nz;
            half lid = (half)(smoothstep(e0 + band, e0 + band * 0.45, d) * (1.0 - pit));
            half soft = (half)(smoothstep(e0 + 0.34, e0 + 0.05, d + (nz - 0.5) * 0.2) * (1.0 - pit));
            half h1 = (half)smoothstep(0.1, 0.3, heal), h2 = (half)smoothstep(0.45, 0.8, heal);
            albedo = lerp(albedo, albedo * lerp(half3(0.55, 0.36, 0.36), half3(0.85, 0.78, 0.76), h2), soft * 0.7h);
            albedo = lerp(albedo, lerp(lerp(half3(0.26, 0.012, 0.010), half3(0.07, 0.018, 0.012), h1), albedo * 0.45h + half3(0.36, 0.26, 0.23), h2), lid);
            albedo = lerp(albedo, lerp(lerp(half3(0.085, 0.004, 0.004), half3(0.03, 0.012, 0.009), h1), half3(0.006, 0.0015, 0.0015), deep), pit);
            gloss = lerp(gloss, 0.0h, pit);
            wet = max(wet * (1.0h - pit), (lid * 0.8h + pit * (1.0h - deep) * 0.6h) * (1.0h - h1));
            furCut = max(furCut, (half)smoothstep(0.98, 0.84, d));
            hgt += mpr * r * (0.10 * lid - 0.30 * pit);
            float2 tr = PrimalRuns(D, _WoundNrm[i].xyz, _WoundFlow[i], _WoundRunA[i], _WoundRunB[i], wd.w);
            half st = (half)tr.x * (1.0h - (half)smoothstep(0.08, 0.35, heal)) * (1.0h - pit);
            albedo = lerp(albedo, lerp(half3(0.25, 0.005, 0.006), half3(0.085, 0.014, 0.010), (half)smoothstep(0.0, 0.08, heal)), st);
            wet = max(wet, st * (1.0h - h1)); hgt += tr.y * _WoundRunB[i].z * mpr * 0.7 * st;
            matt = max(matt, st);
''')
cut('            // ---- kesik: taze kan -> koyu kabuk','        }\n    }\n}\n\n// Curume rengi','''            // ---- saldiri deseni (PrimalWoundMarks): dis, pence, boynuz, topuz, toynak, mizrak, bicak
            //      taze kanli acik deri -> koyu kabuk -> acik renkli yara izi; ezik mordan sariya doner; siyrik solar
            float4 sv4 = _WoundDir[i]; float sev = sv4.w, asev = abs(sev);
            float lod = max(0.0, log2(max(pxR / r * 128.0, 1e-4)));
            float4 k = PrimalMark(D, sv4.xyz, _WoundNrm[i], r, lod);
            float open = PrimalMarkOpen(k.y, sev);
            float ee = max(0.05, pxR / (r * MARK_RANGE));
            float sd = k.x - 0.10 * smoothstep(0.35, 1.0, heal);            // iyilestikce hafif daralir, bicim kalir
            half core = (half)(smoothstep(-ee, ee, sd) * open);
            half groove = (half)(smoothstep(0.02, 0.26, sd) * open);
            half lip = (half)(smoothstep(-0.30, -0.02, sd) * open) * (1.0h - core);
            half smear = (half)(smoothstep(-1.0, -0.1, k.x + (nz - 0.5) * 0.5) * open);
            half h1 = (half)smoothstep(0.1, 0.28, heal), h2 = (half)smoothstep(0.45, 0.8, heal), young = 1.0h - (half)smoothstep(0.06, 0.4, heal);
            // ezik: kirmizimsi -> mor -> sari-yesil -> yok
            half br = (half)(k.z * lerp(0.45, 1.0, asev) * (0.85 + 0.3 * nz)) * (1.0h - (half)smoothstep(0.55, 0.85, heal));
            half3 bc = lerp(albedo * half3(0.52, 0.24, 0.27) + half3(0.018, 0.0, 0.003), albedo * half3(0.36, 0.25, 0.42) + half3(0.006, 0.0, 0.010), (half)smoothstep(0.01, 0.12, heal));
            bc = lerp(bc, albedo * half3(0.80, 0.76, 0.42), (half)smoothstep(0.28, 0.55, heal));
            albedo = lerp(albedo, bc, saturate(br) * 0.9h);
            // siyrik: yuzeysel surtme cizgileri
            half sc = (half)(k.w * saturate(asev * 1.6)) * (1.0h - (half)smoothstep(0.3, 0.62, heal));
            albedo = lerp(albedo, lerp(half3(0.30, 0.030, 0.022), half3(0.10, 0.030, 0.018), h1), sc * 0.75h);
            albedo = lerp(albedo, lerp(half3(0.16, 0.004, 0.005), half3(0.07, 0.014, 0.010), h1), smear * young * 0.62h);
            float2 rn = PrimalRuns(D, _WoundNrm[i].xyz, _WoundFlow[i], _WoundRunA[i], _WoundRunB[i], wd.w);
            half dryK = (half)smoothstep(0.02, 0.15, heal);
            half st = (half)rn.x * (1.0h - (half)smoothstep(0.3, 0.55, heal));
            albedo = lerp(albedo, lerp(half3(0.25, 0.004, 0.005), half3(0.085, 0.014, 0.010), dryK), st * 0.96h);
            // enfeksiyon (iyilesmemis acik yara): kizarik sislik, sari-yesil irin kenari, koyu damarlar
            half ik = inf * (half)(1.0 - smoothstep(0.6, 0.85, heal)) * (half)step(0.0, sev);
            if (ik > 0.01h)
            {
                float rd = length(D) / r;
                half red = (half)smoothstep(1.15, 0.2, rd);
                half pus = (half)(smoothstep(-0.5, -0.2, k.x) * smoothstep(0.08, -0.06, k.x) * open) * (half)(0.6 + 0.4 * nz);
                float vn = PrimalVNoise(rp / (r * 0.45) + wd.w * 3.0), vn2 = PrimalVNoise(rp / (r * 0.2) + wd.w * 5.0);
                half vein = (half)(smoothstep(0.07, 0.0, abs(vn - 0.5)) * 0.8 + smoothstep(0.05, 0.0, abs(vn2 - 0.5)) * 0.4) * (half)smoothstep(1.9, 0.6, rd) * (1.0h - red * 0.5h);
                albedo = lerp(albedo, albedo * half3(0.62, 0.30, 0.34) + half3(0.07, 0.0, 0.012), red * ik * 0.75h);
                albedo = lerp(albedo, albedo * half3(0.45, 0.3, 0.45), saturate(vein) * ik * 0.45h);
                albedo = lerp(albedo, half3(0.5, 0.46, 0.22), pus * ik * 0.85h);
                wet = max(wet, pus * ik * 0.25h);
                matt = max(matt, red * ik * 0.6h);
            }
            half3 fresh = lerp(half3(0.34, 0.016, 0.013), half3(0.035, 0.001, 0.0015), groove * (half)k.y);       // kenarda canli et, dipte karanlik delik
            half3 scab = lerp(half3(0.10, 0.026, 0.014), half3(0.035, 0.010, 0.007), (half)nz);
            half sl = dot(albedo, half3(0.35, 0.5, 0.15));
            half3 scar = lerp(albedo, sl * half3(1.5, 0.84, 0.55), 0.25h) * (half)(1.35 + 0.35 * nz) + half3(0.050, 0.024, 0.016);      // derinin kendi renginden acik, sicak iz
            half3 wc = lerp(lerp(fresh, scab, h1), scar, h2);
            albedo = lerp(albedo, albedo * 0.5h + lerp(half3(0.13, 0.006, 0.006), half3(0.05, 0.02, 0.015), h2), lip * lerp(0.75h, 0.5h, h2));       // izde de koyu kenar kalir: desen okunur
            albedo = lerp(albedo, wc, core * lerp(1.0h, 0.82h, h2));
            wet = max(wet, max(core, smear * 0.5h) * (half)(1.0 - smoothstep(0.1, 0.35, heal)));
            wet = max(wet, st * (1.0h - dryK));
            furCut = max(furCut, (half)(smoothstep(-0.22, 0.02, k.x) * open));
            matt = max(matt, max(max(smear * young, br * 0.35h), max(st, sc * 0.6h)));
            hgt += mpr * r * 0.7 * smoothstep(2.0, 8.0, r * 0.05 / max(pxR, 1e-6)) * (lip * 0.022 * (1.0 - h2) - groove * k.y * 0.07 * (1.0 - h1) + core * (0.016 * h1 + 0.004 * h2) - k.z * 0.012 * asev * young);
            hgt += rn.y * _WoundRunB[i].z * mpr * 0.8 * st * (1.0 - dryK * 0.7);
''')
open(p,'w',encoding='utf-8').write(s)
