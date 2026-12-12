// Primal/FX: isiksiz, vertex renkli, saydam (alpha blend). Mizrak izi, atis yayi gibi ince efektler icin.
Shader "Primal/FX"
{
    Properties
    {
        [HDR] _Color ("Color", Color) = (1,1,1,1)
        _SoftEnds ("Soft Ends (UV.x)", Range(0, 0.5)) = 0
        _Dash ("Dash Count (0 = solid)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Name "Unlit"
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _SoftEnds;
                half _Dash;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; half fog : TEXCOORD1; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.color = i.color * _Color;
                o.uv = i.uv;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half4 c = i.color;
                if (_SoftEnds > 0)
                    c.a *= smoothstep(0, _SoftEnds, i.uv.x) * smoothstep(1, 1 - _SoftEnds, i.uv.x);
                if (_Dash > 0)
                    c.a *= step(0.45, frac(i.uv.x * _Dash));
                c.rgb = MixFog(c.rgb, i.fog);
                return c;
            }
            ENDHLSL
        }
    }
}
