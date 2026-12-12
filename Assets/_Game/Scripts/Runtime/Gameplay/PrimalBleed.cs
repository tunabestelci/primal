using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Fiziksel kanama (round 15, blood). Yarali hayvanin her acik yarasindan cikan kan hacmini hesaplar ve gorsele + yere dagitir.
    /// - Kan hacmi = govde kutlesinin %7'si (litre ~ kg). Canliyken akis PrimalInjury.BleedPerHour'dan gelir (oyunun gercekten
    ///   dusurdugu kan): litre/sn = BleedPerHour * hacim / (oyun saati sn). Yaralar arasinda Sev^2 ile paylasilir.
    /// - Derin yara (Sev >= 0.72) atardamar gibi kalp atisiyla fiskirir: nabiz kutleyle (kucuk hayvan hizli), kan azaldikca
    ///   nabiz hizlanir ama basinc (cikis hizi) duser.
    /// - Az akis: deri ustundeki akintinin ucundan (yoksa yaradan) asili damla; orta akis: hizli damla; cok akis: surekli ince akinti.
    ///   Kosarken damlalar hayvanin hiziyla duser (iz lekesi). Her gorsel parca tasidigi gercek kani yere birakir (PrimalLiquid golu).
    /// - Olunce kalp durur: yara basina kalan kanin bir kismi dakikalarca, ussel azalarak sizar (kucuk kisim dakikalarca surer).
    ///   Les yatarken kan govdenin kenarindan yere iner: once altindan cikan sizinti, govde kenarindan seyrek damla.
    /// Her sey Time.time'dan bagimsiz PrimalLiquid.Now saatiyle; kare basina bellek ayirmaz.
    /// </summary>
    [DefaultExecutionOrder(560)]
    public class PrimalBleeder : MonoBehaviour
    {
        public static readonly List<PrimalBleeder> All = new List<PrimalBleeder>();
        /// <summary>Olcum: yere birakilan toplam kan (L), son karenin suresi (ms, tum hayvanlar).</summary>
        public static float FedLitres, LastMs; static int msFrame = -1; static float msAcc;

        /// <summary>Vurulan kemikten hayvani bulur, kanama bilesenini ekler.</summary>
        public static PrimalBleeder Touch(Transform t)
        {
            if (t == null) return null;
            var w = t.GetComponentInParent<PrimalWounds>(); if (w == null) return null;
            var b = w.GetComponent<PrimalBleeder>();
            if (b == null) b = w.gameObject.AddComponent<PrimalBleeder>();
            return b;
        }

        /// <summary>Bagli oldugu hayvanin hizi (dusen damla bunu tasir).</summary>
        public static Vector3 VelocityOf(Transform t)
        {
            if (t == null) return Vector3.zero;
            var b = t.GetComponentInParent<PrimalBleeder>();
            return b != null ? b.vel : Vector3.zero;
        }

        PrimalWounds wo; PrimalInjury inj; PrimalPrey prey; PrimalCarcass car; SkinnedMeshRenderer smr; Collider[] cols;
        Vector3[] restV; BoneWeight[] restW; Matrix4x4[] bind; Transform[] bones;
        public float Mass, Litres, HeartHz;
        float deathT = -1f, b01AtDeath = 1f, prevNow = -1f, bodyR = 0.5f, nextCols;
        Vector3 lastPos, vel;
        public float Lost;              // bu hayvandan cikan toplam kan (L)
        /// <summary>(r15b) Yaradan yere inen GORUNEN akis bu kat: daha sik/iri damla, daha erken surekli akinti. Yere birakilan gercek
        /// kan (gol hacmi) degismez: her damla gorunen hacminin 1/VisK'sini gole tasir.</summary>
        public const float VisK = 2.6f;
        /// <summary>Test sayaclari (c15).</summary>
        public struct DbgInfo { public int Drops, Streams, StreamFail, Drips, Feeds; public float Q, Qv; public bool Moving; }
        [System.NonSerialized] public DbgInfo Dbg;

        struct Src
        {
            public float Key, Owe, Seep, SeepAt, NextDrip, JetEnd, StreamEnd, RayAt, QAlive, LeakA, T0, W, Need, Side;
            public bool HasGround, Open; public int Vtx; public Vector3 Ground, GroundN, Edge, EdgeSrc; public Transform Bone;
        }
        readonly Src[] src = new Src[PrimalWounds.Max];
        /// <summary>Kasaplik acikliklari (parca koptugu yer): yara listesinde yok, govde dakikalarca buradan sizar.</summary>
        struct Leak { public bool Live, Lip; public Vector3 LP, LN; public float A, Tau; public Src S; }
        readonly Leak[] leaks = new Leak[6];

        /// <summary>Parca koptu (PrimalLiquid.CutRelease): aciklik p (dunya), normal n, yaricap r (m).</summary>
        public void AddLeak(Vector3 p, Vector3 n, float r) { AddLeak(p, n, r, false); }

        /// <summary>lip: p kesit yuzunun alt dudagi (c15): gorunen kan oradan damlar / ince akar.</summary>
        public void AddLeak(Vector3 p, Vector3 n, float r, bool lip)
        {
            if (wo == null) Resolve();
            int k = 0; float old = float.MaxValue;
            for (int i = 0; i < leaks.Length; i++) { if (!leaks[i].Live) { k = i; break; } if (leaks[i].S.T0 < old) { old = leaks[i].S.T0; k = i; } }
            float b01 = inj != null ? inj.Blood01 : 1f;
            leaks[k] = new Leak
            {
                Live = true, Lip = lip, LP = transform.InverseTransformPoint(p), LN = transform.InverseTransformDirection(n),
                A = Litres * b01 * Mathf.Clamp(0.004f + 0.1f * r / Mathf.Max(0.1f, bodyR), 0.004f, 0.045f), Tau = 50f,
                S = new Src { T0 = PrimalLiquid.Now, RayAt = -1f, NextDrip = PrimalLiquid.Now + 0.6f, Vtx = -1 }
            };
        }

        void TickLeaks(float now, float dt, PrimalLiquid L, bool near)
        {
            for (int k = 0; k < leaks.Length; k++)
            {
                if (!leaks[k].Live) continue;
                var lk = leaks[k]; var s = lk.S; float t = now - s.T0;
                float q = lk.A * (0.85f / lk.Tau * Mathf.Exp(-t / lk.Tau) + 0.15f / 300f * Mathf.Exp(-t / 300f));
                if (t > 1500f) { leaks[k].Live = false; continue; }
                Vector3 wp = transform.TransformPoint(lk.LP), wn = transform.TransformDirection(lk.LN).normalized;
                if (now >= s.RayAt) { s.RayAt = now + 0.8f; FindEdge(ref s, wp, wn); s.Edge = Sink(s.Edge); }
                Lost += q * dt;
                if (!s.HasGround) { lk.S = s; leaks[k] = lk; continue; }
                s.Seep += q * (near ? 0.6f : 1f) * dt;
                if (s.Seep > 0.0015f || now >= s.SeepAt) { s.SeepAt = now + 0.4f; if (s.Seep > 0f) { L.Feed(s.Edge, s.Seep); FedLitres += s.Seep; s.Seep = 0f; } }
                if (near)
                {
                    float qv = q * 0.45f;
                    s.Owe += qv * dt;
                    // aciklik govdeden asagi bakiyorsa damla oradan; kesit yuzu yandaysa alt dudaktan (c15); yoksa kenardan
                    Vector3 dp = lk.Lip ? wp : (wn.y < -0.3f ? wp + wn * 0.01f : s.EdgeSrc);
                    if (qv > 0.0022f)
                    {
                        // (c15) bol akis: dudaktan ince, kesik kesik akinti (gercek hacmi tasir)
                        if (now >= s.StreamEnd - 0.02f)
                        {
                            float dur = Random.Range(0.5f, 0.85f), v0 = 0.22f, r0 = Mathf.Clamp(Mathf.Sqrt(qv * 1e-3f / (Mathf.PI * v0)), 0.0012f, 0.0045f);
                            bool first = s.StreamEnd < now - 0.3f; float pay = Mathf.Max(0f, s.Owe) + qv * dur;
                            if (L.Stream(dp, Vector3.down, r0, v0, dur, transform, pay, 1, first ? 1 : 0, 0f, 0f, 0.15f)) { s.StreamEnd = now + dur; FedLitres += pay; s.Owe = -qv * dur; }
                        }
                    }
                    else if (s.Owe >= 0.00016f && now >= s.NextDrip)
                    {
                        float interval = 0.00016f / Mathf.Max(q * 0.4f, 1e-7f), grow = Mathf.Clamp(interval * 0.7f, 0.35f, 1.4f);
                        float r = Mathf.Pow(Mathf.Min(s.Owe, 0.00026f) * 1e-3f / 4.19f, 1f / 3f);
                        if (!L.AddDrip(dp, r, lk.Lip || wn.y < -0.3f ? transform : null, grow, s.Owe)) L.Feed(s.Edge, s.Owe);
                        FedLitres += s.Owe; s.Owe = 0f; s.NextDrip = now + grow;
                    }
                    if (s.Owe > 0.02f) { L.Feed(s.Edge, s.Owe); FedLitres += s.Owe; s.Owe = 0f; }
                }
                lk.S = s; leaks[k] = lk;
            }
        }
        static readonly Dictionary<Mesh, Vector3[]> vcache = new Dictionary<Mesh, Vector3[]>();
        static readonly Dictionary<Mesh, BoneWeight[]> wcache = new Dictionary<Mesh, BoneWeight[]>();
        static readonly Dictionary<Mesh, Matrix4x4[]> bcache = new Dictionary<Mesh, Matrix4x4[]>();
        static readonly RaycastHit[] hits = new RaycastHit[16];
        static readonly System.Diagnostics.Stopwatch sw = new System.Diagnostics.Stopwatch();

        void OnEnable() { All.Add(this); }
        void OnDisable() { All.Remove(this); }

        void Start() { Resolve(); lastPos = transform.position; }

        void Resolve()
        {
            wo = GetComponent<PrimalWounds>(); inj = GetComponent<PrimalInjury>(); prey = GetComponent<PrimalPrey>(); car = GetComponent<PrimalCarcass>();
            smr = GetComponentInChildren<SkinnedMeshRenderer>();
            Mass = prey != null ? prey.WeightKg : (car != null ? car.WeightKg : 80f);
            Litres = 0.07f * Mass;
            HeartHz = 241f * Mathf.Pow(Mathf.Max(1f, Mass), -0.25f) / 60f;        // allometrik nabiz: 60 kg ~86/dk, 5 t ~29/dk
            if (smr != null && smr.sharedMesh != null)
            {
                var m = smr.sharedMesh;
                if (!vcache.TryGetValue(m, out restV)) { restV = m.isReadable ? m.vertices : new Vector3[0]; vcache[m] = restV; }
                if (!wcache.TryGetValue(m, out restW)) { restW = m.isReadable ? m.boneWeights : new BoneWeight[0]; wcache[m] = restW; }
                if (!bcache.TryGetValue(m, out bind)) { bind = m.bindposes; bcache[m] = bind; }
                bones = smr.bones;
                bodyR = Mathf.Max(0.15f, Mathf.Min(smr.bounds.extents.x, smr.bounds.extents.z));
            }
            cols = GetComponentsInChildren<Collider>(); nextCols = Time.time + 2f;
        }

        /// <summary>Test (edit modu): canli akis (L/sn) zorla; olu say.</summary>
        [System.NonSerialized] public float DebugQ = -1f; [System.NonSerialized] public bool DebugDead;

        bool Dead { get { return DebugDead || (prey != null && prey.IsDead) || car != null || (inj != null && inj.Dead) || (wo != null && wo.IsDead); } }

        /// <summary>Dinlenme noktasinin dunya konumu ve normali: en yakin kosenin kemik agirliklariyla.</summary>
        bool WorldOf(ref Src s, Vector3 rest, Vector3 nrm, out Vector3 p, out Vector3 n)
        {
            p = n = Vector3.zero;
            if (bones == null || restV == null || restV.Length == 0 || restW.Length != restV.Length) return false;
            if (s.Vtx < 0)
            {
                float bd = float.MaxValue; int bi = 0;
                for (int i = 0; i < restV.Length; i++) { float d = (restV[i] - rest).sqrMagnitude; if (d < bd) { bd = d; bi = i; } }
                s.Vtx = bi;
            }
            var bw = restW[s.Vtx]; if (bw.boneIndex0 >= bones.Length || bones[bw.boneIndex0] == null) return false;
            Matrix4x4 m = PrimalLiquid.Skin(bones, bind, ref bw);
            p = m.MultiplyPoint3x4(rest); n = m.MultiplyVector(nrm).normalized;
            s.Bone = bones[bw.boneIndex0];
            return true;
        }

        static bool GroundBelow(Vector3 p, out Vector3 g, out Vector3 n)
        {
            RaycastHit hit;
            if (Physics.Raycast(p + Vector3.up * 0.05f, Vector3.down, out hit, 12f, PrimalLayers.GroundMask, QueryTriggerInteraction.Ignore))
            { g = hit.point; n = hit.normal; return g.y > PrimalWorld.WaterLevel + 0.02f; }
            g = p; n = Vector3.up; return false;
        }

        bool Mine(Collider c) { if (c == null) return false; for (int i = 0; i < cols.Length; i++) if (cols[i] == c) return true; return false; }

        /// <summary>Yatan govdede kanin yere indigi kenar: yaradan yatay disa dogru, yukaridan inen isin govdeye degmeyene kadar.</summary>
        void FindEdge(ref Src s, Vector3 wp, Vector3 wn)
        {
            Vector3 c = car != null ? car.Center : transform.position;
            Vector3 o = new Vector3(wn.x, 0f, wn.z);
            if (o.sqrMagnitude < 0.09f) { o = wp - c; o.y = 0f; }
            if (o.sqrMagnitude < 1e-6f) o = transform.right;
            o.Normalize();
            Vector3 q = wp, lastBody = wp; float step = Mathf.Max(0.03f, bodyR * 0.08f); bool found = false;
            for (int k = 0; k < 40; k++)
            {
                q = wp + o * (step * k);
                int n = Physics.RaycastNonAlloc(q + Vector3.up * 3f, Vector3.down, hits, 8f, ~0, QueryTriggerInteraction.Ignore);
                bool body = false; float gy = float.MinValue, by = float.MinValue;
                for (int i = 0; i < n; i++)
                {
                    var h = hits[i];
                    if (Mine(h.collider)) { body = true; by = Mathf.Max(by, h.point.y); }
                    else if (((1 << h.collider.gameObject.layer) & PrimalLayers.GroundMask) != 0) gy = Mathf.Max(gy, h.point.y);
                }
                if (body && by > gy + 0.02f) { lastBody = new Vector3(q.x, by, q.z); continue; }
                found = true; break;
            }
            Vector3 g, gn;
            if (!found) q = wp + o * bodyR;
            if (GroundBelow(q + Vector3.up * 0.5f, out g, out gn)) { s.Edge = g + o * 0.01f; s.GroundN = gn; s.HasGround = true; }
            else s.HasGround = false;
            // damla govdenin kenar cizgisinden duser: zeminden biraz yukari, kenarin hemen icinden
            s.EdgeSrc = new Vector3(q.x, Mathf.Min(lastBody.y, g.y + Mathf.Clamp(bodyR * 0.25f, 0.05f, 0.3f)), q.z) - o * 0.015f;
            if (s.EdgeSrc.y < g.y + 0.03f) s.EdgeSrc.y = g.y + 0.03f;
        }

        void LateUpdate() { if (float.IsNaN(PrimalLiquid.DebugClock)) Tick(); }

        public void Tick()
        {
            if (wo == null) { Resolve(); if (wo == null) return; }
            sw.Reset(); sw.Start();
            float now = PrimalLiquid.Now, dt = prevNow < 0f ? 0f : Mathf.Clamp(now - prevNow, 0f, 0.1f); prevNow = now;
            Vector3 pos = transform.position;
            if (dt > 0f) { Vector3 v = (pos - lastPos) / dt; if (v.sqrMagnitude > 900f) v = Vector3.zero; vel = Vector3.Lerp(vel, v, Mathf.Clamp01(dt * 8f)); }
            lastPos = pos;
            if (Time.time > nextCols) { cols = GetComponentsInChildren<Collider>(); nextCols = Time.time + 2f; if (car == null) car = GetComponent<PrimalCarcass>(); }
            if (dt <= 0f) return;
            bool dead = Dead;
            float b01 = inj != null ? inj.Blood01 : 1f;
            if (dead && deathT < 0f) { deathT = now; b01AtDeath = b01; }

            // ---- toplam akis (L/sn) ve yara agirliklari
            var ws = wo.Wounds; int nw = Mathf.Min(ws.Count, PrimalWounds.Max);
            float wsum = 0f;
            for (int k = 0; k < nw; k++)
            {
                var w = ws[k];
                if (src[k].Key != w.Seed) { src[k] = new Src { Key = w.Seed, Vtx = -1, T0 = now, NextDrip = now + 0.3f, RayAt = -1f }; }
                float wt = 0f;
                if (w.Kind == PrimalWounds.WoundKind.Gash) wt = w.RunB.z > 0f || w.Sev > 0.3f ? w.Sev * w.Sev : 0f;
                else if (w.Kind == PrimalWounds.WoundKind.Bite) wt = 0.25f;
                else if (w.Kind == PrimalWounds.WoundKind.Eye) wt = 0.06f;
                if (wo.Heal01(w) > 0.1f) wt = 0f;
                src[k].W = wt; src[k].Open = wt > 0f; wsum += wt;
            }
            float qAlive = 0f;
            if (!dead && inj != null)
            {
                float secPerHour = Mathf.Max(1f, PrimalEcology.DayLength) / 24f / Mathf.Max(1e-3f, PrimalInjury.DebugHourScale);
                qAlive = inj.BleedPerHour * Litres / secPerHour;
            }
            if (DebugQ >= 0f && !dead) qAlive = DebugQ;
            float pressure = Mathf.Sqrt(Mathf.Clamp01((b01 - 0.2f) / 0.8f));
            float hz = HeartHz * (1f + 0.8f * (1f - b01));
            float tau = 60f * Mathf.Pow(Mathf.Max(1f, Mass) / 60f, 0.12f);
            var L = PrimalLiquid.I; float spd = new Vector2(vel.x, vel.z).magnitude; bool moving = spd > 0.6f;
            bool cam = Camera.main != null; Vector3 cp = cam ? Camera.main.transform.position : pos;
            bool near = PrimalFx.IgnoreCamDistance || !cam || (cp - pos).sqrMagnitude < 45f * 45f;

            for (int k = 0; k < nw; k++)
            {
                if (!src[k].Open) continue;
                var w = ws[k]; var s = src[k];
                float q;            // L/sn
                if (!dead)
                {
                    q = wsum > 0f ? qAlive * s.W / wsum : 0f;
                    q = Mathf.Max(q, 0.00004f * Mathf.Pow(Litres / 4f, 0.66f) * Mathf.Clamp01(s.W * 3f));      // taze acik yara hic durmaz: yavas damla
                    s.QAlive = q;
                }
                else
                {
                    if (s.LeakA <= 0f)
                    {
                        // kalp durdu: kalan kanin bir kismi bu yaradan yercekimiyle sizar (buyuk yara daha cok)
                        s.LeakA = Litres * b01AtDeath * Mathf.Clamp(0.035f * s.W, 0.002f, 0.03f) / Mathf.Max(1f, wsum);     // (c15r2) olum sizintisi az: kanin cogu canliyken akti
                        s.T0 = Mathf.Max(s.T0, deathT);
                    }
                    float t = now - s.T0;
                    q = s.LeakA * (0.85f / tau * Mathf.Exp(-t / tau) + 0.15f / 360f * Mathf.Exp(-t / 360f)) + s.QAlive * Mathf.Exp(-(now - deathT) / 3f);
                }
                Lost += q * dt;
                Vector3 wp, wn;
                if (!WorldOf(ref s, w.Pos, w.Nrm, out wp, out wn)) { src[k] = s; continue; }
                // ---- cikis noktasi ve altindaki zemin (seyrek isin)
                Vector3 dp = wp; Transform follow = s.Bone;
                if (!dead && w.Anchor != null) { dp = w.Anchor.TransformPoint(w.AnchorLocal); follow = w.Anchor; }
                if (now >= s.RayAt)
                {
                    s.RayAt = now + (dead ? 0.7f : 0.25f) + 0.1f * (k % 3);
                    if (dead) { FindEdge(ref s, wp, wn); s.Edge = Sink(s.Edge); }
                    else { Vector3 g, gn; s.HasGround = GroundBelow(dp, out g, out gn); s.Ground = g; s.GroundN = gn; }
                }
                if (dead) dp = s.EdgeSrc;
                float qa = q;
                if (!near || !s.HasGround)
                {
                    s.Seep += q * dt;
                    if (s.Seep > 0.002f) { if (s.HasGround) L.Feed(dead ? s.Edge : s.Ground, s.Seep); FedLitres += s.Seep; s.Seep = 0f; }
                    src[k] = s; continue;
                }
                if (dead)
                {
                    // sizintinin cogu govdenin altindan/kenarindan dogrudan yere; kalani kenardan damlar
                    s.Seep += q * 0.65f * dt; qa = q * 0.35f;
                    if (s.Seep > 0.0015f || now >= s.SeepAt) { s.SeepAt = now + 0.4f; if (s.Seep > 0f) { L.Feed(s.Edge, s.Seep); FedLitres += s.Seep; s.Seep = 0f; } }
                }
                // ---- atardamar: kalp atisiyla yaradan fiskirma
                bool art = !dead && w.Kind == PrimalWounds.WoundKind.Gash && w.Sev >= 0.72f && q > 0.003f && pressure > 0.05f;
                if (art)
                {
                    float qj = q * 0.5f; qa = q - qj;
                    if (now >= s.JetEnd - 0.02f)
                    {
                        float beats = Mathf.Max(1f, Mathf.Round(1.2f * hz)), dur = beats / hz;
                        float v0 = Mathf.Lerp(0.55f, 1.5f, Mathf.Clamp01(q / 0.08f)) * pressure * Mathf.Clamp(Mathf.Pow(Mass / 60f, 0.08f), 0.8f, 1.4f);
                        float r0 = Mathf.Clamp(Mathf.Sqrt(qj * 1e-3f / (Mathf.PI * Mathf.Max(0.3f, v0) * 0.55f)), 0.0015f, 0.012f);
                        Vector3 d = (wn * 0.6f + Vector3.down * 0.4f).normalized;
                        bool first = s.JetEnd < now - 0.5f;
                        if (L.Stream(wp + wn * 0.004f, d, r0, v0, dur, s.Bone, qj * dur, 2, first ? 1 : 0, hz, 0f, 0.22f)) s.JetEnd = now + dur;
                        else { s.Seep += qj * dt; }
                    }
                }
                // ---- akintinin ucundan: damla / surekli ince akinti. Owe: GORUNEN hacim (VisK kat), gole giden = Owe / VisK
                float qv = qa * VisK;
                s.Owe += qv * dt; Dbg.Q = q; Dbg.Qv = qv; Dbg.Moving = moving;
                float vd = moving ? 0.00012f : 0.00016f;                  // tek damla (L): ~3.0-3.4 mm yaricap
                if (qv > 0.0016f && !moving)
                {
                    if (now >= s.StreamEnd - 0.02f)
                    {
                        float dur = Mathf.Lerp(0.55f, 0.9f, Random.value), v0 = 0.35f;
                        float r0 = Mathf.Clamp(Mathf.Sqrt(qv * 1e-3f / (Mathf.PI * v0)), 0.0013f, 0.015f);      // (c15) bol akista gorunur kalin, dustukce incelip kopan akinti
                        bool first = s.StreamEnd < now - 0.3f;
                        float hg = s.HasGround ? Mathf.Max(0.05f, dp.y - (dead ? s.Edge.y : s.Ground.y)) : 1f, tf = Mathf.Sqrt(2f * hg / 9.81f);     // (c15r2) akinti yere yakin kopar: surekli ince dusus + sona dogru damlalar
                        if (L.Stream(dp, Vector3.down, r0, v0, dur, follow, (s.Owe + qv * dur) / VisK, 1, first ? 1 : 0, 0f, 0f, Mathf.Clamp(tf * 0.8f, 0.18f, 0.55f))) { s.StreamEnd = now + dur; s.Owe = -qv * dur; Dbg.Streams++; }
                        else Dbg.StreamFail++;
                    }
                }
                else if (moving)
                {
                    // (c15r2) kosarken iz: yere kaybedilen kanin ~%65'i (kalani kil/deri emer). Hacim metre basina hesaplanir:
                    // ~70 mL/m gibi bol kanamada 3-6 m'den okunan iri lekeler, az kanamada seyrek kucuk damlalar.
                    // Lekeler kume kume (1-4), kumeler duzensiz aralikla (GapK), govde salinimiyla yana +-0.3-0.6 m dagilir;
                    // tek leke hacmi birbirine yakin (DropK: +-12%, %5 iri).
                    s.Owe -= qv * dt;
                    float qt = qa * 0.65f, perM = qt / Mathf.Max(spd, 0.6f);
                    float vDrop = Mathf.Clamp(perM / 7f, 0.00022f, 0.006f), evPerM = Mathf.Clamp(perM / (vDrop * 2.6f), 0.04f, 2.6f);
                    s.Owe += qt * dt;
                    if (s.NextDrip < now - 0.5f) s.NextDrip = now - dt * Random.value;
                    Vector3 fw = new Vector3(vel.x, 0f, vel.z) / Mathf.Max(spd, 0.01f), rt = new Vector3(fw.z, 0f, -fw.x);
                    float sk = Mathf.Clamp(Mathf.Min(bodyR, 1.5f) / 0.4f, 0.8f, 1.7f); int guard = 0;
                    while (s.NextDrip <= now && s.Owe >= vDrop && guard++ < 4)
                    {
                        float back = Mathf.Clamp(now - s.NextDrip, 0f, 0.3f);
                        s.Side = Mathf.Clamp(s.Side * 0.8f + Gauss() * 0.4f, -1.8f, 1.8f);           // govde / bacak salinimi: yavas yan kayma
                        Vector3 c0 = dp - vel * back + rt * ((s.Side * 0.3f + Gauss() * 0.12f) * sk);
                        float u = Random.value; int nd = u < 0.3f ? 1 : (u < 0.65f ? 2 : (u < 0.88f ? 3 : 4));
                        for (int d = 0; d < nd && s.Owe > vDrop * 0.5f; d++)
                        {
                            float vol = vDrop * DropK(), rv = Mathf.Min(Mathf.Pow(vol * 1e-3f / 4.19f, 1f / 3f), 0.0045f);
                            Vector3 at = c0 + rt * (Gauss() * 0.08f * sk) + fw * Random.Range(-0.14f, 0.14f) + Vector3.down * rv;
                            Vector3 v = vel * Random.Range(0.85f, 1.02f) + rt * (Gauss() * 0.25f) + Vector3.down * Random.Range(0.05f, 0.5f);
                            if (!L.AddFree(at, v, rv, false, vol, true)) L.TrailDrop(at, vel, vol);
                            FedLitres += vol; s.Owe -= vol; Dbg.Drops++;
                        }
                        s.NextDrip += 1f / Mathf.Max(spd * evPerM, 0.05f) * GapK();
                    }
                    if (s.Owe > vDrop * 6f) s.Owe = vDrop * 3f;           // fazlasi gorunmez (deri / kil emer)
                }
                else
                {
                    if (s.Need <= 0f) s.Need = vd * DropK();
                    if (s.Owe >= s.Need && now >= s.NextDrip)
                    {
                        float vis = Mathf.Min(s.Owe, s.Need), interval = vd / Mathf.Max(qv, 1e-7f);
                        float r = Mathf.Pow(vis * 1e-3f / 4.19f, 1f / 3f), pay = vis / VisK;
                        bool ok;
                        if (interval > 0.45f) { float grow = Mathf.Clamp(interval * 0.7f, 0.35f, 1.4f); ok = L.AddDrip(dp + Vector3.down * r * 0.3f, r, dead ? null : follow, grow, pay); s.NextDrip = now + grow; }
                        else ok = L.AddFree(dp + Vector3.down * r, Vector3.down * 0.2f, r, false, pay, false);
                        if (!ok) { L.Feed(dead ? s.Edge : s.Ground, pay); }
                        FedLitres += pay; s.Owe -= vis; s.Need = 0f;
                        if (s.Owe > vd * 6f) { float ex = s.Owe - vd * 3f; L.Feed(dead ? s.Edge : s.Ground, ex / VisK); FedLitres += ex / VisK; s.Owe -= ex; }
                    }
                }
                if (s.Owe > 0.02f) { L.Feed(dead ? s.Edge : s.Ground, s.Owe / VisK); FedLitres += s.Owe / VisK; s.Owe = 0f; Dbg.Feeds++; }     // guvenlik: birikmesin
                src[k] = s;
            }
            TickLeaks(now, dt, L, near);
            sw.Stop();
            if (msFrame != Time.frameCount) { LastMs = msAcc; msAcc = 0f; msFrame = Time.frameCount; }
            msAcc += (float)sw.Elapsed.TotalMilliseconds;
        }

        /// <summary>(c15r2) Lesin yere kan biraktigi noktalar birlesir: 1 m icindeki besleme ayni noktaya (tek gol, ada ada degil).</summary>
        readonly Vector3[] sinks = new Vector3[3]; int nSink;
        Vector3 Sink(Vector3 p)
        {
            for (int i = 0; i < nSink; i++) { Vector3 d = sinks[i] - p; d.y = 0f; if (d.sqrMagnitude < 1.1f * 1.1f && Mathf.Abs(sinks[i].y - p.y) < 0.5f) return sinks[i]; }
            if (nSink < sinks.Length) sinks[nSink++] = p;
            return p;
        }

        static float Gauss() { return (Random.value + Random.value + Random.value - 1.5f) * 2f; }

        /// <summary>Damla hacmi carpani: cogu birbirine yakin (+-12%), ara sira (5%) iri bir damla / kucuk sicrama.</summary>
        public static float DropK() { return Random.value < 0.05f ? Random.Range(2.0f, 3.4f) : Random.Range(0.88f, 1.12f); }

        /// <summary>Damla araligi carpani (ortalama ~1): kume (art arda), olagan, bosluk.</summary>
        public static float GapK()
        {
            float r = Random.value;
            return r < 0.28f ? Random.Range(0.08f, 0.3f) : (r < 0.82f ? Random.Range(0.55f, 1.5f) : Random.Range(1.8f, 3.6f));
        }

        /// <summary>Test: hayvanin kanama durumu.</summary>
        public string Report()
        {
            float b01 = inj != null ? inj.Blood01 : 1f;
            return name + " mass " + Mass.ToString("F0") + " kg blood " + Litres.ToString("F1") + " L b01 " + b01.ToString("F2") + " bph " + (inj != null ? inj.BleedPerHour.ToString("F2") : "-")
                + " dead " + Dead + " lost " + Lost.ToString("F2") + " L hz " + HeartHz.ToString("F2")
                + " dbg q " + Dbg.Q.ToString("F3") + " qv " + Dbg.Qv.ToString("F3") + " mov " + Dbg.Moving + " drops " + Dbg.Drops + " streams " + Dbg.Streams + "/" + Dbg.StreamFail + " feeds " + Dbg.Feeds;
        }
    }
}
