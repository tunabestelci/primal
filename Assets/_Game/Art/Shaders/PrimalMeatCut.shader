// Primal / Meat Cut
// Kesit yuzeyi (kasaplik): stilize mermerli kas + kenarda yag/deri halkasi + kemik kesiti (kortikal halka + ilik) + islak parlama.
// Kose verisi (PrimalButcher.EmitPoly):
//   uv0.xy = kesit duzlemindeki 2B konum (metre, kapak merkezine gore)
//   uv1.x  = kenara uzaklik (0 = deri/kenar, 1 = merkez); uv1.y = kapak yaricapi (m). uv1.x < -0.5 -> kemik yuzeyi (kemik cubugu)
//   uv2    = (kemik merkezi x, y, kemik yaricapi, 1=var)
Shader "Primal/MeatCut"
{
    Properties
    {
        _Meat ("Kas", Color) = (0.47, 0.07, 0.065, 1)
        _MeatDark ("Kas (koyu)", Color) = (0.30, 0.04, 0.04, 1)
        _Fascia ("Zar cizgileri", Color) = (0.68, 0.38, 0.35, 1)
        _Fat ("Yag", Color) = (0.93, 0.83, 0.68, 1)
        _Skin ("Deri kenari", Color) = (0.42, 0.24, 0.18, 1)
        _Bone ("Kemik", Color) = (0.93, 0.89, 0.79, 1)
        _Marrow ("Ilik", Color) = (0.55, 0.17, 0.12, 1)
        _FatWidth ("Yag halkasi genisligi", Range(0, 0.4)) = 0.11
        _Cells ("Kas gruplari olcegi", Float) = 2.3
        _Marble ("Mermer yogunlugu", Range(0, 1)) = 0.35
        _Gloss ("Islak parlama", Range(0, 1)) = 0.55
        _ShadowTint ("Golge rengi", Color) = (0.8, 0.7, 0.8, 1)
        _Wrap ("Isik sarma", Range(0, 1)) = 0.45
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _Meat, _MeatDark, _Fascia, _Fat, _Skin, _Bone, _Marrow, _ShadowTint;
            half _FatWidth, _Marble, _Gloss, _Wrap;
            float _Cells;
            float _Cull;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Cull [_Cull]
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

            struct A
            {
                float4 pos : POSITION; float3 nrm : NORMAL;
                float2 uv0 : TEXCOORD0; float2 uv1 : TEXCOORD1; float4 uv2 : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct V
            {
                float4 cs : SV_POSITION; float3 wp : TEXCOORD0; float3 wn : TEXCOORD1;
                float2 uv0 : TEXCOORD2; float2 uv1 : TEXCOORD3; float4 uv2 : TEXCOORD4; half fog : TEXCOORD5;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float H2(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float2 H22(float2 p) { float n = H2(p); return float2(n, H2(p + n + 19.19)); }
            float VN(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(H2(i), H2(i + float2(1, 0)), f.x), lerp(H2(i + float2(0, 1)), H2(i + float2(1, 1)), f.x), f.y);
            }
            float Fbm(float2 p) { return VN(p) * 0.55 + VN(p * 2.1 + 7.3) * 0.3 + VN(p * 4.3 + 1.7) * 0.15; }
            // Voronoi: x = F1, y = F2 - F1 (kenar), z = hucre rastgele degeri
            float3 Vor(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                float d1 = 9, d2 = 9; float id = 0;
                for (int y = -1; y <= 1; y++)
                for (int x = -1; x <= 1; x++)
                {
                    float2 g = float2(x, y);
                    float2 o = H22(i + g) * 0.8 + 0.1;
                    float d = length(g + o - f);
                    if (d < d1) { d2 = d1; d1 = d; id = H2(i + g + 3.1); } else if (d < d2) d2 = d;
                }
                return float3(d1, d2 - d1, id);
            }

            V Vert(A i)
            {
                V o = (V)0;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.wp = TransformObjectToWorld(i.pos.xyz);
                o.cs = TransformWorldToHClip(o.wp);
                o.wn = TransformObjectToWorldNormal(i.nrm);
                o.uv0 = i.uv0; o.uv1 = i.uv1; o.uv2 = i.uv2;
                o.fog = ComputeFogFactor(o.cs.z);
                return o;
            }

            half4 Frag(V i, bool front : SV_IsFrontFace) : SV_Target
            {
                float3 n = normalize(i.wn) * (front ? 1.0 : -1.0);
                float3 vd = normalize(_WorldSpaceCameraPos - i.wp);
                half3 alb; half gloss; half specK;
                if (i.uv1.x < -0.5)
                {
                    // kemik cubugu (parcadan cikan kemik ucu): hafif sarimsi uzunlamasina doku
                    float g = VN(i.uv0 * float2(3.0, 18.0));
                    alb = lerp(_Bone.rgb * 0.86, _Bone.rgb, g);
                    alb = lerp(alb, alb * half3(1.0, 0.93, 0.85), saturate(i.uv1.y));
                    gloss = 0.35; specK = 0.25;
                }
                else
                {
                    float R = max(i.uv1.y, 1e-3);
                    float2 q = i.uv0 / R;
                    float e = i.uv1.x;
                    // kas gruplari: voronoi hucreleri, sinirlarinda acik zar cizgisi
                    float2 qw = q * _Cells + (float2(Fbm(q * 3.0), Fbm(q * 3.0 + 11.0)) - 0.5) * 0.9;
                    float3 vo = Vor(qw);
                    half3 meat = lerp(_MeatDark.rgb, _Meat.rgb, 0.45 + 0.55 * vo.z);
                    // ic ton dalgasi (lif yonu)
                    float fib = VN(float2(dot(q, float2(0.8, 0.6)) * 12.0, vo.z * 13.0));
                    meat *= 0.93 + 0.1 * fib;
                    // mermer: ince yag damarlari
                    float mn = Fbm(q * 4.0 + vo.z * 5.0);
                    float vein = 1.0 - smoothstep(0.0, 0.035, abs(mn - 0.5));
                    meat = lerp(meat, lerp(_Meat.rgb, _Fat.rgb, 0.7), vein * _Marble * 0.6);
                    half fas = 1.0 - smoothstep(0.015, 0.05, vo.y);
                    meat = lerp(meat, _Fascia.rgb, fas * 0.5);
                    alb = meat;
                    gloss = 0.72; specK = 0.75;   // c15: daha az plastik parlak
                    // dis halka: yag + deri cizgisi (kenara uzaklik; hafif dalgali)
                    float wob = (VN(q * 9.0) - 0.5) * 0.05;
                    float fw = clamp(0.0065 / R, 0.035, _FatWidth);   // c15b: deri alti yag ~6 mm (yaricapin %11'i boyunda kalin soluk bir bant / kagit gibi ucgenler oluyordu)
                    half fat = 1.0 - smoothstep(fw * 0.7, fw * 1.25, e + wob * fw / 0.11);
                    alb = lerp(alb, _Fat.rgb * (0.92 + 0.1 * VN(q * 17.0)), fat);
                    half skin = 1.0 - smoothstep(0.012, 0.03, e + wob * 0.3);
                    alb = lerp(alb, _Skin.rgb, skin);
                    gloss = lerp(gloss, 0.45, fat); specK = lerp(specK, 0.35, fat);
                    // kemik kesiti
                    if (i.uv2.w > 0.5)
                    {
                        float bd = length(i.uv0 - i.uv2.xy) / max(i.uv2.z, 1e-4);
                        bd += (VN(i.uv0 / max(i.uv2.z, 1e-4) * 2.5) - 0.5) * 0.12;
                        half3 marrow = lerp(_Marrow.rgb * 0.7, _Marrow.rgb, VN(i.uv0 / max(i.uv2.z, 1e-4) * 6.0));
                        half3 bone = _Bone.rgb * (0.94 + 0.08 * VN(i.uv0 / max(i.uv2.z, 1e-4) * 9.0));
                        half3 b = lerp(marrow, bone, smoothstep(0.5, 0.58, bd));
                        half edge = smoothstep(0.98, 1.06, bd);
                        b = lerp(b, _Bone.rgb * 0.62, edge * (1.0 - smoothstep(1.06, 1.16, bd)));
                        half inB = 1.0 - smoothstep(1.1, 1.18, bd);
                        alb = lerp(alb, b, inB);
                        gloss = lerp(gloss, 0.4, inB); specK = lerp(specK, 0.3, inB);
                    }
                }

                float4 sc = TransformWorldToShadowCoord(i.wp);
                Light L = GetMainLight(sc, i.wp, half4(1, 1, 1, 1));
                half ndl = dot(n, L.direction);
                half lit = saturate((ndl + _Wrap) / (1.0 + _Wrap)) * L.shadowAttenuation * L.distanceAttenuation;
                half ao = 1.0;
                #if defined(_SCREEN_SPACE_OCCLUSION)
                    AmbientOcclusionFactor aof = GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.cs));
                    ao = aof.indirectAmbientOcclusion;
                #endif
                half3 amb = SampleSH(n) * ao;
                half3 tint = lerp(_ShadowTint.rgb, half3(1, 1, 1), lit);
                half3 col = alb * (amb * tint + L.color * lit + 0.12);
                // islak parlama (iki lob: genis + keskin)
                float3 h = normalize(L.direction + vd);
                half nh = saturate(dot(n, h));
                half sp = pow(nh, lerp(16.0, 70.0, gloss)) * 0.25 + pow(nh, 200.0) * 0.9 * gloss;
                half br = 0.6 + 0.8 * VN(i.uv0 * 23.0);
                col += L.color * sp * _Gloss * specK * br * L.shadowAttenuation;
                // nemli kenar isigi
                half fr = pow(1.0 - saturate(dot(n, vd)), 4.0);
                col += alb * fr * 0.2 + fr * 0.03 * specK;
                col = MixFog(col, i.fog);
                return half4(col, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0
            Cull [_Cull]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex SV
            #pragma fragment SF
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection; float3 _LightPosition;
            struct A { float4 pos : POSITION; float3 nrm : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float4 SV(A i) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float3 wp = TransformObjectToWorld(i.pos.xyz);
                float3 wn = TransformObjectToWorldNormal(i.nrm);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 ld = normalize(_LightPosition - wp);
                #else
                    float3 ld = _LightDirection;
                #endif
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(wp, wn, ld)));
            }
            half4 SF() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On ColorMask R
            Cull [_Cull]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DV
            #pragma fragment DF
            #pragma multi_compile_instancing
            struct A { float4 pos : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float4 DV(A i) : SV_POSITION { UNITY_SETUP_INSTANCE_ID(i); return TransformObjectToHClip(i.pos.xyz); }
            half DF(float4 p : SV_POSITION) : SV_Target { return p.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On
            Cull [_Cull]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex NV
            #pragma fragment NF
            #pragma multi_compile_instancing
            struct A { float4 pos : POSITION; float3 nrm : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 cs : SV_POSITION; float3 wn : TEXCOORD0; };
            V NV(A i) { V o; UNITY_SETUP_INSTANCE_ID(i); o.cs = TransformObjectToHClip(i.pos.xyz); o.wn = TransformObjectToWorldNormal(i.nrm); return o; }
            half4 NF(V i, bool front : SV_IsFrontFace) : SV_Target { float3 n = normalize(i.wn) * (front ? 1.0 : -1.0); return half4(n, 0); }
            ENDHLSL
        }
    }
}
