using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>Yer golu (round 15): hacimle beslenen ince film benzetimi.
    /// Her gol, araziye giydirilmis 64x64 hucreli bir yukseklik alanidir (h: sivi kalinligi). Akis yaglama yaklasimi:
    /// q = -(g (h - hPin)^3 / 3 nu) grad(zemin + h). Yani kalin yer hizli, ince yer yavas yayilir (viskoz yercekimi akintisi);
    /// film hPin kalinligina inince durur (yuzey gerilimi / zemin puruzu tutar). Egimde asagi akar, uzar, cukuru bulur;
    /// komsu damlalar ayni alanda kaynasir. Her hucre kanin yasini tasir: pihtilastikca viskozite artar (akis yavaslar, durur),
    /// renk koyulasir, parlaklik kenardan baslayarak soner. Sivi alanin kenarina yaklasinca alan 2 kat buyur (hucre 2 kat iri).
    /// Damla lekeleri (blob): alt-hucre boyutundaki tek damla izleri; ayni shader'da yukseklik alaniyla yumusak birlesir.
    /// Cizim: Primal/Blood _Mode 1 (_PoolTex: r = h mm, g = yas dk).</summary>
    public partial class PrimalLiquid
    {
        const int GN = 64, GM = 32, MaxPools = 32, MaxBlob = 32, MaxRip = 4;
        const float Dx0 = 0.025f, DxMax = 0.2f;
        /// <summary>Durma kalinligi, gorunurluk esigi (m), etkin viskozite (m2/s; puruzlu zemin, kanin ~6 kati), benzetim adimi.</summary>
        const float HPin = 0.00105f, HVis = 0.00012f, Nu0 = 2.4e-5f, SimDt = 1f / 30f;
        /// <summary>Pihtilasma: bu yasta (sn) viskozite 2 kat; ~2.5 katinda akis neredeyse durur.</summary>
        const float ClotT = 150f;
        /// <summary>Zemin bulunmayan / su alti hucre: yuksek duvar.</summary>
        const float Wall = 1000f, WallT = 100f;
        /// <summary>Gol yasi (sn): solmaya baslar / tamamen gider.</summary>
        public const float PoolFadeStart = 1100f, PoolFadeEnd = 1500f;

        class Pool
        {
            public bool Live, Awake, TexDirty, Coarse; public GameObject Go; public Mesh M; public MeshRenderer R; public Texture2D Tex;
            public Vector3 O; public float Dx, T0, LastFeed, LastSim, Acc, Calm, TexT, Vol, NearT; public int X0, X1, Z0, Z1, NB, RI;
            public readonly float[] H = new float[GN * GN], Q = new float[GN * GN], B = new float[GN * GN], P = new float[GN * GN], Mb = new float[GN * GN];     // P: yerel durma kalinligi (zemin islanabilirligi)
            public readonly ushort[] Px = new ushort[GN * GN * 2];
            public readonly Vector4[] Blob = new Vector4[MaxBlob], BlobD = new Vector4[MaxBlob], Rip = new Vector4[MaxRip];
            public float S { get { return Dx * GN; } }
            public int Slot = -1; public float PressT = -1f;
        }
        readonly List<Pool> pools = new List<Pool>();
        MaterialPropertyBlock pmpb;
        static readonly int PoolTexId = Shader.PropertyToID("_PoolTex"), PoolRectId = Shader.PropertyToID("_PoolRect"), PoolInfoId = Shader.PropertyToID("_PoolInfo");
        static readonly int BlobId = Shader.PropertyToID("_Blob"), BlobDId = Shader.PropertyToID("_BlobD"), RipId = Shader.PropertyToID("_Rip");
        static readonly float[] FX = new float[GN * GN], FZ = new float[GN * GN], SC = new float[GN * GN], AG = new float[GN * GN];
        static readonly Vector3[] mv = new Vector3[(GM + 1) * (GM + 1)], mn = new Vector3[(GM + 1) * (GM + 1)];
        static readonly float[] yv = new float[(GM + 1) * (GM + 1)], ys = new float[(GM + 1) * (GM + 1)], yt = new float[(GM + 1) * (GM + 1)];
        static int[] mt;

        /// <summary>Toplam gol hacmi (litre) ve canli gol sayisi: olcum icin.</summary>
        public static float PoolLitres; public static int PoolCount, PoolSims;
        /// <summary>Test sayaclari (c15): iz lekesi, gol carpmasi, olusamayan damla.</summary>
        public static int TrailStains, TrailSplats, DropFails;

        // ================================================================ disari acik

        /// <summary>Yere dogrudan kan birakir (litre): zemin noktasi p. Sizinti, bedenin altindan cikan kan.</summary>
        public void Feed(Vector3 p, float litres)
        {
            if (litres <= 0f) return;
            var o = PoolAt(p, true); if (o == null) return;
            Deposit(o, p, litres * 1e-3f);
        }

        /// <summary>p noktasindaki sivi kalinligi (mm): test.</summary>
        public float DepthAt(Vector3 p)
        {
            var o = PoolAt(p, false); if (o == null) return 0f;
            int i = Cell(o, p); return i < 0 ? 0f : o.H[i] * 1000f;
        }

        /// <summary>Test: tum gollerin toplam hacmi (L), toplam islak alan (m2), en buyuk gol boyutu (m).</summary>
        public string PoolStats()
        {
            float v = 0f, a = 0f, big = 0f; int n = 0;
            foreach (var o in pools)
            {
                if (!o.Live) continue; n++;
                float ca = o.Dx * o.Dx, pa = 0f;
                for (int i = 0; i < GN * GN; i++) { v += o.H[i] * ca; if (o.H[i] > HVis * 2f) pa += ca; }
                a += pa; big = Mathf.Max(big, Mathf.Sqrt(pa));
            }
            string dbg = "";
            foreach (var o in pools)
            {
                if (!o.Live) continue; int walls = 0; for (int i = 0; i < GN * GN; i++) if (o.B[i] > WallT) walls++;
                dbg += " [dx " + o.Dx.ToString("F3") + " bb " + o.X0 + "-" + o.X1 + "," + o.Z0 + "-" + o.Z1 + " walls " + walls + (o.Awake ? " awake" : " asleep") + "]";
            }
            return "pools " + n + " vol " + (v * 1000f).ToString("F2") + " L area " + a.ToString("F2") + " m2 (largest ~" + big.ToString("F2") + " m side)" + dbg;
        }

        // ================================================================ damla carpmasi

        /// <summary>Yere dusen kan. vol: m3. hs 0..1: rastgele (kucukse tac sicrar); > 1.5: tac damlasi, yeni tac acmaz.</summary>
        void AddSplat(Vector3 p, Vector3 n, float vol, Vector3 vel, float hs)
        {
            var o = PoolAt(p, true); if (o == null) return;
            float now = Now; int i = Cell(o, p);
            bool wet = i >= 0 && o.H[i] > HVis * 3f;
            Vector3 l = p - o.O;
            if (wet)
            {
                float am = Mathf.Clamp(Mathf.Pow(vol, 1f / 3f) * 30f, 0.15f, 1.2f);
                o.Rip[o.RI] = new Vector4(l.x, l.z, now, am); o.RI = (o.RI + 1) % MaxRip;
            }
            else Stain(o, l, vol, vel, hs);
            float R = Mathf.Pow(vol / 4.19f, 1f / 3f), cv = 0f;
            if (hs < 0.42f && R > 0.006f && vel.sqrMagnitude > 4f)          // kucuk tac: 1-3 minik damla sicrar (hacmi bu damladan duser)
            {
                int cn = 1 + (int)(hs * 6f);
                Vector3 fl = new Vector3(vel.x, 0f, vel.z) * 0.18f;
                for (int k = 0; k < cn; k++)
                {
                    float a = (hs * 17f + k / (float)cn) * Mathf.PI * 2f, cr = R * (0.26f + 0.12f * H(k + hs)), c3 = 4.19f * cr * cr * cr;
                    if (AddFree(p + n * 0.01f, fl + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (0.3f + 0.4f * H(hs + k)) + Vector3.up * (0.5f + 0.6f * H(hs * 3f + k)), cr, true, c3 * 1000f, false)) cv += c3;
                }
            }
            Deposit(o, p, Mathf.Max(0f, vol - cv));
        }

        /// <summary>Kuru zemine dusen damlanin lekesi: ayni yerdeki leke buyur (alan hacimle), yoksa yeni leke (hiz yonunde uzun).</summary>
        void Stain(Pool o, Vector3 l, float vol, Vector3 vel, float hs)
        {
            const float film = 0.00045f;
            float now = Now, add = vol / (Mathf.PI * film);
            for (int k = 0; k < o.NB; k++)
            {
                var b = o.Blob[k]; float dx = l.x - b.x, dz = l.z - b.y;
                if (dx * dx + dz * dz < b.z * b.z * 0.8f)
                {
                    b.z = Mathf.Min(Mathf.Sqrt(b.z * b.z + add), 0.06f); o.Blob[k] = b;
                    o.Rip[o.RI] = new Vector4(l.x, l.z, now, 0.5f); o.RI = (o.RI + 1) % MaxRip;
                    return;
                }
            }
            int s;
            if (o.NB < MaxBlob) s = o.NB++;
            else
            {
                // yer yok: once golun altinda kalmis lekeyi, yoksa en eskisini (en solugunu) birak
                s = 0; float best = float.MaxValue;
                for (int k = 0; k < MaxBlob; k++)
                {
                    var b = o.Blob[k]; int c = Cell(o, o.O + new Vector3(b.x, 0f, b.y));
                    float sc = o.BlobD[k].w - (c >= 0 && o.H[c] > HVis * 4f ? 1e5f : 0f);
                    if (sc < best) { best = sc; s = k; }
                }
            }
            Vector2 h = new Vector2(vel.x, vel.z); float hv = h.magnitude; Vector2 d = hv > 0.05f ? h / hv : new Vector2(Mathf.Cos(hs * 40f), Mathf.Sin(hs * 40f));
            float el = 1f + Mathf.Min(1.6f, hv * 0.45f);
            o.Blob[s] = new Vector4(l.x, l.z, Mathf.Min(Mathf.Sqrt(add), 0.05f), hs * 37f);
            o.BlobD[s] = new Vector4(d.x, d.y, el, now);
        }

        /// <summary>Kosan hayvanin gol disina dusen damlasi: kalici iz lekesi (iz takibi icin, PrimalTracks).</summary>
        /// <summary>(c15r2) Damla olusamazsa (yuva dolu): izi dogrudan yere bas (gizli gol beslemesi yok). litres: gercek hacim.</summary>
        public void TrailDrop(Vector3 at, Vector3 vel, float litres)
        {
            RaycastHit hit;
            if (!Physics.Raycast(at + Vector3.up * 0.1f, Vector3.down, out hit, 6f, PrimalLayers.GroundMask, QueryTriggerInteraction.Ignore)) return;
            Vector3 p = hit.point + new Vector3(vel.x, 0f, vel.z) * 0.3f;
            if (DepthAt(p) >= HVis * 3000f) { Feed(p, litres); return; }
            TrailStain(p, hit.normal, litres * 1e-3f, vel + Vector3.down * 3f);
        }

        void TrailStain(Vector3 p, Vector3 n, float vol, Vector3 vel)
        {
            if (!Application.isPlaying) return;
            float r = Mathf.Sqrt(vol / (Mathf.PI * 0.0011f));         // (c15r2) cimende kan yapraga tutunur / emilir: etkin film ~1.1 mm
            Vector3 fw = new Vector3(vel.x, 0f, vel.z); float hv = fw.magnitude;
            // bicim: hizla dusen damla kosu yonunde uzar (gozyasi / sicrama), yavas olan yuvarlak; iri damla (nadir) sicrar
            float u = Random.value; bool big = r > 0.05f; int v;
            if (hv > 1.2f) v = big ? (u < 0.6f ? PrimalPrintShapes.BloodSpray : PrimalPrintShapes.BloodSplat) : (u < 0.55f ? PrimalPrintShapes.BloodTear : (u < 0.75f ? PrimalPrintShapes.BloodDrips : PrimalPrintShapes.BloodDrop));
            else v = big ? PrimalPrintShapes.BloodSplat : (u < 0.7f ? PrimalPrintShapes.BloodDrop : PrimalPrintShapes.BloodCluster);
            bool along = v == PrimalPrintShapes.BloodTear || v == PrimalPrintShapes.BloodDrips || v == PrimalPrintShapes.BloodSpray;
            Vector3 dir = along && hv > 0.05f ? Quaternion.AngleAxis(Random.Range(-14f, 14f), Vector3.up) * fw : Quaternion.AngleAxis(Random.Range(0f, 360f), Vector3.up) * Vector3.forward;
            TrailStains++;
            float size = Mathf.Clamp(r * 4.4f, 0.04f, 0.42f) * Random.Range(0.92f, 1.08f) * (along ? 1.3f : 1f);
            PrimalTracks.AddBlood(p, n, dir, size, v, Time.time, Random.Range(0.88f, 0.98f), null);
            // (c15) carpmada kopan minik uydu damlaciklar: kosu yonunde onde, biraz yana dagilmis
            if (hv > 0.8f && fw.sqrMagnitude > 1e-4f)
            {
                Vector3 f = fw / hv, sd = new Vector3(f.z, 0f, -f.x);
                int sn = Random.value < 0.35f ? 0 : 1 + (int)(Random.value * 2.6f);
                for (int k = 0; k < sn; k++)
                {
                    Vector3 q = p + f * (size * Random.Range(0.6f, 1.7f)) + sd * (size * Random.Range(-0.5f, 0.5f));
                    PrimalTracks.AddBlood(q, n, fw, size * Random.Range(0.16f, 0.3f), PrimalPrintShapes.BloodDrop, Time.time, Random.Range(0.75f, 0.92f), null);
                }
            }
        }

        // ================================================================ gol bulma / kurma

        static int Cell(Pool o, Vector3 p)
        {
            int x = Mathf.FloorToInt((p.x - o.O.x) / o.Dx), z = Mathf.FloorToInt((p.z - o.O.z) / o.Dx);
            if (x < 0 || z < 0 || x >= GN || z >= GN) return -1;
            return z * GN + x;
        }

        Pool PoolAt(Vector3 p, bool create)
        {
            Pool best = null; float bs = float.MaxValue;
            foreach (var o in pools)
            {
                if (!o.Live) continue;
                float u = (p.x - o.O.x) / o.S, v = (p.z - o.O.z) / o.S;
                if (u < 0.07f || v < 0.07f || u > 0.93f || v > 0.93f) continue;
                int i = Cell(o, p); if (i < 0) continue;
                if (Mathf.Abs(p.y - (o.O.y + o.B[i])) > 0.45f) continue;
                float sc = (u - 0.5f) * (u - 0.5f) + (v - 0.5f) * (v - 0.5f) - (o.H[i] > HVis ? 10f : 0f) + o.Dx;      // islak olan, sonra ortasina yakin olan
                if (sc < bs) { bs = sc; best = o; }
            }
            if (best != null || !create) return best;
            // yakinda gol var: ayni yerin kani tek golde toplansin (iki golun kenar cizgisi ust uste binmesin): o golu buyut
            Pool nb = null; float nd = float.MaxValue;
            foreach (var o in pools)
            {
                if (!o.Live) continue;
                float h = o.S * 0.5f, dx = Mathf.Max(0f, Mathf.Abs(p.x - (o.O.x + h)) - h), dz = Mathf.Max(0f, Mathf.Abs(p.z - (o.O.z + h)) - h), d = Mathf.Sqrt(dx * dx + dz * dz);
                if (d < 1.5f && Mathf.Abs(p.y - o.O.y) < 1.5f && d < nd) { nd = d; nb = o; }
            }
            if (nb != null)
            {
                for (int g = 0; g < 4 && !Inside(nb, p) && nb.Dx * 2f <= DxMax + 1e-4f; g++) Coarsen(nb, p, true);
                if (Inside(nb, p)) return nb;
            }
            return NewPool(p);
        }

        static bool Inside(Pool o, Vector3 p)
        {
            float u = (p.x - o.O.x) / o.S, v = (p.z - o.O.z) / o.S;
            return u >= 0.07f && v >= 0.07f && u <= 0.93f && v <= 0.93f;
        }

        Pool NewPool(Vector3 p)
        {
            if (!Near(p)) return null;
            Pool o = null;
            foreach (var q in pools) if (!q.Live) { o = q; break; }
            if (o == null && pools.Count < MaxPools) { o = new Pool(); pools.Add(o); }
            if (o == null)
            {
                // en az ilgi goren: kameraya uzak, en eski beslenen
                float worst = float.MinValue;
                foreach (var q in pools)
                {
                    float sc = (Now - q.LastFeed) + (hasCam ? (camPos - q.O).magnitude * 4f : 0f);
                    if (sc > worst) { worst = sc; o = q; }
                }
            }
            if (o.Go == null)
            {
                o.Go = new GameObject("BloodPool"); o.Go.hideFlags = gameObject.hideFlags; o.Go.transform.SetParent(transform, false);
                o.M = new Mesh { name = "BloodPool" }; o.M.MarkDynamic();
                o.Go.AddComponent<MeshFilter>().sharedMesh = o.M;
                o.R = o.Go.AddComponent<MeshRenderer>(); o.R.sharedMaterial = poolMat; o.R.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                o.Tex = new Texture2D(GN, GN, TextureFormat.RGHalf, false, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave, name = "BloodPoolH" };
            }
            // egimde alan asagi kayar: kan oraya akacak
            RaycastHit hit; Vector3 n = Vector3.up;
            if (Physics.Raycast(p + Vector3.up * 0.6f, Vector3.down, out hit, 1.5f, PrimalLayers.GroundMask, QueryTriggerInteraction.Ignore)) { n = hit.normal; p = hit.point; }
            Vector2 dn = new Vector2(n.x, n.z); float sl = dn.magnitude;
            Vector2 off = sl > 0.02f ? dn / sl * (Dx0 * GN * 0.3f * Mathf.Clamp01(sl * 5f)) : Vector2.zero;
            o.Dx = Dx0; o.O = new Vector3(p.x + off.x - o.S * 0.5f, p.y, p.z + off.y - o.S * 0.5f);
            o.Live = true; o.Awake = true; o.TexDirty = true; o.T0 = o.LastFeed = o.LastSim = o.NearT = Now; o.Acc = 0f; o.Calm = 0f; o.Vol = 0f;
            o.NB = 0; o.RI = 0; o.X0 = GN; o.X1 = -1; o.Z0 = GN; o.Z1 = -1;
            System.Array.Clear(o.H, 0, o.H.Length); System.Array.Clear(o.Q, 0, o.Q.Length);
            for (int k = 0; k < MaxRip; k++) o.Rip[k] = new Vector4(0f, 0f, -100f, 0f);
            Drape(o);
            o.Go.SetActive(true);
            return o;
        }

        /// <summary>Alani araziye giydirir: (GM+1)^2 isin; hucre zemin yuksekligi bunlardan (+ ince zemin puruzu).</summary>
        void Drape(Pool o)
        {
            if (mt == null)
            {
                int s = GM + 1; mt = new int[GM * GM * 6];
                for (int z = 0, k = 0; z < GM; z++) for (int x = 0; x < GM; x++) { int a = z * s + x; mt[k++] = a; mt[k++] = a + s; mt[k++] = a + 1; mt[k++] = a + 1; mt[k++] = a + s; mt[k++] = a + s + 1; }
            }
            float S = o.S, wl = PrimalWorld.WaterLevel;
            int kk = 0; float ymin = float.MaxValue, ymax = float.MinValue;
            for (int z = 0; z <= GM; z++)
                for (int x = 0; x <= GM; x++, kk++)
                {
                    Vector3 w = new Vector3(o.O.x + S * x / GM, o.O.y, o.O.z + S * z / GM); RaycastHit hit;
                    float y = Wall; Vector3 nn = Vector3.up;     // isabet yok: duvar (kan oraya gitmez)
                    if (Physics.Raycast(w + Vector3.up * (1.2f + S * 0.35f), Vector3.down, out hit, 2.6f + S * 0.7f, PrimalLayers.GroundMask, QueryTriggerInteraction.Ignore))
                    {
                        y = hit.point.y - o.O.y; nn = hit.normal;
                        if (hit.point.y < wl + 0.02f) y = Wall;          // suyun altinda gol olmaz
                    }
                    yv[kk] = y; mn[kk] = nn;
                    if (y < WallT) { ymin = Mathf.Min(ymin, y); ymax = Mathf.Max(ymax, y); }
                }
            kk = 0;
            for (int z = 0; z <= GM; z++)
                for (int x = 0; x <= GM; x++, kk++)
                {
                    float y = yv[kk]; if (y > WallT) y = ymin < float.MaxValue ? ymin : 0f;
                    mv[kk] = new Vector3(S * x / GM, y + 0.008f, S * z / GM);
                }
            // akis zemini: low-poly zeminin kat cizgileri (yuz kenarlari) ince kan icin duz bir set olur -> golun kenari cetvel gibi duz kesilir.
            // Gercek zemin puruzsuzdur: akis icin ~0.6 m yumusatilmis yukseklik (genel egim korunur), cizim icin gercek zemin.
            {
                int N1 = GM + 1, R = Mathf.Clamp(Mathf.RoundToInt(0.6f / (S / GM)), 1, 10);
                for (int k = 0; k < N1 * N1; k++) ys[k] = mv[k].y;
                for (int pass = 0; pass < 2; pass++)
                {
                    for (int z = 0; z < N1; z++)
                        for (int x = 0; x < N1; x++)
                        {
                            float sum = 0f; int c = 0;
                            for (int d = -R; d <= R; d++) { int xx = Mathf.Clamp(x + d, 0, GM); sum += ys[z * N1 + xx]; c++; }
                            yt[z * N1 + x] = sum / c;
                        }
                    for (int z = 0; z < N1; z++)
                        for (int x = 0; x < N1; x++)
                        {
                            float sum = 0f; int c = 0;
                            for (int d = -R; d <= R; d++) { int zz = Mathf.Clamp(z + d, 0, GM); sum += yt[zz * N1 + x]; c++; }
                            ys[z * N1 + x] = sum / c;
                        }
                }
                for (int k = 0; k < N1 * N1; k++) if (yv[k] < WallT) yv[k] = Mathf.Lerp(yv[k], ys[k] - 0.008f, 0.8f);
            }
            o.M.Clear(); o.M.vertices = mv; o.M.normals = mn; o.M.triangles = mt;
            o.M.bounds = new Bounds(new Vector3(S * 0.5f, (ymin < float.MaxValue ? (ymin + ymax) * 0.5f : 0f), S * 0.5f), new Vector3(S, (ymax - ymin) + 0.2f, S));
            o.Go.transform.SetPositionAndRotation(new Vector3(o.O.x, o.O.y, o.O.z), Quaternion.identity);
            // hucre merkezleri: koseler arasi cift dogrusal + mm olcekli puruz (kenarlar dogal girintili olsun)
            for (int z = 0; z < GN; z++)
                for (int x = 0; x < GN; x++)
                {
                    float fx = (x + 0.5f) * GM / (float)GN, fz = (z + 0.5f) * GM / (float)GN; int ix = Mathf.Min((int)fx, GM - 1), iz = Mathf.Min((int)fz, GM - 1); float ux = fx - ix, uz = fz - iz;
                    int a = iz * (GM + 1) + ix;
                    float y00 = yv[a], y10 = yv[a + 1], y01 = yv[a + GM + 1], y11 = yv[a + GM + 2];
                    float y = (y00 > WallT || y10 > WallT || y01 > WallT || y11 > WallT) ? Wall : Mathf.Lerp(Mathf.Lerp(y00, y10, ux), Mathf.Lerp(y01, y11, ux), uz);
                    float wx = o.O.x + (x + 0.5f) * o.Dx, wz = o.O.z + (z + 0.5f) * o.Dx;
                    y += 0.0016f * (Mathf.PerlinNoise(wx * 5.1f + 31.7f, wz * 5.1f + 11.1f) - 0.5f) + 0.0007f * (Mathf.PerlinNoise(wx * 19f + 5.3f, wz * 19f + 71.9f) - 0.5f);
                    o.B[z * GN + x] = y;
                    // islanabilirlik: kan bazi yerde kolay ilerler (puruzsuz), bazi yerde takilir (cimen, kuru toprak) -> kenar loblu
                    float pn = 1f + 1.1f * (Mathf.PerlinNoise(wx * 6.3f + 7.7f, wz * 6.3f + 3.9f) - 0.5f) + 0.5f * (Mathf.PerlinNoise(wx * 21f + 1.3f, wz * 21f + 9.1f) - 0.5f);
                    o.P[z * GN + x] = HPin * Mathf.Clamp(pn, 0.35f, 2f);
                    // (c15) hareketlilik: zemin dokusu (kum, toprak, cimen koku) yer yer akisi yavaslatir -> duz zeminde de loblu kenar
                    float mb = 1f + 1.5f * (Mathf.PerlinNoise(wx * 2.6f + 13.1f, wz * 2.6f + 4.7f) - 0.5f) + 0.8f * (Mathf.PerlinNoise(wx * 8.3f + 2.9f, wz * 8.3f + 17.3f) - 0.5f);
                    o.Mb[z * GN + x] = Mathf.Clamp(mb, 0.25f, 2.2f);
                }
        }

        /// <summary>Hacmi (m3) p'nin bulundugu dort hucreye dagitir.</summary>
        void Deposit(Pool o, Vector3 p, float vol)
        {
            float fx = (p.x - o.O.x) / o.Dx - 0.5f, fz = (p.z - o.O.z) / o.Dx - 0.5f;
            int x = Mathf.Clamp(Mathf.FloorToInt(fx), 1, GN - 3), z = Mathf.Clamp(Mathf.FloorToInt(fz), 1, GN - 3);
            float ux = Mathf.Clamp01(fx - x), uz = Mathf.Clamp01(fz - z), h = vol / (o.Dx * o.Dx);
            int i = z * GN + x;
            if (o.B[i] > WallT && o.B[i + 1] > WallT && o.B[i + GN] > WallT && o.B[i + GN + 1] > WallT) return;
            Add(o, i, h * (1f - ux) * (1f - uz)); Add(o, i + 1, h * ux * (1f - uz)); Add(o, i + GN, h * (1f - ux) * uz); Add(o, i + GN + 1, h * ux * uz);
            o.X0 = Mathf.Min(o.X0, x); o.X1 = Mathf.Max(o.X1, x + 1); o.Z0 = Mathf.Min(o.Z0, z); o.Z1 = Mathf.Max(o.Z1, z + 1);
            o.Vol += vol; o.LastFeed = Now; o.TexDirty = true;
            if (!o.Awake) Wake(o);
        }

        static void Add(Pool o, int i, float h) { if (o.B[i] > WallT) return; o.H[i] += h; }       // taze kan: yas katkisi 0

        void Wake(Pool o)
        {
            float el = Mathf.Max(0f, Now - o.LastSim);
            if (el > 0f) for (int z = o.Z0; z <= o.Z1; z++) for (int x = o.X0; x <= o.X1; x++) { int i = z * GN + x; o.Q[i] += o.H[i] * el; }
            o.LastSim = Now; o.Awake = true; o.Calm = 0f; o.Acc = 0f;
        }

        // ================================================================ benzetim

        static float Flux(float[] H, float[] B, float[] P, float[] Mb, int i, int j, float g3, float k, float mMax)
        {
            float d = (B[i] + H[i]) - (B[j] + H[j]);
            int u = d > 0f ? i : j;
            float he = H[u] - P[u]; if (he <= 0f) return 0f;
            float a = AG[u] / ClotT, m = g3 * he * he * he * Mb[u] / (1f + a * a);
            if (m > mMax) m = mMax;
            return m * d * k;
        }

        /// <summary>Bir adim (SimDt). Doner: hucre basina en buyuk degisim (m).</summary>
        static float Step(Pool o)
        {
            int ax0 = Mathf.Max(1, o.X0 - 1), ax1 = Mathf.Min(GN - 2, o.X1 + 1), az0 = Mathf.Max(1, o.Z0 - 1), az1 = Mathf.Min(GN - 2, o.Z1 + 1);
            if (ax1 < ax0 || az1 < az0) return 0f;
            float dx = o.Dx, k = SimDt / (dx * dx), mMax = 0.2f / k, g3 = 9.81f / (3f * Nu0);
            var H = o.H; var B = o.B; var Q = o.Q;
            for (int z = az0; z <= az1; z++) for (int x = ax0; x <= ax1; x++) { int i = z * GN + x; AG[i] = H[i] > 1e-9f ? Q[i] / H[i] : 0f; }
            for (int z = az0; z <= az1; z++)
                for (int x = ax0; x <= ax1; x++)
                {
                    int i = z * GN + x;
                    FX[i] = x < ax1 ? Flux(H, B, o.P, o.Mb, i, i + 1, g3, k, mMax) : 0f;
                    FZ[i] = z < az1 ? Flux(H, B, o.P, o.Mb, i, i + GN, g3, k, mMax) : 0f;
                }
            // bir hucre elindekinden fazlasini veremez (egimde buyuk akilar)
            for (int z = az0; z <= az1; z++)
                for (int x = ax0; x <= ax1; x++)
                {
                    int i = z * GN + x; float out1 = 0f, f;
                    f = FX[i]; if (f > 0f) out1 += f;
                    f = FZ[i]; if (f > 0f) out1 += f;
                    if (x > ax0) { f = FX[i - 1]; if (f < 0f) out1 -= f; }
                    if (z > az0) { f = FZ[i - GN]; if (f < 0f) out1 -= f; }
                    float al = H[i] * 0.5f; SC[i] = out1 > al ? al / out1 : 1f;
                }
            float mx = 0f; int nx0 = GN, nx1 = -1, nz0 = GN, nz1 = -1;
            for (int z = az0; z <= az1; z++)
                for (int x = ax0; x <= ax1; x++)
                {
                    int i = z * GN + x; float dh = 0f, dq = 0f, f;
                    if (x < ax1) { f = FX[i]; if (f > 0f) { f *= SC[i]; dq -= f * AG[i]; } else { f *= SC[i + 1]; dq -= f * AG[i + 1]; } dh -= f; }
                    if (x > ax0) { f = FX[i - 1]; if (f > 0f) { f *= SC[i - 1]; dq += f * AG[i - 1]; } else { f *= SC[i]; dq += f * AG[i]; } dh += f; }
                    if (z < az1) { f = FZ[i]; if (f > 0f) { f *= SC[i]; dq -= f * AG[i]; } else { f *= SC[i + GN]; dq -= f * AG[i + GN]; } dh -= f; }
                    if (z > az0) { f = FZ[i - GN]; if (f > 0f) { f *= SC[i - GN]; dq += f * AG[i - GN]; } else { f *= SC[i]; dq += f * AG[i]; } dh += f; }
                    float h = H[i] + dh; if (h < 0f) h = 0f;
                    H[i] = h; Q[i] = Mathf.Max(0f, Q[i] + dq) + h * SimDt;
                    float ad = dh < 0f ? -dh : dh; if (ad > mx) mx = ad;
                    if (h > 1e-7f) { if (x < nx0) nx0 = x; if (x > nx1) nx1 = x; if (z < nz0) nz0 = z; if (z > nz1) nz1 = z; }
                }
            o.X0 = nx0; o.X1 = nx1; o.Z0 = nz0; o.Z1 = nz1;
            return mx;
        }

        /// <summary>Sivi kenara yaklasti: alan 2 kat buyur, hucreler 2x2 ortalanir (hacim korunur), sivi ortaya alinir.</summary>
        void Coarsen(Pool o) { Coarsen(o, Vector3.zero, false); }

        /// <summary>with: bu dunya noktasi da yeni alanin icine alinsin.</summary>
        void Coarsen(Pool o, Vector3 with, bool use)
        {
            float bx0 = o.X1 >= 0 ? o.X0 : float.MaxValue, bx1 = o.X1 >= 0 ? o.X1 : float.MinValue, bz0 = o.X1 >= 0 ? o.Z0 : float.MaxValue, bz1 = o.X1 >= 0 ? o.Z1 : float.MinValue;
            for (int k = 0; k < o.NB; k++) { float x = o.Blob[k].x / o.Dx, z = o.Blob[k].y / o.Dx; bx0 = Mathf.Min(bx0, x); bx1 = Mathf.Max(bx1, x); bz0 = Mathf.Min(bz0, z); bz1 = Mathf.Max(bz1, z); }
            if (use) { float x = (with.x - o.O.x) / o.Dx, z = (with.z - o.O.z) / o.Dx; bx0 = Mathf.Min(bx0, x); bx1 = Mathf.Max(bx1, x); bz0 = Mathf.Min(bz0, z); bz1 = Mathf.Max(bz1, z); }
            if (bx1 < bx0) { bx0 = bx1 = bz0 = bz1 = GN * 0.5f; }
            float cx = (bx0 + bx1) * 0.5f, cz = (bz0 + bz1) * 0.5f;
            int offX = Mathf.Clamp(Mathf.RoundToInt((GN - cx) * 0.5f) * 2, 0, GN), offZ = Mathf.Clamp(Mathf.RoundToInt((GN - cz) * 0.5f) * 2, 0, GN);
            var H = o.H; var Q = o.Q;
            // eski hucre (x,z) -> yeni ((x + offX) / 2, (z + offZ) / 2); yerinde yazmak icin gecici: FX/FZ
            System.Array.Clear(FX, 0, FX.Length); System.Array.Clear(FZ, 0, FZ.Length);
            for (int z = 0; z < GN; z++)
                for (int x = 0; x < GN; x++)
                {
                    int i = z * GN + x; if (H[i] <= 0f) continue;
                    int X = (x + offX) >> 1, Z = (z + offZ) >> 1; if (X < 1 || Z < 1 || X > GN - 2 || Z > GN - 2) continue;
                    FX[Z * GN + X] += H[i] * 0.25f; FZ[Z * GN + X] += Q[i] * 0.25f;
                }
            System.Array.Copy(FX, H, H.Length); System.Array.Copy(FZ, Q, Q.Length);
            Vector3 old = o.O; o.O = new Vector3(o.O.x - offX * o.Dx, o.O.y, o.O.z - offZ * o.Dx); o.Dx *= 2f;
            Vector3 sh = old - o.O;
            for (int k = 0; k < o.NB; k++) { o.Blob[k].x += sh.x; o.Blob[k].y += sh.z; }
            for (int k = 0; k < MaxRip; k++) { o.Rip[k].x += sh.x; o.Rip[k].y += sh.z; }
            o.X0 = (o.X0 + offX) >> 1; o.X1 = (o.X1 + offX + 1) >> 1; o.Z0 = (o.Z0 + offZ) >> 1; o.Z1 = (o.Z1 + offZ + 1) >> 1;
            o.X0 = Mathf.Max(1, o.X0); o.Z0 = Mathf.Max(1, o.Z0); o.X1 = Mathf.Min(GN - 2, o.X1); o.Z1 = Mathf.Min(GN - 2, o.Z1);
            Drape(o);
            for (int i = 0; i < GN * GN; i++) if (o.B[i] > WallT) H[i] = 0f;
            o.TexDirty = true; o.Coarse = true;
        }

        void Upload(Pool o)
        {
            var px = o.Px; var H = o.H; var Q = o.Q;
            int x0 = Mathf.Max(0, o.X0 - 2), x1 = Mathf.Min(GN - 1, o.X1 + 2), z0 = Mathf.Max(0, o.Z0 - 2), z1 = Mathf.Min(GN - 1, o.Z1 + 2);
            if (o.Coarse) { System.Array.Clear(px, 0, px.Length); o.Coarse = false; }
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    int i = z * GN + x; float h = H[i];
                    px[i * 2] = Mathf.FloatToHalf(h * 1000f);
                    px[i * 2 + 1] = Mathf.FloatToHalf(Q[i] * 1000f / 60f);          // mm*dk: shader yas = g / r (hacim agirlikli)
                }
            o.Tex.SetPixelData(px, 0); o.Tex.Apply(false, false);
            o.TexT = o.LastSim; o.TexDirty = false;
        }

        void TickPools(float now, float dt)
        {
            PoolCount = 0; PoolSims = 0;
            if (pools.Count == 0) { if (pressN > 0) { pressN = 0; Shader.SetGlobalFloat(PressNId, 0f); } return; }
            PressTick(now);
            if (pmpb == null) pmpb = new MaterialPropertyBlock();
            foreach (var o in pools)
            {
                if (!o.Live) continue;
                PoolCount++;
                float age = now - o.T0, fade = 1f - S(PoolFadeStart, PoolFadeEnd, now - o.LastFeed);
                if (fade <= 0.001f) { o.Live = false; o.Go.SetActive(false); continue; }
                bool near = !hasCam || PrimalFx.IgnoreCamDistance || (camPos - o.O).sqrMagnitude < 60f * 60f;
                if (o.Awake && near)
                {
                    o.Acc += dt; int n = 0; float mx = 0f;
                    while (o.Acc >= SimDt && n < 3)
                    {
                        mx = Mathf.Max(mx, Step(o)); o.Acc -= SimDt; o.LastSim += SimDt; n++;
                        if (o.X1 >= 0 && (o.X0 < 4 || o.Z0 < 4 || o.X1 > GN - 5 || o.Z1 > GN - 5) && o.Dx * 2f <= DxMax + 1e-4f) Coarsen(o);
                    }
                    if (o.Acc > SimDt * 3f) { o.Acc = 0f; o.LastSim = now; }
                    if (n > 0)
                    {
                        PoolSims += n; o.TexDirty = true;
                        // durgun: hucre basina adimda 0.03 mikrondan az degisim, 4 sn boyunca -> uyur (yalniz shader yaslanir)
                        if (mx < 1e-8f && now - o.LastFeed > 20f) o.Calm += n * SimDt; else o.Calm = 0f;      // (c15r2) beslenen / yeni beslenmis gol uyumaz: yavas yayilma surer
                        if (o.Calm > 12f) o.Awake = false;
                    }
                }
                else if (o.Awake && !near) { o.Awake = false; }
                if (o.TexDirty) Upload(o);
                pmpb.Clear();
                pmpb.SetTexture(PoolTexId, o.Tex);
                pmpb.SetVector(PoolRectId, new Vector4(o.O.x, o.O.z, 1f / o.S, o.Dx));
                pmpb.SetVector(PoolInfoId, new Vector4(fade, o.TexT, o.NB, age));
                pmpb.SetVectorArray(BlobId, o.Blob); pmpb.SetVectorArray(BlobDId, o.BlobD); pmpb.SetVectorArray(RipId, o.Rip);
                o.R.SetPropertyBlock(pmpb);
            }
        }

        // ================================================================ (r15b) cimen bastirma: golun icindeki yapraklar yere yatar

        const int PressN = 8;
        Texture2D pressTex; ushort[] pressPx; int pressN; bool pressDirty; float pressAt = -1f;
        readonly Pool[] pressSlot = new Pool[PressN]; readonly Vector4[] pressRect = new Vector4[PressN];
        readonly List<Pool> pressTmp = new List<Pool>(); System.Comparison<Pool> pressCmp;
        static readonly int PressTexId = Shader.PropertyToID("_PrimalPoolAtlas"), PressRectId = Shader.PropertyToID("_PrimalPoolRect"), PressNId = Shader.PropertyToID("_PrimalPoolN");

        void PressWrite(Pool o, float now)
        {
            int s = o.Slot; if (s < 0) return;
            var H = o.H; var B = o.B;
            for (int z = 0; z < GN; z++)
            {
                int j = (z * GN * PressN + s * GN) * 2, i = z * GN;
                for (int x = 0; x < GN; x++, i++, j += 2)
                {
                    pressPx[j] = Mathf.FloatToHalf(H[i] * 1000f);
                    pressPx[j + 1] = Mathf.FloatToHalf(B[i] > WallT ? -100f : B[i]);
                }
            }
            o.PressT = now; pressDirty = true;
        }

        void PressTick(float now)
        {
            if (pressTex == null)
            {
                pressTex = new Texture2D(GN * PressN, GN, TextureFormat.RGHalf, false, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave, name = "PrimalPoolAtlas" };
                pressPx = new ushort[GN * PressN * GN * 2];
                pressCmp = (a, b) => (a.O - camPos).sqrMagnitude.CompareTo((b.O - camPos).sqrMagnitude);
            }
            pressTmp.Clear();
            foreach (var o in pools) if (o.Live && o.Vol > 0f && (!hasCam || (camPos - o.O).sqrMagnitude < 70f * 70f)) pressTmp.Add(o);
            if (hasCam && pressTmp.Count > PressN) pressTmp.Sort(pressCmp);
            int n = Mathf.Min(PressN, pressTmp.Count);
            for (int s = 0; s < PressN; s++)
            {
                var o = pressSlot[s]; if (o == null) continue;
                int k = pressTmp.IndexOf(o);
                if (!o.Live || k < 0 || k >= n) { o.Slot = -1; pressSlot[s] = null; }
            }
            for (int k = 0; k < n; k++)
            {
                var o = pressTmp[k];
                if (o.Slot < 0) for (int s = 0; s < PressN; s++) if (pressSlot[s] == null) { pressSlot[s] = o; o.Slot = s; o.PressT = -1f; break; }
                if (o.Slot >= 0 && (o.PressT < 0f || (o.LastFeed > o.PressT || o.Awake) && now - o.PressT > 0.3f)) PressWrite(o, now);
            }
            int top = 0;
            for (int s = 0; s < PressN; s++)
            {
                var o = pressSlot[s];
                if (o == null) { pressRect[s] = Vector4.zero; continue; }
                pressRect[s] = new Vector4(o.O.x, o.O.z, 1f / o.S, o.O.y); top = s + 1;
            }
            if (pressDirty && (now - pressAt > 0.25f || now < pressAt)) { pressTex.SetPixelData(pressPx, 0); pressTex.Apply(false, false); pressDirty = false; pressAt = now; }
            pressN = top;
            Shader.SetGlobalTexture(PressTexId, pressTex);
            Shader.SetGlobalVectorArray(PressRectId, pressRect);
            Shader.SetGlobalFloat(PressNId, top);
        }

        /// <summary>Dogrudan gol (test). radius: gol yaricapi (m), ageHours: bu kadar once dokulmus (oyun saati, 1 sa = DayLength/24 sn).</summary>
        public void Puddle(Vector3 p, float radius, float ageHours)
        {
            RaycastHit hit;
            if (!Physics.Raycast(p + Vector3.up * 1.5f, Vector3.down, out hit, 6f, PrimalLayers.GroundMask, QueryTriggerInteraction.Ignore)) return;
            var o = NewPool(hit.point); if (o == null) return;
            float ageS = ageHours * PrimalEcology.DayLength / 24f, v = Mathf.PI * radius * radius * HPin * 1.25f;
            int c = Cell(o, hit.point); if (c < 0) return;
            int cx = c % GN, cz = c / GN, rr = Mathf.CeilToInt(radius / o.Dx); float tot = 0f;
            for (int z = cz - rr; z <= cz + rr; z++) for (int x = cx - rr; x <= cx + rr; x++)
                {
                    if (x < 1 || z < 1 || x > GN - 2 || z > GN - 2) continue;
                    float dx = (x - cx) * o.Dx, dz = (z - cz) * o.Dx, w = 1f - (dx * dx + dz * dz) / (radius * radius) + 0.25f * (Mathf.PerlinNoise(x * 0.3f, z * 0.3f) - 0.5f);
                    if (w <= 0f) continue; int i = z * GN + x; o.H[i] = w; tot += w;
                    o.X0 = Mathf.Min(o.X0, x); o.X1 = Mathf.Max(o.X1, x); o.Z0 = Mathf.Min(o.Z0, z); o.Z1 = Mathf.Max(o.Z1, z);
                }
            float k = tot > 0f ? v / (tot * o.Dx * o.Dx) : 0f;
            for (int i = 0; i < GN * GN; i++) { o.H[i] *= k; o.Q[i] = o.H[i] * ageS; }
            o.Vol = v; o.T0 = Now - ageS; o.LastFeed = Now; o.TexDirty = true;
        }
    }
}
