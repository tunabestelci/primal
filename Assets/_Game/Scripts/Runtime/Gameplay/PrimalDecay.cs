using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Les curumesi (oyun saatiyle, PrimalEcology.Hour; 1 oyun saati = 50 s):
    ///   taze (Rot01 0..0.12) -> sismis/koyulasmis (..0.35) -> curuyen: sinekler, yesilimsi gri, cokmus et (..0.8)
    ///   -> iskelet: deri erir, kemikler kalir (..1) -> kaldirma (RemoveHours, yakinda oyuncu yoksa).
    /// Gorunum PrimalWounds uzerinden shader'a (MaterialPropertyBlock). PrimalCarcass'a otomatik eklenir; kasaplik
    /// parcalari kaynagin yasini devralir. Les yiyici isiriklari (PrimalCarcass.Bite) burada yaraya donusur.
    /// </summary>
    public class PrimalDecay : MonoBehaviour
    {
        /// <summary>Olumden tamamen curumeye (Rot01 = 1) kadar oyun saati.</summary>
        public static float HoursTotal = 48f;
        /// <summary>Rot01 bu degerde iskelet asamasi (et kalmaz, yenmez).</summary>
        public const float BonesAt = 0.8f;
        /// <summary>Bu kadar oyun saatinden sonra kalinti kaldirilir (oyuncu yakinda degilse).</summary>
        public static float RemoveHours = 60f;
        /// <summary>Test / hizlandirma carpani.</summary>
        public static float Speed = 1f;

        // ------------------------------------------------------------------ oyun saati (toplam)

        static float clock, lastHour = -1f;
        static int lastFrame = -1;

        /// <summary>Oyun basindan beri gecen toplam oyun saati (gun donumu ve SetHour ileri atlamalari dahil).</summary>
        public static float GameHours { get { Tick(); return clock; } }

        static void Tick()
        {
            if (Time.frameCount == lastFrame) return;
            lastFrame = Time.frameCount;
            float h = PrimalEcology.Hour;
            if (lastHour < 0f) { lastHour = h; return; }
            float d = Mathf.Repeat(h - lastHour, 24f);
            lastHour = h;
            if (d < 12f) clock += d;      // geri atlama (SetHour ile geriye) sayilmaz
        }

        public static float RotFromHours(float h) { return Mathf.Clamp01(h / Mathf.Max(1f, HoursTotal)); }

        public static string StageSuffix(float rot)
        {
            if (rot < 0.12f) return "";
            if (rot < 0.35f) return "  · bayat";
            if (rot < BonesAt) return "  · çürük";
            return "  · iskelet";
        }

        /// <summary>Satis degeri carpani: bayat hafif, curuk agir duser; iskelet degersiz.</summary>
        public static float ValueFactor(float rot)
        {
            if (rot < 0.12f) return 1f;
            if (rot < 0.35f) return Mathf.Lerp(1f, 0.6f, Mathf.InverseLerp(0.12f, 0.35f, rot));
            if (rot < 0.6f) return Mathf.Lerp(0.6f, 0.12f, Mathf.InverseLerp(0.35f, 0.6f, rot));
            if (rot < BonesAt) return Mathf.Lerp(0.12f, 0f, Mathf.InverseLerp(0.6f, BonesAt, rot));
            return 0f;
        }

        static float biteFxAt;
        public static void OnBite(PrimalCarcass c, Vector3 at, float kg, Component biter)
        {
            if (c == null) return;
            var w = PrimalWounds.Get(c.gameObject);
            if (w != null) w.AddBite(at, kg, biter);
            PrimalFeedAnim.Play(biter, c, at, PrimalWounds.JawWidth(biter));
            var cam = Camera.main;
            if (cam != null && Time.time - biteFxAt > 0.15f && (cam.transform.position - at).sqrMagnitude < 70f * 70f)
            {
                biteFxAt = Time.time;
                Color b = Color.Lerp(PrimalFx.Blood, new Color(0.25f, 0.16f, 0.08f), c.Rot01);
                PrimalFx.Chunks(at, Vector3.up, b, 3 + Mathf.Min(6, (int)kg), 0.04f, 2.2f, 0.6f, 0.7f);
                PrimalSfx.Play(PrimalSfx.Id.Flesh, at, 0.45f, Random.Range(0.8f, 1.1f));
            }
        }

        /// <summary>Eti bitmis les: hemen iskelet asamasina gecer.</summary>
        public static void ForceBones(PrimalCarcass c)
        {
            if (c == null) return;
            c.AgeHours = Mathf.Max(c.AgeHours, BonesAt * HoursTotal + 0.01f);
        }

        /// <summary>Kasaplik parcasi kaynaktan yas ve yenmis et oranini devralir.</summary>
        public static void InheritPiece(PrimalCarcass parent, PrimalCarcass piece, float kg)
        {
            if (parent == null || piece == null) return;
            piece.AgeHours = parent.AgeHours;
            piece.InjuryFactor = parent.EffectiveInjuryFactor;   // enfekte lesi kesip tam fiyata satma acigi kapanir
            float ef = Mathf.Min(0.95f, parent.EatenFrac);
            if (ef > 0.001f)
            {
                float e = Mathf.Min(kg * ef / (1f - ef), parent.EatenKg);
                piece.EatenKg = e;
                parent.EatenKg -= e;
            }
        }

        // ------------------------------------------------------------------ bilesen

        PrimalCarcass carcass;
        PrimalWounds wounds;
        float lastClock, sizeM, pushAt;
        ParticleSystem flies;
        GameObject skeleton;
        bool removing;

        void Start()
        {
            carcass = GetComponent<PrimalCarcass>();
            wounds = PrimalWounds.Get(gameObject);
            lastClock = GameHours;
            if (wounds != null) sizeM = wounds.BodySize;
        }

        void Update()
        {
            if (carcass == null) { carcass = GetComponent<PrimalCarcass>(); if (carcass == null) return; }
            float now = GameHours;
            float dh = now - lastClock;
            lastClock = now;
            if (carcass.Sold || removing) return;
            if (dh > 0f) carcass.AgeHours += dh * Speed;
            float rot = carcass.Rot01;
            if (Time.time >= pushAt) { pushAt = Time.time + 0.5f; ApplyLook(rot); }
            UpdateFlies(rot);
            if (rot >= BonesAt - 0.04f && skeleton == null && !carcass.IsChunk) BuildSkeleton();
            float removeAt = carcass.IsChunk ? BonesAt * HoursTotal + 2f : RemoveHours;
            if (carcass.AgeHours >= removeAt && carcass.Holders.Count == 0 && !PlayerNear(40f)) StartCoroutine(Remove());
        }

        /// <summary>Curume gorunumunu hemen uygula (test/render icin de kullanilir).</summary>
        public void ApplyLook(float rot)
        {
            if (carcass == null) carcass = GetComponent<PrimalCarcass>();
            if (wounds == null) wounds = PrimalWounds.Get(gameObject);
            if (wounds == null) return;
            if (sizeM <= 0f) sizeM = wounds.BodySize;
            float bloat = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.06f, 0.22f, rot)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.32f, 0.48f, rot)));
            float eaten = carcass != null ? carcass.EatenFrac : 0f;
            float sag = Mathf.Max(Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 0.8f, rot)), Mathf.Clamp01(eaten * 1.2f) * 0.6f);
            wounds.SetDecay(rot, bloat * (1f - eaten), sag, sizeM);
            wounds.Push();
            if (Mathf.Abs(rot - capRot) > 0.02f) { capRot = rot; TintCaps(rot); }
        }

        float capRot = -1f;
        static MaterialPropertyBlock capMpb;
        static readonly int MeatId = Shader.PropertyToID("_Meat"), MeatDarkId = Shader.PropertyToID("_MeatDark"), FatId = Shader.PropertyToID("_Fat"), GlossId = Shader.PropertyToID("_Gloss");

        /// <summary>Kesit kapaklari (Primal/MeatCut) da curur: kas kahverengi-gri, yag sararir, parlama kaybolur.</summary>
        void TintCaps(float rot)
        {
            float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.05f, 0.7f, rot));
            if (capMpb == null) capMpb = new MaterialPropertyBlock();
            foreach (var r in GetComponentsInChildren<MeshRenderer>())
            {
                var m = r.sharedMaterial;
                if (m == null || m.shader == null || m.shader.name != "Primal/MeatCut") continue;
                r.GetPropertyBlock(capMpb);
                capMpb.SetColor(MeatId, Color.Lerp(new Color(0.47f, 0.07f, 0.065f), new Color(0.24f, 0.17f, 0.1f), k));
                capMpb.SetColor(MeatDarkId, Color.Lerp(new Color(0.30f, 0.04f, 0.04f), new Color(0.13f, 0.1f, 0.06f), k));
                capMpb.SetColor(FatId, Color.Lerp(new Color(0.93f, 0.83f, 0.68f), new Color(0.6f, 0.56f, 0.38f), k));
                capMpb.SetFloat(GlossId, Mathf.Lerp(0.55f, 0.08f, k));
                r.SetPropertyBlock(capMpb);
            }
        }

        bool PlayerNear(float r)
        {
            Vector3 c = carcass.Center;
            foreach (var p in PrimalPlayer.All)
                if (p != null && (p.transform.position - c).sqrMagnitude < r * r) return true;
            return false;
        }

        // ------------------------------------------------------------------ sinekler

        void UpdateFlies(float rot)
        {
            float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.14f, 0.3f, rot)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.75f, 0.92f, rot)));
            var cam = Camera.main;
            bool near = cam != null && (cam.transform.position - carcass.Center).sqrMagnitude < 90f * 90f;
            if (k < 0.02f || !near)
            {
                if (flies != null && flies.isEmitting) flies.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                return;
            }
            if (flies == null) flies = MakeFlies();
            flies.transform.position = carcass.Center + Vector3.up * (0.25f + sizeM * 0.12f);
            var em = flies.emission;
            em.rateOverTime = 4f + 22f * k * Mathf.Clamp(sizeM / 2f, 0.6f, 2.5f);
            if (!flies.isEmitting) flies.Play();
        }

        /// <summary>Sinek suru (test/render icin de cagrilir).</summary>
        public ParticleSystem MakeFlies()
        {
            if (flies != null) return flies;
            if (sizeM <= 0f) sizeM = 2f;
            var go = new GameObject("Flies");
            go.transform.SetParent(transform, true);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.maxParticles = 80;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.5f, 5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.9f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.018f, 0.03f);
            main.startColor = new Color(0.03f, 0.03f, 0.025f);
            main.gravityModifier = 0f;
            var sh = ps.shape;
            sh.enabled = true;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = Mathf.Max(0.3f, sizeM * 0.35f);
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = new ParticleSystem.MinMaxCurve(2.2f);
            noise.frequency = 1.6f;
            noise.scrollSpeed = 1.2f;
            noise.quality = ParticleSystemNoiseQuality.Medium;
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.Local;
            vel.x = new ParticleSystem.MinMaxCurve(0f); vel.y = new ParticleSystem.MinMaxCurve(0f); vel.z = new ParticleSystem.MinMaxCurve(0f);
            vel.orbitalY = new ParticleSystem.MinMaxCurve(-1.6f, 1.6f);
            vel.radial = new ParticleSystem.MinMaxCurve(-0.25f, -0.05f);
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.1f), new GradientAlphaKey(1f, 0.85f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh;
            r.mesh = FlyMesh();
            var fx = PrimalFx.I;
            r.sharedMaterial = fx != null && fx.Material != null ? fx.Material : BoneMat();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.alignment = ParticleSystemRenderSpace.World;
            flies = ps;
            return ps;
        }

        static Mesh flyMesh;
        static Mesh FlyMesh()
        {
            if (flyMesh != null) return flyMesh;
            // kucuk govde + iki kanat (tek mesh, koyu govde / gri kanat)
            var v = new List<Vector3> { new Vector3(-0.5f, 0, -1f), new Vector3(0.5f, 0, -1f), new Vector3(0, 0.4f, 0), new Vector3(0, 0, 1f), new Vector3(0, -0.3f, 0),
                                        new Vector3(0, 0.1f, 0), new Vector3(-1.4f, 0.3f, -0.4f), new Vector3(-1.2f, 0.2f, 0.4f), new Vector3(1.4f, 0.3f, -0.4f), new Vector3(1.2f, 0.2f, 0.4f) };
            var t = new List<int> { 0, 2, 1, 0, 3, 2, 1, 2, 3, 0, 1, 4, 0, 4, 3, 1, 3, 4, 5, 6, 7, 5, 7, 6, 5, 9, 8, 5, 8, 9 };
            var cols = new List<Color>();
            for (int i = 0; i < v.Count; i++) cols.Add(i >= 5 ? new Color(0.35f, 0.38f, 0.4f) : new Color(0.05f, 0.06f, 0.04f));
            flyMesh = new Mesh { name = "Fly" };
            flyMesh.SetVertices(v); flyMesh.SetTriangles(t, 0); flyMesh.SetColors(cols);
            flyMesh.RecalculateNormals(); flyMesh.RecalculateBounds();
            return flyMesh;
        }

        // ------------------------------------------------------------------ iskelet

        static Material boneMat;
        static Mesh capsule, sphere, ribMesh;

        static Material BoneMat()
        {
            if (boneMat != null) return boneMat;
            var sh = Shader.Find("Primal/LowPolyLit") ?? Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            boneMat = new Material(sh) { name = "PrimalBone" };
            var c = new Color(0.95f, 0.88f, 0.7f);
            if (boneMat.HasProperty("_ShadowTint")) boneMat.SetColor("_ShadowTint", new Color(0.78f, 0.72f, 0.66f));
            if (boneMat.HasProperty("_BaseColor")) boneMat.SetColor("_BaseColor", c);
            if (boneMat.HasProperty("_Color")) boneMat.SetColor("_Color", c);
            if (boneMat.HasProperty("_UseVertexColor")) boneMat.SetFloat("_UseVertexColor", 0f);
            if (boneMat.HasProperty("_FlatShading")) { boneMat.SetFloat("_FlatShading", 0f); boneMat.DisableKeyword("_FLATSHADING_ON"); }
            if (boneMat.HasProperty("_WindStrength")) boneMat.SetFloat("_WindStrength", 0f);
            if (boneMat.HasProperty("_Smoothness")) boneMat.SetFloat("_Smoothness", 0.2f);
            return boneMat;
        }

        static Mesh Builtin(ref Mesh cache, PrimitiveType t)
        {
            if (cache != null) return cache;
            var g = GameObject.CreatePrimitive(t);
            cache = g.GetComponent<MeshFilter>().sharedMesh;
            if (Application.isPlaying) Destroy(g); else DestroyImmediate(g);
            return cache;
        }

        /// <summary>Kaburga: Z eksenine dik duzlemde, (0,-1,0) merkezli birim halka; ust (omurga) bosluklu.</summary>
        static Mesh RibMesh()
        {
            if (ribMesh != null) return ribMesh;
            const int seg = 20, ring = 6;
            var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>();
            float a0 = 105f * Mathf.Deg2Rad, a1 = 435f * Mathf.Deg2Rad;
            for (int i = 0; i <= seg; i++)
            {
                float a = Mathf.Lerp(a0, a1, i / (float)seg);
                Vector3 c = new Vector3(Mathf.Cos(a), -1f + Mathf.Sin(a), 0f);
                Vector3 radial = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                float tube = 0.06f * (1f - 0.35f * Mathf.Abs(i / (float)seg - 0.5f) * 2f);
                for (int k = 0; k < ring; k++)
                {
                    float b = k / (float)ring * Mathf.PI * 2f;
                    Vector3 d = radial * Mathf.Cos(b) + Vector3.forward * Mathf.Sin(b) * 0.7f;
                    v.Add(c + d * tube); n.Add(d.normalized);
                }
            }
            for (int i = 0; i < seg; i++)
                for (int k = 0; k < ring; k++)
                {
                    int a = i * ring + k, b = i * ring + (k + 1) % ring, c = a + ring, d = b + ring;
                    t.Add(a); t.Add(c); t.Add(b); t.Add(b); t.Add(c); t.Add(d);
                }
            ribMesh = new Mesh { name = "Rib" };
            ribMesh.SetVertices(v); ribMesh.SetNormals(n); ribMesh.SetTriangles(t, 0); ribMesh.RecalculateBounds();
            return ribMesh;
        }

        static Transform FindDeep(Transform t, string n)
        {
            if (t.name == n) return t;
            for (int i = 0; i < t.childCount; i++) { var r = FindDeep(t.GetChild(i), n); if (r != null) return r; }
            return null;
        }

        void Piece(Transform parent, Mesh mesh, Vector3 pos, Quaternion rot, Vector3 scale)
        {
            var g = new GameObject("Bone");
            g.layer = gameObject.layer;
            g.transform.SetParent(parent, false);
            g.transform.position = pos; g.transform.rotation = rot;
            var ls = parent.lossyScale;
            g.transform.localScale = new Vector3(scale.x / Mathf.Max(1e-4f, ls.x), scale.y / Mathf.Max(1e-4f, ls.y), scale.z / Mathf.Max(1e-4f, ls.z));
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = g.AddComponent<MeshRenderer>();
            r.sharedMaterial = BoneMat();
        }

        /// <summary>Iskelet: kemik zincirleri boyunca uzun kemikler, govdede kaburga kafesi, basta kafatasi. Kemiklere
        /// cocuk (ragdoll ile hareket eder). Kasaplikta kesilmis uzuvlar / dilimlenmis govde atlanir.</summary>
        public void BuildSkeleton()
        {
            if (skeleton != null) return;
            skeleton = new GameObject("SkeletonMarker");
            skeleton.transform.SetParent(transform, false);
            if (wounds == null) wounds = PrimalWounds.Get(gameObject);
            if (sizeM <= 0f) sizeM = wounds != null ? wounds.BodySize : 2f;
            var hips = FindDeep(transform, "Hips");
            if (hips == null) return;
            var bu = GetComponent<PrimalButcher>();
            bool torsoOk = bu == null || !bu.TorsoTouched;
            Vector3 bodyC = RendererCenter();
            var all = hips.GetComponentsInChildren<Transform>();
            var set = new HashSet<Transform>(all);
            Builtin(ref capsule, PrimitiveType.Capsule);
            Builtin(ref sphere, PrimitiveType.Sphere);
            float maxThick = sizeM * 0.03f;
            foreach (var b in all)
            {
                if (b == null || b == hips || b.parent == null || !set.Contains(b.parent)) continue;
                string nm = b.name;
                if (nm.StartsWith("Ear") || nm.StartsWith("Jaw") || nm.StartsWith("Trunk") || nm == "Bone" || nm == "Flies") continue;
                if (bu != null && bu.BoneRemoved(b)) continue;
                bool torsoBone = nm == "Spine" || nm.StartsWith("Neck");
                if (torsoBone && !torsoOk) continue;
                Vector3 a = b.parent.position, c = b.position;
                float len = (c - a).magnitude;
                if (len < sizeM * 0.03f) continue;
                float th = Mathf.Clamp(len * (torsoBone ? 0.16f : 0.11f), 0.012f, maxThick);
                Piece(b.parent, capsule, (a + c) * 0.5f, Quaternion.FromToRotation(Vector3.up, (c - a) / len), new Vector3(th, len * 0.5f + th * 0.5f, th));
            }
            // kafatasi + alt cene
            var head = FindDeep(hips, "Head");
            if (head != null && (bu == null || !bu.BoneRemoved(head)))
            {
                Vector3 dir = head.parent != null ? (head.position - head.parent.position) : transform.forward;
                if (dir.sqrMagnitude < 1e-6f) dir = transform.forward;
                dir.Normalize();
                float hs = sizeM * 0.075f;
                Piece(head, sphere, head.position + dir * hs * 0.8f, Quaternion.LookRotation(dir), new Vector3(hs * 0.9f, hs * 0.8f, hs * 1.9f));
                var jaw = FindDeep(head, "Jaw");
                if (jaw != null) Piece(jaw, capsule, jaw.position + dir * hs * 0.7f, Quaternion.FromToRotation(Vector3.up, dir), new Vector3(hs * 0.35f, hs * 0.9f, hs * 0.35f));
            }
            // kaburga kafesi: Spine -> Neck1 (gogus) ve Hips -> Spine (bel, kisa kaburgalar)
            if (torsoOk)
            {
                var spine = FindDeep(hips, "Spine");
                var neck = FindDeep(hips, "Neck1") ?? head;
                if (spine != null)
                {
                    RibRow(spine, spine.position, neck != null ? neck.position : spine.position + (spine.position - hips.position), bodyC, 9, 1f);
                    RibRow(hips, hips.position, spine.position, bodyC, 3, 0.7f);
                }
            }
        }

        Vector3 RendererCenter()
        {
            Bounds b = new Bounds(transform.position, Vector3.zero); bool any = false;
            foreach (var r in GetComponentsInChildren<Renderer>())
            {
                if (r is ParticleSystemRenderer || r.name == "Bone") continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            return b.center;
        }

        void RibRow(Transform parent, Vector3 a, Vector3 c, Vector3 bodyC, int count, float scaleK)
        {
            Vector3 ax = c - a;
            float L = ax.magnitude;
            if (L < 1e-3f) return;
            ax /= L;
            // sirt yonu: omurgadan govde merkezine dogru olanin tersi
            Vector3 mid = (a + c) * 0.5f;
            Vector3 down = Vector3.ProjectOnPlane(bodyC - mid, ax);
            if (down.sqrMagnitude < 1e-4f) down = Vector3.ProjectOnPlane(Vector3.down, ax);
            float R = Mathf.Clamp(down.magnitude, sizeM * 0.07f, sizeM * 0.17f) * scaleK;
            down.Normalize();
            Vector3 up = -down;
            for (int i = 0; i < count; i++)
            {
                float f = (i + 0.5f) / count;
                Vector3 p = Vector3.Lerp(a, c, f);
                float k = Mathf.Lerp(0.75f, 1f, Mathf.Sin(f * Mathf.PI));       // ortada en genis
                Quaternion q = Quaternion.LookRotation(ax, up);
                Piece(parent, RibMesh(), p, q, new Vector3(R * k * 0.9f, R * k * 0.95f, R * k));
            }
        }

        // ------------------------------------------------------------------ kaldirma

        System.Collections.IEnumerator Remove()
        {
            removing = true;
            foreach (var b in GetComponentsInChildren<Rigidbody>()) { b.isKinematic = true; b.detectCollisions = false; }
            foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
            if (flies != null) flies.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            Transform top = transform;
            var hips = FindDeep(transform, "Hips");
            if (hips != null && hips.GetComponent<Rigidbody>() != null) top = hips;
            float t = 0f, sink = 0.6f + sizeM * 0.3f;
            while (t < 4f)
            {
                float dt = Time.deltaTime;
                t += dt;
                top.position += Vector3.down * sink / 4f * dt;
                yield return null;
            }
            Destroy(gameObject);
        }
    }
}
