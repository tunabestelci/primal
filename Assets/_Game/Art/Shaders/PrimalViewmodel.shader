// Primal / Viewmodel
// Birinci sahis eller + eldeki mizrak. Primal/Creature ile ayni isik dili (sarilmis isik, sicak saclim,
// gok/zemin ortami, yumusak kenar isigi) ama:
//  * Derinlik sikistirma: kirpma uzayi z degeri yakin duzleme dogru sikistirilir (_VMDepth),
//    boylece eller/mizrak duvara, kayaya, cimene girmez; dunya isigini ve golgesini yine alir.
//  * Sabit viewmodel FOV: _PrimalVMFovScale (global, PrimalSpearThrower yazar) = tan(kameraFov/2) / tan(vmFov/2).
//    Kamera FOV'u kosarken/gerilirken degisse de eller ayni boyda ve bozulmadan gorunur. 0 ise kapali.
//  * DepthOnly / DepthNormals / ShadowCaster gecisi yok: SSAO ve golge haritasi elleri gormez
//    (ellerin etrafinda AO halesi olusmaz, kamerada kendi golgesi dusmez).
Shader "Primal/Viewmodel"
{
    Properties
    {
        [MainColor] _BaseColor ("Base Color", Color) = (1,1,1,1)
        [MainTexture] _BaseMap ("Albedo", 2D) = "white" {}
        _UseTex ("Use Texture (0 = vertex color)", Range(0, 1)) = 1
        [Normal] _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Strength", Range(0, 2)) = 1
        _Saturation ("Saturation", Range(0, 2)) = 1.05
        _Wrap ("Light Wrap", Range(0, 1)) = 0.5
        _ShadowTint ("Shadow Tint", Color) = (0.72, 0.62, 0.78, 1)
        _ScatterColor ("Skin Scatter", Color) = (1, 0.42, 0.25, 1)
        _Scatter ("Scatter Strength", Range(0, 1)) = 0.45
        _AmbientStrength ("Ambient Strength", Range(0, 2)) = 1.1
        _GroundBounce ("Ground Bounce", Color) = (0.55, 0.45, 0.3, 1)
        _OcclusionStrength ("SSAO Strength", Range(0, 1)) = 0.15
        _RimColor ("Rim Color", Color) = (1, 0.9, 0.78, 1)
        _RimPower ("Rim Power", Range(1, 8)) = 3.2
        _RimStrength ("Rim Strength", Range(0, 1)) = 0.25
        _SpecStrength ("Specular", Range(0, 2)) = 0.35
        _Gloss ("Glossiness", Range(0, 1)) = 0.25
        _ShadowStrength ("Received Shadow Strength", Range(0, 1)) = 0.75
        _VMDepth ("Viewmodel Depth Squash", Range(0.01, 1)) = 0.12
        _VColContrast ("Vertex Color Contrast (spear)", Range(0, 1.5)) = 1
        _VColMidLum ("Vertex Color Mid Luminance", Range(0, 1)) = 0.35
        _BackShade ("Back Face Shade (inside of sleeves)", Range(0, 1)) = 0.45
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry+10" }
        LOD 300

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half _UseTex;
                half _BumpScale;
                half _Saturation;
                half _Wrap;
                half4 _ShadowTint;
                half4 _ScatterColor;
                half _Scatter;
                half _AmbientStrength;
                half4 _GroundBounce;
                half _OcclusionStrength;
                half4 _RimColor;
                half _RimPower;
                half _RimStrength;
                half _SpecStrength;
                half _Gloss;
                half _ShadowStrength;
                float _VMDepth;
                half _VColContrast;
                half _VColMidLum;
                half _BackShade;
            CBUFFER_END

            float _PrimalVMFovScale;   // global (malzeme disi)
            float4 _PrimalShaftA, _PrimalShaftAxis, _PrimalShaftBend;   // sap esnemesi: tutus noktasi (w = miktar), eksen, yon
            float4 _PrimalVMWorld;     // x: bicak, y: el -> 1 = gercek derinlik (kasaplikta bicak ete girer)

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT;
                float2 uv         : TEXCOORD0;
                half4 color       : COLOR;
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
            };

            float VMDepthK() { return lerp(_VMDepth, 1.0, _UseTex < 0.5 ? _PrimalVMWorld.x : _PrimalVMWorld.y); }

            float4 SquashDepth(float4 cs)
            {
            #if UNITY_REVERSED_Z
                cs.z = cs.w - (cs.w - cs.z) * VMDepthK();
            #else
                cs.z = -cs.w + (cs.z + cs.w) * VMDepthK();
            #endif
                return cs;
            }

            Varyings Vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                o.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                if (_UseTex < 0.5 && abs(_PrimalShaftA.w) > 1e-5)
                {
                    float st = dot(o.positionWS - _PrimalShaftA.xyz, _PrimalShaftAxis.xyz);
                    o.positionWS += _PrimalShaftBend.xyz * (_PrimalShaftA.w * st * st);
                }
                float4 cs = TransformWorldToHClip(o.positionWS);
                o.fogFactor = ComputeFogFactor(cs.z);
                // sabit viewmodel FOV: xy'yi kamera merkezine gore olcekle (yalniz perspektif kamerada)
                float fovK = (_PrimalVMFovScale > 0.01 && unity_OrthoParams.w < 0.5) ? _PrimalVMFovScale : 1.0;
                cs.xy *= fovK;
                o.positionCS = SquashDepth(cs);
                VertexNormalInputs nin = GetVertexNormalInputs(input.normalOS, input.tangentOS);
                o.normalWS = nin.normalWS;
                o.tangentWS = float4(nin.tangentWS, input.tangentOS.w * GetOddNegativeScale());
                o.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                o.color = input.color;
                return o;
            }

            half WrapL(half ndl) { return saturate((ndl + _Wrap) / (1.0 + _Wrap)); }

            half4 Frag(Varyings input, bool isFront : SV_IsFrontFace) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                half3 baseC = lerp(input.color.rgb, tex.rgb, _UseTex);
                half lum = dot(baseC, half3(0.299, 0.587, 0.114));
                // round 15c: vertex renkli mizrakta (sargi seritleri) parlaklik kontrasti yumusatilir, renk tonu kalir
                if (_UseTex < 0.5)
                {
                    half lum2 = lerp(_VColMidLum, lum, _VColContrast);
                    baseC *= lum2 / max(lum, 0.02);
                    lum = lum2;
                }
                half3 albedo = max(0, lerp(lum.xxx, baseC, _Saturation)) * _BaseColor.rgb;

                // round 15c: Cull Off - acik kenarli kabuklarin (bileklik, kol sonu) ici gorunmez delik yerine koyu ic yuz olur
                float3 nG = normalize(input.normalWS) * (isFront ? 1.0 : -1.0);
                if (!isFront) albedo *= _BackShade;
                float3 n = nG;
                if (_UseTex > 0.5)
                {
                    half3 nTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, input.uv), _BumpScale);
                    float3 t = normalize(input.tangentWS.xyz);
                    float3 b = input.tangentWS.w * cross(nG, t);
                    n = normalize(TransformTangentToWorld(nTS, half3x3(t, b, nG)));
                }

                float3 posWS = input.positionWS;
                float3 v = GetWorldSpaceNormalizeViewDir(posWS);
                float4 shadowCoord = TransformWorldToShadowCoord(posWS);
                half4 shadowMask = half4(1, 1, 1, 1);
                Light L = GetMainLight(shadowCoord, posWS, shadowMask);
                float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);
                half indirectAO = 1.0;
                #if defined(_SCREEN_SPACE_OCCLUSION)
                    AmbientOcclusionFactor ao = GetScreenSpaceAmbientOcclusion(screenUV);
                    indirectAO = lerp(1.0, ao.indirectAmbientOcclusion, _OcclusionStrength);
                #endif

                half ndl = dot(n, L.direction);
                half shadow = lerp(1.0, L.shadowAttenuation, _ShadowStrength) * L.distanceAttenuation;
                half lit = WrapL(ndl) * shadow;
                half term = saturate(1.0 - abs(ndl * 1.6 - 0.15)) * _Scatter * lerp(0.4, 1.0, shadow);
                half3 sky = SampleSH(n) * _AmbientStrength;
                half down = saturate(-n.y * 0.5 + 0.5);
                half3 amb = lerp(sky, sky * 0.6 + _GroundBounce.rgb * 0.5, down * down) * indirectAO;
                half3 tint = lerp(_ShadowTint.rgb, half3(1, 1, 1), lit);
                half3 lighting = amb * tint + L.color * (lit + term * _ScatterColor.rgb);

                #if defined(_ADDITIONAL_LIGHTS)
                    uint cnt = GetAdditionalLightsCount();
                    InputData inputData = (InputData)0;
                    inputData.positionWS = posWS;
                    inputData.normalWS = n;
                    inputData.viewDirectionWS = v;
                    inputData.shadowCoord = shadowCoord;
                    inputData.normalizedScreenSpaceUV = screenUV;
                    #if USE_CLUSTER_LIGHT_LOOP
                    [loop] for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIndex++)
                    {
                        Light dl = GetAdditionalLight(lightIndex, posWS, shadowMask);
                        lighting += dl.color * WrapL(dot(n, dl.direction)) * dl.distanceAttenuation * dl.shadowAttenuation;
                    }
                    #endif
                    LIGHT_LOOP_BEGIN(cnt)
                        Light al = GetAdditionalLight(lightIndex, posWS, shadowMask);
                        lighting += al.color * WrapL(dot(n, al.direction)) * al.distanceAttenuation * al.shadowAttenuation;
                    LIGHT_LOOP_END
                #endif

                half3 col = albedo * lighting;
                half nv = saturate(dot(n, v));
                half fres = pow(1.0 - nv, _RimPower);
                col += _RimColor.rgb * L.color * fres * _RimStrength * (0.35 + 0.65 * lit);
                float3 h = normalize(L.direction + v);
                half spec = pow(saturate(dot(n, h)), lerp(8.0, 64.0, _Gloss)) * _SpecStrength * _Gloss;
                col += L.color * spec * shadow;
                col = MixFog(col, input.fogFactor);
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
