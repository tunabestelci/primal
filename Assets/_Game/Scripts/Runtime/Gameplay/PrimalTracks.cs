using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace Primal.Gameplay
{
    /// <summary>
    /// Iz sistemi. OYUNUN TEMEL KURALI: ayak izleri ve kan izleri ASLA silinmez (tum oturum boyunca kalir).
    ///  Veri  : dunya XZ'de ChunkSize'lik parcalara (chunk) bolunmus kompakt kayitlar; yalnizca eklenir.
    ///  Cizim : kameraya DrawDistance icindeki her parca tek mesh / tek cizim; yeni izler mesh'in sonuna eklenir
    ///          (yalnizca yeni kisim GPU'ya gider). Uzaklasan parcalarin GPU mesh'i birakilir, VERI KALIR; geri gelince yeniden kurulur.
    ///  Bicim : her turun kendi on / arka ayak izi + 8 kan lekesi (PrimalPrintShapes atlasi, acilista arka planda uretilir).
    ///          Sol ayak izleri aynalanir. Iz yaslandikca hafifce soluklasir ama OldStrength'in altina inmez.
    ///  Okuma : bakilan izin turu / tazeligi / yonu HUD'da; Q (iz okuma) cevredeki izleri bir sure parlatir.
    /// Izleri PrimalTrailEmitter birakir (canli adimlar, uzak hayvanlarin taklit adimlari, oyun basindaki hazir iz yollari, kan).
    /// </summary>
    [DefaultExecutionOrder(200)]
    public class PrimalTracks : MonoBehaviour
    {
        /// <summary>Eski API sabitleri (artik kullanilmiyor).</summary>
        public const int KindHoof = 0, KindPaw = 1, KindThreeToe = 2, KindRound = 3, KindBlood = 4;

        static PrimalTracks inst;
        public static PrimalTracks I
        {
            get
            {
                if (inst == null)
                {
                    inst = FindAnyObjectByType<PrimalTracks>();
                    if (inst == null) inst = new GameObject("PrimalTracks").AddComponent<PrimalTracks>();
                }
                return inst;
            }
        }
        public static bool Exists { get { return inst != null; } }

        public Material Material;
        [Header("Cizim (veri asla silinmez; yalnizca cizim mesafeyle sinirli)")]
        public float ChunkSize = 32f;
        [Tooltip("Izlerin cizildigi en uzak mesafe (m)")]
        public float DrawDistance = 125f;
        [Tooltip("Bu mesafenin otesindeki parcalarin GPU mesh'i birakilir (veri kalir)")]
        public float ReleaseDistance = 200f;
        [Tooltip("Ayak izi soluklasma mesafesi (bas, son)")]
        public Vector2 PrintFade = new Vector2(55f, 120f);
        [Tooltip("Kan izi soluklasma mesafesi (bas, son)")]
        public Vector2 BloodFade = new Vector2(55f, 120f);
        [Header("Yaslanma")]
        [Tooltip("Izin soluklasma zaman sabiti (OYUN SAATI; diskiyle ayni saat)")]
        public float AgeTauHours = 16f;
        [Tooltip("En eski izin gucu (0..1): izler bundan daha fazla soluklasmaz")]
        [Range(0.2f, 1f)] public float OldStrength = 0.6f;
        [Header("Atlas")]
        public int AtlasCellPx = 160;
        [Header("Iz okuma (Q)")]
        public float SenseDuration = 9f;
        public float SenseCooldown = 4f;
        public float SenseRadius = 90f;
        [Header("Hazir iz yollari")]
        [Tooltip("Oyun basinda / dogumda hayvan basina uretilen iz yolu icin kare basi sure butcesi (ms)")]
        public float PretrailBudgetMs = 4f;

        // ================================================================ veri

        /// <summary>Kompakt iz kaydi (28 bayt).</summary>
        public struct Print
        {
            public Vector3 Pos;          // zemin noktasi
            public short Nx, Nz;         // zemin normali (y turetilir)
            public ushort Yaw;           // gidis yonu (0..65535 = 0..360)
            public ushort SizeMm;        // iz boyu (mm, ileri eksende)
            public float Birth;          // olusma zamani (Time.time; hazir izlerde negatif olabilir)
            public byte Cell;            // atlas hucresi
            public byte Flags;           // 1 sol (aynali), 2 kan, 4 on ayak, 8 kosu
            public byte Strength;        // 0..255 derinlik / kaplama
            public byte Species;         // tur indeksi (Registry)

            public bool Mirror { get { return (Flags & 1) != 0; } }
            public bool Blood { get { return (Flags & 2) != 0; } }
            public bool Front { get { return (Flags & 4) != 0; } }
            public Vector3 Normal
            {
                get
                {
                    float x = Nx / 32767f, z = Nz / 32767f;
                    return new Vector3(x, Mathf.Sqrt(Mathf.Max(0.0001f, 1f - x * x - z * z)), z);
                }
            }
            public Vector3 Forward
            {
                get { float a = Yaw * (Mathf.PI * 2f / 65536f); return new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)); }
            }
            public float Size { get { return SizeMm * 0.001f; } }
        }

        public const byte FlagLeft = 1, FlagBlood = 2, FlagFront = 4, FlagRun = 8;

        sealed class Chunk
        {
            public int X, Z;
            public Print[] P = new Print[32];
            public int Count;
            public float MinY = float.MaxValue, MaxY = float.MinValue;
            public float MaxSize;
            // GPU
            public Mesh Mesh;
            public int Uploaded, Capacity;
        }

        readonly Dictionary<long, Chunk> chunks = new Dictionary<long, Chunk>();
        readonly List<Chunk> chunkList = new List<Chunk>();
        static readonly List<PreySpecies> registry = new List<PreySpecies> { null };
        int total;

        /// <summary>Oturumdaki toplam iz sayisi (hic azalmaz).</summary>
        public static int TotalPrints { get { return inst != null ? inst.total : 0; } }
        public static int ChunkCount { get { return inst != null ? inst.chunks.Count : 0; } }

        static long Key(int x, int z) { return ((long)x << 32) ^ (uint)z; }

        Chunk GetChunk(Vector3 p, bool create)
        {
            int x = Mathf.FloorToInt(p.x / ChunkSize), z = Mathf.FloorToInt(p.z / ChunkSize);
            Chunk c;
            if (!chunks.TryGetValue(Key(x, z), out c) && create)
            {
                c = new Chunk { X = x, Z = z };
                chunks.Add(Key(x, z), c);
                chunkList.Add(c);
            }
            return c;
        }

        static byte SpeciesIndex(PreySpecies sp)
        {
            if (sp == null) return 0;
            int i = registry.IndexOf(sp);
            if (i < 0)
            {
                if (registry.Count >= 255) return 0;
                registry.Add(sp);
                i = registry.Count - 1;
            }
            return (byte)i;
        }

        public static PreySpecies SpeciesOf(in Print p) { return p.Species < registry.Count ? registry[p.Species] : null; }

        // ================================================================ ekleme API

        /// <summary>
        /// Ayak izi ekle. center: izin merkezi (zeminde), forward: ayagin baktigi yon, length: iz boyu (m),
        /// left: sol ayak (aynalanir), birth: olusma zamani (Time.time; gecmis icin daha kucuk).
        /// </summary>
        public static void AddPrint(Vector3 center, Vector3 normal, Vector3 forward, float length, PrimalPrint shape, bool front, bool left,
                                    float birth, float strength, PreySpecies species, bool running = false)
        {
            int cell = PrimalPrintShapes.Cell(shape, front);
            byte flags = (byte)((left ? FlagLeft : 0) | (front ? FlagFront : 0) | (running ? FlagRun : 0));
            I.Push(center, normal, forward, length, (byte)cell, flags, birth, strength, species, true);
        }

        /// <summary>Kan lekesi ekle. variant: PrimalPrintShapes.Blood*; dir: lekenin uzama yonu (gidis).</summary>
        public static void AddBlood(Vector3 pos, Vector3 normal, Vector3 dir, float size, int variant, float birth, float strength, PreySpecies species)
        {
            I.Push(pos, normal, dir, size, (byte)PrimalPrintShapes.BloodCell(variant), FlagBlood, birth, strength, species, variant != PrimalPrintShapes.BloodPool);
        }

        void Push(Vector3 pos, Vector3 normal, Vector3 forward, float size, byte cell, byte flags, float birth, float strength, PreySpecies sp, bool dedupe)
        {
            if (float.IsNaN(pos.x) || size <= 0.005f) return;
            birth += PrimalDung.JumpSeconds;   // cagiranlar Time.time verir; saat atlamalariyla oyun saatine cevir
            var c = GetChunk(pos, true);
            Vector3 n = normal.sqrMagnitude > 0.01f ? normal.normalized : Vector3.up;
            if (n.y < 0.2f) n = Vector3.up;
            forward.y = 0f;
            if (forward.sqrMagnitude < 1e-6f) forward = Vector3.forward;
            forward.Normalize();
            float yaw = Mathf.Atan2(forward.x, forward.z);
            if (yaw < 0f) yaw += Mathf.PI * 2f;
            byte spi = SpeciesIndex(sp);

            // ayni ayak ayni yere tekrar bastiysa (yerinde donme, cok yavas adim) yeni kayit acma, eskisini tazele
            if (dedupe)
            {
                float lim = size * 0.3f; lim *= lim;
                for (int i = c.Count - 1, k = 0; i >= 0 && k < 40; i--, k++)
                {
                    ref var q = ref c.P[i];
                    if (q.Cell != cell || q.Species != spi || ((q.Flags ^ flags) & FlagLeft) != 0) continue;
                    if ((q.Pos - pos).sqrMagnitude > lim) continue;
                    if (birth > q.Birth)
                    {
                        q.Birth = birth;
                        if (c.Mesh != null && i < c.Uploaded) c.Uploaded = i;   // bu kaydi yeniden yukle
                    }
                    return;
                }
            }

            if (c.Count == c.P.Length) System.Array.Resize(ref c.P, c.P.Length * 2);
            c.P[c.Count++] = new Print
            {
                Pos = pos,
                Nx = (short)Mathf.RoundToInt(Mathf.Clamp(n.x, -1f, 1f) * 32767f),
                Nz = (short)Mathf.RoundToInt(Mathf.Clamp(n.z, -1f, 1f) * 32767f),
                Yaw = (ushort)(Mathf.RoundToInt(yaw / (Mathf.PI * 2f) * 65536f) & 0xFFFF),
                SizeMm = (ushort)Mathf.Clamp(Mathf.RoundToInt(size * 1000f), 1, 65535),
                Birth = birth,
                Cell = cell, Flags = flags,
                Strength = (byte)Mathf.Clamp(Mathf.RoundToInt(strength * 255f), 1, 255),
                Species = spi
            };
            c.MinY = Mathf.Min(c.MinY, pos.y);
            c.MaxY = Mathf.Max(c.MaxY, pos.y);
            c.MaxSize = Mathf.Max(c.MaxSize, size);
            total++;
        }

        // ================================================================ sorgu

        /// <summary>Bir noktanin cevresindeki izleri gezer (cb false donerse durur).</summary>
        public static void ForEachNear(Vector3 p, float radius, System.Func<Print, bool> cb)
        {
            if (inst == null) return;
            var t = inst;
            int x0 = Mathf.FloorToInt((p.x - radius) / t.ChunkSize), x1 = Mathf.FloorToInt((p.x + radius) / t.ChunkSize);
            int z0 = Mathf.FloorToInt((p.z - radius) / t.ChunkSize), z1 = Mathf.FloorToInt((p.z + radius) / t.ChunkSize);
            float r2 = radius * radius;
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    Chunk c;
                    if (!t.chunks.TryGetValue(Key(x, z), out c)) continue;
                    for (int i = 0; i < c.Count; i++)
                    {
                        Vector3 d = c.P[i].Pos - p; d.y = 0f;
                        if (d.sqrMagnitude <= r2 && !cb(c.P[i])) return;
                    }
                }
        }

        /// <summary>Yaricap icindeki en taze iz (kan dahil). Yoksa false.</summary>
        public static bool FreshestNear(Vector3 p, float radius, out Print best)
        {
            Print b = default; bool found = false;
            ForEachNear(p, radius, q => { if (!found || q.Birth > b.Birth) { b = q; found = true; } return true; });
            best = b;
            return found;
        }

        // ================================================================ atlas

        static Texture2D atlas;
        static Task<byte[]> atlasTask;
        static int atlasW, atlasH;
        static readonly int AtlasId = Shader.PropertyToID("_PrimalTrackAtlas");
        static readonly int CellId = Shader.PropertyToID("_PrimalTrackCell");
        static readonly int NowId = Shader.PropertyToID("_PrimalTrackNow");
        static readonly int GlowId = Shader.PropertyToID("_PrimalTrackGlow");
        static readonly int GlowCenterId = Shader.PropertyToID("_PrimalTrackGlowCenter");
        static readonly int FadeId = Shader.PropertyToID("_PrimalTrackFade");
        static readonly int AgeId = Shader.PropertyToID("_PrimalTrackAge");

        public static Texture2D Atlas { get { return atlas; } }

        /// <summary>Atlasi hemen (ana is parcaciginda) uretir ve global olarak verir. Editor araclari / testler icin.</summary>
        public static Texture2D BuildAtlasNow(int cellPx)
        {
            int w, h;
            var data = PrimalPrintShapes.Build(cellPx, out w, out h);
            atlasW = w; atlasH = h;
            UploadAtlas(data);
            return atlas;
        }

        static void UploadAtlas(byte[] data)
        {
            if (atlas != null) DestroyImmediateSafe(atlas);
            atlas = new Texture2D(atlasW, atlasH, TextureFormat.RGBA32, true, true)
            {
                name = "PrimalTrackAtlas",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4,
                hideFlags = HideFlags.DontSave
            };
            atlas.SetPixelData(data, 0);   // yalnizca ust seviye; mip zinciri Apply ile uretilir
            atlas.Apply(true, true);
            SetGlobals();
        }

        static void SetGlobals()
        {
            if (atlas != null) Shader.SetGlobalTexture(AtlasId, atlas);
            Shader.SetGlobalVector(CellId, new Vector4(1f / PrimalPrintShapes.Cols, 1f / PrimalPrintShapes.Rows, 0, 0));
        }

        static void DestroyImmediateSafe(Object o)
        {
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

        void StartAtlas()
        {
            if (atlas != null || atlasTask != null) return;
            int px = Mathf.Clamp(AtlasCellPx, 32, 512);
            atlasW = PrimalPrintShapes.Cols * px; atlasH = PrimalPrintShapes.Rows * px;
            atlasTask = Task.Run(() => { int w, h; return PrimalPrintShapes.Build(px, out w, out h); });
        }

        void PollAtlas()
        {
            if (atlas != null || atlasTask == null || !atlasTask.IsCompleted) return;
            if (atlasTask.IsFaulted) { Debug.LogException(atlasTask.Exception); atlasTask = null; BuildAtlasNow(96); return; }
            UploadAtlas(atlasTask.Result);
            atlasTask = null;
        }

        // ================================================================ yasam dongusu

        float senseStart = -100f;
        Vector3 senseCenter;
        float nextInspect, nextRelease;
        bool triedFallback;

        void Awake()
        {
            if (inst != null && inst != this) { Destroy(gameObject); return; }
            inst = this;
            StartAtlas();
        }

        void OnDestroy()
        {
            if (inst != this) return;
            foreach (var c in chunkList) if (c.Mesh != null) DestroyImmediateSafe(c.Mesh);
            inst = null;
        }

        void Update()
        {
            StartAtlas();
            PollAtlas();
            RunPretrails();

            var player = LocalPlayer();
            var kb = Keyboard.current;
            // iz sezgisi (sari parlama) yetenek ister: kilitliyken izler yalnizca gozle takip edilir
            if (player != null && kb != null && kb.qKey.wasPressedThisFrame && !PrimalSkills.Has(player, PrimalSkills.TrackSense))
                PrimalSkills.NotKnownHint(PrimalSkills.TrackSense);
            else if (player != null && kb != null && kb.qKey.wasPressedThisFrame && Time.time > senseStart + SenseDuration + SenseCooldown)
            {
                senseStart = Time.time;
                PrimalSfx.Play2D(PrimalSfx.Id.Whoosh, 0.35f);
                PrimalHud.Toast("İz okunuyor...", new Color(1f, 0.75f, 0.4f));
            }
            float st = Time.time - senseStart;
            float glow = st < SenseDuration ? Mathf.Clamp01(st / 0.4f) * Mathf.Clamp01((SenseDuration - st) / 1.5f) : 0f;
            if (player != null) senseCenter = player.transform.position;

            PushShaderGlobals(PrimalDung.GameSeconds, glow);

            if (player != null && Time.time >= nextInspect)
            {
                nextInspect = Time.time + 0.1f;
                Inspect(player);
            }
        }

        void PushShaderGlobals(float now, float glow)
        {
            SetGlobals();
            Shader.SetGlobalFloat(NowId, now);
            Shader.SetGlobalFloat(GlowId, glow);
            Shader.SetGlobalVector(GlowCenterId, new Vector4(senseCenter.x, senseCenter.y, senseCenter.z, SenseRadius));
            Shader.SetGlobalVector(FadeId, new Vector4(PrintFade.x, PrintFade.y, BloodFade.x, BloodFade.y));
            Shader.SetGlobalVector(AgeId, new Vector4(AgeTauHours / 24f * Mathf.Max(60f, PrimalEcology.DayLength), OldStrength, 0, 0));
        }

        void LateUpdate()
        {
            if (Material == null && !triedFallback)
            {
                // sahnede malzeme atanmamissa (PrimalHuntGame.TrackMaterial) izler yine de gorunsun
                triedFallback = true;
                var sh = Shader.Find("Primal/Track");
                if (sh != null) Material = new Material(sh) { name = "M_Track (yedek)" };
            }
            if (Material == null || atlas == null) return;
            Vector3 cam = ViewPoint();
            DrawAround(cam, null);
            if (Time.time >= nextRelease)
            {
                nextRelease = Time.time + 2f;
                ReleaseFar(cam);
            }
        }

        static Vector3 ViewPoint()
        {
            var pl = LocalPlayer();
            if (pl != null) return pl.Cam.transform.position;
            var c = Camera.main;
            return c != null ? c.transform.position : Vector3.zero;
        }

        /// <summary>Gorus noktasinin cevresindeki parcalari ciz. cam null ise tum kameralar.</summary>
        public void DrawAround(Vector3 eye, Camera cam)
        {
            if (Material == null || atlas == null) return;
            float R = DrawDistance;
            int x0 = Mathf.FloorToInt((eye.x - R) / ChunkSize), x1 = Mathf.FloorToInt((eye.x + R) / ChunkSize);
            int z0 = Mathf.FloorToInt((eye.z - R) / ChunkSize), z1 = Mathf.FloorToInt((eye.z + R) / ChunkSize);
            var rp = new RenderParams(Material)
            {
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = true,
                camera = cam,
                layer = gameObject.layer
            };
            float R2 = (R + ChunkSize * 0.75f) * (R + ChunkSize * 0.75f);
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    float cx = (x + 0.5f) * ChunkSize - eye.x, cz = (z + 0.5f) * ChunkSize - eye.z;
                    if (cx * cx + cz * cz > R2) continue;
                    Chunk c;
                    if (!chunks.TryGetValue(Key(x, z), out c) || c.Count == 0) continue;
                    Sync(c);
                    rp.worldBounds = c.Mesh.bounds;
                    Graphics.RenderMesh(rp, c.Mesh, 0, Matrix4x4.identity);
                }
        }

        void ReleaseFar(Vector3 eye)
        {
            float lim = ReleaseDistance + ChunkSize;
            foreach (var c in chunkList)
            {
                if (c.Mesh == null) continue;
                float cx = (c.X + 0.5f) * ChunkSize - eye.x, cz = (c.Z + 0.5f) * ChunkSize - eye.z;
                if (cx * cx + cz * cz < lim * lim) continue;
                DestroyImmediateSafe(c.Mesh);
                c.Mesh = null; c.Uploaded = 0; c.Capacity = 0;   // veri (c.P) kalir
            }
        }

        // ================================================================ mesh

        [StructLayout(LayoutKind.Sequential)]
        struct Vtx
        {
            public Vector3 Pos;
            public Vector3 Nrm;
            public Vector4 Tan;
            public Vector4 Uv;
            public Vector4 Info;
        }

        static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Tangent, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4),
        };

        static Vtx[] scratch = new Vtx[1024];
        static int[] quadIdx = new int[0];
        const MeshUpdateFlags Quiet = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontNotifyMeshUsers | MeshUpdateFlags.DontResetBoneBounds;

        void Sync(Chunk c)
        {
            if (c.Mesh != null && c.Uploaded == c.Count) return;
            if (c.Mesh == null)
            {
                c.Mesh = new Mesh { name = "Tracks_" + c.X + "_" + c.Z, hideFlags = HideFlags.DontSave };
                c.Mesh.MarkDynamic();
                c.Capacity = 0;
            }
            if (c.Count > c.Capacity)
            {
                int cap = Mathf.Max(64, c.Capacity);
                while (cap < c.Count) cap *= 2;
                c.Capacity = cap;
                c.Mesh.SetVertexBufferParams(cap * 4, Layout);
                c.Mesh.SetIndexBufferParams(cap * 6, IndexFormat.UInt32);
                EnsureQuadIdx(cap);
                c.Mesh.SetIndexBufferData(quadIdx, 0, 0, cap * 6, Quiet);
                c.Uploaded = 0;
            }
            int from = c.Uploaded, n = c.Count - from;
            if (n > 0)
            {
                if (scratch.Length < n * 4) scratch = new Vtx[Mathf.NextPowerOfTwo(n * 4)];
                for (int i = 0; i < n; i++) BuildQuad(ref c.P[from + i], scratch, i * 4);
                c.Mesh.SetVertexBufferData(scratch, 0, from * 4, n * 4, 0, Quiet);
                c.Uploaded = c.Count;
            }
            float pad = c.MaxSize + 0.5f;
            var b = new Bounds();
            b.SetMinMax(new Vector3(c.X * ChunkSize - pad, c.MinY - pad, c.Z * ChunkSize - pad),
                        new Vector3((c.X + 1) * ChunkSize + pad, c.MaxY + pad, (c.Z + 1) * ChunkSize + pad));
            c.Mesh.SetSubMesh(0, new SubMeshDescriptor(0, c.Count * 6, MeshTopology.Triangles) { bounds = b, vertexCount = c.Count * 4 }, Quiet);
            c.Mesh.bounds = b;
        }

        static void EnsureQuadIdx(int cap)
        {
            if (quadIdx.Length >= cap * 6) return;
            int n = Mathf.NextPowerOfTwo(cap);
            quadIdx = new int[n * 6];
            for (int i = 0; i < n; i++)
            {
                int v = i * 4, t = i * 6;
                quadIdx[t] = v; quadIdx[t + 1] = v + 1; quadIdx[t + 2] = v + 2;
                quadIdx[t + 3] = v; quadIdx[t + 4] = v + 2; quadIdx[t + 5] = v + 3;
            }
        }

        static void BuildQuad(ref Print p, Vtx[] o, int at)
        {
            Vector3 n = p.Normal;
            Vector3 f = Vector3.ProjectOnPlane(p.Forward, n).normalized;
            Vector3 r = Vector3.Cross(n, f);                 // hayvanin sagi
            Vector3 T = p.Mirror ? -r : r;                   // hucre +x (ayagin dis yani) dunyada
            float side = p.Size / PrimalPrintShapes.Extent;
            Vector3 c = p.Pos + n * (0.025f + side * 0.02f);
            float w = Vector3.Dot(Vector3.Cross(n, T), f) >= 0f ? 1f : -1f;
            int cell = p.Cell;
            float cw = 1f / PrimalPrintShapes.Cols, ch = 1f / PrimalPrintShapes.Rows;
            float u0 = (cell % PrimalPrintShapes.Cols) * cw, v0 = (cell / PrimalPrintShapes.Cols) * ch;
            uint h = unchecked((uint)((int)(p.Pos.x * 73.13f) * 73856093 ^ (int)(p.Pos.z * 91.7f) * 19349663));
            var info = new Vector4(p.Birth, p.Blood ? 1f : 0f, p.Strength / 255f, (h & 1023) / 1023f);
            var tan = new Vector4(T.x, T.y, T.z, w);
            for (int k = 0; k < 4; k++)
            {
                float u = (k == 2 || k == 3) ? 1f : 0f, v = (k == 1 || k == 2) ? 1f : 0f;
                o[at + k] = new Vtx
                {
                    Pos = c + T * ((u - 0.5f) * side) + f * ((v - 0.5f) * side),
                    Nrm = n,
                    Tan = tan,
                    Uv = new Vector4(u0 + u * cw, v0 + v * ch, u, v),
                    Info = info
                };
            }
        }

        // ================================================================ hazir iz yollari (oyun basi / dogum)

        readonly List<PrimalTrailEmitter> pending = new List<PrimalTrailEmitter>();
        IEnumerator<int> running;
        PrimalTrailEmitter runningOwner;

        /// <summary>Hayvanin gecmis iz yolunu uretim sirasina koy (yakin hayvanlar once).</summary>
        public static void QueuePretrail(PrimalTrailEmitter e)
        {
            if (e != null && !I.pending.Contains(e)) I.pending.Add(e);
        }

        public static int PendingPretrails { get { return inst != null ? inst.pending.Count + (inst.running != null ? 1 : 0) : 0; } }

        void RunPretrails()
        {
            if (running == null && pending.Count == 0) return;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            double budget = Mathf.Max(0.5f, PretrailBudgetMs);
            Vector3 eye = ViewPoint();
            while (sw.Elapsed.TotalMilliseconds < budget)
            {
                if (running == null)
                {
                    pending.RemoveAll(e => e == null);
                    if (pending.Count == 0) break;
                    int bi = 0; float bd = float.MaxValue;
                    for (int i = 0; i < pending.Count; i++)
                    {
                        float d = (pending[i].transform.position - eye).sqrMagnitude;
                        if (d < bd) { bd = d; bi = i; }
                    }
                    runningOwner = pending[bi];
                    pending.RemoveAt(bi);
                    running = runningOwner.BuildPretrail();
                }
                bool more;
                try { more = runningOwner != null && running.MoveNext(); }
                catch (System.Exception ex) { Debug.LogException(ex); more = false; }
                if (!more) { running = null; runningOwner = null; }
            }
        }

        // ================================================================ iz okuma

        static PrimalPlayer LocalPlayer()
        {
            foreach (var p in PrimalPlayer.All)
                if (p != null && p.Cam != null && p.Cam.isActiveAndEnabled) return p;
            return null;
        }

        /// <summary>Bakilan izin bilgisi: tur, tazelik, gidis yonu.</summary>
        void Inspect(PrimalPlayer pl)
        {
            var hud = PrimalHud.Current;
            if (hud == null) return;
            Vector3 eye = pl.Cam.transform.position, fwd = pl.Cam.transform.forward;
            Print best = default; float bestScore = 0f; bool any = false;
            ForEachNear(eye, 8f, p =>
            {
                Vector3 to = p.Pos - eye;
                float d = to.magnitude;
                if (d > 8f || d < 0.3f) return true;
                float dot = Vector3.Dot(to / d, fwd);
                float need = 0.985f - Mathf.Clamp01(p.Size / Mathf.Max(0.5f, d)) * 0.2f;   // iri izlere daha genis bakis
                if (dot < Mathf.Min(need, 0.95f)) return true;
                float score = dot - d * 0.01f;
                if (score > bestScore) { bestScore = score; best = p; any = true; }
                return true;
            });
            if (!any) { hud.TrackText = null; return; }
            float a = PrimalDung.GameSeconds - best.Birth;
            string fresh = Freshness(a);
            var sp = SpeciesOf(best);
            string who = sp != null ? sp.DisplayName : "Bilinmeyen";
            bool canSense = PrimalSkills.Has(pl, PrimalSkills.TrackSense);
            if (!PrimalSkills.Has(pl, PrimalSkills.TrackReading))
            {
                // Iz Okuma yok: yalnizca gozle gorulen (iz var, yonu); tur ve tazelik okunamaz
                hud.TrackText = best.Blood ? "Kan izi" : "Ayak izi · " + Compass(best.Forward) + " yönüne gidiyor"
                              + (canSense && Time.time > senseStart + SenseDuration + SenseCooldown ? "  (Q: iz oku)" : "");
                return;
            }
            if (best.Blood)
                hud.TrackText = "Kan izi · " + who + " yaralı · " + fresh;
            else
            {
                string foot = best.Front ? (best.Mirror ? "sol ön" : "sağ ön") : (best.Mirror ? "sol arka" : "sağ arka");
                hud.TrackText = who + " izi (" + foot + ") · " + fresh + " · " + Compass(best.Forward) + " yönüne gidiyor"
                              + (canSense && Time.time > senseStart + SenseDuration + SenseCooldown ? "  (Q: iz oku)" : "");
            }
        }

        /// <summary>Izin yasi (oyun saniyesi) -> diskiyle ayni ifade ("yaklaşık 3 saat önce").</summary>
        public static string Freshness(float ageSec)
        {
            return PrimalDung.AgeWords(PrimalDung.RealToHours(Mathf.Max(0f, ageSec)));
        }

        static string Compass(Vector3 f)
        {
            float ang = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
            if (ang < 0f) ang += 360f;
            string[] names = { "kuzey", "kuzeydoğu", "doğu", "güneydoğu", "güney", "güneybatı", "batı", "kuzeybatı" };
            return names[Mathf.RoundToInt(ang / 45f) % 8];
        }

        // ================================================================ editor / test yardimcilari

        /// <summary>Tum veriyi ve GPU mesh'lerini temizler. YALNIZCA editor testleri icindir (oyunda izler asla silinmez).</summary>
        public void EditorResetForTests()
        {
            foreach (var c in chunkList) if (c.Mesh != null) DestroyImmediateSafe(c.Mesh);
            chunks.Clear(); chunkList.Clear(); total = 0;
            pending.Clear(); running = null; runningOwner = null;
        }

        /// <summary>Editor testleri: Awake calismayan gecici bir ornegi tekil ornek yapar.</summary>
        public static void EditorBind(PrimalTracks t) { inst = t; }

        /// <summary>Editor testleri: tum parcalarin mesh'lerini kurar ve dondurur (gecici MeshRenderer ile cizmek icin).</summary>
        public List<Mesh> EditorBuildMeshes()
        {
            var l = new List<Mesh>();
            foreach (var c in chunkList) if (c.Count > 0) { Sync(c); l.Add(c.Mesh); }
            return l;
        }

        /// <summary>Test cizimi icin shader globallerini verilen zamanla ayarlar.</summary>
        public void EditorPushGlobals(float now, float glow, Vector3 glowCenter)
        {
            senseCenter = glowCenter;
            PushShaderGlobals(now, glow);
        }
    }
}
