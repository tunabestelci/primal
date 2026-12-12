using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Akiskan kan (round 14). Ayri ayri kiymiklar yerine tek bagli sivi govdesi:
    /// - Jet: surekli akinti. Her nokta cikis anindan itibaren balistik (analitik) yol izler; uzadikca incelir (hacim korunur),
    ///   sonra bogumlanir, kopar ve yuvarlak damlalara toplanir. Agir vurusta nabizla atar ve zayiflar.
    /// - Drop: asili damla uzar, boynu incelir, kopar, duser.   - Strand: iki yuz arasinda uzayip kopan iplik.
    /// - Run: deri ustunde yavas akan, onde yuvarlak boncuklu akinti (yol dugumlerini PrimalWounds verir, kemiklere bagli).
    /// - Cut: bicak cizgisi boyunca kabaran, kenardan perde gibi inen kan.   - Pool (PrimalLiquid.Pools.cs): kaynasan yer golu.
    /// Her sey Time.time'in fonksiyonu (kare hizindan ve agir cekimden bagimsiz). Tek mesh, tek cizim; kare basina bellek ayirmaz.
    /// </summary>
    [DefaultExecutionOrder(600)]
    public partial class PrimalLiquid : MonoBehaviour
    {
        static PrimalLiquid inst;
        public static PrimalLiquid I
        {
            get
            {
                if (inst == null)
                {
                    if (!Application.isPlaying) inst = new GameObject("PrimalLiquidTest") { hideFlags = HideFlags.HideAndDontSave }.AddComponent<PrimalLiquid>();   // edit modu testi: sahneye dokunma
                    else
                    {
                        var fx = PrimalFx.I;
                        inst = fx.GetComponent<PrimalLiquid>();
                        if (inst == null) inst = fx.gameObject.AddComponent<PrimalLiquid>();
                    }
                    inst.Build();
                }
                return inst;
            }
        }

        /// <summary>Test: oyun saati yerine bu saat (sn). NaN = kapali.</summary>
        public static float DebugClock = float.NaN;
        public static float Now { get { return float.IsNaN(DebugClock) ? Time.time : DebugClock; } }
        /// <summary>Son karenin maliyeti (ms) ve kose sayisi: olcum icin.</summary>
        public static float LastMs; public static int LastVerts;

        static readonly int NowId = Shader.PropertyToID("_PrimalNow");
        static int nowFrame = -1;
        /// <summary>Yara shader'indaki akinti buyumesi icin ortak saat (karede bir kez).</summary>
        public static void PushClock()
        {
            if (float.IsNaN(DebugClock) && nowFrame == Time.frameCount) return;
            nowFrame = Time.frameCount;
            Shader.SetGlobalFloat(NowId, Now);
        }

        const float MaxCam = 70f;
        static readonly Vector3 Grav = new Vector3(0f, -9.81f, 0f);

        Material mat, poolMat;
        Mesh mesh; MeshRenderer mr; GameObject meshGo;
        Vector3 camPos; bool hasCam;

        void Awake() { if (inst == null) inst = this; Build(); }
        void OnDestroy()
        {
            if (mesh != null) Kill(mesh); if (mat != null) Kill(mat); if (poolMat != null) Kill(poolMat);
            foreach (var p in pools) { if (p.M != null) Kill(p.M); if (p.Tex != null) Kill(p.Tex); }
            if (inst == this) inst = null;
        }
        static void Kill(Object o) { if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }

        void Build()
        {
            if (mesh != null) return;
            var res = Resources.Load<Material>("PrimalBlood");
            mat = res != null ? new Material(res) : new Material(Shader.Find("Primal/Blood"));
            mat.SetFloat("_Mode", 0f); mat.SetFloat("_ZWrite", 1f); mat.renderQueue = 2470;
            poolMat = new Material(mat);
            poolMat.SetFloat("_Mode", 1f); poolMat.SetFloat("_ZWrite", 0f); poolMat.SetFloat("_OffsetF", -1f); poolMat.SetFloat("_OffsetU", -2f); poolMat.renderQueue = 2460;
            meshGo = new GameObject("BloodLiquid");
            meshGo.hideFlags = gameObject.hideFlags;
            meshGo.transform.SetParent(transform, false);
            mesh = new Mesh { name = "BloodLiquid" }; mesh.MarkDynamic();
            meshGo.AddComponent<MeshFilter>().sharedMesh = mesh;
            mr = meshGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.enabled = false;
        }

        static bool Near(Vector3 p)
        {
            if (PrimalFx.IgnoreCamDistance) return true;
            var cam = Camera.main;
            return cam == null || (cam.transform.position - p).sqrMagnitude < MaxCam * MaxCam;
        }

        static float H(float x) { x = Mathf.Sin(x * 12.9898f) * 43758.547f; return x - Mathf.Floor(x); }
        static float S01(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }
        static float S(float a, float b, float x) { return S01((x - a) / (b - a)); }

        // ================================================================ tup mesh'i

        const int MaxV = 40000;
        readonly Vector3[] vp = new Vector3[MaxV], vn = new Vector3[MaxV]; readonly Color32[] vc = new Color32[MaxV];
        readonly int[] ti = new int[MaxV * 6]; int nv, ni;

        const int MaxS = 160;
        readonly Vector3[] sp = new Vector3[MaxS]; readonly float[] sr = new float[MaxS];
        readonly Vector3[] sn = new Vector3[MaxS];       // deri normali (yassi akinti icin)
        readonly float[] sh = new float[MaxS];           // yassi akinti yuksekligi
        static readonly float[] cosT = new float[33], sinT = new float[33];
        static int trigN;

        /// <summary>(c15r2) Ekranda ~1 piksel kalinlik icin en kucuk yaricap (m): yakinda fiziksel boy, uzakta akinti/damla kaybolmaz.</summary>
        float VisR(Vector3 p) { return hasCam ? Mathf.Min(0.0011f * (camPos - p).magnitude, 0.012f) : 0f; }

        static void Trig(int n)
        {
            if (trigN == n) return; trigN = n;
            for (int i = 0; i < n; i++) { cosT[i] = Mathf.Cos(i * Mathf.PI * 2f / n); sinT[i] = Mathf.Sin(i * Mathf.PI * 2f / n); }
        }

        /// <summary>(c15) Tube'a yazilan kan yasi (vertex g, 0 taze .. 255 koyu/kuru).</summary>
        byte tubeAge;
        static byte AgeOf(float sec, float full) { return (byte)(255f * Mathf.Clamp01(sec / full) * 0.85f); }

        static byte ThinOf(float r) { return (byte)(255f * Mathf.Clamp01(1f - r / 0.022f)); }

        /// <summary>sp/sr dizisindeki n noktayi tup olarak ekler. flat: sn normaline yatik, yukseklik sh (deri ustu akinti).</summary>
        void Tube(int n, int sides, bool flat)
        {
            if (n < 2 || nv + n * sides > MaxV) return;
            Trig(sides);
            Vector3 side = Vector3.zero, tPrev = Vector3.zero;
            int start = nv;
            for (int i = 0; i < n; i++)
            {
                int ia = i > 0 ? i - 1 : 0, ib = i < n - 1 ? i + 1 : n - 1;
                Vector3 t = sp[ib] - sp[ia];
                float ds = t.magnitude;
                if (ds > 1e-7f) t /= ds; else t = tPrev.sqrMagnitude > 0f ? tPrev : Vector3.down;
                float nt = sr[ia] - sr[ib], nr = Mathf.Max(ds, 1e-6f);
                float nl = 1f / Mathf.Sqrt(nt * nt + nr * nr); nt *= nl; nr *= nl;
                Vector3 up;
                if (flat)
                {
                    up = sn[i]; side = Vector3.Cross(up, t);
                    if (side.sqrMagnitude < 1e-8f) side = Vector3.Cross(up, Vector3.right);
                    side.Normalize();
                }
                else
                {
                    if (i == 0) side = Vector3.Cross(t, Mathf.Abs(t.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                    else
                    {
                        side -= t * Vector3.Dot(side, t);
                        float sl = side.sqrMagnitude;
                        side = sl > 1e-8f ? side / Mathf.Sqrt(sl) : Vector3.Cross(t, Mathf.Abs(t.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                    }
                    up = Vector3.Cross(t, side);
                }
                tPrev = t;
                float r = sr[i], hh = flat ? sh[i] : r;
                float kx = flat ? hh / Mathf.Max(r, 1e-6f) : 1f;      // elips normali
                var c = new Color32(ThinOf(flat ? hh * 2.2f : r), tubeAge, 0, 255);
                for (int k = 0; k < sides; k++)
                {
                    vp[nv] = sp[i] + side * (cosT[k] * r) + up * (sinT[k] * hh);
                    vn[nv] = ((side * (cosT[k] * kx) + up * sinT[k]) * nr + t * nt).normalized;
                    vc[nv] = c;
                    nv++;
                }
            }
            for (int i = 0; i + 1 < n; i++)
                for (int k = 0; k < sides; k++)
                {
                    int a = start + i * sides + k, b = start + i * sides + (k + 1) % sides, c = a + sides, d = b + sides;
                    ti[ni++] = a; ti[ni++] = c; ti[ni++] = b;
                    ti[ni++] = b; ti[ni++] = c; ti[ni++] = d;
                }
        }

        int SidesFor(Vector3 p, out int per)
        {
            float d = hasCam ? (camPos - p).sqrMagnitude : 25f;
            if (d < 12f * 12f) { per = 9; return 10; }
            if (d < 28f * 28f) { per = 7; return 7; }
            per = 5; return 5;
        }

        // ================================================================ jet (fiskirma)

        const int JN = 128;                 // dugum sayisi (2 dugum = 1 boncuk)
        struct Node { public float R, V; public Vector3 P, Vel; }
        struct Bead { public float LandT; public Vector3 LandP, LandN; public byte State; }   // State: 0 hesaplanmadi, 1 ucuyor, 2 bitti
        class Jet
        {
            public bool Live; public Transform Follow; public Vector3 LP, LD, P, D, PP, PD; public float T0, Dur, R0, V0, DT, Seed, NeckT, PrevT;
            public int Pulses; public float Beat, Jit; public int N, M, First;        // N: kesin dugum, M: son gecerli indeks (gecici dugum dahil)
            public float Pay, Hz, Ph; public byte Shape, Ramp;                          // Pay: yere dusen gercek hacim / gorunen hacim. Shape 1: surekli akinti, 2: kalp atisiyla atan surekli
            public readonly Node[] Nd = new Node[JN + 2]; public readonly Bead[] Bd = new Bead[JN / 2 + 2];
        }
        readonly List<Jet> jets = new List<Jet>();
        const int MaxJets = 40;

        Jet NewJet()
        {
            foreach (var j in jets) if (!j.Live) return j;
            if (jets.Count >= MaxJets) return null;
            var n = new Jet(); jets.Add(n); return n;
        }

        /// <summary>Surekli akinti. pulses 1: tek soluk; >1: kalp atisiyla atan ve zayiflayan. neckT: kopma suresi (sn).</summary>
        public void AddJet(Vector3 pos, Vector3 dir, float r0, float v0, float dur, int pulses, Transform follow, float jitter, float neckT, float delay = 0f)
        {
            NewJetAt(pos, dir, r0, v0, dur, pulses, follow, jitter, neckT, delay, 0, 0, 0f, 0f, -1f);
        }

        /// <summary>Surekli akinti parcasi (PrimalBleeder): shape 1 duz, 2 kalp atisiyla (hz, ph: mutlak evre). ramp bit0: baslangic acilir,
        /// bit1: sonda kapanir. payLitres: bu parcanin yere birakacagi gercek kan (litre). Olusmazsa false (cagiran dogrudan yere birakir).</summary>
        public bool Stream(Vector3 pos, Vector3 dir, float r0, float v0, float dur, Transform follow, float payLitres, int shape, int ramp, float hz, float ph, float neckT)
        {
            return NewJetAt(pos, dir, r0, v0, dur, 1, follow, shape == 2 ? 0.02f : 0.012f, neckT, 0f, shape, ramp, hz, ph, payLitres * 1e-3f) != null;
        }

        Jet NewJetAt(Vector3 pos, Vector3 dir, float r0, float v0, float dur, int pulses, Transform follow, float jitter, float neckT, float delay, int shape, int ramp, float hz, float ph, float pay)
        {
            if (!Near(pos)) return null;
            var j = NewJet(); if (j == null) return null;
            dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector3.up;
            j.Live = true; j.Follow = follow; j.P = j.PP = pos; j.D = j.PD = dir;
            if (follow != null) { j.LP = follow.InverseTransformPoint(pos); j.LD = follow.InverseTransformDirection(dir); }
            j.T0 = Now + delay; j.PrevT = j.T0; j.R0 = r0; j.V0 = v0; j.Dur = dur; j.Pulses = pulses; j.Beat = dur / Mathf.Max(1, pulses);
            j.Seed = Random.value * 100f; j.Jit = jitter; j.NeckT = neckT; j.N = 0; j.M = 0; j.First = 0;
            float lam = Mathf.Clamp(r0 * 11f / Mathf.Max(0.5f, v0), 0.022f, 0.09f);     // boncuk araligi (sn): ~11 yaricapta bir bogum
            j.DT = Mathf.Max(lam * 0.5f, dur / (JN - 4));
            for (int i = 0; i < j.Bd.Length; i++) j.Bd[i].State = 0;
            j.Shape = (byte)shape; j.Ramp = (byte)ramp; j.Hz = hz; j.Ph = ph;
            // gorunen hacim (tup integrali) -> istenen gercek hacim orani; pay < 0: gorunen hacim kadar
            float e = 0f; const int K = 24;
            for (int k = 0; k < K; k++) { float kv, kr; Env(j, (k + 0.5f) * dur / K, out kv, out kr); e += Mathf.PI * r0 * kr * r0 * kr * v0 * kv * dur / K; }
            j.Pay = pay < 0f || e < 1e-12f ? 1f : pay / e;
            return j;
        }



        /// <summary>Cikis zarfi: x sn icin hiz ve yaricap carpani.</summary>
        static void Env(Jet j, float x, out float kv, out float kr)
        {
            float u = Mathf.Clamp01(x / j.Dur);
            if (j.Shape > 0)
            {
                float rin = (j.Ramp & 1) != 0 ? S01(x / Mathf.Min(0.08f, j.Dur * 0.3f)) : 1f, rout = (j.Ramp & 2) != 0 ? 1f - S(0.7f, 1f, u) : 1f;
                kv = 1f; kr = rin * Mathf.Pow(Mathf.Max(0f, rout), 0.6f);
                if (j.Shape == 2)
                {
                    float ph = (j.T0 + x) * j.Hz + j.Ph, fp = ph - Mathf.Floor(ph);
                    float sp = fp < 0.2f ? S01(fp / 0.2f) : 1f - S01((fp - 0.2f) / 0.8f);          // sistol: hizli yukselir, diyastol: yavas soner
                    kv = Mathf.Lerp(0.36f, 1f, sp); kr *= Mathf.Lerp(0.5f, 1f, sp);
                }
                return;
            }
            float open = S01(x / Mathf.Min(0.05f, j.Dur * 0.3f));
            if (j.Pulses <= 1) { kv = Mathf.Lerp(0.5f, 1f, 1f - u * u); kr = open * Mathf.Pow(Mathf.Max(0f, 1f - u), 0.6f); return; }
            float tail = 1f - S(0.62f, 1f, u);
            float b = x / j.Beat, f = b - Mathf.Floor(b);
            float s = f < 0.22f ? S01(f / 0.22f) : 1f - S01((f - 0.22f) / 0.78f);       // atis: hizli yukselir, yavas soner
            float w = Mathf.Exp(-0.34f * b);
            kv = Mathf.Lerp(0.66f, 1f, s) * Mathf.Lerp(0.5f, 1f, w) * Mathf.Lerp(0.6f, 1f, tail);
            kr = open * Mathf.Lerp(0.5f, 1f, s) * Mathf.Lerp(0.5f, 1f, w) * Mathf.Pow(Mathf.Max(0f, tail), 0.6f);
        }

        Node MakeNode(Jet j, float t, float now)
        {
            float x = Mathf.Min(t - j.T0, j.Dur);
            float u = now > j.PrevT + 1e-5f ? Mathf.Clamp01((t - j.PrevT) / (now - j.PrevT)) : 1f;
            Vector3 p = Vector3.Lerp(j.PP, j.P, u), d = Vector3.Lerp(j.PD, j.D, u).normalized;
            float kv, kr; Env(j, x, out kv, out kr);
            // dusuk frekansli savrulma: akinti dalgalanir ama dagilmaz
            float s = j.Seed, w = x * 5.5f;
            Vector3 side = Vector3.Cross(d, Vector3.up); if (side.sqrMagnitude < 1e-4f) side = Vector3.right; side.Normalize();
            Vector3 up = Vector3.Cross(side, d);
            d += (side * (Mathf.PerlinNoise(s, w) - 0.5f) + up * (Mathf.PerlinNoise(s + 31f, w) - 0.5f)) * (2f * j.Jit);
            return new Node { P = p, Vel = d * (j.V0 * kv), R = j.R0 * kr, V = j.V0 * kv };
        }

        void Emit(Jet j, float now)
        {
            if (j.Follow != null) { j.P = j.Follow.TransformPoint(j.LP); j.D = j.Follow.TransformDirection(j.LD).normalized; }
            float end = Mathf.Min(now, j.T0 + j.Dur);
            while (j.N < JN && j.T0 + j.N * j.DT <= end + 1e-5f) { j.Nd[j.N] = MakeNode(j, j.T0 + j.N * j.DT, now); j.N++; }
            // akinti henuz surerken uc, yaraya bagli kalsin: bir sonraki dugum gecici olarak simdiki konumla doldurulur
            if (now < j.T0 + j.Dur && j.N < JN) { j.Nd[j.N] = MakeNode(j, j.T0 + j.N * j.DT, now); j.M = j.N; } else j.M = j.N - 1;
            j.PP = j.P; j.PD = j.D; j.PrevT = now;
        }

        static Vector3 CR(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t)
        {
            return 0.5f * ((2f * b) + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * (t * t) + (3f * b - a - 3f * c + d) * (t * t * t));
        }

        /// <summary>x = dugum birimi (kesirli). t anindaki konum, cikis yaricapi ve hizi.</summary>
        static void Eval(Jet j, float x, float t, out Vector3 p, out float r, out float v)
        {
            int m = j.M, i = Mathf.Clamp(Mathf.FloorToInt(x), 0, Mathf.Max(0, m - 1)); float f = Mathf.Clamp01(x - i);
            int a = Mathf.Max(0, i - 1), c = Mathf.Min(m, i + 1), d = Mathf.Min(m, i + 2);
            float age = Mathf.Max(0f, t - (j.T0 + x * j.DT));
            Vector3 p0 = CR(j.Nd[a].P, j.Nd[i].P, j.Nd[c].P, j.Nd[d].P, f), vel = CR(j.Nd[a].Vel, j.Nd[i].Vel, j.Nd[c].Vel, j.Nd[d].Vel, f);
            p = p0 + vel * age + Grav * (0.5f * age * age);
            r = Mathf.Lerp(j.Nd[i].R, j.Nd[c].R, f); v = Mathf.Lerp(j.Nd[i].V, j.Nd[c].V, f);
        }

        static bool Land(Vector3 p, Vector3 v, out float t, out Vector3 lp, out Vector3 ln)
        {
            const float dt = 0.07f; Vector3 a = p;
            for (int i = 1; i <= 26; i++)
            {
                float u = i * dt; Vector3 b = p + v * u + Grav * (0.5f * u * u);
                RaycastHit hit;
                if (Physics.Linecast(a, b, out hit, PrimalLayers.GroundMask, QueryTriggerInteraction.Ignore))
                {
                    float f = (hit.point - a).magnitude / Mathf.Max(1e-5f, (b - a).magnitude);
                    t = (i - 1 + f) * dt; lp = hit.point; ln = hit.normal; return true;
                }
                a = b;
            }
            t = 99f; lp = a; ln = Vector3.up; return false;
        }

        /// <summary>b sinirinin (boncuk b-1 ile b arasi) kopma yasi.</summary>
        static float Pinch(Jet j, int b) { return b <= 0 ? 0f : j.NeckT * (0.75f + 0.55f * H(j.Seed + b * 3.7f)); }

        void TickJet(Jet j, float now)
        {
            if (now < j.T0) return;
            Emit(j, now);
            if (j.M < 1) return;
            bool done = now >= j.T0 + j.Dur;
            int per, sides = SidesFor(j.P, out per);
            float xNow = Mathf.Min((now - j.T0) / j.DT, j.M);
            int top = (int)(xNow * 0.5f);
            bool any = false, cont = false; int n = 0;
            for (int b = top; b >= j.First; b--)      // yaradan (yeni) uca (eski) dogru; kopmamis komsular ayni tupte
            {
                float x0 = b * 2f, x1 = Mathf.Min(x0 + 2f, xNow);
                if (x1 - x0 < 1e-3f || j.Bd[b].State == 2) { if (n > 1) Tube(n, sides, false); n = 0; cont = false; continue; }
                bool full = x0 + 2f <= j.N - 1 || done;
                float xc = (x0 + x1) * 0.5f, ac = now - (j.T0 + xc * j.DT);
                if (full && j.Bd[b].State == 0)
                {
                    var nd = j.Nd[Mathf.Min(j.M, b * 2 + 1)]; float lt; Vector3 lp0, ln0; Land(nd.P, nd.Vel, out lt, out lp0, out ln0);
                    j.Bd[b].LandT = lt; j.Bd[b].LandP = lp0; j.Bd[b].LandN = ln0; j.Bd[b].State = 1;
                }
                // uclardaki bogum: iki komsu ayni degeri gorur, yaricap sicramaz
                float ageOld = now - (j.T0 + x0 * j.DT), ageNew = now - (j.T0 + x1 * j.DT);
                float ptOld = Pinch(j, b), ptNew = full && x1 < xNow - 1e-3f ? Pinch(j, b + 1) : (done ? 0f : 1e6f);
                float kOld = ptOld <= 0f ? 0f : S(0.25f, 1f, ageOld / ptOld), kNew = ptNew <= 0f || ptNew > 1e5f ? 0f : S(0.25f, 1f, ageNew / ptNew);
                float since = full ? Mathf.Min(ageOld - ptOld, ageNew - ptNew) : -1f;      // iki ucu da kopali gecen sure
                if (b == 0 || (done && x1 >= xNow - 1e-3f)) since = Mathf.Min(since, ac - j.NeckT * 0.8f);
                float k2 = S01(since / (j.NeckT * 0.8f));
                if (n + per + 1 > MaxS) { Tube(n, sides, false); n = 0; cont = false; }
                if (cont) n--;
                int s0 = n; float vol = 0f; Vector3 prev = Vector3.zero;
                for (int s = 0; s <= per; s++)
                {
                    float ph = (s / (float)per) * 2f - 1f;                  // -1 yeni uc, +1 eski uc
                    float q = k2 > 0f ? Mathf.Lerp(ph, Mathf.Sin(ph * Mathf.PI * 0.5f), k2) : ph;
                    float x = Mathf.Lerp(x1, x0, q * 0.5f + 0.5f);
                    Vector3 p, pe; float r, v, re, ve; Eval(j, x, now, out p, out r, out v);
                    Eval(j, x + 0.25f < xNow ? x + 0.25f : x - 0.25f, now, out pe, out re, out ve);
                    // hacim korunur: hizla gerilen yer incelir
                    float str = (pe - p).magnitude / Mathf.Max(1e-5f, 0.25f * j.DT * Mathf.Max(0.4f, v));
                    r /= Mathf.Sqrt(Mathf.Clamp(str, 0.55f, 14f));
                    sp[n] = p; sr[n] = r; n++;
                    if (s > 0) vol += (p - prev).magnitude * r * r;
                    prev = p;
                }
                Vector3 pc; float rc, v0; Eval(j, xc, now, out pc, out rc, out v0);
                float R = Mathf.Min(Mathf.Pow(Mathf.Max(1e-12f, vol * 0.75f), 1f / 3f), j.R0 * 1.75f);
                float far = j.Bd[b].State == 1 && j.Bd[b].LandT > 50f ? 1f - S(1.2f, 1.7f, ac) : 1f;
                {
                    float hs = H(j.Seed + b * 5.3f), km = 0.5f * (kOld + kNew), bulge = 1f / Mathf.Sqrt(1f - 0.5f * km);
                    Vector3 ax = sp[n - 1] - sp[s0]; ax = ax.sqrMagnitude > 1e-9f ? ax.normalized : Vector3.down;
                    float a2 = Mathf.Max(0f, since - j.NeckT * 0.4f);
                    float wob = 1f + (0.24f * Mathf.Exp(-a2 * 6f) * Mathf.Cos(a2 * 34f + hs * 6f) + 0.1f) * k2;      // damla titrer, sonra durulur
                    for (int s = 0; s <= per; s++)
                    {
                        float ph = (s / (float)per) * 2f - 1f, sn1 = Mathf.Sin(ph * Mathf.PI * 0.5f), c2 = 1f - sn1 * sn1;
                        int q = s0 + s;
                        float r = sr[q] * Mathf.Sqrt(Mathf.Max(0f, 1f - (ph > 0f ? kOld : kNew) * (1f - c2))) * (1f + (bulge - 1f) * c2);
                        if (k2 > 0f)
                        {
                            r = Mathf.Lerp(r, R * Mathf.Sqrt(Mathf.Max(0f, c2) / wob), k2);
                            sp[q] = Vector3.Lerp(sp[q], pc + ax * (R * wob * sn1), k2);
                        }
                        sr[q] = j.Shape > 0 ? Mathf.Max(r * far, VisR(sp[q]) * far * S01(r / (j.R0 * 0.08f + 1e-6f))) : r * far;      // (c15r2) uzaktan okunur akinti
                    }
                }
                if (j.Bd[b].State == 1)
                {
                    float lt = j.Bd[b].LandT; Vector3 lp = j.Bd[b].LandP, ln = j.Bd[b].LandN;
                    if (lt < 50f && ac > lt - 0.25f)          // zeminin altinda kalan kisim gole karisir
                        for (int s = s0; s < n; s++)
                        {
                            float h = Vector3.Dot(sp[s] - lp, ln);
                            if (h < sr[s]) { float k = Mathf.Clamp01((h + sr[s]) / Mathf.Max(1e-5f, 2f * sr[s])); if (h < 0f) sp[s] -= ln * h; sr[s] *= Mathf.Sqrt(k); }
                        }
                    bool gone = ac >= lt, lost = lt > 50f && ac > 1.72f;
                    if (gone || lost)
                    {
                        j.Bd[b].State = 2;
                        float vb = 4.19f * R * R * R;
                        if (gone && vb > 1e-9f) AddSplat(lp, ln, vb * j.Pay, j.Nd[Mathf.Min(j.M, b * 2 + 1)].Vel + Grav * ac, H(j.Seed + b * 9.1f));
                        n = cont ? s0 + 1 : s0; if (n > 1) Tube(n, sides, false); n = 0; cont = false; continue;
                    }
                }
                any = true;
                bool split = b == 0 || kOld >= 0.999f || j.Bd[b - 1].State == 2;
                if (split) { Tube(n, sides, false); n = 0; cont = false; } else cont = true;
            }
            if (n > 1) Tube(n, sides, false);
            while (j.First < top && j.Bd[j.First].State == 2) j.First++;
            if (done && (!any || now > j.T0 + j.Dur + 3f)) j.Live = false;
        }

        // ================================================================ damla

        struct Drop
        {
            public byte Mode;             // 1 asili buyuyor, 2 dusuyor
            public Transform Follow; public Vector3 L, P, V, LandP, LandN; public float T0, Grow, R, LandT, Seed, Pay; public bool Crown, Trail;
        }
        const int MaxDrops = 128;
        readonly Drop[] drops = new Drop[MaxDrops];

        int FreeDrop() { for (int i = 0; i < MaxDrops; i++) if (drops[i].Mode == 0) return i; return -1; }

        /// <summary>Asili damla: dolar, uzar, boynu incelir, kopar, duser.</summary>
        public void AddDrip(Vector3 p, float r, Transform follow, float grow) { AddDrip(p, r, follow, grow, 0f); }

        /// <summary>payLitres: yere dusunce birakacagi gercek kan (0: gorunen hacim). Olusmazsa false.</summary>
        public bool AddDrip(Vector3 p, float r, Transform follow, float grow, float payLitres)
        {
            if (!Near(p)) return false;
            int i = FreeDrop(); if (i < 0) return false;
            drops[i] = new Drop { Mode = 1, Follow = follow, L = follow != null ? follow.InverseTransformPoint(p) : p, P = p, T0 = Now, Grow = grow, R = r, Seed = Random.value * 10f, Pay = payLitres * 1e-3f };
            return true;
        }

        /// <summary>Serbest ucan damla.</summary>
        public void AddFree(Vector3 p, Vector3 v, float r, bool crown) { AddFree(p, v, r, crown, 0f, false); }

        /// <summary>trail: kosan hayvanin damlasi; golun olmadigi yere iz lekesi (PrimalTracks) olarak duser.</summary>
        public bool AddFree(Vector3 p, Vector3 v, float r, bool crown, float payLitres, bool trail)
        {
            if (!crown && !Near(p)) return false;
            int i = FreeDrop(); if (i < 0) { DropFails++; return false; }
            var d = new Drop { Mode = 2, P = p, V = v, T0 = Now, R = r, Seed = Random.value * 10f, Crown = crown, Pay = payLitres * 1e-3f, Trail = trail };
            Land(p, v, out d.LandT, out d.LandP, out d.LandN);
            drops[i] = d;
            return true;
        }

        void TickDrops(float now)
        {
            for (int i = 0; i < MaxDrops; i++)
            {
                if (drops[i].Mode == 0) continue;
                var d = drops[i]; float t = now - d.T0;
                int per, sides = SidesFor(d.P, out per); int n = per + 5;
                if (d.Mode == 1)
                {
                    Vector3 p = d.Follow != null ? d.Follow.TransformPoint(d.L) : d.P;
                    d.P = p;
                    float u = Mathf.Clamp01(t / d.Grow), R = d.R * Mathf.Pow(u, 0.4f), st = u * u * u;
                    float len = R * (0.9f + 3.2f * st), neck = Mathf.Lerp(0.9f, 0.06f, S(0.3f, 1f, u));
                    for (int s = 0; s <= n; s++)
                    {
                        float q = s / (float)n, y = q * (len + R * 0.985f), bd = (y - len) / R;
                        float bulb = Mathf.Abs(bd) < 1f ? R * Mathf.Sqrt(1f - bd * bd) : 0f;
                        float cone = y < len ? R * Mathf.Lerp(Mathf.Lerp(1.1f, 0.75f, st), neck, S01(y / (len * 0.8f + 1e-5f))) : 0f;
                        float m = Mathf.Max(bulb, cone), mn = Mathf.Min(bulb, cone);
                        sp[s] = p + Vector3.down * (y - R * 0.35f);
                        sr[s] = Mathf.Max(1e-5f, m + 0.15f * mn * (1f - mn / Mathf.Max(m, 1e-6f)));
                    }
                    Tube(n + 1, sides, false);
                    if (u >= 1f)
                    {
                        d.Mode = 2; d.P = p + Vector3.down * (len - R * 0.35f); d.V = Vector3.down * 0.1f; d.T0 = now; d.Crown = false; d.Grow = -1f;   // kuyruklu dogar
                        if (d.Follow != null) d.V += PrimalBleeder.VelocityOf(d.Follow);
                        Land(d.P, d.V, out d.LandT, out d.LandP, out d.LandN);
                        Retract(p + Vector3.up * R * 0.35f, d.Follow, R * 0.7f, len - R);
                    }
                }
                else
                {
                    if (t >= d.LandT || t > 2.2f)
                    {
                        if (d.LandT < 50f)
                        {
                            float vol = d.Pay > 0f ? d.Pay : 4.19f * d.R * d.R * d.R;
                            if (d.Trail && DepthAt(d.LandP) >= HVis * 3000f) TrailSplats++;
                            if (d.Trail && DepthAt(d.LandP) < HVis * 3000f) TrailStain(d.LandP, d.LandN, d.Pay > 0f ? d.Pay : 4.19f * d.R * d.R * d.R, d.V + Grav * t);      // (c15r2) leke tasidigi gercek hacimle
                            else AddSplat(d.LandP, d.LandN, vol, d.V + Grav * t, d.Crown ? 2f : H(d.Seed));
                        }
                        drops[i].Mode = 0; continue;
                    }
                    Vector3 c = d.P + d.V * t + Grav * (0.5f * t * t), v = d.V + Grav * t;
                    Vector3 ax = v.sqrMagnitude > 1e-6f ? -v.normalized : Vector3.up;      // kuyruk geriye
                    bool drip = d.Grow < 0f;
                    float tail = drip ? 2.4f * Mathf.Exp(-t * 14f) : 0f;
                    float e = 1f + Mathf.Min(0.2f, v.magnitude * 0.03f) + 0.18f * (1f - Mathf.Exp(-t * 30f)) * Mathf.Exp(-t * 7f) * Mathf.Cos(t * 38f);
                    float R = Mathf.Max(d.R, d.Pay > 0f ? VisR(c) * 0.8f : 0f) * (drip ? 1f : S01(t / 0.06f)) * (d.LandT > 50f ? 1f - S(1.5f, 2.1f, t) : 1f);
                    for (int s = 0; s <= n; s++)
                    {
                        float ph = (s / (float)n) * 2f - 1f, cs = Mathf.Cos(ph * Mathf.PI * 0.5f), sn1 = Mathf.Sin(ph * Mathf.PI * 0.5f);
                        float y = sn1 * R * e, r = R * cs / Mathf.Sqrt(e);
                        if (sn1 > 0f) { y += tail * R * sn1 * sn1; r *= 1f - 0.45f * sn1 * Mathf.Min(1f, tail + 0.35f); }
                        sp[s] = c + ax * y; sr[s] = Mathf.Max(r, 1e-5f);
                    }
                    Tube(n + 1, sides, false);
                }
                drops[i] = d;
            }
        }

        // ================================================================ iplik (parca koparken)

        struct Strand
        {
            public bool Live; public Transform A, B; public Vector3 LA, LB, PA, PB, Mid; public float T0, R, L0, Break, Max, At, BreakT;
        }
        const int MaxStrands = 40;
        readonly Strand[] strands = new Strand[MaxStrands];

        void AddStrand(Vector3 pa, Transform a, Vector3 pb, Transform b, float r, float breakLen, float maxT)
        {
            for (int i = 0; i < MaxStrands; i++)
            {
                if (strands[i].Live) continue;
                strands[i] = new Strand
                {
                    Live = true, A = a, B = b, LA = a != null ? a.InverseTransformPoint(pa) : pa, LB = b != null ? b.InverseTransformPoint(pb) : pb, PA = pa, PB = pb,
                    T0 = Now, R = r, L0 = Mathf.Max(0.02f, r * 5f), Break = breakLen, Max = maxT, At = Random.Range(0.35f, 0.65f), BreakT = -1f
                };
                return;
            }
        }

        /// <summary>Damla koptuktan sonra deride kalan boyun geri cekilir.</summary>
        void Retract(Vector3 root, Transform follow, float r, float len)
        {
            for (int i = 0; i < MaxStrands; i++)
            {
                if (strands[i].Live) continue;
                strands[i] = new Strand { Live = true, A = follow, LA = follow != null ? follow.InverseTransformPoint(root) : root, PA = root, PB = root, Mid = root + Vector3.down * Mathf.Max(0.001f, len), T0 = Now, R = r, L0 = -1f, BreakT = Now };
                return;
            }
        }

        void TickStrands(float now)
        {
            for (int i = 0; i < MaxStrands; i++)
            {
                if (!strands[i].Live) continue;
                var s = strands[i]; float t = now - s.T0;
                if (s.A != null) s.PA = s.A.TransformPoint(s.LA);
                if (s.B != null) s.PB = s.B.TransformPoint(s.LB);
                Vector3 ab = s.PB - s.PA; float L = ab.magnitude;
                int per, sides = Mathf.Max(5, SidesFor(s.PA, out per) - 3); const int n = 18;
                if (s.L0 < 0f)
                {
                    float u = (now - s.BreakT) / 0.22f;
                    if (u >= 1.6f) { strands[i].Live = false; continue; }
                    Half(s.PA, s.Mid, s.R * 0.6f, s.R * 0.12f, u, 10, sides); continue;
                }
                float grow = S01(t / 0.08f), thin = s.R * Mathf.Sqrt(s.L0 / (s.L0 + L)) * grow, foot = s.R * 1.5f * grow;
                float sag = L * 0.14f + 0.6f * Mathf.Min(t, 1f) * Mathf.Min(t, 1f) * Mathf.Min(L, 0.2f);
                if (s.BreakT < 0f)
                {
                    float strain = Mathf.Max(L / s.Break, t / s.Max), neck = 1f - S(0.6f, 1f, strain);
                    for (int k = 0; k <= n; k++)
                    {
                        float q = k / (float)n, bell = 4f * q * (1f - q), e = Mathf.Min(q, 1f - q) * L;
                        sp[k] = s.PA + ab * q + Vector3.down * (sag * bell);
                        float r = thin + (foot - thin) * Mathf.Exp(-e / (s.R * 2.2f)), dn = (q - s.At) / 0.22f;
                        float ec = Mathf.Clamp01(e / (foot * 0.7f)); sr[k] = Mathf.Max(r * (1f - (1f - neck) * Mathf.Exp(-dn * dn)) * Mathf.Sqrt(ec * (2f - ec)), 0.0001f);      // kok kapali yarim kure (ici gorunmez)
                    }
                    Tube(n + 1, sides, false);
                    if (strain >= 1f)
                    {
                        s.BreakT = now;
                        s.Mid = s.PA + ab * s.At + Vector3.down * (sag * 4f * s.At * (1f - s.At));
                        float rd = Mathf.Clamp(Mathf.Pow(thin * thin * L * 0.2f, 1f / 3f), 0.0025f, 0.008f);
                        AddFree(s.Mid, Vector3.down * 0.2f, rd, true);
                        if (L > 0.12f) AddFree(Vector3.Lerp(s.Mid, s.PA, 0.25f), Vector3.down * 0.1f, rd * 0.6f, true);
                    }
                }
                else
                {
                    float u = (now - s.BreakT) / 0.34f;
                    if (u >= 1.6f) { strands[i].Live = false; continue; }
                    Half(s.PA, s.Mid, s.R, thin, u, n, sides);
                    Half(s.PB, s.Mid, s.R, thin, u, n, sides);
                }
                strands[i] = s;
            }
        }

        /// <summary>Kopan ipligin yarisi: ucu boncuklanarak kokune geri cekilir.</summary>
        void Half(Vector3 root, Vector3 tip0, float R, float thin, float u, int n, int sides)
        {
            float e = 1f - Mathf.Pow(1f - Mathf.Clamp01(u), 2.4f), gone = 1f - S(1f, 1.6f, u);
            Vector3 tip = Vector3.Lerp(tip0, root + Vector3.down * R * 1.2f, e);
            float L = (tip - root).magnitude, rb = R * 0.9f * S01(u * 2.5f) + 1e-5f;
            for (int k = 0; k <= n; k++)
            {
                float q = k / (float)n;
                float r = Mathf.Lerp(thin, thin * 0.3f, q) + (R * 1.5f - thin) * Mathf.Exp(-q * L / (R * 2.2f));
                float bd = (1f - q) * L / rb;
                if (bd < 2f) r = Mathf.Max(r * Mathf.Min(1f, bd), rb * Mathf.Sqrt(Mathf.Max(0f, 1f - (bd - 1f) * (bd - 1f))));
                sp[k] = Vector3.Lerp(root, tip, q) + Vector3.down * (L * 0.48f * q * (1f - q) * (1f - e));
                float ec = Mathf.Clamp01(q * L / (R * 1.05f)); sr[k] = Mathf.Max(k == n ? 0.0001f : r * gone * Mathf.Sqrt(ec * (2f - ec)), 0.0001f);
            }
            Tube(n + 1, sides, false);
        }

        // ================================================================ deri ustu akinti

        public const int RunNodes = 20;
        public class Run
        {
            public bool Live, DripEnd, Merged; public float T0, Delay, Tau, Seed, W, Len, DripAt, Lift, RestScale; public int N, Drips, MaxDrips;
            public Transform[] Bones; public Matrix4x4[] Bind; public PrimalWounds Wo; public bool WoSet;
            public readonly Vector3[] P = new Vector3[RunNodes], Nm = new Vector3[RunNodes]; public readonly BoneWeight[] Bw = new BoneWeight[RunNodes];
        }
        readonly List<Run> runs = new List<Run>();
        const int MaxRuns = 18;
        readonly Vector3[] wp = new Vector3[RunNodes], wn = new Vector3[RunNodes];

        /// <summary>Bos akinti yuvasi (uzakta ya da yer yoksa null: yalniz shader izi gorunur).</summary>
        public Run NewRun(Vector3 at)
        {
            if (!PrimalFx.IgnoreCamDistance) { var cam = Camera.main; if (cam != null && (cam.transform.position - at).sqrMagnitude > 35f * 35f) return null; }
            Run r = null;
            foreach (var o in runs) if (!o.Live) { r = o; break; }
            if (r == null) { if (runs.Count >= MaxRuns) return null; r = new Run(); runs.Add(r); }
            r.Live = true; r.Drips = 0; r.DripAt = 0f; r.Merged = false; r.Wo = null; r.WoSet = false;
            return r;
        }

        /// <summary>Akinti ilerlemesi 0..1: yuzey gerilimiyle durup kayar (hiz degisken, hep ileri). HLSL PrimalRunX ile AYNI.</summary>
        public static float RunX(float t, float delay, float tau, float seed)
        {
            float x = Mathf.Max(0f, t - delay) / tau;
            x += 0.12f * (Mathf.Sin(x * 7f + seed) - Mathf.Sin(seed));
            return 1f - Mathf.Exp(-1.15f * Mathf.Max(0f, x));
        }

        public static Matrix4x4 Skin(Transform[] bones, Matrix4x4[] bind, ref BoneWeight b)
        {
            Matrix4x4 m = Matrix4x4.zero;
            AddBone(bones, bind, ref m, b.boneIndex0, b.weight0); AddBone(bones, bind, ref m, b.boneIndex1, b.weight1);
            AddBone(bones, bind, ref m, b.boneIndex2, b.weight2); AddBone(bones, bind, ref m, b.boneIndex3, b.weight3);
            m.m33 = 1f;
            return m;
        }

        static void AddBone(Transform[] bones, Matrix4x4[] bind, ref Matrix4x4 m, int i, float w)
        {
            if (w <= 0.001f || bones[i] == null) return;
            Matrix4x4 k = bones[i].localToWorldMatrix * bind[i];
            m.m00 += k.m00 * w; m.m01 += k.m01 * w; m.m02 += k.m02 * w; m.m03 += k.m03 * w;
            m.m10 += k.m10 * w; m.m11 += k.m11 * w; m.m12 += k.m12 * w; m.m13 += k.m13 * w;
            m.m20 += k.m20 * w; m.m21 += k.m21 * w; m.m22 += k.m22 * w; m.m23 += k.m23 * w;
        }

        void TickRuns(float now)
        {
            foreach (var r in runs)
            {
                if (!r.Live) continue;
                float t = now - r.T0;
                if (r.Bones == null || r.Bones.Length == 0 || r.Bones[0] == null || r.N < 3) { r.Live = false; continue; }
                float f = RunX(t, r.Delay, r.Tau, r.Seed), life = r.Delay + r.Tau * 4f;
                float fade = 1f - S(life, life + 10f, t);                      // kalinlik yavasca iner, iz (shader) kalir
                if (fade <= 0f) { r.Live = false; continue; }
                for (int i = 0; i < r.N; i++)
                {
                    Matrix4x4 m = Skin(r.Bones, r.Bind, ref r.Bw[i]);
                    wn[i] = m.MultiplyVector(r.Nm[i]).normalized;
                    wp[i] = m.MultiplyPoint3x4(r.P[i]) + wn[i] * r.Lift;
                }
                int per, sides = Mathf.Max(6, SidesFor(wp[0], out per) - 2);
                // (c15) kanama hizi: hizli kanayan yarada genis islak tabaka; yan kollar (k>0) kisa, ana dereye katilir (HLSL PrimalRuns ile ayni)
                if (!r.WoSet) { r.WoSet = true; r.Wo = r.Bones[0].GetComponentInParent<PrimalWounds>(); }
                float bk = r.Wo != null ? Mathf.Clamp01(r.Wo.IsDead ? Mathf.Max(r.Wo.Bleed01, 0.5f) : r.Wo.Bleed01) : 0.5f;
                int kk = Mathf.Clamp(Mathf.RoundToInt((r.Delay - 0.4f - 0.6f * (r.Seed / 6.28f)) / 0.35f), 0, 2);
                float lenK = kk == 0 ? 1f : 0.35f;
                float fill = S01(t / r.Delay), head = f * r.Len * lenK, hw = r.W * 1.3f * (0.9f + 0.5f * bk);      // once yarada kabarir; hw: boncuk yaricapi
                int n = per >= 9 ? 44 : (per >= 7 ? 28 : 18);
                float span = head + hw * 1.85f;
                for (int k = 0; k <= n; k++)
                {
                    float q = k / (float)n; q = 1f - Mathf.Pow(1f - q, 1.9f);          // ornekler basa dogru siklasir
                    float s = -hw * 0.85f + q * span;
                    float fi = Mathf.Clamp01(s / r.Len) * (r.N - 1); int i0 = Mathf.Min((int)fi, r.N - 2); float ff = fi - i0;
                    Vector3 p = CR(wp[Mathf.Max(0, i0 - 1)], wp[i0], wp[i0 + 1], wp[Mathf.Min(r.N - 1, i0 + 2)], ff), nm = Vector3.Lerp(wn[i0], wn[i0 + 1], ff).normalized;
                    if (s < 0f) p += (wp[1] - wp[0]).normalized * s;
                    if (s > r.Len) p += (wp[r.N - 1] - wp[r.N - 2]).normalized * (s - r.Len);
                    // iz: hafif dalgali kalinlik, icinden yavas kabartilar gecer
                    float w = r.W * (Mathf.Lerp(0.95f, 0.38f, Mathf.Sqrt(Mathf.Clamp01(s / r.Len))) * (0.62f + 0.5f * Mathf.PerlinNoise(s / (r.W * 6.5f), r.Seed)) + 0.5f * Mathf.Exp(-Mathf.Max(0f, s) / (r.W * 5f)));      // yarada kabarik, asagi incelir (blood r15)
                    float surge = Mathf.Max(0f, Mathf.Sin(s / (r.W * 9f) - t * 1.5f + r.Seed)); w *= 1f + 0.22f * surge * surge * surge * fade;
                    w *= Mathf.Lerp(1.25f + 1.7f * bk, 0.85f + 0.35f * bk, Mathf.Sqrt(Mathf.Clamp01(s / r.Len))) * (0.8f + 0.4f * Mathf.PerlinNoise(s / (r.W * 14f), r.Seed * 1.7f));
                    float h = w * 0.2f * fade;           // (c15) yassi islak film: dar ve yuksek tup kil teli gibi gorunuyordu
                    // bas: onu yuvarlak, arkasi uzun konik damla
                    float dh = (head - s) / hw, bead = dh < 0f ? Mathf.Sqrt(Mathf.Max(0f, 1f - dh * dh)) : Mathf.Exp(-dh * dh * 0.17f);
                    float bf = fill * Mathf.Lerp(0.5f, 1f, fade) * (r.Merged ? 1f - S(0.7f, 0.95f, f) : 1f);
                    float bw = hw * bead * Mathf.Lerp(0.6f, 1f, bf), bh = hw * 0.62f * bead * bf * fade;
                    if (dh < 0f) { w = bw; h = bh; } else { w = Mathf.Max(w, bw); h = Mathf.Max(h, bh); }
                    float up = Mathf.Clamp01((s + hw * 0.85f) / (hw * 0.9f)); up = Mathf.Sqrt(up * (2f - up));
                    w *= up * Mathf.Lerp(0.3f, 1f, fill); h *= up * fill;
                    sp[k] = p; sn[k] = nm; sr[k] = Mathf.Max(w, 1e-5f); sh[k] = Mathf.Max(h, 1e-5f);
                }
                // (c15r2) deri ustu akinti tupu cizilmez (kagit serit / kesik koyu cizgi gibi gorunuyordu): gorunus shader akintisi (PrimalBloodRuns.hlsl)
                n = 0;
                // en alt noktadan damla
                if (r.DripEnd && kk == 0 && !r.Merged && f > 0.93f && r.Drips < r.MaxDrips && now >= r.DripAt)
                {
                    int e = r.N - 1;
                    AddDrip(wp[e] + Vector3.down * r.W * 0.3f, r.W * Random.Range(0.85f, 1.1f), r.Bones[r.Bw[e].boneIndex0], Random.Range(0.55f, 0.8f));
                    r.Drips++;
                    r.DripAt = now + 0.65f + r.Drips * Random.Range(0.16f, 0.3f);
                }
            }
        }

        // ================================================================ bicak kesigi

        const int CN = 18, CM = 7, PathN = 28;
        class Cut
        {
            public bool Live, HasPN; public Transform Follow; public Vector3 A, B, N, PNl; public float Prog, Stroke, Last, Knife, Seed, DripAt, LipAt, Len, Lift, REst;
            public int PN; public readonly Vector3[] PP = new Vector3[PathN], PNm = new Vector3[PathN]; public readonly float[] PS = new float[PathN];     // bicagin gectigi yol (yerel), normal, birikmis boy
            public readonly float[] W = new float[CN], L = new float[CN], K = new float[CN], T = new float[CN], U = new float[CN];
            // (blood r15b) sutun basina: govde yuzeyinde asagi egim (Ga: govde tarafina, Gt: cizgi boyunca), dudaktan damlayacak kan
            public readonly float[] Ga = new float[CN], Gt = new float[CN], Ow = new float[CN];
            public readonly Vector3[] Off = new Vector3[CN];
        }
        readonly List<Cut> cuts = new List<Cut>();

        public void CutFlow(Vector3 a, Vector3 b, Vector3 normal, float progress, float stroke, Transform follow) { CutFlow(a, b, normal, progress, stroke, follow, Vector3.zero); }

        /// <summary>pieceN: kesit duzleminin parcaya bakan normali (dunya). Kan yalniz kalan govde yuzeyinde akar; parca tarafina,
        /// acilan yariga ya da kopan parcanin eski yerine akmaz. Verilmezse (zero) yercekimi yonu govde tarafi sayilir.</summary>
        public void CutFlow(Vector3 a, Vector3 b, Vector3 normal, float progress, float stroke, Transform follow, Vector3 pieceN)
        {
            if (!Near(a)) return;
            Cut c = null;
            foreach (var o in cuts) if (o.Live && o.Follow == follow && Now - o.Last < 0.4f) { c = o; break; }
            if (c == null)
            {
                foreach (var o in cuts) if (!o.Live) { c = o; break; }
                if (c == null) { if (cuts.Count < 4) { c = new Cut(); cuts.Add(c); } else { c = cuts[0]; foreach (var o in cuts) if (o.Last < c.Last) c = o; } }
                c.Live = true; c.Follow = follow; c.Seed = Random.value * 50f; c.Knife = 0f; c.Stroke = 0f; c.DripAt = Now + 0.4f; c.LipAt = Now + 0.8f; c.PN = 0; c.Len = 0f; c.Lift = 0.001f; c.HasPN = false; c.REst = 0.12f;
                var fr = follow != null ? follow.GetComponentInParent<Renderer>() : null; if (fr == null && follow != null) fr = follow.root.GetComponentInChildren<SkinnedMeshRenderer>();
                if (fr != null) c.Lift += Mathf.Min(PrimalWounds.FurLen(fr) * 0.55f, 0.03f);          // kan kurkun icinde kaybolmasin
                for (int i = 0; i < CN; i++) { c.W[i] = c.L[i] = c.Ow[i] = 0f; }
            }
            if (pieceN.sqrMagnitude > 0.25f) { c.PNl = follow != null ? follow.InverseTransformDirection(pieceN.normalized) : pieceN.normalized; c.HasPN = true; }
            c.A = follow != null ? follow.InverseTransformPoint(a) : a; c.B = follow != null ? follow.InverseTransformPoint(b) : b;
            c.N = follow != null ? follow.InverseTransformDirection(normal) : normal;
            // yol: cizgi egri deride buyur; duz kirise cekilmesin diye bicagin gectigi noktalar saklanir
            float sc = follow != null ? Mathf.Max(1e-4f, follow.lossyScale.x) : 1f;
            if (c.PN == 0) { c.PP[0] = c.A; c.PNm[0] = c.N; c.PS[0] = 0f; c.PN = 1; }
            if (c.PN == 1) { c.PP[1] = c.B; c.PNm[1] = c.N; c.PS[1] = (c.B - c.A).magnitude; c.PN = 2; }
            else
            {
                int e = c.PN - 1; float prevSeg = (c.PP[e] - c.PP[e - 1]).magnitude * sc;
                if (prevSeg > 0.035f && (c.B - c.PP[e]).magnitude * sc > 0.002f && c.PN < PathN)
                {
                    if (e >= 2) { c.PP[e - 1] = (c.PP[e - 2] + c.PP[e - 1] * 2f + c.PP[e]) * 0.25f; c.PNm[e - 1] = c.PNm[e - 2] + c.PNm[e - 1] * 2f + c.PNm[e]; c.PNm[e - 1].Normalize(); c.PS[e - 1] = c.PS[e - 2] + (c.PP[e - 1] - c.PP[e - 2]).magnitude; }     // elin/rim'in titremesi yumusar
                    c.PN++; e++;
                }
                c.PP[e] = c.B; c.PNm[e] = c.N; c.PS[e] = c.PS[e - 1] + (c.PP[e] - c.PP[e - 1]).magnitude;
            }
            // halka yaricapi (dudak ne kadar geri cekilir): yolun bas-orta-son noktalarindan cevrel cember
            if (c.PN >= 3)
            {
                Vector3 p0 = c.PP[0], pm = c.PP[c.PN / 2], pe = c.PP[c.PN - 1];
                float ar = Vector3.Cross(pm - p0, pe - p0).magnitude * 0.5f;
                if (ar > 1e-9f) c.REst = Mathf.Clamp((pm - p0).magnitude * (pe - pm).magnitude * (pe - p0).magnitude / (4f * ar) * sc, 0.04f, 0.6f);
            }
            float nl = c.PS[c.PN - 1] * sc;
            if (c.Len > 1e-4f && nl > c.Len * 1.0005f)
            {
                float q = nl / c.Len;                                     // cizgi uzadi: birikmis kan yerinde kalir, yeni kisim bos baslar
                for (int i = 0; i < CN; i++)
                {
                    float f = i * q; int k = (int)f; float w = f - k;
                    c.T[i] = k >= CN - 1 ? 0f : Mathf.Lerp(c.W[k], c.W[k + 1], w); c.U[i] = k >= CN - 1 ? 0f : Mathf.Lerp(c.L[k], c.L[k + 1], w);
                }
                for (int i = 0; i < CN; i++) { c.W[i] = c.T[i]; c.L[i] = c.U[i]; }
            }
            c.Len = nl;
            for (int i = 0; i < CN; i++) c.K[i] = 0.4f + 1.25f * Mathf.PerlinNoise(c.Seed, i / (float)(CN - 1) * nl * 16f);      // parmak parmak iner (yere bagli)
            c.Prog = progress; c.Stroke = Mathf.Lerp(c.Stroke, stroke, 0.5f); c.Last = Now;
        }

        /// <summary>Kesik yolunda x (0..1): dunya noktasi ve normali.</summary>
        static void CutAt(Cut c, float x, out Vector3 p, out Vector3 n)
        {
            float s = Mathf.Clamp01(x) * c.PS[c.PN - 1]; int k = 0; while (k < c.PN - 2 && c.PS[k + 1] < s) k++;
            float f = Mathf.Clamp01((s - c.PS[k]) / Mathf.Max(1e-6f, c.PS[k + 1] - c.PS[k]));
            p = CR(c.PP[Mathf.Max(0, k - 1)], c.PP[k], c.PP[k + 1], c.PP[Mathf.Min(c.PN - 1, k + 2)], f); n = Vector3.Lerp(c.PNm[k], c.PNm[k + 1], f);
            if (c.Follow != null) { p = c.Follow.TransformPoint(p); n = c.Follow.TransformDirection(n); }
            n.Normalize(); p += n * c.Lift;
        }

        /// <summary>Kesik yolunda x: nokta, normal, cizgi yonu (x artan) ve govde yuzeyinde kesikten uzaklasan yon (parcanin tersi).</summary>
        static void CutFrame(Cut c, float x, Vector3 Pw, out Vector3 p, out Vector3 n, out Vector3 t, out Vector3 bd)
        {
            CutAt(c, x, out p, out n);
            Vector3 pa, pb, nn; float e = 0.03f;
            CutAt(c, Mathf.Min(1f, x + e), out pb, out nn); CutAt(c, Mathf.Max(0f, x - e), out pa, out nn);
            t = pb - pa; t -= n * Vector3.Dot(t, n); t = t.sqrMagnitude > 1e-10f ? t.normalized : Vector3.Cross(n, Pw).normalized;
            bd = -Pw - n * Vector3.Dot(-Pw, n); bd -= t * Vector3.Dot(bd, t);
            bd = bd.sqrMagnitude > 1e-6f ? bd.normalized : Vector3.Cross(t, n);
            if (Vector3.Dot(bd, Pw) > 0f) bd = -bd;
        }

        /// <summary>Parcaya bakan kesit normali (dunya).</summary>
        static Vector3 PieceDir(Cut c, Vector3 N, Vector3 ax)
        {
            if (c.HasPN) return (c.Follow != null ? c.Follow.TransformDirection(c.PNl) : c.PNl).normalized;
            Vector3 g = Vector3.down - N * Vector3.Dot(Vector3.down, N); g -= ax * Vector3.Dot(g, ax);
            return g.sqrMagnitude > 1e-4f ? -g.normalized : Vector3.Cross(N, ax).normalized;
        }

        /// <summary>Sac (sheet) ornegi: govde yuzeyinde dudaktan y kadar asagi. Yercekiminin cizgi boyunca bileseni akintiyi yana
        /// kaydirir; kayma halka yolunun kendisi uzerinden yapilir (egri uzuv yuzeyinden havaya cikmaz).</summary>
        void SheetPoint(Cut c, float x, float y, float drift, Vector3 Pw, float edgeK, out Vector3 p, out Vector3 n)
        {
            float x2 = Mathf.Clamp01(x + drift * y / Mathf.Max(c.Len, 0.05f));
            Vector3 t, bd; CutFrame(c, x2, Pw, out p, out n, out t, out bd);
            p += LipOff(c, x2, Pw, n, edgeK) + bd * y;
        }

        /// <summary>Acilan yarikta govde derisinin kenari geri (parcadan uzaga) ve hafif disa cekilir (PrimalButcher.CutPreview.Apply ile ayni olcek).</summary>
        static Vector3 LipOff(Cut c, float x, Vector3 Pw, Vector3 n, float edgeK)
        {
            float o = S01(c.Prog * (1.14f - x) / 0.14f);
            return (n * 0.9f - Pw * 0.9f) * (edgeK * o);
        }

        void TickCuts(float now, float dt)
        {
            foreach (var c in cuts)
            {
                if (!c.Live) continue;
                float idle = now - c.Last;
                if (idle > 26f) { c.Live = false; continue; }
                Vector3 A = c.Follow != null ? c.Follow.TransformPoint(c.A) : c.A, B = c.Follow != null ? c.Follow.TransformPoint(c.B) : c.B;
                Vector3 N = (c.Follow != null ? c.Follow.TransformDirection(c.N) : c.N).normalized;
                Vector3 ab = B - A; float len = c.Len; if (len < 1e-3f || c.PN < 2) continue;
                Vector3 ax = ab.sqrMagnitude > 1e-10f ? ab.normalized : Vector3.Cross(N, Vector3.up).normalized;
                Vector3 Pw = PieceDir(c, N, ax);
                bool on = idle < 0.12f;
                c.Knife += (on ? c.Stroke : 0f) * dt * 3.2f;
                float knife = Mathf.PingPong(c.Knife + 100f, 1f), sp1 = on ? Mathf.Abs(c.Stroke) : 0f;
                float drain = on ? 0f : S(0.2f, 1.5f, idle), fade = 1f - S(9f, 24f, idle);        // birakilan kan yavasca iner (birden kaybolmaz)
                float unit = Mathf.Clamp(len * 0.05f, 0.007f, 0.022f), maxL = Mathf.Clamp(len * 0.55f, 0.05f, 0.34f);   // kabarik yaricapi, en uzun parmak
                float pr = c.Prog, edgeK = Mathf.Min(0.07f * c.REst, 0.03f) * (on ? 1f : 0.6f) * S01(pr / 0.1f) * (1f - S(0.93f, 1f, pr));
                // sutun cercevesi: kan yalniz kalan govde derisinde (parcanin tersi yonde) asagi akar
                for (int i = 0; i < CN; i++)
                {
                    float x = i / (float)(CN - 1);
                    Vector3 cp, cn, t, bd; CutFrame(c, x, Pw, out cp, out cn, out t, out bd);
                    Vector3 gs = Vector3.down - cn * Vector3.Dot(Vector3.down, cn);
                    c.Ga[i] = Vector3.Dot(gs, bd); c.Gt[i] = Vector3.Dot(gs, t);
                    c.Off[i] = LipOff(c, x, Pw, cn, edgeK);
                    sp[i] = cp; sn[i] = cn;          // gecici
                }
                for (int i = 0; i < CN; i++)
                {
                    float dk = (i / (float)(CN - 1) - knife) / 0.2f;
                    if (on) c.W[i] += (0.32f + 2.4f * sp1 * Mathf.Exp(-dk * dk)) * (0.55f + 0.45f * c.Prog) * dt * 2.1f;     // kan bicagin gectigi yerde kabarir
                    c.W[i] -= c.W[i] * drain * dt * 0.35f;
                }
                // dudak boyunca: kan cizginin alcak tarafina kayar (yercekiminin cizgi boyunca bileseni), orada toplanir
                float adv = Mathf.Min(0.4f, dt * 5f);
                for (int i = 0; i < CN; i++) c.U[i] = 0f;
                for (int i = 0; i < CN; i++)
                {
                    int j = c.Gt[i] > 0f ? i + 1 : i - 1; if (j < 0 || j >= CN) continue;
                    float mvv = c.W[i] * Mathf.Clamp01(Mathf.Abs(c.Gt[i]) * 1.3f) * adv;
                    c.U[i] -= mvv; c.U[j] += mvv;
                }
                for (int i = 0; i < CN; i++) c.W[i] = Mathf.Max(0f, c.W[i] + c.U[i]);
                // agdali yayilma (komsu sutunlar esitlenir), sonra tasan kisim: govde asagi bakiyorsa parmak olur, bakmiyorsa dudaktan damlar
                float df = Mathf.Min(0.45f, dt * 9f), df2 = Mathf.Min(0.3f, dt * 0.9f);
                for (int i = 0; i < CN; i++) c.T[i] = Mathf.Lerp(c.W[i], (c.W[Mathf.Max(0, i - 1)] + c.W[Mathf.Min(CN - 1, i + 1)]) * 0.5f, df);
                for (int i = 0; i < CN; i++)
                {
                    c.W[i] = Mathf.Min(c.T[i], 1.35f);
                    float over = Mathf.Max(0f, c.W[i] - 0.45f), fa = S(0.06f, 0.4f, c.Ga[i]);
                    c.L[i] += over * c.K[i] * 0.34f * fa * Mathf.Clamp01(1.15f - c.L[i] / maxL) * dt;
                    c.Ow[i] += over * (1f - fa * 0.85f) * dt * 0.55f;
                    c.W[i] -= over * dt * 0.55f;
                }
                for (int i = 0; i < CN; i++) c.T[i] = Mathf.Lerp(c.L[i], (c.L[Mathf.Max(0, i - 1)] + c.L[Mathf.Min(CN - 1, i + 1)]) * 0.5f, df2 * S(0.06f, 0.4f, c.Ga[i]));
                for (int i = 0; i < CN; i++) c.L[i] = c.T[i];
                int per, sides = SidesFor(A, out per);
                // (c15) kan cizginin alcak tarafinda toplanir: ust kisim ince/bos, alt kisim dolgun; genislik duzensiz (boyanmis yaka degil)
                float ylo = float.MaxValue, yhi = float.MinValue;
                for (int i = 0; i < CN; i++) { ylo = Mathf.Min(ylo, sp[i].y); yhi = Mathf.Max(yhi, sp[i].y); }
                for (int i = 0; i < CN; i++)
                {
                    float x = i / (float)(CN - 1), e = Mathf.Sqrt(Mathf.Clamp01(8.8f * x * (1f - x)));
                    float low = yhi - ylo > 0.01f ? (yhi - sp[i].y) / (yhi - ylo) : 0.6f;
                    float lk = Mathf.Lerp(0.18f, 1f, Mathf.Pow(low, 1.3f)) * (0.45f + 0.95f * Mathf.PerlinNoise(c.Seed * 1.3f, x * 5.3f));
                    float w = S(0f, 0.8f, c.W[i]) * Mathf.Max(e, 0.35f) * lk;
                    Vector3 cp = sp[i], cn = sn[i];
                    sp[i] = cp + c.Off[i] + cn * unit * 0.1f; sn[i] = cn;
                    sr[i] = Mathf.Max(1e-5f, unit * (0.12f + 0.8f * w) * Mathf.Max(e, 0.35f) * Mathf.Lerp(0.6f, 1f, fade)); sh[i] = unit * 0.7f * w * fade + 1e-5f;
                }
                tubeAge = AgeOf(idle, 90f);
                Tube(CN, sides, true);
                tubeAge = 0;
                Sheet(c, Pw, edgeK, N, unit, fade);
                if (now >= c.DripAt && fade > 0.15f)        // en uzun parmagin ucundan damla (birakinca seyrelerek surer)
                {
                    int bi = -1; float bl = maxL * 0.45f;
                    for (int i = 1; i < CN - 1; i++) if (c.L[i] >= c.L[i - 1] && c.L[i] >= c.L[i + 1] && c.L[i] * (0.8f + 0.4f * Random.value) > bl) { bl = c.L[i]; bi = i; }
                    if (bi >= 0)
                    {
                        float x = bi / (float)(CN - 1); Vector3 dp, dn;
                        SheetPoint(c, x, c.L[bi], Drift(c, bi), Pw, edgeK, out dp, out dn);
                        AddDrip(dp + dn * unit * 0.35f, Mathf.Min(unit * Random.Range(0.55f, 0.75f), 0.0042f), c.Follow, Random.Range(0.5f, 0.85f));     // gercek damla ~4 mm'den iri olmaz
                    }
                    c.DripAt = now + (on ? 0.4f : 0.7f + idle * 0.45f) * Random.Range(0.8f, 1.3f);
                }
                if (now >= c.LipAt && fade > 0.1f)          // dudak yariga / asagi donuyor: kan orada toplanip dudaktan kopar, dogrudan yere duser
                {
                    int bi = -1; float bo = 0.22f;
                    for (int i = 0; i < CN; i++) if (c.Ow[i] > bo) { bo = c.Ow[i]; bi = i; }
                    if (bi >= 0)
                    {
                        Vector3 cp, cn; CutAt(c, bi / (float)(CN - 1), out cp, out cn);
                        Vector3 gs = Vector3.down - cn * Vector3.Dot(Vector3.down, cn);
                        AddDrip(cp + c.Off[bi] + gs * unit * 0.6f + cn * unit * 0.2f, Mathf.Min(unit * Random.Range(0.6f, 0.8f), 0.0045f), c.Follow, Random.Range(0.45f, 0.8f));
                        c.Ow[bi] -= 0.22f;
                        for (int i = Mathf.Max(0, bi - 2); i <= Mathf.Min(CN - 1, bi + 2); i++) if (i != bi) { float m = c.Ow[i] * 0.5f; c.Ow[i] -= m; c.Ow[bi] += m * 0.5f; }
                    }
                    c.LipAt = now + (on ? 0.35f : 0.6f + idle * 0.4f) * Random.Range(0.75f, 1.35f);
                }
            }
        }

        /// <summary>Parmagin cizgi boyunca kaymasi (yercekiminin yan bileseni / asagi bileseni).</summary>
        static float Drift(Cut c, int i) { return Mathf.Clamp(c.Gt[i] / (Mathf.Max(c.Ga[i], 0f) + 0.3f), -2f, 2f) * 0.45f; }

        /// <summary>Kesikten inen kan perdesi: ust kenar govde dudaginda, alt kenar kalin yuvarlak dudak; yalniz kalan govde
        /// derisinin uzerinde (parcanin uzerine / yariga uzanmaz), egri uzvun yuzeyini izler.</summary>
        void Sheet(Cut c, Vector3 Pw, float edgeK, Vector3 N, float unit, float fade)
        {
            const int U = (CN - 1) * 3 + 1;
            if (nv + U * CM > MaxV) return;
            int st = nv;
            for (int i = 0; i < U; i++)
            {
                float x = i / (float)(U - 1), fi = x * (CN - 1); int k = Mathf.Min((int)fi, CN - 2); float kk = S01(fi - k);
                float L = Mathf.Lerp(c.L[k], c.L[k + 1], kk) * S(0f, 0.12f, x) * S(0f, 0.12f, 1f - x), kf = S01(L / (unit * 2.5f)), Lw = Mathf.Max(L, 1e-4f);
                float drift = Mathf.Lerp(Drift(c, k), Drift(c, k + 1), kk);
                for (int m = 0; m < CM; m++)
                {
                    float v = m / (float)(CM - 1), y = (1f - (1f - v) * (1f - v)) * Lw, e = (Lw - y) / (unit * 0.9f);       // alt dudakta sik ornek
                    float lip = e < 1f ? Mathf.Sqrt(Mathf.Max(0f, e * (2f - e))) : 1f, bul = Mathf.Exp(-(e - 1f) * (e - 1f) * 0.5f);
                    float h = unit * (0.22f + 0.5f * bul) * lip * kf * fade;
                    Vector3 cp, cn; SheetPoint(c, x, y, drift, Pw, edgeK, out cp, out cn);
                    vp[nv] = cp + cn * (h + 0.0015f * kf);
                    vc[nv] = new Color32(ThinOf(h * 1.8f), AgeOf(Now - c.Last, 90f), 0, 255);
                    nv++;
                }
            }
            for (int i = 0; i < U; i++)
                for (int m = 0; m < CM; m++)
                {
                    int q = st + i * CM + m;
                    Vector3 du = vp[st + Mathf.Min(U - 1, i + 1) * CM + m] - vp[st + Mathf.Max(0, i - 1) * CM + m];
                    Vector3 dv = vp[st + i * CM + Mathf.Min(CM - 1, m + 1)] - vp[st + i * CM + Mathf.Max(0, m - 1)];
                    Vector3 n = Vector3.Cross(du, dv); if (Vector3.Dot(n, N) < 0f) n = -n;
                    float nl = n.magnitude;
                    vn[q] = nl > 1e-9f ? n / nl : N;
                    if (i + 1 < U && m + 1 < CM) { ti[ni++] = q; ti[ni++] = q + 1; ti[ni++] = q + CM; ti[ni++] = q + CM; ti[ni++] = q + 1; ti[ni++] = q + CM + 1; }
                }
        }

        public void CutRelease(Vector3 center, Vector3 normal, float radius, Transform piece, Transform body)
        {
            if (!Near(center)) return;
            radius = Mathf.Max(0.02f, radius); normal = normal.sqrMagnitude > 1e-6f ? normal.normalized : Vector3.up;
            Vector3 u = Vector3.Cross(normal, Vector3.up); if (u.sqrMagnitude < 1e-4f) u = Vector3.right; u.Normalize(); Vector3 v = Vector3.Cross(normal, u);
            int n = 0;   // cut15c hook: kopmada kan ipligi yok (kauçuk kanca / dik diken gibi gorunuyordu); sakin akis AddLeak + damla
            for (int i = 0; i < n; i++)
            {
                float a = (i + Random.value * 0.7f) * Mathf.PI * 2f / n, r = radius * Random.Range(0.35f, 0.9f);
                Vector3 o = center + (u * Mathf.Cos(a) + v * Mathf.Sin(a)) * r;
                Vector3 o2 = o + (u * Random.Range(-1f, 1f) + v * Random.Range(-1f, 1f)) * radius * 0.12f;
                AddStrand(o, body, o2, piece, Mathf.Clamp(radius * Random.Range(0.02f, 0.04f), 0.002f, 0.006f), Random.Range(0.07f, 0.16f) + radius * 0.25f, Random.Range(0.3f, 0.7f));
            }
            // (c15) kalan govdenin kesit yuzu: kan yuzun alt kisminda birikir, alt dudaktan damlar / ince akar, boyundan dereler iner
            Vector3 gp = Vector3.down - normal * Vector3.Dot(Vector3.down, normal); float gm = gp.magnitude;
            bool lip = gm > 0.35f; Vector3 gd = lip ? gp / gm : Vector3.zero;
            Vector3 lipP = center + gd * radius * 0.97f + normal * 0.006f;
            foreach (var c in cuts) if (c.Live && body != null && c.Follow != null && c.Follow.root == body.root) c.Live = false;     // (c15r2) kopunca kesik bandi (kurk kenarinda koyu yaka cizgisi) biter; kan kesit yuzunde
            var bb = PrimalBleeder.Touch(body);
            if (bb != null) bb.AddLeak(lip ? lipP : center + gp * radius * 0.7f, normal, radius, lip);
            AddStump(center, normal, radius, body);
            for (int i = 0; i < 2; i++)
            {
                Vector3 low = lip ? lipP + u * Random.Range(-0.25f, 0.25f) * radius : center + gp * radius * 0.8f + u * Random.Range(-0.5f, 0.5f) * radius;
                AddDrip(low, Mathf.Clamp(radius * 0.05f, 0.004f, 0.009f), body, 0.6f + i * 0.5f);
            }
            AddDrip(center + gp * radius * 0.8f - normal * 0.006f, Mathf.Clamp(radius * 0.05f, 0.004f, 0.009f), piece, 0.8f);
        }

        // ================================================================ hazir olaylar

        struct Pend { public Vector3 P, D; public float Sev, Size; public Transform F; public bool Sure, Small; }
        readonly List<Pend> pend = new List<Pend>(8);

        /// <summary>Vurus kani. Eski kod ayni vurus icin 2-4 kez cagiriyor: ayni karede yakin olanlar tek olaya toplanir.
        /// sure: siddeti bilen kaynak (PrimalWounds); digerlerinin tahminini ezer.</summary>
        public void Hit(Vector3 p, Vector3 dir, float sev, float size, Transform follow, bool sure, bool small = false)
        {
            if (!Near(p)) return;
            for (int i = 0; i < pend.Count; i++)
            {
                var o = pend[i]; if ((o.P - p).sqrMagnitude > 1.5f * 1.5f) continue;
                if (o.Sure && !sure) return;
                if (sure && !o.Sure) { o.P = p; o.D = dir; o.Sev = sev; o.Size = size; o.Sure = true; o.Small = small; }
                else { if (sev > o.Sev) o.D = dir; o.Sev = Mathf.Max(o.Sev, sev); o.Size = Mathf.Max(o.Size, size); o.Small &= small; }
                if (follow != null) o.F = follow;
                pend[i] = o; return;
            }
            if (pend.Count < 8) pend.Add(new Pend { P = p, D = dir, Sev = sev, Size = size, F = follow, Sure = sure, Small = small });
        }

        /// <summary>Ana akinti + etrafinda birkac kisa parmak (yirtilan sivi tabakasi).</summary>
        void Fire(Pend h)
        {
            float sev = Mathf.Clamp01(h.Sev), size = Mathf.Clamp(h.Size, 0.6f, 2.2f);
            // vurusun ilk fiskirmasi yere gercekte bu kadar kan birakir (sonrasini PrimalBleeder kanama hizindan surdurur)
            float gush = (h.Small ? 0.008f : 0.06f) * sev * size * size * size * 1e-3f;
            Vector3 p = h.P, dir = h.D.sqrMagnitude > 1e-6f ? h.D.normalized : Vector3.up;
            Vector3 s = Vector3.Cross(dir, Vector3.up); if (s.sqrMagnitude < 1e-4f) s = Vector3.right; s.Normalize(); Vector3 u = Vector3.Cross(s, dir);
            float r = Mathf.Lerp(0.011f, 0.026f, sev) * size, v = Mathf.Lerp(2.2f, 4.2f, sev) * Mathf.Sqrt(size);
            if (h.Small) { r = 0.007f * size; v *= 0.8f; }
            else if (sev > 0.6f) NewJetAt(p, (dir + Vector3.up * 0.28f).normalized, r, v, 0.44f * (sev > 0.85f ? 5 : 4), sev > 0.85f ? 5 : 4, h.F, 0.05f, 0.34f, 0f, 0, 0, 0f, 0f, gush * 0.8f);
            else NewJetAt(p, (dir + Vector3.up * 0.25f).normalized, r, v, Mathf.Lerp(0.14f, 0.34f, sev), 1, h.F, 0.07f, 0.26f, 0f, 0, 0, 0f, 0f, gush * 0.8f);
            int n = h.Small ? 2 : 3 + (int)(sev * 4f); float a0 = Random.value * 6.28f;
            for (int i = 0; i < n; i++)
            {
                float a = a0 + (i + Random.value * 0.6f) * Mathf.PI * 2f / n, k = Random.Range(0.3f, 0.75f);
                Vector3 d = dir + (s * Mathf.Cos(a) + u * Mathf.Sin(a)) * k + Vector3.up * 0.12f;
                NewJetAt(p, d, r * Random.Range(0.38f, 0.62f), v * Random.Range(0.6f, 1.05f), Random.Range(0.025f, 0.06f), 1, null, 0.12f, Random.Range(0.06f, 0.11f), Random.value * 0.03f, 0, 0, 0f, 0f, gush * 0.2f / n);
            }
        }

        // ================================================================ dongu

        float prevNow = -1f;
        readonly System.Diagnostics.Stopwatch sw = new System.Diagnostics.Stopwatch();

        void LateUpdate() { if (float.IsNaN(DebugClock)) Tick(); }

        public void Tick()
        {
            PushClock();
            sw.Reset(); sw.Start();
            float now = Now, dt = prevNow < 0f ? 0f : Mathf.Clamp(now - prevNow, 0f, 0.1f); prevNow = now;
            var cam = Camera.main; hasCam = cam != null; if (hasCam) camPos = cam.transform.position;
            nv = 0; ni = 0;
            for (int i = 0; i < pend.Count; i++) Fire(pend[i]);
            pend.Clear();
            TickCuts(now, dt);
            TickRuns(now);
            TickStumps(now);
            for (int i = 0; i < jets.Count; i++) if (jets[i].Live) TickJet(jets[i], now);
            TickDrops(now);
            TickStrands(now);
            TickPools(now, dt);
            if (nv > 0)
            {
                mesh.Clear(true);
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(vp, 0, nv); mesh.SetNormals(vn, 0, nv); mesh.SetColors(vc, 0, nv);
                mesh.SetTriangles(ti, 0, ni, 0, false);
                mesh.bounds = new Bounds(hasCam ? camPos : vp[0], Vector3.one * 400f);
                mr.enabled = true;
            }
            else if (mr.enabled) mr.enabled = false;
            sw.Stop(); LastMs = (float)sw.Elapsed.TotalMilliseconds; LastVerts = nv;
        }

        public void ClearAll()
        {
            foreach (var j in jets) j.Live = false;
            for (int i = 0; i < MaxDrops; i++) drops[i].Mode = 0;
            for (int i = 0; i < MaxStrands; i++) strands[i].Live = false;
            foreach (var r in runs) r.Live = false;
            foreach (var c in cuts) c.Live = false;
            for (int i = 0; i < stumps.Length; i++) if (stumps[i] != null) stumps[i].Live = false;
            foreach (var p in pools) { p.Live = false; if (p.Go != null) p.Go.SetActive(false); }
            pend.Clear(); prevNow = -1f;
        }
    }
}
