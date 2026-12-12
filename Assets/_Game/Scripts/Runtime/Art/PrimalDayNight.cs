using UnityEngine;
using UnityEngine.Rendering;
using Primal.Gameplay;

namespace Primal.Art
{
    /// <summary>
    /// Gun / gece dongusu: ekoloji saatine (PrimalEcology.Hour) bagli. Gunes yolu, gun dogumu / batimi renkleri,
    /// mehtapli mavi gece (oynanabilir), yildizlar (gokyuzu shader'i), ortam isigi ve sis kaymasi, saat ve biyoma gore
    /// post-process hacim agirliklari. Sahnedeki (ada kurucusunun yazdigi) isik / sis degerleri "ogle" tabani kabul edilir.
    /// PrimalClimate bu bilesenin ciktilarini taban alip bolgesel tonu ustune ekler.
    /// Editorde yalniz oyun modunda calisir; ApplyHour / Restore ile onizleme yapilabilir.
    /// </summary>
    [DefaultExecutionOrder(-40)]
    public class PrimalDayNight : MonoBehaviour
    {
        public static PrimalDayNight Instance { get; private set; }

        [Header("Gunes / ay yolu")]
        public float SunriseHour = 6f;
        public float SunsetHour = 20f;
        public float MaxSunElevation = 60f;
        public float MoonElevation = 40f;
        public float SunAzRise = 72f, SunAzSet = 288f;
        public float MoonIntensity = 0.36f;
        public Color MoonColor = new Color(0.6f, 0.72f, 1f);

        [Header("Renkler")]
        public Color SunLow = new Color(1f, 0.5f, 0.26f);
        public Color SunGolden = new Color(1f, 0.78f, 0.55f);
        public Color NightSky = new Color(0.16f, 0.22f, 0.38f);
        public Color NightEquator = new Color(0.1f, 0.13f, 0.22f);
        public Color NightGround = new Color(0.05f, 0.06f, 0.08f);
        public Color TwilightSky = new Color(0.56f, 0.52f, 0.54f);
        public Color TwilightEquator = new Color(0.8f, 0.56f, 0.38f);
        public Color TwilightGround = new Color(0.24f, 0.2f, 0.19f);
        public Color NightFog = new Color(0.08f, 0.115f, 0.19f);
        public Color TwilightFog = new Color(0.9f, 0.66f, 0.46f);
        public Color NightSkyTop = new Color(0.012f, 0.025f, 0.07f);
        public Color TwilightSkyTop = new Color(0.26f, 0.36f, 0.6f);

        [Header("Post-process hacimleri (agirlik bu bilesence surulur)")]
        public Volume NightVolume;
        public Volume GoldenVolume;
        public Volume ColdVolume;
        public Volume HotVolume;

        // --- PrimalClimate icin ciktilar (bu karenin tabani)
        public Color FogColor { get; private set; }
        public float FogStart { get; private set; }
        public float FogEnd { get; private set; }
        public Color AmbientSky { get; private set; }
        public Color SunColor { get; private set; }
        /// <summary>0 = gece, 1 = tam gun.</summary>
        public float DayFactor { get; private set; }
        /// <summary>Gun dogumu / batimi (altin saat) agirligi 0..1.</summary>
        public float Golden { get; private set; }
        public float SunElevation { get; private set; }

        Light _sun;
        bool _cap;
        Color _dSun, _dSky, _dEq, _dGr, _dFog, _dTop, _dSunTint;
        float _dSunI, _dFs, _dFe, _dShadow, _dSunSize, _dGlow, _dGlowPow;
        Quaternion _dRot;

        static readonly int IdOverride = Shader.PropertyToID("_PrimalSkyOverride");
        static readonly int IdNight = Shader.PropertyToID("_PrimalNight");
        static readonly int IdTop = Shader.PropertyToID("_PrimalSkyTop");
        static readonly int IdHor = Shader.PropertyToID("_PrimalSkyHorizon");
        static readonly int IdBot = Shader.PropertyToID("_PrimalSkyBottom");
        static readonly int IdSunTint = Shader.PropertyToID("_PrimalSunTint");
        static readonly int IdSunParams = Shader.PropertyToID("_PrimalSunParams");

        void OnEnable() { Instance = this; }

        void OnDisable()
        {
            if (Instance == this) Instance = null;
            if (Application.isPlaying) Restore();
        }

