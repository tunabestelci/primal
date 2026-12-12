// Ayak izi / kan izi.
//  Iz (UniversalForward): zemine carpimsal karisim (Blend DstColor SrcAlpha -> zemin * f). f, izin normal haritasiyla
//    ana isiktan hesaplanan "aydinlik orani" (cukur duvarlari golge/isik alir), nemli toprak koyulugu ve kenar kabarikligidir.
//    Boylece cimen, toprak, kum: her zeminde kendi renginde okunur. Hafif paralaks cukuru derin gosterir.
//  Kan (SRPDefaultUnlit): on-carpimli alfa ile koyu kirmizi, taze iken islak parlak, zamanla kurur ama SILINMEZ.
//  Iz okuma (UniversalForwardOnly): Q basilinca yaricap icindeki izler/kan turuncu/kirmizi parlar.
// Atlas calisma aninda uretilir (PrimalPrintShapes) ve global _PrimalTrackAtlas olarak verilir.
Shader "Primal/Track"
{
    Properties
    {
        _GlowColor ("Iz okuma rengi", Color) = (1, 0.62, 0.22, 1)
        _BloodGlowColor ("Kan okuma rengi", Color) = (1, 0.18, 0.1, 1)
        _Damp ("Nemli toprak koyulugu", Range(0, 1)) = 0.42
        _Contrast ("Isik orani gucu", Range(0, 2)) = 1.25
        _Parallax ("Paralaks", Range(0, 0.1)) = 0.045
        _BloodFresh ("Taze kan", Color) = (0.42, 0.015, 0.012, 1)
        _BloodDry ("Kurumus kan", Color) = (0.2, 0.035, 0.022, 1)
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent-60" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

        TEXTURE2D(_PrimalTrackAtlas); SAMPLER(sampler_PrimalTrackAtlas);
        CBUFFER_START(UnityPerMaterial)
            half4 _GlowColor;
            half4 _BloodGlowColor;
            half _Damp;
            half _Contrast;
            half _Parallax;
            half4 _BloodFresh;
            half4 _BloodDry;
        CBUFFER_END
        float _PrimalTrackNow;
        float _PrimalTrackGlow;
        float4 _PrimalTrackGlowCenter;   // xyz merkez, w yaricap
        float4 _PrimalTrackCell;         // xy: hucre boyu (uv)
        float4 _PrimalTrackFade;         // x,y: iz soluklasma mesafesi; z,w: kan
        float4 _PrimalTrackAge;          // x: yaslanma suresi (sn), y: en eski izin gucu

        struct A
        {
            float3 pos : POSITION;
            float3 nrm : NORMAL;
            float4 tan : TANGENT;     // xyz: hucre u yonu (dunya), w: bitanjant isareti
            float4 uv : TEXCOORD0;    // xy: atlas uv, zw: hucre ici uv
            float4 info : TEXCOORD1;  // x: dogum zamani, y: 1 = kan, z: guc, w: tohum
        };
        struct V
        {
            float4 pos : SV_POSITION;
            float4 uv : TEXCOORD0;
            float4 info : TEXCOORD1;
            float3 ws : TEXCOORD2;
            float3 nrm : TEXCOORD3;
            float4 tan : TEXCOORD4;
            float2 k : TEXCOORD5;     // x: mesafe/yas gucu, y: sis
        };

        V Vert(A i)
        {
            V o;
            o.ws = i.pos;
            o.pos = TransformWorldToHClip(i.pos);
            o.uv = i.uv;
            o.info = i.info;
            o.nrm = i.nrm;
            o.tan = i.tan;
            float dist = distance(i.pos, GetCameraPositionWS());
            bool blood = i.info.y > 0.5;
            float2 fd = blood ? _PrimalTrackFade.zw : _PrimalTrackFade.xy;
            float fade = 1.0 - smoothstep(fd.x, fd.y, dist);
            float age = max(0.0, _PrimalTrackNow - i.info.x);
            float ageK = lerp(_PrimalTrackAge.y, 1.0, exp(-age / max(1.0, _PrimalTrackAge.x)));
            o.k = float2(fade * (blood ? 1.0 : ageK) * i.info.z, ComputeFogFactor(o.pos.z));
            return o;
        }

        float2 CellOrigin(V i) { return i.uv.xy - i.uv.zw * _PrimalTrackCell.xy; }

        half FogVis(float f)
        {
            #if defined(FOG_LINEAR) || defined(FOG_EXP) || defined(FOG_EXP2)
                return ComputeFogIntensity(f);
            #else
                return 1;
            #endif
        }

        void Frame(V i, out float3 N0, out float3 T, out float3 B)
        {
            N0 = normalize(i.nrm);
            T = normalize(i.tan.xyz);
            B = cross(N0, T) * (i.tan.w >= 0 ? 1.0 : -1.0);
        }
        ENDHLSL

        Pass
        {
            Name "Imprint"
            Tags { "LightMode"="UniversalForward" }
            Blend DstColor SrcAlpha
            ZWrite Off
            ZTest LEqual
            Offset -2, -2
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog

            half4 Frag(V i) : SV_Target
            {
                if (i.info.y > 0.5 || i.k.x < 0.002) discard;
                float3 N0, T, B; Frame(i, N0, T, B);
                float3 Vw = normalize(GetCameraPositionWS() - i.ws);
                float2 org = CellOrigin(i);
                // paralaks: cukurun tabani bakis yonunde kayar
                half4 t0 = SAMPLE_TEXTURE2D(_PrimalTrackAtlas, sampler_PrimalTrackAtlas, i.uv.xy);
                float h0 = (t0.b - 0.5) / 0.38;
                float3 vT = float3(dot(Vw, T), dot(Vw, B), dot(Vw, N0));
                float2 off = -vT.xy / max(vT.z, 0.3) * saturate(-h0) * _Parallax;
                float2 luv = clamp(i.uv.zw + off, 0.01, 0.99);
                half4 t = SAMPLE_TEXTURE2D(_PrimalTrackAtlas, sampler_PrimalTrackAtlas, org + luv * _PrimalTrackCell.xy);
                if (t.a < 0.003) discard;

                float h = (t.b - 0.5) / 0.38;
                half depth = saturate(-h);
                half rim = saturate(h);
                float3 nT = float3(t.rg * 2.0 - 1.0, 0);
                nT.z = sqrt(saturate(1.0 - dot(nT.xy, nT.xy)));
                float3 N = normalize(T * nT.x + B * nT.y + N0 * nT.z);

                Light L = GetMainLight(TransformWorldToShadowCoord(i.ws));
                half sh = L.shadowAttenuation * L.distanceAttenuation;
                half la = Luminance(SampleSH(N0));
                half ll = Luminance(L.color) * sh;
                half d0 = la + ll * saturate(dot(N0, L.direction));
                half d1 = la * (1.0 - depth * 0.5) + ll * saturate(dot(N, L.direction));
                half ratio = d1 / max(d0, 1e-3);
                ratio = 1.0 + (ratio - 1.0) * _Contrast;
                // cukur: nemli, koyu toprak; kenar: kuru, acik; cevre: hafif ezilmis
                half f = ratio * (1.0 - _Damp * depth) * (1.0 + 0.12 * rim) * (1.0 - 0.08 * t.a);
                half k = t.a * i.k.x * FogVis(i.k.y);
                f = lerp(1.0, f, k);
                f = clamp(f, 0.0, 2.0);
                return half4(max(f - 1.0, 0).xxx, min(f, 1.0));
            }
            ENDHLSL
        }

        Pass
        {
            Name "Blood"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Offset -3, -3
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fog

            half4 Frag(V i) : SV_Target
            {
                if (i.info.y < 0.5 || i.k.x < 0.002) discard;
                half4 t = SAMPLE_TEXTURE2D(_PrimalTrackAtlas, sampler_PrimalTrackAtlas, i.uv.xy);
                half cov = t.a * i.k.x;
                if (cov < 0.003) discard;
                float3 N0, T, B; Frame(i, N0, T, B);
                float3 nT = float3(t.rg * 2.0 - 1.0, 0);
                nT.z = sqrt(saturate(1.0 - dot(nT.xy, nT.xy)));
                float3 N = normalize(T * nT.x + B * nT.y + N0 * nT.z);
                float age = max(0.0, _PrimalTrackNow - i.info.x);
                half dry = saturate(age / 300.0);
                half th = t.b;
                half3 col = lerp(_BloodFresh.rgb, _BloodDry.rgb, dry);
                col *= lerp(0.6, 1.15, saturate(th * 1.6));       // kenarlar ince ve koyu, ortasi dolgun
                Light L = GetMainLight(TransformWorldToShadowCoord(i.ws));
                half sh = L.shadowAttenuation * L.distanceAttenuation;
                half3 amb = SampleSH(N0);
                half3 lit = col * (amb + L.color * sh * saturate(dot(N, L.direction)));
                float3 Vw = normalize(GetCameraPositionWS() - i.ws);
                float3 H = normalize(L.direction + Vw);
                half spec = pow(saturate(dot(N, H)), 70.0) * (1.0 - dry * 0.85) * saturate(th * 2.0) * 1.4;
                lit += L.color * sh * spec;
                lit = MixFog(lit, i.k.y);
                half a = cov * lerp(0.95, 0.86, dry);
                return half4(lit * a, a);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Sense"
            Tags { "LightMode"="UniversalForwardOnly" }
            Blend One One
            ZWrite Off
            ZTest Always
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(V i) : SV_Target
            {
                if (_PrimalTrackGlow <= 0.001) discard;
                bool blood = i.info.y > 0.5;
                half4 t = SAMPLE_TEXTURE2D(_PrimalTrackAtlas, sampler_PrimalTrackAtlas, i.uv.xy);
                float d = distance(i.ws, _PrimalTrackGlowCenter.xyz);
                half fall = saturate(1.0 - d / max(1.0, _PrimalTrackGlowCenter.w));
                fall *= fall;
                half pulse = 0.72 + 0.28 * sin(_PrimalTrackNow * 4.0 - d * 0.3);
                half shape = blood ? t.a * saturate(t.b * 3.0) : t.a * saturate((0.5 - t.b) * 9.0);
                float age = max(0.0, _PrimalTrackNow - i.info.x);
                half fresh = lerp(0.55, 1.0, exp(-age / 900.0));
                half k = shape * fall * _PrimalTrackGlow * pulse * fresh;
                half3 c = blood ? _BloodGlowColor.rgb * 1.3 : _GlowColor.rgb;
                return half4(c * k * 1.5, 0);
            }
            ENDHLSL
        }
    }
}
