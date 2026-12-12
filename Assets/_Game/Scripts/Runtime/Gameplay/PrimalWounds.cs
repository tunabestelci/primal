using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Primal.Gameplay
{
    /// <summary>
    /// Mesh'e uv3 = bind (dinlenme) pozu kose konumu ekler. Yara/curume shader'i bu konumla calisir: iskelet nasil
    /// oynarsa oynasin yara derinin ayni yerinde kalir. Tur basina tek kopya (paylasilir).
    /// </summary>
    public static class PrimalRestUV
    {
        static readonly Dictionary<Mesh, Mesh> cache = new Dictionary<Mesh, Mesh>();

        public static bool Has(Mesh m) { return m != null && m.HasVertexAttribute(VertexAttribute.TexCoord3); }

        public static void Ensure(SkinnedMeshRenderer smr)
        {
            if (smr == null || smr.sharedMesh == null) return;
            var src = smr.sharedMesh;
            if (Has(src) || !src.isReadable) return;
            Mesh m;
            if (!cache.TryGetValue(src, out m) || m == null)
            {
                m = Object.Instantiate(src);
                m.name = src.name;
                m.SetUVs(3, Build(src, smr.bones));
                cache[src] = m;
            }
            smr.sharedMesh = m;
        }

        /// <summary>xyz = dinlenme konumu; w = curume cokmesi / isirik itmesi agirligi. Ince ya da sert parcalar (kulak,
        /// toynak, kil kilidi kartlari, goz/dis/boynuz) itilmez: normal boyunca itilince iki yuzlu ince kabuk ikiye ayriliyordu.</summary>
        static List<Vector4> Build(Mesh src, Transform[] bones)
        {
            var v = src.vertices;
            var bw = src.boneWeights;
            var col = src.colors;
            var u1 = new List<Vector2>(); src.GetUVs(1, u1);
            var bk = new float[bones != null ? bones.Length : 0];
            for (int i = 0; i < bk.Length; i++) bk[i] = BoneK(bones[i] != null ? bones[i].name : "");
            var res = new List<Vector4>(v.Length);
            for (int i = 0; i < v.Length; i++)
            {
                float w = 0.3f;
                if (bw.Length == v.Length && bk.Length > 0)
                {
                    var b = bw[i];
                    w = b.weight0 * bk[Mathf.Clamp(b.boneIndex0, 0, bk.Length - 1)] + b.weight1 * bk[Mathf.Clamp(b.boneIndex1, 0, bk.Length - 1)]
                      + b.weight2 * bk[Mathf.Clamp(b.boneIndex2, 0, bk.Length - 1)] + b.weight3 * bk[Mathf.Clamp(b.boneIndex3, 0, bk.Length - 1)];
                }
                if (col.Length == v.Length && col[i].a > 0.05f) w = 0f;          // goz, dis, boynuz, tirnak
                if (u1.Count == v.Length && u1[i].y > 1e-4f) w = 0f;             // kil kilidi kartlari
                res.Add(new Vector4(v[i].x, v[i].y, v[i].z, w));
            }
            return res;
        }

        static float BoneK(string n)
        {
            if (n == "Spine" || n == "Hips") return 1f;
            if (n.StartsWith("Neck")) return 0.7f;
            if (n.StartsWith("UpperArm") || n.StartsWith("Thigh")) return 0.55f;
            if (n.StartsWith("Tail")) return 0.3f;
            if (n == "Head") return 0.3f;
            if (n.StartsWith("Forearm") || n.StartsWith("Shin") || n == "Jaw") return 0.2f;
            if (n.StartsWith("Ear") || n.StartsWith("Cannon") || n.StartsWith("Hoof") || n.StartsWith("Trunk")) return 0.03f;
            return 0.25f;
        }

        public static Vector3[] Read(Mesh m)
        {
            var f = ReadFull(m);
            if (f == null) return null;
            var r = new Vector3[f.Length];
            for (int i = 0; i < f.Length; i++) r[i] = f[i];
            return r;
        }

        public static Vector4[] ReadFull(Mesh m)
        {
            if (!Has(m) || !m.isReadable) return null;
            var l = new List<Vector4>(m.vertexCount);
            m.GetUVs(3, l);
            return l.Count == m.vertexCount ? l.ToArray() : null;
        }
    }

    /// <summary>
    /// Kalici deri yaralari: canli hayvanda darbe noktasinda kanli kesik -> oyun saatleriyle kabuk -> acik renkli yara izi
    /// (kalici). Leste les yiyicilerin isirik kraterleri (et + kaburga). Olumde iyilesme durur; yaralar lese, kasaplikta
    /// parcalara gecer. Ayrica curume parametreleri (PrimalDecay yazar). Hepsi MaterialPropertyBlock ile Primal/Creature
    /// ve Primal/CreatureFur shader'ina gider (PrimalCreatureCommon.hlsl).
    /// </summary>
    [DisallowMultipleComponent]
    public partial class PrimalWounds : MonoBehaviour
    {
        public const int Max = 16;
        /// <summary>Taze kesikten yara izine (oyun saati). 0-~3.5 sa kan, ~10 sa kabuk, ~24 sa iz.</summary>
        public static float HealHours = 30f;

        public enum WoundKind { Gash = 0, Bite = 1, Eye = 2, Bruise = 3 }

        [System.Serializable]
        public struct Wound
        {
            public Vector3 Pos, Dir;      // dinlenme uzayi
            public float Radius;          // dinlenme birimi
            public float Elong, Born, Depth, Seed, Kg;
            public WoundKind Kind;        // Gash: saldiriya uyan desen (Mark), digerleri sabit bicim
            public PrimalWoundMarks.Mark Mark;
            public float Sev;             // 0..1: hafif vurusta yalniz en derin elemanlar deriyi acar
            public Vector3 Nrm, Down;     // dinlenme: deri normali ve acildigi andaki yercekimi yonu
            public float T0;              // acilis ani (sn, PrimalLiquid.Now): akinti buradan buyur
            public Vector4 RunA, RunB;    // akinti cikislari (yan, asagi)x3, iz yaricapi, boy (dinlenme birimi)
            public Transform Anchor;      // damlama icin en yakin kemik (yalniz canli)
            public Vector3 AnchorLocal;
        }

        /// <summary>Enfeksiyon 0..1 (PrimalInjury'den; olumde donar, parcalara gecer) ve kanama 0..1 (cizgi boyu, damlama).</summary>
        public float Infection, Bleed01;
        /// <summary>Dinlenme (mesh) uzayinda yercekimi asagisi ve govde ileri yonu (Blender eksenleri Y-yukari degil).</summary>
        public Vector3 RestDown, RestFwd;

        public readonly List<Wound> Wounds = new List<Wound>();
        /// <summary>Olum anindaki oyun saati: iyilesme durur (-1 canli).</summary>
        public float FrozenAt = -1f;
        public bool IsDead { get { return FrozenAt >= 0f; } }

        // curume (PrimalDecay)
        float rot, bloat, sag, sizeM;

        Renderer rend;
        Mesh mapMesh; Vector3[] mapRest, mapLocal, mapNrm; bool[] mapHard; float mpr = -1f; Mesh bake;
        MaterialPropertyBlock mpb;
        bool dirty = true;
        float pushAt, lastAdd = -10f;

        static readonly Vector4[] tP = new Vector4[Max], tD = new Vector4[Max], tA = new Vector4[Max], tN = new Vector4[Max], tF = new Vector4[Max], tR = new Vector4[Max], tQ = new Vector4[Max];
        static readonly int NrmId = Shader.PropertyToID("_WoundNrm"), FlowId = Shader.PropertyToID("_WoundFlow"), RunAId = Shader.PropertyToID("_WoundRunA"), RunBId = Shader.PropertyToID("_WoundRunB");
        static readonly int PosId = Shader.PropertyToID("_WoundPos"), DirId = Shader.PropertyToID("_WoundDir"), DataId = Shader.PropertyToID("_WoundData");
        static readonly int StateId = Shader.PropertyToID("_SkinState"), DecayId = Shader.PropertyToID("_Decay");
        static readonly int DownId = Shader.PropertyToID("_WoundDown"), FwdId = Shader.PropertyToID("_WoundFwd");

        /// <summary>Kok (dik duran hayvan) yonlerini mesh uzayina cevir; bir kez.</summary>
        public void RestAxes()
        {
            if (RestDown.sqrMagnitude > 0.5f) return;
            FindRenderer();
            if (rend == null) { RestDown = Vector3.down; RestFwd = Vector3.forward; return; }
            var t = rend.transform; Transform root = transform;
            RestDown = t.InverseTransformDirection(-root.up).normalized;
            RestFwd = t.InverseTransformDirection(root.forward).normalized;
        }

        public float Now { get { return FrozenAt >= 0f ? FrozenAt : PrimalDecay.GameHours; } }
        public float Heal01(Wound w) { return w.Kind == WoundKind.Bite ? 0f : Mathf.Clamp01((Now - w.Born) / Mathf.Max(0.01f, HealHours)); }

        public static PrimalWounds Get(GameObject go, bool create = true)
        {
            if (go == null) return null;
            var w = go.GetComponent<PrimalWounds>();
            if (w == null && create) w = go.AddComponent<PrimalWounds>();
            return w;
        }

        // ------------------------------------------------------------------ kancalar

        /// <summary>Kurbanin govde colliderlari (ragdoll kapsulleri) uzerinde p'ye en yakin nokta: boynuz/kulak ucuna degil
        /// deriye yara acilsin.</summary>
        public static Vector3 SurfacePoint(GameObject victim, Vector3 p)
        {
            Vector3 best = p; float bd = float.MaxValue;
            foreach (var c in victim.GetComponentsInChildren<Collider>())
            {
                if (c == null || !c.enabled || c.isTrigger) continue;
                if (c is MeshCollider && !((MeshCollider)c).convex) continue;
                Vector3 q = c.ClosestPoint(p);
                float d = (q - p).sqrMagnitude;
                if (d < bd) { bd = d; best = q; }
            }
            return best;
        }

        public void Freeze() { if (FrozenAt < 0f) { FrozenAt = PrimalDecay.GameHours; dirty = true; } }

        public static void CopyTo(GameObject src, GameObject dst)
        {
            if (src == null || dst == null) return;
            var s = src.GetComponent<PrimalWounds>();
            if (s == null) return;
            var d = Get(dst);
            d.Wounds.Clear();
            d.Wounds.AddRange(s.Wounds);
            d.FrozenAt = s.FrozenAt;
            d.mpr = s.MetersPerRest;
            d.rot = s.rot; d.bloat = s.bloat; d.sag = s.sag;
            d.Infection = s.Infection; d.Bleed01 = 0f;
            s.RestAxes(); d.RestDown = s.RestDown; d.RestFwd = s.RestFwd;
            d.dirty = true;
        }

        public float MetersPerRest
        {
            get
            {
                if (mpr > 0f) return mpr;
                FindRenderer();
                return rend != null ? Mathf.Max(1e-4f, rend.transform.lossyScale.x) : 1f;
            }
        }

        public float BodySize
        {
            get
            {
                FindRenderer();
                if (rend == null) return 2f;
                return Mathf.Max(0.3f, rend.bounds.size.magnitude * 0.6f);
            }
        }

        /// <summary>Curume gorunumu (PrimalDecay). sizeMeters = olcek (cokme / siskinlik miktari).</summary>
        public void SetDecay(float rot01, float bloat01, float sag01, float sizeMeters)
        {
            if (Mathf.Abs(rot01 - rot) < 0.001f && Mathf.Abs(bloat01 - bloat) < 0.002f && Mathf.Abs(sag01 - sag) < 0.002f && Mathf.Abs(sizeMeters - sizeM) < 0.01f) return;
            rot = rot01; bloat = bloat01; sag = sag01; sizeM = sizeMeters;
            dirty = true;
        }

        // ------------------------------------------------------------------ yara ekleme

        /// <summary>Les yiyici isirigi: krater ayni yerde buyur (kopan et miktariyla).</summary>
        public void AddBite(Vector3 worldPoint, float kg) { AddBite(worldPoint, kg, null); }

        /// <summary>Cene bicimli isirik: krater isiranin cene genisligine gore elips (dis sirasi yayi + yirtik kenar),
        /// ekseni isiranin sag yonu. Ayni yere tekrar isirik krateri buyutur (deri kenardan soyulur, et/yag, sonra kemik).</summary>
        public void AddBite(Vector3 worldPoint, float kg, Component biter)
        {
            int i, j; Vector3 restI, restJ;
            Vector3 axis = biter != null ? biter.transform.right : Vector3.right;
            float jawW = JawWidth(biter);
            if (!Locate(worldPoint, axis, Mathf.Max(0.1f, jawW * 0.5f), out i, out j, out restI, out restJ)) return;
            float m = MetersPerRest;
            float size = BodySize;
            Vector3 rd = restJ - restI;
            rd = rd.sqrMagnitude > 1e-10f ? rd.normalized : Vector3.right;
            for (int k = 0; k < Wounds.Count; k++)
            {
                var o = Wounds[k];
                if (o.Kind != WoundKind.Bite) continue;
                if ((o.Pos - restI).sqrMagnitude > o.Radius * o.Radius * 1.1f) continue;
                o.Kg += kg;
                float rw = Mathf.Max(BiteRadius(o.Kg, size), jawW * 0.5f);
                o.Radius = Mathf.Max(o.Radius, rw / m); o.Depth = rw * 0.5f;
                Wounds[k] = o; dirty = true;
                return;
            }
            float r0 = biter != null ? Mathf.Max(jawW * 0.5f, BiteRadius(kg, size) * 0.8f) : BiteRadius(kg, size);
            r0 = Mathf.Min(r0, size * 0.17f);
            Add(new Wound { Pos = restI, Dir = rd, Radius = r0 / m, Elong = biter != null ? 1.45f : 1f, Born = Now, Depth = r0 * 0.5f, Seed = Random.value * 10f, Kg = kg, Kind = WoundKind.Bite });
        }

        /// <summary>Isiranin cene genisligi (m): bas kemigi colliderinin / govdenin boyutundan.</summary>
        public static float JawWidth(Component biter)
        {
            if (biter == null) return 0.2f;
            var rig = biter.GetComponent<PrimalCreatureRig>();
            if (rig != null && rig.HeadBone != null)
            {
                var c = rig.HeadBone.GetComponent<Collider>();
                if (c != null) return Mathf.Clamp(Mathf.Min(c.bounds.size.x, c.bounds.size.z) * 0.85f, 0.06f, 1.2f);
            }
            var w = biter.GetComponent<PrimalWounds>();
            float s = w != null ? w.BodySize : 2f;
            return Mathf.Clamp(s * 0.09f, 0.06f, 1.2f);
        }

        // ------------------------------------------------------------------ PrimalInjury (yansima: ai'nin sinifi yoksa da derlenir)

        static System.Type injT; static bool injLooked;
        static System.Reflection.FieldInfo fBleed, fVis, fInf, fEyeL, fEyeR, fLegs;
        float injAt;

        static void InjLookup()
        {
            if (injLooked) return; injLooked = true;
            foreach (var a in System.AppDomain.CurrentDomain.GetAssemblies())
            {
                injT = a.GetType("Primal.Gameplay.PrimalInjury");
                if (injT != null) break;
            }
            if (injT == null) return;
            fBleed = injT.GetField("BleedPerHour"); fVis = injT.GetField("BleedVisual01"); fInf = injT.GetField("Infection01");
            fEyeL = injT.GetField("LeftEyeLost"); fEyeR = injT.GetField("RightEyeLost"); fLegs = injT.GetField("BrokenLegMask");
        }

        /// <summary>Canliyken saniyede bir: kanama/enfeksiyon degerleri, goz kaybi ve kirik bacak yaralari (bir kez eklenir, kalici).</summary>
        void SyncInjury()
        {
            if (IsDead || Time.time < injAt) return;
            injAt = Time.time + 1f;
            InjLookup();
            float bleed = 0f;
            foreach (var w in Wounds) if ((w.Kind == WoundKind.Gash || w.Kind == WoundKind.Eye) && Heal01(w) < 0.06f) bleed = Mathf.Max(bleed, 0.45f);
            if (injT != null)
            {
                var inj = GetComponent(injT);
                if (inj != null)
                {
                    if (fVis != null) bleed = Mathf.Clamp01((float)fVis.GetValue(inj));            // round 15: turun boyundan bagimsiz gorsel kanama
                    else if (fBleed != null) bleed = Mathf.Clamp01((float)fBleed.GetValue(inj) / 0.25f);
                    float inf = fInf != null ? (float)fInf.GetValue(inj) : 0f;
                    if (Mathf.Abs(inf - Infection) > 0.02f) { Infection = inf; dirty = true; }
                    if (fEyeL != null && (bool)fEyeL.GetValue(inj)) AddEye(true);
                    if (fEyeR != null && (bool)fEyeR.GetValue(inj)) AddEye(false);
                    if (fLegs != null) { int mask = (int)fLegs.GetValue(inj); for (int b = 0; b < 4; b++) if ((mask & (1 << b)) != 0) AddBruise(b); }
                }
            }
            if (Mathf.Abs(bleed - Bleed01) > 0.05f) { Bleed01 = bleed; dirty = true; }
        }

        bool Has(WoundKind k, float tag) { foreach (var w in Wounds) if (w.Kind == k && Mathf.Abs(w.Kg - tag) < 0.01f) return true; return false; }

        /// <summary>Bos goz cukuru + yara izi. left: hayvanin sol gozu (dinlenme -X).</summary>
        public void AddEye(bool left)
        {
            float tag = left ? 1f : 2f;
            if (Has(WoundKind.Eye, tag)) return;
            Vector3 c; float r;
            if (!EyeRest(left, out c, out r)) return;
            var w = new Wound { Pos = c, Dir = Vector3.forward, Radius = r, Elong = 1f, Born = Now, Depth = r * MetersPerRest * 0.55f, Seed = Random.value * 10f, Kg = tag, Kind = WoundKind.Eye, T0 = PrimalLiquid.Now, Sev = 0.5f };
            EyeRuns(ref w, left);
            Add(w);
        }

        /// <summary>Kirik bacakta morluk + sislik. bit: 0 FL, 1 FR, 2 HL, 3 HR.</summary>
        public void AddBruise(int bit)
        {
            float tag = 10f + bit;
            if (Has(WoundKind.Bruise, tag)) return;
            var smr = rend as SkinnedMeshRenderer;
            if (smr == null) { FindRenderer(); smr = rend as SkinnedMeshRenderer; }
            if (smr == null || smr.sharedMesh == null) return;
            string[] up = { "UpperArm_L", "UpperArm_R", "Thigh_L", "Thigh_R" };
            var bones = smr.bones; var bp = smr.sharedMesh.bindposes;
            int ui = -1;
            for (int k = 0; k < bones.Length; k++) if (bones[k] != null && bones[k].name == up[bit]) { ui = k; break; }
            if (ui < 0 || bp.Length != bones.Length) return;
            // alt bacak: ust kemigin cocugu; morluk alt kemigin ortasinda
            int li = -1;
            for (int k = 0; k < bones.Length; k++) if (bones[k] != null && bones[k].parent == bones[ui]) { li = k; break; }
            int lc = -1;
            if (li >= 0) for (int k = 0; k < bones.Length; k++) if (bones[k] != null && bones[k].parent == bones[li]) { lc = k; break; }
            Vector3 a = bp[li >= 0 ? li : ui].inverse.MultiplyPoint3x4(Vector3.zero);
            Vector3 b = lc >= 0 ? bp[lc].inverse.MultiplyPoint3x4(Vector3.zero) : a + Vector3.down * 0.3f;
            Vector3 c = Vector3.Lerp(a, b, 0.45f);
            float r = Mathf.Max((b - a).magnitude * 0.55f, 0.02f);
            Add(new Wound { Pos = c, Dir = (b - a).normalized, Radius = r, Elong = 1f, Born = Now, Depth = r * MetersPerRest * 0.12f, Seed = Random.value * 10f, Kg = tag, Kind = WoundKind.Bruise });
        }

        static readonly Dictionary<Mesh, Vector4[]> eyeCache = new Dictionary<Mesh, Vector4[]>();

        /// <summary>
        /// Goz kureleri: Blender eye_part her gozu ayri, kusursuz bir kure adasi (162 kose) olarak kurar; isik noktalari daha kucuk kurelerdir.
        /// Bas kemigine bagli ada ada gezilir, her yanda en buyuk kusursuz kure gozdur (renkten bagimsiz: sari gozlu turler de bulunur).
        /// </summary>
        public bool EyeRest(bool left, out Vector3 c, out float r)
        {
            c = Vector3.zero; r = 0f;
            FindRenderer();
            var smr = rend as SkinnedMeshRenderer;
            if (smr == null || smr.sharedMesh == null) return false;
            var m = smr.sharedMesh;
            Vector4[] e;
            if (!eyeCache.TryGetValue(m, out e))
            {
                e = FindEyeSpheres(m, smr.bones, smr.transform.InverseTransformDirection(transform.right));
                eyeCache[m] = e;
            }
            var ev = e[left ? 0 : 1];
            if (ev.w <= 0f) return false;
            c = ev; r = ev.w * 2.6f;      // shader cukuru ~0.66r = 1.7 goz yaricapi: goz kuresi (shader atar) ve kapaklar tamamen bosalir
            return true;
        }

        static int Root(int[] par, int a) { while (par[a] != a) { par[a] = par[par[a]]; a = par[a]; } return a; }

        /// <summary>[0] sol, [1] sag: xyz merkez, w yaricap (mesh uzayi); bulunamazsa w = 0.</summary>
        static Vector4[] FindEyeSpheres(Mesh m, Transform[] bones, Vector3 side)
        {
            var e = new Vector4[2];
            var v = m.vertices; var bw = m.boneWeights;
            int hi = -1;
            for (int k = 0; k < bones.Length; k++) if (bones[k] != null && bones[k].name == "Head") { hi = k; break; }
            if (hi < 0 || bw.Length != v.Length) return e;
            // ayni konumdaki koseler (normal/uv dikisleri) tek kose sayilir
            var weld = new int[v.Length]; var pts = new List<Vector3>(); var key = new Dictionary<Vector3, int>();
            for (int k = 0; k < v.Length; k++)
            {
                weld[k] = -1;
                if (bw[k].boneIndex0 != hi || bw[k].weight0 < 0.6f) continue;
                int id;
                if (!key.TryGetValue(v[k], out id)) { id = pts.Count; key[v[k]] = id; pts.Add(v[k]); }
                weld[k] = id;
            }
            var par = new int[pts.Count];
            for (int k = 0; k < par.Length; k++) par[k] = k;
            var tri = m.triangles;
            for (int k = 0; k + 2 < tri.Length; k += 3)
            {
                int a = weld[tri[k]], b = weld[tri[k + 1]], d = weld[tri[k + 2]];
                if (a >= 0 && b >= 0) par[Root(par, a)] = Root(par, b);
                if (b >= 0 && d >= 0) par[Root(par, b)] = Root(par, d);
            }
            var isl = new Dictionary<int, List<int>>();
            for (int k = 0; k < par.Length; k++)
            {
                int q = Root(par, k); List<int> l;
                if (!isl.TryGetValue(q, out l)) { l = new List<int>(); isl[q] = l; }
                l.Add(k);
            }
            foreach (var l in isl.Values)
            {
                if (l.Count < 100 || l.Count > 400) continue;
                Vector3 ce = Vector3.zero;
                foreach (int k in l) ce += pts[k];
                ce /= l.Count;
                float mn = float.MaxValue, mx = 0f;
                foreach (int k in l) { float q = (pts[k] - ce).magnitude; mn = Mathf.Min(mn, q); mx = Mathf.Max(mx, q); }
                if (mx <= 0f || (mx - mn) > mx * 0.1f) continue;      // kure degil
                int s = Vector3.Dot(ce, side) < 0f ? 0 : 1;
                if (mx > e[s].w) e[s] = new Vector4(ce.x, ce.y, ce.z, mx);
            }
            return e;
        }

        // ------------------------------------------------------------------ damlama

        float dripAt;

        void Drips()
        {
            if (IsDead || Bleed01 < 0.05f) return;
            var cam = Camera.main;
            if (cam == null || (cam.transform.position - transform.position).sqrMagnitude > 45f * 45f) return;
            if (Time.time < dripAt) return;
            dripAt = Time.time + Mathf.Lerp(2.2f, 0.55f, Bleed01) * Random.Range(0.7f, 1.3f);
            // en taze kanayan yaradan
            int best = -1; float bh = 1f;
            for (int k = 0; k < Wounds.Count; k++)
            {
                var w = Wounds[k];
                if (w.Anchor == null || (w.Kind != WoundKind.Gash && w.Kind != WoundKind.Eye)) continue;
                float h = Heal01(w);
                if (h < bh) { bh = h; best = k; }
            }
            if (best < 0 || bh > 0.1f) return;
            var ww = Wounds[best];
            Vector3 p = ww.Anchor.TransformPoint(ww.AnchorLocal);
            PrimalFx.Drip(p, 0.7f + Bleed01 * 0.5f, ww.Anchor);
        }

        /// <summary>Eski yol (akintisi olmayan yara): yaranin kendisi damlar.</summary>
        void AnchorLast(Vector3 worldPoint)
        {
            if (Wounds.Count == 0 || IsDead) return;
            var smr = rend as SkinnedMeshRenderer;
            Transform best = transform; float bd = float.MaxValue;
            if (smr != null)
                foreach (var b in smr.bones)
                {
                    if (b == null) continue;
                    float d = (b.position - worldPoint).sqrMagnitude;
                    if (d < bd) { bd = d; best = b; }
                }
            int k = Wounds.Count - 1;
            var w = Wounds[k]; w.Anchor = best; w.AnchorLocal = best.InverseTransformPoint(worldPoint); Wounds[k] = w;
        }

        static float BiteRadius(float kg, float size) { return Mathf.Clamp(0.08f + 0.06f * Mathf.Sqrt(Mathf.Max(0f, kg)), 0.08f, size * 0.17f); }

        void Add(Wound w)
        {
            if (Wounds.Count >= Max)
            {
                // yer yoksa: en kucuk eski yara izi, yoksa en eski kesik gider (isirik kraterleri korunur)
                int drop = -1; float score = float.MaxValue;
                for (int k = 0; k < Wounds.Count; k++)
                {
                    var o = Wounds[k];
                    float s = (o.Kind == WoundKind.Bite ? 1e6f : 0f) + o.Born + o.Radius * 10f;
                    if (s < score) { score = s; drop = k; }
                }
                if (drop >= 0) Wounds.RemoveAt(drop);
            }
            Wounds.Add(w);
            dirty = true;
        }

        // ------------------------------------------------------------------ dunya -> dinlenme

        void FindRenderer()
        {
            if (rend != null && rend.enabled) return;
            rend = null;
            foreach (var r in GetComponentsInChildren<Renderer>())
            {
                if (r is ParticleSystemRenderer) continue;
                var sm = r as SkinnedMeshRenderer;
                if (sm != null) { if (sm.sharedMesh != null) { rend = r; break; } continue; }
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null || !PrimalRestUV.Has(mf.sharedMesh)) continue;
                var mat = r.sharedMaterial;
                if (mat == null || mat.shader == null || !mat.shader.name.StartsWith("Primal/Creature")) continue;
                rend = r; break;
            }
        }

        static readonly List<Vector3> tmpV = new List<Vector3>(), tmpN = new List<Vector3>();

        /// <summary>Kose eslemesi (dinlenme konumlari, sert parcalar) bu mesh icin hazir; deri: guncel poz pisirilir (bake=true).</summary>
        bool PrepareMap(bool bakeNow, out SkinnedMeshRenderer smr)
        {
            smr = null;
            FindRenderer();
            if (rend == null) return false;
            smr = rend as SkinnedMeshRenderer;
            if (smr != null) PrimalRestUV.Ensure(smr);
            Mesh m = smr != null ? smr.sharedMesh : rend.GetComponent<MeshFilter>().sharedMesh;
            if (m == null) return false;
            if (m != mapMesh)
            {
                mapMesh = m;
                mapRest = PrimalRestUV.Read(m);
                // sert parcalar (boynuz, dis, goz, tirnak: vertex alfa = parlaklik) yara almaz
                var cl = m.colors; var full = PrimalRestUV.ReadFull(m);
                mapHard = new bool[m.vertexCount];
                for (int k = 0; k < mapHard.Length; k++) mapHard[k] = (cl.Length == mapHard.Length && cl[k].a > 0.05f) || (full != null && full[k].w <= 0.001f);
                mapLocal = smr == null ? m.vertices : null;
                mapNrm = smr == null ? m.normals : null;
                rayFrame = -1;
            }
            if (mapRest == null) return false;
            if (smr != null && bakeNow)
            {
                if (bake == null) bake = new Mesh();
                // DIKKAT (round 15): kemikler olcegi zaten tasir; BakeMesh(.., true) olcegi IKINCI kez uygular. Turlerin olcegi
                // 0.9-1.1 arasi rastgele: yara, kok noktasindan uzakligin %5-10'u kadar kayiyordu (dev hayvanda 15-25 cm).
                // useScale=false ile pisirilmis koseler = dunya - konum, donus geri alinmis (olcum: 0.0 cm hata).
                smr.BakeMesh(bake, false);
                if (mapLocal == null || mapLocal.Length != bake.vertexCount) { mapLocal = new Vector3[bake.vertexCount]; mapNrm = new Vector3[bake.vertexCount]; }
                bake.GetVertices(tmpV); bake.GetNormals(tmpN);
                for (int k = 0; k < tmpV.Count && k < mapLocal.Length; k++) { mapLocal[k] = tmpV[k]; if (k < tmpN.Count) mapNrm[k] = tmpN[k]; }
            }
            return mapLocal != null && mapLocal.Length == mapRest.Length;
        }

        /// <summary>Dunya -> pisirilmis mesh uzayi (deri: yalniz donus + konum, olcek pisirmede; parca: tam ters donusum).</summary>
        void ToLocal(SkinnedMeshRenderer smr, Vector3 p, Vector3 dir, out Vector3 lp, out Vector3 ld, out float sc)
        {
            if (smr != null)
            {
                Quaternion iq = Quaternion.Inverse(smr.transform.rotation);
                lp = iq * (p - smr.transform.position); ld = iq * dir; sc = 1f;
            }
            else
            {
                var t = rend.transform;
                lp = t.InverseTransformPoint(p); ld = t.InverseTransformDirection(dir); sc = Mathf.Max(1e-4f, t.lossyScale.x);
            }
        }

        /// <summary>Dunya noktasina en yakin kose (i) ve dir yonunde 'reach' metre otedeki kose (j): dinlenme konumlari.
        /// Nokta ayni karede SkinRay ile bulunmus deri noktasiysa (mizrak giris yeri) kose yerine ucgenin icindeki tam nokta kullanilir.</summary>
        bool Locate(Vector3 p, Vector3 dir, float reach, out int i, out int j, out Vector3 restI, out Vector3 restJ)
        {
            i = j = -1; restI = restJ = Vector3.zero;
            bool exact = ExactSkin && rayFrame == Time.frameCount && rayTri >= 0 && (p - rayWorld).sqrMagnitude < 1e-6f;
            SkinnedMeshRenderer smr;
            if (!PrepareMap(!exact, out smr)) return false;
            Vector3 lp, ld; float sc;
            ToLocal(smr, p, dir, out lp, out ld, out sc);
            float bd = float.MaxValue;
            if (exact)
            {
                var tr = Info().Tri; int a = tr[rayTri], b = tr[rayTri + 1], c = tr[rayTri + 2];
                i = rayBary.x >= rayBary.y && rayBary.x >= rayBary.z ? a : (rayBary.y >= rayBary.z ? b : c);
                restI = mapRest[a] * rayBary.x + mapRest[b] * rayBary.y + mapRest[c] * rayBary.z;
            }
            else
            {
                for (int k = 0; k < mapLocal.Length; k++)
                {
                    if (mapHard != null && mapHard[k]) continue;
                    float d = (mapLocal[k] - lp).sqrMagnitude;
                    if (d < bd) { bd = d; i = k; }
                }
                if (i < 0) return false;
                restI = mapRest[i];
            }
            Vector3 n = mapNrm != null && mapNrm.Length > i ? mapNrm[i] : Vector3.up;
            Vector3 tg = Vector3.ProjectOnPlane(ld, n);
            if (tg.sqrMagnitude < 1e-6f) tg = Vector3.ProjectOnPlane(Random.onUnitSphere, n);
            Vector3 q = mapLocal[i] + tg.normalized * (reach / sc);
            bd = float.MaxValue;
            for (int k = 0; k < mapLocal.Length; k++)
            {
                if (k == i || (mapHard != null && mapHard[k])) continue;
                float d = (mapLocal[k] - q).sqrMagnitude;
                if (d < bd) { bd = d; j = k; }
            }
            if (j < 0) j = i;
            restJ = mapRest[j];
            return true;
        }

        // ------------------------------------------------------------------ shader'a yukleme

        void LateUpdate()
        {
            // canli hayvanda iyilesme suruyor: saniyede bir tazele; olude yalniz degisince
            bool healing = !IsDead && Wounds.Count > 0;
            PrimalLiquid.PushClock(); EnsureMarks();
            SyncInjury();
            Drips();
            if (!dirty && !(healing && Time.time >= pushAt)) return;
            Push();
        }

        public void Push()
        {
            EnsureMarks();
            var prev = rend;
            rend = null;
            FindRenderer();
            if (rend != prev) mapMesh = null;
            if (rend == null) return;
            dirty = false;
            pushAt = Time.time + 1f;
            if (mpb == null) mpb = new MaterialPropertyBlock();
            rend.GetPropertyBlock(mpb);
            int n = Mathf.Min(Max, Wounds.Count);
            for (int k = 0; k < Max; k++)
            {
                if (k < n)
                {
                    var w = Wounds[k];
                    tP[k] = new Vector4(w.Pos.x, w.Pos.y, w.Pos.z, w.Radius);
                    tD[k] = new Vector4(w.Dir.x, w.Dir.y, w.Dir.z, w.Kind == WoundKind.Gash ? w.Sev : w.Elong);
                    tN[k] = new Vector4(w.Nrm.x, w.Nrm.y, w.Nrm.z, (float)w.Mark); tF[k] = new Vector4(w.Down.x, w.Down.y, w.Down.z, w.T0); tR[k] = w.RunA; tQ[k] = w.RunB;
                    float bs = BodySize;
                    float x = w.Kind == WoundKind.Bite ? Mathf.Clamp01(w.Kg / Mathf.Max(1f, bs * bs * 6f)) : Heal01(w);
                    tA[k] = new Vector4(x, (float)w.Kind, w.Depth, w.Seed);
                }
                else tP[k] = tD[k] = tA[k] = tN[k] = tF[k] = tR[k] = tQ[k] = Vector4.zero;
            }
            mpb.SetVectorArray(PosId, tP);
            mpb.SetVectorArray(DirId, tD);
            mpb.SetVectorArray(DataId, tA); mpb.SetVectorArray(NrmId, tN); mpb.SetVectorArray(FlowId, tF); mpb.SetVectorArray(RunAId, tR); mpb.SetVectorArray(RunBId, tQ);
            mpb.SetVector(StateId, new Vector4(n, MetersPerRest, Infection, IsDead ? Mathf.Max(Bleed01, 0.5f) : Bleed01));
            RestAxes();
            mpb.SetVector(DownId, RestDown); mpb.SetVector(FwdId, RestFwd);
            mpb.SetVector(DecayId, new Vector4(rot, bloat, sag, sizeM > 0f && (rot > 0.001f || sag > 0.001f) ? sizeM : 0f));
            rend.SetPropertyBlock(mpb);
        }

        void OnDestroy() { if (bake != null) Destroy(bake); }
    }
}
