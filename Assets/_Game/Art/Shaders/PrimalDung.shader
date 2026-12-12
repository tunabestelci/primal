// Primal / Dung
// Diski: Graphics.RenderMeshPrimitives ile cizilir; ornek verisi _DungInst (StructuredBuffer, ornek basina 3 float4):
//   [0] = konum xyz, yon (radyan)   [1] = boy (m), dogum (oyun saati), tohum, tur   [2] = zemin normali xyz
// Yas = _PrimalDungNow - dogum (oyun saati). Gorunus yasla surekli degisir:
//   taze: koyu, islak parlak  ->  saatler: mat, koyu kabuk  ->  bir gun+: kuru, catlak, soluk gri  ->  ufalanip kaybolur.
// _Mode 1: ayni verilerle sinek surusu (yalnizca taze diskide).
Shader "Primal/Dung"
{
    Properties
    {
        _Mode ("Mod (0 diski, 1 sinek)", Float) = 0
        _DryColor ("Kuru Renk", Color) = (0.53, 0.5, 0.45, 1)
        _ShadowTint ("Shadow Tint", Color) = (0.62, 0.56, 0.9, 1)
        _Wrap ("Light Wrap", Range(0, 1)) = 0.25
        _AmbientStrength ("Ambient Strength", Range(0, 2)) = 1
        _RimColor ("Rim Color", Color) = (1, 0.92, 0.78, 1)
        _RimStrength ("Rim Strength", Range(0, 1)) = 0.15
        _WetGloss ("Islak Parlama", Range(0, 3)) = 1.4
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half _Mode;
            half4 _DryColor;
            half4 _ShadowTint;
            half _Wrap;
            half _AmbientStrength;
            half4 _RimColor;
            half _RimStrength;
            half _WetGloss;
        CBUFFER_END

        StructuredBuffer<float4> _DungInst;
        float _PrimalDungNow;

        float DHash(float3 p)
        {
            p = frac(p * 0.3183099 + 0.1);
            p *= 17.0;
            return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
        }

        float DNoise(float3 x)
        {
            float3 i = floor(x);
            float3 f = frac(x);
            f = f * f * (3.0 - 2.0 * f);
            return lerp(lerp(lerp(DHash(i + float3(0, 0, 0)), DHash(i + float3(1, 0, 0)), f.x),
                             lerp(DHash(i + float3(0, 1, 0)), DHash(i + float3(1, 1, 0)), f.x), f.y),
                        lerp(lerp(DHash(i + float3(0, 0, 1)), DHash(i + float3(1, 0, 1)), f.x),
                             lerp(DHash(i + float3(0, 1, 1)), DHash(i + float3(1, 1, 1)), f.x), f.y), f.z);
        }

        struct DungData
        {
            float3 positionWS;
            float3 normalWS;
            float3 localPos;
            float age;
            float seed;
            float size;
        };

        // Ornek verisinden dunya konumu. mode 0: diski, 1: sinek.
        DungData DungVertex(float3 posOS, float3 nrmOS, float2 uv, uint iid)
        {
            float4 A = _DungInst[iid * 3];
            float4 B = _DungInst[iid * 3 + 1];
            float4 C = _DungInst[iid * 3 + 2];
            DungData o;
            float size = B.x;
            float age = _PrimalDungNow - B.y;
            o.age = age; o.seed = B.z; o.size = size;
            o.localPos = posOS;
            float3 up = normalize(C.xyz + float3(0, 1e-4, 0));
            float3 f0 = float3(sin(A.w), 0, cos(A.w));
            float3 right = normalize(cross(up, f0));
            float3 fwd = cross(right, up);

            if (_Mode < 0.5)
            {
                // ufalanma: coker ve yayilir; kururken hafif buzulur
                float crumble = smoothstep(30.0, 46.0, age);
                float dry = smoothstep(12.0, 30.0, age);
                float3 v = posOS;
                v.y *= (1.0 - 0.45 * crumble) * (1.0 - 0.08 * dry);
                v.xz *= 1.0 + 0.12 * crumble - 0.04 * dry;
                o.positionWS = A.xyz + (right * v.x + up * v.y + fwd * v.z) * size;
                o.normalWS = normalize(right * nrmOS.x + up * nrmOS.y + fwd * nrmOS.z);
            }
            else
            {
                // sinekler: taze diskinin ustunde vizildar, diski kurudukca azalir
                float vis = smoothstep(0.03, 0.3, age) * (1.0 - smoothstep(2.5, 6.0, age));
                float idx = uv.x;
                float n = 2.0 + 4.0 * saturate(size * 2.0);
                float fv = saturate(vis * n - idx);
                float t = _Time.y * (1.0 + 0.13 * idx) + B.z * 40.0 + idx * 2.1;
                float dir = fmod(idx, 2.0) < 1.0 ? 1.0 : -1.0;
                float ang = t * 2.4 * dir;
                float r = 0.12 + size * 0.45;
                float3 off = float3(cos(ang) * r * (0.65 + 0.35 * sin(t * 1.3)),
                                    0.07 + size * 0.3 + 0.05 * sin(t * 4.1 + idx) + 0.03 * idx / 6.0,
                                    sin(ang * 1.17) * r);
                off += 0.012 * float3(sin(t * 23.0), sin(t * 19.0), cos(t * 21.0));
                // kanat cirpma: kanat vertexleri (y > 0.0035) titrer
                float3 v = posOS;
                v.y += step(0.0035, v.y) * abs(v.x) * sin(_Time.y * 90.0 + idx) * 0.6;
                float h = ang + dir * 1.5708;
                float cs = cos(h), sn = sin(h);
                v = float3(v.x * cs + v.z * sn, v.y, -v.x * sn + v.z * cs) * fv * 1.3;
                o.positionWS = A.xyz + off + v;
                o.normalWS = float3(0, 1, 0);
            }
            return o;
        }

        // Ufalanma (piksel atma): kurudukca delikler acilir, sonunda tamamen kaybolur
        void DungClip(float3 lp, float age, float seed)
        {
            float crumble = smoothstep(30.0, 46.0, age);
            if (crumble > 0.0)
            {
                float n = DNoise(lp * 8.0 + seed * 31.0);
                clip(n - crumble * 1.1 + 0.05);
            }
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                half4 color       : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float3 localPos   : TEXCOORD2;
                half4 color       : TEXCOORD3;
                float3 info       : TEXCOORD4;   // yas, tohum, boy
                half fogFactor    : TEXCOORD5;
            };

            Varyings Vert(Attributes input, uint iid : SV_InstanceID)
            {
                Varyings o = (Varyings)0;
                DungData d = DungVertex(input.positionOS.xyz, input.normalOS, input.uv, iid);
                o.positionWS = d.positionWS;
                o.positionCS = TransformWorldToHClip(d.positionWS);
                o.normalWS = d.normalWS;
                o.localPos = d.localPos;
                o.color = input.color;
                o.info = float3(d.age, d.seed, d.size);
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float age = input.info.x, seed = input.info.y;
                float3 positionWS = input.positionWS;
                float3 normalWS = normalize(input.normalWS);
                float3 viewDirWS = GetWorldSpaceNormalizeViewDir(positionWS);
                half3 albedo = input.color.rgb;
                half m = saturate(input.color.a);   // 1 = diski govdesi, 0 = kemik / kil / lif
                half wet = 0, dry = 0;

                if (_Mode < 0.5)
                {
                    DungClip(input.localPos, age, seed);
                    float3 lp = input.localPos * 9.0 + seed * 17.0;
                    wet = 1.0 - smoothstep(0.25, 3.0, age);
                    half crust = smoothstep(1.0, 8.0, age);
                    dry = smoothstep(12.0, 30.0, age);
                    half crumble = smoothstep(30.0, 46.0, age);
                    float n1 = DNoise(lp);
                    float n2 = DNoise(lp * 2.7 + 7.0);
                    // benekli yuzey
                    albedo *= 1.0 + (n1 - 0.5) * 0.3 * m;
                    // taze: islak, koyu ve hafif kizil-kahve
                    albedo = lerp(albedo, albedo * half3(0.62, 0.55, 0.5), wet * m);
                    // saatler: ust kabuk koyulasir (cikintilarda daha cok)
                    albedo *= lerp(1.0, 0.78 + 0.1 * n2, crust * (1.0 - dry) * m);
                    // bir gun+: kuru, soluk gri-bej; icindekiler de solar
                    half3 dryCol = _DryColor.rgb * (0.8 + 0.4 * n2);
                    albedo = lerp(albedo, dryCol, dry * (0.78 * m + 0.3 * (1.0 - m)));
                    // kuruma catlaklari
                    float cr = 1.0 - smoothstep(0.0, 0.045, abs(DNoise(lp * 0.9 + 3.0) - 0.5));
                    cr = max(cr, 1.0 - smoothstep(0.0, 0.03, abs(DNoise(lp * 2.1 + 11.0) - 0.5)));
                    albedo *= 1.0 - cr * smoothstep(8.0, 24.0, age) * 0.6 * m;
                    // ufalanirken toz rengi
                    albedo = lerp(albedo, _DryColor.rgb * 1.08, crumble * 0.5);
                }

                float4 shadowCoord = TransformWorldToShadowCoord(positionWS);
                half4 shadowMask = half4(1, 1, 1, 1);
                Light mainLight = GetMainLight(shadowCoord, positionWS, shadowMask);

                float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);
                half indirectAO = 1.0, directAO = 1.0;
                #if defined(_SCREEN_SPACE_OCCLUSION)
                    AmbientOcclusionFactor aoFactor = GetScreenSpaceAmbientOcclusion(screenUV);
                    indirectAO = aoFactor.indirectAmbientOcclusion;
                    directAO = aoFactor.directAmbientOcclusion;
                #endif

                half ndl = dot(normalWS, mainLight.direction);
                half wrapped = saturate((ndl + _Wrap) / (1.0 + _Wrap));
                half lit = wrapped * mainLight.shadowAttenuation * mainLight.distanceAttenuation * directAO;
                half3 ambient = SampleSH(normalWS) * _AmbientStrength * indirectAO;
                half3 tint = lerp(_ShadowTint.rgb, half3(1, 1, 1), lit);
                half3 lighting = ambient * tint + mainLight.color * lit;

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

                if (_Mode < 0.5)
                {
                    // islak parlama: keskin gunes yansimasi + gok yansimasi (taze diski)
                    half3 hv = normalize(mainLight.direction + viewDirWS);
                    half nh = saturate(dot(normalWS, hv));
                    half g = wet * m;
                    color += mainLight.color * (pow(nh, 70.0) * 1.6 + pow(nh, 14.0) * 0.12) * g * _WetGloss * mainLight.shadowAttenuation;
                    half fres = pow(1.0 - saturate(dot(normalWS, viewDirWS)), 4.0);
                    color += SampleSH(reflect(-viewDirWS, normalWS)) * fres * g * 0.5;
                    // kuru: hafif mat toz parlamasi yok; kenar isigi
                    color += _RimColor.rgb * mainLight.color * fres * _RimStrength * (0.35 + 0.65 * lit) * (0.4 + 0.6 * dry);
                }
                color = MixFog(color, input.fogFactor);
                return half4(color, 1.0);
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
            #pragma target 4.5
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 localPos : TEXCOORD0; float2 info : TEXCOORD1; };

            Varyings ShadowVert(Attributes input, uint iid : SV_InstanceID)
            {
                Varyings o;
                DungData d = DungVertex(input.positionOS.xyz, input.normalOS, input.uv, iid);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDirectionWS = normalize(_LightPosition - d.positionWS);
                #else
                    float3 lightDirectionWS = _LightDirection;
                #endif
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(d.positionWS, d.normalWS, lightDirectionWS));
                o.positionCS = ApplyShadowClamping(positionCS);
                o.localPos = d.localPos;
                o.info = float2(d.age, d.seed);
                return o;
            }

            half4 ShadowFrag(Varyings input) : SV_Target
            {
                DungClip(input.localPos, input.info.x, input.info.y);
                return 0;
            }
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
            #pragma target 4.5
            #pragma vertex DepthVert
            #pragma fragment DepthFrag

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 localPos : TEXCOORD0; float2 info : TEXCOORD1; };

            Varyings DepthVert(Attributes input, uint iid : SV_InstanceID)
            {
                Varyings o;
                DungData d = DungVertex(input.positionOS.xyz, input.normalOS, input.uv, iid);
                o.positionCS = TransformWorldToHClip(d.positionWS);
                o.localPos = d.localPos;
                o.info = float2(d.age, d.seed);
                return o;
            }

            half DepthFrag(Varyings input) : SV_Target
            {
                if (_Mode < 0.5) DungClip(input.localPos, input.info.x, input.info.y);
                return input.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex DNVert
            #pragma fragment DNFrag

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float3 localPos : TEXCOORD1; float2 info : TEXCOORD2; };

            Varyings DNVert(Attributes input, uint iid : SV_InstanceID)
            {
                Varyings o;
                DungData d = DungVertex(input.positionOS.xyz, input.normalOS, input.uv, iid);
                o.positionCS = TransformWorldToHClip(d.positionWS);
                o.normalWS = d.normalWS;
                o.localPos = d.localPos;
                o.info = float2(d.age, d.seed);
                return o;
            }

            half4 DNFrag(Varyings input) : SV_Target
            {
                if (_Mode < 0.5) DungClip(input.localPos, input.info.x, input.info.y);
                return half4(normalize(input.normalWS), 0.0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
