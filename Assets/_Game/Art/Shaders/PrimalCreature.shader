// Primal / Creature
// Hayvan govdesi: Blender'da pisirilmis desen dokusu (_BaseMap) + normal haritasi (pul, kirisik, kil),
// canli deri maskesi (_MaskMap: islak burun/dudak, isik geciren ince yerler, AO), sarilmis isik,
// golge sinirinda sicak saclim, gok/zemin ortam isigi, kurk halesi, vertex alfa = parlaklik (goz, boynuz, dis).
// Kil kilitleri (yele, etek, puskul) ayni meshte: uv1 (Sway) ile ruzgar + govde ataletinde salinir,
// uv2 (Strand) ile boyuna kil cizgisi alir. Kurk kabuklari: Primal/CreatureFur.
Shader "Primal/Creature"
{
    Properties
    {
        [MainColor] _BaseColor ("Base Color", Color) = (1,1,1,1)
        [MainTexture] _BaseMap ("Albedo (A = fur mask)", 2D) = "white" {}
        _UseTex ("Use Texture (0 = vertex color)", Range(0, 1)) = 0
        [Normal] _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Strength", Range(0, 2)) = 1
        _Saturation ("Saturation", Range(0, 2)) = 1.1
        [Normal] _DetailNormal ("Micro Detail Normal (tiled)", 2D) = "bump" {}
        _DetailTiling ("Micro Detail Tiling", Float) = 40
        _DetailStrength ("Micro Detail Strength", Range(0, 2)) = 0.5
        _Cavity ("Cavity Darkening", Range(0, 2)) = 0.6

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
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        LOD 300

        HLSLINCLUDE
        #include "PrimalCreatureCommon.hlsl"
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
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
                float4 tangentOS  : TANGENT;
                float2 uv         : TEXCOORD0;
                float2 uv1        : TEXCOORD1;
                float2 uv2        : TEXCOORD2;
                float4 rp         : TEXCOORD3;   // dinlenme konumu (yara / curume)
                half4 color       : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float4 tangentWS  : TEXCOORD2;
                float2 uv         : TEXCOORD3;
                half4 color       : TEXCOORD4;
                half fogFactor    : TEXCOORD5;
                float4 lock       : TEXCOORD6;   // x: kilit (0/1), y: t, z: cevre, w: faz
                float4 lockRaw    : TEXCOORD7;   // uv1, uv2 (catal kesimi)
                float3 rp         : TEXCOORD8;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS = PrimalCreaturePosWS2(input.positionOS.xyz, input.normalOS, input.uv1, input.rp);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.rp = input.rp.xyz;
                VertexNormalInputs nin = GetVertexNormalInputs(input.normalOS, input.tangentOS);
                o.normalWS = nin.normalWS;
                o.tangentWS = float4(nin.tangentWS, input.tangentOS.w * GetOddNegativeScale());
                o.uv = input.uv;
                o.color = input.color;
                float ph = floor(input.uv1.x);
                o.lock = float4(step(0.0001, input.uv1.y) * _LockData, saturate(input.uv1.x - ph), input.uv2.x, ph);
                o.lockRaw = float4(input.uv1, input.uv2);
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                PrimalLockClip(input.lockRaw.xy, input.lockRaw.zw);
                PrimalDecayClip(input.rp);
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                half gloss = saturate(input.color.a);
                half3 baseC = lerp(input.color.rgb, tex.rgb, _UseTex);
                // kurk altindaki deri: kurk kabuklari varken hafif koyu (kok golgesi)
                half furMask = tex.a * _UseTex * step(0.001, _FurLength);
                furMask *= 1.0h - smoothstep(0.2h, 0.6h, (half)_Decay.x);   // curumede kil dokulur: kok golgesi de gider (dikis olmasin)
                baseC *= lerp(1.0, 1.0 - _FurRootDark * 0.6, furMask);

                // kil kilidi: boyuna kil cizgileri (cevre boyunca sik, boyunca uzun) + kok koyu / uc acik
                half isLock = input.lock.x;
                if (isLock > 0.5)
                {
                    // _FurNoise.g: yumusak lekeler; cevre boyunca ~_StrandTiling*8 serit (tamsayi: dikissiz), boyunca cok uzatilmis
                    float2 suv = float2(input.lock.z * _StrandTiling + input.lock.w * 0.37, input.lock.y * 0.07 + input.lock.w * 0.21);
                    half s1 = SAMPLE_TEXTURE2D(_FurNoise, sampler_FurNoise, suv).g;
                    half s2 = SAMPLE_TEXTURE2D(_FurNoise, sampler_FurNoise, suv * float2(2.0, 1.6) + 0.5).g;
                    half strand = saturate((s1 * 0.6 + s2 * 0.4 - 0.5) * 1.8 + 0.5);
                    baseC *= lerp(1.0, lerp(0.74, 1.12, strand), _StrandStrength);
                    baseC *= lerp(0.86, 1.06, smoothstep(0.0, 0.6, input.lock.y));
                }
                half3 albedo = PrimalAlbedo(baseC);

                half3 skin = half3(0, 0, 1);
                if (_UseMask > 0.5)
                    skin = SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, input.uv).rgb;

                half bloodK = 0;    // taze kan / acik yara: isiklamasi ayri (asagida)
                float hgt = 0;      // yara kabartisi (m): dudak, delik, akan kanin kalinligi
                // yara / isirik / yara izi + curume (PrimalWounds); gozde/boynuzda (gloss) yok
                if (_SkinState.x > 0.5)
                {
                    half wet = 0, fc, mt;
                    PrimalWoundShadeG(input.rp, albedo, wet, fc, mt, gloss, gloss >= 0.3h ? 1.0h : 0.0h, hgt);   // sert koselerde yalniz goz cukuru
                    bloodK = saturate(wet) * (1.0h - saturate(_Decay.x * 3.0));
                }
                if (_Decay.x > 0.001) { albedo = PrimalDecayColor(albedo, input.rp); skin.x *= 1.0 - saturate(_Decay.x * 3.0); }

                float3 nG = normalize(input.normalWS);
                float3 n = nG;
                if (_UseTex > 0.5)
                {
                    half3 nTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, input.uv), _BumpScale);
                    // kovuk: normal haritasinin egimli bolgeleri (pul arasi oluklar, kirisikler) hafif koyulasir
                    half cav = saturate((1.0 - nTS.z) * 3.0);
                    albedo *= 1.0 - cav * _Cavity * 0.3;
                    // yakin planda gozenek/ince kirisik (doku cozunurlugunun otesinde); islak yerlerde puruzsuz
                    half dk = _DetailStrength * (1.0 - skin.x * 0.7) * (1.0 - isLock);
                    half3 dTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_DetailNormal, sampler_DetailNormal, input.uv * _DetailTiling), dk);
                    nTS = normalize(half3(nTS.xy + dTS.xy, nTS.z));
                    // UV alani sifir olan ucgenlerde (smart-project ada kenarindaki ince seritler) MikkTSpace teget
                    // vektoru 0 gelir: normalize(0) = NaN -> ada kenarlari boyunca gokyuzu renginde/siyah ince
                    // 'catlak' cizgileri (kaya ve hayvan govdesi). Teget normale dik yapilir, bozuksa yedek eksen.
                    float sgn = input.tangentWS.w < 0.0 ? -1.0 : 1.0;
                    float3 t = input.tangentWS.xyz - nG * dot(input.tangentWS.xyz, nG);
                    float tl = dot(t, t);
                    if (!(tl > 1e-10))
                    {
                        t = cross(nG, abs(nG.y) < 0.99 ? float3(0, 1, 0) : float3(1, 0, 0));
                        tl = dot(t, t);
                    }
                    t *= rsqrt(tl);
                    float3 b = sgn * cross(nG, t);
                    n = SafeNormalize(TransformTangentToWorld(nTS, half3x3(t, b, nG)));
                }
                if (_SkinState.x > 0.5)
                {
                    // yukseklikten normal (ekran turevi): yara ve kan gercek kabarti gibi isik alir
                    float3 dpx = ddx(input.positionWS), dpy = ddy(input.positionWS);
                    float3 r1 = cross(dpy, nG), r2 = cross(nG, dpx);
                    float det = dot(dpx, r1);
                    float3 gr = sign(det) * (ddx(hgt) * r1 + ddy(hgt) * r2);
                    float gl2 = length(gr) / max(abs(det), 1e-12);
                    n = normalize(n - gr / max(abs(det), 1e-12) * (0.8 / max(0.8, gl2)) * 0.8);
                }
                half skinSpec = _SkinSpec * (1.0 - furMask);
                half3 col = PrimalShade(albedo, n, input.positionWS, input.positionCS, gloss, skinSpec, isLock * 0.3, skin);
                if (bloodK > 0.003h)
                {
                    // PrimalBlood ile ayni isik: ortamin mavisi/yesili kana karismaz, parlama sicak ve yumusak
                    Light bl = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                    float3 bv = normalize(GetWorldSpaceViewDir(input.positionWS));
                    half3 lit = SampleSH(n) * 0.9h + bl.color * (half)saturate(dot(n, bl.direction) * 0.65 + 0.35) * lerp(0.25h, 1.0h, (half)bl.shadowAttenuation);
                    half3 bc = albedo * lerp(min(dot(lit, half3(0.3, 0.55, 0.15)), 1.25h).xxx, lit, 0.12h);
                    half bnh = (half)saturate(dot(normalize(n + nG), normalize(bl.direction + bv)));
                    half thick = (half)smoothstep(0.01, 0.12, albedo.r);          // karanlik delik dibi parlamaz
                    bc += bl.color * (pow(bnh, 26.0h) * 0.10h + pow(bnh, 150.0h) * 0.5h) * (half)bl.shadowAttenuation * half3(1.0, 0.92, 0.88) * thick;
                    bc += dot(SampleSH(reflect(-bv, n)), half3(0.3, 0.55, 0.15)) * (0.02h + 0.14h * (half)pow(1.0 - saturate(dot(n, bv)), 4.0)) * half3(1.0, 0.8, 0.78) * thick;
                    col = lerp(col, bc, bloodK);
                }
                col = MixFog(col, input.fogFactor);
                return half4(col, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv1 : TEXCOORD1; float2 uv2 : TEXCOORD2; float4 rp : TEXCOORD3; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float4 lockRaw : TEXCOORD0; float3 rp : TEXCOORD1; };

            Varyings ShadowVert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                float3 posWS = PrimalCreaturePosWS2(input.positionOS.xyz, input.normalOS, input.uv1, input.rp);
                float3 nWS = TransformObjectToWorldNormal(input.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 ld = normalize(_LightPosition - posWS);
                #else
                    float3 ld = _LightDirection;
                #endif
                o.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(posWS, nWS, ld)));
                o.lockRaw = float4(input.uv1, input.uv2);
                o.rp = input.rp.xyz;
                return o;
            }
            half4 ShadowFrag(Varyings input) : SV_Target { PrimalLockClip(input.lockRaw.xy, input.lockRaw.zw); PrimalDecayClip(input.rp); return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv1 : TEXCOORD1; float2 uv2 : TEXCOORD2; float4 rp : TEXCOORD3; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float4 lockRaw : TEXCOORD0; float3 rp : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            Varyings DepthVert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformWorldToHClip(PrimalCreaturePosWS2(input.positionOS.xyz, input.normalOS, input.uv1, input.rp));
                o.lockRaw = float4(input.uv1, input.uv2);
                o.rp = input.rp.xyz;
                return o;
            }
            half DepthFrag(Varyings input) : SV_Target { PrimalLockClip(input.lockRaw.xy, input.lockRaw.zw); PrimalDecayClip(input.rp); return input.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DNVert
            #pragma fragment DNFrag
            #pragma multi_compile_instancing
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv1 : TEXCOORD1; float2 uv2 : TEXCOORD2; float4 rp : TEXCOORD3; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float4 lockRaw : TEXCOORD1; float3 rp : TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };
            Varyings DNVert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformWorldToHClip(PrimalCreaturePosWS2(input.positionOS.xyz, input.normalOS, input.uv1, input.rp));
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.lockRaw = float4(input.uv1, input.uv2);
                o.rp = input.rp.xyz;
                return o;
            }
            half4 DNFrag(Varyings input) : SV_Target { PrimalLockClip(input.lockRaw.xy, input.lockRaw.zw); PrimalDecayClip(input.rp); return half4(normalize(input.normalWS), 0.0); }
            ENDHLSL
        }
    }
    FallBack Off
}
