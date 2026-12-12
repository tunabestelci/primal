// Kan (round 15): tek parca akiskan gibi gorunen parlak koyu kirmizi sivi.
// _Mode 0: PrimalLiquid mesh'i (fiskirma, damla, iplik, deri ustu akinti). vertex rengi r = incelik (ince yer biraz acik)
// _Mode 1: yer golu. _PoolTex (r: kalinlik mm, g: kalinlik*yas mm*dk) yukseklik alani + damla lekeleri (_Blob) yumusak birlesir.
//          Kalinlik rengi (Beer-Lambert: ince kenar acik kirmizi, kalin orta neredeyse siyah), yuvarlak kalin kenar (menisk),
//          gercek ortam yansimasi; yas ilerledikce pihtilasir: koyulasir, kahverengilesir, kenardan baslayarak matlasir.
// _Mode 2: damla billboard (yalniz su serpintisi; ParticleSystem).
Shader "Primal/Blood"
{
    Properties
    {
        _Color ("Kalin kan", Color) = (0.50, 0.012, 0.016, 1)
        _Thin ("Ince kan", Color) = (0.62,0.022,0.020, 1)
        _Dry ("Kuru kan", Color) = (0.26, 0.028, 0.022, 1)
        _Gloss ("Parlaklik", Range(0, 1)) = 0.85
        _Mode ("Mode (0 mesh, 1 pool, 2 droplet)", Float) = 0
        [Enum(Off,0,On,1)] _ZWrite ("ZWrite", Float) = 1
        _OffsetF ("Offset Factor", Float) = 0
        _OffsetU ("Offset Units", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent-20" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite [_ZWrite]
            Cull Off
            Offset [_OffsetF], [_OffsetU]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
            half4 _Color; half4 _Thin; half4 _Dry; half _Gloss; half _Mode; half _ZWrite; half _OffsetF; half _OffsetU;
            CBUFFER_END
            #define MAX_BLOB 32
            #define PGN 64.0
            TEXTURE2D(_PoolTex); SAMPLER(sampler_PoolTex);
            float4 _PoolRect;           // x0, z0 (dunya), 1/kenar, hucre (m)
            float4 _PoolInfo;           // solma, doku saati (sn), leke sayisi, gol yasi
            float4 _Blob[MAX_BLOB];     // xy yerel (m), z yaricap, w tohum
            float4 _BlobD[MAX_BLOB];    // xy yon, z uzama, w carpma ani (sn)
            float4 _Rip[4];             // xy yerel, z carpma ani, w siddet (halka dalga)
            float _PrimalNow;

            struct A { float4 pos : POSITION; float3 n : NORMAL; half4 col : COLOR; float2 uv : TEXCOORD0; };
            struct V { float4 cs : SV_POSITION; float3 ws : TEXCOORD0; float3 n : TEXCOORD1; half4 col : COLOR; float2 uv : TEXCOORD2; half fog : TEXCOORD3; };

            V vert(A i)
            {
                V o;
                o.ws = TransformObjectToWorld(i.pos.xyz);
                o.cs = TransformWorldToHClip(o.ws);
                o.n = TransformObjectToWorldNormal(i.n);
                o.col = i.col; o.uv = i.uv;
                o.fog = ComputeFogFactor(o.cs.z);
                return o;
            }

            float h21(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float vn(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(h21(i), h21(i + float2(1, 0)), f.x), lerp(h21(i + float2(0, 1)), h21(i + 1.0), f.x), f.y);
            }
            float smin(float a, float b, float k) { float h = max(k - abs(a - b), 0.0) / k; return min(a, b) - h * h * k * 0.25; }

            // kubik B-spline (4 dogrusal okuma): hucre karesi gorunmesin
            float2 PoolS(float2 uv)
            {
                float2 iTc = uv * PGN, tc = floor(iTc - 0.5) + 0.5, f = iTc - tc, f2 = f * f, f3 = f2 * f;
                float2 w0 = (1.0 - 3.0 * f + 3.0 * f2 - f3) / 6.0, w1 = (4.0 - 6.0 * f2 + 3.0 * f3) / 6.0;
                float2 w2 = (1.0 + 3.0 * f + 3.0 * f2 - 3.0 * f3) / 6.0, w3 = f3 / 6.0;
                float2 s0 = w0 + w1, s1 = w2 + w3;
                float2 t0 = (tc - 1.0 + w1 / s0) / PGN, t1 = (tc + 1.0 + w3 / s1) / PGN;
                return SAMPLE_TEXTURE2D_LOD(_PoolTex, sampler_PoolTex, t0, 0).rg * (s0.x * s0.y)
                     + SAMPLE_TEXTURE2D_LOD(_PoolTex, sampler_PoolTex, float2(t1.x, t0.y), 0).rg * (s1.x * s0.y)
                     + SAMPLE_TEXTURE2D_LOD(_PoolTex, sampler_PoolTex, float2(t0.x, t1.y), 0).rg * (s0.x * s1.y)
                     + SAMPLE_TEXTURE2D_LOD(_PoolTex, sampler_PoolTex, t1, 0).rg * (s1.x * s1.y);
            }

            half4 frag(V i) : SV_Target
            {
                half a = 1.0h;
                half dry = 0.0h, thin = saturate(i.col.r), gloss = _Gloss;
                float3 n = normalize(i.n);
                float3 v = normalize(GetWorldSpaceViewDir(i.ws));
                half3 base;
                half3 rimAdd = 0; half rimK = 1.0h; half3 soakC = 0; half soakK = 0.0h;
                if (_Mode > 1.5)
                {
                    // su damlasi: dairesel kesim + sahte kure normali
                    float2 p = i.uv * 2.0 - 1.0;
                    float r2 = dot(p, p);
                    clip(1.0 - r2);
                    n = normalize(p.x * UNITY_MATRIX_V[0].xyz + p.y * UNITY_MATRIX_V[1].xyz + sqrt(saturate(1.0 - r2)) * v);
                    a = i.col.a * (half)saturate((1.0 - r2) * 6.0);
                    base = _Color.rgb * i.col.rgb;
                }
                else if (_Mode > 0.5)
                {
                    float now = _PrimalNow;
                    float2 wp = i.ws.xz, lp = wp - _PoolRect.xy;
                    float S = 1.0 / _PoolRect.z, dx = _PoolRect.w;
                    float px = max(length(fwidth(wp)) * 0.7, 2e-4);
                    // ---- damla lekeleri
                    float dB = 1e3; float2 gB = float2(1, 0); float ageB = 0.0;
                    int nb = (int)_PoolInfo.z;
                    [loop] for (int k = 0; k < MAX_BLOB; k++)
                    {
                        if (k >= nb) break;
                        float4 b = _Blob[k], bd = _BlobD[k];
                        float2 q = lp - b.xy; float rr = b.z * 3.2;
                        if (dot(q, q) > rr * rr) continue;
                        float t = now - bd.w, grow = 0.5 + 0.5 * smoothstep(0.0, 0.09, t);
                        float2 qe = float2(dot(q, bd.xy) / bd.z, dot(q, float2(-bd.y, bd.x)));
                        float2 nq = qe / max(b.z, 1e-4) * 1.4 + b.w;
                        float e = length(qe) - b.z * grow * (0.9 + 0.32 * (vn(nq) - 0.5) + 0.12 * (vn(nq * 2.7 + 13.0) - 0.5));
                        if (e < dB) { gB = q; ageB = t; }
                        dB = smin(dB, e, 0.003);
                    }
                    // ---- yukseklik alani. Kenar loblu (c15): duz zeminde bile kusursuz daire olmasin -> genis + ince alan bukulmesi
                    float wf = 9.0 * min(1.0, 0.05 / dx), lob = min(1.0, dx / 0.05);
                    float2 wrp = (float2(vn(wp * wf), vn(wp * wf + 17.3)) - 0.5) * min(dx * 0.8, 0.04)
                               + (float2(vn(wp * 3.1 + 5.7), vn(wp * 3.1 + 41.3)) - 0.5) * (0.06 + 0.06 * lob)
                               + (float2(vn(wp * 10.0 + 2.2), vn(wp * 10.0 + 8.8)) - 0.5) * 0.026
                               + (float2(vn(wp * 41.0 + 3.1), vn(wp * 41.0 + 9.7)) - 0.5) * 0.0045;
                    float2 uv = (lp + wrp) * _PoolRect.z;
                    float2 c = PoolS(uv);
                    float hm = c.x;
                    if (hm < 0.004 && dB > 0.02) discard;
                    float e1 = 0.6 / PGN;
                    float2 gh = float2(PoolS(uv + float2(e1, 0)).x - PoolS(uv - float2(e1, 0)).x, PoolS(uv + float2(0, e1)).x - PoolS(uv - float2(0, e1)).x) / (2.0 * e1 * S);    // mm / m
                    float gl = length(gh);
                    float dH = (0.11 - hm) / max(gl, 6.0) - 0.0015 * (vn(wp * 70.0) - 0.5);       // m, ici eksi
                    float d = smin(dH, dB, 0.005);
                    float ageMin = hm > 0.02 ? c.y / hm + (now - _PoolInfo.y) / 60.0 : ageB / 60.0;
                    ageMin = dH < dB ? ageMin : lerp(ageB / 60.0, ageMin, saturate(hm / 0.3));
                    if (d > -px * 0.5)
                    {
                        // ---- golun disi: kum / toprak kani emer -> hemen disinda koyu islak kenar (cimende yok: zemin rengi ekrandan)
                        float soakW = 0.009 + 0.022 * saturate(ageMin / 2.0);
                        half3 g = SampleSceneColor(i.cs.xy / _ScaledScreenParams.xy);
                        half green = (half)saturate((g.g - max(g.r, g.b)) / max((float)g.g, 1e-3) * 6.0);
                        half sk = (half)((1.0 - smoothstep(0.0, soakW, max(d, 0.0))) * (1.0 - green) * 0.6 * _PoolInfo.x);
                        sk *= (half)(0.75 + 0.5 * vn(wp * 60.0));
                        if (d > px * 0.5) { if (sk < 0.01h) discard; return half4(g * half3(0.46, 0.33, 0.29), sk); }
                    }
                    a = (half)saturate(0.5 - d / px);
                    clip(a - 0.01h);
                    // kalinlik: kenarda ~4 mm icinde menisk yukselir, ic duz ve koyu (genis acik/turuncu hale bandi yok);
                    // gol icindeki eski damla lekeleri ayrica koyulasmaz (benekli gorunmesin)
                    float dIn = d - 0.05 * saturate((hm - 0.25) / 0.2);          // derin ic: kenar etkileri (dudak, koyu kenar) yalniz gercek kenarda; kalin tumsek cevresinde halka olmasin
                    float plate = 0.8 * sqrt(saturate(-dIn / 0.004));
                    float hb = dB < 0.0 ? 0.4 * saturate(-dB / 0.004) : 0.0;
                    float hh = max(max(hm, plate), hb * (1.0 - saturate(hm / 0.05)));     // mm
                    float2 outw = dH < dB ? -gh / max(gl, 1e-3) : gB / max(length(gB), 1e-5);
                    // ---- pihtilasma: koyulasir; ince kenar once kurur, matlasir
                    float clot = saturate(ageMin / 7.0);
                    float edgeDry = saturate((ageMin - 1.2) / 7.0) * saturate(1.0 - hh / 1.3);
                    dry = (half)saturate(edgeDry * 1.3 + clot * 0.25);
                    // ---- renk (c15): opak koyu kirmizi; ince yer kirmizi-kahve. Zemin rengi icinden gorunmez (turuncu olmaz)
                    half3 deep = lerp(half3(0.120, 0.0078, 0.0048), half3(0.058, 0.0078, 0.0050), (half)clot);
                    half3 thinC = lerp(half3(0.19, 0.016, 0.010), half3(0.10, 0.020, 0.013), (half)clot);
                    half tk = (half)exp(-hh / 0.35);
                    base = lerp(deep, thinC, tk);
                    base = lerp(base, half3(0.075, 0.026, 0.018), (half)(edgeDry * 0.8));
                    // ---- yuzey normali: kalin sivi yatay (zemini ortmez); kenarda yuvarlak dudak; damla halkalari
                    n = normalize(lerp(n, float3(0, 1, 0), saturate(hh / 0.8)));
                    float wm = 0.0035 + px * 0.35, tr = saturate(-dIn / wm), lip = (1.0 - tr) * (1.0 - tr);
                    float2 g2 = outw * (lip * lerp(0.35, 0.2, dry)) - gh * 0.0025;
                    rimK = (half)(tr * tr);                                   // dudakta yansima/parlama kisik: acik kenar cizgisi olmasin
                    [unroll] for (int r = 0; r < 4; r++)
                    {
                        float age = now - _Rip[r].z;
                        float2 q = lp - _Rip[r].xy; float l = max(length(q), 1e-4);
                        float fr0 = age * 0.3;
                        float w = sin((l - fr0) * 170.0) * exp(-abs(l - fr0) * 40.0) * exp(-max(age, 0.0) * 4.0) * saturate(age * 18.0) * step(age, 1.2);
                        g2 += q / l * (w * _Rip[r].w * 0.45 * (1.0 - dry));
                    }
                    g2 += (float2(vn(wp * 23.0), vn(wp * 23.0 + 31.0)) - 0.5) * lerp(0.025, 0.35, (float)dry);     // taze: ayna; pihti: buruşuk
                    n = normalize(n + float3(g2.x, 0, g2.y));
                    float rz = (-dIn - 0.0022) / 0.0018; rimAdd = base * (half)(-0.3 * exp(-rz * rz));      // kalin kenar biraz koyu
                    gloss = (half)lerp(0.97, 0.55, saturate(dry));
                    a *= (half)_PoolInfo.x;
                    // (c15r2) kenar yapistirma etiket gibi keskin degil: son ~1.5 cm'de kan zemine (cimen/toprak) siner, zemin dokusu koyu kirmizi gorunur
                    float cvr = saturate((-dIn - 0.0015) / (0.012 + 0.01 * vn(wp * 9.0)) + 0.35 * (vn(wp * 47.0) - 0.5));
                    soakC = SampleSceneColor(i.cs.xy / _ScaledScreenParams.xy);
                    soakK = (half)(1.0 - cvr * cvr * (3.0 - 2.0 * cvr));
                }
                else
                {
                    base = lerp(_Color.rgb, _Thin.rgb, thin);
                    // (c15) vertex g: kanin yasi (kesik / guduk): taze parlak kirmizi -> koyu, mat, kahverengimsi
                    half ag = saturate(i.col.g);
                    base = lerp(base, _Dry.rgb * lerp(0.75h, 0.5h, thin), ag);
                    dry = ag * 0.6h;
                }
                Light L = GetMainLight(TransformWorldToShadowCoord(i.ws));
                half sh = (half)L.shadowAttenuation;
                half3 col;
                if (_Mode > 0.5 && _Mode < 1.5)
                {
                    // gol: gercek ortam yansimasi + GGX parlama; sivi dielektrik (F0 0.02)
                    half nv = (half)saturate(dot(n, v)), nl = (half)saturate(dot(n, L.direction));
                    half3 amb = SampleSH(n);
                    half lum = dot(amb, half3(0.3, 0.55, 0.15));
                    col = base * (lerp(lum.xxx, amb, 0.25h) + L.color * nl * sh) + rimAdd;
                    half rough = (half)max(0.08, 1.0 - gloss); float a2 = (float)rough * rough * rough * rough;
                    float3 h = normalize(L.direction + v); float nh = saturate(dot(n, h));
                    float dd = nh * nh * (a2 - 1.0) + 1.0, D = min(a2 / max(3.14159 * dd * dd, 1e-7), 3000.0);
                    float F = 0.02 + 0.98 * pow(1.0 - saturate(dot(v, h)), 5.0);
                    col += L.color * (half)(D * F * 0.25 * nl * sh) * half3(1.0, 0.96, 0.93) * rimK;
                    float3 rd = reflect(-v, n);
                    half3 env = GlossyEnvironmentReflection(rd, rough, 1.0h);
                    // yansima probu yoksa/zayifsa gokyuzu: yukari bakan SH (ayna gibi taze kan gokyuzunu yansitir)
                    half3 skyR = SampleSH(normalize(float3(rd.x, max(rd.y, 0.05), rd.z))) * 0.95h;
                    env = max(env, skyR);
                    env = lerp(dot(env, half3(0.3, 0.55, 0.15)).xxx, env, 0.2h) * half3(1.0, 0.95, 0.9);     // gok mavisi + koyu kirmizi = mor gorunmesin
                    half Fv = min((0.02h + 0.98h * pow(1.0h - nv, 5.0h)) * rimK, 0.13h);      // (c15r2) goz hizasindan da koyu kirmizi (gri/mor yansima degil)
                    env *= half3(1.0, 0.62, 0.56);      // (c15) yatik bakista gokyuzu golu pembe/gri gostermesin
                    col = lerp(col, env, Fv * (1.0h - dry * 0.7h));
                }
                else
                {
                    half nl = (half)saturate(dot(n, L.direction) * 0.65 + 0.35);
                    half3 lit = SampleSH(n) * 0.9h + L.color * nl * lerp(0.25h, 1.0h, sh);
                    // renkli ortam isigi (cimen yesili, gok mavisi) kirmiziyi kahveye / mora cevirmesin: yalniz parlakligi kullan
                    half lum = min(dot(lit, half3(0.3, 0.55, 0.15)), 1.25h);
                    col = base * lerp(lum.xxx, lit, _Mode > 1.5 ? 1.0h : 0.12h);
                    float3 h = normalize(L.direction + v);
                    half gl = gloss * (1.0h - dry * 0.88h);
                    half nh = (half)saturate(dot(n, h));
                    half spec = (half)(pow(nh, 9.0h) * 0.05h + pow(nh, 30.0h) * 0.15h + pow(nh, 190.0h) * 0.8h) * gl * sh;
                    half fr = (half)pow(1.0 - saturate(dot(n, v)), 4.0);
                    half3 env = SampleSH(reflect(-v, n));
                    half el = dot(env, half3(0.3, 0.55, 0.15));
                    col += L.color * spec * half3(1.0, 0.93, 0.9) + lerp(el.xxx, env, 0.08h) * (0.035h + 0.3h * fr) * gl * half3(1.0, 0.62, 0.58);
                }
                if (soakK > 0.002h)
                {
                    half sl = dot(soakC, half3(0.3, 0.59, 0.11));
                    half3 st = lerp(sl * half3(0.45, 0.05, 0.035), soakC * half3(0.42, 0.13, 0.10), 0.3h);
                    col = lerp(col, st, soakK * 0.85h);
                }
                col = MixFog(col, i.fog);
                return half4(col, a);
            }
            ENDHLSL
        }
    }
}
