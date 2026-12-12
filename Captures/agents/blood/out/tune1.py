def ed(p,reps):
    raw=open(p,'rb').read(); crlf=b'\r\n' in raw; s=raw.decode('utf-8-sig').replace('\r\n','\n')
    for a,b in reps:
        assert a in s,(p,a[:70]); s=s.replace(a,b,1)
    open(p,'w',encoding='utf-8',newline='\r\n' if crlf else '\n').write(s)
S='Assets/_Game/Art/Shaders/'; G='Assets/_Game/Scripts/Runtime/Gameplay/'
ed(S+'PrimalCreature.shader',[
 ('                float hgt = 0;      // yara','                half bloodK = 0;    // taze kan / acik yara: isiklamasi ayri (asagida)\n                float hgt = 0;      // yara'),
 ('skin.x = max(skin.x, wet);','bloodK = saturate(wet) * (1.0h - saturate(_Decay.x * 3.0));'),
 ('* (1.4 / max(1.4, gl2)))','* (0.8 / max(0.8, gl2)) * 0.8)'),
 ('                col = MixFog(col, input.fogFactor);\n                return half4(col, 1.0);','''                if (bloodK > 0.003h)
                {
                    // PrimalBlood ile ayni isik: ortamin mavisi/yesili kana karismaz, parlama sicak ve yumusak
                    Light bl = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                    float3 bv = normalize(GetWorldSpaceViewDir(input.positionWS));
                    half3 lit = SampleSH(n) * 0.9h + bl.color * (half)saturate(dot(n, bl.direction) * 0.65 + 0.35) * lerp(0.25h, 1.0h, (half)bl.shadowAttenuation);
                    half3 bc = albedo * lerp(min(dot(lit, half3(0.3, 0.55, 0.15)), 1.25h).xxx, lit, 0.12h);
                    half bnh = (half)saturate(dot(n, normalize(bl.direction + bv)));
                    half thick = (half)smoothstep(0.01, 0.12, albedo.r);          // karanlik delik dibi parlamaz
                    bc += bl.color * (pow(bnh, 26.0h) * 0.10h + pow(bnh, 150.0h) * 0.5h) * (half)bl.shadowAttenuation * half3(1.0, 0.92, 0.88) * thick;
                    bc += dot(SampleSH(reflect(-bv, n)), half3(0.3, 0.55, 0.15)) * (0.02h + 0.14h * (half)pow(1.0 - saturate(dot(n, bv)), 4.0)) * half3(1.0, 0.8, 0.78) * thick;
                    col = lerp(col, bc, bloodK);
                }
                col = MixFog(col, input.fogFactor);
                return half4(col, 1.0);'''),
])
# creature common: patchh ustune
p='Captures/agents/blood/out/patchh.py'
ed(p,[
 ('float ww = w * (0.58 + 0.22 * sin(s / (w * 5.0) + h * 20.0)) * lerp(0.4, 1.0, fill);','float kw = k == 0 ? 1.0 : 0.72;               // yan akintilar ince (PrimalWounds.BuildRuns ile ayni)\n        float ww = w * kw * (0.60 + 0.20 * sin(s / (w * 5.0) + h * 20.0) + 0.45 * exp(-max(s, 0.0) / (w * 7.0))) * lerp(0.4, 1.0, fill);'),
 ('/ (w * 1.3 * max(fill, 0.05));        //','/ (w * kw * 1.3 * max(fill, 0.05));        //'),
 ('half3 scar = albedo * 0.30h + half3(0.46, 0.33, 0.29);','half3 scar = albedo * lerp(0.55h, 0.8h, (half)nz) + half3(0.23, 0.145, 0.115) * (half)(0.75 + 0.5 * nz);      // soluk, sicak, duzensiz iz dokusu'),
 ('half3(0.05, 0.02, 0.015), h2), lip * 0.75h);','half3(0.05, 0.02, 0.015), h2), lip * lerp(0.75h, 0.5h, h2));'),
 ('albedo = lerp(albedo, wc, core);','albedo = lerp(albedo, wc, core * lerp(1.0h, 0.82h, h2));'),
 ('hgt += mpr * r * (lip * 0.022','hgt += mpr * r * 0.7 * (lip * 0.022'),
 ("a='                // yara / isirik / yara izi + curume'","raise SystemExit\na='x'") if False else ('half3 fresh = lerp(half3(0.30, 0.014, 0.012)','half3 fresh = lerp(half3(0.34, 0.016, 0.013)'),
])
s=open(p,encoding='utf-8').read(); i=s.index("p='Assets/_Game/Art/Shaders/PrimalCreature.shader'"); open(p,'w',encoding='utf-8').write(s[:i])
ed(G+'PrimalWoundMarks.cs',[
 ('public bool Blunt; public float MinSkin;','public bool Blunt; public float MinSkin, MaxW;'),
 ('var used = new bool[d.E.Count];','var used = new bool[d.E.Count]; foreach (var e in d.E) if (e.S != Sh.Dent && e.S != Sh.Scrape) d.MaxW = Mathf.Max(d.MaxW, e.W);'),
])
ed(G+'PrimalWounds.Marks.cs',[
 ('* Mathf.Lerp(0.7f, 1.25f, Mathf.InverseLerp(0.45f, 1.9f, big)) / m,','* Mathf.Lerp(0.6f, 2.1f, Mathf.InverseLerp(0.45f, 1.9f, big)) / m,'),
 ('            // yatay dis yon:','            if (def.MaxW > 0f) W = Mathf.Min(W, def.MaxW / def.Half * w.Radius * 0.95f);          // kucuk dis deliginden kalin akinti cikmaz\n            // yatay dis yon:'),
 ('run.W = W * m;','run.W = W * m * (k == 0 ? 1f : 0.72f);'),
])
ed(G+'PrimalLiquid.cs',[
 ('float w = r.W * (0.50f + 0.18f * Mathf.PerlinNoise(s / (r.W * 7f), r.Seed));','float w = r.W * (0.50f + 0.22f * Mathf.PerlinNoise(s / (r.W * 7f), r.Seed) + 0.42f * Mathf.Exp(-Mathf.Max(0f, s) / (r.W * 7f)));'),
 ('Random.Range(0.05f, 0.11f), 1, null, 0.12f, Random.Range(0.13f, 0.22f), Random.value * 0.03f);','Random.Range(0.025f, 0.06f), 1, null, 0.12f, Random.Range(0.06f, 0.11f), Random.value * 0.03f);'),
])
sh=[
 ('g += (float2(vn(p * 9.0 + seed), vn(p * 9.0 + seed + 31.0)) - 0.5) * 0.05;','g += (float2(vn(p * 7.0 + seed), vn(p * 7.0 + seed + 31.0)) - 0.5) * 0.30 * lerp(1.0, 0.4, dry);      // hafif dalgali film: yansima leke leke kayar'),
 ('thin = (half)saturate(rim * 1.15 - 0.15) * 0.8h;\n                    base = lerp(_Color.rgb, _Thin.rgb, thin);','thin = (half)saturate(rim * 1.15 - 0.15) * 0.8h;\n                    base = lerp(_Color.rgb * lerp(1.0h, 0.58h, (half)smoothstep(0.0, 0.11, -d)), _Thin.rgb, thin);        // ortada kalin, koyu'),
]
if '_Mode > 0.5' in open(S+'PrimalBlood.shader',encoding='utf-8-sig').read():
    ed(S+'PrimalBlood.shader',sh+[
     ('pow(nh, 26.0h) * 0.14h + pow(nh, 190.0h) * 0.8h','pow(nh, 9.0h) * 0.05h + pow(nh, 30.0h) * 0.15h + pow(nh, 190.0h) * 0.8h'),
     ('(0.02h + 0.2h * fr)','(0.035h + 0.3h * fr)')])
ed('Assets/_Game/Scripts/Editor/PrimalBloodShots.cs',[('-g.transform.right + g.transform.forward * 0.35f + Vector3.up * 0.12f, d);','(Vector3.Dot(wn, g.transform.right) > 0f ? g.transform.right : -g.transform.right) + g.transform.forward * 0.35f + Vector3.up * 0.12f, d);')])