        void Capture()
        {
            if (_cap) return;
            _sun = RenderSettings.sun;
            if (_sun == null)
                foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                    if (l.type == LightType.Directional) { _sun = l; break; }
            if (_sun != null) { _dSun = _sun.color; _dSunI = _sun.intensity; _dRot = _sun.transform.rotation; _dShadow = _sun.shadowStrength; }
            _dSky = RenderSettings.ambientSkyColor; _dEq = RenderSettings.ambientEquatorColor; _dGr = RenderSettings.ambientGroundColor;
            _dFog = RenderSettings.fogColor; _dFs = RenderSettings.fogStartDistance; _dFe = RenderSettings.fogEndDistance;
            var sky = RenderSettings.skybox;
            _dTop = sky != null && sky.HasProperty("_TopColor") ? sky.GetColor("_TopColor") : new Color(0.3f, 0.58f, 0.92f);
            _dSunTint = sky != null && sky.HasProperty("_SunColor") ? sky.GetColor("_SunColor") : new Color(1f, 0.92f, 0.75f);
            _dSunSize = sky != null && sky.HasProperty("_SunSize") ? sky.GetFloat("_SunSize") : 0.0022f;
            _dGlow = sky != null && sky.HasProperty("_SunGlow") ? sky.GetFloat("_SunGlow") : 0.35f;
            _dGlowPow = sky != null && sky.HasProperty("_SunGlowPower") ? sky.GetFloat("_SunGlowPower") : 14f;
            _cap = true;
        }

        /// <summary>Yakalanan "ogle" tabanina geri doner (sahne degerleri), gokyuzu override'i kapanir.</summary>
        public void Restore()
        {
            if (!_cap) return;
            if (_sun != null) { _sun.color = _dSun; _sun.intensity = _dSunI; _sun.transform.rotation = _dRot; _sun.shadowStrength = _dShadow; }
            RenderSettings.ambientSkyColor = _dSky; RenderSettings.ambientEquatorColor = _dEq; RenderSettings.ambientGroundColor = _dGr;
            RenderSettings.fogColor = _dFog; RenderSettings.fogStartDistance = _dFs; RenderSettings.fogEndDistance = _dFe;
            Shader.SetGlobalFloat(IdOverride, 0f);
            Shader.SetGlobalFloat(IdNight, 0f);
            SetW(NightVolume, 0f); SetW(GoldenVolume, 0f); SetW(ColdVolume, 0f); SetW(HotVolume, 0f);
            _cap = false;
        }

        void Update()
        {
            if (!Application.isPlaying) return;
            ApplyHour(PrimalEcology.Hour, PrimalClimate.Cold, PrimalClimate.Hot);
        }

        static float Smooth(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }

        static Vector3 Dir(float azDeg, float elDeg)
        {
            float az = azDeg * Mathf.Deg2Rad, el = elDeg * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(az) * Mathf.Cos(el), Mathf.Sin(el), Mathf.Cos(az) * Mathf.Cos(el));
        }

