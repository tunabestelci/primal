// Primal/Ice: buz (donmus gol, buzul, buz bloklari, deniz buzu). Opak, parlak, hafif catlakli; ust yuzeylerde kar.
// Vertex rengi: rgb = ton carpani, a = kiyi kiragisi (beyaz kenar).
Shader "Primal/Ice"
{
    Properties
    {
        _IceColor ("Ice (acik)", Color) = (0.55, 0.8, 0.9, 1)
        _DeepColor ("Ice (derin)", Color) = (0.12, 0.36, 0.52, 1)
        _SnowColor ("Kar", Color) = (0.92, 0.95, 0.98, 1)
        _SnowCover ("Kar ortusu", Range(0, 1)) = 0.4
        _CrackStrength ("Catlak", Range(0, 1)) = 0.5
        _Detail ("Yuzey gurultusu (0 = sade)", Range(0, 1)) = 1
        _CrackScale ("Catlak olcegi (1/m)", Float) = 0.45
        _SpecStrength ("Gunes parlamasi", Range(0, 4)) = 1.4
        _SpecPower ("Parlama keskinligi", Range(16, 1024)) = 260
        _FresnelColor ("Yansima (ufuk)", Color) = (0.8, 0.9, 0.97, 1)
        _FresnelStrength ("Yansima gucu", Range(0, 1)) = 0.45
        _ShadowTint ("Golge tonu", Color) = (0.7, 0.78, 0.95, 1)
        _Wrap ("Isik sarma", Range(0, 1)) = 0.3
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        LOD 300

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _IceColor, _DeepColor, _SnowColor, _FresnelColor, _ShadowTint;
            half _SnowCover, _Detail, _CrackStrength, _CrackScale, _SpecStrength, _SpecPower, _FresnelStrength, _Wrap;
        CBUFFER_END

        float IceHash(float2 p)
        {
            p = p - floor(p / 289.0) * 289.0;
            float3 p3 = frac(float3(p.xyx) * 0.1031);
            p3 += dot(p3, p3.yzx + 33.33);
            return frac((p3.x + p3.y) * p3.z);
        }
        float2 IceHash2(float2 p) { return float2(IceHash(p), IceHash(p + 17.31)); }
        float IceNoise(float2 p)
        {
            float2 i = floor(p), f = frac(p);
            f = f * f * (3.0 - 2.0 * f);
            return lerp(lerp(IceHash(i), IceHash(i + float2(1, 0)), f.x), lerp(IceHash(i + float2(0, 1)), IceHash(i + float2(1, 1)), f.x), f.y);
        }
        // Voronoi kenar uzakligi (F2 - F1): ince catlak cizgileri
        float IceCrack(float2 p)
        {
            float2 i = floor(p), f = frac(p);
            float f1 = 8.0, f2 = 8.0;
            [unroll] for (int y = -1; y <= 1; y++)
            [unroll] for (int x = -1; x <= 1; x++)
            {
                float2 g = float2(x, y);
                float2 o = IceHash2(i + g);
                float d = length(g + o - f);
                if (d < f1) { f2 = f1; f1 = d; } else if (d < f2) f2 = d;
            }
            return f2 - f1;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                half4 color : TEXCOORD2;
                half fogFactor : TEXCOORD3;
                float2 uv : TEXCOORD4;   // x = kar birikintisi (kenar / taban), y = 1: buz sivrisi (kristal)
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.color = v.color;
                o.uv = v.uv;
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float3 wp = i.positionWS;
                float3 n = normalize(i.normalWS);
                float3 v = GetWorldSpaceNormalizeViewDir(wp);
                float dist = length(_WorldSpaceCameraPos.xyz - wp);
                half spire = saturate(i.uv.y);
                half drift = saturate(max(i.color.a, i.uv.x));   // kiyi / taban: kar burada birikir
                // yuzey duzlemi: ust yuzeyde xz, yanda dikey duzlem
                float2 uvp = abs(n.y) > 0.6 ? wp.xz : (abs(n.x) > abs(n.z) ? wp.zy : wp.xy);

                // buz govdesi: berrak koyu bolgeler + sutlu kabarcikli lekeler
                float milky = IceNoise(uvp * 0.18) * 0.6 + IceNoise(uvp * 0.7 + 5.0) * 0.4;
                milky = lerp(0.62, milky, _Detail);
                half3 ice = lerp(_DeepColor.rgb, _IceColor.rgb, smoothstep(0.25, 0.8, milky));
                // kiyiya dogru sig buz: acik, sutlu turkuaz (koyu mavi gol ortasi kenarda karla birlesir)
                ice = lerp(ice, lerp(_IceColor.rgb, half3(0.86, 0.94, 0.98), 0.35), smoothstep(0.15, 0.85, drift) * 0.7);
                // yan yuzeylerde derin mavi (buz falezi), dikey seritler
                float side = 1.0 - saturate(n.y * 1.4);
                float streak = IceNoise(float2(uvp.x * 1.3, uvp.y * 0.12));
                ice = lerp(ice, lerp(_DeepColor.rgb * 1.15, _IceColor.rgb * 0.9, streak), side * 0.75);
                // kristal sivri: yuzey basina ton farki + icten mavi, kenarlarda beyazimsi
                ice = lerp(ice, lerp(_DeepColor.rgb * 1.25, _IceColor.rgb * 1.05, streak * 0.6 + milky * 0.4), spire * 0.6);
                ice *= i.color.rgb;

                // catlaklar: iki olcek, uzakta soner (sivrilerde yok)
                float cfade = saturate(1.0 - dist / 160.0) * (1.0 - spire);
                float c1 = IceCrack(uvp * _CrackScale + 3.7);
                float c2 = IceCrack(uvp * _CrackScale * 3.1 + 11.0);
                half crack = (1.0 - smoothstep(0.0, 0.05, c1)) * 0.8 + (1.0 - smoothstep(0.0, 0.035, c2)) * 0.45;
                half crackShadow = (1.0 - smoothstep(0.03, 0.12, c1)) * 0.25;
                ice = lerp(ice, ice * 0.7, crackShadow * _CrackStrength * cfade);
                ice = lerp(ice, half3(0.9, 0.96, 1.0), saturate(crack) * _CrackStrength * cfade * 0.7);

                // kar: ruzgarla suruklenmis uzun dil / seritler (yuvarlak leke degil), kenardan buzun ustune tasar
                float2 wd = float2(wp.x * 0.8 + wp.z * 0.6, wp.z * 0.8 - wp.x * 0.6);   // ruzgar ekseni
                float tongue = IceNoise(float2(wd.x * 0.025, wd.y * 0.11) + 31.0);
                float sn = tongue * 0.55 + IceNoise(wp.xz * 0.5) * 0.28 + IceNoise(wp.xz * 2.1) * 0.17;
                sn = lerp(0.5, sn, 0.35 + 0.65 * _Detail);
                float up = n.y - 1.0;
                float sv = sn * 0.8 + _SnowCover - 0.38 + up * 1.5 + drift * 0.75 + (tongue - 0.5) * drift * 0.5;
                sv -= spire * 0.12;
                half snow = smoothstep(0.5, 0.64, sv);
                // ince kar tozu: altindan mavi buz goruner (kalin kar ile ciplak buz arasinda yumusak kusak)
                half dust = smoothstep(0.3, 0.52, sv + (IceNoise(wp.xz * 1.3 + 7.0) - 0.5) * 0.12) * (1.0 - snow);
                half3 snowC = _SnowColor.rgb * (0.96 + 0.06 * IceNoise(wp.xz * 0.9));
                half3 albedo = lerp(ice, lerp(ice, snowC, 0.55) * half3(0.97, 1.0, 1.02), dust * saturate(n.y * 1.5));
                // sikismis kiragi kenari: tam kiyida mavimsi beyaz, kirik kenarli
                half rim = smoothstep(0.72, 0.92, drift + (IceNoise(wp.xz * 0.7 + 3.0) - 0.5) * 0.35) * (1.0 - spire);
                albedo = lerp(albedo, half3(0.8, 0.88, 0.93), rim * 0.65 * (1.0 - snow));
                // kar golgesi: kalin karin kenarinda hafif mavi oyuk
                albedo = lerp(albedo, snowC, snow);
                albedo *= lerp(1.0, 0.93, snow * (1.0 - smoothstep(0.64, 0.8, sv)));
                snow = max(snow, dust * 0.5);

                float4 shadowCoord = TransformWorldToShadowCoord(wp);
                Light mainLight = GetMainLight(shadowCoord);
                half ao = 1.0;
                #if defined(_SCREEN_SPACE_OCCLUSION)
                    AmbientOcclusionFactor aoF = GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.positionCS));
                    ao = aoF.indirectAmbientOcclusion;
                #endif
                half ndl = dot(n, mainLight.direction);
                half lit = saturate((ndl + _Wrap) / (1.0 + _Wrap)) * mainLight.shadowAttenuation;
                half3 ambient = SampleSH(n) * ao;
                half3 col = albedo * (ambient * lerp(_ShadowTint.rgb, 1.0, lit) + mainLight.color * lit);
                // alt yuzey sacilmasi: gunese karsi buz parlar (sivrilerde guclu: isik icinden gecer)
                half back = pow(saturate(dot(v, -mainLight.direction)), 3.0) * max(side, spire);
                col += _IceColor.rgb * mainLight.color * back * (0.35 + spire * 0.5) * (1.0 - snow);
                // ic parilti: golgede bile buz camsi mavi kalir
                col += _IceColor.rgb * ambient * spire * 0.18 * (1.0 - snow);
                // yansima + gunes parlamasi (karda daha az)
                half fres = pow(1.0 - saturate(dot(n, v)), 4.0);
                col = lerp(col, _FresnelColor.rgb * (ambient + mainLight.color * 0.35), fres * (_FresnelStrength + spire * 0.25) * (1.0 - snow * 0.7));
                half3 h = normalize(mainLight.direction + v);
                half spec = pow(saturate(dot(n, h)), _SpecPower) * (_SpecStrength + spire * 1.5);
                // kar kristalleri: yakinda kucuk pirilti
                float glint = step(0.985, IceHash(floor(wp.xz * 9.0))) * snow * saturate(1.0 - dist / 30.0);
                col += mainLight.color * (spec * (1.0 - snow * 0.85) + glint * 0.8) * mainLight.shadowAttenuation;
                col = MixFog(col, i.fogFactor);
                return half4(col, 1);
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
            #pragma vertex SV
            #pragma fragment SF
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection; float3 _LightPosition;
            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float4 SV(A v) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(v);
                float3 p = TransformObjectToWorld(v.positionOS.xyz);
                float3 nn = TransformObjectToWorldNormal(v.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 ld = normalize(_LightPosition - p);
                #else
                    float3 ld = _LightDirection;
                #endif
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(p, nn, ld)));
            }
            half4 SF() : SV_Target { return 0; }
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
            #pragma vertex DV
            #pragma fragment DF
            #pragma multi_compile_instancing
            struct A { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float4 DV(A v) : SV_POSITION { UNITY_SETUP_INSTANCE_ID(v); return TransformObjectToHClip(v.positionOS.xyz); }
            half DF() : SV_Target { return 0; }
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
            #pragma vertex NV
            #pragma fragment NF
            #pragma multi_compile_instancing
            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; };
            V NV(A v) { UNITY_SETUP_INSTANCE_ID(v); V o; o.positionCS = TransformObjectToHClip(v.positionOS.xyz); o.normalWS = TransformObjectToWorldNormal(v.normalOS); return o; }
            half4 NF(V i) : SV_Target { return half4(NormalizeNormalPerPixel(i.normalWS), 0.0); }
            ENDHLSL
        }
    }
    FallBack Off
}
