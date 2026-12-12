using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Parcacik efektleri. - Toz / tas / tahta: yere yakin, yassi kiymik serpintisi (yuvarlak bulut yok).
    /// - Kan: parcacik degil, bagli sivi (PrimalLiquid). Buradaki kan fonksiyonlari yalnizca oraya yonlendirir.
    /// - Su: damla serpintisi.   Eski Burst/Chunks imzalari ayni: renge gore kan / su / toz yoluna gider.
    /// </summary>
    public class PrimalFx : MonoBehaviour
    {
        static PrimalFx inst;
        public Material Material;   // M_Fx (ruzgarsiz LowPolyLit) - yassi kiymiklar icin
        /// <summary>Test/render: kamera uzakligi sinirini yok say.</summary>
        public static bool IgnoreCamDistance;

        ParticleSystem flakes, drops, mist;
        Material waterMat;
        Mesh flakeMesh;

        public static PrimalFx I
        {
            get
            {
                if (inst == null)
                {
                    inst = FindAnyObjectByType<PrimalFx>();
                    if (inst == null)
                    {
                        var go = new GameObject("PrimalFx");
                        if (!Application.isPlaying) go.hideFlags = HideFlags.HideAndDontSave;      // edit modundaki testler sahneye yazilmasin
                        inst = go.AddComponent<PrimalFx>();
                    }
                }
                return inst;
            }
        }

        public static readonly Color Dust = new Color(0.62f, 0.52f, 0.40f);
        public static readonly Color Stone = new Color(0.55f, 0.55f, 0.53f);
        public static readonly Color Wood = new Color(0.45f, 0.30f, 0.17f);
        public static readonly Color Blood = new Color(0.42f, 0.03f, 0.04f);
        public static readonly Color Water = new Color(0.85f, 0.95f, 1.0f);

        void Awake()
        {
            if (inst != null && inst != this) { Destroy(gameObject); return; }
            inst = this;
            Build();
        }

        void Build()
        {
            if (drops != null) return;
            flakeMesh = BuildFlake();
            var res = Resources.Load<Material>("PrimalBlood");
            var sh = Shader.Find("Primal/Blood");
            waterMat = res != null ? new Material(res) : (sh != null ? new Material(sh) : null);
            if (waterMat != null) { waterMat.SetFloat("_Mode", 2f); waterMat.SetFloat("_ZWrite", 0f); waterMat.SetColor("_Color", Color.white); }

            flakes = CreateMesh("DustFlakes", flakeMesh, 1.6f, 0.6f);
            drops = CreateDrops("WaterDrops", 1.15f);
            mist = CreateDrops("WaterMist", 0.35f);
            var mm = mist.main; mm.maxParticles = 400;
        }

        // ------------------------------------------------------------------ sistemler

        ParticleSystem Base(string n, float gravity)
        {
            var go = new GameObject(n);
            go.hideFlags = gameObject.hideFlags;
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false; main.loop = false; main.maxParticles = 1500;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = gravity;
            var em = ps.emission; em.enabled = false;
            var shp = ps.shape; shp.enabled = false;
            return ps;
        }

        ParticleSystem CreateMesh(string n, Mesh mesh, float gravity, float drag)
        {
            var ps = Base(n, gravity);
            var main = ps.main; main.startSize3D = true;
            var limit = ps.limitVelocityOverLifetime;
            limit.enabled = true; limit.drag = drag; limit.multiplyDragByParticleSize = false; limit.multiplyDragByParticleVelocity = true;
            var sol = ps.sizeOverLifetime; sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.75f, 0.9f), new Keyframe(1f, 0f)));
            var rot = ps.rotationOverLifetime; rot.enabled = true; rot.separateAxes = true;
            rot.x = new ParticleSystem.MinMaxCurve(-6f, 6f); rot.y = new ParticleSystem.MinMaxCurve(-4f, 4f); rot.z = new ParticleSystem.MinMaxCurve(-6f, 6f);
            var col = ps.collision;
            col.enabled = true; col.type = ParticleSystemCollisionType.World; col.mode = ParticleSystemCollisionMode.Collision3D;
            col.collidesWith = PrimalLayers.GroundMask; col.bounce = 0.15f; col.dampen = 0.8f; col.lifetimeLoss = 0f;
            col.quality = ParticleSystemCollisionQuality.Medium; col.radiusScale = 0.3f;
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh; r.mesh = mesh; r.sharedMaterial = Material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = true;
            r.alignment = ParticleSystemRenderSpace.World; r.enableGPUInstancing = false;
            ps.Play();
            return ps;
        }

        ParticleSystem CreateDrops(string n, float gravity)
        {
            var ps = Base(n, gravity);
            var limit = ps.limitVelocityOverLifetime;
            limit.enabled = true; limit.drag = 0.25f; limit.multiplyDragByParticleSize = false; limit.multiplyDragByParticleVelocity = true;
            var sol = ps.sizeOverLifetime; sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.7f), new Keyframe(0.1f, 1f), new Keyframe(0.85f, 0.9f), new Keyframe(1f, 0f)));
            var col = ps.collision;
            col.enabled = true; col.type = ParticleSystemCollisionType.World; col.mode = ParticleSystemCollisionMode.Collision3D;
            col.collidesWith = PrimalLayers.GroundMask; col.bounce = 0f; col.dampen = 1f; col.lifetimeLoss = 0.7f;
            col.quality = ParticleSystemCollisionQuality.Medium; col.radiusScale = 0.2f;
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = 0.02f; r.lengthScale = 1.1f; r.cameraVelocityScale = 0f;
            r.sharedMaterial = waterMat != null ? waterMat : Material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = true;
            r.sortMode = ParticleSystemSortMode.None;
            ps.Play();
            return ps;
        }

        // ------------------------------------------------------------------ eski API (imzalar ayni)

        /// <summary>Eskiden yuvarlak puf. Simdi: kan/su ise damla serpintisi, degilse yere yakin yassi kiymik serpintisi.</summary>
        public static void Burst(Vector3 pos, Vector3 dir, Color color, int count, float size, float speed, float spread = 0.6f, float life = 0.6f)
        {
            var f = I; f.Build();
            if (IsBlood(color)) { BloodGuess(pos, dir, count, speed); return; }
            if (IsWater(color)) { f.Droplets(f.mist, pos, dir, color, count, size * 0.35f, speed, spread, life); return; }
            f.Debris(pos, dir, color, Mathf.Max(2, count / 2), size, speed, spread, life);
        }

        /// <summary>Yere dusen parcalar (kan damlasi, toprak, tahta kiymigi).</summary>
        public static void Chunks(Vector3 pos, Vector3 dir, Color color, int count, float size, float speed, float spread = 0.7f, float life = 1.2f)
        {
            var f = I; f.Build();
            if (IsBlood(color)) { BloodGuess(pos, dir, count, speed); return; }
            if (IsWater(color)) { f.Droplets(f.drops, pos, dir, color, count, size * 0.6f, speed, spread, life); return; }
            f.Debris(pos, dir, color, count, size * 1.4f, speed, spread, life);
        }

        // ------------------------------------------------------------------ kan (PrimalLiquid)

        /// <summary>Eski cagrilar siddet vermez: parca sayisi ve hizdan tahmin. Ayni karede BloodHit gelirse o gecerli olur.</summary>
        static void BloodGuess(Vector3 pos, Vector3 dir, int count, float speed)
        {
            float sev = Mathf.Clamp01(count / 26f * Mathf.Clamp(speed / 4f, 0.4f, 1.2f));
            PrimalLiquid.I.Hit(pos, dir, Mathf.Min(sev, 0.58f), 1f, null, false, count <= 6);
        }

        /// <summary>Vurus kani. severity 0..1 (0.6 ustu nabizla atan fiskirma); size: hayvan buyuklugu carpani (~1).</summary>
        public static void BloodHit(Vector3 pos, Vector3 dir, float severity, Transform follow = null, float size = 1f)
        {
            PrimalLiquid.I.Hit(pos, dir, severity, size, follow, true);
            if (follow != null && Application.isPlaying) PrimalBleeder.Touch(follow);      // yaradan surekli kanama (fiziksel hacim)
        }

        /// <summary>Dogrudan yere kan birak (litre), zemin noktasi.</summary>
        public static void BloodFeed(Vector3 groundPoint, float litres) { PrimalLiquid.I.Feed(groundPoint, litres); }

        /// <summary>Atardamar: nabizla atan surekli akinti.</summary>
        public static void Spurt(Vector3 pos, Vector3 dir, float strength, Transform follow = null) { BloodHit(pos, dir, Mathf.Max(0.65f, strength), follow); }

        /// <summary>Asili damla: dolar, uzar, kopar, duser.</summary>
        public static void Drip(Vector3 pos, float size = 1f, Transform follow = null)
        {
            // fiziksel kanama (PrimalBleeder) bu hayvanin damlalarini hacmiyle zaten uretiyor: eski yolun ikinci damlasi cift sayilmasin
            if (follow != null && Application.isPlaying && follow.GetComponentInParent<PrimalBleeder>() != null) return;
            PrimalLiquid.I.AddDrip(pos, 0.011f * Mathf.Clamp(size, 0.5f, 2f), follow, 0.6f);
        }

        /// <summary>Bicak etin icindeyken her kare. a-b: acik kesik cizgisi (dunya), normal: govdeden disari, progress 0..1,
        /// stroke -1..1: bicagin cizgi boyunca hizi. follow: kanin yapisacagi transform.</summary>
        public static void CutFlow(Vector3 a, Vector3 b, Vector3 normal, float progress, float stroke, Transform follow)
        {
            PrimalLiquid.I.CutFlow(a, b, normal, progress, stroke, follow);
        }

        /// <summary>pieceN: kesit duzleminin parcaya bakan normali (dunya). Kan yalniz kalan govde derisinde akar (r15b).</summary>
        public static void CutFlow(Vector3 a, Vector3 b, Vector3 normal, float progress, float stroke, Transform follow, Vector3 pieceN)
        {
            PrimalLiquid.I.CutFlow(a, b, normal, progress, stroke, follow, pieceN);
        }

        static float knifeAt;
        /// <summary>Bicak etten cikmis, kanli: ucundan arada bir asili damla duser (cut cagirabilir, her kare). wet 0..1: ne kadar kanli
        /// (kesimden sonra ~10 sn icinde 0'a insin). tip: bicak ucu (dunya), knife: bicagin transformu (damla ona bagli buyur).</summary>
        public static void KnifeDrip(Vector3 tip, Transform knife, float wet)
        {
            if (wet < 0.05f || PrimalLiquid.Now < knifeAt) return;
            knifeAt = PrimalLiquid.Now + Mathf.Lerp(3.2f, 0.9f, wet) * Random.Range(0.8f, 1.25f);
            PrimalLiquid.I.AddDrip(tip, Mathf.Lerp(0.0022f, 0.0034f, wet), knife, Random.Range(0.55f, 0.9f));
        }

        /// <summary>Parca koptu: iki yuz arasinda uzayip kopan ince kan iplikleri + damlalar.</summary>
        public static void CutRelease(Vector3 center, Vector3 normal, float radius, Transform piece, Transform body)
        {
            PrimalLiquid.I.CutRelease(center, normal, radius, piece, body);
        }

        static bool IsBlood(Color c) { return c.r > 0.18f && c.r > c.g * 2.2f && c.r > c.b * 2.2f; }
        static bool IsWater(Color c) { return c.b > 0.8f && c.g > 0.8f && c.r > 0.7f; }

        // ------------------------------------------------------------------ uygulama

        void Droplets(ParticleSystem ps, Vector3 pos, Vector3 dir, Color color, int count, float size, float speed, float spread, float life)
        {
            if (ps == null) return;
            dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.up;
            var ep = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                Vector3 d = (dir + Random.insideUnitSphere * spread * 1.2f).normalized;
                float sp = speed * Random.Range(0.5f, 1.15f);
                ep.position = pos + Random.insideUnitSphere * size * 0.5f;
                ep.velocity = d * sp;
                ep.startSize = size * Random.Range(0.6f, 1.3f);
                ep.startLifetime = life * Random.Range(0.75f, 1.25f);
                float shade = Random.Range(0.85f, 1.1f);
                ep.startColor = new Color(color.r * shade, color.g * shade, color.b * shade, 1f);
                ps.Emit(ep, 1);
            }
        }

        void Debris(Vector3 pos, Vector3 dir, Color color, int count, float size, float speed, float spread, float life)
        {
            if (flakes == null) return;
            dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.up;
            var ep = new ParticleSystem.EmitParams();
            int n = Mathf.Clamp(count, 1, 24);
            float s = Mathf.Clamp(size * 0.18f, 0.025f, 0.09f);
            for (int i = 0; i < n; i++)
            {
                Vector3 h = Random.insideUnitSphere; h.y = 0f;
                if (h.sqrMagnitude < 1e-4f) h = Vector3.right;
                Vector3 d = (Flat(dir) * 0.6f + h.normalized * (0.6f + spread * 0.5f) + Vector3.up * Random.Range(0.25f, 0.7f)).normalized;
                ep.position = pos + h * 0.15f + Vector3.up * 0.05f;
                ep.velocity = d * speed * Random.Range(0.35f, 0.8f);
                float k = Random.Range(0.6f, 1.4f);
                ep.startSize3D = new Vector3(s * k, s * k * 0.3f, s * k * Random.Range(0.6f, 1.2f));
                ep.startLifetime = Mathf.Max(0.5f, life) * Random.Range(0.8f, 1.3f);
                float shade = Random.Range(0.75f, 1.05f);
                ep.startColor = new Color(color.r * shade, color.g * shade, color.b * shade, 0f);
                ep.rotation3D = new Vector3(Random.value * 360f, Random.value * 360f, Random.value * 360f);
                flakes.Emit(ep, 1);
            }
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.zero; }

        /// <summary>Test/render: ageHours once dokulmus gibi yer golu.</summary>
        public static void DebugDecal(Vector3 p, float size, float ageHours) { PrimalLiquid.I.Puddle(p, size, ageHours); }

        // ------------------------------------------------------------------ meshler

        /// <summary>Yassi, kirik kenarli kiymik (cap 1, kalinlik 1; boyut startSize3D ile).</summary>
        static Mesh BuildFlake()
        {
            var v = new List<Vector3>(); var t = new List<int>(); var c = new List<Color32>();
            int n = 5;
            v.Add(new Vector3(0, 0.5f, 0)); v.Add(new Vector3(0, -0.5f, 0));
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2f / n + Random.Range(-0.3f, 0.3f);
                float r = Random.Range(0.35f, 0.5f);
                v.Add(new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r));
            }
            for (int i = 0; i < n; i++)
            {
                int a = 2 + i, b = 2 + (i + 1) % n;
                t.Add(0); t.Add(b); t.Add(a);
                t.Add(1); t.Add(a); t.Add(b);
            }
            for (int i = 0; i < v.Count; i++) c.Add(new Color32(255, 255, 255, 0));
            var m = new Mesh { name = "FxFlake" };
            m.SetVertices(v); m.SetTriangles(t, 0); m.SetColors(c);
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

    }
}
