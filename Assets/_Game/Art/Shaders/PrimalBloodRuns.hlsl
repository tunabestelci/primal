#ifndef PRIMAL_BLOOD_RUNS_INCLUDED
#define PRIMAL_BLOOD_RUNS_INCLUDED
// (blood) Deri ustunde akan kan: yaradan cikan, ince, islak, yer yer kalinlasip incelen damlama.
// PrimalCreatureCommon.hlsl icinden include edilir (PrimalVNoise, PrimalRunX, PrimalMeander, _PrimalNow orada).
// Yol (cikis noktalari, yon, bas ilerlemesi) PrimalWounds.Marks.cs ve PrimalLiquid.Run ile AYNI kalir; burada yalniz gorunus.
// x: kaplama 0..1 (kenarda yumusak, ince yerde yari saydam), y: kalinlik (w birimi; yumusak profil -> kenarda cizgi/golge yok)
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
    float cov = 0.0, thk = 0.0;
    // (c15) kanama hizi (PrimalWounds.Bleed01): hizli kanayan yarada akinti yarada genis bir islak tabaka, asagi dogru tek bir dere
    float bk = saturate(_SkinState.w);
    [unroll] for (int k = 0; k < 3; k++)
    {
        float a0 = k == 0 ? ra.x : (k == 1 ? ra.z : rb.x), y0 = k == 0 ? ra.y : (k == 1 ? ra.w : rb.y);
        if (y0 > 1e5) continue;
        float h = frac(seed * 0.731 + k * 0.377), Lk = L * (k == 0 ? 1.0 : (0.45 + 0.35 * h) * 0.7), s = dy - y0;     // (c15r2) yan kol gorunur bir catal, sonra ana dereye katilir     // yan kollar kisa: yarada yayilip ana dereye katilir
        if (s < -w * 2.0 || s > Lk + w * 3.0) continue;
        float delay = 0.4 + 0.6 * h + 0.35 * k;
        float head = Lk * PrimalRunX(t, delay, 2.0 + 1.6 * h, h * 6.28), fill = smoothstep(0.0, delay, t);
        float c = a0 + PrimalMeander(s, w, h) + w * 0.5 * sin(s / (w * 2.7) + h * 19.0) * saturate(s / (w * 4.0));      // (c15r2) cetvel gibi duz degil: kucuk kivrimlar
        if (k > 0)
            c = lerp(c, ra.x + PrimalMeander(max(0.0, s + y0 - ra.y), w, h0), smoothstep(0.35, 1.0, s / Lk));      // paralel iplik olmaz: ana dereye akar
        float x = abs(ac - c);
        float kw = k == 0 ? 1.0 : 0.66;
        // baslangic: yaranin ustunden degil, alt dudagindan (merkezin hemen ustu) cikar
        float s0 = max(0.0, -w * 0.8 - y0);
        float q = saturate(s / max(Lk, 1e-5));
        // genislik: yarada kabarik, asagi indikce incelir; yuzey geriliminden boncuk boncuk kalinlasir; akip bosaldikca daralir
        float nA = PrimalVNoise(float3(s / (w * 6.5), h * 31.0, k * 7.3));
        float nB = PrimalVNoise(float3(s / (w * 2.3), h * 17.0 + 3.1, k * 5.7));
        float drain = lerp(1.0, 0.6, saturate((t - delay - 4.0) / 45.0));
        float ww = w * kw * (lerp(0.95, 0.34, sqrt(q)) * (0.68 + 0.42 * nA + 0.22 * nB) + 0.55 * exp(-max(s - s0, 0.0) / (w * 5.0)));
        ww *= lerp(0.3, 1.0, fill) * drain * (0.6 + 0.8 * PrimalVNoise(float3(s / (w * 22.0), h * 5.3 + k, 1.7)));     // (c15r2) yer yer kabarir / incelir (islak dere, esit serit degil)
        ww *= lerp(1.25 + 1.7 * bk, 0.85 + 0.35 * bk, sqrt(q)) * (0.8 + 0.4 * PrimalVNoise(float3(s / (w * 14.0), h * 11.0, 2.3)));     // (c15) yarada birkac kat genis, duzensiz incelir
        float u = x / max(ww, 1e-6);
        float prof = saturate(1.0 - u * u);
        float hs = s - head;
        float along = smoothstep(s0 - w * 0.5, s0 + w * 1.4, s) * (1.0 - smoothstep(-w * 0.25, w * 0.15, hs));
        float tb = prof * prof * lerp(1.0, 0.5, q) * (0.8 + 0.35 * nB) * drain * along;
        // bas: onde yuvarlak, arkasi uzun damla; akinti durunca kucuk bir damla olarak kalir
        float bw = w * kw * (0.9 + 0.5 * bk) * lerp(0.8, 1.1, nB) * max(fill, 0.05) * lerp(0.8, 1.0, saturate((drain - 0.6) / 0.4));
        float eb = length(float2(x, hs < 0.0 ? hs * 0.42 : hs)) / max(bw, 1e-6);
        float bd = saturate(1.0 - eb * eb); bd *= bd;
        bd *= smoothstep(s0 - w * 0.5, s0 + w * 0.6, s) * 1.15;
        float th = max(tb, bd);
        // ince film yari saydam (Beer-Lambert), cevresinde hafif islak leke (kil/deri kan emer)
        float cv = 1.0 - exp(-th * 7.0);           // (c15) islak dere dolgun gorunur (kenari yumusak, ortasi seffaf degil)
        float halo = smoothstep(1.5, 1.0, u) * along * 0.05 * fill;
        cov = max(cov, max(cv, halo));
        thk = max(thk, th);
    }
    return float2(cov, thk * 0.32);
}
#endif
