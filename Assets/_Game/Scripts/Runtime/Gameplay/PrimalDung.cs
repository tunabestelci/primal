using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace Primal.Gameplay
{
    /// <summary>
    /// Diski sistemi: hayvanlar duzenli diski birakir (PrimalPreyDung), hazir iz yollarina eski diskiler serpilir
    /// (PrimalTrailEmitter -> PretrailSegment). Diskinin yasi EKOLOJI SAATIYLE (oyun saati) olculur ve tam olarak bilinir
    /// (AgeHours); gorunus shader'da yasla surekli degisir: taze (koyu, islak parlak, buhar, sinek) -> saatlik (mat, koyu kabuk)
    /// -> bir gun+ (kuru, catlak, soluk gri) -> ufalanip kaybolur (LifeHours).
    ///  Performans: sabit havuz (MaxActive), yer kalmazsa en eski + en uzak geri kullanilir; tur/varyant basina tek
    ///  RenderMeshPrimitives cizimi (StructuredBuffer), ortak malzeme, kare basina ayirma yok; uzaktakiler cizilmez.
    ///  Inceleme: diskiye bak + [E]. "Dışkı Okuma" yetenegi yoksa yalnizca "Dışkı"; varsa tur + yaklasik yas.
    /// </summary>
    [DefaultExecutionOrder(210)]
    public class PrimalDung : MonoBehaviour
    {
        public const int MaxActive = 400;
        /// <summary>Bu yastan (oyun saati) sonra diski tamamen ufalanmis sayilir ve havuza doner.</summary>
        public const float LifeHours = 48f;
        const int Kinds = 4, Groups = Kinds * PrimalDungMeshes.Variants;

        static PrimalDung inst;
        public static PrimalDung I
        {
            get
            {
                if (inst == null)
                {
                    inst = FindAnyObjectByType<PrimalDung>();
                    if (inst == null) inst = new GameObject("PrimalDung").AddComponent<PrimalDung>();
                }
                return inst;
            }
        }
        public static bool Exists { get { return inst != null; } }

        [Tooltip("Diskilerin cizildigi en uzak mesafe (m)")]
        public float DrawDistance = 110f;
        [Tooltip("Sinek / buhar cizim mesafesi (m)")]
        public float FxDistance = 35f;
        [Tooltip("Inceleme mesafesi (m)")]
        public float InspectRange = 4.5f;

        struct DungDrop
        {
            public Vector3 Pos, Normal;
            public float Yaw, Size, Birth, Seed;
            public PreySpecies Species;
            public byte Kind, Variant;
            public bool Active;
        }

        readonly DungDrop[] drops = new DungDrop[MaxActive];
        int active;

        // ---------------------------------------------------------------- ekoloji saati (oyun saati, monoton)
        static float ecoHours, lastHour = -1f, lastClockT, jumpSec;
        static int clockFrame = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { ecoHours = 0f; lastHour = -1f; jumpSec = 0f; clockFrame = -1; inst = null; }

        /// <summary>
        /// Oturum basindan beri gecen oyun saati. PrimalEcology.Hour'u izler: normal akis + SetHour ile ileri atlama
        /// (geri bir saate ayarlamak = ertesi gunun o saati).
        /// </summary>
        public static float EcoHours { get { TickClock(); return ecoHours; } }

        static void TickClock()
        {
            if (clockFrame == Time.frameCount && Application.isPlaying) return;
            clockFrame = Time.frameCount;
            float h = PrimalEcology.Hour;
            if (lastHour < 0f) { lastHour = h; lastClockT = Time.time; return; }
            float d = Mathf.Repeat(h - lastHour, 24f);
            if (d > 23.5f) d = 0f;   // kucuk geri titresim
            // normal akistan fazlasi = saat atlamasi (SetHour / gun uzunlugu degisimi): iz saati de ayni kadar ileri gider
            float jump = d - RealToHours(Mathf.Max(0f, Time.time - lastClockT));
            if (jump > 0.01f) jumpSec += jump / 24f * Mathf.Max(60f, PrimalEcology.DayLength);
            lastHour = h; lastClockT = Time.time;
            ecoHours += d;
        }

        /// <summary>Saat atlamalarinin (SetHour) gercek saniye karsiligi toplami.</summary>
        public static float JumpSeconds { get { TickClock(); return jumpSec; } }

        /// <summary>Oyun saatiyle ayni akan saniye saati (Time.time + atlamalar). Ayak izleri yaslarini bununla olcer.</summary>
        public static float GameSeconds { get { TickClock(); return Time.time + jumpSec; } }

        /// <summary>Gercek saniyeyi oyun saatine cevirir.</summary>
        public static float RealToHours(float sec) { return sec / Mathf.Max(60f, PrimalEcology.DayLength) * 24f; }

        // ---------------------------------------------------------------- tur bilgisi

        public static DungKind KindOf(PreySpecies sp)
        {
            if (sp == null) return DungKind.Pellets;
            string n = sp.name + sp.DisplayName;
            if (n.Contains("Gastornis") || n.Contains("Compsognathus")) return DungKind.Bird;
            if (sp.Hunts) return DungKind.Scat;
            if (sp.WeightKg >= 800f || n.Contains("Protoceratops")) return DungKind.Pile;
            return DungKind.Pellets;
        }

        /// <summary>Diskinin boyu (m): vucut agirliginin kup kokuyle.</summary>
        public static float SizeOf(PreySpecies sp, float scale)
        {
            float w = sp != null ? Mathf.Max(1f, sp.WeightKg) : 100f;
            float k;
            switch (KindOf(sp))
            {
                case DungKind.Pile: k = 0.04f; break;
                case DungKind.Scat: k = 0.05f; break;
                case DungKind.Bird: k = 0.045f; break;
                default: k = 0.055f; break;   // topaklar: okunabilir olsun diye biraz iri
            }
            return Mathf.Clamp(k * Mathf.Pow(w, 1f / 3f) * Mathf.Clamp(scale, 0.3f, 2f), 0.05f, 1.2f);
        }

        /// <summary>Oyun gunu basina diski sayisi (otcul sik, yirtici seyrek).</summary>
        public static float DropsPerDay(PreySpecies sp)
        {
            if (sp == null) return 3f;
            var k = KindOf(sp);
            if (k == DungKind.Bird) return 3f;
            return sp.Hunts ? 1.5f : 4f;
        }

        // ---------------------------------------------------------------- birakma

        /// <summary>Hayvan simdi diski birakir (konum: hayvanin arkasi).</summary>
        public static void Drop(PreySpecies sp, float scale, Vector3 pos, float yaw)
        {
            I.Add(sp, scale, pos, yaw, EcoHours);
        }

        /// <summary>Hazir iz yolu parcasi: yolun uzunluguna gore olasilikla eski bir diski serper.</summary>
        public static void PretrailSegment(PreySpecies sp, float scale, Vector3 a, Vector3 b, float birthA, float birthB)
        {
            if (sp == null) return;
            float seg = Vector3.Distance(a, b);
            float spacing = sp.Hunts ? 240f : 95f;
            if (Random.value > seg / spacing) return;
            float t = Random.value;
            float birthReal = Mathf.Lerp(birthA, birthB, t);
            float ageH = RealToHours(Time.time - birthReal);
            if (ageH > LifeHours * 0.95f) return;
            Vector3 p = Vector3.Lerp(a, b, t);
            Vector3 d = b - a;
            float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            I.Add(sp, scale, p, yaw, EcoHours - ageH);
        }

        /// <summary>Belirli bir yasta diski ekler (testler / kurulum). Eklenen indeksi dondurur (-1: yer uygun degil).</summary>
        public int Add(PreySpecies sp, float scale, Vector3 pos, float yaw, float birthHours)
        {
            float h; Vector3 n;
            if (!PrimalWorld.GroundHeight(pos, out h, out n)) { h = pos.y; n = Vector3.up; }
            if (h < PrimalWorld.WaterLevel + 0.04f) return -1;   // suya dusen kaybolur
            int slot = FreeSlot();
            var kind = KindOf(sp);
            drops[slot] = new DungDrop
            {
                Pos = new Vector3(pos.x, h - 0.003f, pos.z),
                Normal = Vector3.Slerp(Vector3.up, n, 0.8f).normalized,
                Yaw = yaw + Random.Range(-40f, 40f),
                Size = SizeOf(sp, scale) * Random.Range(0.9f, 1.1f),
                Birth = birthHours,
                Seed = Random.value,
                Species = sp,
                Kind = (byte)kind,
                Variant = (byte)Random.Range(0, PrimalDungMeshes.Variants),
                Active = true,
            };
            dirty = true;
            return slot;
        }

        int FreeSlot()
        {
            if (active < MaxActive)
            {
                for (int i = 0; i < MaxActive; i++) if (!drops[i].Active) { active++; return i; }
            }
            // havuz dolu: en eski ve oyuncudan en uzak olani geri kullan
            Vector3 refPos = RefPosition();
            float now = EcoHours, best = float.MinValue; int bi = 0;
            for (int i = 0; i < MaxActive; i++)
            {
                float s = (now - drops[i].Birth) + Vector3.Distance(drops[i].Pos, refPos) / 8f;
                if (s > best) { best = s; bi = i; }
            }
            return bi;
        }

        // ---------------------------------------------------------------- sorgular (API)

        public static int Count { get { return inst != null ? inst.active : 0; } }

        /// <summary>Diskinin tam yasi (oyun saati). Gecersiz indeks: -1.</summary>
        public float AgeHours(int i) { return i >= 0 && i < MaxActive && drops[i].Active ? EcoHours - drops[i].Birth : -1f; }
        public PreySpecies SpeciesAt(int i) { return i >= 0 && i < MaxActive && drops[i].Active ? drops[i].Species : null; }
        public Vector3 PositionAt(int i) { return drops[i].Pos; }

        /// <summary>p'ye r icindeki en yakin diski (-1 yoksa).</summary>
        public int FindNear(Vector3 p, float r)
        {
            int bi = -1; float bd = r * r;
            for (int i = 0; i < MaxActive; i++)
            {
                if (!drops[i].Active) continue;
                float d = (drops[i].Pos - p).sqrMagnitude;
                if (d < bd) { bd = d; bi = i; }
            }
            return bi;
        }

        /// <summary>Yuvarlanmis, biraz belirsiz yas: "yaklaşık 3 saat önce".</summary>
        public static string AgeWords(float h)
        {
            if (h < 0.5f) return "çok taze, az önce";
            if (h < 1.5f) return "yaklaşık 1 saat önce";
            if (h < 9.5f) return "yaklaşık " + Mathf.RoundToInt(h) + " saat önce";
            if (h < 19f) return "yaklaşık " + Mathf.RoundToInt(h / 2f) * 2 + " saat önce";
            if (h < 30f) return "yaklaşık bir gün önce";
            if (h < 40f) return "bir günden de eski";
            return "neredeyse iki günlük";
        }

        /// <summary>Inceleme metni: yetenek yoksa yalnizca "Dışkı".</summary>
        public string Describe(int i, bool canRead)
        {
            if (!canRead) return "Dışkı";
            var sp = SpeciesAt(i);
            string who = sp != null ? sp.DisplayName + " dışkısı" : "Dışkı";
            return who + " · " + AgeWords(AgeHours(i));
        }

        // ---------------------------------------------------------------- inceleme

        int lookIdx = -1, shownIdx = -1, inspectedIdx = -1;
        float inspectUntil, nextLook;
        bool shownRead;
        string ownPrompt;

        static PrimalPlayer LocalPlayer()
        {
            foreach (var p in PrimalPlayer.All)
                if (p != null && p.Cam != null && p.Cam.isActiveAndEnabled) return p;
            return null;
        }

        int LookTarget(Camera cam)
        {
            Vector3 eye = cam.transform.position, fwd = cam.transform.forward;
            int bi = -1; float bs = 0f;
            for (int i = 0; i < MaxActive; i++)
            {
                if (!drops[i].Active) continue;
                Vector3 c = drops[i].Pos + drops[i].Normal * drops[i].Size * 0.15f;
                Vector3 to = c - eye;
                float d = to.magnitude;
                if (d > InspectRange + drops[i].Size || d < 0.2f) continue;
                float dot = Vector3.Dot(to / d, fwd);
                float need = Mathf.Cos(Mathf.Clamp(Mathf.Atan2(drops[i].Size * 0.6f + 0.12f, d), 0.03f, 0.5f));
                if (dot < need) continue;
                float s = dot - d * 0.01f;
                if (s > bs) { bs = s; bi = i; }
            }
            return bi;
        }

        void Update()
        {
            TickClock();
            var hud = PrimalHud.Current;
            var pl = LocalPlayer();
            if (hud == null || pl == null || pl.IsDown) { ReleasePrompt(hud); return; }
            if (Time.time >= nextLook) { nextLook = Time.time + 0.1f; lookIdx = LookTarget(pl.Cam); }
            if (lookIdx >= 0 && !drops[lookIdx].Active) lookIdx = -1;
            bool busy = !string.IsNullOrEmpty(hud.CarryLabel) || (!string.IsNullOrEmpty(hud.PromptText) && hud.PromptText != ownPrompt);
            if (lookIdx < 0 || busy) { ReleasePrompt(hud); return; }

            var kb = Keyboard.current;
            bool canRead = PrimalSkills.Has(pl, PrimalSkills.DungReading);
            if (pl.InputActive && kb != null && kb.eKey.wasPressedThisFrame)
            {
                inspectedIdx = lookIdx; inspectUntil = Time.time + 6f;
                PrimalSfx.Play2D(PrimalSfx.Id.Step, 0.25f);
                if (!canRead) PrimalSkills.NotKnownHint(PrimalSkills.DungReading);
            }
            bool showInfo = inspectedIdx == lookIdx && Time.time < inspectUntil;
            // metni yalnizca degisince kur (kare basina ayirma yok); yas metni saniyede bir tazelenir
            if (ownPrompt == null || shownIdx != lookIdx || shownRead != (showInfo && canRead) || (showInfo && Time.frameCount % 60 == 0)
                || (ownPrompt.StartsWith("[E]", System.StringComparison.Ordinal) == showInfo))
            {
                shownIdx = lookIdx; shownRead = showInfo && canRead;
                ownPrompt = showInfo ? Describe(lookIdx, canRead) : "[E] İncele  —  Dışkı";
            }
            hud.PromptText = ownPrompt;
        }

        void ReleasePrompt(PrimalHud hud)
        {
            if (hud != null && ownPrompt != null && hud.PromptText == ownPrompt) hud.PromptText = null;
            ownPrompt = null; shownIdx = -1;
        }

        // ---------------------------------------------------------------- cizim

        static readonly int InstId = Shader.PropertyToID("_DungInst");
        static readonly int NowId = Shader.PropertyToID("_PrimalDungNow");

        Material dungMat, fliesMat, steamMat;
        Mesh[] meshes;
        Mesh fliesMesh, steamMesh;
        GraphicsBuffer[] bufs;
        GraphicsBuffer fxBuf;
        Vector4[][] data;
        Vector4[] fxData;
        int[] counts;
        int fxCount;
        MaterialPropertyBlock[] mpbs;
        MaterialPropertyBlock fxMpb;
        bool dirty = true;
        float nextRebuild;
        Vector3 lastRef = new Vector3(1e6f, 0, 0);
        /// <summary>Testler: cizim / ayiklama icin referans noktasi (null = oyuncu / ana kamera).</summary>
        [System.NonSerialized] public Vector3? RefOverride;

        Vector3 RefPosition()
        {
            if (RefOverride.HasValue) return RefOverride.Value;
            var pl = LocalPlayer();
            if (pl != null) return pl.Cam.transform.position;
            var c = Camera.main;
            return c != null ? c.transform.position : Vector3.zero;
        }

        bool EnsureRender()
        {
            if (meshes != null && dungMat != null) return true;
            var sh = Shader.Find("Primal/Dung");
            dungMat = Resources.Load<Material>("PrimalDung");
            if (dungMat == null && sh != null) dungMat = new Material(sh) { name = "PrimalDung (runtime)" };
            if (dungMat == null) return false;
            fliesMat = new Material(dungMat) { name = "PrimalDungFlies" };
            fliesMat.SetFloat("_Mode", 1f);
            steamMat = Resources.Load<Material>("PrimalDungSteam");
            if (steamMat == null) { var ss = Shader.Find("Primal/DungSteam"); if (ss != null) steamMat = new Material(ss); }

            meshes = new Mesh[Groups];
            for (int k = 0; k < Kinds; k++)
                for (int v = 0; v < PrimalDungMeshes.Variants; v++)
                    meshes[k * PrimalDungMeshes.Variants + v] = PrimalDungMeshes.Make((DungKind)k, v);
            fliesMesh = PrimalDungMeshes.Flies();
            steamMesh = PrimalDungMeshes.Steam();
            bufs = new GraphicsBuffer[Groups];
            data = new Vector4[Groups][];
            counts = new int[Groups];
            mpbs = new MaterialPropertyBlock[Groups];
            for (int g = 0; g < Groups; g++)
            {
                bufs[g] = new GraphicsBuffer(GraphicsBuffer.Target.Structured, MaxActive * 3, 16);
                data[g] = new Vector4[MaxActive * 3];
                mpbs[g] = new MaterialPropertyBlock();
                mpbs[g].SetBuffer(InstId, bufs[g]);
            }
            fxBuf = new GraphicsBuffer(GraphicsBuffer.Target.Structured, MaxActive * 3, 16);
            fxData = new Vector4[MaxActive * 3];
            fxMpb = new MaterialPropertyBlock();
            fxMpb.SetBuffer(InstId, fxBuf);
            return true;
        }

        void ReleaseRender()
        {
            if (bufs != null) foreach (var b in bufs) if (b != null) b.Release();
            if (fxBuf != null) fxBuf.Release();
            bufs = null; fxBuf = null; meshes = null; dungMat = null;
        }

        void Awake()
        {
            if (inst != null && inst != this) { Destroy(gameObject); return; }
            inst = this;
        }

        void OnDisable() { ReleaseRender(); }
        void OnDestroy() { if (inst == this) inst = null; }

        void LateUpdate()
        {
            Render(RefPosition(), false);
        }

        /// <summary>Gorunur diskileri tamponlara yazar (gerekirse) ve cizer. force: hemen yeniden kur; onlyCamera: yalnizca bu kamerada (testler).</summary>
        public void Render(Vector3 refPos, bool force, Camera onlyCamera = null)
        {
            if (!EnsureRender()) return;
            float now = EcoHours;
            Shader.SetGlobalFloat(NowId, now);
            if (force || dirty || Time.unscaledTime >= nextRebuild || (refPos - lastRef).sqrMagnitude > 9f)
                Rebuild(refPos, now);

            var bounds = new Bounds(refPos, Vector3.one * (DrawDistance * 2f + 20f));
            for (int g = 0; g < Groups; g++)
            {
                if (counts[g] == 0) continue;
                var rp = new RenderParams(dungMat)
                {
                    worldBounds = bounds,
                    matProps = mpbs[g],
                    shadowCastingMode = ShadowCastingMode.On,
                    receiveShadows = true,
                    layer = 0,
                    camera = onlyCamera,
                };
                Graphics.RenderMeshPrimitives(rp, meshes[g], 0, counts[g]);
            }
            if (fxCount > 0)
            {
                var fb = new Bounds(refPos, Vector3.one * (FxDistance * 2f + 10f));
                var rp = new RenderParams(fliesMat) { camera = onlyCamera, worldBounds = fb, matProps = fxMpb, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
                Graphics.RenderMeshPrimitives(rp, fliesMesh, 0, fxCount);
                if (steamMat != null)
                {
                    var rs = new RenderParams(steamMat) { camera = onlyCamera, worldBounds = fb, matProps = fxMpb, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
                    Graphics.RenderMeshPrimitives(rs, steamMesh, 0, fxCount);
                }
            }
        }

        void Rebuild(Vector3 refPos, float now)
        {
            dirty = false;
            nextRebuild = Time.unscaledTime + 0.5f;
            lastRef = refPos;
            for (int g = 0; g < Groups; g++) counts[g] = 0;
            fxCount = 0;
            float dd = DrawDistance * DrawDistance, fd = FxDistance * FxDistance;
            for (int i = 0; i < MaxActive; i++)
            {
                if (!drops[i].Active) continue;
                float age = now - drops[i].Birth;
                if (age > LifeHours) { drops[i].Active = false; drops[i].Species = null; active--; continue; }
                float d2 = (drops[i].Pos - refPos).sqrMagnitude;
                if (d2 > dd) continue;
                var p = drops[i];
                var a = new Vector4(p.Pos.x, p.Pos.y, p.Pos.z, p.Yaw * Mathf.Deg2Rad);
                var b = new Vector4(p.Size, p.Birth, p.Seed, p.Kind);
                var c = new Vector4(p.Normal.x, p.Normal.y, p.Normal.z, 0f);
                int g = p.Kind * PrimalDungMeshes.Variants + p.Variant;
                int o = counts[g] * 3;
                data[g][o] = a; data[g][o + 1] = b; data[g][o + 2] = c;
                counts[g]++;
                if (age < 6f && d2 < fd)
                {
                    int f = fxCount * 3;
                    fxData[f] = a; fxData[f + 1] = b; fxData[f + 2] = c;
                    fxCount++;
                }
            }
            for (int g = 0; g < Groups; g++) if (counts[g] > 0) bufs[g].SetData(data[g], 0, 0, counts[g] * 3);
            if (fxCount > 0) fxBuf.SetData(fxData, 0, 0, fxCount * 3);
        }

        // ---------------------------------------------------------------- testler

        /// <summary>Editor testleri: tum diskileri siler.</summary>
        public void EditorClear()
        {
            for (int i = 0; i < MaxActive; i++) { drops[i].Active = false; drops[i].Species = null; }
            active = 0; dirty = true;
        }

        /// <summary>Editor testleri: ekoloji saatini dogrudan ayarlar (yalnizca cizim / yas icin).</summary>
        public static void EditorSetClock(float hours) { ecoHours = hours; lastHour = PrimalEcology.Hour; clockFrame = Time.frameCount; }
    }
}