        /// <summary>Verilen saati uygular (oyunda her kare; editorde onizleme icin de cagrilabilir).</summary>
        public void ApplyHour(float hour, float cold = 0f, float hot = 0f)
        {
            Capture();
            float dayLen = SunsetHour - SunriseHour;
            float dt = (hour - SunriseHour) / dayLen;                       // 0 dogus .. 1 batis
            float el = dt >= 0f && dt <= 1f ? Mathf.Sin(dt * Mathf.PI) * MaxSunElevation
                                             : -Mathf.Sin(Mathf.Repeat(hour - SunsetHour, 24f) / (24f - dayLen) * Mathf.PI) * 30f;
            float az = Mathf.Lerp(SunAzRise, SunAzSet, Mathf.Clamp01(dt));
            float nt = Mathf.Repeat(hour - SunsetHour, 24f) / (24f - dayLen);   // 0 batis .. 1 dogus
            float moonEl = nt <= 1f ? Mathf.Sin(nt * Mathf.PI) * MoonElevation : -10f;
            float moonAz = Mathf.Lerp(SunAzRise + 15f, SunAzSet - 15f, Mathf.Clamp01(nt));

            float day = Smooth(-5f, 12f, el);
            float gold = Smooth(-7f, 1f, el) * (1f - Smooth(5f, 20f, el));
            SunElevation = el; DayFactor = day; Golden = gold;

            // --- isik: gunduz gunes, gece ay (tek golgeli yonlu isik)
            if (_sun != null)
            {
                bool moon = el < -2.5f;
                Vector3 toLight = moon ? Dir(moonAz, Mathf.Max(moonEl, 4f)) : Dir(az, Mathf.Max(el, 2.5f));
                _sun.transform.rotation = Quaternion.LookRotation(-toLight, Vector3.up);
                Color sc;
                float si;
                if (!moon)
                {
                    sc = Color.Lerp(SunLow, SunGolden, Smooth(0f, 12f, el));
                    sc = Color.Lerp(sc, _dSun, Smooth(10f, 35f, el));
                    si = _dSunI * Smooth(-2.5f, 7f, el) * Mathf.Lerp(0.85f, 1f, Smooth(10f, 40f, el));
                    _sun.shadowStrength = _dShadow;
                }
                else
                {
                    sc = MoonColor;
                    si = MoonIntensity * Smooth(-1f, 10f, moonEl) * Smooth(-2.5f, -6f, el);
                    _sun.shadowStrength = _dShadow * 0.75f;
                }
                _sun.color = sc;
                _sun.intensity = si;
                SunColor = sc;
            }

            // --- ortam isigi (trilight)
            var sky = Color.Lerp(NightSky, _dSky, day); sky = Color.Lerp(sky, TwilightSky, gold * 0.6f);
            var eq = Color.Lerp(NightEquator, _dEq, day); eq = Color.Lerp(eq, TwilightEquator, gold * 0.6f);
            var gr = Color.Lerp(NightGround, _dGr, day); gr = Color.Lerp(gr, TwilightGround, gold * 0.5f);
            RenderSettings.ambientSkyColor = sky; RenderSettings.ambientEquatorColor = eq; RenderSettings.ambientGroundColor = gr;
            AmbientSky = sky;

            // --- sis: gece yaklasir ve koyu maviye, alacakaranlikta sicak pus
            var fog = Color.Lerp(NightFog, _dFog, day);
            fog = Color.Lerp(fog, TwilightFog, gold * 0.55f);
            FogColor = fog;
            FogStart = Mathf.Lerp(_dFs * 0.5f, _dFs, day);
            FogEnd = Mathf.Lerp(_dFe * 0.55f, _dFe, Mathf.Max(day, 0.2f));
            RenderSettings.fogColor = fog; RenderSettings.fogStartDistance = FogStart; RenderSettings.fogEndDistance = FogEnd;

            // --- gokyuzu (global; malzeme varligi degismez)
            var top = Color.Lerp(NightSkyTop, _dTop, day); top = Color.Lerp(top, TwilightSkyTop, gold * 0.5f);
            Shader.SetGlobalFloat(IdOverride, 1f);
            Shader.SetGlobalFloat(IdNight, Smooth(0.5f, 0f, day + gold * 0.3f));
            Shader.SetGlobalColor(IdTop, top);
            Shader.SetGlobalColor(IdHor, fog);
            Shader.SetGlobalColor(IdBot, fog);
            bool moonSky = el < -2.5f;
            var tint = moonSky ? new Color(0.75f, 0.82f, 1f) * 0.55f : Color.Lerp(Color.Lerp(SunLow, SunGolden, Smooth(0f, 10f, el)), _dSunTint, Smooth(8f, 30f, el));
            tint.a = moonSky ? 0f : gold * 0.55f;   // ufuk isimasi (dogus / batis)
            Shader.SetGlobalColor(IdSunTint, tint);
            Shader.SetGlobalVector(IdSunParams, moonSky ? new Vector4(_dSunSize * 1.6f, 0.08f, 48f, 0f)
                                                        : new Vector4(_dSunSize * Mathf.Lerp(1.6f, 1f, Smooth(0f, 15f, el)), _dGlow * (1f + gold * 1.2f), Mathf.Lerp(_dGlowPow, 6f, gold), 0f));

            // --- post-process agirliklari
            SetW(NightVolume, 1f - day);
            SetW(GoldenVolume, gold);
            SetW(ColdVolume, cold * Mathf.Lerp(0.5f, 1f, day));
            SetW(HotVolume, hot * day);
        }

        static void SetW(Volume v, float w) { if (v != null) v.weight = Mathf.Clamp01(w); }
    }
}
