using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>Saldiriya uyan yaralar: hangi desen (PrimalWoundMarks), nereye, hangi yonde; ve yaradan deride akan kanin yolu.
    /// Yol dinlenme (bind) uzayinda bir kez cikarilir; shader izi ile PrimalLiquid.Run boncugu ayni formulu kullanir.</summary>
    public partial class PrimalWounds
    {
        static Texture2DArray markTex, markNone; static readonly int MarksId = Shader.PropertyToID("_WoundMarks");
        static void EnsureMarks()
        {
            if (markTex == null)
            {
                markTex = Resources.Load<Texture2DArray>("PrimalWoundMarks");
                if (markTex == null && markNone == null)                  // atlas yoksa shader gri varsayilani okuyup kare leke cizmesin: bos desen
                {
                    int n = (int)PrimalWoundMarks.Mark.Count; markNone = new Texture2DArray(1, 1, n, TextureFormat.RGBA32, false, true) { hideFlags = HideFlags.DontSave };
                    for (int i = 0; i < n; i++) markNone.SetPixels32(new Color32[] { new Color32(0, 0, 0, 0) }, i); markNone.Apply();
                    Debug.LogWarning("PrimalWoundMarks.asset yok: Primal/Yara desenlerini pisir");
                }
            }
            Shader.SetGlobalTexture(MarksId, markTex != null ? markTex : markNone);      // her yuklemede: yeniden pisirme / ekran karti sifirlanmasi bagi koparabilir
        }

        // ------------------------------------------------------------------ kancalar

        static Vector3 bladeAxis; static int bladeFrame = -1;
        /// <summary>Mizrak ucunun yassi ekseni (dunya) bu karedeki darbe icin: PrimalSpear TakeHit'ten once yazar.</summary>
        public static void SetBlade(Vector3 axis) { bladeAxis = axis; bladeFrame = Time.frameCount; }

        /// <summary>Oyuncu darbesi: PrimalPrey.TakeHit cagirir (canli ya da olu). Mizrak yaprak bicimli delik, bicak kisa yarik birakir.</summary>
        public static void OnHit(Component victim, Vector3 point, Vector3 dir, float dmg, bool knife = false)
        {
            if (victim == null) return;
            var w = Get(victim.gameObject); if (w == null) return;
            float sev = w.Severity(dmg), bs = w.BodySize;
            // yarik dusey-egik durur (bicak)
            Vector3 v = Quaternion.AngleAxis(Random.Range(-28f, 28f), dir) * Vector3.up;
            float sc = Mathf.Clamp(bs / 3f, 0.9f, knife ? 1.6f : 1.3f) * Mathf.Lerp(0.85f, 1.15f, sev);
            if (!knife && ExactSkin && dir.sqrMagnitude > 1e-6f)
            {
                // mizrak: delik sapin deriye girdigi noktada. Atan (PrimalSpear) bulduysa ayni nokta; yoksa (yakin dovus) darbe dogrusu deriye atilir
                Vector3 n = Vector3.zero, q; Transform tb; Vector3 d = dir.normalized;
                if (w.HasRay(point)) n = w.rayNrmW;
                else if (SkinEntry(victim.gameObject, point - d * 0.6f, d, 1.2f, out q, out n, out tb)) point = q;
                else n = Vector3.zero;
                if (n.sqrMagnitude > 0.5f)
                {
                    // egik giriste yarik mizragin yonunde uzanir (deriye izdusumu) ve egimle uzar; dike yakin giriste
                    // yaprak ucun yassi ekseni (ucustaki donusuyle) yarigin yonudur. Boy = uc genisligi (10 cm), hayvan boyundan bagimsiz.
                    Vector3 tg = Vector3.ProjectOnPlane(d, n);
                    Vector3 bl = Time.frameCount == bladeFrame ? Vector3.ProjectOnPlane(bladeAxis, n) : Vector3.zero;
                    if (tg.magnitude > 0.17f || bl.sqrMagnitude < 0.04f) { if (tg.magnitude > 0.1f) v = tg.normalized; }   // >~10 deg egimde yarik sapin izdusumu boyunca
                    else v = bl.normalized;
                    float cs = Mathf.Max(0.65f, Vector3.Dot(-d, n));
                    sc = Mathf.Clamp(1f / cs, 1f, 1.45f) * Mathf.Lerp(0.9f, 1.05f, sev);
                }
            }
            Transform bone = w.AddMark(point, knife ? PrimalWoundMarks.Mark.Knife : PrimalWoundMarks.Mark.Spear, v, Mathf.Max(sev, 0.25f), sc);
            PrimalFx.BloodHit(point, -dir, w.IsDead ? 0.25f : sev * (knife ? 0.7f : 1f), bone, Mathf.Clamp(bs / 3f, 0.7f, 1.8f));
        }

        /// <summary>Baska bir hayvanin darbesi: PrimalPrey.TakeAnimalHit cagirir. Desen saldiranin turunden ve OYNATILAN saldiridan gelir.
        /// Deri acildiysa true (kan cikar); ezikte ve deriyi acmayan hafif vurusta false.</summary>
        public static bool OnAnimalHit(PrimalPrey victim, PrimalPrey attacker, Vector3 dir, float dmg)
        {
            if (victim == null || attacker == null) return false;
            var w = Get(victim.gameObject); if (w == null) return false;
            string id = attacker.Species != null ? attacker.Species.name : "";
            int style = attacker.Species != null ? attacker.Species.AttackStyle : 1;
            var mark = PrimalWoundMarks.For(id, style, attacker.Pouncing);
            float sev = w.Severity(dmg); var def = PrimalWoundMarks.Get(mark);
            bool open = sev >= def.MinSkin;
            if (sev < 0.05f) return false;                                     // deriye islemeyen hafif vurus: iz yok
            if (Time.time - w.lastAdd < 0.35f) return open;                    // ayni anda ust uste desen yigilmasin
            Vector3 at = ContactPoint(attacker, mark, victim.transform.position);
            Vector3 p = SurfacePoint(victim.gameObject, at);
            // saldiri duzlemi: +v = saldiranin yukarisi; kuyruk yandan savrulur (desenin +u'su savrulma yonu)
            Vector3 v = attacker.transform.up;
            if (style == 2) { Vector3 u = dir.sqrMagnitude > 1e-4f ? dir : attacker.transform.right; Vector3 toV = (victim.transform.position - attacker.transform.position).normalized; v = Vector3.Cross(toV, u); if (v.y < 0f) v = -v; }
            v = Quaternion.AngleAxis(Random.Range(-14f, 14f), (p - at).sqrMagnitude > 1e-4f ? p - at : attacker.transform.forward) * v;
            float sc = attacker.transform.lossyScale.x * Mathf.Lerp(0.85f, 1.15f, sev);
            Transform bone = w.AddMark(p, mark, v, sev, sc);
            if (open && !def.Blunt || open && sev > 0.75f) PrimalFx.BloodHit(p, -dir + Vector3.up * 0.3f, sev * (def.Blunt ? 0.4f : 0.85f), bone, Mathf.Clamp(w.BodySize / 3f, 0.7f, 1.8f));
            return open;
        }

        /// <summary>Vurusun gercekten degdigi uzuv (agiz, boynuz, on/arka pence, kuyruk ucu): kurbana en yakin olani.</summary>
        static Vector3 ContactPoint(PrimalPrey attacker, PrimalWoundMarks.Mark mark, Vector3 target)
        {
            string key = PrimalWoundMarks.ContactBone(mark);
            var rig = attacker.GetComponent<PrimalCreatureRig>();
            if (key == "Head" && rig != null && rig.HeadBone != null) return rig.HeadBone.position + attacker.transform.forward * 0.12f * attacker.transform.lossyScale.x;
            Transform best = null; float bd = float.MaxValue;
            var smr = attacker.GetComponentInChildren<SkinnedMeshRenderer>();
            if (smr != null)
                foreach (var b in smr.bones)
                {
                    if (b == null || !b.name.StartsWith(key)) continue;
                    float d = key == "Tail" ? -b.name[b.name.Length - 1] : (b.position - target).sqrMagnitude;       // kuyrukta en uctaki kemik
                    if (d < bd) { bd = d; best = b; }
                }
            Vector3 q = best != null ? best.position : attacker.transform.position + Vector3.up;
            // ayakla vurus govdeye iner: en az kurbanin karin yuksekliginde
            if (key.StartsWith("Hoof")) q.y = Mathf.Max(q.y, target.y + 0.45f * attacker.transform.lossyScale.x);
            return q;
        }

        /// <summary>Hasari kurbanin derisine gore siddete cevirir (0..1).</summary>
        float Severity(float dmg)
        {
            var pr = GetComponent<PrimalPrey>(); float hide = pr != null && pr.Species != null ? pr.Species.Hide : 1f;
            float res = 3f + hide * 1.1f + BodySize * 0.5f;
            return 1f - Mathf.Exp(-1.3f * Mathf.Max(0f, dmg - res * 0.45f) / (res * 6f));      // doyumlu egri: iri saldiranlar arasinda da fark kalir
        }

        // ------------------------------------------------------------------ yara ekleme

        /// <summary>Eski imza (testler): mizrak yarasi.</summary>
        public void AddGash(Vector3 worldPoint, Vector3 worldDir, float dmg, bool snapToHit) { AddMark(worldPoint, PrimalWoundMarks.Mark.Spear, worldDir, Severity(dmg), Mathf.Clamp(BodySize / 3f, 0.9f, 2.1f)); }

        /// <summary>Desenli yara. up: desenin +v ekseni (dunya; tirmik -v yonune iner). scale: saldiranin olcegi. En yakin kemik doner.</summary>
        public Transform AddMark(Vector3 worldPoint, PrimalWoundMarks.Mark mark, Vector3 up, float sev, float scale)
        {
            int i, j; Vector3 restI, restJ;
            if (!Locate(worldPoint, up, 0.1f, out i, out j, out restI, out restJ)) return null;
            var def = PrimalWoundMarks.Get(mark); float m = MetersPerRest, bs = BodySize, half = def.Half * scale;
            // desen kurbana sigmali: iki boynuzun ikisi birden kucuk hayvana degmez, tek delik kalir
            if (half > bs * 0.2f && (mark == PrimalWoundMarks.Mark.HornTriceratops || mark == PrimalWoundMarks.Mark.HornMammoth)) { mark = PrimalWoundMarks.Mark.HornSingle; def = PrimalWoundMarks.Get(mark); half = def.Half * scale; }
            half = Mathf.Min(half, bs * 0.2f);
            float r = half / m;
            MeshInfo mi = Info();
            Vector3 n, vR, dn;
            if (!Frame(mi, i, r, up, out n, out vR, out dn)) return null;
            lastAdd = Time.time;
            Vector3 u = Vector3.Cross(vR, n).normalized;                 // cross(n, u) = v
            Transform bone = BoneAt(mi, i);
            for (int k = 0; k < Wounds.Count; k++)                        // ayni yere, ayni desen, taze: derinlesir
            {
                var o = Wounds[k];
                if (o.Kind != WoundKind.Gash || o.Mark != mark || Heal01(o) > 0.06f || (o.Pos - restI).sqrMagnitude > o.Radius * o.Radius * 0.2f) continue;
                o.Sev = Mathf.Clamp01(Mathf.Max(o.Sev, sev) + 0.12f); Wounds[k] = o; dirty = true;
                return bone;
            }
            var w = new Wound
            {
                Pos = restI, Dir = u, Nrm = n, Down = dn, Radius = r, Elong = 1f, Born = Now, Depth = Mathf.Min(half * 0.16f, 0.07f) * Mathf.Lerp(0.5f, 1f, sev), Seed = Random.value * 10f,
                Kind = WoundKind.Gash, Mark = mark, Sev = sev, T0 = PrimalLiquid.Now
            };
            if (sev >= def.MinSkin) BuildRuns(ref w, mi, def, m, bone);
            Add(w);
            return bone;
        }

        // ------------------------------------------------------------------ mesh bilgisi

        class MeshInfo { public Vector3[] V, N; public int[] Tri; public BoneWeight[] Bw; public Matrix4x4[] Bind; public bool Skinned; }
        static readonly Dictionary<Mesh, MeshInfo> infoCache = new Dictionary<Mesh, MeshInfo>();
        MeshInfo ownInfo; Mesh ownMesh;

        MeshInfo Info()
        {
            var smr = rend as SkinnedMeshRenderer; MeshInfo f;
            if (smr == null && ownInfo != null && ownMesh == mapMesh) return ownInfo;
            if (smr != null && infoCache.TryGetValue(mapMesh, out f)) return f;
            f = new MeshInfo { V = mapRest, Tri = mapMesh.triangles, Skinned = smr != null };
            if (smr != null) { f.N = mapMesh.normals; f.Bw = mapMesh.boneWeights; f.Bind = mapMesh.bindposes; infoCache[mapMesh] = f; }
            else { ownInfo = f; ownMesh = mapMesh; }                       // kesilmis parca: kendine ozel mesh, ortak onbellege girmez
            return f;
        }

        Transform BoneAt(MeshInfo mi, int i)
        {
            var smr = rend as SkinnedMeshRenderer; if (smr == null) return rend != null ? rend.transform : transform;
            var b = smr.bones; int k = mi.Bw[i].boneIndex0; return k < b.Length && b[k] != null ? b[k] : transform;
        }

        /// <summary>Kosede dinlenme cercevesi: n deri normali, v verilen dunya yonunun deriye izdusumu, dn yercekimi.</summary>
        bool Frame(MeshInfo mi, int i, float r, Vector3 up, out Vector3 n, out Vector3 v, out Vector3 dn)
        {
            n = v = dn = Vector3.zero;
            if (mi.Skinned)
            {
                var smr = (SkinnedMeshRenderer)rend;
                Matrix4x4 im = PrimalLiquid.Skin(smr.bones, mi.Bind, ref mi.Bw[i]).inverse;
                // genis desende normal, desenin kapladigi derinin ortalamasi
                Vector3 c = mi.V[i], n0 = mi.N[i]; float r2 = r * r * 0.36f;
                for (int k = 0; k < mi.V.Length; k++) if ((mi.V[k] - c).sqrMagnitude < r2 && !mapHard[k] && Vector3.Dot(mi.N[k], n0) > 0.2f) n += mi.N[k];
                n = (n + n0).normalized; v = im.MultiplyVector(up); dn = im.MultiplyVector(Vector3.down).normalized;
            }
            else
            {
                // parca: yerel teget -> dinlenme tegeti (en yakin koselerden)
                var t = rend.transform; Vector3 ln = mapNrm != null && mapNrm.Length > i ? mapNrm[i] : Vector3.up, lu = t.InverseTransformDirection(up), ld = t.InverseTransformDirection(Vector3.down);
                Vector3 a = Vector3.ProjectOnPlane(lu, ln); if (a.sqrMagnitude < 1e-4f) a = Vector3.Cross(ln, Vector3.right); a.Normalize(); Vector3 b = Vector3.Cross(ln, a);
                Vector3 ra = RestStep(i, a, r), rb = RestStep(i, b, r); n = Vector3.Cross(ra, rb).normalized; if (n.sqrMagnitude < 0.5f) return false;
                rb = Vector3.Cross(n, ra).normalized; v = ra;
                dn = (ra * Vector3.Dot(ld, a) + rb * Vector3.Dot(ld, b) + n * Vector3.Dot(ld, ln)).normalized;
            }
            v -= n * Vector3.Dot(v, n);
            if (v.sqrMagnitude < 1e-8f) v = Vector3.Cross(n, Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right);
            v.Normalize(); return true;
        }

        Vector3 RestStep(int i, Vector3 dir, float r)
        {
            float sc = Mathf.Max(1e-4f, rend.transform.lossyScale.x), bd = float.MaxValue; int j = i; Vector3 q = mapLocal[i] + dir * (r * MetersPerRest / sc);
            for (int k = 0; k < mapLocal.Length; k++) { if (k == i) continue; float d = (mapLocal[k] - q).sqrMagnitude; if (d < bd) { bd = d; j = k; } }
            Vector3 e = mapRest[j] - mapRest[i]; return e.sqrMagnitude > 1e-12f ? e.normalized : Vector3.zero;
        }

        // ------------------------------------------------------------------ deride akan kan

        static readonly List<int> box = new List<int>(), strip = new List<int>();
        static readonly Vector3[] np = new Vector3[PrimalLiquid.RunNodes], nnm = new Vector3[PrimalLiquid.RunNodes]; static readonly int[] nvx = new int[PrimalLiquid.RunNodes];

        // Akinti k'nin sabitleri. HLSL PrimalRuns ile AYNI olmali.
        static float RunHash(float seed, int k) { float x = seed * 0.731f + k * 0.377f; return x - Mathf.Floor(x); }
        static float RunDelay(float h, int k) { return 0.4f + 0.6f * h + 0.35f * k; }
        static float RunTau(float h) { return 2.0f + 1.6f * h; }
        static float RunLen(float L, float h, int k) { return L * (k == 0 ? 1f : 0.5f + 0.35f * h); }
        static float RunMeander(float s, float w, float h) { return w * 1.5f * Mathf.Sin(s / (w * 9f) + h * 6.28f) * Mathf.Clamp01(s / (w * 8f)); }
        static bool RunJoins(float a, float a0, float L) { return Mathf.Abs(a - a0) < 0.3f * L; }

        static float RunSide(ref Wound o, int k, float s, float Lk)
        {
            float a = k == 0 ? o.RunA.x : (k == 1 ? o.RunA.z : o.RunB.x), h = RunHash(o.Seed, k), w = o.RunB.z;
            float c = a + RunMeander(s, w, h);
            if (k > 0 && RunJoins(a, o.RunA.x, o.RunB.w))
            {
                float y0 = k == 1 ? o.RunA.w : o.RunB.y, s0 = Mathf.Max(0f, s + y0 - o.RunA.y), q = Mathf.Clamp01((s - 0.3f * Lk) / (0.5f * Lk));
                c = Mathf.Lerp(c, o.RunA.x + RunMeander(s0, w, RunHash(o.Seed, 0)), q * q * (3f - 2f * q));
            }
            return c;
        }

        void BuildRuns(ref Wound w, MeshInfo mi, PrimalWoundMarks.Def def, float m, Transform bone)
        {
            w.RunA = new Vector4(0f, 1e6f, 0f, 1e6f); w.RunB = new Vector4(0f, 1e6f, 0f, 0f);
            int cnt = def.Blunt ? (w.Sev > 0.7f ? 1 : 0) : (w.Sev < 0.25f ? 1 : (w.Sev < 0.55f ? 2 : 3));
            cnt = Mathf.Min(cnt, def.Src.Count); if (cnt == 0) return;
            float big = Mathf.Clamp(BodySize / 2.5f, 0.45f, 1.9f), W = Mathf.Lerp(0.0065f, 0.0135f, w.Sev) * Mathf.Lerp(0.6f, 2.1f, Mathf.InverseLerp(0.45f, 1.9f, big)) / m, Lmax = Mathf.Lerp(0.28f, 1.9f, w.Sev) * big / m;
            if (def.MaxW > 0f) W = Mathf.Min(W, def.MaxW / def.Half * w.Radius * 0.95f);          // kucuk dis deliginden kalin akinti cikmaz
            // yatay dis yon: sirt ustunde acilan yara bir yana akar
            Vector3 dn = w.Down, nh = w.Nrm - dn * Vector3.Dot(w.Nrm, dn);
            if (nh.magnitude < 0.18f) { RestAxes(); Vector3 sd = Vector3.Cross(dn, RestFwd); if (sd.sqrMagnitude < 1e-4f) sd = Vector3.Cross(dn, Vector3.right); w.Nrm = (w.Nrm + sd.normalized * (Random.value < 0.5f ? 0.3f : -0.3f)).normalized; nh = w.Nrm - dn * Vector3.Dot(w.Nrm, dn); }
            nh.Normalize(); Vector3 ax = Vector3.Cross(dn, nh), bi = Vector3.Cross(w.Nrm, w.Dir);
            for (int k = 0; k < cnt; k++)
            {
                Vector3 s = w.Dir * (def.Src[k].x * w.Radius) + bi * (def.Src[k].y * w.Radius); float a = Vector3.Dot(s, ax), y = Vector3.Dot(s, dn);
                if (k == 0) { w.RunA.x = a; w.RunA.y = y; } else if (k == 1) { w.RunA.z = a; w.RunA.w = y; } else { w.RunB.x = a; w.RunB.y = y; }
            }
            w.RunB.z = W; w.RunB.w = Lmax;
            Collect(mi, w.Pos, Mathf.Max(w.Radius * 1.5f, Lmax * 1.15f));
            // 1) ana yolun gercek boyu: deri altta bitiyorsa (karin) orada damlar
            bool end; float L = March(ref w, mi, 0, Lmax, 26, ax, nh, false, out end);
            if (L < W * 3f) { w.RunB.w = 0f; w.RunB.z = 0f; return; }
            w.RunB.w = L;
            for (int k = 0; k < cnt; k++)
            {
                float h = RunHash(w.Seed, k), Lk = RunLen(L, h, k); bool e2;
                float got = March(ref w, mi, k, Lk, PrimalLiquid.RunNodes - 1, ax, nh, true, out e2);
                if (k == 0) SetDripAnchor(ref w, mi);
                if (!mi.Skinned || got < Lk * 0.98f) continue;
                var smr = (SkinnedMeshRenderer)rend;
                var run = PrimalLiquid.I.NewRun(bone.position); if (run == null) continue;
                run.T0 = w.T0; run.Delay = RunDelay(h, k); run.Tau = RunTau(h); run.Seed = h * 6.28f; run.W = W * m * (k == 0 ? 1f : 0.72f); run.Len = Lk * m; run.N = PrimalLiquid.RunNodes; run.Bones = smr.bones; run.Bind = mi.Bind;
                run.DripEnd = k == 0 && (end || w.Sev > 0.5f); run.MaxDrips = 3 + (int)(w.Sev * 9f); run.Merged = k > 0 && RunJoins(k == 1 ? w.RunA.z : w.RunB.x, w.RunA.x, L);
                run.Lift = Mathf.Min(FurLen(smr) * 0.3f, 0.02f) + 0.001f;
                for (int i = 0; i < run.N; i++) { run.P[i] = np[i]; run.Nm[i] = nnm[i]; run.Bw[i] = mi.Bw[nvx[i]]; }
            }
        }

        public static float FurLen(Renderer r)
        {
            float f = 0f; foreach (var mt in r.sharedMaterials) if (mt != null && mt.HasProperty("_FurLength")) f = Mathf.Max(f, mt.GetFloat("_FurLength"));
            return f;
        }

        /// <summary>Damlalar yaradan degil akintinin ucundan duser.</summary>
        void SetDripAnchor(ref Wound w, MeshInfo mi)
        {
            if (!mi.Skinned || IsDead) return;
            var smr = (SkinnedMeshRenderer)rend; int e = PrimalLiquid.RunNodes - 1; var bw = mi.Bw[nvx[e]];
            Vector3 p = PrimalLiquid.Skin(smr.bones, mi.Bind, ref bw).MultiplyPoint3x4(np[e]); Transform b = smr.bones[bw.boneIndex0];
            if (b != null) { w.Anchor = b; w.AnchorLocal = b.InverseTransformPoint(p); }
        }

        static void Collect(MeshInfo mi, Vector3 c, float r)
        {
            box.Clear(); var t = mi.Tri; var v = mi.V; float r2 = r * r;
            for (int i = 0; i + 2 < t.Length; i += 3) if ((v[t[i]] - c).sqrMagnitude < r2) box.Add(i);
        }

        /// <summary>Akinti yolunu deri ustunde izler (asagi dogru adim adim, disaridan iceri isin). Ulasilan boyu dondurur; store: dugumleri yazar.</summary>
        float March(ref Wound w, MeshInfo mi, int k, float L, int steps, Vector3 ax, Vector3 nh, bool store, out bool ended)
        {
            ended = false; Vector3 dn = w.Down; float W = w.RunB.z, y0 = k == 0 ? w.RunA.y : (k == 1 ? w.RunA.w : w.RunB.y);
            // serit: bu yola yakin ucgenler
            float lo = float.MaxValue, hi = float.MinValue;
            for (int i = 0; i <= 8; i++) { float c = RunSide(ref w, k, L * i / 8f, L); lo = Mathf.Min(lo, c); hi = Mathf.Max(hi, c); }
            lo -= W * 2f; hi += W * 2f; strip.Clear();
            var t = mi.Tri; var v = mi.V;
            for (int b = 0; b < box.Count; b++)
            {
                int q = box[b]; float a0 = Vector3.Dot(v[t[q]] - w.Pos, ax), a1 = Vector3.Dot(v[t[q + 1]] - w.Pos, ax), a2 = Vector3.Dot(v[t[q + 2]] - w.Pos, ax);
                if (Mathf.Min(a0, Mathf.Min(a1, a2)) > hi || Mathf.Max(a0, Mathf.Max(a1, a2)) < lo) continue;
                if (mapHard != null && mapHard[t[q]]) continue;
                strip.Add(q);
            }
            float prev = 0f, good = 0f, step = L / steps; bool first = true; int wrote = 0;
            for (int i = 0; i <= steps; i++)
            {
                float s = i * step; Vector3 o = w.Pos + dn * (y0 + s) + ax * RunSide(ref w, k, s, L);
                float bd = float.MaxValue, hit = 0f; int bq = -1;
                for (int b = 0; b < strip.Count; b++)
                {
                    float d; int q = strip[b];
                    if (!RayTri(o, nh, v[t[q]], v[t[q + 1]], v[t[q + 2]], out d)) continue;
                    float e = Mathf.Abs(d - prev); if (e < bd) { bd = e; hit = d; bq = q; }
                }
                float lim = first ? w.Radius + W * 12f : step * 2.4f + W * 3f;
                if (bq < 0 || bd > lim)
                {
                    if (first) return 0f;
                    ended = true;
                    if (store) for (int z = wrote; z <= steps; z++) { np[z] = np[wrote - 1]; nnm[z] = nnm[wrote - 1]; nvx[z] = nvx[wrote - 1]; }       // son dugumde bekler
                    return store ? L : good;
                }
                first = false; prev = hit; good = s;
                if (store)
                {
                    np[i] = o + nh * hit; int a = t[bq], b2 = t[bq + 1], c2 = t[bq + 2];
                    Vector3 nn = mi.N != null ? mi.N[a] + mi.N[b2] + mi.N[c2] : nh; nnm[i] = nn.sqrMagnitude > 1e-6f ? nn.normalized : nh;
                    float da = (v[a] - np[i]).sqrMagnitude, db = (v[b2] - np[i]).sqrMagnitude, dc = (v[c2] - np[i]).sqrMagnitude; nvx[i] = da <= db && da <= dc ? a : (db <= dc ? b2 : c2); wrote = i + 1;
                }
            }
            return L;
        }

        /// <summary>Isin (iki yonlu): o + d * t.</summary>
        static bool RayTri(Vector3 o, Vector3 d, Vector3 a, Vector3 b, Vector3 c, out float t)
        {
            t = 0f; Vector3 e1 = b - a, e2 = c - a, p = Vector3.Cross(d, e2); float det = Vector3.Dot(e1, p);
            if (det > -1e-14f && det < 1e-14f) return false;
            float inv = 1f / det; Vector3 s = o - a; float u = Vector3.Dot(s, p) * inv; if (u < -0.001f || u > 1.001f) return false;
            Vector3 q = Vector3.Cross(s, e1); float v = Vector3.Dot(d, q) * inv; if (v < -0.001f || u + v > 1.001f) return false;
            t = Vector3.Dot(e2, q) * inv; return true;
        }

        /// <summary>Goz cukurundan kan gozyasi: cukurun alt kenarindan iki ince akinti.</summary>
        void EyeRuns(ref Wound w, bool left)
        {
            var smr = rend as SkinnedMeshRenderer; if (smr == null) return;
            int i, j; Vector3 a, b;
            int hb = -1; var bones = smr.bones; for (int k = 0; k < bones.Length; k++) if (bones[k] != null && bones[k].name == "Head") { hb = k; break; }
            if (hb < 0) return;
            Vector3 world = bones[hb].TransformPoint(smr.sharedMesh.bindposes[hb].MultiplyPoint3x4(w.Pos));
            if (!Locate(world, Vector3.up, 0.05f, out i, out j, out a, out b)) return;
            var mi = Info(); Vector3 v; if (!Frame(mi, i, w.Radius, Vector3.up, out w.Nrm, out v, out w.Down)) return;
            w.Dir = Vector3.Cross(v, w.Nrm).normalized;
            BuildRuns(ref w, mi, eyeDef, MetersPerRest, bones[hb]);
            w.RunB.z = Mathf.Min(w.RunB.z, w.Radius * 0.12f); w.Anchor = bones[hb]; w.AnchorLocal = bones[hb].InverseTransformPoint(world + Vector3.down * w.Radius * MetersPerRest * 0.5f);
        }
        static readonly PrimalWoundMarks.Def eyeDef = MakeEye();
        static PrimalWoundMarks.Def MakeEye() { var d = new PrimalWoundMarks.Def { Half = 1f }; d.Src.Add(new Vector3(0.08f, -0.62f, 1f)); d.Src.Add(new Vector3(-0.2f, -0.56f, 0.8f)); return d; }
    }
}
