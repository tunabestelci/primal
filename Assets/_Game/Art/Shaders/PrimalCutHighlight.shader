// Primal / Cut Highlight
// Kasaplikta nisangahin altindaki bolgeyi (bacak, bas, govde parcasi) isaretleyen yumusak, nabiz atan kaplama.
// Yuzeyin hafifce disina iter (normal boyunca), eklemeli karisim, derinlik yazmaz.
Shader "Primal/CutHighlight"
{
    Properties
    {
        _Color ("Color", Color) = (1, 0.78, 0.35, 1)
        _Push ("Push Out (m)", Float) = 0.012
        _Pulse ("Pulse", Range(0, 1)) = 0.35
        _Alpha ("Alpha", Range(0, 1)) = 0.32
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+5" }
        Pass
        {
            Name "Highlight"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha One
            ZWrite Off
            ZTest LEqual
            Cull Back
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Push;
                half _Pulse;
                half _Alpha;
            CBUFFER_END
            struct A { float4 pos : POSITION; float3 nrm : NORMAL; };
            struct V { float4 cs : SV_POSITION; float3 wn : TEXCOORD0; float3 wp : TEXCOORD1; };
            V Vert(A i)
            {
                V o;
                float3 p = i.pos.xyz + i.nrm * _Push;
                float3 wp = TransformObjectToWorld(p);
                o.cs = TransformWorldToHClip(wp);
                o.wn = TransformObjectToWorldNormal(i.nrm);
                o.wp = wp;
                return o;
            }
            half4 Frag(V i) : SV_Target
            {
                float3 vd = normalize(_WorldSpaceCameraPos - i.wp);
                half fres = pow(1.0 - saturate(dot(normalize(i.wn), vd)), 2.0);
                half pulse = 1.0 - _Pulse + _Pulse * (0.5 + 0.5 * sin(_Time.y * 6.0));
                half a = (_Alpha * 0.7 + fres * 0.5) * pulse;
                return half4(_Color.rgb * (1.0 + fres), saturate(a));
            }
            ENDHLSL
        }
    }
}
