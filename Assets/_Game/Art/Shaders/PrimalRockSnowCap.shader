// Kaya kar ortusu (bugs, round12): tundra kayalarinin ustune ayni mesh ile ikinci bir katman olarak cizilir.
// Yalniz yukari bakan yuzeylerde (dunya normali.y + gurultu) kar kalir, gerisi kesilir (clip). Vertex normal boyunca
// biraz disari itilir (z-fighting yok, kar kalinligi). Kaya malzemesine (PrimalCreature) dokunmaz.
Shader "Primal/RockSnowCap"
{
    Properties
    {
        _SnowColor ("Kar Rengi", Color) = (0.9, 0.93, 0.97, 1)
        _ShadowTint ("Golge Tonu", Color) = (0.62, 0.72, 0.9, 1)
        _Amount ("Kar Miktari", Range(0, 1)) = 0.6
        _Offset ("Kalinlik (m, olcekli)", Range(0, 0.2)) = 0.03
        _NoiseScale ("Gurultu Olcegi", Float) = 1.7
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry+1" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _SnowColor;
            half4 _ShadowTint;
            half _Amount;
            half _Offset;
            float _NoiseScale;
        CBUFFER_END

        float SnowHash(float2 p)
        {
            p = p - floor(p / 289.0) * 289.0;
            float3 p3 = frac(float3(p.xyx) * 0.1031);
            p3 += dot(p3, p3.yzx + 33.33);
            return frac((p3.x + p3.y) * p3.z);
        }
        float SnowNoise(float2 p)
        {
            float2 i = floor(p), f = frac(p);
            f = f * f * (3.0 - 2.0 * f);
            return lerp(lerp(SnowHash(i), SnowHash(i + float2(1, 0)), f.x), lerp(SnowHash(i + float2(0, 1)), SnowHash(i + float2(1, 1)), f.x), f.y);
        }
        // kar agirligi: ust yuzeyler; kenarda dalgali sinir
        half SnowMask(float3 posWS, float3 nWS)
        {
            float n = SnowNoise(posWS.xz * _NoiseScale) * 0.6 + SnowNoise(posWS.xz * _NoiseScale * 3.1 + 17.0) * 0.4;
            return smoothstep(0.5, 0.62, nWS.y + (n - 0.5) * 0.5 + (_Amount - 0.5) * 0.8);
        }
        float3 SnowPos(float3 posOS, float3 nOS)
        {
            float3 nW = TransformObjectToWorldNormal(nOS);
            return TransformObjectToWorld(posOS) + nW * _Offset;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; half fog : TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings Vert(Attributes i)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 p = SnowPos(i.positionOS.xyz, i.normalOS);
                o.positionWS = p;
                o.positionCS = TransformWorldToHClip(p);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                half m = SnowMask(i.positionWS, n);
                clip(m - 0.5);
                float4 sc = TransformWorldToShadowCoord(i.positionWS);
                Light L = GetMainLight(sc);
                half ndl = saturate(dot(n, L.direction) * 0.6 + 0.4);
                half sh = L.shadowAttenuation;
                half3 amb = SampleSH(n);
                half3 lit = _SnowColor.rgb * (L.color * ndl * lerp(_ShadowTint.rgb, 1.0.xxx, sh) + amb * 0.55);
                return half4(MixFog(lit, i.fog), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask R
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; };
            Varyings Vert(Attributes i)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(i);
                float3 p = SnowPos(i.positionOS.xyz, i.normalOS);
                o.positionWS = p; o.positionCS = TransformWorldToHClip(p); o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target { clip(SnowMask(i.positionWS, normalize(i.normalWS)) - 0.5); return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; };
            Varyings Vert(Attributes i)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(i);
                float3 p = SnowPos(i.positionOS.xyz, i.normalOS);
                o.positionWS = p; o.positionCS = TransformWorldToHClip(p); o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                clip(SnowMask(i.positionWS, n) - 0.5);
                return half4(n * 0.5 + 0.5, 0);
            }
            ENDHLSL
        }
    }
}
