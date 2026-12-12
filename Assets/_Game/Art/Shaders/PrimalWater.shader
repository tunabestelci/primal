// Primal / Water
// Stilize okyanus: derinlige gore renk (sig yerde turkuaz, acikta lacivert), kiyida kopuk bandi,
// hafif kirilma, yumusak dalgalar, gunes parlamasi ve ufukta gokyuzu yansimasi.
// Gerekli: URP asset'te Depth Texture ve Opaque Texture acik.
Shader "Primal/Water"
{
    Properties
    {
        _ShallowColor ("Shallow Color", Color) = (0.36, 0.86, 0.82, 1)
        _MidColor ("Mid Color", Color) = (0.12, 0.58, 0.72, 1)
        _DeepColor ("Deep Color", Color) = (0.05, 0.28, 0.52, 1)
        _DepthMid ("Depth Mid (m)", Float) = 2.5
        _DepthDeep ("Depth Deep (m)", Float) = 12
        _Clarity ("Shallow Clarity", Range(0, 1)) = 0.65
        _Refraction ("Refraction", Range(0, 0.1)) = 0.02

        [Header(Foam)]
        _FoamColor ("Foam Color", Color) = (1, 1, 1, 1)
        _FoamDistance ("Foam Distance (m)", Float) = 1.1
        _FoamNoiseScale ("Foam Noise Scale", Float) = 0.6
        _FoamSpeed ("Foam Speed", Float) = 0.6

        [Header(Waves)]
        _WaveAmp ("Wave Amplitude", Float) = 0.22
        _WaveLength ("Wave Length", Float) = 14
        _WaveSpeed ("Wave Speed", Float) = 1.1

        [Header(Light)]
        _HorizonColor ("Horizon Reflection", Color) = (0.80, 0.88, 0.93, 1)
        _FresnelPower ("Fresnel Power", Range(1, 10)) = 4
        _SpecSize ("Sun Spec Size", Range(16, 1024)) = 300
        _SpecStrength ("Sun Spec Strength", Range(0, 5)) = 1.6
        _SparkleScale ("Sparkle Scale", Float) = 2.2

        [Header(Shore)]
        _ShoreFade ("Shore Edge Fade (m)", Float) = 0.12
        _ShoreTint ("Shallow Bed Tint", Range(0, 1)) = 0.55

        [Header(River Flow)]
        [Toggle] _FlowMode ("Flow (nehir: uv0 = akis yonu * hiz, uv1.x = calkanti)", Float) = 0
        _FlowRippleScale ("Flow Ripple Scale", Float) = 0.45
        _FlowFoam ("Flow Foam", Range(0, 2)) = 0.8
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent-50" "RenderPipeline"="UniversalPipeline" }

        Pass
        {
            Name "WaterForward"
            Tags { "LightMode"="UniversalForward" }
            Blend One Zero
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor;
                half4 _MidColor;
                half4 _DeepColor;
                float _DepthMid;
                float _DepthDeep;
                half _Clarity;
                half _Refraction;
                half4 _FoamColor;
                float _FoamDistance;
                float _FoamNoiseScale;
                float _FoamSpeed;
                float _WaveAmp;
                float _WaveLength;
                float _WaveSpeed;
                half4 _HorizonColor;
                half _FresnelPower;
                half _SpecSize;
                half _SpecStrength;
                float _SparkleScale;
                float _ShoreFade;
                half _ShoreTint;
                half _FlowMode;
                float _FlowRippleScale;
                half _FlowFoam;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                float2 uv1        : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float4 screenPos  : TEXCOORD2;
                half fogFactor    : TEXCOORD3;
                float3 flow       : TEXCOORD4;   // xy = akis (m/s), z = calkanti
            };

            // --- gurultu
            float2 Hash22(float2 p)
            {
                p = float2(dot(p, float2(127.1, 311.7)), dot(p, float2(269.5, 183.3)));
                return -1.0 + 2.0 * frac(sin(p) * 43758.5453);
            }

            float GNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(dot(Hash22(i + float2(0, 0)), f - float2(0, 0)),
                                 dot(Hash22(i + float2(1, 0)), f - float2(1, 0)), u.x),
                            lerp(dot(Hash22(i + float2(0, 1)), f - float2(0, 1)),
                                 dot(Hash22(i + float2(1, 1)), f - float2(1, 1)), u.x), u.y);
            }

            // --- dalga: uc sinus toplami, analitik egim
            float3 Wave(float2 xz, out float3 normal)
            {
                float t = _Time.y * _WaveSpeed;
                float k = 6.2831853 / max(_WaveLength, 0.01);
                float2 d1 = normalize(float2(1.0, 0.35));
                float2 d2 = normalize(float2(-0.45, 1.0));
                float2 d3 = normalize(float2(0.7, -0.8));
                float p1 = dot(d1, xz) * k + t;
                float p2 = dot(d2, xz) * k * 1.37 + t * 1.21;
                float p3 = dot(d3, xz) * k * 2.11 + t * 1.63;
                float a1 = _WaveAmp, a2 = _WaveAmp * 0.6, a3 = _WaveAmp * 0.25;
                float h = sin(p1) * a1 + sin(p2) * a2 + sin(p3) * a3;
                float2 grad = d1 * cos(p1) * a1 * k + d2 * cos(p2) * a2 * k * 1.37 + d3 * cos(p3) * a3 * k * 2.11;
                normal = normalize(float3(-grad.x, 1.0, -grad.y));
                return float3(0, h, 0);
            }

            Varyings Vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                // dalgalar kiyiya yakin daha belirgin, uzakta sakin (performans ve gorunum)
                float dist = length(positionWS.xz - _WorldSpaceCameraPos.xz);
                float fade = saturate(1.0 - dist / 600.0);
                float3 n;
                positionWS += Wave(positionWS.xz, n) * fade;
                o.normalWS = normalize(lerp(float3(0, 1, 0), n, fade));
                o.positionWS = positionWS;
                o.positionCS = TransformWorldToHClip(positionWS);
                o.screenPos = ComputeScreenPos(o.positionCS);
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                o.flow = float3(input.uv * _FlowMode, input.uv1.x * _FlowMode);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 viewDir = GetWorldSpaceNormalizeViewDir(i.positionWS);
                float3 n = normalize(i.normalWS);

                // ince dalgacik normali
                float flowFoam = 0.0;
                if (_FlowMode > 0.5)
                {
                    // nehir: iki fazli akis haritasi (dalgaciklar akis yonunde suruklenir, atlama gorunmez)
                    float2 fl = i.flow.xy;
                    float t0 = frac(_Time.y * 0.22);
                    float t1 = frac(_Time.y * 0.22 + 0.5);
                    float wgt = abs(t0 * 2.0 - 1.0);           // t0 sifirlanirken faz 1 gorunur
                    float2 base = i.positionWS.xz * _FlowRippleScale;
                    float2 uA = base - fl * t0 * 4.5 * _FlowRippleScale;
                    float2 uB = base - fl * t1 * 4.5 * _FlowRippleScale + 0.37;
                    float2 rA = float2(GNoise(uA * 2.0), GNoise(uA * 2.0 + 11.7)) + float2(GNoise(uA * 4.7 + 3.1), GNoise(uA * 4.7 + 8.3)) * 0.5;
                    float2 rB = float2(GNoise(uB * 2.0), GNoise(uB * 2.0 + 11.7)) + float2(GNoise(uB * 4.7 + 3.1), GNoise(uB * 4.7 + 8.3)) * 0.5;
                    float2 r = lerp(rA, rB, wgt);
                    float spd = length(fl);
                    n = normalize(n + float3(r.x, 0, r.y) * (0.1 + 0.12 * saturate(spd)));
                    // akista surulen kopuk lekeleri (calkantili yerde daha cok)
                    float fA = GNoise(uA * 1.3 + 40.0) * 0.5 + 0.5;
                    float fB = GNoise(uB * 1.3 + 40.0) * 0.5 + 0.5;
                    float fm = lerp(fA, fB, wgt);
                    flowFoam = smoothstep(0.78 - i.flow.z * 0.3, 0.86 - i.flow.z * 0.3, fm) * _FlowFoam * saturate(0.25 + i.flow.z);
                }
                else
                {
                    float2 uvN = i.positionWS.xz * 0.35;
                    float tt = _Time.y * 0.6;
                    float nx = GNoise(uvN + float2(tt, tt * 0.7)) + GNoise(uvN * 2.3 - float2(tt * 0.8, -tt));
                    float nz = GNoise(uvN + float2(-tt * 0.6, tt) + 17.3) + GNoise(uvN * 2.1 + float2(tt, tt * 0.4) + 5.1);
                    n = normalize(n + float3(nx, 0, nz) * 0.12);
                }

                float2 screenUV = i.screenPos.xy / i.screenPos.w;

                // derinlik farki (gorus yonunde su kalinligi)
                float sceneRaw = SampleSceneDepth(screenUV);
                float sceneEye = LinearEyeDepth(sceneRaw, _ZBufferParams);
                float waterEye = i.screenPos.w;
                float depth = max(0.0, sceneEye - waterEye);
                // dikey derinlik (kopuk ve kiyi kenari icin): yatik bakista bant genislemesin
                float3 sceneWS = ComputeWorldSpacePosition(screenUV, sceneRaw, UNITY_MATRIX_I_VP);
                float vdepth = max(0.0, i.positionWS.y - sceneWS.y);
                if (sceneRaw == UNITY_RAW_FAR_CLIP_VALUE) vdepth = 100.0;

                // kirilma: sig yerlerde dibin hafif dalgali gorunmesi
                float2 refrUV = screenUV + n.xz * _Refraction * saturate(depth * 0.5);
                float refrRaw = SampleSceneDepth(refrUV);
                if (LinearEyeDepth(refrRaw, _ZBufferParams) < waterEye) refrUV = screenUV; // onde kalan nesneleri kirma
                half3 scene = SampleSceneColor(refrUV);

                half dMid = saturate(depth / max(_DepthMid, 0.01));
                half dDeep = saturate(depth / max(_DepthDeep, 0.01));
                half3 waterCol = lerp(_ShallowColor.rgb, _MidColor.rgb, dMid);
                waterCol = lerp(waterCol, _DeepColor.rgb, dDeep);

                // isik
                float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                Light sun = GetMainLight(shadowCoord);
                half shadow = lerp(0.6, 1.0, sun.shadowAttenuation);
                half ndl = saturate(dot(n, sun.direction) * 0.5 + 0.5);
                half3 ambient = SampleSH(float3(0, 1, 0));
                half3 lit = waterCol * (ambient * 0.55 + sun.color * ndl * 0.65 * shadow);

                // sig yerde dip gorunsun (suyun altindaki zemin hafif renklenir ve kararir: kuru kumdan ayrilsin)
                half seeThrough = (1.0 - dMid) * _Clarity;
                half3 bed = scene * lerp(half3(1, 1, 1), _ShallowColor.rgb * 1.1, _ShoreTint) * 0.92;
                half3 col = lerp(lit, bed, seeThrough);

                // ufukta gokyuzu yansimasi
                half fres = pow(1.0 - saturate(dot(n, viewDir)), _FresnelPower);
                col = lerp(col, _HorizonColor.rgb * (0.75 + 0.25 * shadow), fres * 0.75);

                // gunes parlamasi + pirilti
                float3 h = normalize(sun.direction + viewDir);
                half spec = pow(saturate(dot(n, h)), _SpecSize) * _SpecStrength;
                half sparkle = step(0.86, GNoise(i.positionWS.xz * _SparkleScale + _Time.y * 1.3) * 0.5 + 0.5)
                             * pow(saturate(dot(n, h)), 48.0) * 2.0;
                col += sun.color * (spec + sparkle) * sun.shadowAttenuation;

                // kopuk: kiyi bandi + kirik dalgalanan cizgi (dikey derinlikle: her acida ayni genislik)
                float fn = GNoise(i.positionWS.xz * _FoamNoiseScale + float2(_Time.y * _FoamSpeed, 0)) * 0.5 + 0.5;
                float edge = saturate(vdepth / max(_FoamDistance, 0.01));
                // dantel kopuk: kiyida ince surekli cizgi, disinda delikli/kirik kopuk ag (duz beyaz serit degil)
                float fn2 = GNoise(i.positionWS.xz * _FoamNoiseScale * 3.7 - float2(0, _Time.y * _FoamSpeed * 0.8)) * 0.5 + 0.5;
                float lace = fn * 0.55 + fn2 * 0.45;
                float rim = smoothstep(0.16, 0.08, edge);
                float foamBand = smoothstep(lace * 0.85 + 0.06, lace * 0.85 - 0.02, edge) * smoothstep(0.42, 0.55, fn2 + (1.0 - edge) * 0.35);
                float pulse = frac(edge * 1.6 - _Time.y * 0.35);
                float foamLine = smoothstep(0.8, 0.86, pulse) * step(edge, 0.95) * step(0.45, lace);
                float foam = saturate(max(rim, foamBand) + foamLine * 0.7 + flowFoam);
                col = lerp(col, _FoamColor.rgb * (ambient * 0.4 + sun.color * 0.75 * shadow), foam * 0.92);

                // kiyi cizgisi: suyun bittigi yerde sert kesik yerine birkac cm'de islak zemine karis
                half shore = saturate(vdepth / max(_ShoreFade, 0.001));
                col = lerp(scene * 0.85, col, shore);

                col = MixFog(col, i.fogFactor);
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
