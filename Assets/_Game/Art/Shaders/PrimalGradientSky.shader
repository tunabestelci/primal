// Primal / GradientSky
// Uc renkli yumusak gokyuzu gradyani + gunes diski ve halesi.
Shader "Primal/GradientSky"
{
    Properties
    {
        _TopColor ("Top Color", Color) = (0.30, 0.58, 0.92, 1)
        _HorizonColor ("Horizon Color", Color) = (0.86, 0.90, 0.92, 1)
        _BottomColor ("Bottom Color", Color) = (0.55, 0.62, 0.66, 1)
        _HorizonSharpness ("Horizon Sharpness", Range(0.5, 8)) = 2.2
        _HorizonOffset ("Horizon Offset", Range(-0.5, 0.5)) = 0.02
        _SunColor ("Sun Color", Color) = (1.0, 0.92, 0.75, 1)
        _SunSize ("Sun Size", Range(0.0, 0.2)) = 0.035
        _SunGlow ("Sun Glow", Range(0.0, 2.0)) = 0.45
        _SunGlowPower ("Sun Glow Power", Range(1, 64)) = 10
        _Exposure ("Exposure", Range(0, 3)) = 1
    }

    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" "RenderPipeline"="UniversalPipeline" }
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RealtimeLights.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _TopColor;
                half4 _HorizonColor;
                half4 _BottomColor;
                half _HorizonSharpness;
                half _HorizonOffset;
                half4 _SunColor;
                half _SunSize;
                half _SunGlow;
                half _SunGlowPower;
                half _Exposure;
            CBUFFER_END

            // gun / gece dongusu (PrimalDayNight) global degerleri; _PrimalSkyOverride = 0 iken malzeme renkleri kullanilir
            float _PrimalSkyOverride;
            float _PrimalNight;
            float4 _PrimalSkyTop;
            float4 _PrimalSkyHorizon;
            float4 _PrimalSkyBottom;
            float4 _PrimalSunTint;
            float4 _PrimalSunParams;   // x = disk boyu, y = hale, z = hale ussu

            float SkyHash(float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 dir        : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.dir = input.positionOS.xyz;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 dir = normalize(input.dir);
                float y = dir.y - _HorizonOffset;

                // Ufuktan yukari ve asagi yumusak gecis
                half up = pow(saturate(y), 1.0 / _HorizonSharpness);
                half down = pow(saturate(-y * 4.0), 0.6);
                bool ovr = _PrimalSkyOverride > 0.5;
                half3 top = ovr ? _PrimalSkyTop.rgb : _TopColor.rgb;
                half3 hor = ovr ? _PrimalSkyHorizon.rgb : _HorizonColor.rgb;
                half3 bot = ovr ? _PrimalSkyBottom.rgb : _BottomColor.rgb;
                half3 col = lerp(hor, top, up);
                col = lerp(col, bot, down);

                // Gunes (gece: ay): ana isik yonunden
                Light sun = GetMainLight();
                float sd = dot(dir, sun.direction);
                half size = ovr ? _PrimalSunParams.x : _SunSize;
                half disc = smoothstep(1.0 - size, 1.0 - size * 0.6, sd);
                half glow = pow(saturate(sd), ovr ? _PrimalSunParams.z : _SunGlowPower) * (ovr ? _PrimalSunParams.y : _SunGlow);
                // gun dogumu / batimi: gunes tarafinda ufuk boyunca genis sicak isima
                half horizonBand = pow(saturate(1.0 - abs(y) * 3.0), 3.0);
                half3 sunTint = ovr ? _PrimalSunTint.rgb : _SunColor.rgb;
                col += sunTint * (disc * 3.0 + glow);
                if (ovr) col += sunTint * horizonBand * pow(saturate(sd * 0.5 + 0.5), 4.0) * _PrimalSunTint.a;

                // yildizlar: kubbe izdusumunde rastgele hucreler, hafif titresim; ufukta soner
                if (_PrimalNight > 0.01 && dir.y > -0.02)
                {
                    float2 suv = dir.xz / (dir.y + 0.45) * 95.0;
                    float2 cell = floor(suv), f = frac(suv);
                    float r = SkyHash(cell);
                    float2 sp = float2(SkyHash(cell + 7.1), SkyHash(cell + 3.3)) * 0.7 + 0.15;
                    half star = step(0.9, r) * smoothstep(0.09, 0.0, length(f - sp));
                    half tw = 0.65 + 0.35 * sin(_Time.y * (1.5 + r * 4.0) + r * 60.0);
                    // samanyolu: soluk genis bant
                    half band = exp(-pow(dot(dir, normalize(float3(0.45, 0.35, 0.82))), 2.0) * 22.0);
                    half fade = saturate(dir.y * 5.0) * _PrimalNight;
                    col += (star * tw * (0.6 + 2.4 * (r - 0.9) * 10.0 * 0.25) + band * 0.035 * half3(0.8, 0.85, 1.0)) * fade;
                }

                return half4(col * _Exposure, 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
