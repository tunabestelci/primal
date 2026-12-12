// Primal / DungSteam
// Taze diskiden yukselen hafif buhar (kameraya donuk 3 yumusak kare). Ornek verisi Primal/Dung ile ayni (_DungInst).
Shader "Primal/DungSteam"
{
    Properties
    {
        _Color ("Renk", Color) = (0.92, 0.92, 0.9, 1)
        _Opacity ("Opaklik", Range(0, 1)) = 0.2
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" }

        Pass
        {
            Name "Steam"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Opacity;
            CBUFFER_END

            StructuredBuffer<float4> _DungInst;
            float _PrimalDungNow;

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; float2 uv2 : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half alpha : TEXCOORD1; half fogFactor : TEXCOORD2; float seed : TEXCOORD3; };

            Varyings Vert(Attributes input, uint iid : SV_InstanceID)
            {
                Varyings o = (Varyings)0;
                float4 A = _DungInst[iid * 3];
                float4 B = _DungInst[iid * 3 + 1];
                float size = B.x, age = _PrimalDungNow - B.y, seed = B.z;
                float vis = smoothstep(0.0, 0.05, age) * (1.0 - smoothstep(0.3, 1.6, age));
                float idx = input.uv2.x;
                float ph = frac(_Time.y * 0.16 + idx / 3.0 + seed);
                float rise = ph * (0.3 + size * 0.8);
                float3 c = A.xyz + float3(sin(_Time.y * 0.7 + idx * 2.0 + seed * 9.0) * 0.06 * ph, size * 0.2 + rise, cos(_Time.y * 0.6 + idx) * 0.05 * ph);
                float q = (0.07 + size * 0.35) * (0.45 + ph);
                float3 camR = UNITY_MATRIX_V[0].xyz, camU = UNITY_MATRIX_V[1].xyz;
                float3 wp = c + ((input.uv.x - 0.5) * camR + (input.uv.y - 0.5) * camU) * q * step(0.001, vis);
                o.positionCS = TransformWorldToHClip(wp);
                o.uv = input.uv;
                o.alpha = vis * sin(ph * 3.14159) * _Opacity;
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                o.seed = seed + idx;
                return o;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 p = input.uv - 0.5;
                float d = length(p) * 2.0;
                float wob = sin(atan2(p.y, p.x) * 3.0 + input.seed * 20.0 + _Time.y) * 0.08;
                half a = (1.0 - smoothstep(0.2, 1.0, d + wob)) * input.alpha;
                half3 amb = SampleSH(half3(0, 1, 0));
                Light ml = GetMainLight();
                half3 col = _Color.rgb * (amb + ml.color * 0.6);
                col = MixFog(col, input.fogFactor);
                return half4(col, a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
