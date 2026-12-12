using UnityEngine;

namespace Primal.Art
{
    /// <summary>
    /// Bolgesel iklim: kamera kuzey tundraya girdikce sis soguk/mavimsi-beyaz olur ve yaklasir, gunes isigi sogur,
    /// kamera etrafinda hafif kar taneleri yagar. Ada kurucusu (PrimalIslandBuilder) "Ada" kokune ekler.
    /// Degerler oyun basinda sahnedeki sis/isiktan alinir; bilesen kapaninca geri yuklenir.
    /// </summary>
    public class PrimalClimate : MonoBehaviour
    {
        [Header("Tundra bolgesi (dunya z, guneyden kuzeye)")]
        public float ColdStartZ = 380f;
        public float ColdFullZ = 600f;
        [Tooltip("Bu yukseklikten sonra da soguk (dag)")]
        public float ColdHeight = 55f;

        [Header("Soguk ayarlar")]
        public Color ColdFog = new Color(0.82f, 0.87f, 0.93f);
        public float ColdFogStart = 35f;
        public float ColdFogEnd = 1250f;
        public Color ColdSunTint = new Color(0.86f, 0.92f, 1.0f);
        [Range(0f, 1f)] public float ColdAmbientBoost = 0.12f;

        [Header("Col bolgesi (dunya xz merkez + yaricaplar)")]
        public Vector2 HotCenter = new Vector2(465f, -170f);
        public float HotInner = 150f;
        public float HotOuter = 300f;
        public Color HotFog = new Color(0.93f, 0.86f, 0.74f);
        public float HotFogStart = 60f;
        public float HotFogEnd = 1500f;
        public Color HotSunTint = new Color(1.06f, 0.98f, 0.86f);

        [Header("Kar yagisi")]
        public Material SnowMaterial;
        public float SnowRate = 260f;

        /// <summary>0 = iliman, 1 = tam tundra (kamera konumuna gore).</summary>
        public static float Cold { get; private set; }
        /// <summary>0 = iliman, 1 = colun ortasi (sicak, tozlu pus).</summary>
        public static float Hot { get; private set; }

        Color _fog0; float _start0, _end0; Color _sun0; Color _amb0;
        Light _sun;
        bool _captured;
        ParticleSystem _snow;
        static readonly int ColdId = Shader.PropertyToID("_PrimalCold");

        void OnEnable() { Capture(); }

        void Capture()
        {
            if (_captured) return;
            _fog0 = RenderSettings.fogColor;
            _start0 = RenderSettings.fogStartDistance;
            _end0 = RenderSettings.fogEndDistance;
            _amb0 = RenderSettings.ambientSkyColor;
            _sun = RenderSettings.sun;
            if (_sun == null)
                foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                    if (l.type == LightType.Directional) { _sun = l; break; }
            if (_sun != null) _sun0 = _sun.color;
            _captured = true;
        }

        void OnDisable()
        {
            if (!_captured) return;
            RenderSettings.fogColor = _fog0;
            RenderSettings.fogStartDistance = _start0;
            RenderSettings.fogEndDistance = _end0;
            RenderSettings.ambientSkyColor = _amb0;
            if (_sun != null) _sun.color = _sun0;
            Shader.SetGlobalFloat(ColdId, 0f);
            Cold = 0f;
            Hot = 0f;
            _captured = false;
            if (_snow != null) { if (Application.isPlaying) Destroy(_snow.gameObject); else DestroyImmediate(_snow.gameObject); }
        }

        float Weight(Vector3 p)
        {
            float t = Mathf.InverseLerp(ColdStartZ, ColdFullZ, p.z);
            t = t * t * (3f - 2f * t);
            float hgt = Mathf.InverseLerp(ColdHeight, ColdHeight + 25f, p.y);
            return Mathf.Max(t, hgt);
        }

        void LateUpdate()
        {
            // editorde yalniz oyun modunda uygula: sahne kaydi kirlenmesin
            if (!Application.isPlaying) return;
            var cam = Camera.main;
            if (cam == null) return;
            Capture();
            float w = Weight(cam.transform.position);
            Cold = Mathf.MoveTowards(Cold, w, Time.deltaTime * 0.5f);
            var cp = cam.transform.position;
            float hw = 1f - Mathf.InverseLerp(HotInner, HotOuter, new Vector2(cp.x - HotCenter.x, cp.z - HotCenter.y).magnitude);
            hw = hw * hw * (3f - 2f * hw) * (1f - w);
            Hot = Mathf.MoveTowards(Hot, hw, Time.deltaTime * 0.5f);
            float c = Cold, hh = Hot;
            // gun / gece dongusu varsa taban onun bu kareki degerleri; bolge renkleri gunduz agirligiyla eklenir
            var dn = PrimalDayNight.Instance;
            Color fog0 = _fog0, amb0 = _amb0, sun0 = _sun0;
            float start0 = _start0, end0 = _end0, dayW = 1f;
            if (dn != null && dn.isActiveAndEnabled)
            {
                fog0 = dn.FogColor; amb0 = dn.AmbientSky; sun0 = dn.SunColor;
                start0 = dn.FogStart; end0 = dn.FogEnd;
                dayW = dn.DayFactor * (1f - dn.Golden * 0.6f);
            }
            var fog = Color.Lerp(Color.Lerp(fog0, HotFog, hh * dayW), ColdFog, c * dayW);
            RenderSettings.fogColor = fog;
            RenderSettings.fogStartDistance = Mathf.Lerp(Mathf.Lerp(start0, HotFogStart, hh), ColdFogStart, c);
            RenderSettings.fogEndDistance = Mathf.Lerp(Mathf.Lerp(end0, HotFogEnd, hh), ColdFogEnd, c);
            RenderSettings.ambientSkyColor = Color.Lerp(amb0, amb0 + new Color(0.6f, 0.7f, 0.85f) * ColdAmbientBoost * dayW, c);
            if (_sun != null)
            {
                var sc = Color.Lerp(sun0, new Color(sun0.r * HotSunTint.r, sun0.g * HotSunTint.g, sun0.b * HotSunTint.b), hh);
                _sun.color = Color.Lerp(sc, new Color(sun0.r * ColdSunTint.r, sun0.g * ColdSunTint.g, sun0.b * ColdSunTint.b), c);
            }
            Shader.SetGlobalFloat(ColdId, c);
            UpdateSnow(cam.transform, c);
        }

        void UpdateSnow(Transform cam, float c)
        {
            if (SnowMaterial == null) return;
            if (_snow == null)
            {
                if (c < 0.05f) return;
                _snow = CreateSnow();
            }
            _snow.transform.position = cam.position + Vector3.up * 6f;
            var em = _snow.emission;
            em.rateOverTime = SnowRate * Mathf.Clamp01((c - 0.25f) / 0.75f);
        }

        ParticleSystem CreateSnow()
        {
            var go = new GameObject("Kar Yagisi");
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.startLifetime = 7f;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.09f);
            main.startColor = new Color(1f, 1f, 1f, 0.9f);
            main.gravityModifier = 0.035f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 3000;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(36f, 2f, 36f);
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(0.2f, 0.9f);
            vel.y = new ParticleSystem.MinMaxCurve(-0.9f, -0.5f);
            vel.z = new ParticleSystem.MinMaxCurve(-0.3f, 0.3f);
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.35f;
            noise.frequency = 0.25f;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = SnowMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            var em = ps.emission;
            em.rateOverTime = 0f;
            ps.Play();
            return ps;
        }
    }
}
