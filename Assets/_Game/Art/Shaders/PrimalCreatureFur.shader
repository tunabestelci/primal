// Primal / CreatureFur
// Kabuk (shell) kurk: ayni deri meshi kademeli olarak sisirilir; her kabukta kil gurultusu yukseklikten buyukse
// piksel kalir -> kokte sik, ucta seyrek, sivrilen kil tutamlari.
// Killar dik durmaz: govde boyunca taranir (_FurComb: geriye + asagi, deri duzlemine yatik), ucta yercekimiyle
// sarkar (_FurDroop) ve hayvanin hareketiyle (PrimalFurMotion: kalca/bas ataleti) + ruzgarla uctan salinir.
// Her kabuk ayri malzeme (_ShellH), SkinnedMeshRenderer'a ek malzeme olarak eklenir
// (fazla malzemeler son alt-meshi tekrar cizer). Golge dusurmez; uzakta PrimalFurLod kapatir.
Shader "Primal/CreatureFur"
{
    Properties
    {
        [MainColor] _BaseColor ("Base Color", Color) = (1,1,1,1)
        [MainTexture] _BaseMap ("Albedo (A = fur mask)", 2D) = "white" {}
        _UseTex ("Use Texture (0 = vertex color)", Range(0, 1)) = 0
        [Normal] _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Strength", Range(0, 2)) = 1
        _Saturation ("Saturation", Range(0, 2)) = 1.1

        [Header(Living Skin)]
        _MaskMap ("Skin Mask (R wet, G thin, B AO)", 2D) = "black" {}
        _UseMask ("Use Skin Mask", Range(0, 1)) = 0
        _WetGloss ("Wet Gloss (nose, lips)", Range(0, 1)) = 0.8
        _SSSColor ("Subsurface Color", Color) = (1, 0.38, 0.25, 1)
        _SSS ("Subsurface (thin parts)", Range(0, 1)) = 0.6
        _AOStrength ("Baked AO Strength", Range(0, 1)) = 0.8

        [Header(Light)]
        _Wrap ("Light Wrap", Range(0, 1)) = 0.45
        _ShadowTint ("Shadow Tint", Color) = (0.7, 0.66, 0.92, 1)
        _ScatterColor ("Terminator Scatter", Color) = (1, 0.45, 0.25, 1)
        _Scatter ("Scatter Strength", Range(0, 1)) = 0.35
        _AmbientStrength ("Ambient Strength", Range(0, 2)) = 1.05
        _GroundBounce ("Ground Bounce", Color) = (0.55, 0.45, 0.3, 1)
        _OcclusionStrength ("SSAO Strength", Range(0, 1)) = 0.8

        [Header(Fur Rim)]
        _RimColor ("Rim Color", Color) = (1, 0.93, 0.8, 1)
        _RimPower ("Rim Power", Range(1, 8)) = 3
        _RimStrength ("Rim Strength", Range(0, 1)) = 0.22
        _BackRim ("Backlit Fur Halo", Range(0, 2)) = 0.7

        [Header(Gloss)]
        _SpecStrength ("Specular Strength", Range(0, 3)) = 1.2
        _SkyReflect ("Sky Reflection", Range(0, 1)) = 0.35
        _SkinSpec ("Skin Sheen (scales/hide)", Range(0, 1)) = 0

        [Header(Hair Locks and Motion)]
        _StrandTiling ("Lock Strand Tiling", Float) = 1
        _StrandStrength ("Lock Strand Strength", Range(0, 1)) = 0.6
        _LockSplitStart ("Lock Tip Split Start (0..1)", Range(0, 1)) = 0.55
        _SwayStrength ("Sway Strength", Range(0, 3)) = 1
        [ToggleUI] _LockData ("Mesh Has Lock UVs (uv1/uv2)", Float) = 1
        _WindStrength ("Wind Strength", Range(0, 1)) = 0.12
        _WindSpeed ("Wind Speed", Range(0, 5)) = 1.4

        [Header(Fur Shells)]
        _FurNoise ("Fur Strand Noise", 2D) = "gray" {}
        _FurLength ("Fur Length (m)", Float) = 0
        _FurDensity ("Fur Density (strands per UV)", Float) = 400
        _FurDroop ("Fur Droop", Range(0, 2)) = 0.6
        _FurComb ("Fur Comb (lie along body)", Range(0, 2)) = 0.6
        _FurRootDark ("Fur Root Darkening", Range(0, 1)) = 0.55
        _FurTipLight ("Fur Tip Lightening", Range(0, 0.5)) = 0.1
        _FurThin ("Fur Thinning", Range(0.2, 2)) = 1
        _ShellH ("Shell Height 0..1", Range(0, 1)) = 0
        _FurHang ("Long Hair Hang (0 = off)", Range(0, 1)) = 0
        _FurLoft ("Hang: Root Loft (m)", Float) = 0.1
        _FurHangLift ("Hang: Outward Lift", Range(0, 1)) = 0.25
    }

    SubShader
    {
        Tags { "RenderType"="TransparentCutout" "RenderPipeline"="UniversalPipeline" "Queue"="AlphaTest" }
        LOD 300

        HLSLINCLUDE
        #include "PrimalCreatureCommon.hlsl"
        ENDHLSL

        Pass
        {
            Name "FurShell"
            Tags { "LightMode"="UniversalForward" }
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "PrimalCreatureShade.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                float4 rp         : TEXCOORD3;   // dinlenme konumu (yara / curume)
                half4 color       : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float2 uv         : TEXCOORD2;
                half fogFactor    : TEXCOORD3;
                half fur          : TEXCOORD4;
                float3 rp         : TEXCOORD5;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                half fur = SAMPLE_TEXTURE2D_LOD(_BaseMap, sampler_BaseMap, input.uv, 0).a;
                fur *= step(input.color.a, 0.05);           // goz, boynuz, dis, tirnakta kurk yok
                float3 nWS = TransformObjectToWorldNormal(input.normalOS);
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                // kok deriyle birlikte iner/kalkar (isirik krateri, curume cokmesi)
                if (_SkinState.x > 0.5 || _Decay.w > 0.0) posWS = PrimalSkinDisplace(posWS, nWS, input.rp);
                o.rp = input.rp.xyz;
                float h = _ShellH;
                float len = _FurLength * fur;
                // tarama yonu: hayvanin arkasina ve asagi, deri duzlemine izdusum (kil yatik durur)
                float3 back = -TransformObjectToWorldDir(float3(0, 0, 1));
                float3 comb = back * 0.75 + float3(0, -1, 0) * 0.65;
                comb -= nWS * dot(comb, nWS);
                float3 dir = normalize(nWS + comb * _FurComb);
                float3 root = posWS;
                posWS += dir * (len * h);
                posWS.y -= _FurDroop * len * h * h * 0.5;    // uzun kil uclari asagi sarkar
                if (_FurHang > 0.001)
                {
                    // Uzun yun (mamut etegi): kil kokten en fazla _FurLoft kadar deriden kalkar, kalan boy yercekimiyle
                    // deriye teget sarkar (govdeye girmez) -> kabuklar siluetten disari dikilmez; yan/karin boyunca
                    // asagi inen perde tutamlari, ust sira alttakinin kokunu orter. Kisa kil (< loft) eskisi gibi.
                    float arc = len * h;
                    float loft = min(len, _FurLoft);
                    float a1 = min(arc, loft);
                    float a2 = max(arc - loft, 0.0);
                    float3 g = float3(0, -1, 0);
                    float3 hang = g - nWS * min(dot(g, nWS), 0.0);          // deriye dogru bileseni at (teget)
                    hang += comb * 0.35 + nWS * _FurHangLift;
                    hang = normalize(hang + float3(0, -1e-3, 0));
                    float3 p2 = root + dir * a1 + hang * a2;
                    posWS = lerp(posWS, p2, _FurHang);
                    // zemine girmesin (nesne kokeni = ayak tabani)
                    float groundY = TransformObjectToWorld(float3(0, 0, 0)).y + 0.04;
                    posWS.y = max(posWS.y, min(root.y, groundY));
                }
                // salinim: uca dogru (h^2) govde ataleti + ruzgar; kokler yerinde kalir
                float3 sway = (PrimalBodyMotion(posWS) + PrimalWind(posWS, input.uv.x * 40.0)) * (_SwayStrength * 0.8);
                posWS += sway * (len * h * h);
                o.positionWS = posWS;
                o.positionCS = TransformWorldToHClip(posWS);
                o.normalWS = nWS;
                o.uv = input.uv;
                o.fur = fur;
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            float2 FurHash2(float2 p)
            {
                float3 p3 = frac(p.xyx * float3(0.1031, 0.1030, 0.0973));
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.xx + p3.yz) * p3.zy);
            }

            // En yakin tutam merkezi (hucre basina bir, titresimli): d = merkeze uzaklik (hucre biriminde), id = tutam rastgelesi
            void FurClump(float2 x, out float d, out float2 id)
            {
                float2 c = floor(x), f = x - c;
                d = 8.0; id = 0;
                [unroll] for (int j = -1; j <= 1; j++)
                [unroll] for (int i = -1; i <= 1; i++)
                {
                    float2 g = float2(i, j);
                    float2 hsh = FurHash2(c + g);
                    float2 r = g + 0.15 + hsh * 0.7 - f;
                    float q = dot(r, r);
                    if (q < d) { d = q; id = hsh; }
                }
                d = sqrt(d);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                clip(input.fur - 0.04);
                half h = _ShellH;
                PrimalDecayClip(input.rp);
                // yara: kil yarilir (kesik/yara izi cizgisinde kil yok), cevresi kanla kecelesir (kisa, yapisik, kirmizi)
                half wCut = 0, wMatt = 0, wWet = 0; half3 dummyC = 0;
                if (_SkinState.x > 0.5)
                {
                    PrimalWoundShade(input.rp, dummyC, wWet, wCut, wMatt);
                    clip(0.5h - wCut);
                    clip(1.0h - wMatt * 0.75h - h);                  // kece: kil boyu kisalir
                }
                half rotK = (half)_Decay.x;
                // Kil tutamlari: UV'de hucre basina bir tutam (koni gibi uca dogru incelen, ucu dagilan kil demeti).
                // _FurDensity = UV birimi basina tutam sayisi (PrimalSkinSetup meshin m/UV olcusunden hesaplar).
                // Eski surum 256 px gurultuyu UV basina yuzlerce kez dosemisti: mip'te duz griye ortalanip her kabuk
                // ya tamamen dolu ya bos kaliyordu -> kurk "sisirilmis puruzsuz plastik" gibi gorunuyordu.
                float2 x = input.uv * _FurDensity;
                float d; float2 id;
                FurClump(x, d, id);
                half lr = lerp(0.6, 1.0, id.x);                      // tutam basina boy farki
                half hn = h / lr;
                half strand = SAMPLE_TEXTURE2D(_FurNoise, sampler_FurNoise, x * (1.0 / 48.0)).r;   // ~5 kil / tutam eni
                half R = 0.66 * pow(saturate(1.0 - hn), 0.7) * _FurThin;
                // curume: kil tutam tutam dokulur
                // curume: kil dokulur (hair slip). Kabuklar yalniz son alt-meshi kaplar; kalirsa govdede duz bir dikis kalir,
                // bu yuzden rot ~0.6'ya kadar tumden erir ve tum govde ayni gurultulu curume rengini alir.
                if (rotK > 0.2h)
                {
                    half slip = (half)PrimalVNoise(input.rp * max(_SkinState.y, 1e-5) * (4.0 / max(_Decay.w, 0.5)));
                    R *= saturate(1.0h - smoothstep(0.2h, 0.6h, rotK) * (0.9h + 0.5h * (half)id.y + 0.6h * slip));
                }
                half dd = d + (strand - 0.5) * lerp(0.12, 0.42, saturate(hn));   // uc dagilir (sivri yaprak degil, kil)
                // piksel basina tutam (kisa eksen: siluette UV tek yonde hizla degisir, orada titresimli seyrelme olmasin)
                float fw = min(length(ddx(x)), length(ddy(x)));
                half edge = saturate((R - dd) / max(fw, 0.02) + 0.5);
                half cov = 1.0 - exp(-3.3 * R * R);                  // uzakta: tutam kapsama orani
                half a = lerp(edge, cov, saturate(fw * 1.6 - 0.5)) * step(hn, 1.0);
                // sabit esik (titresim yok): uzakta seyrek dis kabuklar tamamen kaybolur -> temiz, kumlanmayan siluet
                clip(a - 0.5);

                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                // kok koyu (derin kurk golgesi), uc acik; tutam ve kil basina hafif ton farki
                half3 baseC = tex.rgb * lerp(1.0 - _FurRootDark, 1.0 + _FurTipLight, saturate(hn * 1.1));
                baseC *= lerp(0.9, 1.08, id.y) * lerp(0.95, 1.04, strand);
                // tutam hacmi: merkez acik, kenar (komsu tutamla arasi) koyu -> yumusak, kabarik kil demetleri
                baseC *= lerp(1.0, lerp(0.74, 1.04, saturate(1.0 - dd / max(R, 0.05))), saturate(1.2 - fw * 2.0));
                half3 albedo = PrimalAlbedo(baseC);
                if (wMatt > 0.001h) albedo = lerp(albedo, albedo * 0.22h + dummyC * 0.95h, wMatt * 0.88h);      // yara rengi (taze kirmizi -> kuru kahve, ezik koyu) kila da gecer
                if (rotK > 0.001h) albedo = PrimalDecayColor(albedo, input.rp);
                half3 skin = half3(0, 0, 1);
                if (_UseMask > 0.5)
                {
                    skin = SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, input.uv).rgb;
                    skin.x = 0;                                                    // kil islak parlamaz
                    skin.z = lerp(skin.z, 1.0, h);                                 // uclar acikta
                }
                float3 n = normalize(input.normalWS);
                half3 col = PrimalShade(albedo, n, input.positionWS, input.positionCS, 0, 0, h, skin);
                col = MixFog(col, input.fogFactor);
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
