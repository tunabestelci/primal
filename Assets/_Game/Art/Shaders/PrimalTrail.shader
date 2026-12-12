// Primal/Trail: av hayvani izi. Arazinin ustune carpimsal ince serit: zemin rengini vertex rengindeki
// carpana (hedef iz rengi / zemin rengi) dogru ceker; isik, golge ve AO araziden gelir.
// uv0.x = -1..1 (enine), vertex alfa = gorunurluk. Kenarlar dunya gurultusuyle kirik, yer yer ot lekesi.
Shader "Primal/Trail"
{
    Properties
    {
        _EdgeBreak ("Kenar kirikligi", Range(0, 1)) = 0.75
        _GrassPatches ("Ot lekeleri", Range(0, 1)) = 0.5
        _FadeStart ("Uzakta solma basi (m)", Float) = 140
        _FadeEnd ("Uzakta solma sonu (m)", Float) = 330
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry+50" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Blend DstColor Zero
            ZWrite Off
            ZTest LEqual
            Offset -1, -2
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _EdgeBreak, _GrassPatches, _FadeStart, _FadeEnd;
            CBUFFER_END

            float TH(float2 p)
            {
                p = p - floor(p / 289.0) * 289.0;
                float3 p3 = frac(float3(p.xyx) * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }
            float TN(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(TH(i), TH(i + float2(1, 0)), f.x), lerp(TH(i + float2(0, 1)), TH(i + float2(1, 1)), f.x), f.y);
            }

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float2 uv : TEXCOORD1; half4 color : TEXCOORD2; half fogFactor : TEXCOORD3; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.uv = v.uv;
                o.color = v.color;
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 wp = i.positionWS.xz;
                float dist = length(_WorldSpaceCameraPos.xyz - i.positionWS);
                // enine profil: serit payi (0.18 m) kenar gurultusuyle kesilir
                float w = max(i.uv.y, 0.05);
                float across = abs(i.uv.x) * w;               // merkezden metre
                float core = w - 0.18;
                float nb = TN(wp * 2.4) * 0.6 + TN(wp * 7.5 + 3.0) * 0.4;
                float edge = across - core + (nb - 0.5) * 0.42 * _EdgeBreak * 2.0;
                float m = 1.0 - smoothstep(-0.12, 0.1, edge);
                // ot lekeleri: iz yer yer otla ortulu
                float gp = smoothstep(0.45, 0.8, TN(wp * 1.1 + 11.0) * 0.7 + TN(wp * 4.0) * 0.3);
                m *= 1.0 - gp * _GrassPatches * 0.7;
                // toynak cukurlari / ezilmis lekeler
                float pock = TN(wp * 6.0 + 7.0);
                m *= 0.82 + 0.36 * pock;
                // uzakta incelir (titresim olmasin)
                m *= 1.0 - smoothstep(_FadeStart, _FadeEnd, dist);
                half a = saturate(m * i.color.a);
                half3 f = lerp(half3(1, 1, 1), i.color.rgb, a);
                f = MixFogColor(f, half3(1, 1, 1), i.fogFactor);
                return half4(f, 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
