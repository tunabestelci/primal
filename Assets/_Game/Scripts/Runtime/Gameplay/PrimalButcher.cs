using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Gercek kasaplik: les bolgelere ayrilir (4 bacak, bas+boyun, kuyruk, govde). Nisangahin baktigi bolge secilir,
    /// kesilince o bolgenin ucgenleri mesh'ten ayrilip bagimsiz, fizikli, tasinabilir bir parca olur; govdede ve parcada
    /// kesit yuzeyi (et rengi kapak) kalir. Govde cok agirsa kalinlik dilimi (en fazla ChunkKg) kesilir.
    /// Bir kez kurulur (hash/kenar tablolari), kesim anindan baska hicbir sey per-frame degildir.
    /// </summary>
    public partial class PrimalButcher : MonoBehaviour
    {
        public const float MinCutKg = 90f;
        /// <summary>Eller icin kanca: 0..1 darbe fazi (kaldir-indir). Kesim yokken -1.</summary>
        public static float StrokePhase = -1f;
        public static bool ProfileCuts;
        /// <summary>Kesen oyuncunun konumu (PrimalCarry, Cut'tan hemen once): parca onun onune duser.</summary>
        public static Vector3? CutterPosition;
        static readonly System.Diagnostics.Stopwatch profSw = new System.Diagnostics.Stopwatch();
        static string profLog; static long profLast;
        static void Prof(string k) { if (!ProfileCuts) return; long t = profSw.ElapsedMilliseconds; profLog += k + " " + (t - profLast) + " | "; profLast = t; }
        static readonly Color Blood = new Color(0.55f, 0.04f, 0.04f);

        public enum Kind { Torso, Leg, Head, Tail }

        public class Region
        {
            public int Id; public Kind Kind; public string Name;
            public Transform Root; public float Mass; public float AreaPow; public bool Cut; public int Tris;
        }

        public bool Ready { get; private set; }
        public bool Busy { get; private set; }
        public IReadOnlyList<Region> Regions { get { return regions; } }

        PrimalCarcass carcass;
        SkinnedMeshRenderer smr;
        MeshFilter mf;
        bool skinned;
        Mesh srcMesh;
        Vector3[] rest, restN, wpos, wnrm;
        Vector4[] tan, wtan;
        Vector2[] uv; Color[] col; BoneWeight[] bw;
        Vector4[] uvL1, uvL2;   // uv1/uv2: kil kilidi salinim / catal verisi (PrimalCreatureCommon); parcalara aynen tasinir
        Vector4[] restUV;   // uv3: bind pozu konumu (yara/curume shader'i); parcalara aynen tasinir
        int[] tris, wid, vReg, tReg, wStart, wList, deadAt, nbr;
        int cutNo;
        int bodySub;
        bool[] dead, vAlive, selMark;
        int[][] partComp, partCompN;     // parca alt mesh ucgeni -> ada (bagli bilesen) no, ada ucgen sayisi
        float[] triArea;
        readonly List<Region> regions = new List<Region>();
        Mesh bake;
        float bakedAt = -10f;
        // govde dilimleme tablosu (eksene gore sirali)
        Vector3 axis;
        int[] torsoOrder; float[] torsoProj, torsoCum, obsLo, obsHi; float torsoAreaAlive;
        readonly Dictionary<ulong, int> edgeFirst = new Dictionary<ulong, int>();
        readonly Dictionary<ulong, int> edgeSecond = new Dictionary<ulong, int>();
        // gorsel
        SkinnedMeshRenderer hlSmr; MeshRenderer hlMr; MeshFilter hlMf; Mesh hlMesh;
        int hlKey = -999;
        // ilk kesimde skinli les statik mesh'e cevrilir (kemik agirligi esnemesi / uyumsuz kapak olmaz)
        Transform meshT;          // statik kose uzayi (rest[] bu transformun yerel uzayinda)
        Renderer rend;
        bool converted;
        int forcedBodySub = -1;
        MeshCollider hullMc;
        // diger alt meshler (goz, dis, kil tutamlari): ucgen listesi, bolge, kesildi mi
        int[][] partT, partR; bool[][] partDead;
        float hlExtraKg;
        // kemik parcalari (ebeveyn->kemik, rest uzayinda) + kemigin bolgesi: kesitte kemik halkasi / parcadan cikan kemik ucu
        Vector3[] segA, segB; int[] segR;
        Kind pieceKind = Kind.Torso;
        // kurk cikmayacak koseler (kesit kenari + kenara yaslanan koseler), wid
        readonly HashSet<int> noFur = new HashSet<int>();
        // en son Aim sonucu
        public Region AimRegion { get; private set; }
        public int AimVertex { get; private set; }
        public float AimMass { get; private set; }
        float aimAt = -10f;
        Vector3 aimPoint;

        static Material meatMat, hlMat, capMat;
        public static Material HighlightMat { get { LoadMats(); return hlMat; } }

        public static PrimalButcher Get(PrimalCarcass c)
        {
            if (c == null || c.Sold) return null;
            var b = c.GetComponent<PrimalButcher>();
            if (b == null)
            {
                if (c.WeightKg < MinCutKg) return null;
                b = c.gameObject.AddComponent<PrimalButcher>();
            }
            if (!b.Ready) b.Init(c);
            return b.Ready ? b : null;
        }

        /// <summary>Olum sonrasi ilk kare (hitstop) icinde onceden kurulum.</summary>
        public static void Warm(PrimalCarcass c) { Get(c); }

        static void LoadMats()
        {
            if (meatMat == null) meatMat = Resources.Load<Material>("PrimalMeatCut");
            if (hlMat == null) hlMat = Resources.Load<Material>("PrimalCutHighlight");
            if (meatMat == null)
            {
                meatMat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
                meatMat.color = new Color(0.55f, 0.07f, 0.06f);
            }
            if (capMat == null) capMat = Resources.Load<Material>("PrimalMeatCap");
            if (capMat == null)
            {
                // kesit kapagi cift yuzlu: cok egri dongude ters donmus bir ucgen bile delik gibi gorunmez
                capMat = new Material(meatMat) { name = "PrimalMeatCut_2s" };
                if (capMat.HasProperty("_Cull")) capMat.SetFloat("_Cull", 0f);
            }
        }

        // ------------------------------------------------------------------ kurulum

        /// <summary>Ucgen listesinin (konumla kaynastirilmis) en buyuk bagli kabugunun alani.</summary>
        float LargestShellArea(int[] t)
        {
            var wmap = new Dictionary<Vector3Int, int>();
            var parent = new List<int>();
            System.Func<int, int> W = v =>
            {
                var p = rest[v];
                var k = new Vector3Int(Mathf.RoundToInt(p.x * 2000f), Mathf.RoundToInt(p.y * 2000f), Mathf.RoundToInt(p.z * 2000f));
                int id; if (!wmap.TryGetValue(k, out id)) { id = parent.Count; parent.Add(id); wmap[k] = id; }
                return id;
            };
            System.Func<int, int> F = null;
            F = x => { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; };
            int n = t.Length / 3;
            var wa = new int[n];
            for (int i = 0; i < n; i++)
            {
                int a = W(t[3 * i]), b = W(t[3 * i + 1]), c = W(t[3 * i + 2]);
                wa[i] = a;
                int ra = F(a), rb = F(b), rc = F(c);
                if (ra != rb) parent[ra] = rb;
                ra = F(a); rc = F(c);
                if (ra != rc) parent[ra] = rc;
            }
            var area = new Dictionary<int, float>();
            for (int i = 0; i < n; i++)
            {
                Vector3 a = rest[t[3 * i]], b = rest[t[3 * i + 1]], c = rest[t[3 * i + 2]];
                float ar = Vector3.Cross(b - a, c - a).magnitude * 0.5f;
                int r = F(wa[i]); float cur; area.TryGetValue(r, out cur); area[r] = cur + ar;
            }
            float best = 0f; foreach (var kv in area) best = Mathf.Max(best, kv.Value);
            return best;
        }

        void Init(PrimalCarcass c)
        {
            LoadMats();
            carcass = c;
            if (converted) return;   // statik les tablolari kesimler arasinda korunur
            Ready = false;
            skinned = false;
            smr = null; mf = null;
            var s = GetComponentInChildren<SkinnedMeshRenderer>();
            if (s != null && s.sharedMesh != null && s.GetComponentInParent<PrimalCarcass>() == c && !c.IsChunk) { PrimalRestUV.Ensure(s); smr = s; skinned = true; srcMesh = s.sharedMesh; meshT = s.transform; rend = s; }
            else
            {
                mf = GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) return;
                srcMesh = mf.sharedMesh;
                meshT = transform; rend = GetComponent<MeshRenderer>();
            }
            if (!srcMesh.isReadable) { Debug.LogWarning("[Primal] Kasaplik: mesh okunabilir degil: " + srcMesh.name); return; }

            rest = srcMesh.vertices;
            restN = srcMesh.normals;
            if (restN == null || restN.Length != rest.Length) { srcMesh.RecalculateNormals(); restN = srcMesh.normals; }
            tan = srcMesh.tangents;
            if (tan.Length != rest.Length) tan = null;
            wtan = tan != null ? new Vector4[rest.Length] : null;
            uv = srcMesh.uv;
            if (uv.Length != rest.Length) uv = null;
            col = srcMesh.colors;
            if (col.Length != rest.Length) col = null;
            restUV = PrimalRestUV.ReadFull(srcMesh);
            // kil kilidi kanallari: kesim mesh'lerinde yoksa GPU cop deger okur -> kilit salinimi ada dikislerini acar, catal
            // kesimi deride/boynuzda delikler acar (kesilen basta "deri catlaklari", onizlemede delik delik boynuz)
            uvL1 = ReadUV(srcMesh, 1); uvL2 = ReadUV(srcMesh, 2);
            bodySub = 0;
            if (forcedBodySub < 0 && srcMesh.subMeshCount > 1)
            {
                // deri = en genis TEK bagli kabuga sahip alt mesh (kose konumuna gore kaynastirilmis). En cok ucgen secmek
                // Megaloceros / Entelodon'da boynuz-kil-toynak kabuklarini "govde" sayiyordu.
                float bestA = -1f;
                for (int sm = 0; sm < srcMesh.subMeshCount; sm++)
                {
                    float a = LargestShellArea(srcMesh.GetTriangles(sm));
                    if (a > bestA) { bestA = a; bodySub = sm; }
                }
            }
            if (forcedBodySub >= 0 && forcedBodySub < srcMesh.subMeshCount) bodySub = forcedBodySub;
            int subs = srcMesh.subMeshCount;
            partT = new int[subs][]; partR = new int[subs][]; partDead = new bool[subs][];
            for (int sm = 0; sm < subs; sm++)
            {
                if (sm == bodySub) continue;
                partT[sm] = srcMesh.GetTriangles(sm);
                partR[sm] = new int[partT[sm].Length / 3];
                partDead[sm] = new bool[partT[sm].Length / 3];
            }
            tris = srcMesh.GetTriangles(bodySub);
            int nt = tris.Length / 3;
            dead = new bool[nt];
            deadAt = new int[nt];
            selMark = new bool[nt];
            vAlive = new bool[rest.Length];
            wpos = new Vector3[rest.Length];
            wnrm = new Vector3[rest.Length];
            triArea = new float[nt];
            for (int t = 0; t < nt; t++)
            {
                Vector3 a = rest[tris[3 * t]], b = rest[tris[3 * t + 1]], d = rest[tris[3 * t + 2]];
                triArea[t] = Vector3.Cross(b - a, d - a).magnitude * 0.5f;
            }
            Weld();
            BuildRegions();
            // alt mesh ucgenlerinin bolgesi (birlestirilmis kucuk bolgeler -> govde)
            var valid = new HashSet<int>();
            foreach (var rg in regions) valid.Add(rg.Id);
            // kil tutamlari/sirt dikenleri vb.: en yakin govde kosesinin bolgesi (kemik agirligi kesim duzlemine uymaz;
            // kuyruk kesilince sirt dikenleri havada kalmasin)
            Dictionary<Vector3Int, List<int>> grid = null; float cell = 1f;
            if (regions.Count > 1)
            {
                var bb = srcMesh.bounds;
                cell = Mathf.Max(1e-3f, Mathf.Max(bb.size.x, Mathf.Max(bb.size.y, bb.size.z)) / 40f);
                grid = new Dictionary<Vector3Int, List<int>>();
                for (int t = 0; t < nt; t++)
                    for (int k = 0; k < 3; k++)
                    {
                        int v = tris[3 * t + k];
                        var key = new Vector3Int(Mathf.FloorToInt(rest[v].x / cell), Mathf.FloorToInt(rest[v].y / cell), Mathf.FloorToInt(rest[v].z / cell));
                        List<int> l; if (!grid.TryGetValue(key, out l)) { l = new List<int>(); grid[key] = l; }
                        if (l.Count < 24) l.Add(t);
                    }
            }
            partComp = new int[subs][]; partCompN = new int[subs][];
            for (int sm = 0; sm < subs; sm++)
            {
                if (partT[sm] == null) continue;
                var pdist = new float[partR[sm].Length];
                for (int k = 0; k < partR[sm].Length; k++)
                {
                    int id = vReg[partT[sm][3 * k]];
                    pdist[k] = float.MaxValue;
                    if (grid != null)
                    {
                        Vector3 m = (rest[partT[sm][3 * k]] + rest[partT[sm][3 * k + 1]] + rest[partT[sm][3 * k + 2]]) / 3f;
                        var c0 = new Vector3Int(Mathf.FloorToInt(m.x / cell), Mathf.FloorToInt(m.y / cell), Mathf.FloorToInt(m.z / cell));
                        float best = float.MaxValue; int bt = -1;
                        for (int ring = 1; ring <= 3 && bt < 0; ring++)
                            for (int x = -ring; x <= ring; x++) for (int y = -ring; y <= ring; y++) for (int z = -ring; z <= ring; z++)
                            {
                                List<int> l;
                                if (!grid.TryGetValue(new Vector3Int(c0.x + x, c0.y + y, c0.z + z), out l)) continue;
                                foreach (int t in l)
                                {
                                    float d = (rest[tris[3 * t]] - m).sqrMagnitude;
                                    if (d < best) { best = d; bt = t; }
                                }
                            }
                        if (bt >= 0) { id = tReg[bt]; pdist[k] = best; }
                    }
                    partR[sm][k] = valid.Contains(id) ? id : 0;
                }
                // ada (kil kilidi, goz, dis, boynuz) bazinda: adanin tamami deriye en yakin ucgeninin (kokunun) bolgesine
                // gider. Ucgen ucgen atamada sarkan bir kilit iki parcaya bolunup kesitte sivri deri/kil saclari birakiyordu.
                var pt = partT[sm];
                int ntk = pt.Length / 3;
                var par = new Dictionary<int, int>();
                System.Func<int, int> find = null;
                find = x => { int y; while (par.TryGetValue(x, out y) && y != x) { int z; if (par.TryGetValue(y, out z)) par[x] = z; x = y; } return x; };
                for (int k = 0; k < ntk; k++)
                    for (int j = 0; j < 3; j++)
                    {
                        int a = find(pt[3 * k]), b = find(pt[3 * k + (j + 1) % 3]);
                        if (a != b) par[a] = b;
                    }
                var comp = new int[ntk]; var cid = new Dictionary<int, int>(); var cnt = new List<int>();
                var rootK = new List<int>();
                for (int k = 0; k < ntk; k++)
                {
                    int rt = find(pt[3 * k]), ci;
                    if (!cid.TryGetValue(rt, out ci)) { ci = cnt.Count; cid[rt] = ci; cnt.Add(0); rootK.Add(k); }
                    comp[k] = ci; cnt[ci]++;
                    if (pdist[k] < pdist[rootK[ci]]) rootK[ci] = k;
                }
                // Govde boyunca uzanan DEV adalar (sirt kili seridi, yan kil kabugu): tek koke baglanirsa tamami o koke en yakin bolgeye
                // (or. Entelodon sirt kili -> bas) gider; "basi kes" sirt kilini koparir. Bunlar ucgen ucgen en yakin deri bolgesine
                // gider; (ada, bolge) cifti kendi adasi olur -> kesimde her kil kendi bolgesiyle kalir.
                float maxDim = Mathf.Max(srcMesh.bounds.size.x, Mathf.Max(srcMesh.bounds.size.y, srcMesh.bounds.size.z));
                var cmn = new Vector3[cnt.Count]; var cmx = new Vector3[cnt.Count];
                for (int ci = 0; ci < cnt.Count; ci++) { cmn[ci] = new Vector3(1e9f, 1e9f, 1e9f); cmx[ci] = -cmn[ci]; }
                for (int k = 0; k < ntk; k++)
                    for (int j = 0; j < 3; j++) { var pp = rest[pt[3 * k + j]]; cmn[comp[k]] = Vector3.Min(cmn[comp[k]], pp); cmx[comp[k]] = Vector3.Max(cmx[comp[k]], pp); }
                var bigIsland = new bool[cnt.Count];
                for (int ci = 0; ci < cnt.Count; ci++)
                {
                    var ext = cmx[ci] - cmn[ci];
                    bigIsland[ci] = cnt[ci] > 300 && regions.Count > 1 && Mathf.Max(ext.x, Mathf.Max(ext.y, ext.z)) > 0.45f * maxDim;
                }
                // kokten uzak ucgenler (geyik boynuzu ucu): deriden uzakta yakin-deri atamasi guvenilmez, kokun bolgesinde kalir
                float farSq = (0.12f * maxDim) * (0.12f * maxDim);
                for (int k = 0; k < ntk; k++) if (!bigIsland[comp[k]] || pdist[k] > farSq) partR[sm][k] = partR[sm][rootK[comp[k]]];
                var splitId = new Dictionary<long, int>();
                var newCnt = new List<int>(cnt);
                for (int k = 0; k < ntk; k++)
                {
                    if (!bigIsland[comp[k]]) continue;
                    long key = ((long)comp[k] << 8) | (long)partR[sm][k];
                    int nid;
                    if (!splitId.TryGetValue(key, out nid)) { nid = newCnt.Count; newCnt.Add(0); splitId[key] = nid; }
                    newCnt[comp[k]]--; newCnt[nid]++; comp[k] = nid;
                }
                cnt = newCnt;
                partComp[sm] = comp; partCompN[sm] = cnt.ToArray();
            }
            RebuildAlive();
            aimAt = -10f; AimRegion = null;
            Ready = true;
        }

        static Vector4[] ReadUV(Mesh m, int ch)
        {
            var l = new List<Vector4>();
            m.GetUVs(ch, l);
            return l.Count == m.vertexCount && l.Count > 0 ? l.ToArray() : null;
        }

        void Weld()
        {
            var map = new Dictionary<Vector3Int, int>(rest.Length);
            wid = new int[rest.Length];
            for (int i = 0; i < rest.Length; i++)
            {
                var p = rest[i];
                var k = new Vector3Int(Mathf.RoundToInt(p.x * 1500f), Mathf.RoundToInt(p.y * 1500f), Mathf.RoundToInt(p.z * 1500f));
                int id;
                if (!map.TryGetValue(k, out id)) { id = map.Count; map[k] = id; }
                wid[i] = id;
            }
            // ayni konumdaki kopya koseler (dikis): wid -> koseler
            int nw = map.Count;
            wStart = new int[nw + 1];
            for (int i = 0; i < rest.Length; i++) wStart[wid[i] + 1]++;
            for (int i = 0; i < nw; i++) wStart[i + 1] += wStart[i];
            wList = new int[rest.Length];
            var fill = new int[nw];
            for (int i = 0; i < rest.Length; i++) wList[wStart[wid[i]] + fill[wid[i]]++] = i;
            edgeFirst.Clear(); edgeSecond.Clear();
            int nt = tris.Length / 3;
            for (int t = 0; t < nt; t++)
                for (int e = 0; e < 3; e++)
                {
                    ulong key = EdgeKey(wid[tris[3 * t + e]], wid[tris[3 * t + (e + 1) % 3]]);
                    if (!edgeFirst.ContainsKey(key)) edgeFirst[key] = t;
                    else if (!edgeSecond.ContainsKey(key)) edgeSecond[key] = t;
                }
            BuildNbr();
        }

        // kaynak-konum (wid) uzerinde dizi tabanli birlesim-bul (yol sikistirmali; sozluk zincirleri buyuk mesh'te O(n^2) oluyordu)
        int[] uf, ufStamp; int ufGen;
        void UFReset()
        {
            int nw = wStart.Length - 1;
            if (uf == null || uf.Length < nw) { uf = new int[nw]; ufStamp = new int[nw]; ufGen = 0; }
            ufGen++;
        }
        bool UFHas(int x) { return ufStamp[x] == ufGen; }
        int UF(int x)
        {
            if (ufStamp[x] != ufGen) { ufStamp[x] = ufGen; uf[x] = x; return x; }
            int r = x;
            while (uf[r] != r) r = uf[r];
            while (uf[x] != r) { int nx = uf[x]; uf[x] = r; x = nx; }
            return r;
        }
        void UFUnion(int a, int b) { int ra = UF(a), rb = UF(b); if (ra != rb) uf[ra] = rb; }

        /// <summary>Kenar komsulugu bir kez diziye cozulur (editor Mono'sunda sozluk aramasi ~1us; kesim basina 100k+ arama oluyordu).</summary>
        void BuildNbr()
        {
            int nt = tris.Length / 3;
            nbr = new int[3 * nt];
            for (int t = 0; t < nt; t++)
                for (int e = 0; e < 3; e++) nbr[3 * t + e] = Neighbor(t, tris[3 * t + e], tris[3 * t + (e + 1) % 3]);
        }

        static ulong EdgeKey(int a, int b)
        {
            return a < b ? ((ulong)(uint)a << 32) | (uint)b : ((ulong)(uint)b << 32) | (uint)a;
        }

        int Neighbor(int t, int a, int b)
        {
            ulong key = EdgeKey(wid[a], wid[b]);
            int f;
            if (!edgeFirst.TryGetValue(key, out f)) return -1;
            if (f != t) return f;
            int s;
            return edgeSecond.TryGetValue(key, out s) ? s : -1;
        }

        static Transform FindDeep(Transform t, string n)
        {
            if (t.name == n) return t;
            for (int i = 0; i < t.childCount; i++) { var r = FindDeep(t.GetChild(i), n); if (r != null) return r; }
            return null;
        }

        void BuildRegions()
        {
            regions.Clear();
            regions.Add(new Region { Id = 0, Kind = Kind.Torso, Name = "gövde" });
            int nt = tris.Length / 3;
            vReg = new int[rest.Length];
            tReg = new int[nt];
            if (skinned)
            {
                var roots = new Dictionary<Transform, int>();
                Add(roots, "UpperArm_L", Kind.Leg, "ön bacağı");
                Add(roots, "UpperArm_R", Kind.Leg, "ön bacağı");
                Add(roots, "Thigh_L", Kind.Leg, "arka bacağı");
                Add(roots, "Thigh_R", Kind.Leg, "arka bacağı");
                Add(roots, "Neck1", Kind.Head, "başı");
                Add(roots, "Tail1", Kind.Tail, "kuyruğu");
                bw = srcMesh.boneWeights;
                var bones = smr.bones;
                var boneReg = new int[bones.Length];
                for (int i = 0; i < bones.Length; i++)
                {
                    var t = bones[i];
                    while (t != null && t != transform)
                    {
                        int id;
                        if (roots.TryGetValue(t, out id)) { boneReg[i] = id; break; }
                        t = t.parent;
                    }
                }
                for (int v = 0; v < rest.Length; v++) vReg[v] = boneReg[Mathf.Clamp(bw[v].boneIndex0, 0, bones.Length - 1)];
                for (int t = 0; t < nt; t++)
                {
                    int a = vReg[tris[3 * t]], b = vReg[tris[3 * t + 1]], d = vReg[tris[3 * t + 2]];
                    tReg[t] = (a == b || a == d) ? a : (b == d ? b : a);
                    regions[tReg[t]].Tris++;
                    regions[tReg[t]].AreaPow += triArea[t];
                }
                PlaneRegions(bones);
                // cok kucuk bolgeleri govdeye kat
                for (int r = 1; r < regions.Count; r++)
                    if (regions[r].Tris < 40) { regions[r].Cut = true; regions[r].Tris = 0; }
                for (int t = 0; t < nt; t++) if (regions[tReg[t]].Cut) tReg[t] = 0;
                for (int r = 1; r < regions.Count; r++) regions[r].Cut = false;
                // bolge alanlarini yeniden say
                for (int r = 0; r < regions.Count; r++) { regions[r].AreaPow = 0; regions[r].Tris = 0; }
                for (int t = 0; t < nt; t++) { regions[tReg[t]].AreaPow += triArea[t]; regions[tReg[t]].Tris++; }
                regions.RemoveAll(r => r.Id != 0 && r.Tris == 0);
            }
            else
            {
                regions[0].Tris = nt;
                for (int t = 0; t < nt; t++) regions[0].AreaPow += triArea[t];
            }
            // alan^1.5 ~ hacim; kutleyi paylastir
            float sum = 0f;
            foreach (var r in regions)
            {
                // alan^1.5 ~ hacim; kuyruk/bas ince-uzun oldugundan alan abartir: duzeltme katsayisi
                float k = r.Kind == Kind.Tail ? 0.3f : (r.Kind == Kind.Head ? 0.6f : (r.Kind == Kind.Torso ? 1.5f : 1f));
                r.AreaPow = Mathf.Pow(r.AreaPow, 1.5f) * k; sum += r.AreaPow;
            }
            foreach (var r in regions) r.Mass = carcass.WeightKg * r.AreaPow / Mathf.Max(1e-6f, sum);
            AnatomicalShares();
        }

        /// <summary>Alan^1.5 ince bacaklari ac birakir (Entelodon bacagi 3 kg cikiyordu). Gercekci paylar: dort ayakli bacak
        /// govdenin %8-12'si (tasinabilir parca, ChunkKg ile sinirli), bas %5-10, kuyruk %0.5-3; iki ayaklida (on uzuv cok
        /// ince) arka bacak %10-16, kol en cok %3. Kalan govdeye.</summary>
        void AnatomicalShares()
        {
            float W = carcass.WeightKg;
            if (W <= 0f || regions.Count < 2) return;
            float cap = ChunkKg();
            Region torso = null; var front = new List<Region>(); var hind = new List<Region>();
            foreach (var r in regions)
            {
                if (r.Kind == Kind.Torso) torso = r;
                else if (r.Kind == Kind.Leg) { if (r.Root != null && r.Root.name.StartsWith("Thigh")) hind.Add(r); else front.Add(r); }
            }
            if (torso == null) return;
            float fA = 0f, hA = 0f;
            foreach (var r in front) fA = Mathf.Max(fA, r.Mass);
            foreach (var r in hind) hA = Mathf.Max(hA, r.Mass);
            bool biped = hind.Count > 0 && (front.Count == 0 || fA < hA * 0.3f);
            float others = 0f;
            foreach (var r in regions)
            {
                if (r == torso) continue;
                float sh = r.Mass / W, lo = 0f, hi = 1f;
                if (r.Kind == Kind.Leg)
                {
                    bool isHind = hind.Contains(r);
                    if (biped) { if (isHind) { lo = 0.10f; hi = 0.16f; } else { lo = 0.002f; hi = 0.03f; } }
                    else { lo = 0.08f; hi = 0.12f; }
                }
                else if (r.Kind == Kind.Head) { lo = 0.05f; hi = 0.10f; }
                else if (r.Kind == Kind.Tail) { lo = 0.005f; hi = 0.03f; }
                float m = Mathf.Clamp(sh, lo, hi) * W;
                if (r.Kind == Kind.Leg) m = Mathf.Min(m, cap);
                r.Mass = m; others += m;
            }
            // govde en az %35 kalsin
            if (others > W * 0.65f) { float k = W * 0.65f / others; foreach (var r in regions) if (r != torso) r.Mass *= k; others = W * 0.65f; }
            torso.Mass = W - others;
        }

        /// <summary>Uzuv sinirini kemik agirligi yerine kesim duzlemiyle belirler: kok kemik (omuz/kalca/boyun/kuyruk koku) ekseni
        /// boyunca bir noktada eksene dik duzlem; duzlemin uzuv tarafinda ve uzuv silindiri icindeki ucgenler uzuvdur. Kesit agzi
        /// boylece tek, neredeyse duzlemsel bir halka olur (agirlik sinirlari omuzu capraz kesip dev, egri kapaklar yapiyordu).
        /// Bagli olmayan adaciklar geri verilir. Bind pozunda (rest) calisir.</summary>
        void PlaneRegions(Transform[] bones)
        {
            var bp = srcMesh.bindposes;
            if (bp == null || bp.Length != bones.Length) return;
            int nt = tris.Length / 3;
            var cen = new Vector3[nt];
            for (int t = 0; t < nt; t++) cen[t] = (rest[tris[3 * t]] + rest[tris[3 * t + 1]] + rest[tris[3 * t + 2]]) / 3f;
            var lat = new List<float>();
            var stack = new Stack<int>();
            var seen = new bool[nt];
            var origReg = (int[])tReg.Clone();
            foreach (var r in regions)
            {
                if (r.Id == 0 || r.Root == null) continue;
                int ri = System.Array.IndexOf(bones, r.Root);
                if (ri < 0) continue;
                int ci = -1;
                for (int i = 0; i < bones.Length; i++) if (bones[i] != null && bones[i].parent == r.Root) { ci = i; break; }
                if (ci < 0) continue;
                Vector3 J = bp[ri].inverse.MultiplyPoint3x4(Vector3.zero), C = bp[ci].inverse.MultiplyPoint3x4(Vector3.zero);
                float L = (C - J).magnitude;
                if (L < 1e-4f) continue;
                Vector3 A = (C - J) / L;
                float f = r.Kind == Kind.Leg ? 0.5f : (r.Kind == Kind.Head ? 0.45f : 0.2f);
                Vector3 P = J + A * (f * L);
                // uzuv yaricapi: duzlem civarindaki uzuv koselerinin eksene uzakligi
                lat.Clear();
                for (int t = 0; t < nt; t++)
                {
                    if (tReg[t] != r.Id) continue;
                    Vector3 q = cen[t] - P; float d = Vector3.Dot(q, A);
                    if (Mathf.Abs(d) < 0.25f * L) lat.Add((q - A * d).magnitude);
                }
                if (lat.Count < 8) continue;
                lat.Sort();
                float R = lat[(int)(lat.Count * 0.75f)] * 1.1f;
                for (int v = 0; v < rest.Length; v++)
                {
                    if (vReg[v] != r.Id && vReg[v] != 0) continue;
                    Vector3 q = rest[v] - P; float d = Vector3.Dot(q, A);
                    if (vReg[v] == r.Id) { if (d <= 0f || (d < 0.6f * L && (q - A * d).sqrMagnitude > 2.25f * R * R)) vReg[v] = 0; }
                    else if (d > 0f && (q - A * d).sqrMagnitude < R * R) vReg[v] = r.Id;
                }
                int changed = 0;
                for (int t = 0; t < nt; t++)
                {
                    int g = tReg[t];
                    if (g != r.Id && g != 0) continue;
                    Vector3 q = cen[t] - P; float d = Vector3.Dot(q, A);
                    // kesim duzlemi civarinda uzuvdan cok uzak (kil etegi, deri kanadi) -> govdede kalir
                    if (g == r.Id) { if (d <= 0f || (d < 0.6f * L && (q - A * d).sqrMagnitude > 2.25f * R * R)) { tReg[t] = 0; changed++; } }
                    else if (d > 0f && (q - A * d).sqrMagnitude < R * R) { tReg[t] = r.Id; changed++; }
                }
                // silindirle govdeden alinmis ama uzuva bagli olmayan parcalar (karin yamasi vb.) govdeye geri;
                // ayri kabuk olarak modellenmis tirnak/parmaklar (kemik agirligi zaten uzuv) uzuvda kalir
                System.Array.Clear(seen, 0, nt);
                var compL = new List<int>();
                for (int s0 = 0; s0 < nt; s0++)
                {
                    if (seen[s0] || tReg[s0] != r.Id) continue;
                    compL.Clear(); stack.Clear(); stack.Push(s0); seen[s0] = true;
                    bool orig = false;
                    while (stack.Count > 0)
                    {
                        int t = stack.Pop(); compL.Add(t);
                        if (origReg[t] == r.Id) orig = true;
                        for (int e = 0; e < 3; e++) { int o = nbr[3 * t + e]; if (o >= 0 && !seen[o] && tReg[o] == r.Id) { seen[o] = true; stack.Push(o); } }
                    }
                    if (!orig) foreach (int t in compL) tReg[t] = 0;
                }
            }
            // govdede kalan kucuk adaciklar (uzuv icinde) -> komsu uzuv
            System.Array.Clear(seen, 0, nt);
            var comp = new List<int>();
            for (int s = 0; s < nt; s++)
            {
                if (seen[s] || tReg[s] != 0) continue;
                comp.Clear(); stack.Clear(); stack.Push(s); seen[s] = true;
                int border = -1;
                while (stack.Count > 0)
                {
                    int t = stack.Pop(); comp.Add(t);
                    for (int e = 0; e < 3; e++)
                    {
                        int o = nbr[3 * t + e];
                        if (o < 0) continue;
                        if (tReg[o] != 0) { border = tReg[o]; continue; }
                        if (!seen[o]) { seen[o] = true; stack.Push(o); }
                    }
                }
                if (comp.Count < nt / 40 && border > 0) foreach (int t in comp) tReg[t] = border;
            }
            foreach (var r in regions) r.Tris = 0;
            for (int t = 0; t < nt; t++) { var rg = regions.Find(x => x.Id == tReg[t]); if (rg != null) rg.Tris++; }
            // koselerin bolgesi (alt mesh parcalari icin): ucgenlerinden
            for (int t = 0; t < nt; t++) for (int k = 0; k < 3; k++) vReg[tris[3 * t + k]] = tReg[t];
        }

        void Add(Dictionary<Transform, int> roots, string bone, Kind kind, string nm)
        {
            var t = FindDeep(transform, bone);
            if (t == null) return;
            var r = new Region { Id = regions.Count, Kind = kind, Name = nm, Root = t };
            regions.Add(r);
            roots[t] = r.Id;
        }

        void RebuildAlive()
        {
            System.Array.Clear(vAlive, 0, vAlive.Length);
            int nt = tris.Length / 3;
            var list = new List<int>();
            torsoAreaAlive = 0f;
            for (int t = 0; t < nt; t++)
            {
                if (dead[t]) continue;
                vAlive[tris[3 * t]] = vAlive[tris[3 * t + 1]] = vAlive[tris[3 * t + 2]] = true;
                if (tReg[t] == 0) { list.Add(t); torsoAreaAlive += triArea[t]; }
            }
            // govde ana ekseni (guc iterasyonu)
            Vector3 c = Vector3.zero; int n = 0;
            foreach (int t in list) { c += rest[tris[3 * t]]; n++; }
            if (n == 0) { torsoOrder = new int[0]; torsoProj = new float[0]; torsoCum = new float[1]; obsLo = obsHi = new float[0]; return; }
            c /= n;
            Vector3 a = new Vector3(0.3f, 0.2f, 1f).normalized;
            int step = Mathf.Max(1, n / 4000);
            for (int it = 0; it < 6; it++)
            {
                Vector3 nx = Vector3.zero;
                for (int i = 0; i < n; i += step)
                {
                    Vector3 d = rest[tris[3 * list[i]]] - c;
                    nx += d * Vector3.Dot(d, a);
                }
                if (nx.sqrMagnitude < 1e-12f) break;
                a = nx.normalized;
            }
            axis = a;
            var proj = new float[n];
            var ord = new int[n];
            for (int i = 0; i < n; i++)
            {
                int t = list[i];
                Vector3 m = (rest[tris[3 * t]] + rest[tris[3 * t + 1]] + rest[tris[3 * t + 2]]) / 3f;
                proj[i] = Vector3.Dot(m, axis);
                ord[i] = t;
            }
            System.Array.Sort(proj, ord);
            torsoProj = proj; torsoOrder = ord;
            torsoCum = new float[n + 1];
            for (int i = 0; i < n; i++) torsoCum[i + 1] = torsoCum[i] + triArea[ord[i]];
            BuildObstacles(list);
        }

        /// <summary>Engeller: govdede onceki kesit agizlari ve kesilmemis uzuv baglantilari. Her birinin cevresindeki govde
        /// ucgenlerinin eksen uzerindeki araligi; dilim siniri bu araliklarin icine dusmez (dilim ya agzi tamamen alir ya hic
        /// degmez) -> yeni kesit temiz, duzlemsel tek halka olur, eski agizla birlesip egri bir dongu olusturmaz.</summary>
        void BuildObstacles(List<int> torsoT)
        {
            UFReset();
            bool any = false;
            bool open = !converted && !skinned;
            foreach (int t in torsoT)
                for (int e = 0; e < 3; e++)
                {
                    int a = tris[3 * t + e], b = tris[3 * t + (e + 1) % 3];
                    int o = nbr[3 * t + e];
                    bool rim = o < 0 ? open : (dead[o] || tReg[o] != 0);
                    if (!rim) continue;
                    UFUnion(wid[a], wid[b]);
                    any = true;
                }
            var lo = new Dictionary<int, float>(); var hi = new Dictionary<int, float>();
            if (any)
                foreach (int t in torsoT)
                {
                    float p = Vector3.Dot(rest[tris[3 * t]] + rest[tris[3 * t + 1]] + rest[tris[3 * t + 2]], axis) / 3f;
                    for (int k = 0; k < 3; k++)
                    {
                        int w = wid[tris[3 * t + k]];
                        if (!UFHas(w)) continue;
                        int r = UF(w); float v;
                        lo[r] = lo.TryGetValue(r, out v) ? Mathf.Min(v, p) : p;
                        hi[r] = hi.TryGetValue(r, out v) ? Mathf.Max(v, p) : p;
                    }
                }
            var iv = new List<Vector2>();
            foreach (var kv in lo) iv.Add(new Vector2(kv.Value, hi[kv.Key]));
            iv.Sort((x, y) => x.x.CompareTo(y.x));
            var merged = new List<Vector2>();
            foreach (var v in iv)
            {
                if (merged.Count > 0 && v.x <= merged[merged.Count - 1].y) { var m = merged[merged.Count - 1]; m.y = Mathf.Max(m.y, v.y); merged[merged.Count - 1] = m; }
                else merged.Add(v);
            }
            obsLo = new float[merged.Count]; obsHi = new float[merged.Count];
            for (int i = 0; i < merged.Count; i++) { obsLo[i] = merged[i].x; obsHi[i] = merged[i].y; }
        }

        static int LowerBound(float[] a, float x) { int l = 0, h = a.Length; while (l < h) { int m = (l + h) >> 1; if (a[m] < x) l = m + 1; else h = m; } return l; }
        static int UpperBound(float[] a, float x) { int l = 0, h = a.Length; while (l < h) { int m = (l + h) >> 1; if (a[m] <= x) l = m + 1; else h = m; } return l; }

        // ------------------------------------------------------------------ nisan

        void Bake(bool force)
        {
            if (!force && Time.time - bakedAt < 0.12f) return;
            bakedAt = Time.time;
            if (skinned)
            {
                if (bake == null) bake = new Mesh();
                smr.BakeMesh(bake, true);
                var bv = bake.vertices;
                var bn = bake.normals;
                var bt = wtan != null ? bake.tangents : null;
                Vector3 p = smr.transform.position; Quaternion q = smr.transform.rotation;
                for (int i = 0; i < wpos.Length; i++)
                {
                    wpos[i] = p + q * bv[i];
                    wnrm[i] = bn.Length > i ? q * bn[i] : Vector3.up;
                    if (wtan != null) { if (bt != null && bt.Length > i) { Vector3 t3 = q * new Vector3(bt[i].x, bt[i].y, bt[i].z); wtan[i] = new Vector4(t3.x, t3.y, t3.z, bt[i].w); } else wtan[i] = tan[i]; }
                }
            }
            else
            {
                var tr = meshT != null ? meshT : transform;
                for (int i = 0; i < wpos.Length; i++) { wpos[i] = tr.TransformPoint(rest[i]); wnrm[i] = tr.TransformDirection(restN[i]); if (wtan != null) { Vector3 t3 = tr.TransformDirection(new Vector3(tan[i].x, tan[i].y, tan[i].z)); wtan[i] = new Vector4(t3.x, t3.y, t3.z, tan[i].w); } }
            }
        }

        /// <summary>Nisangahin baktigi noktaya gore bolgeyi sec ve vurgula.</summary>
        public Region Aim(Vector3 worldPoint)
        {
            if (Busy) return AimRegion;
            if (Time.time - aimAt > 0.1f || (worldPoint - aimPoint).sqrMagnitude > 0.04f)
            {
                aimAt = Time.time;
                aimPoint = worldPoint;
                Bake(false);
                int best = -1; float bd = float.MaxValue;
                for (int i = 0; i < wpos.Length; i++)
                {
                    if (!vAlive[i]) continue;
                    float d = (wpos[i] - worldPoint).sqrMagnitude;
                    if (d < bd) { bd = d; best = i; }
                }
                AimVertex = best;
                AimRegion = null;
                if (best >= 0)
                {
                    int id = vReg[best];
                    var r = regions.Find(x => x.Id == id && !x.Cut) ?? regions[0];
                    AimRegion = r;
                    UpdateHighlight(r);
                    AimMass = r.Kind == Kind.Torso ? (hlExtraKg > 0f ? hlExtraKg : TorsoTarget(r)) : r.Mass;
                }
            }
            return AimRegion;
        }

        /// <summary>Kesim gozu icin: e noktasi lesin derisine minDist'ten yakin degil ve e'den tgt'ye bakis lesin baska bir yerinden
        /// (govde, boynuz, bacak) gecmiyor. Disbukey carpisma kabugu yerine gercek koseler (kabuk boyun cukurunu da kaplar).</summary>
        public bool EyeClear(Vector3 e, Vector3 tgt, float minDist)
        {
            if (wpos == null || tris == null || dead == null) return true;
            Vector3 d = tgt - e; float L = d.magnitude; if (L < 1e-3f) return false; d /= L;
            float segL = L - 0.1f, md2 = minDist * minDist;
            for (int t = 0; t < dead.Length; t++)
            {
                if (dead[t]) continue;
                Vector3 a = wpos[tris[3 * t]], b = wpos[tris[3 * t + 1]], c = wpos[tris[3 * t + 2]];
                Vector3 cc = (a + b + c) * (1f / 3f);
                float r2 = Mathf.Max((a - cc).sqrMagnitude, Mathf.Max((b - cc).sqrMagnitude, (c - cc).sqrMagnitude)), rad = Mathf.Sqrt(r2);
                Vector3 ec = cc - e; float ec2 = ec.sqrMagnitude, lim = rad + minDist;
                if (ec2 < lim * lim && (ClosestOnTri(e, a, b, c) - e).sqrMagnitude < md2) return false;
                float s = Vector3.Dot(ec, d);
                if (segL > 0f && s > -rad && s < segL + rad && ec2 - s * s < r2 && SegHitsTri(e, d, segL, a, b, c)) return false;
            }
            return true;
        }

        static Vector3 ClosestOnTri(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 ab = b - a, ac = c - a, ap = p - a;
            float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
            if (d1 <= 0f && d2 <= 0f) return a;
            Vector3 bp = p - b; float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
            if (d3 >= 0f && d4 <= d3) return b;
            float vc = d1 * d4 - d3 * d2;
            if (vc <= 0f && d1 >= 0f && d3 <= 0f) return a + ab * (d1 / (d1 - d3));
            Vector3 cp = p - c; float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
            if (d6 >= 0f && d5 <= d6) return c;
            float vb = d5 * d2 - d1 * d6;
            if (vb <= 0f && d2 >= 0f && d6 <= 0f) return a + ac * (d2 / (d2 - d6));
            float va = d3 * d6 - d5 * d4;
            if (va <= 0f && (d4 - d3) >= 0f && (d5 - d6) >= 0f) return b + (c - b) * ((d4 - d3) / ((d4 - d3) + (d5 - d6)));
            float den = 1f / (va + vb + vc);
            return a + ab * (vb * den) + ac * (vc * den);
        }

        static bool SegHitsTri(Vector3 o, Vector3 d, float len, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 e1 = b - a, e2 = c - a, pv = Vector3.Cross(d, e2);
            float det = Vector3.Dot(e1, pv); if (det > -1e-9f && det < 1e-9f) return false;
            float inv = 1f / det; Vector3 tv = o - a;
            float u = Vector3.Dot(tv, pv) * inv; if (u < 0f || u > 1f) return false;
            Vector3 qv = Vector3.Cross(tv, e1);
            float v = Vector3.Dot(d, qv) * inv; if (v < 0f || u + v > 1f) return false;
            float t = Vector3.Dot(e2, qv) * inv;
            return t > 0f && t < len;
        }

        int NearestAlive(Vector3 p, Region r)
        {
            int best = -1; float bd = float.MaxValue;
            for (int i = 0; i < wpos.Length; i++)
            {
                if (!vAlive[i]) continue;
                if (r != null && r.Kind != Kind.Torso && vReg[i] != r.Id) continue;
                if (r != null && r.Kind == Kind.Torso && vReg[i] != 0 && regions.Find(x => x.Id == vReg[i] && !x.Cut) != null) continue;
                float d = (wpos[i] - p).sqrMagnitude;
                if (d < bd) { bd = d; best = i; }
            }
            return best;
        }

        public void ClearAim()
        {
            AimRegion = null;
            if (hlSmr != null) hlSmr.enabled = false;
            if (hlMr != null) hlMr.enabled = false;
            hlKey = -999;
        }

        float TorsoTarget(Region torso)
        {
            float chunk = ChunkKg();
            if (torso.Mass <= chunk * 1.1f || torso.Mass - chunk < 40f) return torso.Mass;
            return chunk;
        }

        float ChunkKg()
        {
            float k = 400f;
            foreach (var p in PrimalPlayer.All) { var cr = p.GetComponent<PrimalCarry>(); if (cr != null) { k = cr.ChunkKg; break; } }
            return k;
        }

        /// <summary>Piyasa: bu bolgeden daha fazla kesilebilir mi (parca zaten tek parcaysa ve tasinabiliyorsa hayir).</summary>
        public bool CanCutNow(Region r)
        {
            if (r == null || Busy) return false;
            if (!skinned && !converted && r.Mass <= ChunkKg() * 1.25f) return false;
            if (r.Kind == Kind.Torso && TorsoBlocked)
            {
                BlockedHint();
                return false;
            }
            return true;
        }

        public const string TorsoBlockedHint = "Önce bacakları ve kafayı kes";
        static float hintAt = -10f;
        /// <summary>HUD ipucu (toast); her kare nisan alinirken yeniden patlamasin diye seyreltilir.</summary>
        static void BlockedHint()
        {
            if (Time.unscaledTime - hintAt < 2.6f) return;
            hintAt = Time.unscaledTime;
            PrimalHud.Hint(TorsoBlockedHint);
        }

        /// <summary>Kesim sirasi: govde ancak butun bacaklar ve bas(+boyun) ayrildiktan sonra kesilebilir (kuyruk istege bagli).
        /// Govde dilimi kesilmemis uzuvlari kendisiyle surukleyip tek kesimde les dagiliyordu.</summary>
        public bool TorsoBlocked
        {
            get
            {
                foreach (var o in regions)
                    if (!o.Cut && (o.Kind == Kind.Leg || o.Kind == Kind.Head)) return true;
                return false;
            }
        }

        /// <summary>Kesilmis bolgeye (bacak/bas/kuyruk) ait kemik mi (curume iskeleti bu kemikleri cizmez).</summary>
        public bool BoneRemoved(Transform bone)
        {
            for (var t = bone; t != null && t != transform; t = t.parent)
                foreach (var o in regions) if (o.Root == t) return o.Cut;
            return false;
        }

        /// <summary>Govdeden dilim alindi mi (kaburga/omurga iskeleti artik yerinde degil).</summary>
        public bool TorsoTouched { get; private set; }

        List<int> RegionTris(Region r)
        {
            var l = new List<int>();
            int nt = tris.Length / 3;
            for (int t = 0; t < nt; t++) if (!dead[t] && tReg[t] == r.Id) l.Add(t);
            return l;
        }

        List<int> Band(Region torso, int centerVertex, float targetKg)
        {
            var sel = new List<int>();
            int n = torsoOrder.Length;
            if (n == 0) return sel;
            if (targetKg >= torso.Mass - 1f) { for (int i = 0; i < n; i++) sel.Add(torsoOrder[i]); return sel; }
            float total = torsoCum[n];
            float target = total * Mathf.Clamp01(targetKg / Mathf.Max(1f, torso.Mass));
            var par = ParallelSlab(centerVertex, target);
            if (par != null) return par;
            float maxA = total * Mathf.Clamp01(ChunkKg() / Mathf.Max(1f, torso.Mass));     // uzatma tasima payini asmasin
            float span = Mathf.Max(1e-4f, torsoProj[n - 1] - torsoProj[0]);
            var pad = new float[obsLo.Length];
            for (int i = 0; i < pad.Length; i++) pad[i] = 0.2f * (obsHi[i] - obsLo[i]) + 0.03f * span;
            // dilim her zaman nisan alinan noktaya yakin UCTAN alinir (ortadan alinirsa govde havada duran iki parcaya bolunur)
            float p0 = Vector3.Dot(rest[centerVertex], axis);
            int k = Mathf.Clamp(LowerBound(torsoProj, p0), 0, n);
            bool fromLo = torsoCum[k] <= total * 0.5f;
            int a0, a1;
            if (fromLo)
            {
                int cnt = 1;
                while (cnt < n && torsoCum[cnt] < target) cnt++;
                float L = torsoProj[cnt - 1];
                for (int i = 0; i < obsLo.Length; i++)
                    if (L >= obsLo[i] - pad[i] && L <= obsHi[i] + pad[i])
                    {
                        // kesim duzlemi eski bir agzin yakinindan gecerse iki et yuzu arasinda ince deri kamasi kalir:
                        // agiz (+ pay) tamamen bir tarafta kalacak sekilde kisalt ya da (tasima payini asmadan) uzat
                        int shrink = LowerBound(torsoProj, obsLo[i] - pad[i]), extend = UpperBound(torsoProj, obsHi[i] + pad[i]);
                        if (torsoCum[shrink] >= 0.3f * target) cnt = shrink;
                        else if (torsoCum[extend] <= maxA) cnt = extend;
                        else if (torsoCum[shrink] >= 0.12f * target) cnt = shrink;
                        break;
                    }
                a0 = 0; a1 = Mathf.Max(1, cnt);
            }
            else
            {
                int s = n - 1;
                while (s > 0 && total - torsoCum[s] < target) s--;
                float L = torsoProj[s];
                for (int i = 0; i < obsLo.Length; i++)
                    if (L >= obsLo[i] - pad[i] && L <= obsHi[i] + pad[i])
                    {
                        int shrink = UpperBound(torsoProj, obsHi[i] + pad[i]), extend = LowerBound(torsoProj, obsLo[i] - pad[i]);
                        if (total - torsoCum[shrink] >= 0.3f * target) s = shrink;
                        else if (total - torsoCum[extend] <= maxA) s = extend;
                        else if (total - torsoCum[shrink] >= 0.12f * target) s = shrink;
                        break;
                    }
                a0 = Mathf.Min(s, n - 1); a1 = n;
            }
            for (int i = a0; i < a1; i++) sel.Add(torsoOrder[i]);
            return sel;
        }

        /// <summary>Govde dilimi + dilimin degdigi (kesilmemis) uzuvlar: uzuv havada asili kalmasin, dilimle birlikte gider.
        /// ownKg: dilimin gercek govde kutlesi (engel yuzunden hedeften biraz farkli olabilir).</summary>
        List<int> TorsoSel(Region torso, int centerVertex, float targetKg, List<Region> absorbed, out float ownKg)
        {
            var sel = Band(torso, centerVertex, targetKg);
            float a = 0f;
            foreach (int t in sel) a += triArea[t];
            ownKg = sel.Count >= torsoOrder.Length ? torso.Mass : torso.Mass * Mathf.Clamp01(a / Mathf.Max(1e-6f, torsoAreaAlive));
            if (sel.Count == 0) return sel;
            if (sel.Count >= torsoOrder.Length)
            {
                // tum govde: kalan (kesilmemis) kuyruk govdeyle tek parca gider (ayri ikinci parca firlamaz)
                foreach (var o in regions)
                {
                    if (o.Cut || o.Kind == Kind.Torso) continue;
                    var ot = RegionTris(o);
                    if (ot.Count == 0) continue;
                    absorbed.Add(o);
                    sel.AddRange(ot);
                }
                return sel;
            }
            foreach (int t in sel) selMark[t] = true;
            AbsorbSlivers(sel);
            var ids = new HashSet<int>();
            foreach (int t in sel)
                for (int e = 0; e < 3; e++)
                {
                    int o = nbr[3 * t + e];
                    if (o >= 0 && !dead[o] && !selMark[o] && tReg[o] != 0) ids.Add(tReg[o]);
                }
            foreach (int t in sel) selMark[t] = false;
            foreach (int id in ids)
            {
                var o = regions.Find(x => x.Id == id && !x.Cut);
                if (o == null) continue;
                absorbed.Add(o);
                sel.AddRange(RegionTris(o));
            }
            return sel;
        }

        /// <summary>Nisan alinan uc zaten acik bir agizsa (bas/kuyruk/onceki dilim kesilmis) yeni dilim o agzin duzlemine
        /// PARALEL alinir: govde ekseni boyunca dik kesim egik bir boyun agzini keser, iki et yuzu arasinda deri kamasi
        /// birakirdi. Agiz duzleminden iceri dogru, agiza bagli kalarak en yakin ucgenlerden baslayip hedef alana kadar buyur.</summary>
        List<int> ParallelSlab(int centerVertex, float targetArea)
        {
            int n = torsoOrder.Length;
            if (n < 16) return null;
            // agiz kenarlari (olu komsu) -> wid baglantisiyla kumeler
            var eA = new List<int>(); var eB = new List<int>(); var eT = new List<int>();
            foreach (int t in torsoOrder)
            {
                if (dead[t]) continue;
                for (int e = 0; e < 3; e++)
                {
                    int o = nbr[3 * t + e];
                    if (o < 0 || !dead[o]) continue;
                    eA.Add(tris[3 * t + e]); eB.Add(tris[3 * t + (e + 1) % 3]); eT.Add(t);
                }
            }
            if (eA.Count < 6) return null;
            UFReset();
            for (int i = 0; i < eA.Count; i++) UFUnion(wid[eA[i]], wid[eB[i]]);
            var cl = new Dictionary<int, int>();
            for (int i = 0; i < eA.Count; i++) { int r = UF(wid[eA[i]]), c; cl.TryGetValue(r, out c); cl[r] = c + 1; }
            float span = Mathf.Max(1e-4f, torsoProj[n - 1] - torsoProj[0]);
            float p0 = Vector3.Dot(rest[centerVertex], axis);
            int k0 = Mathf.Clamp(LowerBound(torsoProj, p0), 0, n);
            bool fromLo = torsoCum[k0] <= torsoCum[n] * 0.5f;
            int bestR = -1; float bestP = 0f;
            foreach (var kv in cl)
            {
                if (kv.Value < 6) continue;
                Vector3 c = Vector3.zero; int m = 0;
                for (int i = 0; i < eA.Count; i++) if (UF(wid[eA[i]]) == kv.Key) { c += rest[eA[i]]; m++; }
                float pc = Vector3.Dot(c / m, axis);
                bool atEnd = fromLo ? pc <= torsoProj[0] + 0.3f * span : pc >= torsoProj[n - 1] - 0.3f * span;
                if (!atEnd) continue;
                // uctaki EN BUYUK agiz (bas/kuyruk/onceki dilim; bacak agizlari daha kucuk) dilimin referans duzlemi olur
                if (bestR < 0 || kv.Value > bestP) { bestR = kv.Key; bestP = kv.Value; }
            }
            if (bestR < 0) return null;
            Vector3 C = Vector3.zero, N = Vector3.zero; int cnt = 0;
            for (int i = 0; i < eA.Count; i++) if (UF(wid[eA[i]]) == bestR) { C += rest[eA[i]]; cnt++; }
            C /= cnt;
            for (int i = 0; i < eA.Count; i++) if (UF(wid[eA[i]]) == bestR) N += Vector3.Cross(rest[eA[i]] - C, rest[eB[i]] - C);
            if (N.sqrMagnitude < 1e-12f) return null;
            N.Normalize();
            Vector3 G = Vector3.zero; float ga = 0f;
            foreach (int t in torsoOrder) { if (dead[t]) continue; G += (rest[tris[3 * t]] + rest[tris[3 * t + 1]] + rest[tris[3 * t + 2]]) * (triArea[t] / 3f); ga += triArea[t]; }
            if (ga <= 0f) return null;
            G /= ga;
            if (Vector3.Dot(N, G - C) < 0f) N = -N;
            // agizdan iceri, bagli buyume (en kucuk d once)
            var sel = new List<int>();
            var inQ = new HashSet<int>();
            var heap = new List<KeyValuePair<float, int>>();
            System.Action<int> push = t =>
            {
                if (inQ.Contains(t)) return;
                inQ.Add(t);
                float d = Vector3.Dot((rest[tris[3 * t]] + rest[tris[3 * t + 1]] + rest[tris[3 * t + 2]]) / 3f - C, N);
                heap.Add(new KeyValuePair<float, int>(d, t));
                int i = heap.Count - 1;
                while (i > 0) { int pi = (i - 1) >> 1; if (heap[pi].Key <= heap[i].Key) break; var tmp = heap[pi]; heap[pi] = heap[i]; heap[i] = tmp; i = pi; }
            };
            for (int i = 0; i < eA.Count; i++) if (UF(wid[eA[i]]) == bestR) push(eT[i]);
            float acc = 0f;
            while (heap.Count > 0 && acc < targetArea)
            {
                var top = heap[0];
                var last = heap[heap.Count - 1]; heap.RemoveAt(heap.Count - 1);
                if (heap.Count > 0)
                {
                    heap[0] = last; int i = 0;
                    while (true)
                    {
                        int l = 2 * i + 1, r = l + 1, sm = i;
                        if (l < heap.Count && heap[l].Key < heap[sm].Key) sm = l;
                        if (r < heap.Count && heap[r].Key < heap[sm].Key) sm = r;
                        if (sm == i) break;
                        var tmp = heap[sm]; heap[sm] = heap[i]; heap[i] = tmp; i = sm;
                    }
                }
                int t = top.Value;
                sel.Add(t); acc += triArea[t];
                for (int e = 0; e < 3; e++)
                {
                    int o = nbr[3 * t + e];
                    if (o < 0 || dead[o] || tReg[o] != 0) continue;
                    push(o);
                }
            }
            // tum govdeyi aldiysa (kucuk kalan govde) normal yol karar versin
            if (sel.Count == 0 || acc >= torsoCum[n] * 0.98f) return null;
            return sel;
        }

        /// <summary>Kesim sinirini yumusatir: secime iki+ kenariyla degen secilmemis ucgen (centik) eklenir, iki+ kenari
        /// disariya bakan secili ucgen (ince cikinti) birakilir. Sivri/centikli donguler kapakta ince koyu cizgiler ve
        /// yildiz bicimli kenar yapiyordu (kus bacagi-govde birlesimi). Baska kesilmemis uzuvlarin ucgenlerine dokunmaz.</summary>
        void SmoothSel(List<int> sel, Region r)
        {
            if (sel.Count < 8) return;
            foreach (int t in sel) selMark[t] = true;
            var add = new List<int>(); var rem = new List<int>();
            for (int it = 0; it < 3; it++)
            {
                add.Clear(); rem.Clear();
                foreach (int t in sel)
                {
                    int outE = 0;
                    for (int e = 0; e < 3; e++)
                    {
                        int o = nbr[3 * t + e];
                        if (o < 0 || dead[o]) continue;
                        if (!selMark[o]) { outE++; continue; }
                    }
                    if (outE >= 2) rem.Add(t);
                    for (int e = 0; e < 3; e++)
                    {
                        int o = nbr[3 * t + e];
                        if (o < 0 || dead[o] || selMark[o]) continue;
                        if (tReg[o] != 0 && tReg[o] != r.Id) continue;
                        int inE = 0;
                        for (int f = 0; f < 3; f++) { int q = nbr[3 * o + f]; if (q >= 0 && !dead[q] && selMark[q]) inE++; }
                        if (inE >= 2 && !add.Contains(o)) add.Add(o);
                    }
                }
                if (add.Count == 0 && rem.Count == 0) break;
                // kucuk bir parcanin hepsini eritmesin
                if (rem.Count > sel.Count / 4) rem.Clear();
                foreach (int t in rem) { selMark[t] = false; tReg[t] = 0; }   // geride kalan ucgen govdeye gecer
                foreach (int t in add) selMark[t] = true;
                sel.RemoveAll(t => !selMark[t]);
                sel.AddRange(add);
            }
            foreach (int t in sel) selMark[t] = false;
        }

        /// <summary>Dilim siniri eski bir agzin (kesilmis uzuv/bas) hemen yanindan gecerse iki et yuzu arasinda ince bir deri
        /// kamasi kalir. Butun koseleri eski agiz kenarinda ya da dilimin kenarinda olan (kalinligi tek ucgen) govde
        /// ucgenleri dilime katilir; birkac tur -> 2-3 ucgen genisligindeki seritler de gider. selMark set olmali.</summary>
        void AbsorbSlivers(List<int> sel)
        {
            int nw = wStart.Length - 1;
            var oldRim = new bool[nw];
            foreach (int t in torsoOrder)
            {
                if (dead[t] || selMark[t]) continue;
                for (int e = 0; e < 3; e++)
                {
                    int o = nbr[3 * t + e];
                    if (o >= 0 && !dead[o]) continue;
                    oldRim[wid[tris[3 * t + e]]] = true; oldRim[wid[tris[3 * t + (e + 1) % 3]]] = true;
                }
            }
            var selW = new bool[nw];
            foreach (int t in sel) for (int k = 0; k < 3; k++) selW[wid[tris[3 * t + k]]] = true;
            var add = new List<int>();
            for (int it = 0; it < 3; it++)
            {
                add.Clear();
                foreach (int t in torsoOrder)
                {
                    if (dead[t] || selMark[t] || tReg[t] != 0) continue;
                    int nOld = 0, nSel = 0, ok = 0;
                    for (int k = 0; k < 3; k++)
                    {
                        int w = wid[tris[3 * t + k]];
                        bool a = oldRim[w], b = selW[w];
                        if (a) nOld++; if (b) nSel++; if (a || b) ok++;
                    }
                    // hem eski agza hem dilime degen, butun koseleri bu iki sinirdan birinde olan ucgen = kama
                    if (ok == 3 && nOld > 0 && nSel > 0) add.Add(t);
                }
                if (add.Count == 0) break;
                foreach (int t in add) { selMark[t] = true; sel.Add(t); for (int k = 0; k < 3; k++) selW[wid[tris[3 * t + k]]] = true; }
            }
        }

        /// <summary>Parcayla birlikte gidecek alt mesh ucgenleri (goz, dis, kil tutamlari).</summary>
        List<int>[] PartsFor(Region r, List<int> sel, List<Region> absorbed)
        {
            if (partT == null) return null;
            var res = new List<int>[partT.Length];
            var ids = new HashSet<int>();
            bool slab = false, fromLo = false, toHi = false; float pmin = float.MaxValue, pmax = float.MinValue;
            if (r.Kind != Kind.Torso) ids.Add(r.Id);
            else
            {
                if (absorbed != null) foreach (var o in absorbed) ids.Add(o.Id);
                int torsoSel = 0;
                foreach (int t in sel)
                {
                    if (tReg[t] != 0) continue;
                    torsoSel++;
                    float p = Vector3.Dot(rest[tris[3 * t]] + rest[tris[3 * t + 1]] + rest[tris[3 * t + 2]], axis) / 3f;
                    pmin = Mathf.Min(pmin, p); pmax = Mathf.Max(pmax, p);
                }
                if (torsoSel >= torsoOrder.Length) ids.Add(0);
                else if (torsoSel > 0 && torsoProj.Length > 0)
                {
                    slab = true;
                    fromLo = pmin <= torsoProj[0] + 1e-4f;
                    toHi = pmax >= torsoProj[torsoProj.Length - 1] - 1e-4f;
                }
            }
            for (int sm = 0; sm < partT.Length; sm++)
            {
                if (partT[sm] == null) continue;
                var l = new List<int>();
                var pt = partT[sm];
                for (int k = 0; k < partR[sm].Length; k++)
                {
                    if (partDead[sm][k]) continue;
                    int id = partR[sm][k];
                    bool take = ids.Contains(id);
                    if (!take && slab && id == 0)
                    {
                        float p = Vector3.Dot(rest[pt[3 * k]] + rest[pt[3 * k + 1]] + rest[pt[3 * k + 2]], axis) / 3f;
                        take = (fromLo || p >= pmin) && (toHi || p <= pmax);
                    }
                    if (take) l.Add(k);
                }
                res[sm] = l;
            }
            return res;
        }

        void UpdateHighlight(Region r)
        {
            if (hlMat == null) return;
            int key = r.Kind == Kind.Torso ? (r.Id * 100003 + AimVertex) : r.Id;
            if (key == hlKey) return;
            hlKey = key;
            hlExtraKg = 0f;
            List<int> sel;
            if (r.Kind == Kind.Torso)
            {
                var ab = new List<Region>();
                float own;
                sel = TorsoSel(r, AimVertex, TorsoTarget(r), ab, out own);
                hlExtraKg = own;
                foreach (var o in ab) hlExtraKg += o.Mass;
            }
            else sel = RegionTris(r);
            if (sel.Count == 0) { ClearAim(); return; }
            if (hlMesh == null)
            {
                hlMesh = Instantiate(srcMesh);
                hlMesh.name = "CutHighlight";
                hlMesh.subMeshCount = 1;
            }
            var hlIdx = new List<int>(sel.Count * 3);   // sel ucgen numarasi; mesh kose indeksi ister
            foreach (int t in sel) { hlIdx.Add(tris[3 * t]); hlIdx.Add(tris[3 * t + 1]); hlIdx.Add(tris[3 * t + 2]); }
            hlMesh.SetTriangles(hlIdx, 0, false);
            if (skinned)
            {
                if (hlSmr == null)
                {
                    var go = new GameObject("CutHighlight");
                    go.layer = smr.gameObject.layer;
                    go.transform.SetParent(smr.transform.parent, false);
                    go.transform.localPosition = smr.transform.localPosition;
                    go.transform.localRotation = smr.transform.localRotation;
                    go.transform.localScale = smr.transform.localScale;
                    hlSmr = go.AddComponent<SkinnedMeshRenderer>();
                    hlSmr.sharedMesh = hlMesh;
                    hlSmr.bones = smr.bones;
                    hlSmr.rootBone = smr.rootBone;
                    hlSmr.localBounds = smr.localBounds;
                    hlSmr.updateWhenOffscreen = false;
                    hlSmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    hlSmr.receiveShadows = false;
                    hlSmr.sharedMaterial = hlMat;
                }
                hlSmr.enabled = true;
            }
            else
            {
                if (hlMr == null)
                {
                    var go = new GameObject("CutHighlight");
                    go.layer = meshT.gameObject.layer;
                    go.transform.SetParent(meshT, false);
                    hlMf = go.AddComponent<MeshFilter>();
                    hlMf.sharedMesh = hlMesh;
                    hlMr = go.AddComponent<MeshRenderer>();
                    hlMr.sharedMaterial = hlMat;
                    hlMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    hlMr.receiveShadows = false;
                }
                hlMr.enabled = true;
            }
        }

        // ------------------------------------------------------------------ kesim efektleri (carry cagirir)

        public static void Hack(Vector3 p, Vector3 n, int index, float k)
        {
            PrimalSfx.Play(PrimalSfx.Id.Flesh, p, 0.7f, Random.Range(0.7f, 1.1f));
            if ((index & 1) == 0) PrimalSfx.Play(PrimalSfx.Id.Thud, p, 0.35f, Random.Range(1.4f, 1.9f));
            Vector3 up = Vector3.Lerp(n, Vector3.up, 0.5f).normalized;
            PrimalFx.Chunks(p, up, Blood, 10 + (int)(8 * k), 0.05f, 3.6f, 0.45f, 0.9f);
            PrimalFx.Burst(p, n, Blood, 7, 0.09f, 1.8f, 0.5f, 0.45f);
            PrimalFeel.Shake(0.06f + 0.05f * k);
        }

        /// <summary>"Fisik": darbeden sonra kisa araliklarla kanin firlamasi.</summary>
        public static void Spurt(Vector3 p, Vector3 n, float k)
        {
            Vector3 d = Vector3.Lerp(n, Vector3.up, 0.65f).normalized;
            PrimalFx.Chunks(p, d, Blood, 4, 0.04f, 4.2f + 2f * k, 0.18f, 0.85f);
            PrimalFx.Burst(p, d, Blood, 2, 0.06f, 2.4f, 0.2f, 0.35f);
        }

        // ------------------------------------------------------------------ kesim

        /// <summary>Parca etiketi: "Ön bacak · 820 kg".</summary>
        public static string ShortName(Region r, float kg)
        {
            string s;
            switch (r.Kind)
            {
                case Kind.Leg: s = r.Root != null && r.Root.name.StartsWith("Thigh") ? "Arka bacak" : "Ön bacak"; break;
                case Kind.Head: s = "Baş"; break;
                case Kind.Tail: s = "Kuyruk"; break;
                default: s = "Et parçası"; break;
            }
            return s + "  ·  " + Mathf.RoundToInt(kg) + " kg";
        }

        public static string CutVerb(Region r)
        {
            switch (r.Kind)
            {
                case Kind.Leg: return "Bacağı kes";
                case Kind.Head: return "Başı kes";
                case Kind.Tail: return "Kuyruğu kes";
                default: return "Gövdeden parça kes";
            }
        }

        /// <summary>Aim ile secilmis bolgeyi kes. Olusan parcalari dondurur.</summary>
        public List<PrimalCarcass> Cut(Region r, Vector3 hitPoint)
        {
            var made = new List<PrimalCarcass>();
            if (!Ready || r == null || r.Cut) return made;
            // Kesim sirasi: once bacaklar ve bas ayri ayri, govde en son (kuyruk istege bagli). Eskiden govde dilimi degdigi
            // uzuvlari once kendi parcalari olarak koparip (tek kesimde 3-4 parca) les "dagiliyordu".
            if (r.Kind == Kind.Torso && TorsoBlocked) { BlockedHint(); return made; }
            // Bir kesim = tek parca (yalnizca hedeflenen bolge; kuyruk degerse dilimle birlikte gider)
            made.AddRange(CutOne(r, hitPoint));
            return made;
        }

        List<PrimalCarcass> CutOne(Region r, Vector3 hitPoint)
        {
            var made = new List<PrimalCarcass>();
            if (!Ready || r == null || r.Cut) return made;
            // ilk kesim: skinli ragdoll -> tek parca statik les (kemik esnemesi, uyumsuz kapak, ic goruntu olmaz)
            profSw.Reset(); profSw.Start(); profLog = ""; profLast = 0;
            if (skinned) ConvertToStatic();
            Prof("convert");
            Bake(true);
            Prof("bake");
            AimVertex = NearestAlive(hitPoint, r);
            if (AimVertex < 0) return made;

            float totalKg = carcass.WeightKg;
            var absorbed = new List<Region>();
            List<int> sel;
            float kg, ownKg;
            if (r.Kind == Kind.Torso)
            {
                sel = TorsoSel(r, AimVertex, TorsoTarget(r), absorbed, out ownKg);
            }
            else { sel = RegionTris(r); ownKg = r.Mass; }
            if (sel.Count == 0) return made;
            SmoothSel(sel, r);
            if (sel.Count == 0) return made;
            // kesimden sonra lesten kopuk kalacak adaciklar (ince serit, kucuk govde parcasi) parcayla gider:
            // havada asili kalan / "dagilan" kalintilar olmaz, bir kesim tek parca uretir
            float islandKg = AbsorbIslands(sel);
            kg = ownKg + islandKg;
            foreach (var o in absorbed) kg += o.Mass;
            if (r.Kind == Kind.Torso) TorsoTouched = true;
            var parts = PartsFor(r, sel, absorbed);

            Vector3 vel = Vector3.zero;
            Transform velT = r.Root != null ? r.Root : transform;
            var vrb = velT.GetComponent<Rigidbody>();
            if (vrb == null) vrb = GetComponent<Rigidbody>();
            if (vrb == null) vrb = GetComponentInChildren<Rigidbody>();
            if (vrb != null) vel = vrb.linearVelocity;

            bool openEdges = !converted;
            int value = Mathf.Max(1, Mathf.RoundToInt(carcass.Value * Mathf.Clamp01(kg / Mathf.Max(1f, totalKg))));
            string nm = carcass.BaseName + " " + r.Name;
            if (r.Kind == Kind.Torso) nm = carcass.BaseName + " et parçası";
            Prof("select");
            var loops = Boundary(sel, openEdges);
            var planes = FlattenRim(loops);
            CleanNearRim(sel, planes, loops, parts);
            Prof("rim");
            var piece = BuildPiece(sel, loops, parts, kg, value, nm, vel, r.Kind == Kind.Torso && absorbed.Count == 0 ? pieceKind : r.Kind, ShortName(r, kg));
            Prof("piece");
            if (piece != null) made.Add(piece);

            cutNo++;
            foreach (int t in sel) { dead[t] = true; deadAt[t] = cutNo; }
            KillParts(parts);
            r.Mass -= ownKg;
            foreach (var o in absorbed) { o.Mass = 0f; o.Cut = true; }
            carcass.WeightKg = Mathf.Max(1f, totalKg - kg);
            carcass.Value = Mathf.Max(0, carcass.Value - value);

            if (r.Kind != Kind.Torso) r.Cut = true;
            else if (RegionTris(r).Count == 0) r.Cut = true;

            if (converted)
            {
                RebuildAlive();
                Prof("alive");
                hlKey = -999;
                if (regions[0].Cut || regions[0].Mass < 8f)
                {
                    // govde bitti: geri kalan bolgeleri de ayir, les kaldirilir
                    foreach (var o in regions)
                    {
                        if (o.Cut || o.Kind == Kind.Torso) continue;
                        var sel2 = RegionTris(o);
                        if (sel2.Count == 0) continue;
                        float k2 = o.Mass;
                        int v2 = Mathf.Max(1, Mathf.RoundToInt(carcass.Value * Mathf.Clamp01(k2 / Mathf.Max(1f, carcass.WeightKg))));
                        var parts2 = PartsFor(o, sel2, null);
                        var loops2 = Boundary(sel2, false);
                        CleanNearRim(sel2, FlattenRim(loops2), loops2, parts2);
                        var p2 = BuildPiece(sel2, loops2, parts2, k2, v2, carcass.BaseName + " " + o.Name, vel, o.Kind, ShortName(o, k2));
                        if (p2 != null) made.Add(p2);
                        foreach (int t in sel2) dead[t] = true;
                        KillParts(parts2);
                        o.Cut = true;
                        carcass.WeightKg = Mathf.Max(1f, carcass.WeightKg - k2);
                    }
                    Finish();
                }
                else RebuildConverted();
                Prof("rebuild");
                carcass.RefreshBodies();
            }
            else
            {
                RebuildStatic();
                if (regions[0].Mass < 8f) Finish();
            }
            if (ProfileCuts) Debug.Log("[Butcher] " + profLog);
            return made;
        }

        /// <summary>Secim cikarilinca kalan lesten (ana bilesen) kopacak kucuk adaciklari secime katar. Baglanti kaynak konum
        /// (wid) uzerinden; kesimden ONCE zaten ayri olan kabuklar (tirnak, ayri modellenmis parca) dokunulmaz. Adaciklarin kutlesi
        /// ait olduklari bolgeden dusulur ve dondurulur.</summary>
        float AbsorbIslands(List<int> sel)
        {
            int nt = tris.Length / 3;
            if (sel.Count == 0 || sel.Count >= nt) return 0f;
            var inSel = new bool[nt];
            foreach (int t in sel) inSel[t] = true;
            // G0: kesimden once canli ucgenler
            UFReset();
            for (int t = 0; t < nt; t++)
            {
                if (dead[t]) continue;
                UFUnion(wid[tris[3 * t]], wid[tris[3 * t + 1]]); UFUnion(wid[tris[3 * t]], wid[tris[3 * t + 2]]);
            }
            var root0 = new int[nt];
            var area0 = new Dictionary<int, float>();
            for (int t = 0; t < nt; t++)
            {
                if (dead[t]) { root0[t] = -1; continue; }
                int rt = UF(wid[tris[3 * t]]); root0[t] = rt;
                float a; area0.TryGetValue(rt, out a); area0[rt] = a + triArea[t];
            }
            int main0 = -1; float best = -1f;
            foreach (var kv in area0) if (kv.Value > best) { best = kv.Value; main0 = kv.Key; }
            // secimin degdigi bilesen(ler): secim ana bilesende degilse dokunma
            bool touches = false;
            foreach (int t in sel) if (root0[t] == main0) { touches = true; break; }
            if (!touches) return 0f;
            // G1: kesimden sonra ana bilesenden kalanlar
            UFReset();
            for (int t = 0; t < nt; t++)
            {
                if (dead[t] || inSel[t] || root0[t] != main0) continue;
                UFUnion(wid[tris[3 * t]], wid[tris[3 * t + 1]]); UFUnion(wid[tris[3 * t]], wid[tris[3 * t + 2]]);
            }
            var area1 = new Dictionary<int, float>();
            var root1 = new int[nt];
            for (int t = 0; t < nt; t++)
            {
                root1[t] = -1;
                if (dead[t] || inSel[t] || root0[t] != main0) continue;
                int rt = UF(wid[tris[3 * t]]); root1[t] = rt;
                float a; area1.TryGetValue(rt, out a); area1[rt] = a + triArea[t];
            }
            if (area1.Count < 2) return 0f;
            int main1 = -1; best = -1f;
            foreach (var kv in area1) if (kv.Value > best) { best = kv.Value; main1 = kv.Key; }
            float lim = best * 0.3f;
            // bolge canli alanlari (kutle payi icin)
            var regA = new Dictionary<int, float>();
            for (int t = 0; t < nt; t++) { if (dead[t]) continue; float a; regA.TryGetValue(tReg[t], out a); regA[tReg[t]] = a + triArea[t]; }
            var take = new Dictionary<int, float>();
            int added = 0;
            for (int t = 0; t < nt; t++)
            {
                int r1 = root1[t];
                if (r1 < 0 || r1 == main1 || area1[r1] >= lim) continue;
                sel.Add(t); added++;
                float a; take.TryGetValue(tReg[t], out a); take[tReg[t]] = a + triArea[t];
            }
            float kg = 0f;
            foreach (var kv in take)
            {
                var rg = regions.Find(x => x.Id == kv.Key);
                float ra; regA.TryGetValue(kv.Key, out ra);
                if (rg == null || ra <= 0f) continue;
                float m = rg.Mass * Mathf.Clamp01(kv.Value / ra);
                rg.Mass -= m; kg += m;
            }
            if (added > 0 && ProfileCuts) Debug.Log("[Butcher] adacik: " + added + " ucgen, " + kg.ToString("F0") + " kg");
            return kg;
        }

        void KillParts(List<int>[] parts)
        {
            if (parts == null) return;
            for (int sm = 0; sm < parts.Length; sm++)
                if (parts[sm] != null) foreach (int k in parts[sm]) partDead[sm][k] = true;
        }

        void Finish()
        {
            if (hlSmr != null) Destroy(hlSmr.gameObject);
            Destroy(gameObject, 0.05f);
        }

        // ------------------------------------------------------------------ skinli -> statik donusum

        /// <summary>Olu hayvanin su anki pozu statik mesh'e pisirilir; ragdoll (eklem, kemik govdeleri) tek govde + convex kabuk olur.
        /// Bolge siniflamasi donusumden onceki kemik agirliklariyla yapilmisti (vReg/tReg aynen kalir, kose sirasi korunur).</summary>
        void ConvertToStatic()
        {
            Bake(true);
            meshT = smr.transform;
            var w2l = meshT.worldToLocalMatrix;
            for (int i = 0; i < rest.Length; i++)
            {
                rest[i] = w2l.MultiplyPoint3x4(wpos[i]);
                Vector3 n = w2l.MultiplyVector(wnrm[i]);
                restN[i] = n.sqrMagnitude > 1e-12f ? n.normalized : Vector3.up;
                if (tan != null)
                {
                    Vector3 t3 = w2l.MultiplyVector(new Vector3(wtan[i].x, wtan[i].y, wtan[i].z)).normalized;
                    tan[i] = new Vector4(t3.x, t3.y, t3.z, wtan[i].w);
                }
            }
            // dikis koseleri (ayni konumda kopya koseler, wid) tek noktaya: kemik agirliklari biraz farkli olan kopyalar pisirilen
            // pozda ayrisip deride ince catlaklar (arka plan gorunen yariklar) birakiyordu.
            for (int w = 0; w + 1 < wStart.Length; w++)
            {
                int a0 = wStart[w], a1 = wStart[w + 1];
                if (a1 - a0 < 2) continue;
                Vector3 m = Vector3.zero;
                for (int k = a0; k < a1; k++) m += rest[wList[k]];
                m /= a1 - a0;
                Vector3 mw = meshT.TransformPoint(m);
                for (int k = a0; k < a1; k++) { rest[wList[k]] = m; wpos[wList[k]] = mw; }
            }
            BuildSegments(w2l);
            var stat = Instantiate(srcMesh);
            stat.name = srcMesh.name + "_carcass";
            stat.vertices = rest;
            stat.normals = restN;
            if (tan != null) stat.tangents = tan;
            stat.boneWeights = new BoneWeight[0];
            stat.bindposes = new Matrix4x4[0];
            stat.RecalculateBounds();

            // ragdoll fizigini kaldir (sadece iskelet kemiklerindekiler; saplanmis mizraklar vb. dokunulmaz)
            var bones = new HashSet<Transform>(smr.bones);
            if (smr.rootBone != null) bones.Add(smr.rootBone);
            Vector3 vel = Vector3.zero; float msum = 0f;
            int colLayer = -1; PhysicsMaterial pm = null;
            var rbs = GetComponentsInChildren<Rigidbody>();
            foreach (var rb in rbs) if (bones.Contains(rb.transform)) { vel += rb.linearVelocity * rb.mass; msum += rb.mass; }
            foreach (var j in GetComponentsInChildren<Joint>()) if (bones.Contains(j.transform)) DestroyImmediate(j);
            foreach (var hz in GetComponentsInChildren<PrimalHitZone>()) if (bones.Contains(hz.transform)) DestroyImmediate(hz);
            foreach (var cl in GetComponentsInChildren<Collider>())
                if (bones.Contains(cl.transform))
                {
                    if (colLayer < 0) { colLayer = cl.gameObject.layer; pm = cl.sharedMaterial; }
                    DestroyImmediate(cl);
                }
            foreach (var rb in rbs) if (rb != null && bones.Contains(rb.transform)) DestroyImmediate(rb);
            var fall = GetComponent<PrimalBodyFall>();
            if (fall != null) Destroy(fall);

            // gorsel: SkinnedMeshRenderer -> MeshFilter + MeshRenderer (ayni malzemeler, kurk kabuklari dahil)
            var mats = smr.sharedMaterials;
            var mpb = new MaterialPropertyBlock();
            smr.GetPropertyBlock(mpb);
            var shadow = smr.shadowCastingMode; bool recv = smr.receiveShadows;
            var go = smr.gameObject;
            DestroyImmediate(smr);
            smr = null;
            if (hlSmr != null) Destroy(hlSmr.gameObject);
            hlSmr = null; hlMesh = null; hlKey = -999;
            mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = stat;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = mats;
            mr.shadowCastingMode = shadow;
            mr.receiveShadows = recv;
            mr.SetPropertyBlock(mpb);
            rend = mr;
            srcMesh = stat;
            var lod = GetComponent<PrimalFurLod>(); if (lod != null) lod.Retarget(mr);
            var fm = GetComponent<PrimalFurMotion>(); if (fm != null) fm.Retarget(mr);

            var body = gameObject.GetComponent<Rigidbody>();
            if (body == null) body = gameObject.AddComponent<Rigidbody>();
            body.mass = Mathf.Max(5f, carcass.WeightKg);
            body.linearDamping = 0.4f; body.angularDamping = 2f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.maxDepenetrationVelocity = 1.2f;
            body.solverIterations = 12;
            body.linearVelocity = msum > 0f ? vel / msum : Vector3.zero;
            var hg = new GameObject("CarcassHull");
            hg.layer = colLayer >= 0 ? colLayer : go.layer;
            hg.transform.SetParent(meshT, false);
            hullMc = hg.AddComponent<MeshCollider>();
            hullMc.convex = true;
            hullMc.sharedMaterial = pm;

            skinned = false;
            converted = true;
            RebuildAlive();
            UpdateHull();
            carcass.RefreshBodies();
        }

        /// <summary>Iskelet kemik parcalari (ebeveyn -> kemik) rest uzayinda; bolge = kemigin ait oldugu uzuv (kok kemige kadar ata).</summary>
        void BuildSegments(Matrix4x4 w2l)
        {
            var bs = smr.bones;
            var set = new HashSet<Transform>(bs);
            var la = new List<Vector3>(); var lb = new List<Vector3>(); var lr = new List<int>();
            foreach (var b in bs)
            {
                if (b == null || b.parent == null || !set.Contains(b.parent)) continue;
                Vector3 a = w2l.MultiplyPoint3x4(b.parent.position), c = w2l.MultiplyPoint3x4(b.position);
                if ((a - c).sqrMagnitude < 1e-4f) continue;
                int rid = 0;
                for (var t = b; t != null && t != transform && rid == 0; t = t.parent)
                    foreach (var rg in regions) if (rg.Root == t) { rid = rg.Id; break; }
                la.Add(a); lb.Add(c); lr.Add(rid);
            }
            segA = la.ToArray(); segB = lb.ToArray(); segR = lr.ToArray();
        }

        void UpdateHull()
        {
            if (hullMc == null) return;
            var pts = new List<Vector3>();
            for (int i = 0; i < rest.Length; i++) if (vAlive[i]) pts.Add(rest[i]);
            if (pts.Count < 4) return;
            var old = hullMc.sharedMesh;
            hullMc.sharedMesh = HullMesh(pts);
            if (old != null) Destroy(old);
        }

        // ------------------------------------------------------------------ sinir dongusu + kapak

        /// <summary>Age: kenarin karsisindaki agzin hangi kesimde acildigi (-1 acik kenar, int.MaxValue = bu kesimin ara yuzu).
        /// Reg: kenarin uzuv tarafi (govde-govde ise 0) -> kesitte hangi kemik aranacak.</summary>
        class Loop { public List<int> A = new List<int>(), B = new List<int>(), Age = new List<int>(), Reg = new List<int>(); }

        /// <summary>Secili ucgenlerin, secili olmayan komsuyla paylastigi kenarlar (ucgenin kendi yonunde a->b), bagli gruplara ayrilmis.
        /// includeOpen: komsusu hic olmayan (acik) kenarlar da sayilir (parca/dilim mesh'lerinde eski kesitler acik kenardir).</summary>
        List<Loop> Boundary(List<int> sel, bool includeOpen)
        {
            foreach (int t in sel) selMark[t] = true;
            var edges = new List<int[]>();
            foreach (int t in sel)
                for (int e = 0; e < 3; e++)
                {
                    int a = tris[3 * t + e], b = tris[3 * t + (e + 1) % 3];
                    int o = nbr[3 * t + e];
                    if (o < 0) { if (!includeOpen) continue; }
                    else if (selMark[o]) continue;
                    int rg = tReg[t] != 0 ? tReg[t] : (o >= 0 ? tReg[o] : 0);
                    edges.Add(new[] { a, b, o < 0 ? -1 : (dead[o] ? deadAt[o] : int.MaxValue), rg });
                }
            foreach (int t in sel) selMark[t] = false;

            UFReset();
            foreach (var e in edges) UFUnion(wid[e[0]], wid[e[1]]);
            var groups = new Dictionary<int, Loop>();
            foreach (var e in edges)
            {
                int g = UF(wid[e[0]]);
                Loop l;
                if (!groups.TryGetValue(g, out l)) { l = new Loop(); groups[g] = l; }
                l.A.Add(e[0]); l.B.Add(e[1]); l.Age.Add(e[2]); l.Reg.Add(e[3]);
            }
            return new List<Loop>(groups.Values);
        }

        /// <summary>Kurk kabugu shader'i kose alfasi 0.05'in ustundeyse kurk cikarmaz: kesit kenarinda kurk sifira iner,
        /// kabuk katmanlari kapagin disina testere disi gibi tasmaz (parlaklik etkisi ihmal edilir).</summary>
        const float RimAlpha = 0.08f;

        HashSet<int> RimWids(List<Loop> loops)
        {
            var h = new HashSet<int>(noFur);
            foreach (var l in loops) { foreach (int a in l.A) h.Add(wid[a]); foreach (int b in l.B) h.Add(wid[b]); }
            return h;
        }

        class CapBuf
        {
            public readonly List<Vector3> V = new List<Vector3>(), N = new List<Vector3>();
            public readonly List<Vector2> U = new List<Vector2>(), U1 = new List<Vector2>();
            public readonly List<Vector4> U2 = new List<Vector4>();
            public readonly List<int> T = new List<int>();
            /// <summary>Uzuv kesitlerindeki kemik: (konum, disari normal, yaricap) -> parcada cikan kemik ucu.</summary>
            public readonly List<Vector3> BoneP = new List<Vector3>(), BoneN = new List<Vector3>();
            public readonly List<float> BoneR = new List<float>();
            public readonly List<Kind> BoneK = new List<Kind>();
        }

        class CutPlane { public Vector3 C, N; public float R; }

        /// <summary>Dongu kenarlarini (a->b) sirali cokgen(ler)e cevirir (kaynak kose indeksleri).</summary>
        List<List<int>> Chains(Loop l)
        {
            var res = new List<List<int>>();
            int ne = l.A.Count;
            if (ne < 3) return res;
            var from = new Dictionary<int, List<int>>();
            for (int i = 0; i < ne; i++)
            {
                int k = wid[l.A[i]]; List<int> li;
                if (!from.TryGetValue(k, out li)) { li = new List<int>(2); from[k] = li; }
                li.Add(i);
            }
            var used = new bool[ne];
            for (int s = 0; s < ne; s++)
            {
                if (used[s]) continue;
                var poly = new List<int>();
                int e = s;
                while (e >= 0 && !used[e])
                {
                    used[e] = true;
                    poly.Add(e);
                    int nx = -1; List<int> li;
                    if (from.TryGetValue(wid[l.B[e]], out li)) foreach (int c in li) if (!used[c]) { nx = c; break; }
                    e = nx;
                }
                if (poly.Count >= 3) res.Add(poly);
            }
            return res;
        }

        /// <summary>Birlesik agiz: yeni kesim dilimi eski bir agzi kestiyse dongu L bicimli (iki duzlem) olur ve tek cokgen olarak
        /// temiz ucgenlenemez. Kenar yaslarina gore bolunur: en yeni kesimin kenarlari + kopru kirisleri = ana cokgen (main),
        /// eski agzin her kalan parcasi + ayni kopru = ayri cokgen (subs). Kopru iki tarafca ters yonde paylasilir (su gecirmez).</summary>
        void SplitChain(Loop l, List<int> ch, List<List<int>> subs, List<int> main)
        {
            int n = ch.Count;
            int maxL = int.MinValue;
            foreach (int e in ch) maxL = Mathf.Max(maxL, l.Age[e]);
            int start = -1;
            for (int i = 0; i < n; i++) if (l.Age[ch[i]] != l.Age[ch[(i + n - 1) % n]]) { start = i; break; }
            if (start < 0) { foreach (int e in ch) main.Add(l.A[e]); return; }
            int i0 = start, done = 0;
            while (done < n)
            {
                int lab = l.Age[ch[i0 % n]];
                int len = 0;
                while (len < n - done && l.Age[ch[(i0 + len) % n]] == lab) len++;
                if (lab == maxL) for (int j = 0; j < len; j++) main.Add(l.A[ch[(i0 + j) % n]]);
                else
                {
                    main.Add(l.A[ch[i0 % n]]);
                    if (len >= 2)
                    {
                        var sub = new List<int>(len + 1);
                        for (int j = 0; j < len; j++) sub.Add(l.A[ch[(i0 + j) % n]]);
                        sub.Add(l.B[ch[(i0 + len - 1) % n]]);
                        subs.Add(sub);
                    }
                }
                i0 += len; done += len;
            }
        }

        static int LoopRegion(Loop l)
        {
            var cnt = new Dictionary<int, int>();
            int best = 0, bc = 0;
            foreach (int r in l.Reg)
            {
                if (r == 0) continue;
                int c; cnt.TryGetValue(r, out c); c++; cnt[r] = c;
                if (c > bc) { bc = c; best = r; }
            }
            return best;
        }

        /// <summary>inside: govdenin icinde bir nokta (pos uzayinda); kapak normali ondan uzaga bakar.
        /// segM: kemik parcalarini (rest uzayi) pos uzayina tasiyan matris.</summary>
        void BuildCap(List<Loop> loops, Vector3[] pos, Vector3 offset, CapBuf cb, Vector3 inside, Matrix4x4 segM)
        {
            var subs = new List<List<int>>(); var main = new List<int>();
            foreach (var l in loops)
            {
                int rid = LoopRegion(l);
                Kind k = pieceKind;
                if (rid != 0) { var rg = regions.Find(x => x.Id == rid); if (rg != null) k = rg.Kind; }
                foreach (var ch in Chains(l))
                {
                    subs.Clear(); main.Clear();
                    SplitChain(l, ch, subs, main);
                    if (main.Count >= 3) EmitPoly(main, pos, offset, cb, inside, segM, rid, k);
                    foreach (var sp in subs) EmitPoly(sp, pos, offset, cb, inside, segM, rid, k);
                }
            }
        }

        const float CapLift = 0.002f;   // kapak kenardaki (duzlestirilmis) deri ucgenleriyle z-kavgasi yapmasin
        static readonly float[] RingS = { 1f, 0.93f, 0.8f, 0.58f, 0.3f };

        /// <summary>Kesit kapagi. Yildiz bicimli dongu (duzlestirilmis kesitlerin hemen hepsi): merkeze dogru es merkezli halkalar,
        /// hafif kubbe (kagit gibi duz degil), kenar uzakligi uv1.x (yag halkasi), kemik merkezi uv2. Degilse kulak kirpma.
        /// Kenar koseleri mesh'inkilerle ayni -> su gecirmez.</summary>
        void EmitPoly(List<int> poly, Vector3[] pos, Vector3 offset, CapBuf cb, Vector3 inside, Matrix4x4 segM, int rid, Kind kind)
        {
            int n = poly.Count;
            Vector3 c = Vector3.zero;
            foreach (int v in poly) c += pos[v];
            c /= n;
            Vector3 N = Vector3.zero;
            for (int i = 0; i < n; i++) N += Vector3.Cross(pos[poly[i]] - c, pos[poly[(i + 1) % n]] - c);
            if (N.sqrMagnitude < 1e-14f) return;
            N.Normalize();
            Vector3 u = Vector3.Cross(N, Mathf.Abs(N.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 w = Vector3.Cross(N, u);
            var p2 = new List<Vector2>(n);
            var rr = new float[n];
            for (int i = 0; i < n; i++) { Vector3 d = pos[poly[i]] - c; p2.Add(new Vector2(Vector3.Dot(d, u), Vector3.Dot(d, w))); rr[i] = p2[i].magnitude; }
            var rs = (float[])rr.Clone(); System.Array.Sort(rs);
            float Rm = Mathf.Max(1e-3f, rs[n / 2]);
            bool rev = Vector3.Dot(N, c - inside) <= 0f;
            Vector3 nOut = rev ? -N : N;
            Vector3 lift = nOut * CapLift;

            // kemik: bu bolgenin kemik parcalarindan kesit duzlemini merkeze en yakin kesen
            Vector4 bone = Vector4.zero;
            if (segA != null && (kind != Kind.Torso || rid == 0))
            {
                float best = 0.75f * Rm; Vector3 bx = Vector3.zero; bool hit = false;
                for (int s = 0; s < segA.Length; s++)
                {
                    if (rid != 0 ? segR[s] != rid : (segR[s] != 0 && pieceKind == Kind.Torso && converted)) continue;
                    Vector3 A = segM.MultiplyPoint3x4(segA[s]), B = segM.MultiplyPoint3x4(segB[s]);
                    float da = Vector3.Dot(A - c, N), db = Vector3.Dot(B - c, N);
                    if (da * db > 0f || Mathf.Abs(da - db) < 1e-5f) continue;
                    Vector3 X = A + (B - A) * (da / (da - db));
                    float lat = (X - c).magnitude;
                    if (lat < best) { best = lat; bx = X; hit = true; }
                }
                if (hit)
                {
                    float br = Rm * (kind == Kind.Leg ? 0.2f : (kind == Kind.Torso ? 0.09f : 0.16f));
                    Vector2 b2 = new Vector2(Vector3.Dot(bx - c, u), Vector3.Dot(bx - c, w));
                    float lim = Mathf.Max(0f, 0.62f * Rm - br);
                    if (b2.magnitude > lim) b2 = b2.normalized * lim;
                    bone = new Vector4(b2.x, b2.y, br, 1f);
                    if (kind == Kind.Leg)
                    {
                        cb.BoneP.Add(c + u * b2.x + w * b2.y - offset + lift); cb.BoneN.Add(nOut); cb.BoneR.Add(br); cb.BoneK.Add(kind);
                    }
                }
            }

            int b0 = cb.V.Count;
            // halkalar: kenar dongusu giderek daha cok yumusatilip (egri kisalma: her basit egri dis bukey olur) merkeze
            // dogru olceklenir -> yildiz bicimli olmayan donguler de katlanmadan dolar; ic halkalar hafif kubbe
            float Bh = 0.07f * Rm;
            int nr = RingS.Length;
            var ring = new Vector3[n]; var tmp = new Vector3[n];
            for (int i = 0; i < n; i++) ring[i] = pos[poly[i]];
            int iters = 0;
            for (int k = 0; k < nr; k++)
            {
                float s = RingS[k];
                int want = k == 0 ? 0 : (k == 1 ? 2 : 4 * k * k);
                for (; iters < want; iters++)
                {
                    for (int i = 0; i < n; i++) tmp[i] = ring[i] * 0.5f + (ring[(i + n - 1) % n] + ring[(i + 1) % n]) * 0.25f;
                    var sw = ring; ring = tmp; tmp = sw;
                }
                float h = Bh * (1f - s * s);
                for (int i = 0; i < n; i++)
                {
                    Vector3 p = k == 0 ? pos[poly[i]] : c + (ring[i] - c) * s + nOut * h;
                    Vector3 d = p - c;
                    float ri = Mathf.Max(1e-4f, rr[i]);
                    cb.V.Add(p - offset + lift);
                    cb.N.Add(Vector3.zero);
                    cb.U.Add(new Vector2(Vector3.Dot(d, u), Vector3.Dot(d, w)));
                    cb.U1.Add(new Vector2((1f - s) * ri / Rm, Rm));
                    cb.U2.Add(bone);
                }
            }
            int cIdx = cb.V.Count;
            cb.V.Add(c + nOut * Bh - offset + lift); cb.N.Add(Vector3.zero); cb.U.Add(Vector2.zero); cb.U1.Add(new Vector2(1f, Rm)); cb.U2.Add(bone);
            int t0 = cb.T.Count;
            for (int k = 0; k + 1 < nr; k++)
                for (int i = 0; i < n; i++)
                {
                    int i1 = (i + 1) % n;
                    int o0 = b0 + k * n + i, o1 = b0 + k * n + i1, j0 = b0 + (k + 1) * n + i, j1 = b0 + (k + 1) * n + i1;
                    AddTri(cb, o0, o1, j1, rev); AddTri(cb, o0, j1, j0, rev);
                }
            int last = b0 + (nr - 1) * n;
            for (int i = 0; i < n; i++) AddTri(cb, last + i, last + (i + 1) % n, cIdx, rev);
            // yumusak normaller (kubbe golgesi); yonu disari
            for (int t = t0; t + 2 < cb.T.Count; t += 3)
            {
                int a = cb.T[t], b = cb.T[t + 1], d = cb.T[t + 2];
                Vector3 fn = Vector3.Cross(cb.V[b] - cb.V[a], cb.V[d] - cb.V[a]);
                if (Vector3.Dot(fn, nOut) < 0f) fn = -fn;
                cb.N[a] += fn; cb.N[b] += fn; cb.N[d] += fn;
            }
            for (int i = b0; i < cb.V.Count; i++) cb.N[i] = cb.N[i].sqrMagnitude > 1e-12f ? cb.N[i].normalized : nOut;
        }

        static void AddTri(CapBuf cb, int a, int b, int c, bool rev)
        {
            if (rev) { cb.T.Add(a); cb.T.Add(c); cb.T.Add(b); } else { cb.T.Add(a); cb.T.Add(b); cb.T.Add(c); }
        }

        /// <summary>Kesit kenarini temizler: ucgen taneli secim kenari testere disi yapar (mamutta modellenmis kil sivrileri
        /// kesite yildiz gibi tasar). Her dongu en uygun duzleme yaslanir (sinirli), yerel ortanca yaricapin disina tasan
        /// koseler iceri cekilir, sonra dongu boyunca Taubin yumusatmasi (buzulmeden). Koseler govdede tasinir: kalan les,
        /// parca ve kapak ayni kenari paylasir (su gecirmez). rest (yerel) ve wpos guncellenir. Duzlemleri dondurur.</summary>
        List<CutPlane> FlattenRim(List<Loop> loops)
        {
            var res = new List<CutPlane>();
            var subs = new List<List<int>>();
            foreach (var l in loops)
                foreach (var ch in Chains(l))
                {
                    // yalniz en yeni kesimin kenari (+ kopru uclari) duzlestirilir; eski agizlar zaten duzlesmisti
                    var poly = new List<int>(); subs.Clear();
                    SplitChain(l, ch, subs, poly);
                    int n = poly.Count;
                    if (n < 5) continue;
                    var P = new Vector3[n];
                    Vector3 c = Vector3.zero;
                    for (int i = 0; i < n; i++) { P[i] = rest[poly[i]]; c += P[i]; }
                    c /= n;
                    Vector3 N = Vector3.zero; float eSum = 0f;
                    for (int i = 0; i < n; i++) { N += Vector3.Cross(P[i] - c, P[(i + 1) % n] - c); eSum += (P[(i + 1) % n] - P[i]).magnitude; }
                    if (N.sqrMagnitude < 1e-14f) continue;
                    N.Normalize();
                    float maxMove = 3.5f * eSum / n;
                    Vector3 u = Vector3.Cross(N, Mathf.Abs(N.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                    Vector3 w = Vector3.Cross(N, u);
                    var x = new float[n]; var y = new float[n]; var r = new float[n]; var d = new float[n];
                    for (int i = 0; i < n; i++)
                    {
                        Vector3 q = P[i] - c;
                        x[i] = Vector3.Dot(q, u); y[i] = Vector3.Dot(q, w); d[i] = Vector3.Dot(q, N);
                        r[i] = Mathf.Sqrt(x[i] * x[i] + y[i] * y[i]);
                    }
                    const int k = 4;
                    var win = new List<float>(2 * k + 1);
                    var nx = new float[n]; var ny = new float[n]; var nd = new float[n];
                    for (int i = 0; i < n; i++)
                    {
                        win.Clear();
                        for (int j = -k; j <= k; j++) win.Add(r[(i + j + n) % n]);
                        win.Sort();
                        float R = win[win.Count / 2];
                        float nr = Mathf.Clamp(r[i], 0.95f * R, 1.04f * R);
                        float s = r[i] > 1e-6f ? nr / r[i] : 1f;
                        nx[i] = x[i] * s; ny[i] = y[i] * s;
                        nd[i] = d[i] - Mathf.Clamp(d[i], -maxMove, maxMove);
                    }
                    // Taubin (lambda/mu): kenari dumduz bir egri yapar, alan kaybetmez
                    var tx = new float[n]; var ty = new float[n]; var td = new float[n];
                    for (int it = 0; it < 12; it++)
                    {
                        float lam = (it & 1) == 0 ? 0.5f : -0.53f;
                        for (int i = 0; i < n; i++)
                        {
                            int a = (i + n - 1) % n, b = (i + 1) % n;
                            tx[i] = nx[i] + lam * (0.5f * (nx[a] + nx[b]) - nx[i]);
                            ty[i] = ny[i] + lam * (0.5f * (ny[a] + ny[b]) - ny[i]);
                            td[i] = nd[i] + lam * (0.5f * (nd[a] + nd[b]) - nd[i]);
                        }
                        var sw = nx; nx = tx; tx = sw; sw = ny; ny = ty; ty = sw; sw = nd; nd = td; td = sw;
                    }
                    for (int i = 0; i < n; i++)
                    {
                        Vector3 np = c + u * nx[i] + w * ny[i] + N * nd[i];
                        int id = wid[poly[i]];
                        noFur.Add(id);
                        for (int m = wStart[id]; m < wStart[id + 1]; m++)
                        {
                            int v = wList[m];
                            rest[v] = np;
                            if (meshT != null) wpos[v] = meshT.TransformPoint(np);
                        }
                    }
                    var rs = (float[])r.Clone(); System.Array.Sort(rs);
                    res.Add(new CutPlane { C = c, N = N, R = Mathf.Max(1e-3f, rs[n / 2]) });
                }
            return res;
        }

        /// <summary>Kesit duzleminin yanlis tarafina tasan koseler (kil sivrileri, yirtik deri kanatlari) duzleme yaslanir; parca
        /// tarafindaki koseler parcanin, govdedekiler govdenin arkasinda kalir -> kapagin icinden/kenarindan hicbir sey tasmaz.
        /// Duzlemi kesen alt mesh ucgenleri (kil tutamlari) atilir.</summary>
        void CleanNearRim(List<int> sel, List<CutPlane> planes, List<Loop> loops, List<int>[] parts)
        {
            if (planes.Count == 0) return;
            var rimW = RimWids(loops);
            foreach (int t in sel) selMark[t] = true;
            int nt = tris.Length / 3;
            var done = new bool[wStart.Length - 1];
            bool[][] inPiece = null;
            if (partT != null && parts != null)
            {
                inPiece = new bool[partT.Length][];
                for (int sm = 0; sm < partT.Length; sm++)
                {
                    if (partT[sm] == null) continue;
                    inPiece[sm] = new bool[partT[sm].Length / 3];
                    if (sm < parts.Length && parts[sm] != null) foreach (int k in parts[sm]) inPiece[sm][k] = true;
                }
            }
            foreach (var P in planes)
            {
                float sd = 0f, R = P.R;
                foreach (int t in sel)
                {
                    Vector3 q = (rest[tris[3 * t]] + rest[tris[3 * t + 1]] + rest[tris[3 * t + 2]]) / 3f - P.C;
                    float d = Vector3.Dot(q, P.N);
                    if (Mathf.Abs(d) < 2f * R && (q - P.N * d).sqrMagnitude < 4f * R * R) sd += d;
                }
                Vector3 N = sd >= 0f ? P.N : -P.N;
                float eps = 0.012f * R, R2 = 0.95f * 0.95f * R * R, dMax = 0.5f * R;
                for (int t = 0; t < nt; t++)
                {
                    if (dead[t]) continue;
                    float side = selMark[t] ? 1f : -1f;
                    for (int k = 0; k < 3; k++)
                    {
                        int v = tris[3 * t + k], w = wid[v];
                        if (done[w] || rimW.Contains(w)) continue;
                        Vector3 q = rest[v] - P.C;
                        float d = Vector3.Dot(q, N);
                        if (side * d >= eps || side * d < -dMax) continue;
                        if ((q - N * d).sqrMagnitude > R2) continue;
                        Vector3 np = rest[v] - N * (d - side * eps);
                        done[w] = true; noFur.Add(w);
                        for (int m = wStart[w]; m < wStart[w + 1]; m++)
                        {
                            int vv = wList[m];
                            rest[vv] = np;
                            if (meshT != null) wpos[vv] = meshT.TransformPoint(np);
                        }
                    }
                }
                if (inPiece == null) continue;
                for (int sm = 0; sm < partT.Length; sm++)
                {
                    if (partT[sm] == null) continue;
                    var pt = partT[sm];
                    var killC = new HashSet<int>();
                    for (int k = 0; k < pt.Length / 3; k++)
                    {
                        if (partDead[sm][k]) continue;
                        float side = inPiece[sm][k] ? 1f : -1f;
                        // yalniz kesit diskinin ICINDE (deri altinda) yanlis tarafa gecen ucgen atilir: deri yuzeyindeki / disindaki
                        // kil tutami, boynuz ya da ense yelesi kesit kenarindan sarkabilir; eskiden bunlar ucgen ucgen
                        // silinip boynuzda / yelede delikler ve havada kalan kirik kil parcalari birakiyordu.
                        bool near = false, wrong = false;
                        for (int j = 0; j < 3; j++)
                        {
                            Vector3 q = rest[pt[3 * k + j]] - P.C;
                            float d = Vector3.Dot(q, N);
                            if (side * d < -0.004f * R && Mathf.Abs(d) < dMax && (q - N * d).sqrMagnitude < R2 * 0.8f) { near = true; wrong = true; }
                        }
                        if (near && wrong)
                        {
                            partDead[sm][k] = true; inPiece[sm][k] = false;
                            if (partComp != null && partComp[sm] != null && partCompN[sm][partComp[sm][k]] <= 260) killC.Add(partComp[sm][k]);
                        }
                    }
                    // kucuk adalar (kil kilidi, tirnak, dis) yarim kalmasin: bir ucgeni silindiyse ada tamamen gider
                    if (killC.Count > 0)
                    {
                        var comp = partComp[sm];
                            for (int k = 0; k < comp.Length; k++)
                                if (killC.Contains(comp[k]) && !partDead[sm][k]) { partDead[sm][k] = true; inPiece[sm][k] = false; }
                    }
                }
            }
            foreach (int t in sel) selMark[t] = false;
            if (inPiece != null)
                for (int sm = 0; sm < partT.Length && sm < parts.Length; sm++)
                    if (parts[sm] != null && inPiece[sm] != null) parts[sm].RemoveAll(k => !inPiece[sm][k]);
        }

        static float Cross2(Vector2 a, Vector2 b, Vector2 c) { return (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x); }

        /// <summary>Saat yonu tersi (pozitif alanli) cokgen icin kulak kirpma. Kulak bulunamazsa (izdusumde kendini kesen dongu) false.</summary>
        static bool EarClip(List<Vector2> p, List<int> o)
        {
            int n = p.Count;
            var V = new List<int>(n);
            for (int i = 0; i < n; i++) V.Add(i);
            int cur = 0, fails = 0, budget = 100000;
            while (V.Count > 3)
            {
                int m = V.Count;
                if (cur >= m) cur = 0;
                int ia = V[(cur + m - 1) % m], ib = V[cur], ic = V[(cur + 1) % m];
                bool ear = false;
                if (Cross2(p[ia], p[ib], p[ic]) > 0f)
                {
                    ear = true;
                    Vector2 a = p[ia], b = p[ib], c = p[ic];
                    budget -= m;
                    if (budget < 0) return false;
                    for (int j = 0; j < m; j++)
                    {
                        int q = V[j];
                        if (q == ia || q == ib || q == ic) continue;
                        Vector2 x = p[q];
                        if (Cross2(a, b, x) > 0f && Cross2(b, c, x) > 0f && Cross2(c, a, x) > 0f) { ear = false; break; }
                    }
                }
                if (!ear && fails > m) return false;
                if (ear)
                {
                    o.Add(ia); o.Add(ib); o.Add(ic);
                    V.RemoveAt(cur);
                    if (cur > 0) cur--;
                    fails = 0;
                }
                else { cur++; fails++; }
            }
            if (V.Count == 3) { o.Add(V[0]); o.Add(V[1]); o.Add(V[2]); }
            return true;
        }

        static Mesh MakeCapMesh(CapBuf cb, string nm)
        {
            var m = new Mesh();
            m.name = nm;
            if (cb.V.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(cb.V);
            m.SetNormals(cb.N);
            m.SetUVs(0, cb.U);
            m.SetUVs(1, cb.U1);
            m.SetUVs(2, cb.U2);
            m.SetTriangles(cb.T, 0);
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Kalan mesh'in tum acik kenarlarindan kesit kapagini bastan kurar (eski kapaklar dilimlenince eskiyip havada kalmaz).</summary>
        void UpdateCaps(List<int> aliveT, bool includeOpen)
        {
            var cb = new CapBuf();
            var loops = Boundary(aliveT, includeOpen);
            Vector3 inside = Vector3.zero; int ni = 0;
            foreach (int t in aliveT) { inside += rest[tris[3 * t]]; ni++; }
            inside /= Mathf.Max(1, ni);
            BuildCap(loops, rest, Vector3.zero, cb, inside, Matrix4x4.identity);
            if (col != null && mf != null && mf.sharedMesh != null)
            {
                var rimW = new bool[wStart.Length - 1];
                foreach (var l in loops) { foreach (int a in l.A) rimW[wid[a]] = true; foreach (int b in l.B) rimW[wid[b]] = true; }
                foreach (int w in noFur) if (w < rimW.Length) rimW[w] = true;
                var c2 = (Color[])col.Clone();
                for (int v = 0; v < c2.Length; v++) if (rimW[wid[v]]) c2[v].a = Mathf.Max(c2[v].a, RimAlpha);
                mf.sharedMesh.colors = c2;
            }
            var cg = meshT.Find("Cut");
            if (cb.V.Count == 0) { if (cg != null) Destroy(cg.gameObject); return; }
            if (cg == null)
            {
                var g = new GameObject("Cut");
                g.layer = meshT.gameObject.layer;
                g.transform.SetParent(meshT, false);
                g.AddComponent<MeshFilter>();
                g.AddComponent<MeshRenderer>().sharedMaterial = capMat;
                cg = g.transform;
            }
            var f = cg.GetComponent<MeshFilter>();
            var old = f.sharedMesh;
            f.sharedMesh = MakeCapMesh(cb, srcMesh.name + " kesit");
            if (old != null) Destroy(old);
        }

        // ------------------------------------------------------------------ parca uretimi

        /// <summary>Govde ucgenleri + alt mesh ucgenlerinden, kaynakla ayni alt mesh duzeninde mesh (malzemeler/kurk kabuklari ayni eslesir).
        /// world: Bake edilmis dunya konumlari (center cikarilir), degilse rest (yerel).</summary>
        Mesh Compose(List<int> bodyT, List<int>[] parts, bool world, Vector3 center, string nm, HashSet<int> rim = null, List<int> outMap = null)
        {
            int subs = srcMesh.subMeshCount;
            var map = new Dictionary<int, int>();
            var vl = new List<int>();
            var st = new List<int>[subs];
            for (int s = 0; s < subs; s++) st[s] = new List<int>();
            var bl = st[bodySub];
            foreach (int t in bodyT)
                for (int k = 0; k < 3; k++)
                {
                    int v = tris[3 * t + k], m;
                    if (!map.TryGetValue(v, out m)) { m = vl.Count; map[v] = m; vl.Add(v); }
                    bl.Add(m);
                }
            if (parts != null)
                for (int s = 0; s < subs && s < parts.Length; s++)
                {
                    if (parts[s] == null || partT[s] == null) continue;
                    foreach (int k in parts[s])
                        for (int j = 0; j < 3; j++)
                        {
                            int v = partT[s][3 * k + j], m;
                            if (!map.TryGetValue(v, out m)) { m = vl.Count; map[v] = m; vl.Add(v); }
                            st[s].Add(m);
                        }
                }
            if (outMap != null) { outMap.Clear(); outMap.AddRange(vl); }
            var pv = new List<Vector3>(vl.Count);
            var pn = new List<Vector3>(vl.Count);
            var pu = uv != null ? new List<Vector2>(vl.Count) : null;
            var pc = col != null ? new List<Color>(vl.Count) : null;
            var ptg = tan != null ? new List<Vector4>(vl.Count) : null;
            var pr = restUV != null ? new List<Vector4>(vl.Count) : null;
            var p1 = uvL1 != null ? new List<Vector4>(vl.Count) : null;
            var p2 = uvL2 != null ? new List<Vector4>(vl.Count) : null;
            foreach (int v in vl)
            {
                pv.Add(world ? wpos[v] - center : rest[v]);
                pn.Add(world ? wnrm[v].normalized : restN[v]);
                if (ptg != null) ptg.Add(world ? wtan[v] : tan[v]);
                if (pu != null) pu.Add(uv[v]);
                if (pr != null) pr.Add(restUV[v]);
                if (p1 != null) p1.Add(uvL1[v]);
                if (p2 != null) p2.Add(uvL2[v]);
                if (pc != null) { var cc = col[v]; if (rim != null && rim.Contains(wid[v])) cc.a = Mathf.Max(cc.a, RimAlpha); pc.Add(cc); }
            }
            var mesh = new Mesh();
            mesh.name = nm;
            if (pv.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(pv);
            mesh.SetNormals(pn);
            if (pu != null) mesh.SetUVs(0, pu);
            if (pc != null) mesh.SetColors(pc);
            if (ptg != null) mesh.SetTangents(ptg);
            if (pr != null) mesh.SetUVs(3, pr);
            if (p1 != null) mesh.SetUVs(1, p1);
            if (p2 != null) mesh.SetUVs(2, p2);
            mesh.subMeshCount = subs;
            for (int s = 0; s < subs; s++) mesh.SetTriangles(st[s], s, false);
            mesh.RecalculateBounds();
            return mesh;
        }

        PrimalCarcass BuildPiece(List<int> sel, List<Loop> loops, List<int>[] parts, float kg, int value, string nm, Vector3 vel, Kind kind, string label)
        {
            Vector3 center = Vector3.zero; int cn = 0;
            foreach (int t in sel) for (int k = 0; k < 3; k++) { center += wpos[tris[3 * t + k]]; cn++; }
            center /= Mathf.Max(1, cn);
            var mesh = Compose(sel, parts, true, center, nm, RimWids(loops));

            var go = new GameObject(nm);
            go.transform.position = center;
            go.transform.rotation = Quaternion.identity;
            go.layer = PrimalLayers.Prey;
            var f = go.AddComponent<MeshFilter>();
            // collider mesh atanmadan once eklenir: yoksa tum parca mesh'i convex pisirilir (yavas + 256 poligon uyarisi)
            var pv = new List<Vector3>();
            mesh.GetVertices(pv);
            var mc = go.AddComponent<MeshCollider>();
            mc.sharedMesh = HullMesh(pv);
            mc.convex = true;
            f.sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = rend != null ? rend.sharedMaterials : new[] { meatMat };
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;

            // kesit kapagi (ayri alt nesne, et malzemesi)
            var cb = new CapBuf();
            Matrix4x4 segM = meshT != null ? meshT.localToWorldMatrix : Matrix4x4.identity;
            BuildCap(loops, wpos, center, cb, center, segM);
            if (cb.V.Count > 0)
            {
                var cg = new GameObject("Cut");
                cg.layer = PrimalLayers.Prey;
                cg.transform.SetParent(go.transform, false);
                cg.AddComponent<MeshFilter>().sharedMesh = MakeCapMesh(cb, nm + " kesit");
                var cr = cg.AddComponent<MeshRenderer>();
                cr.sharedMaterial = capMat;
            }
            // bacak: kesitten disari cikan kemik ucu (but/incik gorunumu)
            for (int i = 0; i < cb.BoneP.Count && i < 1; i++)
            {
                var bg = new GameObject("Bone");
                bg.layer = PrimalLayers.Prey;
                bg.transform.SetParent(go.transform, false);
                bg.transform.localPosition = cb.BoneP[i] - cb.BoneN[i] * (cb.BoneR[i] * 0.6f);
                bg.transform.localRotation = Quaternion.LookRotation(cb.BoneN[i]);
                bg.transform.localScale = Vector3.one * cb.BoneR[i];
                bg.AddComponent<MeshFilter>().sharedMesh = BoneStub();
                var br = bg.AddComponent<MeshRenderer>();
                br.sharedMaterial = capMat;
            }

            var rb = go.AddComponent<Rigidbody>();
            rb.mass = Mathf.Max(5f, kg);
            rb.linearDamping = 0.15f; rb.angularDamping = 1.2f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.maxDepenetrationVelocity = 2f;

            // parca da dilimlenebilir: govde alt mesh'i + kemik parcalari bilinsin (alt mesh duzeni kaynakla ayni)
            if (kg >= MinCutKg)
            {
                var pb = go.AddComponent<PrimalButcher>();
                pb.forcedBodySub = bodySub;
                pb.pieceKind = kind;
                if (segA != null)
                {
                    pb.segA = new Vector3[segA.Length]; pb.segB = new Vector3[segA.Length]; pb.segR = new int[segA.Length];
                    for (int i = 0; i < segA.Length; i++) { pb.segA[i] = segM.MultiplyPoint3x4(segA[i]) - center; pb.segB[i] = segM.MultiplyPoint3x4(segB[i]) - center; }
                }
            }
            var c = go.AddComponent<PrimalCarcass>();
            c.Species = carcass.Species;
            c.WeightKg = kg;
            c.Value = value;
            c.IsChunk = true;
            c.NameOverride = nm;
            // curume yasi, yenmis et orani ve yaralar (dinlenme uzayinda, uv3 tasindi) parcaya gecer
            PrimalDecay.InheritPiece(carcass, c, kg);
            PrimalWounds.CopyTo(gameObject, go);

            // firlat: kesenin onune (yoksa lesten disari) kisa bir yay; lesle carpisma kisa sure yok sayilir
            var mp = go.AddComponent<PrimalMeatPiece>();
            var ign = new List<Collider>();
            if (hullMc != null) ign.Add(hullMc);
            foreach (var col2 in GetComponentsInChildren<Collider>()) if (col2 != null && !ign.Contains(col2)) ign.Add(col2);
            Vector3 capN = Vector3.zero;
            foreach (var n in cb.N) capN += n;
            mp.Launch(label, kind, mesh.bounds.extents.magnitude, carcass.Center, CutterPosition, vel, ign, bodySub, capN.sqrMagnitude > 1e-6f ? capN.normalized : Vector3.up);
            PrimalSfx.Play(PrimalSfx.Id.Thud, center, 0.8f, 0.7f);
            return c;
        }

        static Mesh boneStub;
        /// <summary>Birim kemik ucu: +Z boyunca govde (r=1, ortada incelir) ve ucunda eklem topuzu. Kesit malzemesinde uv1.x=-1 -> kemik.</summary>
        static Mesh BoneStub()
        {
            if (boneStub != null) return boneStub;
            const int seg = 12;
            // profil (z, yaricap)
            var prof = new List<Vector2> { new Vector2(0f, 1f), new Vector2(0.9f, 0.86f), new Vector2(1.7f, 0.9f), new Vector2(2.15f, 1.2f) };
            for (int i = 1; i <= 6; i++) { float a = i / 6f * Mathf.PI * 0.5f; prof.Add(new Vector2(2.45f + Mathf.Sin(a) * 0.75f, 1.42f * Mathf.Cos(a) + 0.001f)); }
            var V = new List<Vector3>(); var N = new List<Vector3>(); var U = new List<Vector2>(); var U1 = new List<Vector2>(); var T = new List<int>();
            for (int p = 0; p < prof.Count; p++)
                for (int s = 0; s <= seg; s++)
                {
                    float a = s / (float)seg * Mathf.PI * 2f;
                    // iki eklem topuzu (kondil) etkisi: topuzda hafif yassi/cift tumsek
                    float k = prof[p].x > 2.1f ? 1f + 0.12f * Mathf.Cos(2f * a) : 1f;
                    Vector3 dir = new Vector3(Mathf.Cos(a) * k, Mathf.Sin(a), 0f);
                    V.Add(new Vector3(dir.x * prof[p].y, dir.y * prof[p].y, prof[p].x));
                    Vector2 dp = p + 1 < prof.Count ? prof[p + 1] - prof[p] : prof[p] - prof[p - 1];
                    Vector3 nn = new Vector3(dir.x * dp.x, dir.y * dp.x, -dp.y).normalized;
                    N.Add(nn);
                    U.Add(new Vector2(s / (float)seg, prof[p].x * 0.5f));
                    U1.Add(new Vector2(-1f, prof[p].x / 3.2f));
                }
            for (int p = 0; p + 1 < prof.Count; p++)
                for (int s = 0; s < seg; s++)
                {
                    int a = p * (seg + 1) + s, b = a + 1, c = a + seg + 1, d = c + 1;
                    T.Add(a); T.Add(b); T.Add(c); T.Add(b); T.Add(d); T.Add(c);
                }
            boneStub = new Mesh { name = "BoneStub" };
            boneStub.SetVertices(V); boneStub.SetNormals(N); boneStub.SetUVs(0, U); boneStub.SetUVs(1, U1); boneStub.SetTriangles(T, 0);
            boneStub.RecalculateBounds();
            return boneStub;
        }

        /// <summary>Convex govde icin ucuz nokta bulutu: ornekli kose + eksen uclari (kuk pisirme ms'ler surer).</summary>
        static Mesh HullMesh(List<Vector3> pts)
        {
            int n = pts.Count;
            int stride = Mathf.Max(1, n / 300);
            var v = new List<Vector3>(320);
            for (int i = 0; i < n; i += stride) v.Add(pts[i]);
            for (int ax = 0; ax < 3; ax++)
            {
                int lo = 0, hi = 0;
                for (int i = 1; i < n; i++)
                {
                    if (pts[i][ax] < pts[lo][ax]) lo = i;
                    if (pts[i][ax] > pts[hi][ax]) hi = i;
                }
                v.Add(pts[lo]); v.Add(pts[hi]);
            }
            var idx = new List<int>();
            for (int i = 0; i + 2 < v.Count; i++) { idx.Add(i); idx.Add(i + 1); idx.Add(i + 2); }
            var m = new Mesh { name = "hull" };
            m.SetVertices(v);
            m.SetTriangles(idx, 0);
            return m;
        }

        // ------------------------------------------------------------------ kalan govde

        List<int>[] AliveParts()
        {
            if (partT == null) return null;
            var res = new List<int>[partT.Length];
            for (int sm = 0; sm < partT.Length; sm++)
            {
                if (partT[sm] == null) continue;
                var l = new List<int>();
                for (int k = 0; k < partDead[sm].Length; k++) if (!partDead[sm][k]) l.Add(k);
                res[sm] = l;
            }
            return res;
        }

        /// <summary>Statik les (donusturulmus): ayni kose tamponunda olu ucgenleri cikar, kapaklari ve kabugu yenile.</summary>
        void RebuildConverted()
        {
            var mesh = mf.sharedMesh;
            var aliveT = new List<int>(dead.Length);
            var idx = new List<int>(tris.Length);
            for (int t = 0; t < dead.Length; t++)
                if (!dead[t]) { aliveT.Add(t); idx.Add(tris[3 * t]); idx.Add(tris[3 * t + 1]); idx.Add(tris[3 * t + 2]); }
            mesh.SetVertices(rest);   // kesit kenari duzlestirilmis olabilir
            mesh.SetTriangles(idx, bodySub, false);
            Vector3 lo = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue), hi = -lo;
            foreach (int v in idx) { lo = Vector3.Min(lo, rest[v]); hi = Vector3.Max(hi, rest[v]); }
            for (int sm = 0; sm < partT.Length; sm++)
            {
                if (partT[sm] == null) continue;
                var keep = new List<int>();
                for (int k = 0; k < partDead[sm].Length; k++)
                    if (!partDead[sm][k]) { keep.Add(partT[sm][3 * k]); keep.Add(partT[sm][3 * k + 1]); keep.Add(partT[sm][3 * k + 2]); }
                mesh.SetTriangles(keep, sm, false);
                foreach (int v in keep) { lo = Vector3.Min(lo, rest[v]); hi = Vector3.Max(hi, rest[v]); }
            }
            // kose tamponu tam kalir: sinirlar yalniz kullanilan koselerden (RecalculateBounds tum hayvani sayardi)
            if (hi.x >= lo.x) { var bb = new Bounds(); bb.SetMinMax(lo, hi); mesh.bounds = bb; }
            UpdateCaps(aliveT, false);
            Prof("caps");
            UpdateHull();
            Prof("hull");
            var rb = GetComponent<Rigidbody>();
            if (rb != null) { rb.mass = Mathf.Max(5f, carcass.WeightKg); rb.WakeUp(); }
            if (hlMr != null) hlMr.enabled = false;
        }

        /// <summary>Statik parcadan dilim kesildi: kalan ucgenlerden yeni mesh + kapaklar.</summary>
        void RebuildStatic()
        {
            var bodyT = new List<int>();
            for (int t = 0; t < dead.Length; t++) if (!dead[t]) bodyT.Add(t);
            var mesh = Compose(bodyT, AliveParts(), false, Vector3.zero, srcMesh.name);
            mf.sharedMesh = mesh;
            var mc = GetComponent<MeshCollider>();
            if (mc != null) { var hv = new List<Vector3>(); mesh.GetVertices(hv); mc.sharedMesh = HullMesh(hv); }
            var rb = GetComponent<Rigidbody>();
            if (rb != null) rb.mass = Mathf.Max(5f, carcass.WeightKg);
            // tablolari yeni mesh icin yeniden kur, kapagi tum acik kenarlardan bastan kur
            if (hlMr != null) Destroy(hlMr.gameObject);
            hlMr = null; hlMesh = null; hlKey = -999;
            Ready = false;
            Init(carcass);
            if (Ready)
            {
                var all = new List<int>(tris.Length / 3);
                for (int t = 0; t < tris.Length / 3; t++) all.Add(t);
                UpdateCaps(all, true);
            }
        }
    }
}
