// Primal / LowPolyLit
// Oyunun ana yuzey shader'i: duz golgeli (flat) low-poly, renkli golgeler,
// yumusak kenar isigi, vertex rengi / palet dokusu ve bitkiler icin ruzgar.
Shader "Primal/LowPolyLit"
{
    Properties
    {
        [MainColor] _BaseColor ("Base Color", Color) = (1,1,1,1)
        [MainTexture] _BaseMap ("Base Map / Palette", 2D) = "white" {}
        [Toggle] _UseVertexColor ("Use Vertex Color", Float) = 1
        [Toggle(_FLATSHADING_ON)] _FlatShading ("Flat Shading", Float) = 1

        [Header(Sun and Shadow)]
        _ShadowTint ("Shadow Tint", Color) = (0.62, 0.56, 0.9, 1)
        _Wrap ("Light Wrap", Range(0, 1)) = 0.2
        _AmbientStrength ("Ambient Strength", Range(0, 2)) = 1
        _OcclusionStrength ("SSAO Strength", Range(0, 1)) = 1

        [Header(Rim Light)]
        _RimColor ("Rim Color", Color) = (1, 0.92, 0.78, 1)
        _RimPower ("Rim Power", Range(1, 8)) = 4
        _RimStrength ("Rim Strength", Range(0, 1)) = 0.2
        _Translucency ("Translucency (yaprak arka isigi)", Range(0, 1)) = 0

        [Header(Emission)]
        [HDR] _EmissionColor ("Emission", Color) = (0,0,0,0)
        _EmissionFromVertex ("Emission x Vertex Color", Range(0, 1)) = 0

        [Header(Wind)]
        _WindStrength ("Wind Strength", Range(0, 1)) = 0
        _WindSpeed ("Wind Speed", Range(0, 5)) = 1.5
        _WindScale ("Wind Scale", Range(0.01, 2)) = 0.35

        [Header(Ground Layers (arazi))]
        [Toggle(_GROUND_LAYERS)] _GroundLayers ("Zemin katmanlari (uv1 = ust katman rengi + agirlik)", Float) = 0
        _LayerSharpness ("Katman kenar keskinligi", Range(0.01, 0.5)) = 0.07
        _LayerBreakup ("Katman kenar kirikligi", Range(0, 1)) = 0.6
        _GrainStrength ("Tane (kum/toprak) gucu", Range(0, 1)) = 0.3
        _MacroStrength ("Genis renk dalgalanmasi", Range(0, 0.5)) = 0.1

        [Header(Snow)]
        _SnowAmount ("Kar (ust yuzeyler)", Range(0, 1)) = 0
        _SnowColor ("Kar Rengi", Color) = (0.9, 0.93, 0.97, 1)

        [Header(Render)]
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
        [Toggle] _BackfaceFlip ("Arka yuz normali cevir", Float) = 1
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        LOD 300

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _UseVertexColor;
            half _FlatShading;
            half4 _ShadowTint;
            half _Wrap;
            half _AmbientStrength;
            half _OcclusionStrength;
            half4 _RimColor;
            half _RimPower;
            half _RimStrength;
            half _Translucency;
            half4 _EmissionColor;
            half _EmissionFromVertex;
            half _WindStrength;
            half _WindSpeed;
            half _WindScale;
            half _BackfaceFlip;
            half _LayerSharpness;
            half _LayerBreakup;
            half _GrainStrength;
            half _MacroStrength;
            half _SnowAmount;
            half4 _SnowColor;
        CBUFFER_END

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);
        #include "PrimalPoolPress.hlsl"   // (blood) kan golundeki cimen yatar

        // Ruzgar: vertex renginin alfa kanali maske (0 = govde, 1 = yaprak ucu).
        float3 PrimalApplyWind(float3 positionWS, half mask)
        {
            positionWS = PrimalPoolPress(positionWS, mask);   // (blood)
            if (_WindStrength <= 0.0001) return positionWS;
            float t = _Time.y * _WindSpeed;
            float phase = dot(positionWS.xz, float2(1.0, 0.6)) * _WindScale;
            float sway = sin(t + phase) * 0.65 + sin(t * 2.3 + phase * 1.7) * 0.25;
            float3 offset = float3(sway, 0.0, sway * 0.6) * (_WindStrength * mask * 0.3);
            return positionWS + offset;
        }

        // Deger gurultusu (dunya koordinatinda; tamsayi hucreler 289'da sarilir -> uzak koordinatta hassasiyet kaybi yok)
        float PrimalHash(float2 p)
        {
            p = p - floor(p / 289.0) * 289.0;
            float3 p3 = frac(float3(p.xyx) * 0.1031);
            p3 += dot(p3, p3.yzx + 33.33);
            return frac((p3.x + p3.y) * p3.z);
        }

        float PrimalVNoise(float2 p)
        {
            float2 i = floor(p);
            float2 f = frac(p);
            f = f * f * (3.0 - 2.0 * f);
            float a = PrimalHash(i), b = PrimalHash(i + float2(1, 0));
            float c = PrimalHash(i + float2(0, 1)), d = PrimalHash(i + float2(1, 1));
            return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
        }

        // Uc eksenli (triplanar) deger gurultusu: dik yuzlerde xz izdusumu dikey cizgilere gerilip bulaniklasiyordu.
        // tw = normalin eksen agirliklari (toplam 1); duz zeminde tw.y=1 -> eski xz gurultusuyle ayni.
        float PrimalTriNoise(float3 p, float3 tw, float f, float off)
        {
            return tw.x * PrimalVNoise(p.zy * f + off) + tw.y * PrimalVNoise(p.xz * f + off) + tw.z * PrimalVNoise(p.xy * f + off);
        }

        // Duz golgeleme: ekran turevlerinden yuz normali; vertex normaline gore yonu duzeltilir.
        float3 PrimalFlatNormal(float3 positionWS, float3 vertexNormalWS)
        {
            float3 n = normalize(cross(ddy(positionWS), ddx(positionWS)));
            return dot(n, vertexNormalWS) < 0.0 ? -n : n;
        }
        ENDHLSL

        // ------------------------------------------------------------------
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }

            Cull [_Cull]
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            #pragma shader_feature_local _FLATSHADING_ON
            #pragma shader_feature_local _GROUND_LAYERS

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                float4 uv1        : TEXCOORD1;   // zemin: ust katman rengi (rgb) + agirlik (a)
                float4 uv2        : TEXCOORD2;   // zemin: x = tane miktari
                half4 color       : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float2 uv         : TEXCOORD2;
                half4 color       : TEXCOORD3;
                half fogFactor    : TEXCOORD4;
                #if defined(_GROUND_LAYERS)
                half4 layer       : TEXCOORD5;
                half grain        : TEXCOORD6;
                #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                positionWS = PrimalApplyWind(positionWS, input.color.a);

                output.positionWS = positionWS;
                output.positionCS = TransformWorldToHClip(positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.color = input.color;
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                #if defined(_GROUND_LAYERS)
                output.layer = input.uv1;
                output.grain = input.uv2.x;
                #endif
                return output;
            }

            half4 Frag(Varyings input, bool isFront : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float3 positionWS = input.positionWS;
                float3 normalWS = normalize(input.normalWS);
                normalWS = (isFront || _BackfaceFlip < 0.5) ? normalWS : -normalWS; // cift tarafli yapraklar (cimende kapali: hep yukari)
                #if defined(_FLATSHADING_ON)
                    normalWS = PrimalFlatNormal(positionWS, normalWS);
                #endif
                float3 viewDirWS = GetWorldSpaceNormalizeViewDir(positionWS);

                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                half3 albedo = tex.rgb * _BaseColor.rgb;
                albedo *= lerp(half3(1, 1, 1), input.color.rgb, _UseVertexColor);

                half wetGloss = 0.0;
                half strataAO = 1.0;   // round 15c: tabaka oyugu / catlak dogrudan isik almaz
                #if defined(_GROUND_LAYERS)
                {
                    // Ust katman (kum, kar, patika, cakil): vertex agirligi piksel gurultusuyle esiklenir ->
                    // gecisler bulanik bir film gibi degil, dogal kirik ve net kenarli gorunur.
                    float2 wp = positionWS.xz;
                    float camDist = length(_WorldSpaceCameraPos.xyz - positionWS);
                    // dik yuzler: triplanar agirliklari + kaya yuzeyi (egim) olcusu
                    float3 tw = pow(abs(normalWS), 4.0);
                    tw /= (tw.x + tw.y + tw.z + 1e-5);
                    half rockSt = smoothstep(0.25, 0.55, 1.0 - normalWS.y);
                    float nb = PrimalTriNoise(positionWS, tw, 0.21, 0.0) * 0.55 + PrimalTriNoise(positionWS, tw, 0.83, 17.0) * 0.3 + PrimalTriNoise(positionWS, tw, 3.1, 5.0) * 0.15;
                    half w = input.layer.a;
                    half snowL = saturate((min(input.layer.r, min(input.layer.g, input.layer.b)) - 0.55) * 4.0);
                    // round 15c: kar siniri uzakta sisli bir gecis gibiydi: karda uzak yumusatma cok daha az (net kar cizgisi)
                    half sharp = _LayerSharpness + saturate(camDist / 400.0) * 0.25 * (1.0 - 0.75 * snowL); // uzakta yumusak (titresim yok)
                    half t = smoothstep(0.5 - sharp, 0.5 + sharp, w + (nb - 0.5) * _LayerBreakup);
                    t *= step(0.002, w);
                    // round 15c: sarp kaya yuzunde (ucgen normali) kum / toprak ust katmani olmaz: falez dibindeki kum vertex
                    // agirligi uzun ucgenlerde yukari dogru soluk kama / perde seritleri ciziyordu (kar haric)
                    {
                        float3 fnL = PrimalFlatNormal(positionWS, normalWS);
                        // 15c r2: kar siniri ucgen faset normalinden testere disi / piksel merdiveni yapiyordu -> yumusak normal + kirik gurultu
                        float3 nS = normalize(input.normalWS);
                        half snowOff = smoothstep(0.6, 0.78, 1.0 - nS.y + (nb - 0.5) * 0.22);
                        t *= 1.0 - smoothstep(0.5, 0.75, 1.0 - fnL.y) * (1.0 - snowL) - snowOff * snowL;   // kar da sarp duvarda tutunmaz
                        t = lerp(t, smoothstep(0.3, 0.7, t), snowL);   // kar kenari net: kirli bej yari gecis bandi olmasin
                    }
                    // kar katmaninin kenari: sert cizgi yerine ruzgar seritli ince kar tozu / kiragi kusagi
                    // (yalniz beyaz katmanda; kum / cakil / patika kenarlari net kalir)
                    half3 lc = input.layer.rgb;
                    half snowy = saturate((min(lc.r, min(lc.g, lc.b)) - 0.55) * 4.0);
                    if (snowy > 0.001 && w > 0.002)
                    {
                        float2 wd = float2(wp.x * 0.8 + wp.y * 0.6, wp.y * 0.8 - wp.x * 0.6);
                        float streak = PrimalVNoise(float2(wd.x * 0.06, wd.y * 0.45)) * 0.65 + PrimalVNoise(wp * 0.37 + 9.0) * 0.35;
                        half halo = smoothstep(0.2, 0.46, w + (nb - 0.5) * 0.3 + (streak - 0.5) * 0.35) * snowy * (1.0 - t);
                        halo *= 0.75 * (1.0 - 0.7 * smoothstep(40.0, 160.0, camDist));   // round 15c: dar kiragi kusagi, uzakta sis gibi yayilmaz
                        halo *= 1.0 - rockSt;   // 15c r2: dik kayada kiragi bandi yok (kirli bej hale) // round 15: xz seritleri dik kayada dikey cizgilere gerilip bulanik leke yapiyordu
                        half3 powder = lerp(albedo, lc * _BaseColor.rgb, 0.35 + 0.4 * streak) * half3(0.98, 1.0, 1.03);
                        albedo = lerp(albedo, powder, halo);
                    }
                    albedo = lerp(albedo, input.layer.rgb * _BaseColor.rgb, t);
                    // karin icinde hafif mavimsi oyuklar / ruzgar dalgalari (tek duze beyaz olmasin)
                    half deepSnow = t * snowy * (1.0 - rockSt);
                    float ripple = PrimalVNoise(float2(wp.x * 0.05 + wp.y * 0.11, wp.y * 0.05 - wp.x * 0.11)) ;
                    albedo *= lerp(1.0, lerp(half3(0.9, 0.94, 1.0), half3(1.02, 1.02, 1.02), ripple), deepSnow * 0.8);
                    // tane: yakinda ince kum/toprak dokusu, uzakta kaybolur
                    half fade = saturate(1.0 - camDist / 70.0);
                    float g = PrimalTriNoise(positionWS, tw, 7.3, 0.0) * 0.55 + PrimalTriNoise(positionWS, tw, 19.0, 3.0) * 0.45;
                    albedo *= 1.0 + (g - 0.5) * _GrainStrength * input.grain * fade * 2.0;
                    // genis renk dalgalanmasi (tek duze renk duzlukleri kirilsin)
                    float m = PrimalTriNoise(positionWS, tw, 0.035, 40.0) * 0.6 + PrimalTriNoise(positionWS, tw, 0.11, 0.0) * 0.4;
                    albedo *= 1.0 + (m - 0.5) * _MacroStrength * 2.0;
                    // kaya yuzu: dik yamacta 3 m'lik vertex agindan gelen yumusak renk yerine mesafeye gore acilan kaya dokusu
                    // (buyuk -> kucuk oktavlar; kucukler uzakta titresmesin diye solar) + yatay tabaka cizgileri + cephe golgelemesi.
                    if (rockSt > 0.001)
                    {
                        float rk0 = PrimalTriNoise(positionWS, tw, 0.09, 11.0);
                        float rk1 = PrimalTriNoise(positionWS, tw, 0.37, 23.0);
                        float rk2 = PrimalTriNoise(positionWS, tw, 1.5, 5.0);
                        float rk3 = PrimalTriNoise(positionWS, tw, 5.5, 31.0);
                        float f1 = saturate(1.0 - camDist / 420.0), f2 = saturate(1.0 - camDist / 110.0), f3 = saturate(1.0 - camDist / 28.0);
                        // Round 15: yukseklik cizgileri (kontur) ve tas tugla derzleri kaldirildi. Basamak / raf / cephe artik
                        // arazi geometrisinden (kaya basamaklari, 1 m izgara) ve duz (faset) golgelemeden okunur; burada yalniz
                        // yuzeyin tonu: genis acik/koyu kaya lekeleri + mesafeyle solan ince oktavlar (uzakta titresmez, gerilmez).
                        float face = smoothstep(0.4, 0.6, rk0 + (rk1 - 0.5) * 0.35);
                        float tone = (face - 0.5) * 0.3;
                        tone += (rk1 - 0.5) * 0.3 * f1 + (rk2 - 0.5) * 0.42 * f2 + (rk3 - 0.5) * 0.32 * f3;
                        albedo *= saturate(1.0 + tone * 0.9 * rockSt);
                    }
                    // islak kiyi: deniz seviyesine yakin zemin koyulasir ve parlar (dalga erisimi, kirik kenarli)
                    float wy = positionWS.y + (nb - 0.5) * 0.18;
                    half wet = smoothstep(0.55, 0.12, wy) * step(-4.0, positionWS.y);
                    albedo *= lerp(1.0, 0.74, wet);
                    wetGloss = wet;
                    // dik kayada yuzey normali yumusak ucgen aginin degil, gercek yuzlerin yonunu gostersin (low-poly kaya: net yuzler)
                    #if !defined(_FLATSHADING_ON)
                    {
                        float3 fn = PrimalFlatNormal(positionWS, normalWS);
                        normalWS = normalize(lerp(normalWS, fn, saturate(rockSt * 1.2) * lerp(0.42, 0.18, smoothstep(40.0, 180.0, camDist)) * (1.0 - t * snowy * 0.85) * (0.25 + 0.75 * smoothstep(0.6, 5.0, positionWS.y))));   // 15c fix: falez dibinde (dik -> duz kivrim) faset testere disi olmasin   // 15c: karli sirtta ucgen faset deseni olmasin   // round 15: tam faset 1 m izgarada testere disi yapiyordu
                    }
                    #endif
                    // Round 15c r2: sarp kaya duvari tabaka modeli (karton / kontur gorunumu yerine kaya):
                    // - tabakalar egik ve genis kivrimli (dip ~5..25 derece, bolgeye gore yon degisir) -> koni / tepe uzerinde kontur cizgisi degil
                    // - tabaka kalinligi duzensiz (ince tabakali paketler + kalin masif tabakalar)
                    // - sert tabakalar disari cikik ve yuvarlak profilli (ust kenar gunes alir, alt kenar golgede), yumusak tabakalar geri cekik
                    // - tabaka icinde kaya tanesi / oyuk (normal bozulmasi) + uzun lekeler; eklem catlaklari genis, kirik, V oyuklu
                    // - yapi (oyuk, raf, profil, ton) 140..420 m'ye kadar okunur; ince ayrinti (tane, catlak) 35..110 m'de solar.
                    {
                        half3 nV = normalize(input.normalWS);
                        half steepW = smoothstep(0.42, 0.72, 1.0 - nV.y);
                        half sw = steepW * (1.0 - t);
                        half nearD = 1.0 - smoothstep(35.0, 110.0, camDist);
                        half midD = 1.0 - smoothstep(140.0, 420.0, camDist);
                        half nearB = 1.0 - smoothstep(300.0, 640.0, camDist);
                        if (sw * nearB > 0.001)
                        {
                            float3 p = positionWS;
                            // yatay yuz ekseni (duvar boyunca) ve yuz koordinati
                            float2 wxz = nV.xz * nV.xz; wxz /= (wxz.x + wxz.y + 1e-4);
                            float along = p.z * wxz.x + p.x * wxz.y;
                            float3 gAl = float3(wxz.y, 0.0, wxz.x);
                            float3 T = normalize(gAl - nV * dot(gAl, nV) + float3(1e-4, 0.0, 1e-4));
                            float fold = PrimalVNoise(p.xz * 0.0045 + 17.0) * 22.0 + PrimalVNoise(p.xz * 0.017 + 41.0) * 6.0
                                       + PrimalVNoise(p.xz * 0.055 + 3.0) * 2.0 + PrimalVNoise(p.xz * 0.21 + 8.0) * 0.35;
                            float sy = p.y + p.x * 0.11 - p.z * 0.07 + fold;
                            float v = sy / 2.3 + PrimalVNoise(float2(sy * 0.085, 7.3)) * 1.6;
                            float kk = floor(v);
                            float B0 = kk + (PrimalHash(float2(kk, 3.0)) - 0.5) * 0.72;
                            float B1 = kk + 1.0 + (PrimalHash(float2(kk + 1.0, 3.0)) - 0.5) * 0.72;
                            float k = kk, lo = B0, hi = B1;
                            if (v < B0) { k = kk - 1.0; lo = kk - 1.0 + (PrimalHash(float2(kk - 1.0, 3.0)) - 0.5) * 0.72; hi = B0; }
                            else if (v >= B1) { k = kk + 1.0; lo = B1; hi = kk + 2.0 + (PrimalHash(float2(kk + 2.0, 3.0)) - 0.5) * 0.72; }
                            float mpu = max(fwidth(v), 1e-5);
                            float vE = (sy + 0.05) / 2.3 + PrimalVNoise(float2((sy + 0.05) * 0.085, 7.3)) * 1.6;
                            float mPerV = 0.05 / max(vE - v, 0.005);              // tabaka biriminde metre (yerel)
                            float thick = max(hi - lo, 0.05) * mPerV;
                            float dB = (v - lo) * mPerV, dT = (hi - v) * mPerV;  // alt / ust sinira uzaklik (m)
                            float f = saturate(dB / thick);
                            float hard = step(0.42, PrimalHash(float2(k, 5.0)));
                            float hardUp = step(0.42, PrimalHash(float2(k + 1.0, 5.0)));
                            float hardDn = step(0.42, PrimalHash(float2(k - 1.0, 5.0)));
                            float pxm = max(fwidth(sy), 1e-4);                   // piksel basina metre
                            float aaV = saturate(1.6 - mpu * 3.0);
                            // tabaka + formasyon tonu (genis, uzaktan okunur)
                            float tk = PrimalHash(float2(k, 7.0)) - 0.5;
                            float layerTone = (hard - 0.5) * 0.6 + tk * 0.4;
                            float fv = sy / 9.5 + (PrimalVNoise(p.xz * 0.02 + 5.0) - 0.5) * 0.6;
                            float fm0 = PrimalHash(float2(floor(fv), 11.0)) - 0.5, fm1 = PrimalHash(float2(floor(fv) + 1.0, 11.0)) - 0.5;
                            float fmT = lerp(fm0, fm1, smoothstep(0.7, 1.0, frac(fv)));
                            float aaF = saturate(1.6 - fwidth(fv) * 3.0);
                            // tabaka boyunca ton degisimi (tek duze serit olmasin)
                            float lat = 0.55 + 0.45 * PrimalVNoise(float2(along * 0.06 + k * 1.7, k * 0.37));
                            float mot = (PrimalVNoise(float2(along * 0.22 + k * 3.1, sy * 0.6)) - 0.5) * 0.55 + (PrimalVNoise(float2(along * 0.9 + k, sy * 1.4)) - 0.5) * 0.3;
                            // kirik dudak / oyuk: sinir boyunca yer yer
                            float brk = smoothstep(0.3, 0.56, PrimalVNoise(float2(along * 0.11 + k * 7.3, k)) * 0.65 + PrimalVNoise(float2(along * 0.43 + k * 2.9, k * 1.3)) * 0.35);
                            float brkU = smoothstep(0.3, 0.56, PrimalVNoise(float2(along * 0.11 + (k + 1.0) * 7.3, k + 1.0)) * 0.65 + PrimalVNoise(float2(along * 0.43 + (k + 1.0) * 2.9, (k + 1.0) * 1.3)) * 0.35);
                            // ustteki sert tabakanin cikintisi: bu tabakanin ustunde golgeli oyuk (0.25..1.1 m, kenari dalgali)
                            float uh = (0.25 + 0.7 * PrimalHash(float2(k, 13.0))) * (1.2 - hard * 0.45) * (0.55 + 0.6 * PrimalVNoise(float2(along * 0.7 + k * 3.3, k))) * (0.35 + 0.65 * brkU);
                            float under = hardUp * (1.0 - smoothstep(0.0, uh + pxm * 1.5, dT));
                            under = sqrt(under);
                            // bu tabaka sert, ustu yumusak: ust kenarda raf dudagi (isik alan bant)
                            float lw2 = (0.15 + 0.35 * PrimalHash(float2(k, 17.0))) * (0.4 + 0.6 * brk);
                            float lip = hard * (1.0 - hardUp) * (1.0 - smoothstep(lw2 * 0.5, lw2 + pxm * 1.5, dT));
                            // yumusak tabakanin dibi sert rafa oturur: kose golgesi
                            float crease = (1.0 - hard) * hardDn * (1.0 - smoothstep(0.0, 0.25 + pxm * 1.5, dB)) * (0.4 + 0.6 * brk);
                            // tabaka duzlemi: yer yer acik, genisligi degisen yumusak derz (sac / karton kenari gibi surekli kil cizgi degil)
                            float bedW = (0.03 + 0.08 * PrimalVNoise(float2(along * 0.5 + k * 4.0, k))) ;
                            float bed = (1.0 - smoothstep(bedW * 0.3, bedW + pxm * 1.2, dT)) * smoothstep(0.45, 0.7, brkU) * (1.0 - under) * saturate(0.08 / pxm);
                            // tabaka kesit profili: sert tabaka disbukey (ust kenar yukari, alt kenar asagi bakar), yumusak geri cekik
                            float prof = hard * (smoothstep(0.5, 1.0, f) * 0.75 - smoothstep(0.42, 0.0, f) * 0.6)
                                       + (1.0 - hard) * (-0.16 + smoothstep(0.3, 0.0, f) * 0.22);
                            // eklem catlaklari + bloklar
                            float jD = 0.0, jL = 0.0, blk = 0.0, jHalo = 0.0, jBend = 0.0;
                            {
                                float fwA = max(fwidth(along), 1e-4);
                                float W = 2.2 + 4.0 * PrimalHash(float2(k, 21.0));
                                float aw = along / W + PrimalHash(float2(k, 22.0)) * 37.0;
                                float ci = floor(aw), x = frac(aw) * W;
                                float h1 = PrimalHash(float2(ci, k + 0.37)), h2 = PrimalHash(float2(ci + 0.51, k)), h3 = PrimalHash(float2(ci, k * 1.31 + 7.0));
                                float y = f * thick;
                                float jx = W * (0.25 + 0.5 * h1) + (f - 0.5) * (h2 - 0.5) * thick * 0.7
                                         + (PrimalVNoise(float2(y * 1.1 + ci * 3.1, k * 1.7)) - 0.5) * 0.5
                                         + (PrimalVNoise(float2(y * 3.3 + ci * 1.3, k * 2.9)) - 0.5) * 0.2
                                         + (PrimalVNoise(float2(y * 9.0 + ci, k)) - 0.5) * 0.07;
                                jx = clamp(jx, W * 0.1, W * 0.9);
                                float on = step(h2, 0.45 + 0.3 * hard);
                                float hJ = PrimalHash(float2(ci * 1.7 + 3.0, k));
                                float fj = 0.35 + 0.5 * PrimalHash(float2(ci, k + 9.0));
                                float span = hJ < 0.3 ? 1.0 - smoothstep(fj - 0.2, fj, f) : (hJ < 0.5 ? smoothstep(1.0 - fj, 1.2 - fj, f) : 1.0);
                                float wj = (0.03 + 0.07 * h3) * (0.55 + 0.45 * sin(3.14159 * saturate(f * 1.1 - 0.05))) * (0.6 + 0.8 * PrimalVNoise(float2(y * 2.3, ci + k))) * span;
                                float d = x - jx;
                                // dal: catlagin ortasindan ust sinira capraz
                                float f0 = 0.25 + 0.4 * h3;
                                float dir = h1 > 0.5 ? 1.0 : -1.0;
                                float bx = jx + dir * max(f - f0, 0.0) * thick * (0.45 + 0.6 * h2) + (PrimalVNoise(float2(y * 2.7, ci * 2.3 + k)) - 0.5) * 0.25;
                                float db = x - bx;
                                float bOn = step(f0, f) * step(0.55, h3) * on * step(abs(bx - W * 0.5), W * 0.45) * step(0.5, span);
                                float wb = wj * 0.6;
                                jD = max((1.0 - smoothstep(wj, wj + fwA * 1.3, abs(d))) * on * saturate(wj / fwA * 1.5),
                                         (1.0 - smoothstep(wb, wb + fwA * 1.3, abs(db))) * bOn * saturate(wb / fwA * 1.5));
                                // V oyuk: catlak cevresi (0.15..0.5 m) iceri egilir -> bir yani isik, oteki golge
                                float hw = 0.15 + 0.35 * h3;
                                float hv = (1.0 - smoothstep(wj, wj + hw + fwA, abs(d))) * on * step(0.3, span);
                                jHalo = hv;
                                jBend = -sign(d) * hv * (1.0 - jD);
                                jL = (1.0 - smoothstep(0.0, 0.08 + fwA, d - wj)) * step(wj, d) * on * saturate(0.07 / fwA) * span;
                                blk = (h1 - 0.5);
                            }
                            // tabaka icinde kaya tanesi / oyuk: yuz duzleminde (along, sy) gurultu -> normal bozulmasi (isikla okunur)
                            float gA = 0.0, gY = 0.0, pit = 0.0;
                            if (nearD > 0.001)
                            {
                                float e = 0.06;
                                float2 q = float2(along, sy);
                                float2 o = float2(k * 3.7, k * 1.9);
                                float g0 = PrimalVNoise(q * float2(1.6, 2.6) + o) * 0.5 + PrimalVNoise(q * float2(4.7, 6.3) + o * 1.3) * 0.32 + PrimalVNoise(q * float2(12.0, 14.0) + o) * 0.18;
                                float ga = PrimalVNoise((q + float2(e, 0)) * float2(1.6, 2.6) + o) * 0.5 + PrimalVNoise((q + float2(e, 0)) * float2(4.7, 6.3) + o * 1.3) * 0.32 + PrimalVNoise((q + float2(e, 0)) * float2(12.0, 14.0) + o) * 0.18;
                                float gy = PrimalVNoise((q + float2(0, e)) * float2(1.6, 2.6) + o) * 0.5 + PrimalVNoise((q + float2(0, e)) * float2(4.7, 6.3) + o * 1.3) * 0.32 + PrimalVNoise((q + float2(0, e)) * float2(12.0, 14.0) + o) * 0.18;
                                gA = (ga - g0) / e; gY = (gy - g0) / e;
                                float pn = PrimalVNoise(q * float2(2.9, 3.4) + o * 2.1 + 11.0);
                                pit = smoothstep(0.68, 0.82, pn) * (0.5 + 0.5 * (1.0 - hard)) * saturate(0.05 / pxm);
                                mot += (g0 - 0.5) * 0.35 * nearD;
                            }
                            // sarkan su lekeleri: oyugun altindan, duzensiz aralik ve uzunlukta
                            float stN = PrimalVNoise(float2(along * 0.55 + k * 2.1, k)) * 0.7 + PrimalVNoise(float2(along * 1.9 + k, k * 0.7)) * 0.3;
                            float stLen = thick * (0.25 + 0.9 * PrimalVNoise(float2(along * 0.23 + k * 5.0, k)));
                            float stain = smoothstep(0.6, 0.82, stN) * (1.0 - smoothstep(0.0, stLen, dT)) * hardUp;
                            float lam = (1.0 - hard) * (PrimalVNoise(float2(along * 0.25, sy * 7.0 + k)) - 0.5) * saturate(0.12 / pxm);
                            float st = (layerTone * aaV + fmT * 0.3 * aaF) * lat
                                     + (blk * 0.1 * hard + mot * 0.5 + lam * 0.22 - pit * 0.3 - jHalo * 0.12 - stain * 0.2 - jD * 0.55 + jL * 0.18) * nearD
                                     + (-under * 0.55 - crease * 0.35 - bed * 0.22 + lip * 0.35) * midD;
                            albedo *= saturate(1.0 + st * sw);
                            // sert tabakalar hafif sicak / acik, yumusak tabakalar serin / koyu (ton farki golgede de okunur)
                            half3 hueL = lerp(half3(0.92, 0.95, 1.03), half3(1.06, 1.01, 0.93), hard) * (1.0 + tk * 0.1);
                            albedo *= lerp(half3(1, 1, 1), hueL, sw * aaV);
                            float tilt = (lip * 0.9 - under * 0.85 - crease * 0.35 + prof) * midD + (hard - 0.5) * 0.25 * aaV;
                            float3 nAdd = float3(0.0, tilt, 0.0) + T * (jBend * 0.55 * nearD)
                                        - (T * gA * 0.05 + float3(0.0, gY * 0.05, 0.0)) * nearD;
                            normalWS = normalize(normalWS + nAdd * sw);
                            strataAO = 1.0 - saturate((under * 0.85 + crease * 0.4) * midD + (jD * 0.6 + jHalo * 0.2 + pit * 0.35) * nearD) * sw;
                        }
                    }
                }
                #endif

                if (_SnowAmount > 0.001)
                {
                    // ust yuzeylerde kar tozu (tundra agaclari)
                    float sn = PrimalVNoise(positionWS.xz * 0.9 + positionWS.y * 0.37);
                    half s = smoothstep(0.62, 0.8, normalWS.y + (sn - 0.5) * 0.35 + (_SnowAmount - 0.5) * 0.7);
                    albedo = lerp(albedo, _SnowColor.rgb, s);
                }

                float4 shadowCoord = TransformWorldToShadowCoord(positionWS);
                half4 shadowMask = half4(1, 1, 1, 1);
                Light mainLight = GetMainLight(shadowCoord, positionWS, shadowMask);

                float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);
                half indirectAO = 1.0;
                half directAO = 1.0;
                #if defined(_SCREEN_SPACE_OCCLUSION)
                    AmbientOcclusionFactor aoFactor = GetScreenSpaceAmbientOcclusion(screenUV);
                    indirectAO = lerp(1.0, aoFactor.indirectAmbientOcclusion, _OcclusionStrength);
                    directAO = lerp(1.0, aoFactor.directAmbientOcclusion, _OcclusionStrength);
                #endif

                // Ana isik: sarilmis lambert * golge. Isik almayan yerler gölge rengine boyanir.
                half ndl = dot(normalWS, mainLight.direction);
                half wrapped = saturate((ndl + _Wrap) / (1.0 + _Wrap));
                half lit = wrapped * mainLight.shadowAttenuation * mainLight.distanceAttenuation * directAO * strataAO;

                half3 ambient = SampleSH(normalWS) * _AmbientStrength * indirectAO;
                half3 tint = lerp(_ShadowTint.rgb, half3(1, 1, 1), lit);
                half3 lighting = ambient * tint + mainLight.color * lit;

                // Ek isiklar (mesale, kamp atesi vb.)
                #if defined(_ADDITIONAL_LIGHTS)
                    uint pixelLightCount = GetAdditionalLightsCount();
                    InputData inputData = (InputData)0;
                    inputData.positionWS = positionWS;
                    inputData.normalWS = normalWS;
                    inputData.viewDirectionWS = viewDirWS;
                    inputData.shadowCoord = shadowCoord;
                    inputData.normalizedScreenSpaceUV = screenUV;

                    #if USE_CLUSTER_LIGHT_LOOP
                    [loop] for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIndex++)
                    {
                        Light dirLight = GetAdditionalLight(lightIndex, positionWS, shadowMask);
                        half dnl = saturate((dot(normalWS, dirLight.direction) + _Wrap) / (1.0 + _Wrap));
                        lighting += dirLight.color * dnl * dirLight.distanceAttenuation * dirLight.shadowAttenuation;
                    }
                    #endif

                    LIGHT_LOOP_BEGIN(pixelLightCount)
                        Light addLight = GetAdditionalLight(lightIndex, positionWS, shadowMask);
                        half anl = saturate((dot(normalWS, addLight.direction) + _Wrap) / (1.0 + _Wrap));
                        lighting += addLight.color * anl * addLight.distanceAttenuation * addLight.shadowAttenuation;
                    LIGHT_LOOP_END
                #endif

                half3 color = albedo * lighting;
                // islak kumun gunes parlamasi
                if (wetGloss > 0.001)
                {
                    half3 hv = normalize(mainLight.direction + viewDirWS);
                    color += mainLight.color * pow(saturate(dot(normalWS, hv)), 90.0) * wetGloss * 0.6 * mainLight.shadowAttenuation;
                }

                // Kenar isigi: siluetleri okunur kilar, gunesli tarafta daha guclu.
                half fresnel = pow(1.0 - saturate(dot(normalWS, viewDirWS)), _RimPower);
                color += _RimColor.rgb * mainLight.color * fresnel * _RimStrength * (0.35 + 0.65 * lit);

                // Yaprak arka isigi: gunese karsi bakinca ince yapraklar parlar.
                half back = pow(saturate(dot(viewDirWS, -mainLight.direction)), 4.0);
                color += albedo * mainLight.color * back * _Translucency * mainLight.shadowAttenuation;

                color += _EmissionColor.rgb * lerp(half3(1, 1, 1), input.color.rgb, _EmissionFromVertex);
                color = MixFog(color, input.fogFactor);
                return half4(color, 1.0);
            }
            ENDHLSL
        }

        // ------------------------------------------------------------------
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                half4 color       : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings ShadowVert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);

                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                positionWS = PrimalApplyWind(positionWS, input.color.a);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);

                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDirectionWS = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDirectionWS = _LightDirection;
                #endif

                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
                output.positionCS = ApplyShadowClamping(positionCS);
                return output;
            }

            half4 ShadowFrag(Varyings input) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        // ------------------------------------------------------------------
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }

            ZWrite On
            ColorMask R
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color       : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings DepthVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                positionWS = PrimalApplyWind(positionWS, input.color.a);
                output.positionCS = TransformWorldToHClip(positionWS);
                return output;
            }

            half DepthFrag(Varyings input) : SV_Target
            {
                return input.positionCS.z;
            }
            ENDHLSL
        }

        // ------------------------------------------------------------------
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }

            ZWrite On
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DNVert
            #pragma fragment DNFrag
            #pragma shader_feature_local _FLATSHADING_ON
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                half4 color       : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings DNVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                positionWS = PrimalApplyWind(positionWS, input.color.a);
                output.positionWS = positionWS;
                output.positionCS = TransformWorldToHClip(positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 DNFrag(Varyings input, bool isFront : SV_IsFrontFace) : SV_Target
            {
                float3 normalWS = normalize(input.normalWS);
                normalWS = (isFront || _BackfaceFlip < 0.5) ? normalWS : -normalWS;
                #if defined(_FLATSHADING_ON)
                    normalWS = PrimalFlatNormal(input.positionWS, normalWS);
                #endif
                return half4(normalWS, 0.0);
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
