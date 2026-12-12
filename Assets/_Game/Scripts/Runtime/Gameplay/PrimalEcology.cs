using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Adanin ekolojisi: her turun yurdu (biyom), adadaki suru sayisi, gunluk duzeni, avladigi hayvanlar ve
    /// bolge kavgasi egilimi. Tek bir tabloda tutulur; editor (PrimalEcologySetup.Apply) tur varliklarina yazar,
    /// oyun basinda da (PrimalHuntGame) ayarlanmamis turlere ayni degerler verilir - boylece kurulum unutulsa da calisir.
    /// Ayrica nehir suyu sorgusu (nehir yatagi deniz seviyesinin ustunde: yukseklik testi yetmez).
    /// </summary>
    public static class PrimalEcology
    {
        public struct Eco
        {
            public string Id;
            public PrimalBiome[] Biomes;
            public int Herds;
            public float HomeRadius;          // 0 = govdeye gore otomatik
            public bool Hunts;
            public Vector2 PreyWeight;
            public Vector2 HuntInterval;
            public float Territorial;
            public Vector2 DrinkInterval;
            public Vector2 DrinkTime;
            public bool SingleFile;
        }

        static Eco E(string id, int herds, PrimalBiome[] biomes, bool singleFile, float homeR = 0f)
        {
            return new Eco
            {
                Id = id, Herds = herds, Biomes = biomes, SingleFile = singleFile, HomeRadius = homeR,
                PreyWeight = new Vector2(2f, 600f), HuntInterval = new Vector2(80f, 170f),
                DrinkInterval = new Vector2(240f, 420f), DrinkTime = new Vector2(10f, 18f),
            };
        }

        static Eco Pred(Eco e, Vector2 preyW, Vector2 huntIv, float territorial)
        {
            e.Hunts = true; e.PreyWeight = preyW; e.HuntInterval = huntIv; e.Territorial = territorial;
            return e;
        }

        static Eco Terr(Eco e, float territorial) { e.Territorial = territorial; return e; }
        static Eco Drink(Eco e, float a, float b, float ta, float tb) { e.DrinkInterval = new Vector2(a, b); e.DrinkTime = new Vector2(ta, tb); return e; }

        const PrimalBiome Me = PrimalBiome.Meadow, Ju = PrimalBiome.Jungle, Co = PrimalBiome.Conifer, 
                          Ba = PrimalBiome.Badlands, Gr = PrimalBiome.Grove, La = PrimalBiome.Lagoon, Tu = PrimalBiome.Tundra;

        /// <summary>
        /// Tur tablosu (kimlik = varlik adi "Species_X" icindeki X). Suru sayilari ~140 hayvan verir:
        /// yaygin otculler kalabalik surulerle, yirticilar yalniz ya da kucuk surulerle, devler nadir.
        /// </summary>
        public static readonly Eco[] Table =
        {
            // kademe 1: kalabalik, kolay
            Drink(E("Hipparion", 5, new[] { Me, Ba }, false), 200f, 360f, 8f, 14f),
            Terr(Drink(E("Compsognathus", 3, new[] { Ju, Gr }, false, 60f), 180f, 320f, 6f, 10f), 0f),
            Terr(Drink(E("Protoceratops", 4, new[] { Ba, Me }, false), 220f, 400f, 8f, 14f), 0.15f),
            // kademe 2
            Drink(E("Megaloceros", 4, new[] { Co, Tu, Me }, true), 240f, 420f, 10f, 16f),
            Pred(Drink(E("Entelodon", 3, new[] { Gr, Ju }, true, 110f), 220f, 380f, 10f, 16f), new Vector2(2f, 160f), new Vector2(150f, 300f), 0.45f),
            Terr(Drink(E("Glyptodon", 3, new[] { La, Me }, true), 260f, 460f, 12f, 20f), 0.1f),
            Pred(Drink(E("DireWolf", 2, new[] { Tu, Co }, false, 200f), 220f, 380f, 8f, 12f), new Vector2(3f, 700f), new Vector2(70f, 150f), 0.3f),
            Pred(Drink(E("Velociraptor", 2, new[] { Ba, Ju }, false, 170f), 220f, 380f, 6f, 10f), new Vector2(2f, 200f), new Vector2(60f, 130f), 0.2f),
            // kademe 3
            Pred(Drink(E("Gastornis", 3, new[] { Ju, Gr }, true, 130f), 240f, 420f, 8f, 12f), new Vector2(2f, 130f), new Vector2(100f, 200f), 0.3f),
            Pred(Drink(E("Smilodon", 3, new[] { Gr, Co, Me }, true, 170f), 260f, 440f, 8f, 12f), new Vector2(40f, 900f), new Vector2(90f, 180f), 0.4f),
            Drink(E("Parasaurolophus", 2, new[] { La, Ju }, true), 220f, 400f, 12f, 20f),
            Pred(Drink(E("CaveBear", 2, new[] { Co, Tu }, true, 140f), 280f, 480f, 10f, 16f), new Vector2(30f, 650f), new Vector2(160f, 300f), 0.5f),
            // kademe 4: devler
            Terr(Drink(E("Mammoth", 3, new[] { Tu }, true), 260f, 460f, 14f, 22f), 0.2f),
            Terr(Drink(E("WoollyRhino", 2, new[] { Tu }, true), 260f, 460f, 12f, 18f), 0.45f),
            Terr(Drink(E("Triceratops", 2, new[] { Ba, Me }, true), 280f, 480f, 12f, 20f), 0.3f),
            Terr(Drink(E("Stegosaurus", 2, new[] { Ju, Gr }, true), 280f, 480f, 12f, 20f), 0.15f),
            Terr(Drink(E("Megatherium", 2, new[] { Ju, Gr, La }, true), 280f, 480f, 12f, 20f), 0.1f),
            Terr(Drink(E("Ankylosaurus", 2, new[] { Ba }, true), 280f, 480f, 12f, 20f), 0.15f),
            // kademe 5
            Pred(Drink(E("TRex", 1, new[] { Ju, Ba }, true, 240f), 300f, 520f, 10f, 16f), new Vector2(100f, 9000f), new Vector2(120f, 240f), 0.6f),
        };

        /// <summary>Tur kimligi: varlik adi "Species_X" -> "X".</summary>
        public static string IdOf(PreySpecies s)
        {
            if (s == null) return "";
            string n = s.name;
            return n.StartsWith("Species_") ? n.Substring(8) : n;
        }

        public static bool Find(string id, out Eco eco)
        {
            foreach (var e in Table) if (e.Id == id) { eco = e; return true; }
            eco = default(Eco);
            return false;
        }

        /// <summary>Tur ekoloji ayarlari bos mu (kurulum hic yapilmamis)?</summary>
        public static bool Unconfigured(PreySpecies s)
        {
            return s != null && (s.HomeBiomes == null || s.HomeBiomes.Length == 0) && s.Herds <= 0;
        }

        /// <summary>Tablodaki degerleri tura yazar. force=false ise yalnizca hic ayarlanmamis turlere. Yazildiysa true.</summary>
        public static bool Fill(PreySpecies s, bool force)
        {
            if (s == null) return false;
            if (!force && !Unconfigured(s)) return false;
            if (!Find(IdOf(s), out var e)) return false;
            s.HomeBiomes = (PrimalBiome[])e.Biomes.Clone();
            s.Herds = e.Herds;
            s.HomeRadius = e.HomeRadius;
            s.Hunts = e.Hunts;
            s.PreyWeight = e.PreyWeight;
            s.HuntInterval = e.HuntInterval;
            s.Territorial = e.Territorial;
            s.DrinkInterval = e.DrinkInterval;
            s.DrinkTime = e.DrinkTime;
            s.SingleFile = e.SingleFile;
            return true;
        }

        /// <summary>Tur bu biyomda yasar mi (biyom listesi bossa her yer).</summary>
        public static bool IsHome(PreySpecies s, PrimalBiome b)
        {
            if (s == null || s.HomeBiomes == null || s.HomeBiomes.Length == 0) return true;
            return System.Array.IndexOf(s.HomeBiomes, b) >= 0;
        }

        // ================================================================ gunluk saat (gece/gunduz), ruzgar, etkinlik duzeni

        /// <summary>Bir oyun gununun gercek suresi (sn). Sahnede gece/gunduz dongusu yok: ekoloji kendi saatini tutar.</summary>
        public static float DayLength = 1200f;
        static float clockHour0 = 9f, clockT0;
        /// <summary>Disaridan saat kaynagi (ileride bir gece/gunduz sistemi baglanirsa: 0..24 dondurur).</summary>
        public static System.Func<float> ExternalHour;

        /// <summary>Gunun saati 0..24 (oyun zamaniyla akar; Time.timeScale ile hizlanir).</summary>
        public static float Hour
        {
            get
            {
                if (ExternalHour != null) return Mathf.Repeat(ExternalHour(), 24f);
                return Mathf.Repeat(clockHour0 + (Time.time - clockT0) / Mathf.Max(1f, DayLength) * 24f, 24f);
            }
        }

        /// <summary>Saati ayarlar (test / hikaye).</summary>
        public static void SetHour(float h) { clockHour0 = h; clockT0 = Time.time; }

        /// <summary>Gun isigi 0 (gece) .. 1 (gunduz); safak 5-7, aksam 19-21 arasi yumusak gecis.</summary>
        public static float Daylight { get { return DaylightAt(Hour); } }
        public static float DaylightAt(float h) { return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(5f, 7f, h)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(19f, 21f, h))); }
        /// <summary>Alacakaranlik (safak 6, aksam 20 civari tepe) 0..1.</summary>
        public static float Twilight { get { float h = Hour; return Mathf.Max(Bell(h, 6f, 1.4f), Bell(h, 20f, 1.4f)); } }
        /// <summary>Oglen sicagi (13:30 civari tepe) 0..1: gunduzculer golgede dinlenir.</summary>
        public static float Heat { get { return Bell(Hour, 13.5f, 2.2f); } }
        public static bool IsNight { get { return Daylight < 0.3f; } }
        /// <summary>Yirtici av etkinligi 0..1: aksam / safak alacakaranligi ve gece yuksek, gunduz ~0 (yirticinin normal av saatleri).</summary>
        public static float PredatorActivity { get { return Mathf.Clamp01(Mathf.Max(Twilight, 1f - Daylight)); } }
        /// <summary>Normal av saati mi (yaklasik 18:45 - 07:15)?</summary>
        public static bool IsHuntTime { get { return PredatorActivity > 0.45f; } }
        /// <summary>Sayim icin gunun dilimi: dawn 5-8, day 8-18, dusk 18-21.5, night.</summary>
        public static string TimeBucket
        {
            get
            {
                float h = Hour;
                if (h >= 5f && h < 8f) return "dawn";
                if (h >= 8f && h < 18f) return "day";
                if (h >= 18f && h < 21.5f) return "dusk";
                return "night";
            }
        }
        static float Bell(float h, float c, float w) { float d = Mathf.Abs(Mathf.DeltaAngle(h * 15f, c * 15f)) / 15f; return Mathf.Exp(-d * d / (w * w)); }

        /// <summary>Uyku baskisi 0..1 (gunluk duzene gore): gunduzcu gece, gececi gunduz, alacakaranlikci oglen ve gece yarisindan sonra uyur.</summary>
        public static float SleepDrive(PrimalDiel d)
        {
            float day = Daylight, h = Hour;
            switch (d)
            {
                case PrimalDiel.Nocturnal: return Mathf.Clamp01(day * 1.1f - Twilight * 0.4f);
                case PrimalDiel.Crepuscular: return Mathf.Clamp01(Bell(h, 13f, 3f) * 0.9f + Bell(h, 2.5f, 1.8f) * 0.85f);
                case PrimalDiel.Cathemeral: return 0.3f + (1f - day) * 0.3f;
                default: return Mathf.Clamp01((1f - day) * 1.05f);
            }
        }

        /// <summary>Ruzgarin estigi yon (yatay, birim; yavasca doner). Koku ruzgarla tasinir: avci avin ruzgar altindan yaklasir.</summary>
        public static Vector3 Wind
        {
            get
            {
                float a = (35f + Mathf.Sin(Time.time / 420f) * 70f + Mathf.Sin(Time.time / 97f) * 15f) * Mathf.Deg2Rad;
                return new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
            }
        }

        static readonly System.Collections.Generic.Dictionary<PreySpecies, PrimalDiel> dielCache = new System.Collections.Generic.Dictionary<PreySpecies, PrimalDiel>();

        /// <summary>Turun gunluk duzeni (varlikta Auto ise tablodan).</summary>
        public static PrimalDiel DielOf(PreySpecies s)
        {
            if (s == null) return PrimalDiel.Diurnal;
            if (s.Diel != PrimalDiel.Auto) return s.Diel;
            PrimalDiel d;
            if (dielCache.TryGetValue(s, out d)) return d;
            switch (IdOf(s))
            {
                case "Smilodon": case "CaveBear": d = PrimalDiel.Nocturnal; break;
                // yirticilar aksam / gece avlanir (normal duzen); gunduz ancak caresizken
                case "DireWolf": case "Velociraptor": case "TRex": case "Gastornis": d = PrimalDiel.Crepuscular; break;
                case "Entelodon": case "Megatherium": d = PrimalDiel.Cathemeral; break;
                default: d = PrimalDiel.Diurnal; break;
            }
            dielCache[s] = d;
            return d;
        }

        // ================================================================ harita onbellegi

        static PrimalWorldMap map;
        static float nextFind = -1f;

        /// <summary>
        /// Dunya haritasi (seyrek aranir: sahnede yoksa her karede FindAnyObjectByType yapilmasin).
        /// </summary>
        public static PrimalWorldMap Map
        {
            get
            {
                if (map == null && Time.realtimeSinceStartup >= nextFind)
                {
                    nextFind = Time.realtimeSinceStartup + 3f;
                    map = PrimalWorldMap.I;
                }
                return map;
            }
        }

        /// <summary>Haritada biyom verisi var mi (seyrek aramayla).</summary>
        public static bool MapReady
        {
            get { var m = Map; return m != null && m.Biomes != null && m.Biomes.Length == m.Res * m.Res && m.Res > 0; }
        }

        /// <summary>Referans ada: yaricap 750 m'lik daire (m2). Nufus kotalari kara alanina gore olceklenir.</summary>
        const float RefLandArea = 1767000f;
        static float areaScale = -1f;
        static PrimalWorldMap areaMap;

        /// <summary>Kara alani / referans alan (0.3..1.25). Harita yoksa 1. Suru sayilari bununla carpilir.</summary>
        public static float AreaScale
        {
            get
            {
                var m = Map;
                if (m == null || !MapReady) return 1f;
                if (areaScale < 0f || areaMap != m)
                {
                    int land = 0;
                    foreach (byte b in m.Biomes) if (b != (byte)PrimalBiome.Water) land++;
                    float cell = 2f * m.Half / m.Res;
                    areaScale = Mathf.Clamp(land * cell * cell / RefLandArea, 0.3f, 1.25f);
                    areaMap = m;
                }
                return areaScale;
            }
        }

        /// <summary>Onbellekleri sifirlar (editor testleri, ada yeniden kurulunca).</summary>
        public static void ResetCache()
        {
            map = null; nextFind = -1f; areaScale = -1f; areaMap = null;
            riverMap = null; riverRef = null; segBox = null;
            pondsDone = false; ponds.Clear();
        }

        // ================================================================ nehir suyu

        static PrimalWorldMap riverMap;
        static Vector3[] riverRef;
        static Vector4[] segBox;      // her parca icin x0, z0, x1, z1 (yari genislik payiyla)
        static Vector4 allBox;
        /// <summary>Bundan genis "nehir" noktalari lagun merkezidir (deniz seviyesi: yukseklik testi yakalar).</summary>
        const float MaxRiverHalfWidth = 40f;

        static void BuildRiver(PrimalWorldMap m)
        {
            riverMap = m;
            riverRef = m.RiverLine;
            int n = m.RiverLine.Length;
            segBox = new Vector4[Mathf.Max(0, n - 1)];
            allBox = new Vector4(float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
            for (int i = 0; i < n - 1; i++)
            {
                Vector3 a = m.RiverLine[i], b = m.RiverLine[i + 1];
                float hw = Mathf.Max(HalfWidth(m, i), HalfWidth(m, i + 1)) + 4f;
                var box = new Vector4(Mathf.Min(a.x, b.x) - hw, Mathf.Min(a.z, b.z) - hw, Mathf.Max(a.x, b.x) + hw, Mathf.Max(a.z, b.z) + hw);
                segBox[i] = box;
                if (HalfWidth(m, i) > MaxRiverHalfWidth || HalfWidth(m, i + 1) > MaxRiverHalfWidth) continue;
                allBox.x = Mathf.Min(allBox.x, box.x); allBox.y = Mathf.Min(allBox.y, box.y);
                allBox.z = Mathf.Max(allBox.z, box.z); allBox.w = Mathf.Max(allBox.w, box.w);
            }
            // gecit sayilan yerler: haritanin gecitleri + hayvan patikalarinin nehri kestigi noktalar
            crossings.Clear();
            if (m.Fords != null) crossings.AddRange(m.Fords);
            if (m.Paths != null)
                foreach (var gp in m.Paths)
                {
                    if (gp == null || gp.Points == null) continue;
                    foreach (var p in gp.Points)
                    {
                        if (!InRiverRaw(m, p, 0f, out float _)) continue;
                        bool near = false;
                        foreach (var c in crossings) if ((c.x - p.x) * (c.x - p.x) + (c.z - p.z) * (c.z - p.z) < 100f) { near = true; break; }
                        if (!near) crossings.Add(p);
                    }
                }
        }

        static readonly System.Collections.Generic.List<Vector3> crossings = new System.Collections.Generic.List<Vector3>();

        static float HalfWidth(PrimalWorldMap m, int i)
        {
            return m.RiverHalfWidth != null && i < m.RiverHalfWidth.Length ? m.RiverHalfWidth[i] : 6f;
        }

        static Transform cave; static float caveLookAt = -99f;

        /// <summary>
        /// Nokta magaranin (dag kutlesi + giris koridoru) icinde mi? margin: m cinsinden ek pay.
        /// Magara yoksa false. PrimalIslandBuilder.BuildCave ile ayni yerel olculer (elips 46x38, koridor x -95..-40).
        /// </summary>
        public static bool InCave(Vector3 p, float margin = 0f)
        {
            if (cave == null)
            {
                if (Time.unscaledTime - caveLookAt < 5f && caveLookAt >= 0f) return false;
                caveLookAt = Time.unscaledTime;
                var g = GameObject.Find("Magara");
                if (g == null) return false;
                cave = g.transform;
            }
            Vector3 l = Quaternion.Inverse(cave.rotation) * (p - cave.position);
            float ex = 46f + margin, ez = 38f + margin;
            if ((l.x / ex) * (l.x / ex) + (l.z / ez) * (l.z / ez) <= 1f) return true;
            return l.x > -95f - margin && l.x < -40f && Mathf.Abs(l.z + 3.5f) < 9f + margin;
        }

        /// <summary>Nokta karada mi: ada yaricapinin (margin m) icinde ve zemini deniz seviyesinin ustunde.</summary>
        public static bool OnLand(Vector3 p, float margin = 25f)
        {
            if (new Vector2(p.x, p.z).magnitude > PrimalWorld.IslandRadius - margin) return false;
            float h; Vector3 n;
            Vector3 q = p; q.y = 300f;
            if (!PrimalWorld.GroundHeight(q, out h, out n)) return false;
            return h > PrimalWorld.WaterLevel + 0.6f;
        }

        /// <summary>p karada degilse ada merkezine dogru ilk kara noktasi (bulamazsa p).</summary>
        public static Vector3 ToLand(Vector3 p, float margin = 40f)
        {
            if (OnLand(p, margin)) return p;
            Vector3 c = new Vector3(p.x, 0f, p.z);
            float r = c.magnitude;
            if (r < 1f) return p;
            Vector3 dir = c / r;
            for (float d = Mathf.Min(r, PrimalWorld.IslandRadius - margin); d > 0f; d -= 15f)
            {
                Vector3 q = dir * d;
                float h; Vector3 n;
                q.y = 300f;
                if (OnLand(q, margin) && PrimalWorld.GroundHeight(q, out h, out n)) { q.y = h; return q; }
            }
            return p;
        }

        /// <summary>Bu tur magaraya girebilir mi (yalnizca magara ayisi).</summary>
        public static bool CaveDweller(PreySpecies s) { return s != null && IdOf(s) == "CaveBear"; }

        /// <summary>
        /// Nokta nehir suyunun icinde mi (orta cizgiye uzaklik &lt; yari genislik + pay)? Sig gecitler (Fords) haric.
        /// Harita yoksa false.
        /// </summary>
        public static bool InRiver(Vector3 p, float margin = 0f)
        {
            var m = Map;
            if (m == null || m.RiverLine == null || m.RiverLine.Length < 2) return false;
            if (riverMap != m || riverRef != m.RiverLine || segBox == null) BuildRiver(m);
            float hw;
            if (!InRiverRaw(m, p, margin, out hw)) return false;
            // sig gecit / patika gecisi: hayvanlar buradan karsiya gecer
            float fr = hw + 6f;
            foreach (var f in crossings)
            {
                float fx = f.x - p.x, fz = f.z - p.z;
                if (fx * fx + fz * fz < fr * fr) return false;
            }
            return true;
        }

        static bool InRiverRaw(PrimalWorldMap m, Vector3 p, float margin, out float hw)
        {
            hw = 0f;
            if (p.x < allBox.x - margin || p.z < allBox.y - margin || p.x > allBox.z + margin || p.z > allBox.w + margin) return false;
            var line = m.RiverLine;
            for (int i = 0; i < segBox.Length; i++)
            {
                var bx = segBox[i];
                if (p.x < bx.x - margin || p.z < bx.y - margin || p.x > bx.z + margin || p.z > bx.w + margin) continue;
                float h0 = HalfWidth(m, i), h1 = HalfWidth(m, i + 1);
                if (h0 > MaxRiverHalfWidth || h1 > MaxRiverHalfWidth) continue;
                float ax = line[i].x, az = line[i].z;
                float dx = line[i + 1].x - ax, dz = line[i + 1].z - az;
                float len2 = dx * dx + dz * dz;
                float t = len2 > 1e-4f ? Mathf.Clamp01(((p.x - ax) * dx + (p.z - az) * dz) / len2) : 0f;
                float cx = ax + dx * t - p.x, cz = az + dz * t - p.z;
                hw = Mathf.Lerp(h0, h1, t) + margin;
                if (cx * cx + cz * cz >= hw * hw) continue;
                return true;
            }
            return false;
        }

        // ---- goletler (yuzeyi carpistiricisiz su duzlemleri: nehir / deniz testi yakalamaz)
        static readonly System.Collections.Generic.List<Bounds> ponds = new System.Collections.Generic.List<Bounds>();
        static PrimalWorldMap pondMap;
        static bool pondsDone;

        // donmus goller (buz yuzeyi carpistiricili: zemin isini buza carpar) — hayvanlar buraya gitmez / yatmaz
        static readonly System.Collections.Generic.List<Bounds> iceLakes = new System.Collections.Generic.List<Bounds>();
        static Transform lakeRoot;
        static bool lakeRootFound;

        static void BuildPonds()
        {
            pondsDone = true;
            pondMap = Map;
            ponds.Clear();
            iceLakes.Clear();
            // goller adanin "Goller" kokunde; yoksa (eski sahne) tum sahne taranir
            var root = GameObject.Find("Goller");
            lakeRoot = root != null ? root.transform : null;
            lakeRootFound = lakeRoot != null;
            var rs = root != null ? root.GetComponentsInChildren<MeshRenderer>() : Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
            foreach (var r in rs)
            {
                var mat = r.sharedMaterial;
                if (mat == null) continue;
                string mn = mat.name.ToLowerInvariant();
                var b = r.bounds;
                if (b.size.y > 1.5f || b.size.x > 600f || b.size.z > 600f) continue;   // okyanus / dalga degil, duz golet yuzeyi
                if (mn.Contains("water")) ponds.Add(b);
                else if (root != null && mn.Contains("ice")) iceLakes.Add(b);
            }
        }

        static void EnsurePonds()
        {
            // ada yeniden kurulduysa (goller koku yok edildi) ya da harita degistiyse yeniden topla
            if (!pondsDone || pondMap != Map || (lakeRootFound && lakeRoot == null)) BuildPonds();
        }

        /// <summary>Nokta bir donmus golun buzunun ustunde mi (kiyidaki kuru zemin haric)?</summary>
        public static bool OnIce(Vector3 p)
        {
            EnsurePonds();
            if (iceLakes.Count == 0) return false;
            bool inBox = false;
            for (int i = 0; i < iceLakes.Count && !inBox; i++)
            {
                var b = iceLakes[i];
                inBox = p.x >= b.min.x && p.x <= b.max.x && p.z >= b.min.z && p.z <= b.max.z;
            }
            if (!inBox) return false;
            Vector3 q = p; q.y = 300f;
            float h; Vector3 n;
            if (!PrimalWorld.GroundHeight(q, out h, out n)) return false;
            for (int i = 0; i < iceLakes.Count; i++)
            {
                var b = iceLakes[i];
                if (p.x < b.min.x || p.x > b.max.x || p.z < b.min.z || p.z > b.max.z) continue;
                if (h <= b.max.y + 0.08f) return true;
            }
            return false;
        }

        /// <summary>
        /// Ucuz on eleme: nokta (r payiyla) herhangi bir suya yakin olabilir mi? (deniz kiyisi yuksekligi, nehir seridi,
        /// golet / donmus gol kutulari). false ise WaterDepth isin atmadan kuru sayilabilir.
        /// </summary>
        public static bool NearWater(Vector3 p, float groundY, float r)
        {
            if (groundY < PrimalWorld.WaterLevel + 2f) return true;
            EnsurePonds();
            for (int i = 0; i < ponds.Count; i++)
            {
                var b = ponds[i];
                if (p.x >= b.min.x - r && p.x <= b.max.x + r && p.z >= b.min.z - r && p.z <= b.max.z + r) return true;
            }
            for (int i = 0; i < iceLakes.Count; i++)
            {
                var b = iceLakes[i];
                if (p.x >= b.min.x - r && p.x <= b.max.x + r && p.z >= b.min.z - r && p.z <= b.max.z + r) return true;
            }
            return InRiver(p, r);
        }

        /// <summary>
        /// Su derinligi (m) = su yuzeyi - zemin; kuru yerde negatif (su seviyesinin ne kadar ustunde). Nehir (gecitler
        /// haric) +1. Donmus golun buzu +0.5 (yurunebilir ama hayvanlar hedef secmez). Zemin yoksa -10.
        /// </summary>
        public static float WaterDepth(Vector3 p) { return WaterDepth(p, true); }

        /// <summary>Su derinligi; ice = false iken donmus gol buzu kuru sayilir (buzda kalan hayvan yuruyup cikabilsin).</summary>
        public static float WaterDepth(Vector3 p, bool ice)
        {
            if (InRiver(p)) return 1f;
            Vector3 q = p; q.y = 300f;
            float h; Vector3 n;
            if (!PrimalWorld.GroundHeight(q, out h, out n)) return -10f;
            float d = PrimalWorld.WaterLevel - h;
            EnsurePonds();
            for (int i = 0; i < ponds.Count; i++)
            {
                var b = ponds[i];
                if (p.x < b.min.x || p.x > b.max.x || p.z < b.min.z || p.z > b.max.z) continue;
                d = Mathf.Max(d, b.max.y - h);
            }
            for (int i = 0; ice && i < iceLakes.Count; i++)
            {
                var b = iceLakes[i];
                if (p.x < b.min.x || p.x > b.max.x || p.z < b.min.z || p.z > b.max.z) continue;
                if (h <= b.max.y + 0.08f) d = Mathf.Max(d, 0.5f);
            }
            return d;
        }

        /// <summary>Nokta suda mi: nehir, deniz seviyesi alti ya da bir golet yuzeyinin altinda kalan zemin.</summary>
        public static bool IsWet(Vector3 p)
        {
            if (InRiver(p)) return true;
            Vector3 q = p; q.y = 300f;
            float h; Vector3 n;
            if (!PrimalWorld.GroundHeight(q, out h, out n)) return false;
            if (h < PrimalWorld.WaterLevel + 0.05f) return true;
            EnsurePonds();
            for (int i = 0; i < ponds.Count; i++)
            {
                var b = ponds[i];
                if (p.x < b.min.x || p.x > b.max.x || p.z < b.min.z || p.z > b.max.z) continue;
                if (h < b.max.y - 0.05f) return true;
            }
            return false;
        }

        /// <summary>a-b dogrusu nehir suyunu kesiyor mu (her ~5 m'de bir ornek)?</summary>
        public static bool CrossesRiver(Vector3 a, Vector3 b)
        {
            var m = Map;
            if (m == null || m.RiverLine == null || m.RiverLine.Length < 2) return false;
            Vector3 d = b - a; d.y = 0f;
            int n = Mathf.Max(1, Mathf.CeilToInt(d.magnitude / 5f));
            for (int i = 1; i < n; i++)
                if (InRiver(a + d * (i / (float)n))) return true;
            return false;
        }
    }
}
