using System.Collections.Generic;
using System.IO;
using Primal.Art;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Primal.EditorTools
{
    /// <summary>
    /// Faz 0 "Tarih Oncesi Ada": okyanusla cevrili buyuk ada. Gorunmez duvar yok; sinir denizin kendisi.
    /// Bolgeler: eğrelti ormani (guneydogu), cam yaylasi + dag ve magara (kuzey), dev araucaria korusu (bati),
    /// lagun ve at kuyruklari, parlayan mantar vadisi (turkuaz cimen), kaya kuleleri / kemer (dogu, altin cimen),
    /// dinozor fosili, uzakta tuten volkan.
    /// Modeller Blender'da uretilir (Tools/Blender/*.py), bu sinif araziyi kurar ve modelleri yerlestirir.
    /// Menu: Primal > Faz 0 > Adayi Olustur
    /// </summary>
    public static class PrimalIslandBuilder
    {
        const string MeshFolder = "Assets/_Game/Art/Meshes/Island";
        const string ModelFolder = "Assets/_Game/Art/Models/";
        const string MatFolder = "Assets/_Game/Art/Materials/";
        const string RootName = "== ADA (uretilmis) ==";
        const int Seed = 2207;

        // Harita olcegi: tasarim (S=1) koordinatlari bununla buyutulur. Ada yaricapi 300 -> 735 m
        // (onceki 3.5 olcegin %70'i: kullanici haritayi kucultmek istedi).
        public const float MapScale = 2.45f;
        const float S = MapScale;
        const float Half = 1400f;         // arazi kenari (deniz tabani dahil)
        const int Cells = 936;            // 936 * 2.99 = 2800 (26 x 26 parca)
        const float Cell = Half * 2f / Cells;
        const int ChunkCells = 36;
        public const float IslandR = 300f * S;
        const float LandExtent = IslandR * 1.24f;   // burun / yarimadalar dahil karanin en uzak noktasi
        const float Area = S * S;         // yerlestirme sayilari bu oranda artar
        const float Dens = Area * 0.9f;   // kucuk adada bitki yogunlugu biraz artti

        // Magara (Blender modeli: yerel -X girise bakar, yerel y=0 zemin)
        static readonly Vector2 CaveXZ = new Vector2(20f, 178f) * S;
        const float CaveYaw = -84f;
        static Vector3 _cavePos;
        static Quaternion _caveRot = Quaternion.identity;
        static bool _caveReady;

        // Bolge merkezleri
        static readonly Vector2 Lagoon = new Vector2(-95f, 40f) * S;
        static readonly Vector2 Grove = new Vector2(-150f, -45f) * S;
        static readonly Vector2 Fossil = new Vector2(55f, -120f) * S;
        static readonly Vector2 Spawn = new Vector2(-10f, -70f) * S;

        // ==================================================================
        [MenuItem("Primal/Faz 0/Adayi Olustur")]
        public static void Build()
        {
            EnsureFolder(MeshFolder);
            PrepareWorld();

            var old = GameObject.Find(RootName);
            if (old != null) Object.DestroyImmediate(old);
            // eski uretim meshlerini topluca sil (onceki kurulumdan kalan arazi/cimen parcalari karismasin)
            var stale = new List<string>();
            foreach (var g in AssetDatabase.FindAssets("t:Mesh", new[] { MeshFolder }))
                stale.Add(AssetDatabase.GUIDToAssetPath(g));
            if (stale.Count > 0) AssetDatabase.DeleteAssets(stale.ToArray(), new List<string>());
            // binlerce mesh tek tek ice aktarilmasin: hepsi sonda tek seferde yazilir
            AssetDatabase.StartAssetEditing();
            try { BuildInner(); }
            finally
            {
                AssetDatabase.StopAssetEditing();
                AssetDatabase.SaveAssets();
            }
            Debug.Log("[Primal] Ada olusturuldu.");
        }

        static void BuildInner()
        {
            var root = new GameObject(RootName);

            var matGround = GetMat("M_IslandGround", SetupGroundMat);
            var matGrass = GetMat("M_IslandGrass", SetupGrassMat);
            var matCloud = GetMat("M_CloudSoft", m =>
            {
                m.SetFloat("_Wrap", 0.6f); m.SetFloat("_RimStrength", 0.3f); m.SetFloat("_WindStrength", 0f);
                m.SetColor("_EmissionColor", new Color(0.08f, 0.09f, 0.11f)); m.SetFloat("_EmissionFromVertex", 0f);
                m.SetFloat("_OcclusionStrength", 0f);
            });
            var matSmoke = GetMat("M_Smoke", m =>
            {
                m.SetFloat("_UseVertexColor", 0f); m.SetColor("_BaseColor", new Color(0.42f, 0.4f, 0.4f));
                m.SetFloat("_Wrap", 0.7f); m.SetFloat("_RimStrength", 0.25f); m.SetFloat("_WindStrength", 0f);
                m.SetFloat("_OcclusionStrength", 0f);
            });
            var matWater = GetWaterMat();
            var matRiver = GetRiverMat();

            var rng = new System.Random(Seed);

            // 1) Arazi + deniz
            BuildTerrain(root.transform, matGround);
            BuildOcean(root.transform, matWater);
            BuildRiverWater(root.transform, matRiver);
            BuildLakes(root.transform);

            // 2) Simgeler
            var occ = new SpatialHash(6f);
            BuildCave(root.transform, occ);
            BuildLandmarks(root.transform, occ, rng);
            BuildIce(root.transform, occ, new System.Random(Seed + 13));

            // 3) Bitki ortusu ve kayalar
            BuildVegetation(root.transform, occ, rng);

            // 4) Cimen
            BuildGrass(root.transform, matGrass, new System.Random(Seed + 5));
            BuildTrails(root.transform, TrailMat());

            // 5) Gokyuzu: bulutlar, uzak volkan
            BuildSky(root.transform, matCloud, matSmoke, new System.Random(Seed + 9));

            // 6) Atmosfer, oyuncu baslangici, kamera
            SetupAtmosphere();
            SetupClimate(root);
            SetupLighting(root);
            FillWorldMap(root);
            var spawn = GameObject.Find("PlayerSpawn") ?? new GameObject("PlayerSpawn");
            spawn.transform.position = new Vector3(Spawn.x, Height(Spawn.x, Spawn.y) + 0.1f, Spawn.y);
            var cam = Camera.main;
            if (cam != null)
            {
                var cp = new Vector3(Spawn.x, 0, Spawn.y);
                cp.y = Height(cp.x, cp.z) + 1.7f;
                cam.transform.position = cp;
                cam.transform.rotation = Quaternion.Euler(2f, 15f, 0f);
                cam.farClipPlane = 7000f;
                cam.nearClipPlane = 0.1f;
            }

            EditorSceneManager.MarkSceneDirty(root.scene);
        }

        // ==================================================================
        // Yukseklik

        static float Smooth(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }

        static float Fbm(float x, float z, int oct)
        {
            float sum = 0, amp = 1, norm = 0;
            for (int i = 0; i < oct; i++)
            {
                sum += (Mathf.PerlinNoise(x, z) * 2f - 1f) * amp;
                norm += amp;
                amp *= 0.5f;
                x = x * 2.03f + 17.1f;
                z = z * 2.03f + 9.7f;
            }
            return sum / norm;
        }

        // ------------------------------------------------------------------
        // Kiyi sekli (tasarim olcegi, ada yaricapi 300): buyuk koylar, burunlar / yarimadalar, kucuk kovuklar

        // koylar: (x, z, yaricap)
        static readonly Vector3[] Bays =
        {
            new Vector3(35f, -292f, 50f),    // guney koyu (orman kiyisi)
            new Vector3(296f, -42f, 34f),    // dogu kovugu (col, falezli)
            new Vector3(-214f, 226f, 54f),   // kuzeybati koyu (deniz buzu)
            new Vector3(-286f, -124f, 30f),  // bati kovugu
            new Vector3(150f, 274f, 30f),    // kuzey koyu
        };
        // burunlar: bas (x,z) -> uc (x,z), yari genislik ayri dizide
        static readonly Vector4[] Capes =
        {
            new Vector4(-170f, -150f, -280f, -222f),   // guneybati yarimadasi
            new Vector4(195f, 205f, 262f, 262f),       // kuzeydogu burnu (tundra)
            new Vector4(222f, -150f, 302f, -194f),     // guneydogu burnu (col)
            new Vector4(-40f, 262f, -80f, 320f),       // kuzey burnu
        };
        static readonly float[] CapeW = { 34f, 30f, 26f, 22f };
        // dogu sirt silsilesi (tundrayi colden ayirir, guney yamaci igneli ormani)
        static readonly Vector2[] RangeLine =
        {
            new Vector2(120f, 160f), new Vector2(160f, 136f), new Vector2(205f, 118f), new Vector2(250f, 104f), new Vector2(294f, 96f)
        };
        // buzul dili: dagin dogu yamacindan nehir kaynagina iner (tasarim olcegi)
        static readonly Vector2 GlacierA = new Vector2(66f, 214f), GlacierB = new Vector2(88f, 182f);

        static float SegDist(float px, float pz, float ax, float az, float bx, float bz, out float t)
        {
            float abx = bx - ax, abz = bz - az;
            t = Mathf.Clamp01(((px - ax) * abx + (pz - az) * abz) / Mathf.Max(1e-4f, abx * abx + abz * abz));
            float dx = px - (ax + abx * t), dz = pz - (az + abz * t);
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        static float PolyDist(Vector2[] pts, float px, float pz, out float tn)
        {
            float best = 1e9f; tn = 0f;
            for (int i = 0; i + 1 < pts.Length; i++)
            {
                float d = SegDist(px, pz, pts[i].x, pts[i].y, pts[i + 1].x, pts[i + 1].y, out float t);
                if (d < best) { best = d; tn = (i + t) / (pts.Length - 1); }
            }
            return best;
        }

        /// <summary>Kara maskesi: > 0 kara, &lt; 0 deniz (yaklasik normallesmis kiyi uzakligi).</summary>
        public static float LandMask(float x, float z)
        {
            float xd = x / S, zd = z / S;
            // hafif bukulmus yaricap + aci dalgalari (buyuk koy / burun ritmi) + gurultu (kovuklar)
            float wx = xd + Fbm(xd * 0.007f + 3f, zd * 0.007f + 7f, 3) * 30f;
            float wz = zd + Fbm(xd * 0.007f + 13f, zd * 0.007f + 1f, 3) * 30f;
            float r = Mathf.Sqrt(wx * wx + wz * wz);
            float ang = Mathf.Atan2(wz, wx);
            float lobes = 0.075f * Mathf.Sin(3f * ang + 0.7f) + 0.05f * Mathf.Sin(5f * ang + 2.1f) + 0.035f * Mathf.Sin(8f * ang + 4f);
            float n = Fbm(xd * 0.0045f + 11f, zd * 0.0045f + 3f, 4) * 0.2f + Fbm(xd * 0.021f + 5f, zd * 0.021f + 9f, 3) * 0.065f;
            float m = 1f - r / 300f + lobes + n;
            for (int i = 0; i < Capes.Length; i++)
            {
                var c = Capes[i];
                float d = SegDist(xd, zd, c.x, c.y, c.z, c.w, out float t);
                float w = CapeW[i] * Mathf.Lerp(1f, 0.5f, t) * (1f + Fbm(xd * 0.03f + i * 5f, zd * 0.03f, 2) * 0.35f);
                m = Mathf.Max(m, (1f - d / w) * 0.2f);
            }
            for (int i = 0; i < Bays.Length; i++)
            {
                // koy: ic noktadan aciga dogru uzanan kapsul (denize acik, kapali yuvarlak gol degil)
                var b = Bays[i];
                var o = new Vector2(b.x, b.y).normalized * 170f;
                float d = SegDist(xd, zd, b.x, b.y, b.x + o.x, b.y + o.y, out float bt2);
                d += Fbm(xd * 0.03f + i * 7f, zd * 0.03f, 2) * 10f;
                float br = b.z * Mathf.Lerp(1f, 1.35f, bt2);
                m = Mathf.Min(m, (d / br - 1f) * 0.25f);
            }
            return m;
        }

        /// <summary>Falez agirligi: kuzey (tundra) ve dogu (col) kiyilari + burun uclari, arada kovuk / kumsal kalir.</summary>
        static float CliffMask(float x, float z)
        {
            float xd = x / S, zd = z / S;
            float sector = Mathf.Max(Smooth(175f, 225f, zd), Smooth(205f, 245f, xd) * (1f - Smooth(70f, 130f, zd)));
            for (int i = 0; i < Capes.Length; i++)
            {
                var c = Capes[i];
                float d = new Vector2(xd - c.z, zd - c.w).magnitude;
                sector = Mathf.Max(sector, Smooth(70f, 30f, d));
            }
            float breakup = Smooth(0.36f, 0.52f, Mathf.PerlinNoise(xd * 0.02f + 70f, zd * 0.02f + 20f));
            float old = Smooth(0.6f, 0.72f, Mathf.PerlinNoise(xd * 0.0035f + 70f, zd * 0.0035f + 20f));
            return Mathf.Clamp01(Mathf.Max(sector * breakup, old * 0.7f));
        }

        public static bool SeaCliffV4 = true;

        /// <summary>Round 15c: kiyi maskesinin 7 m halka ortalamasi (dar burun / tepecik alcalir) ve metre basina egimi.</summary>
        static void SeaCliffMask(float x, float z, float m, out float mB, out float g) => SeaCliffMask(x, z, m, out mB, out g, out float gx, out float gz);

        static void SeaCliffMask(float x, float z, float m, out float mB, out float g, out float gx, out float gz)
        {
            const float R = 7f;
            float a = LandMask(x + R, z), b = LandMask(x - R, z), c = LandMask(x, z + R), d = LandMask(x, z - R);
            mB = (2f * m + a + b + c + d) / 6f;
            gx = (a - b) / (2f * R); gz = (c - d) / (2f * R);
            g = Mathf.Sqrt(gx * gx + gz * gz);
        }

        static float NoiseN(float xd, float zd) => Fbm(xd * 0.008f + 40f, zd * 0.008f + 60f, 3) * 45f;

        /// <summary>Col agirligi (tasarim olcegi): dogu / guneydogu. Kuzeyde sirt silsilesine dogru biter.</summary>
        static float DesertMetric(float xd, float zd, float n)
            => xd - 0.35f * zd + n * 0.7f + Fbm(xd * 0.009f + 13f, zd * 0.009f + 41f, 2) * 110f + Fbm(xd * 0.02f + 71f, zd * 0.02f + 19f, 3) * 115f + Fbm(xd * 0.055f + 5f, zd * 0.055f + 3f, 2) * 38f;

        static float DesertW(float xd, float zd)
        {
            float n = NoiseN(xd, zd);
            float d = Smooth(50f, 98f, DesertMetric(xd, zd, n));
            d *= 1f - Smooth(26f, 66f, zd + n * 0.4f + Fbm(xd * 0.03f + 9f, zd * 0.03f + 2f, 2) * 16f);
            // baslangic cayiri her zaman yesil
            d *= Smooth(45f, 85f, new Vector2(xd - Spawn.x / S, zd - Spawn.y / S).magnitude);
            return d;
        }

        // round 15b: tepe olcegi icin bulanik col agirligi (8 m izgara, 3 kez 9 hucrelik kutu bulaniklik ~ sigma 40 m).
        // DesertW yalniz gurultuye bagli: onbellek hic eskimez.
        static float[] _desHG;
        const float DesHCell = 8f;
        static float DesertHillW(float x, float z)
        {
            int n = Mathf.CeilToInt(2f * Half / DesHCell) + 1;
            if (_desHG == null)
            {
                var g = new float[n * n];
                for (int j = 0; j < n; j++)
                    for (int i = 0; i < n; i++)
                        g[j * n + i] = DesertW((-Half + i * DesHCell) / S, (-Half + j * DesHCell) / S);
                var tmp = new float[n * n];
                const int R = 4;
                for (int pass = 0; pass < 3; pass++)
                {
                    for (int j = 0; j < n; j++)
                        for (int i = 0; i < n; i++)
                        {
                            float s = 0f;
                            for (int k = -R; k <= R; k++) s += g[j * n + Mathf.Clamp(i + k, 0, n - 1)];
                            tmp[j * n + i] = s / (2 * R + 1);
                        }
                    for (int j = 0; j < n; j++)
                        for (int i = 0; i < n; i++)
                        {
                            float s = 0f;
                            for (int k = -R; k <= R; k++) s += tmp[Mathf.Clamp(j + k, 0, n - 1) * n + i];
                            g[j * n + i] = s / (2 * R + 1);
                        }
                }
                _desHG = g;
            }
            float fx = Mathf.Clamp((x + Half) / DesHCell, 0f, n - 1.001f), fz = Mathf.Clamp((z + Half) / DesHCell, 0f, n - 1.001f);
            int ix = (int)fx, iz = (int)fz; float u = fx - ix, v = fz - iz;
            int a = iz * n + ix;
            return Mathf.Lerp(Mathf.Lerp(_desHG[a], _desHG[a + 1], u), Mathf.Lerp(_desHG[a + n], _desHG[a + n + 1], u), v);
        }

        /// <summary>Colun cevresindeki kuru altin bozkir gecisi (0..1).</summary>
        static float DryW(float xd, float zd)
        {
            float n = NoiseN(xd, zd);
            // kuru cimen dilleri yesile uzanir
            float m = DesertMetric(xd, zd, n) + Fbm(xd * 0.045f + 33f, zd * 0.045f + 8f, 2) * 60f;
            return Smooth(28f, 78f, m) * (1f - Smooth(30f, 70f, zd + n * 0.4f)) * Smooth(35f, 70f, new Vector2(xd - Spawn.x / S, zd - Spawn.y / S).magnitude);
        }

        /// <summary>Kuzey tundra (mamut bozkiri) agirligi, tasarim olcegi. Yukseklikten bagimsiz.</summary>
        static float TundraBand(float xd, float zd)
        {
            float n = NoiseN(xd, zd);
            return Smooth(100f, 134f, zd + n * 0.8f);
        }

        /// <summary>Nehrin (tasarim kontrol cizgisi) yatay uzakligi: vadi icin.</summary>
        static float RiverValleyDist(float xd, float zd) => PolyDist(RiverCtrl, xd, zd, out float t);

        /// <summary>Col kabartisi: kumul alanlari (asimetrik sirtlar) ve duz tepeli, dik kenarli platolar.</summary>
        static float DesertRelief(float x, float z, float xd, float zd, float m)
        {
            float inl = Smooth(0.03f, 0.12f, m);
            if (inl <= 0f) return 0f;
            float field = Smooth(0.42f, 0.6f, Mathf.PerlinNoise(xd * 0.011f + 300f, zd * 0.011f + 120f));
            float u = (x * 0.8f + z * 0.6f) / 46f + Fbm(x * 0.006f + 7f, z * 0.006f + 3f, 2) * 1.4f;
            float s = u - Mathf.Floor(u);
            float dune = s < 0.72f ? Smooth(0f, 0.72f, s) : Smooth(1f, 0.72f, s);
            dune *= 0.6f + 0.4f * Mathf.PerlinNoise(x * 0.02f + 11f, z * 0.02f + 5f);
            float h = dune * 4.2f * field;
            float mp = MesaNoise(x, z);
            float mesa = Smooth(0.63f, 0.665f, mp) * 11f + Smooth(0.71f, 0.735f, mp) * 7f;
            h += mesa * (1f - field * 0.85f) * Smooth(0.06f, 0.2f, m);
            return h * inl;
        }

        static float MesaNoise(float x, float z)
            => Mathf.PerlinNoise(x / S * 0.028f + 210f, z / S * 0.028f + 40f) + Fbm(x * 0.04f + 3f, z * 0.04f + 1f, 2) * 0.035f;

        /// <summary>Buzul dili: t = akis boyunca (0 ust, 1 burun), q = yanal uzaklik / yari genislik. Tasarim olcegi.</summary>
        static float GlacierQ(float x, float z, out float t)
        {
            float xd = x / S, zd = z / S;
            float d = SegDist(xd, zd, GlacierA.x, GlacierA.y, GlacierB.x, GlacierB.y, out t);
            float w = Mathf.Lerp(14f, 10f, t) * (1f + Fbm(xd * 0.05f + 3f, zd * 0.05f, 2) * 0.18f + Fbm(xd * 0.16f + 7f, zd * 0.16f + 1f, 2) * 0.07f);
            return d / w;
        }

        /// <summary>Buzul kalinligi (m, dunya): 0 = buz yok. Yanlarda dik buz duvari, burunda buz falezi, catlak bantlari.</summary>
        public static float GlacierThickness(float x, float z)
        {
            float q = GlacierQ(x, z, out float t);
            if (q >= 1f) return 0f;
            // kalin buz: duz / hafif kubbeli ust, kirik dik yan duvarlar, burunda bloklu buz falezi
            float T = Mathf.Lerp(11f, 9f, t) * Mathf.Lerp(0.35f, 1f, Smooth(0f, 0.25f, t));
            float wall = Smooth(1f, Mathf.Lerp(0.6f, 0.82f, Smooth(0.75f, 0.95f, t)), q + Fbm(x * 0.12f + 3f, z * 0.12f + 7f, 2) * 0.16f);
            float top = 1f - 0.15f * q * q;
            // enine catlaklar (crevasse): az sayida, derin, dar
            float along = t * 7f + Fbm(x * 0.04f, z * 0.04f, 2) * 0.6f;
            float crev = Mathf.Pow(Mathf.Abs(Mathf.Sin(along * Mathf.PI)), 24f) * 3f * Smooth(0.15f, 0.35f, t) * Smooth(0.92f, 0.6f, t) * Smooth(0.85f, 0.4f, q);
            float blocks = (Mathf.PerlinNoise(x * 0.25f + 9f, z * 0.25f + 2f) - 0.5f) * 2.5f * Smooth(0.82f, 1f, t);
            return Mathf.Max(0f, T * wall * top - crev + blocks * wall);
        }

        /// <summary>Buzul vadisi oyma (+) ve yan morenler (-), dunya metresi.</summary>
        static float GlacierCarve(float x, float z)
        {
            float q = GlacierQ(x, z, out float t);
            if (q > 2.2f) return 0f;
            // buzul vadisi iki sirt (moren) arasinda
            float carve = 9f * Mathf.Max(0f, 1f - (q / 1.5f) * (q / 1.5f));
            float moraine = 6f * Mathf.Exp(-Mathf.Pow((q - 1.7f) / 0.38f, 2f));
            return carve - moraine;
        }

        /// <summary>Round 14: false = eski (keskin sirtli) dag formulleri; sahne eski haliyle olculup delta hesaplanir.</summary>
        public static bool MountainV2 = true;
        public static bool KnobV2 = true;   // tepecik (knob) yumusatma; sahne mevcut durumu icin false ile karsilastirilir

        static float SAbs(float v, float e) => Mathf.Sqrt(v * v + e * e) - e;   // yumusak mutlak deger (keskin kivrim yok)
        /// <summary>C1 yumusak mutlak deger: |v| &gt;= e icin tam |v| (yamaclar degismez), icinde parabol (yuvarlak tepe).</summary>
        static float CAbs(float v, float e) { float a = Mathf.Abs(v); return a >= e ? a : (v * v / (2f * e) + e * 0.5f); }

        /// <summary>Round 15: alcak arazide sivri (piramit) tepe duzeltmesi. false = round 14 hali.</summary>
        public static bool RidgeV3 = true;
        public static float RidgeRound = 0.1f;
        /// <summary>true iken yeni (round 15) arazi degisiklikleri kapali: nehir / gol / magara / patika kurulumu eski arazi ile ayni kalsin.</summary>
        static bool _legacy;

        /// <summary>Yeni dag sekli uygulanmayacak yerler: magara + tunel, buzul dili, nehir vadisi (0 = eski arazi).</summary>
        static float MountainKeep(float x, float z, float xd, float zd)
        {
            float k = 1f;
            // magara: yerel eksende x -105..40 arasi dikdortgen + tunel
            var l = Quaternion.Inverse(Quaternion.Euler(0f, CaveYaw, 0f)) * new Vector3(x - CaveXZ.x, 0f, z - CaveXZ.y);
            float ax = Mathf.Clamp(l.x, -105f, 40f);
            float cd = Mathf.Sqrt((l.x - ax) * (l.x - ax) + (l.z + 3.5f) * (l.z + 3.5f));
            k *= Smooth(48f, 120f, cd);
            float gq = GlacierQ(x, z, out float gt);
            k *= Smooth(1.8f, 3.2f, gq);
            k *= Smooth(8f, 30f, RiverValleyDist(xd, zd));
            return k;
        }

        /// <summary>Yeni dag katkisi (eski mtnTerm + rangeTerm yerine). Yuvarlatilmis tepeler, degisken zirve yuksekligi, omuzlar,
        /// oluklar, sirt kollari ve kirik hat; konum ve kaba yukseklik eskisiyle ayni.</summary>
        static float MountainsNew(float x, float z, float xd, float zd, float m)
        {
            // ---- kuzey dag: simetri bozuk (alan buruklugu), degisken zirve yuksekligi
            float wxn = xd + Fbm(xd * 0.017f + 60f, zd * 0.017f + 71f, 2) * 10f;
            float wzn = zd + Fbm(xd * 0.017f + 12f, zd * 0.017f + 33f, 2) * 10f;
            float mdx = (wxn - 35f) / 122f, mdz = (wzn - 228f) / 92f;
            float md = Mathf.Sqrt(mdx * mdx + mdz * mdz);
            float prof = Mathf.Pow(Smooth(1.05f, 0f, md), 1.6f);
            float ang = Mathf.Atan2(mdz, mdx);
            float peakVar = 0.86f + 0.3f * Mathf.PerlinNoise(xd * 0.03f + 140f, zd * 0.03f + 60f);
            float amp = (80f + Fbm(xd * 0.02f + 3f, zd * 0.02f + 8f, 3) * 26f) * peakVar * 1.07f;
            float mtn = prof * amp;
            // omuzlar: yumusak kademeler (tepede dar, yamacta genis basamaklar)
            float off = Fbm(xd * 0.03f + 51f, zd * 0.03f + 19f, 2) * 0.5f;
            float u = mtn / 15f + off;
            float fl = Mathf.Floor(u);
            float stair = (fl + Smooth(0.2f, 0.8f, u - fl) - off) * 15f;
            mtn = Mathf.Lerp(mtn, stair, 0.28f * Smooth(6f, 22f, mtn));
            // radyal sirt kollari ve oluklar (yamac boyunca), kum/moloz akintisi icin egim kirilir
            float rib = Mathf.PerlinNoise(Mathf.Cos(ang) * 2.6f + 31f, Mathf.Sin(ang) * 2.6f + 17f);
            float rib2 = Mathf.PerlinNoise(Mathf.Cos(ang) * 6f + 5f, Mathf.Sin(ang) * 6f + 9f);
            float flank = Smooth(0.08f, 0.35f, prof) * Smooth(1f, 0.55f, prof);
            float gully = Mathf.Pow(Mathf.Clamp01(1f - SAbs(rib2 - 0.5f, 0.05f) * 6f), 2f);
            mtn -= gully * 9f * flank * (0.6f + 0.8f * rib);
            mtn += (rib - 0.5f) * 14f * flank;
            // zirve yuvarlak: tepe 0.78 uzerinde sikistirilir (sivri igne yok)
            float knee = 0.78f * amp;
            if (mtn > knee) mtn = knee + (mtn - knee) * 0.6f;
            // kirik hat (yumusak mutlak deger: keskin bicak sirti degil)
            float mr = Mathf.Clamp01(1f - SAbs(Fbm(x * 0.016f + 77f, z * 0.016f + 13f, 3), 0.18f) * 1.9f);
            mtn += Mathf.Pow(Smooth(1.05f, 0.1f, md), 1.2f) * mr * mr * 10f;
            mtn = Mathf.Max(0f, mtn) * Smooth(-0.08f, 0.12f, m);

            // ---- dogu sirt silsilesi: eksen kivrimli, genislik ve yukseklik degisken, yuvarlak tepe, yan kollar + olukler
            float wxr = xd + Fbm(xd * 0.02f + 40f, zd * 0.02f + 60f, 2) * 11f;
            float wzr = zd + Fbm(xd * 0.02f + 70f, zd * 0.02f + 10f, 2) * 11f;
            float rd = PolyDist(RangeLine, wxr, wzr, out float rt);
            float rng = 0f;
            if (rd < 54f)
            {
                float wv = 0.7f + 0.6f * Mathf.PerlinNoise(rt * 5.5f + 3f, 9.1f);
                float w = Mathf.Lerp(34f, 24f, rt) * wv * (1f + Fbm(xd * 0.02f + 8f, zd * 0.02f + 1f, 2) * 0.4f);
                float q = rd / w;
                float qs = (Mathf.Sqrt(q * q + 0.09f) - 0.3f) / (Mathf.Sqrt(1.09f) - 0.3f);
                float prof2 = Mathf.Pow(Smooth(1f, 0f, qs), 1.4f);
                float peaks = 0.55f + 0.8f * Mathf.Clamp01(1f - SAbs(Fbm(xd * 0.03f + 2f, zd * 0.03f + 6f, 3), 0.2f) * 1.5f);
                float rhythm = 0.62f + 0.62f * Mathf.PerlinNoise(rt * 4.2f + 50f, 2.3f);
                float crest = Mathf.Lerp(44f, 26f, rt) * peaks * rhythm * 1.12f;
                float flankW = Smooth(0.12f, 0.5f, q) * (1f - Smooth(0.75f, 1f, q));
                float spur = Mathf.Clamp01(1f - SAbs(Fbm(xd * 0.05f + 88f, zd * 0.05f + 19f, 3), 0.15f) * 2f);
                float gul = Mathf.Pow(Mathf.Clamp01(1f - SAbs(Fbm(xd * 0.06f + 31f, zd * 0.06f + 57f, 2), 0.06f) * 5f), 2f);
                rng = prof2 * crest + flankW * (spur - 0.4f) * 9f - flankW * gul * 6f * prof2;
                rng = Mathf.Max(0f, rng) * Smooth(-0.05f, 0.1f, m);
            }
            return mtn + rng;
        }

        /// <summary>Gol ve nehir uygulanmadan onceki dogal arazi.</summary>
        static float NaturalHeight(float x, float z)
        {
            float m = LandMask(x, z);
            float cliff = CliffMask(x, z);
            float xd = x / S, zd = z / S;
            float des = DesertW(xd, zd);
            float h;
            // kuzey yaylasi: tundra bandi hafif yukselir ve dalgali bozkira doner
            float plateau = Smooth(92f, 160f, zd + Fbm(xd * 0.01f + 3f, zd * 0.01f + 5f, 2) * 25f);
            if (m < 0f)
            {
                float dw = Mathf.Lerp(0.3f, 0.07f, cliff);
                if (SeaCliffV4 && !_legacy && cliff > 0.001f && m > -0.12f)
                {
                    // round 15c: falez dibi su altinda 7 m icinde -30 m'ye dusuyordu; en az ~22 m'de iner
                    SeaCliffMask(x, z, m, out float mB0, out float g0);
                    dw = Mathf.Max(dw, Mathf.Lerp(0f, g0 * 22f, cliff));
                }
                float d = Smooth(0f, dw, -m);
                // kiyi basamagi: su cizgisinden sonra hizla derinlesir (genis, sig, saydam gorunen bant olmasin)
                h = -Mathf.Pow(d, 0.75f) * 30f - Smooth(0f, 0.014f, -m) * 0.7f;
            }
            else
            {
                // kumsal profili: su cizgisinde ~%10 egimle kalkar, sonra duzlesir
                float bt = Mathf.Clamp01(m / 0.05f);
                float beach = (1f - (1f - bt) * (1f - bt) * (1f - bt)) * 1.7f;
                float cliffH = Mathf.Lerp(11f, 24f, Mathf.PerlinNoise(xd * 0.03f + 4f, zd * 0.03f + 8f));
                float cliffRise = Smooth(0f, 0.016f, m) * cliffH * cliff;
                if (SeaCliffV4 && !_legacy && cliff > 0.001f && m < 0.09f)
                {
                    // round 15c: maske egimi kiyida cok dik (0.008/m): 17 m'lik falez 2 m icinde yukseliyor, 1 m izgarada dudak
                    // testere disi gibi; burun ucunda kucuk kara lekesi tam yukseklige cikip ucgen piramit yapiyordu.
                    // Simdi: yuz genisligi metre cinsinden (falez yuksekliginin ~%40-65'i, kiyi boyunca duzensiz), profil dipte dik,
                    // ustte yuvarlak dudak; maske 7 m halkayla ortalanir -> dar burun / kaya sutunu alcak ve yuvarlak kalir.
                    SeaCliffMask(x, z, m, out float mB, out float g, out float gx, out float gz);
                    float wMet = cliffH * (0.34f + 0.22f * Mathf.PerlinNoise(xd * 0.09f + 31f, zd * 0.09f + 17f));
                    float wm = Mathf.Max(0.016f, g * wMet);
                    float ct = Mathf.Clamp01(Mathf.Min(m, mB) / wm);
                    float prof = Mathf.Lerp(ct * ct * (3f - 2f * ct), 1f - (1f - ct) * (1f - ct), 0.6f);
                    // falez agirligi kiyi cizgisindeki noktadan: agirlik iceri dogru degisince (falez -> kumsal gecisi) yukseklik
                    // carpimi denize bakan dik + karaya bakan dik iki yamacli sivri sirt / piramit yapiyordu (dogu col kiyisi).
                    // Kiyi agirligi ~1.4 yuz genisligi boyunca korunur, sonra 45 m'de yumusakca yerel agirliga iner (duz ust + yatik arka yamac).
                    float cw = cliff;
                    if (g > 1e-4f && m > 0f)
                    {
                        float dist = m / g;
                        float c0 = CliffMask(x - gx / g * dist, z - gz / g * dist);
                        float d0 = wMet * 1.4f;
                        cw = Mathf.Lerp(Mathf.Max(c0, cliff * 0.5f), cliff, Smooth(d0, d0 + 45f, dist));
                    }
                    cliffRise = prof * cliffH * cw;
                    if (SeaStackFix)
                    {
                        // round 15c fix: denizdeki kucuk kara lekesi (dogu col kiyisi ~735,-10) tam falez yuksekligine cikip
                        // sivri koni / piramit yapiyordu: 18 m ve 30 m halkada kara orani dusukse alcak, yuvarlak bir kiyi kayasi kalir
                        int land = 0, sup = 0;
                        for (int k = 0; k < 8; k++)
                        {
                            float an = k * 0.7853982f + 0.3f;
                            float ax = x + Mathf.Cos(an) * 18f, az = z + Mathf.Sin(an) * 18f;
                            float bx = x + Mathf.Cos(an + 0.39f) * 30f, bz = z + Mathf.Sin(an + 0.39f) * 30f;
                            if (LandMask(ax, az) > 0f) { land++; if (CliffMask(ax, az) > 0.3f) sup++; }
                            if (LandMask(bx, bz) > 0f) { land++; if (CliffMask(bx, bz) > 0.3f) sup++; }
                        }
                        float lf = land / 16f;
                        // round 15c r2: kumsal dilinin ucu falez maskesine giren kisa kiyi parcasi (dogu col 720,-8) tek basina
                        // 19 m'lik sivri prizma / boynuzlu sutun yapiyordu: komsu karada falez yoksa falez yukselmez (alcak yuvarlak kaya)
                        float keep = Smooth(0.2f, 0.5f, lf) * Smooth(0.1f, 0.28f, sup / 16f);
                        float dome = 1f - (1f - ct) * (1f - ct);
                        cliffRise = Mathf.Lerp(dome * dome * Mathf.Min(cliffH * cw, 4.5f), cliffRise, keep);
                    }
                }
                float inland = Smooth(0.02f, 0.3f, m);
                // nehir vadisi: sirtlar nehre dogru sonumlenir, arazi genis bir vadiye iner
                float valley = Smooth(8f, 72f, RiverValleyDist(xd, zd));
                // genis tepeler
                float broad = (Fbm(xd * 0.009f + 5f, zd * 0.009f + 9f, 4) * 0.5f + 0.5f) * 20f;
                // sirtlar (ridged gurultu): keskin tepe cizgileri, aralarinda dogal vadiler
                // round 15: |f| sirt cizgisi keskin V yapiyor, sirtlarin kesistigi yerde alcak arazide "piramit" tepeler cikiyordu.
                // C1 yumusak mutlak deger: yalniz tepe cizgisinin cevresi yuvarlanir, yamaclar ayni kalir.
                float rf0 = Fbm(xd * 0.014f + 21f, zd * 0.014f + 37f, 4);
                // yeni tepe sekli agirligi: magara agzi, gol kiyisi ve nehir yatagi cevresinde eski arazi korunur
                // (su seviyeleri / magara modeli eski araziye gore kurulu)
                float lw = RidgeV3 && !_legacy ? 1f : 0f;
                if (lw > 0f && _riverReady && _lakesReady && _caveReady)
                {
                    CaveWeight(x, z, out float ce); lw *= Smooth(1.6f, 2.4f, ce);
                    if (NearLake(x, z, out float lq0) != null) lw *= Smooth(1.6f, 2.4f, lq0);
                    if (lw > 0f && RiverQuery(x, z, out var rq0)) lw *= Smooth(rq0.hw + rq0.bankW + 6f, rq0.hw + rq0.bankW + 30f, rq0.d);
                }
                float rnOld = Mathf.Clamp01(1f - Mathf.Abs(rf0) * 1.7f);
                float ridgeAmp = Mathf.Lerp(6f, 21f, Smooth(0.35f, 0.68f, Mathf.PerlinNoise(xd * 0.006f + 50f, zd * 0.006f + 80f)));
                // round 15: rn^3 profilinin egimi tepede en buyuk (sivri sapka / piramit tepe). Yeni profil smoothstep(rn)^3:
                // ayni etek, tepede egim sifir (yuvarlak sirt), en dik yer yamacin ortasinda ve %20 daha yatik
                float ridge = rnOld * rnOld * rnOld * ridgeAmp;
                if (lw > 0f)
                {
                    // round 15b: yuksek sirtlar (ridgeAmp ~21) alcak arazide hala ~45 derece yamacli dik "set" yapiyordu (pyr5).
                    // Yuksek sirtta tepe %22 alcak, etek ~%13 genis -> en dik yamac ~%30 daha yatik, yuvarlak tepe korunur.
                    float tall = Smooth(11f, 21f, ridgeAmp);
                    float rnW = Mathf.Lerp(rnOld, Mathf.Clamp01(1f - CAbs(rf0, RidgeRound) * Mathf.Lerp(1.7f, 1.5f, tall)), lw);
                    float ssn = rnW * rnW * (3f - 2f * rnW);
                    ridge = Mathf.Lerp(ridge, ssn * ssn * ssn * ridgeAmp * 0.92f * Mathf.Lerp(1f, 0.78f, tall), lw);
                }
                // orta / kucuk dalgalar (dunya olcegi)
                float mid = Fbm(x * 0.018f + 31f, z * 0.018f + 47f, 3) * 4.5f;
                float small = Fbm(x * 0.05f + 1f, z * 0.05f + 2f, 2) * 1.1f;
                // kayalik tepecikler (dik, kaya rengi egimden gelir)
                float oc = Smooth(0.62f, 0.78f, Mathf.PerlinNoise(x * 0.011f + 140f, z * 0.011f + 70f));
                // round 14: |f| koni tepe (tek tepe "piramit") yapiyordu; yumusak mutlak deger yuvarlak tepe verir
                // round 15: yine de 6 m icinde 3-4 m dusen dik, sivri tepecikler kaliyordu (alcak arazideki "piramitler").
                // Simdi genis, alcak, yuvarlak kubbeler: ince oktav yok, smoothstep profil (tepe ve etek yumusak), 7.5 m.
                float knob = 0f;
                if (lw < 1f)
                {
                    float kf = Fbm(x * 0.03f + 9f, z * 0.03f + 4f, 3);
                    knob = oc * Mathf.Pow(Mathf.Clamp01(1f - (KnobV2 ? SAbs(kf, 0.16f) : Mathf.Abs(kf)) * 1.8f), 2f) * 9f;
                }
                if (lw > 0f && oc > 0f)
                {
                    float kf2 = Fbm(x * 0.03f + 9f, z * 0.03f + 4f, 2);
                    knob = Mathf.Lerp(knob, oc * Smooth(0.9f, 0f, Mathf.Abs(kf2)) * 7.5f, lw);
                }
                float hills = broad + ridge + mid + small + knob;
                // baslangic cayiri sakin kalsin (sunak + ilk av)
                float sd = new Vector2(xd - Spawn.x / S, zd - Spawn.y / S).magnitude;
                hills *= Mathf.Lerp(0.38f, 1f, Smooth(16f, 62f, sd));
                hills *= Mathf.Lerp(0.45f, 1f, valley) * Mathf.Lerp(1f, 0.75f, plateau);
                // col: daha duz havza (kumul + plato ayrica)
                // round 15b: col agirligi kenarda ~8 m icinde 0.5 -> 0 degisiyor (renk siniri icin keskin gurultu); tepeleri yariya
                // indirirken bu, cayir tepesinin col tarafinda dik kum duvari yapiyordu (pyr5). Tepe olcegi icin bulanik agirlik.
                float desH = lw > 0f ? Mathf.Lerp(des, DesertHillW(x, z), lw) : des;
                hills *= Mathf.Lerp(1f, 0.5f, desH);
                h = Mathf.Max(beach, cliffRise) + inland * (hills - (1f - valley) * 3f) + plateau * 8f * Smooth(0.04f, 0.22f, m);
                if (des > 0.01f) h += DesertRelief(x, z, xd, zd, m) * des;
            }

            // kuzey dagi (magara eteginde) + dogu sirt silsilesi: zirveler ve bogazlar
            float md = new Vector2((xd - 35f) / 122f, (zd - 228f) / 92f).magnitude;
            float mtn = Mathf.Pow(Smooth(1.05f, 0f, md), 1.6f) * (80f + Fbm(xd * 0.02f + 3f, zd * 0.02f + 8f, 3) * 26f);
            // kayalik kaburgalar ve oluklar (duz kubbe olmasin)
            float mr = Mathf.Clamp01(1f - Mathf.Abs(Fbm(x * 0.016f + 77f, z * 0.016f + 13f, 3)) * 1.7f);
            mtn += Mathf.Pow(Smooth(1.05f, 0.1f, md), 1.2f) * mr * mr * 14f;
            float mtnTerm = mtn * Smooth(-0.08f, 0.12f, m);
            float rd = PolyDist(RangeLine, xd, zd, out float rt);
            float rangeTerm = 0f;
            if (rd < 40f)
            {
                float peaks = 0.65f + 0.7f * Mathf.Clamp01(1f - Mathf.Abs(Fbm(xd * 0.03f + 2f, zd * 0.03f + 6f, 3)) * 1.6f);
                float w = Mathf.Lerp(34f, 24f, rt) * (1f + Fbm(xd * 0.02f + 8f, zd * 0.02f + 1f, 2) * 0.4f);
                float rangeH = Mathf.Pow(Smooth(1f, 0f, rd / w), 1.4f) * Mathf.Lerp(44f, 26f, rt) * peaks;
                rangeTerm = rangeH * Smooth(-0.05f, 0.1f, m);
            }
            float oldA = mtnTerm + rangeTerm;
            if (MountainV2 && oldA > 7f)
            {
                // round 14: keskin / ucgen prizma sirtlar yerine asinmis, kirik, yuvarlak hatli dag (yalniz yuksek kisimlar;
                // magara, buzul, nehir cevresi ve alcak duzluk eski haliyle kalir)
                float g = Smooth(7f, 20f, oldA) * MountainKeep(x, z, xd, zd);
                if (g > 0.001f) oldA = Mathf.Lerp(oldA, MountainsNew(x, z, xd, zd, m), g);
            }
            h += oldA;
            // buzul vadisi (U profil) + morenler
            h -= GlacierCarve(x, z);

            // lagun
            float ld = new Vector2(x - Lagoon.x, z - Lagoon.y).magnitude;
            ld += Fbm(xd * 0.022f, zd * 0.022f, 3) * 20f * S;
            h = Mathf.Lerp(h, -3.2f + ld / S * 0.03f, Smooth(50f * S, 24f * S, ld));
            return h;
        }

        /// <summary>Nehir ve patikalar uygulanmadan onceki arazi (dogal arazi + gol canaklari).</summary>
        static float BaseHeight(float x, float z) => LakeApply(x, z, NaturalHeight(x, z));

        static float RawHeight(float x, float z)
        {
            float h = BaseHeight(x, z);
            h = RiverApply(x, z, h);
            return h;
        }

        // ------------------------------------------------------------------
        // Goller: yesil alanda tatli su, tundrada donmus goller + acik soguk gol, colde vaha ve camurlu birikintiler

        class Lake
        {
            public Vector2 c;          // dunya
            public float r, depth, level, seed;
            public int kind;           // 0 tatli, 1 donmus, 2 vaha, 3 camurlu birikinti
        }
        static readonly List<Lake> _lakes = new List<Lake>();
        static bool _lakesReady;
        // (x, z, yaricap) tasarim olcegi, w = tur
        static readonly Vector4[] LakeDefs =
        {
            new Vector4(-92f, 190f, 21f, 1),    // buyuk donmus gol (mamut otlagi)
            new Vector4(126f, 206f, 15f, 1),    // kuzeydogu donmus gol
            new Vector4(-30f, 140f, 9f, 1),
            new Vector4(-142f, 148f, 8.5f, 0),  // tundra: acik soguk gol (su noktasi)
            new Vector4(130f, 58f, 15f, 0),     // eski mantar vadisi yerine gollu cayir
            new Vector4(-118f, -116f, 11f, 0),  // guneybati cayir golu
            new Vector4(46f, -196f, 9f, 0),     // orman golu
            new Vector4(-58f, -150f, 6.5f, 0),
            new Vector4(184f, -70f, 13f, 2),    // vaha
            new Vector4(96f, -168f, 7f, 3),     // camurlu birikinti
            new Vector4(238f, 14f, 6.5f, 3),
            new Vector4(232f, -128f, 6f, 3),
        };

        static float LakeRadius(Lake l, float ang)
            => l.r * (1f + 0.18f * Mathf.Sin(2f * ang + l.seed) + 0.1f * Mathf.Sin(3f * ang + 2.3f * l.seed) + 0.05f * Mathf.Sin(5f * ang + 4.1f * l.seed));

        /// <summary>Gol icin normallesmis uzaklik (q &lt; 1 golun ici).</summary>
        static float LakeQ(Lake l, float x, float z)
        {
            float dx = x - l.c.x, dz = z - l.c.y;
            return Mathf.Sqrt(dx * dx + dz * dz) / LakeRadius(l, Mathf.Atan2(dz, dx));
        }

        static void SetupLakes()
        {
            _lakes.Clear();
            _lakesReady = false;
            int si = 0;
            foreach (var d in LakeDefs)
                _lakes.Add(new Lake { c = new Vector2(d.x, d.y) * S, r = d.z * S, kind = (int)d.w, seed = 1.3f + si++ * 2.17f });
            // tundra: kucuk donmus su birikintileri (cukurlarda)
            var rng = new System.Random(Seed + 77);
            int ponds = 0;
            for (int i = 0; i < 4000 && ponds < 14; i++)
            {
                var pd = new Vector2(Range(rng, -260f, 260f), Range(rng, 128f, 300f));
                var p = pd * S;
                if (LandMask(p.x, p.y) < 0.06f || TundraBand(pd.x, pd.y) < 0.85f) continue;
                if (GlacierQ(p.x, p.y, out float gt) < 2.4f) continue;
                if (new Vector2(pd.x - CaveXZ.x / S, pd.y - CaveXZ.y / S).magnitude < 34f) continue;
                if (RiverValleyDist(pd.x, pd.y) < 18f) continue;
                bool near = false;
                foreach (var l in _lakes) if ((l.c - p).magnitude < l.r * 1.6f + 30f) near = true;
                if (near) continue;
                float h = NaturalHeight(p.x, p.y);
                const float e = 6f;
                float hx = NaturalHeight(p.x + e, p.y) - NaturalHeight(p.x - e, p.y);
                float hz = NaturalHeight(p.x, p.y + e) - NaturalHeight(p.x, p.y - e);
                if (Mathf.Sqrt(hx * hx + hz * hz) / (2f * e) > 0.08f) continue;
                if (h > 62f) continue;
                _lakes.Add(new Lake { c = p, r = Range(rng, 2.6f, 5.2f) * S, kind = 1, seed = Range(rng, 0f, 6f), depth = 0.5f });
                ponds++;
            }
            // seviye: kenar halkasinin en alcak noktasinin biraz alti (gol tasmasin), derinlik boyuta gore
            foreach (var l in _lakes)
            {
                float mn = float.MaxValue;
                for (int k = 0; k < 48; k++)
                {
                    float a = k * Mathf.PI * 2f / 48f;
                    float rr = LakeRadius(l, a) * 1.12f;
                    mn = Mathf.Min(mn, NaturalHeight(l.c.x + Mathf.Cos(a) * rr, l.c.y + Mathf.Sin(a) * rr));
                }
                l.level = Mathf.Max(0.6f, mn - 0.35f);
                if (l.depth <= 0f) l.depth = l.kind == 3 ? 0.7f : Mathf.Clamp(l.r * 0.05f, 0.9f, 3.2f);
            }
            _lakesReady = true;
        }

        /// <summary>Gol canaklarini araziye uygular (yalniz alcaltir; kiyi yumusak egimli).</summary>
        static float LakeApply(float x, float z, float h0)
        {
            if (!_lakesReady) return h0;
            float h = h0;
            for (int i = 0; i < _lakes.Count; i++)
            {
                var l = _lakes[i];
                float dx = x - l.c.x, dz = z - l.c.y;
                float lim = l.r * 1.4f + 70f;
                if (dx * dx + dz * dz > lim * lim) continue;
                float q = LakeQ(l, x, z);
                float rr = Mathf.Sqrt(dx * dx + dz * dz) / Mathf.Max(0.01f, q);
                float target;
                if (q < 1f) target = l.level - l.depth * (1f - q * q) * (1f - 0.25f * q) - 0.05f;
                else target = l.level - 0.05f + (q - 1f) * rr * 0.11f;
                float F = Mathf.Clamp((h - l.level) * 3.5f, 8f, 60f);
                float t = q <= 1f ? 0f : Smooth(0f, F, (q - 1f) * rr);
                h = Mathf.Min(h, Mathf.Lerp(target, h, t));
            }
            return h;
        }

        /// <summary>En yakin golun (q &lt; 2) bilgisi; yoksa null.</summary>
        static Lake NearLake(float x, float z, out float q)
        {
            q = 99f;
            if (!_lakesReady) return null;
            Lake best = null;
            for (int i = 0; i < _lakes.Count; i++)
            {
                var l = _lakes[i];
                float dx = x - l.c.x, dz = z - l.c.y;
                float lim = l.r * 2.2f + 10f;
                if (dx * dx + dz * dz > lim * lim) continue;
                float qq = LakeQ(l, x, z);
                if (qq < q) { q = qq; best = l; }
            }
            return q < 2.2f ? best : null;
        }

        /// <summary>Nokta bir golun suyu / buzu altinda mi?</summary>
        static bool InLake(float x, float z, float h, float margin = 0.08f)
        {
            var l = NearLake(x, z, out float q);
            return l != null && q < 1.35f && h < l.level + margin;
        }

        static void SetupCave()
        {
            _caveRot = Quaternion.Euler(0f, CaveYaw, 0f);
            var entranceLocal = new Vector3(-64f, 0f, -3.5f);
            var e = new Vector3(CaveXZ.x, 0, CaveXZ.y) + _caveRot * entranceLocal;
            _caveReady = false;
            float floor = RawHeight(e.x, e.z) + 0.4f;
            _cavePos = new Vector3(CaveXZ.x, floor, CaveXZ.y);
            _caveReady = true;
        }

        /// <summary>Magara bolgesi icin agirlik (1 = magara zemini / girisi).</summary>
        static float CaveWeight(float x, float z, out float ellipse)
        {
            ellipse = 99f;
            if (!_caveReady) return 0f;
            var l = Quaternion.Inverse(_caveRot) * new Vector3(x - _cavePos.x, 0f, z - _cavePos.z);
            ellipse = Mathf.Sqrt((l.x / 38f) * (l.x / 38f) + (l.z / 32f) * (l.z / 32f));
            float wE = Smooth(1.45f, 1.0f, ellipse);
            float wC = 0f;
            if (l.x < -15f)
            {
                float across = Mathf.Abs(l.z + 3.5f);
                float along = Smooth(-100f, -62f, l.x);
                wC = Smooth(18f, 8f, across) * along;
            }
            return Mathf.Max(wE, wC);
        }

        public static float Height(float x, float z)
        {
            float h = HeightPre(x, z);
            if (CliffV3 && !_legacy) h += TerraceDelta(x, z, h, out float tone);
            return h;
        }

        /// <summary>Kaya basamaklari uygulanmadan onceki arazi (round 14 Height).</summary>
        static float HeightPre(float x, float z)
        {
            float h = RawHeight(x, z);
            float w = CaveWeight(x, z, out float e);
            if (w > 0f) h = Mathf.Lerp(h, _cavePos.y, w);
            if (e < 1.7f) h = Mathf.Max(h, _cavePos.y - 1.2f - 25f * Mathf.Max(0f, e - 1.2f));
            return h;
        }

        // ==================================================================
        // Round 15: kaya basamaklari (strata). Dik yamac / falez / dag yuzlerinde yukseklik alani basamaklanir:
        // her tabakada genis, hafif egimli bir raf (isik alan ust yuz) + dik bir kaya duvari (golgeli yuz).
        // Kontur cizgisi gibi gorunmesin diye: tabakalar egik (dip), alcak frekansla bukulu, ~26 m'lik Voronoi
        // bloklarina bolunmus (her blok kendi tabaka kaymasi ve kalinligi -> dikey eklem / catlaklar).
        // Bu parcalar 1 m izgarayla (TerrRF) uretilir; komsu kaba parcayla kenarlari dikislenir.

        public static bool CliffV3 = true;
        public static float TerrT = 6.5f;          // tabaka kalinligi (m)
        public static float TerrLedge = 0.45f;     // tabakanin raf kismi (0..1)
        public static float TerrLedgeRise = 0.12f; // rafin egimi (dogal egime oran)
        public static float TerrCrease = 0.22f;    // raf / duvar kirisinin yumusakligi
        public static float TerrTilt = 0.28f;      // blok basina tabaka egimi (+-)
        public static float TerrWarp = 0.9f;       // tabaka kalinligi duzensizligi
        public static float TerrBlock = 20f;       // Voronoi blok boyu (m)
        public static float TerrCrack = 0.5f;      // blok sinirinda eklem oyugu (m)
        public static float TerrS0 = 0.42f, TerrS1 = 0.9f;   // egim (|grad|) esikleri: altinda basamak yok
        public static int TerrRF = 3;              // basamakli parcalarda izgara incelme orani (3 m / 3 = 1 m)

        static float[] _terrW;      // (Cells+1)^2 basamak agirligi
        static float[] _terrS;      // (Cells+1)^2 basamak oncesi egim |grad| (bulanik)
        static bool[] _refine;      // parca basina: ince izgara mi
        static readonly Dictionary<int, float[]> _fineH = new Dictionary<int, float[]>();

        static float Hash1(int a, int b, int c)
        {
            unchecked
            {
                uint h = (uint)a * 374761393u + (uint)b * 668265263u + (uint)c * 2246822519u + 1013904223u;
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777216f;
            }
        }

        static void EnsureTerrW()
        {
            if (_terrW != null) return;
            int n = Cells + 1;
            var hp = new float[n * n];
            for (int iz = 0; iz < n; iz++)
                for (int ix = 0; ix < n; ix++)
                    hp[iz * n + ix] = HeightPre(-Half + ix * Cell, -Half + iz * Cell);
            var w = new float[n * n];
            var sl = new float[n * n];
            for (int iz = 1; iz < n - 1; iz++)
                for (int ix = 1; ix < n - 1; ix++)
                {
                    int i = iz * n + ix;
                    float h = hp[i];
                    if (h < 0.8f) continue;
                    float gx = (hp[i + 1] - hp[i - 1]) / (2f * Cell), gz = (hp[i + n] - hp[i - n]) / (2f * Cell);
                    float s = Mathf.Sqrt(gx * gx + gz * gz);
                    sl[i] = s;
                    float x = -Half + ix * Cell, z = -Half + iz * Cell;
                    // alcak cayir / orman tepeleri (dag, tundra ve col disi) basamaklanmaz: orada yalniz gercek falez (s > ~1)
                    float lowland = Smooth(42f, 26f, h) * (1f - DesertW(x / S, z / S)) * (1f - TundraBand(x / S, z / S));
                    float v = Smooth(TerrS0 + 0.45f * lowland, TerrS1 + 0.45f * lowland, s);
                    if (v <= 0f) continue;
                    v *= Smooth(1.2f, 4f, h);                                   // su cizgisi / kumsal
                    CaveWeight(x, z, out float e); v *= Smooth(1.5f, 2.3f, e);   // magara ve girisi
                    v *= Smooth(1.25f, 1.8f, GlacierQ(x, z, out float gt));      // buzul dili + yan buz duvarlari (buz q<1)
                    if (v > 0f && RiverQuery(x, z, out var q)) v *= Smooth(q.hw + q.bankW + 4f, q.hw + q.bankW + 14f, q.d);
                    if (v > 0f && NearLake(x, z, out float lq) != null) v *= Smooth(1.25f, 1.7f, lq);
                    if (v > 0f) v *= Smooth(3f, 8f, PathDist(x, z));
                    if (v > 0f && SnowTerraceFix && !_legacy && ix > 1 && iz > 1 && ix < n - 2 && iz < n - 2)
                    {
                        // round 15c: karla kapli orta egimli yamaclarda basamaklar kar altinda "ziggurat" gibi okunuyordu:
                        // kar basamaklari doldurur -> karli yamacta basamak yalniz gercek falezde (s > ~1.6) kalir
                        var bio = GetBiome(x, z, h);
                        if (bio.tundra > 0.01f)
                        {
                            var nP = new Vector3(-gx, 1f, -gz).normalized;
                            float lapP = (hp[i + 2] + hp[i - 2] + hp[i + 2 * n] + hp[i - 2 * n]) * 0.25f - h;
                            float snw = SnowWeightL(x, z, h, nP, bio, lapP);
                            v *= 1f - 0.85f * snw * (1f - Smooth(1.0f, 1.7f, s));
                        }
                    }
                    w[i] = v;
                }
            // yumusak gecis: iki kez 3x3 bulanik
            for (int pass = 0; pass < 2; pass++)
            {
                var o = new float[n * n];
                for (int iz = 1; iz < n - 1; iz++)
                    for (int ix = 1; ix < n - 1; ix++)
                    {
                        int i = iz * n + ix; float s = 0f;
                        for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++) s += w[i + dz * n + dx];
                        o[i] = Mathf.Max(w[i] * 0.6f, s / 9f);
                    }
                w = o;
            }
            _terrW = w;
            {
                var o = new float[n * n];
                for (int iz = 1; iz < n - 1; iz++)
                    for (int ix = 1; ix < n - 1; ix++)
                    {
                        int i = iz * n + ix; float s = 0f;
                        for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++) s += sl[i + dz * n + dx];
                        o[i] = s / 9f;
                    }
                _terrS = o;
            }
            int chunks = Cells / ChunkCells;
            _refine = new bool[chunks * chunks];
            for (int cz = 0; cz < chunks; cz++)
                for (int cx = 0; cx < chunks; cx++)
                {
                    float mx = 0f;
                    for (int iz = 0; iz <= ChunkCells; iz++)
                        for (int ix = 0; ix <= ChunkCells; ix++)
                            mx = Mathf.Max(mx, w[(cz * ChunkCells + iz) * n + cx * ChunkCells + ix]);
                    _refine[cz * chunks + cx] = mx > 0.02f;
                }
        }

        public static float TerraceW(float x, float z)
        {
            if (_terrW == null) EnsureTerrW();   // HeightPre kullanir: Height'a geri girmez
            int n = Cells + 1;
            float fx = (x + Half) / Cell, fz = (z + Half) / Cell;
            int ix = Mathf.FloorToInt(fx), iz = Mathf.FloorToInt(fz);
            if (ix < 0 || iz < 0 || ix >= Cells || iz >= Cells) return 0f;
            float u = fx - ix, v = fz - iz;
            int a = iz * n + ix;
            return Mathf.Lerp(Mathf.Lerp(_terrW[a], _terrW[a + 1], u), Mathf.Lerp(_terrW[a + n], _terrW[a + n + 1], u), v);
        }

        static float TerraceS(float x, float z)
        {
            int n = Cells + 1;
            float fx = (x + Half) / Cell, fz = (z + Half) / Cell;
            int ix = Mathf.FloorToInt(fx), iz = Mathf.FloorToInt(fz);
            if (ix < 0 || iz < 0 || ix >= Cells || iz >= Cells) return 0f;
            float u = fx - ix, v = fz - iz;
            int a = iz * n + ix;
            return Mathf.Lerp(Mathf.Lerp(_terrS[a], _terrS[a + 1], u), Mathf.Lerp(_terrS[a + n], _terrS[a + n + 1], u), v);
        }

        /// <summary>Basamak farki (m, &lt;= 0) ve tabaka tonu (0..1; basamak yoksa -1).</summary>
        static float TerraceDelta(float x, float z, float h, out float tone)
        {
            tone = -1f;
            float w = TerraceW(x, z);
            if (w <= 0.001f) return 0f;
            // Voronoi bloklari (xz): en yakin ve ikinci en yakin oznitelik noktasi
            float bx = x / TerrBlock, bz = z / TerrBlock;
            int ci = Mathf.FloorToInt(bx), cj = Mathf.FloorToInt(bz);
            float d1 = 1e9f, d2 = 1e9f; int id = 0; float fcx = 0f, fcz = 0f;
            for (int dj = -1; dj <= 1; dj++)
                for (int di = -1; di <= 1; di++)
                {
                    int a = ci + di, b = cj + dj;
                    float px = a + 0.15f + 0.7f * Hash1(a, b, 1), pz = b + 0.15f + 0.7f * Hash1(a, b, 2);
                    float dd = (px - bx) * (px - bx) + (pz - bz) * (pz - bz);
                    if (dd < d1) { d2 = d1; d1 = dd; id = a * 7919 + b; fcx = px * TerrBlock; fcz = pz * TerrBlock; }
                    else if (dd < d2) d2 = dd;
                }
            float hb = Hash1(id, 3, 5), hb2 = Hash1(id, 9, 4);
            float s0 = TerraceS(x, z);
            // sarp falezde (s0 > ~1.3) kalin tabaka + gercekten duz raf: yoksa raf 1 m izgarada kaybolur, duz duvar kalir
            // sarp falez (s0 > ~1.5): 1 m yukseklik izgarasi yatay raf dudagini dikeyde 2-3 m'lik testere disine ceviriyor;
            // orada basamak hafifler, kiris yumusar (duvar duz kaya yuzu kalir, raflar orta egimli yamaclarda)
            float T = TerrT * (0.75f + 0.5f * hb2) * Mathf.Lerp(1f, 1.25f, Smooth(1.2f, 2.6f, s0));
            w *= Mathf.Lerp(1f, 0.3f, Smooth(1.5f, 2.6f, s0));
            // egik, bukulmus tabaka koordinati (yukseklikle artar). Her blok kendi egimiyle (kirik, yer yer devrik tabaka):
            // konik tepede halkalar "ziggurat" gibi ust uste dizilmesin.
            float tx = (Hash1(id, 21, 2) - 0.5f) * 2f * TerrTilt, tz = (Hash1(id, 22, 3) - 0.5f) * 2f * TerrTilt;
            float u = h + x * 0.045f - z * 0.03f + Fbm(x * 0.006f + 3f, z * 0.006f + 11f, 2) * 7f + hb * T
                      + (x - fcx) * tx + (z - fcz) * tz;
            // tabaka kalinligi duzensiz: koordinat yavasca sikisip genisler (ince + kalin tabakalar karisik)
            u += TerrWarp * T * (Mathf.PerlinNoise(u / T * 0.37f + hb * 17f, hb2 * 13f + x * 0.004f) - 0.5f);
            float k = Mathf.Floor(u / T), f = u / T - k;
            // raf genisligi tabaka + blok basina ve yanal olarak degisir (bir yerde genis raf, biraz otede neredeyse duvar)
            float lat = Mathf.PerlinNoise(x * 0.05f + k * 3.1f, z * 0.05f + hb * 9f);
            float a2 = Mathf.Clamp(TerrLedge * (0.55f + 0.5f * Hash1((int)k, id, 7) + 0.6f * (lat - 0.5f)), 0.12f, 0.75f);
            float r = TerrLedgeRise;
            float crease = TerrCrease * Mathf.Lerp(1f, 2.2f, Smooth(1.0f, 2.2f, s0));
            float p = r * f;
            float q2 = a2 * r + (f - a2) * (1f - a2 * r) / (1f - a2);
            float g = 0.5f * (p + q2 + Mathf.Sqrt((p - q2) * (p - q2) + crease * crease));
            float delta = T * (g - f);
            // blok sinirinda dar eklem oyugu (dikey catlak)
            float edge = (Mathf.Sqrt(d2) - Mathf.Sqrt(d1)) * TerrBlock;   // ~ sinira uzaklik * 2 (m)
            delta -= TerrCrack * Smooth(1.6f, 0.2f, edge);
            tone = Hash1((int)k, id, 11);
            return delta * w;
        }

        static bool IsRefined(int cx, int cz)
        {
            int chunks = Cells / ChunkCells;
            if (!CliffV3 || cx < 0 || cz < 0 || cx >= chunks || cz >= chunks) return false;
            TerraceW(0f, 0f);
            return _refine[cz * chunks + cx];
        }

        /// <summary>Parca kose yukseklikleri (render ile ayni). Ince parcada kaba komsuya bakan kenar dogrusal dikislenir.</summary>
        static float[] ChunkHeights(int cx, int cz, out int rf)
        {
            rf = IsRefined(cx, cz) ? TerrRF : 1;
            int cells = ChunkCells * rf; float cell = Cell / rf; int n = cells + 1;
            float ox = -Half + cx * ChunkCells * Cell, oz = -Half + cz * ChunkCells * Cell;
            var hs = new float[n * n];
            for (int iz = 0; iz < n; iz++)
                for (int ix = 0; ix < n; ix++)
                    hs[iz * n + ix] = Height(ox + ix * cell, oz + iz * cell);
            if (rf > 1)
            {
                bool sL = !IsRefined(cx - 1, cz), sR = !IsRefined(cx + 1, cz), sB = !IsRefined(cx, cz - 1), sT = !IsRefined(cx, cz + 1);
                for (int i = 0; i < n; i++)
                {
                    if (i % rf == 0) continue;
                    int i0 = i - i % rf, i1 = i0 + rf; float t = (i % rf) / (float)rf;
                    if (sL) hs[i * n] = Mathf.Lerp(hs[i0 * n], hs[i1 * n], t);
                    if (sR) hs[i * n + cells] = Mathf.Lerp(hs[i0 * n + cells], hs[i1 * n + cells], t);
                    if (sB) hs[i] = Mathf.Lerp(hs[i0], hs[i1], t);
                    if (sT) hs[cells * n + i] = Mathf.Lerp(hs[cells * n + i0], hs[cells * n + i1], t);
                }
            }
            return hs;
        }

        /// <summary>Ucgen icinde yukseklik (TerrainMesh kosegen kuraliyla ayni). u,v hucre ici 0..1.</summary>
        static float TriLerp(float ha, float hb, float hc, float hd, float u, float v)
        {
            if (Mathf.Abs(ha - hd) < Mathf.Abs(hb - hc))
                return v >= u ? ha + u * (hd - hc) + v * (hc - ha) : ha + u * (hb - ha) + v * (hd - hb);
            return u + v <= 1f ? ha + u * (hb - ha) + v * (hc - ha) : hd + (1f - u) * (hc - hd) + (1f - v) * (hb - hd);
        }

        /// <summary>Ince parcalarda render zemini (onbellekli).</summary>
        static bool FineRenderedHeight(float x, float z, out float y)
        {
            y = 0f;
            float span = ChunkCells * Cell;
            int cx = Mathf.FloorToInt((x + Half) / span), cz = Mathf.FloorToInt((z + Half) / span);
            if (!IsRefined(cx, cz)) return false;
            int chunks = Cells / ChunkCells;
            int key = cz * chunks + cx;
            if (!_fineH.TryGetValue(key, out var hs)) { hs = ChunkHeights(cx, cz, out int rf0); _fineH[key] = hs; }
            int rf = TerrRF, cells = ChunkCells * rf, n = cells + 1; float cell = Cell / rf;
            float fx = (x - (-Half + cx * span)) / cell, fz = (z - (-Half + cz * span)) / cell;
            int ix = Mathf.Clamp(Mathf.FloorToInt(fx), 0, cells - 1), iz = Mathf.Clamp(Mathf.FloorToInt(fz), 0, cells - 1);
            int a = iz * n + ix;
            y = TriLerp(hs[a], hs[a + 1], hs[a + n], hs[a + n + 1], Mathf.Clamp01(fx - ix), Mathf.Clamp01(fz - iz));
            return true;
        }

        static Vector3 Normal(float x, float z)
        {
            const float e = 1.2f;
            float hx = Height(x + e, z) - Height(x - e, z);
            float hz = Height(x, z + e) - Height(x, z - e);
            return new Vector3(-hx, 2f * e, -hz).normalized;
        }

        static float Slope(float x, float z) => 1f - Normal(x, z).y;

        // ==================================================================
        // Nehir: kuzey tundradan (dag eteginde kaynak) adanin ortasindan gecip lagune dokulur;
        // lagunden bati denizine deniz seviyesinde bir cikis kolu iner. Tek nehir sistemi.

        // tasarim olceginde kontrol noktalari (kaynak -> lagun)
        static readonly Vector2[] RiverCtrl =
        {
            new Vector2(84f, 172f), new Vector2(73f, 152f), new Vector2(57f, 130f), new Vector2(39f, 107f), new Vector2(25f, 83f),
            new Vector2(17f, 57f), new Vector2(12f, 31f), new Vector2(4f, 7f), new Vector2(-12f, -13f), new Vector2(-34f, -21f),
            new Vector2(-54f, -10f), new Vector2(-67f, 8f), new Vector2(-78f, 24f)
        };
        // lagun -> bati denizi (deniz seviyesinde haliç)
        static readonly Vector2[] OutflowCtrl =
        {
            new Vector2(-126f, 46f), new Vector2(-152f, 56f), new Vector2(-178f, 60f), new Vector2(-204f, 56f), new Vector2(-230f, 62f),
            new Vector2(-258f, 70f), new Vector2(-290f, 74f), new Vector2(-350f, 76f)
        };
        static readonly float[] FordAt = { 0.24f, 0.5f, 0.76f };   // gecitler (upper nehir uzunlugunun orani)

        class RSample
        {
            public Vector2 p, tan;
            public float s, W, hw, depth, bankH, bankW, gravel, drinkL, drinkR, raise, wet, grade;
        }

        struct RNode
        {
            public float d, W, hw, depth, bankH, bankW, gravel, raise, wet, fx, fz, grade;
        }

        /// <summary>Nehir sorgusu (bilineer): d = orta cizgiye uzaklik, W = su seviyesi, hw = yari genislik.</summary>
        public struct RiverQ
        {
            public float d, W, hw, depth, bankH, bankW, gravel, raise, wet, fx, fz, grade;
        }

        static List<RSample> _rs;                 // tum ornekler
        static List<int> _strandEnd;              // her kolun son ornek indeksi (dahil)
        static int _upperCount;                   // ilk kol (kaynak -> lagun) ornek sayisi
        static float _upperLen;
        static RNode[] _rf;
        static float _rfX0, _rfZ0;
        static int _rfW, _rfH;
        const float RF = 4f;
        static bool _riverReady;
        static readonly List<Vector3> _fords = new List<Vector3>();
        static readonly List<float> _drinkS = new List<float>();
        static readonly List<int> _drinkSide = new List<int>();

        static List<Vector2> SampleSpline(Vector2[] ctrl, float step, float wiggle, float seed)
        {
            var pts = new List<Vector2>();
            int n = ctrl.Length;
            for (int i = 0; i < n - 1; i++)
            {
                Vector2 p0 = ctrl[Mathf.Max(0, i - 1)] * S, p1 = ctrl[i] * S, p2 = ctrl[i + 1] * S, p3 = ctrl[Mathf.Min(n - 1, i + 2)] * S;
                float len = (p2 - p1).magnitude;
                int k = Mathf.Max(2, Mathf.CeilToInt(len / step));
                for (int j = 0; j < k; j++)
                {
                    float t = j / (float)k;
                    float t2 = t * t, t3 = t2 * t;
                    var q = 0.5f * ((2f * p1) + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
                    pts.Add(q);
                }
            }
            pts.Add(ctrl[n - 1] * S);
            // dogal kivrim: dik yonde yavas gurultu
            if (wiggle > 0f)
            {
                var outp = new List<Vector2>(pts.Count);
                float s = 0f;
                for (int i = 0; i < pts.Count; i++)
                {
                    if (i > 0) s += (pts[i] - pts[i - 1]).magnitude;
                    var tan = (pts[Mathf.Min(pts.Count - 1, i + 1)] - pts[Mathf.Max(0, i - 1)]).normalized;
                    var nrm = new Vector2(-tan.y, tan.x);
                    float fade = Smooth(0f, 60f, s) * Smooth(0f, 60f, (pts.Count - 1 - i) * step);
                    outp.Add(pts[i] + nrm * Fbm(s * 0.0042f + seed, seed * 0.37f, 2) * wiggle * fade);
                }
                pts = outp;
            }
            return pts;
        }

        static void BuildRiver()
        {
            _rs = new List<RSample>();
            _strandEnd = new List<int>();
            _fords.Clear(); _drinkS.Clear(); _drinkSide.Clear();

            // ---- ust kol: kaynak -> lagun
            var up = SampleSpline(RiverCtrl, 4f, 13f, 3.3f);
            int n = up.Count;
            var ss = new float[n];
            for (int i = 1; i < n; i++) ss[i] = ss[i - 1] + (up[i] - up[i - 1]).magnitude;
            float L = ss[n - 1];
            _upperLen = L;
            var tans = new Vector2[n];
            for (int i = 0; i < n; i++) tans[i] = (up[Mathf.Min(n - 1, i + 1)] - up[Mathf.Max(0, i - 1)]).normalized;
            // yatak tabani: orta + iki yanin en alcagi (vadiyi izlesin)
            var baseH = new float[n];
            for (int i = 0; i < n; i++)
            {
                var nr = new Vector2(-tans[i].y, tans[i].x);
                float c = BaseHeight(up[i].x, up[i].y);
                float a = BaseHeight(up[i].x + nr.x * 14f, up[i].y + nr.y * 14f);
                float b = BaseHeight(up[i].x - nr.x * 14f, up[i].y - nr.y * 14f);
                baseH[i] = (c + Mathf.Min(a, b)) * 0.5f;
            }
            var sb = new float[n];
            for (int i = 0; i < n; i++)
            {
                float sum = 0f; int cnt = 0;
                for (int j = Mathf.Max(0, i - 12); j <= Mathf.Min(n - 1, i + 12); j++) { sum += baseH[j]; cnt++; }
                sb[i] = sum / cnt;
            }
            const float endW = 0.06f;
            var W = new float[n];
            for (int i = 0; i < n; i++)
            {
                float w = sb[i] - 1.25f;
                if (i > 0) w = Mathf.Min(w, W[i - 1] - 0.0012f * (ss[i] - ss[i - 1]));
                W[i] = w;
            }
            for (int i = 0; i < n; i++) W[i] = Mathf.Max(W[i], endW + (L - ss[i]) * 0.0007f);
            // yumusat + yeniden tekduze azalan yap
            var W2 = new float[n];
            for (int i = 0; i < n; i++)
            {
                float sum = 0f; int cnt = 0;
                for (int j = Mathf.Max(0, i - 6); j <= Mathf.Min(n - 1, i + 6); j++) { sum += W[j]; cnt++; }
                W2[i] = sum / cnt;
            }
            for (int i = 1; i < n; i++) W2[i] = Mathf.Min(W2[i], W2[i - 1] - 0.0004f * (ss[i] - ss[i - 1]));

            // icme noktalari: esit aralikla, kiyilar donusumlu; gecitlerden ve baslangic alanindan uzak
            var spawnW = Spawn;
            int side = 1;
            int want = 8;
            float step = (L - 180f) / (want - 1);
            for (int k = 0; k < want; k++)
            {
                float s = 70f + k * step;
                bool nearFord = false;
                foreach (var f in FordAt) if (Mathf.Abs(s - f * L) < 60f) nearFord = true;
                if (nearFord) s += 70f;
                int idx = 0;
                while (idx < n - 1 && ss[idx] < s) idx++;
                if ((up[idx] - spawnW).magnitude < 110f) continue;
                _drinkS.Add(s);
                // kiyi tarafi: o noktada daha alcak/yumusak olan taraf tercih edilir, yoksa donusumlu
                var nr = new Vector2(-tans[idx].y, tans[idx].x);
                float hl = BaseHeight(up[idx].x + nr.x * 30f, up[idx].y + nr.y * 30f);
                float hr = BaseHeight(up[idx].x - nr.x * 30f, up[idx].y - nr.y * 30f);
                int pick = Mathf.Abs(hl - hr) > 2.5f ? (hl < hr ? 1 : -1) : side;
                _drinkSide.Add(pick);
                side = -pick;
            }

            for (int i = 0; i < n; i++)
            {
                float s = ss[i];
                float u = s / L;
                var r = new RSample { p = up[i], tan = tans[i], s = s, W = W2[i] };
                float wob = Mathf.PerlinNoise(s * 0.009f + 3f, 1.7f) - 0.5f;
                r.hw = Mathf.Lerp(4.2f, 9.5f, Smooth(0f, 1f, u)) * (1f + wob * 0.4f);
                r.depth = Mathf.Lerp(0.95f, 1.75f, u);
                r.bankH = 0.75f + Mathf.PerlinNoise(s * 0.011f + 9f, 4.2f) * 0.55f;
                r.bankW = 6f + Mathf.PerlinNoise(s * 0.013f + 7f, 2.1f) * 3.5f;
                // kaynak gozu: kucuk bir gol
                float src = Smooth(26f, 0f, s);
                r.hw *= 1f + src * 0.9f;
                r.depth = Mathf.Lerp(r.depth, 1.3f, src);
                // gecitler: genis, sig, cakilli
                foreach (var f in FordAt)
                {
                    float g = Mathf.Exp(-Mathf.Pow((s - f * L) / 20f, 2f));
                    r.depth *= 1f - 0.78f * g;
                    r.hw *= 1f + 0.35f * g;
                    r.bankH = Mathf.Lerp(r.bankH, 0.3f, g);
                    r.bankW = Mathf.Lerp(r.bankW, 11f, g);
                    r.gravel = Mathf.Max(r.gravel, g);
                }
                for (int k = 0; k < _drinkS.Count; k++)
                {
                    float g = Mathf.Exp(-Mathf.Pow((s - _drinkS[k]) / 16f, 2f));
                    if (_drinkSide[k] > 0) r.drinkL = Mathf.Max(r.drinkL, g); else r.drinkR = Mathf.Max(r.drinkR, g);
                }
                // lagune giris: setler kalkar, yatak lagun tabanina karisir
                float end = Smooth(L - 70f, L - 10f, s);
                r.raise = 1f - end;
                r.W = Mathf.Lerp(r.W, -0.2f, Smooth(L - 30f, L, s));
                r.wet = r.W > 0.18f ? 1f : 0f;
                r.grade = i > 0 ? Mathf.Max(0f, (W2[i - 1] - W2[i]) / Mathf.Max(0.01f, ss[i] - ss[i - 1])) : 0f;
                _rs.Add(r);
            }
            // egimi yumusat (kopuk/akis hizi icin)
            for (int i = 0; i < n; i++)
            {
                float sum = 0f; int cnt = 0;
                for (int j = Mathf.Max(0, i - 8); j <= Mathf.Min(n - 1, i + 8); j++) { sum += _rs[j].grade; cnt++; }
                _rs[i].grade = sum / cnt;
            }
            _upperCount = n;
            _strandEnd.Add(n - 1);
            foreach (var f in FordAt)
            {
                int idx = 0;
                while (idx < n - 1 && ss[idx] < f * L) idx++;
                _fords.Add(new Vector3(up[idx].x, W2[idx], up[idx].y));
            }

            // ---- cikis kolu: deniz seviyesinde (okyanus duzlemi doldurur), sadece oyar
            var outp = SampleSpline(OutflowCtrl, 5f, 10f, 8.1f);
            int m = outp.Count;
            float so = 0f;
            for (int i = 0; i < m; i++)
            {
                if (i > 0) so += (outp[i] - outp[i - 1]).magnitude;
                var tan = (outp[Mathf.Min(m - 1, i + 1)] - outp[Mathf.Max(0, i - 1)]).normalized;
                float u = i / (float)(m - 1);
                var r = new RSample
                {
                    p = outp[i], tan = tan, s = so, W = 0f,
                    hw = Mathf.Lerp(8f, 15f, u) * (1f + (Mathf.PerlinNoise(so * 0.01f, 8.8f) - 0.5f) * 0.35f),
                    depth = 2.4f, bankH = 0.8f, bankW = 8f, raise = 0f, wet = 0f, grade = 0.004f
                };
                _rs.Add(r);
            }
            _strandEnd.Add(_rs.Count - 1);

            // ---- alan izgarasi (en yakin segment, oznitelikler orada hesaplanir)
            float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
            foreach (var r in _rs)
            {
                minX = Mathf.Min(minX, r.p.x); maxX = Mathf.Max(maxX, r.p.x);
                minZ = Mathf.Min(minZ, r.p.y); maxZ = Mathf.Max(maxZ, r.p.y);
            }
            const float margin = 250f;
            _rfX0 = minX - margin; _rfZ0 = minZ - margin;
            _rfW = Mathf.CeilToInt((maxX - minX + 2f * margin) / RF) + 1;
            _rfH = Mathf.CeilToInt((maxZ - minZ + 2f * margin) / RF) + 1;
            _rf = new RNode[_rfW * _rfH];
            for (int iz = 0; iz < _rfH; iz++)
            for (int ix = 0; ix < _rfW; ix++)
            {
                var q = new Vector2(_rfX0 + ix * RF, _rfZ0 + iz * RF);
                float best = float.MaxValue, bestR2 = float.MaxValue; int bi = 0; float bt = 0f; float bsign = 1f;
                int start = 0;
                for (int sIdx = 0; sIdx < _strandEnd.Count; sIdx++)
                {
                    int endI = _strandEnd[sIdx];
                    for (int i = start; i < endI; i++)
                    {
                        var a = _rs[i].p; var b = _rs[i + 1].p;
                        var ab = b - a;
                        // hizli eleme (segmentler <= ~6 m)
                        float dx0 = q.x - a.x, dz0 = q.y - a.y;
                        if (dx0 * dx0 + dz0 * dz0 > bestR2) continue;
                        float t = Mathf.Clamp01(Vector2.Dot(q - a, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
                        var c = a + ab * t;
                        float d = (q - c).sqrMagnitude;
                        if (d < best)
                        {
                            best = d; bi = i; bt = t;
                            float br = Mathf.Sqrt(d) + 7f; bestR2 = br * br;
                            bsign = (ab.x * (q.y - a.y) - ab.y * (q.x - a.x)) >= 0f ? 1f : -1f;
                        }
                    }
                    start = endI + 1;
                }
                var r0 = _rs[bi]; var r1 = _rs[bi + 1];
                var node = new RNode
                {
                    d = Mathf.Sqrt(best),
                    W = Mathf.Lerp(r0.W, r1.W, bt),
                    hw = Mathf.Lerp(r0.hw, r1.hw, bt),
                    depth = Mathf.Lerp(r0.depth, r1.depth, bt),
                    bankH = Mathf.Lerp(r0.bankH, r1.bankH, bt),
                    bankW = Mathf.Lerp(r0.bankW, r1.bankW, bt),
                    gravel = Mathf.Lerp(r0.gravel, r1.gravel, bt),
                    raise = Mathf.Lerp(r0.raise, r1.raise, bt),
                    wet = Mathf.Min(r0.wet, r1.wet),
                    grade = Mathf.Lerp(r0.grade, r1.grade, bt),
                };
                var tn = Vector2.Lerp(r0.tan, r1.tan, bt).normalized;
                node.fx = tn.x; node.fz = tn.y;
                // icme noktasi: o kiyida set alcak ve genis (camurlu, yumusak inis)
                float drink = bsign > 0f ? Mathf.Lerp(r0.drinkL, r1.drinkL, bt) : Mathf.Lerp(r0.drinkR, r1.drinkR, bt);
                if (drink > 0.001f)
                {
                    node.bankH = Mathf.Lerp(node.bankH, 0.22f, drink);
                    node.bankW = Mathf.Lerp(node.bankW, 14f, drink);
                    node.gravel = Mathf.Max(node.gravel, drink * 0.9f);
                }
                _rf[iz * _rfW + ix] = node;
            }
            _riverReady = true;
        }

        /// <summary>Nehir alanini bilineer sorgular. Alan disinda false.</summary>
        public static bool RiverQuery(float x, float z, out RiverQ q)
        {
            q = new RiverQ { d = 1e6f };
            if (!_riverReady) BuildRiver();
            float fx = (x - _rfX0) / RF, fz = (z - _rfZ0) / RF;
            if (fx < 0f || fz < 0f || fx >= _rfW - 1 || fz >= _rfH - 1) return false;
            int ix = (int)fx, iz = (int)fz;
            float tx = fx - ix, tz = fz - iz;
            int i00 = iz * _rfW + ix;
            var a = _rf[i00]; var b = _rf[i00 + 1]; var c = _rf[i00 + _rfW]; var d = _rf[i00 + _rfW + 1];
            float w00 = (1 - tx) * (1 - tz), w10 = tx * (1 - tz), w01 = (1 - tx) * tz, w11 = tx * tz;
            q.d = a.d * w00 + b.d * w10 + c.d * w01 + d.d * w11;
            if (q.d > 240f) return false;
            q.W = a.W * w00 + b.W * w10 + c.W * w01 + d.W * w11;
            q.hw = a.hw * w00 + b.hw * w10 + c.hw * w01 + d.hw * w11;
            q.depth = a.depth * w00 + b.depth * w10 + c.depth * w01 + d.depth * w11;
            q.bankH = a.bankH * w00 + b.bankH * w10 + c.bankH * w01 + d.bankH * w11;
            q.bankW = a.bankW * w00 + b.bankW * w10 + c.bankW * w01 + d.bankW * w11;
            q.gravel = a.gravel * w00 + b.gravel * w10 + c.gravel * w01 + d.gravel * w11;
            q.raise = a.raise * w00 + b.raise * w10 + c.raise * w01 + d.raise * w11;
            q.wet = a.wet * w00 + b.wet * w10 + c.wet * w01 + d.wet * w11;
            q.fx = a.fx * w00 + b.fx * w10 + c.fx * w01 + d.fx * w11;
            q.fz = a.fz * w00 + b.fz * w10 + c.fz * w01 + d.fz * w11;
            q.grade = a.grade * w00 + b.grade * w10 + c.grade * w01 + d.grade * w11;
            return true;
        }

        /// <summary>Dogal araziye nehir yatagi, kiyi setleri ve genis vadi uygular.</summary>
        static float RiverApply(float x, float z, float h0)
        {
            if (!RiverQuery(x, z, out var q)) return h0;
            float d = q.d;
            float inner = q.hw + q.bankW;
            float floorH = q.W + q.bankH;
            float hr;
            if (d < q.hw)
            {
                float u = d / q.hw;
                hr = q.W - q.depth * (1f - u * u);
            }
            else if (d < inner)
            {
                float u = (d - q.hw) / q.bankW;
                hr = q.W + q.bankH * (1f - (1f - u) * (1f - u));
            }
            else hr = floorH;
            float F = Mathf.Clamp((h0 - floorH) * 5f, 25f, 170f);
            float t = d <= inner ? 0f : Smooth(0f, F, d - inner);
            float h = Mathf.Lerp(hr, h0, t);
            float carved = Mathf.Min(h, h0);
            return Mathf.Lerp(carved, h, Mathf.Clamp01(q.raise));
        }

        /// <summary>Burada gorunur nehir suyu var mi (ust kol)? level = su yuzeyi.</summary>
        public static bool RiverWaterAt(float x, float z, out float level)
        {
            level = 0f;
            if (!RiverQuery(x, z, out var q)) return false;
            level = q.W;
            return q.wet > 0.5f && q.d < q.hw + 2f && q.W > 0.18f;
        }

        // ==================================================================
        // Hayvan patikalari: her biyomun merkezinden en uygun icme noktasina (A*, egim cezasi, birlesen izler)

        class PathInfo { public List<Vector3> pts; public int water; public Primal.Gameplay.PrimalBiome biome; }
        static readonly List<PathInfo> _paths = new List<PathInfo>();
        static readonly List<Vector3> _waterPts = new List<Vector3>();
        static readonly List<Vector3> _waterFacing = new List<Vector3>();
        static readonly List<Vector3> _anchors = new List<Vector3>();
        static readonly List<byte> _anchorKinds = new List<byte>();
        static float[] _pf;              // patika uzaklik alani
        const float PF = 2f;
        const float PFHalf = 1250f;
        static int _pfN;
        static bool _pathsReady;

        public static float PathDist(float x, float z)
        {
            if (!_pathsReady) return 99f;
            float fx = (x + PFHalf) / PF, fz = (z + PFHalf) / PF;
            if (fx < 0f || fz < 0f || fx >= _pfN - 1 || fz >= _pfN - 1) return 99f;
            int ix = (int)fx, iz = (int)fz;
            float tx = fx - ix, tz = fz - iz;
            int i = iz * _pfN + ix;
            float a = Mathf.Lerp(_pf[i], _pf[i + 1], tx);
            float b = Mathf.Lerp(_pf[i + _pfN], _pf[i + _pfN + 1], tx);
            return Mathf.Lerp(a, b, tz);
        }

        /// <summary>Ezilmis cimen 0..1 (iz ortasinda 1, ~1.3 m'de biter): patikalar dar, araba izi gibi bant degil.</summary>
        static float Trample(float x, float z) => Smooth(1.3f, 0.25f, PathDist(x, z));

        static Vector3 AltarGuess()
        {
            // PrimalHuntSetup.BuildAltar ile ayni: spawn + yaw15 * (3, 0, 20)
            var sp = new Vector3(Spawn.x, 0f, Spawn.y);
            return sp + Quaternion.Euler(0, 15f, 0) * new Vector3(3f, 0, 20f);
        }

        static void BuildWaterPoints()
        {
            _waterPts.Clear(); _waterFacing.Clear();
            // nehir kiyisi
            for (int k = 0; k < _drinkS.Count; k++)
            {
                int idx = 0;
                while (idx < _upperCount - 1 && _rs[idx].s < _drinkS[k]) idx++;
                var r = _rs[idx];
                var nr = new Vector2(-r.tan.y, r.tan.x) * _drinkSide[k];
                // suyun 0.1-0.2 m ustundeki ilk kuru nokta
                Vector2 best = r.p + nr * (r.hw + 1.2f);
                for (float d = r.hw - 1f; d < r.hw + 10f; d += 0.25f)
                {
                    var p = r.p + nr * d;
                    if (Height(p.x, p.y) > r.W + 0.12f) { best = p + nr * 0.6f; break; }
                }
                _waterPts.Add(new Vector3(best.x, Height(best.x, best.y), best.y));
                _waterFacing.Add(new Vector3(-nr.x, 0f, -nr.y));
            }
            // lagun kiyisi (dogu, kuzey, guney)
            foreach (var ang in new[] { 20f, 95f, 250f })
            {
                var dir = new Vector2(Mathf.Cos(ang * Mathf.Deg2Rad), Mathf.Sin(ang * Mathf.Deg2Rad));
                for (float d = 20f * S; d < 70f * S; d += 1f)
                {
                    var p = Lagoon + dir * d;
                    if (Height(p.x, p.y) > 0.15f)
                    {
                        if (RiverQuery(p.x, p.y, out var q) && q.d < q.hw + 12f) break;   // nehir agzina denk gelmesin
                        _waterPts.Add(new Vector3(p.x, Height(p.x, p.y), p.y));
                        _waterFacing.Add(new Vector3(-dir.x, 0f, -dir.y));
                        break;
                    }
                }
            }
            // goller: kiyidaki yumusak inisler (donmus goller haric) - uzak surulere yakin su
            foreach (var l in _lakes)
            {
                if (l.kind == 1) continue;
                int want = l.r > 30f ? 3 : l.r > 15f ? 2 : 1;
                float a0 = l.seed * 1.7f;
                for (int k = 0; k < want; k++)
                {
                    bool ok = false;
                    for (int tr = 0; tr < 9 && !ok; tr++)
                    {
                        float a = a0 + k * Mathf.PI * 2f / want + ((tr + 1) / 2) * 0.33f * ((tr & 1) == 0 ? 1f : -1f);
                        var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                        float rr = LakeRadius(l, a);
                        for (float q = 0.55f; q < 1.9f; q += 0.02f)
                        {
                            var p = l.c + dir * rr * q;
                            if (Height(p.x, p.y) <= l.level + 0.1f) continue;
                            p += dir * 0.6f;
                            if (Slope(p.x, p.y) < 0.2f && Height(p.x, p.y) > 0.5f)
                            {
                                _waterPts.Add(new Vector3(p.x, Height(p.x, p.y), p.y));
                                _waterFacing.Add(new Vector3(-dir.x, 0f, -dir.y));
                                ok = true;
                            }
                            break;
                        }
                    }
                }
            }
            // cikis kolu kiyisi (iki yaka)
            int o0 = _upperCount;
            int on = _rs.Count - _upperCount;
            foreach (var frac in new[] { 0.35f, 0.6f })
            {
                var r = _rs[o0 + Mathf.RoundToInt(frac * (on - 1))];
                int sd = frac < 0.5f ? 1 : -1;
                var nr = new Vector2(-r.tan.y, r.tan.x) * sd;
                for (float d = r.hw - 2f; d < r.hw + 30f; d += 0.25f)
                {
                    var p = r.p + nr * d;
                    if (Height(p.x, p.y) > 0.15f)
                    {
                        p += nr * 0.6f;
                        _waterPts.Add(new Vector3(p.x, Height(p.x, p.y), p.y));
                        _waterFacing.Add(new Vector3(-nr.x, 0f, -nr.y));
                        break;
                    }
                }
            }
        }

        // patika capalari (tasarim olcegi) ve biyomlari
        static readonly Vector2[] AnchorPts =
        {
            new Vector2(-80f, 165f), new Vector2(112f, 185f), new Vector2(-12f, 128f),        // tundra
            new Vector2(-150f, 205f), new Vector2(190f, 215f), new Vector2(-40f, 225f),      // tundra (kuzey, mamut otlagi)
            new Vector2(-48f, 98f), new Vector2(92f, 112f), new Vector2(170f, 95f),          // igneli (sirt eteklerinde)
            new Vector2(32f, -42f), new Vector2(-48f, -58f), new Vector2(-22f, 45f),          // cayir
            new Vector2(118f, 40f),                                                           // gollu cayir (eski mantar vadisi)
            new Vector2(-20f, -195f), new Vector2(-95f, -175f),                               // orman (guney)
            new Vector2(205f, -20f), new Vector2(165f, -105f), new Vector2(90f, -140f), new Vector2(225f, 25f), // col
            new Vector2(-150f, -45f),                                                         // koru
            new Vector2(-55f, 88f), new Vector2(-120f, 2f),                                   // lagun
        };
        static readonly Primal.Gameplay.PrimalBiome[] AnchorKinds =
        {
            Primal.Gameplay.PrimalBiome.Tundra, Primal.Gameplay.PrimalBiome.Tundra, Primal.Gameplay.PrimalBiome.Tundra,
            Primal.Gameplay.PrimalBiome.Tundra, Primal.Gameplay.PrimalBiome.Tundra, Primal.Gameplay.PrimalBiome.Tundra,
            Primal.Gameplay.PrimalBiome.Conifer, Primal.Gameplay.PrimalBiome.Conifer, Primal.Gameplay.PrimalBiome.Conifer,
            Primal.Gameplay.PrimalBiome.Meadow, Primal.Gameplay.PrimalBiome.Meadow, Primal.Gameplay.PrimalBiome.Meadow,
            Primal.Gameplay.PrimalBiome.Meadow,
            Primal.Gameplay.PrimalBiome.Jungle, Primal.Gameplay.PrimalBiome.Jungle,
            Primal.Gameplay.PrimalBiome.Badlands, Primal.Gameplay.PrimalBiome.Badlands, Primal.Gameplay.PrimalBiome.Badlands, Primal.Gameplay.PrimalBiome.Badlands,
            Primal.Gameplay.PrimalBiome.Grove,
            Primal.Gameplay.PrimalBiome.Lagoon, Primal.Gameplay.PrimalBiome.Lagoon,
        };

        static void BuildPaths()
        {
            _paths.Clear(); _anchors.Clear(); _anchorKinds.Clear();
            _pathsReady = false;
            BuildWaterPoints();

            const float G = 8f;
            const float GH = 1200f;
            int N = Mathf.RoundToInt(2f * GH / G);
            var hgt = new float[N * N];
            var blocked = new bool[N * N];
            var used = new bool[N * N];
            var altar = AltarGuess();
            var spawn = new Vector3(Spawn.x, 0, Spawn.y);
            for (int iz = 0; iz < N; iz++)
            for (int ix = 0; ix < N; ix++)
            {
                float x = -GH + ix * G, z = -GH + iz * G;
                int i = iz * N + ix;
                float h = Height(x, z);
                hgt[i] = h;
                bool b = h < 0.45f || LandMask(x, z) < 0.01f;
                if (!b && RiverQuery(x, z, out var q) && q.d < q.hw + 0.8f) b = true;
                if (!b) { CaveWeight(x, z, out float e); if (e < 1.3f) b = true; }
                if (!b && (InLake(x, z, h, 0.2f) || GlacierThickness(x, z) > 0f)) b = true;
                blocked[i] = b;
            }
            System.Func<Vector3, int> nodeOf = p =>
            {
                int ix = Mathf.Clamp(Mathf.RoundToInt((p.x + GH) / G), 0, N - 1);
                int iz = Mathf.Clamp(Mathf.RoundToInt((p.z + GH) / G), 0, N - 1);
                return iz * N + ix;
            };

            _strands.Clear();
            var prng = new System.Random(Seed + 31);
            for (int a = 0; a < AnchorPts.Length; a++)
            {
                var kind = AnchorKinds[a];
                Vector3 anchor;
                if (!SnapAnchor(AnchorPts[a] * S, kind, out anchor)) { Debug.LogWarning("[Primal] Patika capasi bulunamadi: " + kind + " " + AnchorPts[a]); continue; }
                _anchors.Add(anchor); _anchorKinds.Add((byte)kind);
                // en yakin uc su noktasini sirayla dene
                var order = new List<int>();
                for (int w = 0; w < _waterPts.Count; w++) order.Add(w);
                order.Sort((u1, u2) => (_waterPts[u1] - anchor).sqrMagnitude.CompareTo((_waterPts[u2] - anchor).sqrMagnitude));
                bool ok = false;
                for (int k = 0; k < Mathf.Min(6, order.Count) && !ok; k++)
                {
                    int wi = order[k];
                    var route = AStar(nodeOf(anchor), nodeOf(_waterPts[wi]), N, G, GH, hgt, blocked, used, spawn, altar);
                    if (route == null) continue;
                    var pts = new List<Vector2> { new Vector2(anchor.x, anchor.z) };
                    foreach (var ni in route) pts.Add(new Vector2(-GH + (ni % N) * G, -GH + (ni / N) * G));
                    var wp = _waterPts[wi];
                    // su noktasina kiyiya dik gelsin: son 6 m dogrudan
                    var fac = _waterFacing[wi];
                    pts.Add(new Vector2(wp.x - fac.x * 6f, wp.z - fac.z * 6f));
                    pts.Add(new Vector2(wp.x, wp.z));
                    pts = Chaikin(Chaikin(Chaikin(pts)));
                    pts = Meander(pts, 3.1f + _paths.Count * 7.3f, 4.2f);
                    AddStrands(pts, _paths.Count, prng);
                    pts = Resample(pts, 4f);
                    foreach (var ni in route) used[ni] = true;
                    var pi = new PathInfo { pts = new List<Vector3>(), water = wi, biome = kind };
                    foreach (var p in pts) pi.pts.Add(new Vector3(p.x, 0f, p.y));
                    _paths.Add(pi);
                    ok = true;
                }
                if (!ok) Debug.LogWarning("[Primal] Patika kurulamadi: " + kind + " " + anchor);
            }

            // uzaklik alani
            _pfN = Mathf.RoundToInt(2f * PFHalf / PF) + 1;
            _pf = new float[_pfN * _pfN];
            for (int i = 0; i < _pf.Length; i++) _pf[i] = 99f;
            foreach (var st in _strands)
                for (int i = 0; i + 1 < st.p.Count; i++)
                {
                    if (st.a[i] < 0.05f && st.a[i + 1] < 0.05f) continue;
                    var a = st.p[i];
                    var b = st.p[i + 1];
                    // suya son birkac metrede iz sona erer (camurlu kiyi zaten acik)
                    int x0 = Mathf.FloorToInt((Mathf.Min(a.x, b.x) - 8f + PFHalf) / PF), x1 = Mathf.CeilToInt((Mathf.Max(a.x, b.x) + 8f + PFHalf) / PF);
                    int z0 = Mathf.FloorToInt((Mathf.Min(a.y, b.y) - 8f + PFHalf) / PF), z1 = Mathf.CeilToInt((Mathf.Max(a.y, b.y) + 8f + PFHalf) / PF);
                    var ab = b - a;
                    for (int iz = Mathf.Max(0, z0); iz <= Mathf.Min(_pfN - 1, z1); iz++)
                    for (int ix = Mathf.Max(0, x0); ix <= Mathf.Min(_pfN - 1, x1); ix++)
                    {
                        var q = new Vector2(-PFHalf + ix * PF, -PFHalf + iz * PF);
                        float t = Mathf.Clamp01(Vector2.Dot(q - a, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
                        float d = (q - (a + ab * t)).magnitude;
                        int k = iz * _pfN + ix;
                        if (d < _pf[k]) _pf[k] = d;
                    }
                }
            _pathsReady = true;
            foreach (var pi in _paths)
                for (int i = 0; i < pi.pts.Count; i++)
                {
                    var p = pi.pts[i];
                    p.y = Height(p.x, p.z);
                    pi.pts[i] = p;
                }
            for (int i = 0; i < _waterPts.Count; i++)
            {
                var w = _waterPts[i];
                w.y = Height(w.x, w.z);
                _waterPts[i] = w;
            }
        }

        static bool SnapAnchor(Vector2 p, Primal.Gameplay.PrimalBiome kind, out Vector3 anchor)
        {
            anchor = Vector3.zero;
            for (float r = 0f; r <= 60f * S; r += 4f * S)
            {
                int steps = r < 1f ? 1 : 16;
                for (int k = 0; k < steps; k++)
                {
                    float a = k * Mathf.PI * 2f / steps;
                    var q = p + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
                    if (ClassifyBiome(q.x, q.y) != kind) continue;
                    float h = Height(q.x, q.y);
                    if (h < 1f || Slope(q.x, q.y) > 0.2f) continue;
                    if (DesertW(q.x / S, q.y / S) > 0.2f && MesaNoise(q.x, q.y) > 0.61f) continue;   // plato tepesi olmasin
                    CaveWeight(q.x, q.y, out float e);
                    if (e < 1.6f) continue;
                    anchor = new Vector3(q.x, h, q.y);
                    return true;
                }
            }
            return false;
        }

        class MinHeap
        {
            readonly List<float> _k = new List<float>();
            readonly List<int> _v = new List<int>();
            public int Count => _k.Count;
            public void Push(float k, int v)
            {
                _k.Add(k); _v.Add(v);
                int i = _k.Count - 1;
                while (i > 0)
                {
                    int p = (i - 1) / 2;
                    if (_k[p] <= _k[i]) break;
                    Swap(i, p); i = p;
                }
            }
            public int Pop()
            {
                int top = _v[0];
                int last = _k.Count - 1;
                _k[0] = _k[last]; _v[0] = _v[last];
                _k.RemoveAt(last); _v.RemoveAt(last);
                int i = 0;
                while (true)
                {
                    int l = i * 2 + 1, r = l + 1, m = i;
                    if (l < _k.Count && _k[l] < _k[m]) m = l;
                    if (r < _k.Count && _k[r] < _k[m]) m = r;
                    if (m == i) break;
                    Swap(i, m); i = m;
                }
                return top;
            }
            void Swap(int a, int b)
            {
                float tk = _k[a]; _k[a] = _k[b]; _k[b] = tk;
                int tv = _v[a]; _v[a] = _v[b]; _v[b] = tv;
            }
        }

        static List<int> AStar(int start, int goal, int N, float G, float GH, float[] hgt, bool[] blocked, bool[] used, Vector3 spawn, Vector3 altar)
        {
            var g = new float[N * N];
            var from = new int[N * N];
            var closed = new bool[N * N];
            for (int i = 0; i < g.Length; i++) { g[i] = float.MaxValue; from[i] = -1; }
            int gx = goal % N, gz = goal / N;
            var open = new MinHeap();
            g[start] = 0f;
            open.Push(0f, start);
            int[] dx = { 1, -1, 0, 0, 1, 1, -1, -1 };
            int[] dz = { 0, 0, 1, -1, 1, -1, 1, -1 };
            int iter = 0;
            while (open.Count > 0 && iter++ < 400000)
            {
                int cur = open.Pop();
                if (closed[cur]) continue;
                if (cur == goal)
                {
                    var path = new List<int>();
                    for (int c = goal; c != -1; c = from[c]) path.Add(c);
                    path.Reverse();
                    return path;
                }
                closed[cur] = true;
                int cx = cur % N, cz = cur / N;
                for (int k = 0; k < 8; k++)
                {
                    int nx = cx + dx[k], nz = cz + dz[k];
                    if (nx < 0 || nz < 0 || nx >= N || nz >= N) continue;
                    int ni = nz * N + nx;
                    if (closed[ni]) continue;
                    if (blocked[ni] && ni != goal) continue;
                    float len = k < 4 ? G : G * 1.4142f;
                    float grade = Mathf.Abs(hgt[ni] - hgt[cur]) / len;
                    if (grade > 0.42f && ni != goal) continue;
                    float wx = -GH + nx * G, wz = -GH + nz * G;
                    // av hayvani izi: yamaci capraz/kontur boyunca gecer, calilik / kayalik lekelerin etrafindan dolanir
                    float pen = (1f + 16f * grade + 80f * grade * grade) * (0.7f + 0.6f * Mathf.PerlinNoise(wx * 0.022f + 9f, wz * 0.022f + 4f));
                    float ds = new Vector2(wx - spawn.x, wz - spawn.z).magnitude;
                    float da = new Vector2(wx - altar.x, wz - altar.z).magnitude;
                    if (ds < 60f || da < 60f) pen *= 3f;
                    if (used[ni]) pen *= 0.55f;
                    float ng = g[cur] + len * pen;
                    if (ng < g[ni])
                    {
                        g[ni] = ng; from[ni] = cur;
                        float hh = new Vector2((nx - gx) * G, (nz - gz) * G).magnitude * 0.6f;
                        open.Push(ng + hh, ni);
                    }
                }
            }
            return null;
        }

        static List<Vector2> Chaikin(List<Vector2> p)
        {
            if (p.Count < 3) return p;
            var o = new List<Vector2> { p[0] };
            for (int i = 0; i < p.Count - 1; i++)
            {
                o.Add(Vector2.Lerp(p[i], p[i + 1], 0.25f));
                o.Add(Vector2.Lerp(p[i], p[i + 1], 0.75f));
            }
            o.Add(p[p.Count - 1]);
            return o;
        }

        static List<Vector2> Resample(List<Vector2> p, float step)
        {
            var o = new List<Vector2> { p[0] };
            float acc = 0f;
            for (int i = 1; i < p.Count; i++)
            {
                var a = p[i - 1]; var b = p[i];
                float seg = (b - a).magnitude;
                while (acc + seg >= step)
                {
                    float t = (step - acc) / seg;
                    a = Vector2.Lerp(a, b, t);
                    o.Add(a);
                    seg = (b - a).magnitude;
                    acc = 0f;
                }
                acc += seg;
            }
            if ((o[o.Count - 1] - p[p.Count - 1]).magnitude > 0.5f) o.Add(p[p.Count - 1]);
            return o;
        }

        // ------------------------------------------------------------------
        // Av hayvani izleri: dar (0.4-1 m), kivrimli, yer yer catallanan / birlesen, otla kapanip yeniden beliren izler.
        // Gorunum: arazinin uzerinde carpimsal ince serit (zemin rengini toprak rengine ceker, isik/golge araziden gelir).

        class Strand
        {
            public readonly List<Vector2> p = new List<Vector2>();
            public readonly List<float> w = new List<float>();   // yari genislik (m)
            public readonly List<float> a = new List<float>();   // gorunurluk 0..1
        }
        static readonly List<Strand> _strands = new List<Strand>();

        static float PolyLen(List<Vector2> p)
        {
            float L = 0f;
            for (int i = 1; i < p.Count; i++) L += (p[i] - p[i - 1]).magnitude;
            return L;
        }

        /// <summary>Patikaya yanal, iki olcekli kivrim (uclar sabit: capa ve su noktasi).</summary>
        static List<Vector2> Meander(List<Vector2> pts, float seed, float amp)
        {
            var d = Resample(pts, 2f);
            float L = PolyLen(d);
            var o = new List<Vector2>(d.Count);
            float s = 0f;
            for (int i = 0; i < d.Count; i++)
            {
                if (i > 0) s += (d[i] - d[i - 1]).magnitude;
                var tan = (d[Mathf.Min(d.Count - 1, i + 1)] - d[Mathf.Max(0, i - 1)]).normalized;
                var nrm = new Vector2(-tan.y, tan.x);
                float fade = Smooth(0f, 18f, s) * Smooth(0f, 14f, L - s);
                float off = (Fbm(s * 0.034f + seed, seed * 0.7f, 2) * 1f + Fbm(s * 0.12f + seed * 2f, 3.3f, 2) * 0.32f) * amp * fade;
                o.Add(d[i] + nrm * off);
            }
            return o;
        }

        /// <summary>Ana iz + catallar (ayrilip yeniden birlesen) + kisa olu uclar (hayvan sapmis, iz kaybolur).</summary>
        static void AddStrands(List<Vector2> main, int pathIdx, System.Random rng)
        {
            var d = Resample(main, 0.8f);
            int n = d.Count;
            if (n < 4) return;
            var ss = new float[n];
            for (int i = 1; i < n; i++) ss[i] = ss[i - 1] + (d[i] - d[i - 1]).magnitude;
            float L = ss[n - 1];
            var nrm = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                var tan = (d[Mathf.Min(n - 1, i + 2)] - d[Mathf.Max(0, i - 2)]).normalized;
                nrm[i] = new Vector2(-tan.y, tan.x);
            }
            float seed = pathIdx * 13.7f + 2.1f;
            var st = new Strand();
            for (int i = 0; i < n; i++)
            {
                float s = ss[i];
                float w = Mathf.Lerp(0.2f, 0.42f, Mathf.PerlinNoise(s * 0.045f + seed, 7.1f));
                float nearWater = Smooth(26f, 4f, L - s);
                w = Mathf.Lerp(w, 0.5f, nearWater);
                // yer yer otla kapanir / solar, sonra yeniden belirir
                float vis = Mathf.PerlinNoise(s * 0.017f + seed * 3f, 2.9f);
                float a = Mathf.Lerp(0.12f, 1f, Smooth(0.3f, 0.62f, vis));
                a *= Smooth(0f, 24f, s);
                a = Mathf.Max(a, nearWater * 0.95f);
                st.p.Add(d[i]); st.w.Add(w); st.a.Add(a);
            }
            _strands.Add(st);

            float pos = Range(rng, 25f, 70f);
            while (pos < L - 45f)
            {
                int i0 = 0;
                while (i0 < n - 1 && ss[i0] < pos) i0++;
                double roll = rng.NextDouble();
                if (roll < 0.42)
                {
                    // catal: ayrilir, 2-5 m yana acilir, tekrar birlesir
                    float len = Range(rng, 22f, 70f);
                    float amp = Range(rng, 1.6f, 4.8f) * (rng.NextDouble() < 0.5 ? -1f : 1f);
                    var br = new Strand();
                    for (int j = i0; j < n && ss[j] < pos + len; j++)
                    {
                        float t = (ss[j] - pos) / len;
                        float off = Mathf.Pow(Mathf.Sin(Mathf.PI * t), 0.75f) * amp + Fbm(ss[j] * 0.1f + seed, 9.1f, 2) * 0.5f;
                        br.p.Add(d[j] + nrm[j] * off);
                        br.w.Add(Mathf.Lerp(0.17f, 0.32f, Mathf.PerlinNoise(ss[j] * 0.06f + seed, 3.3f)));
                        br.a.Add(0.8f * Smooth(0f, 0.06f, t) * Smooth(1f, 0.94f, t) + 0.1f);
                    }
                    if (br.p.Count > 4) _strands.Add(br);
                    pos += len + Range(rng, 40f, 120f);
                }
                else if (roll < 0.72)
                {
                    // olu uc: yana sapar, solarak kaybolur
                    float len = Range(rng, 8f, 24f);
                    var tan = new Vector2(nrm[i0].y, -nrm[i0].x);
                    float ang = Range(rng, 22f, 55f) * (rng.NextDouble() < 0.5 ? -1f : 1f) * Mathf.Deg2Rad;
                    var dir = new Vector2(tan.x * Mathf.Cos(ang) - tan.y * Mathf.Sin(ang), tan.x * Mathf.Sin(ang) + tan.y * Mathf.Cos(ang));
                    var sp = new Strand();
                    var side = new Vector2(-dir.y, dir.x);
                    for (float k = 0f; k <= len; k += 0.8f)
                    {
                        float t = k / len;
                        sp.p.Add(d[i0] + dir * k + side * Fbm(k * 0.12f + seed, 4.4f, 2) * 1.2f * t);
                        sp.w.Add(Mathf.Lerp(0.26f, 0.12f, t));
                        sp.a.Add(0.75f * Smooth(1f, 0.2f, t));
                    }
                    if (sp.p.Count > 4) _strands.Add(sp);
                    pos += Range(rng, 35f, 90f);
                }
                else pos += Range(rng, 40f, 110f);
            }
        }

        /// <summary>Arazi mesh yuzeyinin tam yuksekligi (ayni izgara ve kosegen secimiyle): ince seritler gomulmesin.</summary>
        static float SurfaceY(float x, float z)
        {
            if (_gridH != null) return RenderedHeight(x, z);   // round 15: ince (basamakli) parcalar dahil render zemini
            float fx = (x + Half) / Cell, fz = (z + Half) / Cell;
            int ix = Mathf.FloorToInt(fx), iz = Mathf.FloorToInt(fz);
            fx -= ix; fz -= iz;
            float x0 = -Half + ix * Cell, z0 = -Half + iz * Cell;
            float ha = Height(x0, z0), hb = Height(x0 + Cell, z0), hc = Height(x0, z0 + Cell), hd = Height(x0 + Cell, z0 + Cell);
            if (Mathf.Abs(ha - hd) < Mathf.Abs(hb - hc))
            {
                if (fz >= fx) return ha + (hd - hc) * fx + (hc - ha) * fz;
                return ha + (hb - ha) * fx + (hd - hb) * fz;
            }
            if (fx + fz <= 1f) return ha + (hb - ha) * fx + (hc - ha) * fz;
            return hd + (hc - hd) * (1f - fx) + (hb - hd) * (1f - fz);
        }

        /// <summary>Iz rengi (dogrusal): zeminin uzerine carpilacak hedef ton.</summary>
        static Color TrailTarget(float x, float z, float h, Vector3 n)
        {
            var b = GetBiome(x, z, h);
            var c = Color.Lerp(CPath, CPathBad, Mathf.Max(b.bad, b.dry * 0.5f));
            c = Color.Lerp(c, CPathTundra, b.tundra);
            float sw = SnowWeight(x, z, h, n, b);
            c = Color.Lerp(c, L("B7B3AA"), sw);   // ciğnenmis kar: gri-kahve
            return c;
        }

        static void BuildTrails(Transform root, Material mat)
        {
            var parent = new GameObject("Hayvan Izleri").transform;
            parent.SetParent(root);
            const float tile = 160f;
            var verts = new Dictionary<long, List<Vector3>>();
            var cols = new Dictionary<long, List<Color>>();
            var uvs = new Dictionary<long, List<Vector2>>();
            var tris = new Dictionary<long, List<int>>();
            var occ = new Dictionary<long, int>();   // 1 m hucre -> serit: ortak kisimlar tek serit olsun
            int segs = 0;
            for (int si = 0; si < _strands.Count; si++)
            {
                var st = _strands[si];
                int n = st.p.Count;
                var dup = new float[n];
                for (int i = 0; i < n; i++)
                {
                    int cx = Mathf.FloorToInt(st.p[i].x), cz = Mathf.FloorToInt(st.p[i].y);
                    for (int dz = -1; dz <= 1 && dup[i] == 0f; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                        if (occ.TryGetValue(((long)(cx + dx) << 32) ^ (uint)(cz + dz), out int o) && o != si) { dup[i] = 1f; break; }
                }
                var alpha = new float[n];
                for (int i = 0; i < n; i++)
                {
                    float m = 0f; int c = 0;
                    for (int j = Mathf.Max(0, i - 3); j <= Mathf.Min(n - 1, i + 3); j++) { m += dup[j]; c++; }
                    alpha[i] = st.a[i] * (1f - m / c);
                }
                for (int i = 0; i < n; i++)
                    occ[((long)Mathf.FloorToInt(st.p[i].x) << 32) ^ (uint)Mathf.FloorToInt(st.p[i].y)] = si;

                for (int i = 0; i + 1 < n; i++)
                {
                    if (alpha[i] < 0.02f && alpha[i + 1] < 0.02f) continue;
                    var mid = (st.p[i] + st.p[i + 1]) * 0.5f;
                    if (_useRegion && !_region.Contains(mid)) continue;
                    long key = ((long)Mathf.FloorToInt(mid.x / tile) << 32) ^ (uint)Mathf.FloorToInt(mid.y / tile);
                    if (!verts.ContainsKey(key))
                    {
                        verts[key] = new List<Vector3>(); cols[key] = new List<Color>(); uvs[key] = new List<Vector2>(); tris[key] = new List<int>();
                    }
                    var V = verts[key]; var C = cols[key]; var U = uvs[key]; var T = tris[key];
                    int b0 = V.Count;
                    for (int k = 0; k < 2; k++)
                    {
                        int j = i + k;
                        var tan = (st.p[Mathf.Min(n - 1, j + 1)] - st.p[Mathf.Max(0, j - 1)]).normalized;
                        var nr = new Vector2(-tan.y, tan.x);
                        float w = st.w[j] + 0.18f;   // kenar gurultusu icin pay (shader keser)
                        float hc = Height(st.p[j].x, st.p[j].y);
                        if (hc < 0.5f || InLake(st.p[j].x, st.p[j].y, hc, 0.05f) || RiverWaterAt(st.p[j].x, st.p[j].y, out float rl) && hc < rl + 0.05f)
                        {
                            alpha[j] = 0f;
                        }
                        var nn = Normal(st.p[j].x, st.p[j].y);
                        var g = GroundColor(st.p[j].x, st.p[j].y, hc, nn);
                        var tg = TrailTarget(st.p[j].x, st.p[j].y, hc, nn);
                        var f = new Color(Mathf.Clamp(tg.r / Mathf.Max(0.015f, g.r), 0.3f, 2.4f),
                                          Mathf.Clamp(tg.g / Mathf.Max(0.015f, g.g), 0.3f, 2.4f),
                                          Mathf.Clamp(tg.b / Mathf.Max(0.015f, g.b), 0.3f, 2.4f), alpha[j]);
                        for (int sd = -1; sd <= 1; sd += 2)
                        {
                            var q = st.p[j] + nr * (w * sd);
                            V.Add(new Vector3(q.x, SurfaceY(q.x, q.y) + 0.035f, q.y));
                            C.Add(f);
                            U.Add(new Vector2(sd, w));
                        }
                    }
                    T.Add(b0); T.Add(b0 + 2); T.Add(b0 + 1);
                    T.Add(b0 + 1); T.Add(b0 + 2); T.Add(b0 + 3);
                    segs++;
                }
            }
            int idx = 0;
            foreach (var kv in verts)
            {
                var V = kv.Value;
                var org = V[0];
                org.y = 0f;
                var local = new List<Vector3>(V.Count);
                foreach (var v in V) local.Add(v - org);
                var mesh = new Mesh { name = "Trail_" + idx };
                if (V.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
                mesh.SetVertices(local);
                mesh.SetColors(cols[kv.Key]);
                mesh.SetUVs(0, uvs[kv.Key]);
                mesh.SetTriangles(tris[kv.Key], 0);
                var nrms = new Vector3[local.Count];
                for (int i = 0; i < nrms.Length; i++) nrms[i] = Vector3.up;
                mesh.normals = nrms;
                mesh.RecalculateBounds();
                SaveMesh(mesh, "Trail_" + idx);
                var go = new GameObject("Iz " + idx);
                go.transform.SetParent(parent, false);
                go.transform.position = org;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                go.isStatic = true;
                idx++;
            }
            Debug.Log("[Primal] Hayvan izleri: " + _strands.Count + " serit, " + segs + " parca, " + idx + " mesh");
        }

        // ==================================================================
        // Dunya verisi hazirligi (nehir alani -> magara -> patikalar)

        static void PrepareWorld()
        {
            _riverReady = false;
            _pathsReady = false;
            _caveReady = false;
            _terrW = null; _fineH.Clear(); _gridH = null;
            // nehir, goller, magara ve patikalar round 14 arazisiyle kurulur (yerlesim ve oyun yollari degismesin)
            _legacy = true;
            try
            {
                SetupLakes();
                BuildRiver();
                SetupCave();
                BuildPaths();
            }
            finally { _legacy = false; }
        }

        // --- onizleme (PrimalWorldPreview) erisimi
        public static void PrepareForPreview() { if (!_pathsReady || !_riverReady || !_lakesReady) PrepareWorld(); }
        public static void ResetPreview() { _riverReady = false; _pathsReady = false; _caveReady = false; _lakesReady = false; }
        public static Vector3 PreviewNormal(float x, float z) => Normal(x, z);
        public static bool PreviewRiverWater(float x, float z, out float level) => RiverWaterAt(x, z, out level);
        public static List<Vector3[]> PreviewPaths()
        {
            var l = new List<Vector3[]>();
            foreach (var p in _paths) l.Add(p.pts.ToArray());
            return l;
        }
        public static List<Vector3> PreviewWaterPoints() => _waterPts;
        public static List<Vector3> PreviewAnchors() => _anchors;
        public static List<Vector3> PreviewFords() => _fords;
        public static string PreviewBiome(float x, float z) => ClassifyBiome(x, z).ToString();

        /// <summary>
        /// Gecici yakin cekim parcasi (HideAndDontSave, verilen katmanda): arazi + deniz + nehir + cimen (+ bitki/kaya).
        /// Sahneye kaydedilmez; isin bitince DestroyImmediate ile silin. Malzemeler bellekte kurulur.
        /// </summary>
        public static GameObject PreviewPatch(Vector2 c, float size, float cell, int layer, bool vegetation)
        {
            PrepareForPreview();
            var root = new GameObject("_worldPatch");
            var mGround = new Material(Shader.Find("Primal/LowPolyLit")); BaseMatSetup(mGround); SetupGroundMat(mGround);
            var mGrass = new Material(Shader.Find("Primal/LowPolyLit")); BaseMatSetup(mGrass); SetupGrassMat(mGrass);
            var mWater = new Material(Shader.Find("Primal/Water")); SetupOceanMat(mWater);
            var mRiver = new Material(Shader.Find("Primal/Water")); SetupRiverMat(mRiver);
            _previewBuild = true;
            _useRegion = true;
            _region = new Rect(c.x - size * 0.5f, c.y - size * 0.5f, size, size);
            try
            {
                int cells = Mathf.CeilToInt(size / cell);
                const int maxC = 200;
                for (int oz = 0; oz < cells; oz += maxC)
                for (int ox = 0; ox < cells; ox += maxC)
                {
                    int cc = Mathf.Min(maxC, cells);
                    float x0 = _region.xMin + ox * cell, z0 = _region.yMin + oz * cell;
                    var go = new GameObject("t");
                    go.transform.SetParent(root.transform, false);
                    go.transform.position = new Vector3(x0, 0f, z0);
                    go.AddComponent<MeshFilter>().sharedMesh = TerrainMesh(x0, z0, cc, cell, "patch");
                    go.AddComponent<MeshRenderer>().sharedMaterial = mGround;
                    int q = 0;
                    var rm = RiverMesh(x0, z0, cc, cell, "patchRiver", ref q);
                    if (rm != null)
                    {
                        var rg = new GameObject("r");
                        rg.transform.SetParent(root.transform, false);
                        rg.transform.position = new Vector3(x0, 0f, z0);
                        rg.AddComponent<MeshFilter>().sharedMesh = rm;
                        var rr = rg.AddComponent<MeshRenderer>(); rr.sharedMaterial = mRiver; rr.shadowCastingMode = ShadowCastingMode.Off;
                    }
                }
                // deniz: parcanin etrafinda sik izgara (dalga), disinda seyrek halka
                {
                    var b = new List<Vector3>(); var t = new List<int>();
                    float ext = size * 0.5f + 1500f; int n = 260;
                    for (int iz = 0; iz <= n; iz++)
                    for (int ix = 0; ix <= n; ix++)
                    {
                        // merkeze dogru sik: |u|^2 dagilim
                        float u = ix / (float)n * 2f - 1f, v = iz / (float)n * 2f - 1f;
                        b.Add(new Vector3(c.x + Mathf.Sign(u) * u * u * ext, 0f, c.y + Mathf.Sign(v) * v * v * ext));
                    }
                    for (int iz = 0; iz < n; iz++)
                    for (int ix = 0; ix < n; ix++)
                    {
                        int a = iz * (n + 1) + ix;
                        t.Add(a); t.Add(a + n + 1); t.Add(a + n + 2);
                        t.Add(a); t.Add(a + n + 2); t.Add(a + 1);
                    }
                    var om = new Mesh { indexFormat = IndexFormat.UInt32 };
                    om.SetVertices(b); om.SetTriangles(t, 0); om.RecalculateNormals(); om.RecalculateBounds();
                    var og = new GameObject("o");
                    og.transform.SetParent(root.transform, false);
                    og.AddComponent<MeshFilter>().sharedMesh = om;
                    var orr = og.AddComponent<MeshRenderer>(); orr.sharedMaterial = mWater; orr.shadowCastingMode = ShadowCastingMode.Off;
                }
                BuildGrass(root.transform, mGrass, new System.Random(Seed + 5));
                BuildLakes(root.transform);
                BuildTrails(root.transform, TrailMat());
                var pocc = new SpatialHash(6f);
                if (vegetation) BuildIce(root.transform, pocc, new System.Random(Seed + 13));
                if (vegetation) BuildVegetation(root.transform, pocc, new System.Random(Seed));
            }
            finally { _previewBuild = false; _useRegion = false; }
            foreach (var tr in root.GetComponentsInChildren<Transform>(true))
            {
                tr.gameObject.layer = layer;
                tr.gameObject.hideFlags = HideFlags.HideAndDontSave;
                tr.gameObject.isStatic = false;
            }
            return root;
        }

        static GameObject _previewMapGo;
        /// <summary>Sahne kurmadan doldurulmus gecici dunya haritasi (gizli, kaydedilmez).</summary>
        public static Primal.Gameplay.PrimalWorldMap PreviewMap()
        {
            PrepareForPreview();
            if (_previewMapGo == null)
                _previewMapGo = new GameObject("_primalPreviewMap") { hideFlags = HideFlags.HideAndDontSave };
            FillWorldMap(_previewMapGo);
            return _previewMapGo.GetComponent<Primal.Gameplay.PrimalWorldMap>();
        }

        // ==================================================================
        // Bolgeler ve renkler

        struct Biome
        {
            public float jungle, conifer, bad, dry, grove, lagoon, tundra, oasis;
        }

        /// <summary>Vaha cevresi (0..1): colun ortasinda yesil halka.</summary>
        static float OasisW(float x, float z)
        {
            if (!_lakesReady) return 0f;
            float w = 0f;
            foreach (var l in _lakes)
            {
                if (l.kind != 2 && l.kind != 3) continue;
                float dx = x - l.c.x, dz = z - l.c.y;
                if (dx * dx + dz * dz > (l.r * 3f) * (l.r * 3f)) continue;
                float far = l.kind == 2 ? 2.5f : 1.9f;
                w = Mathf.Max(w, Smooth(far, 1.15f, LakeQ(l, x, z) + Fbm(x * 0.06f, z * 0.06f, 2) * 0.35f) * (l.kind == 2 ? 1f : 0.7f));
            }
            return w;
        }

        static Biome GetBiome(float x, float z, float h)
        {
            var b = new Biome();
            float wx = x, wz = z;
            x /= S; z /= S;   // bolge sekilleri tasarim olceginde
            float n = NoiseN(x, z);
            b.bad = DesertW(x, z);           // col (eski altin "badlands" yerine gercek col)
            b.dry = DryW(x, z);              // colun cevresinde kuru altin bozkir
            float alt = 1f - b.bad;          // colde yukseklik kurali yok: platolar col kalir
            b.tundra = Mathf.Max(TundraBand(x, z), Smooth(54f, 68f, h) * alt);
            b.conifer = Mathf.Max(Smooth(70f, 102f, z + n), Smooth(30f, 42f, h) * alt);
            b.lagoon = Smooth(85f, 52f, new Vector2(x - Lagoon.x / S, z - Lagoon.y / S).magnitude + n * 0.3f);
            b.jungle = Mathf.Max(Smooth(92f, 150f, -z - 0.35f * x + n), b.lagoon * 0.8f);
            b.grove = Smooth(75f, 40f, new Vector2(x - Grove.x / S, z - Grove.y / S).magnitude + n * 0.4f);
            b.oasis = b.bad > 0.05f ? OasisW(wx, wz) : 0f;
            // bolgeler birbirini bastirir
            b.jungle *= (1f - b.bad) * (1f - b.dry * 0.6f);
            b.conifer *= 1f - b.bad * 0.85f;
            b.grove *= 1f - b.bad;
            b.bad *= 1f - b.tundra;
            b.dry *= 1f - b.tundra;
            b.jungle *= 1f - b.tundra;
            b.grove *= 1f - b.tundra;
            b.conifer *= 1f - b.tundra * 0.8f;
            // vaha: colun icinde yesil, nemli halka
            b.bad *= 1f - b.oasis * 0.9f;
            b.dry *= 1f - b.oasis;
            b.jungle = Mathf.Max(b.jungle, b.oasis * 0.75f);
            return b;
        }

        static float BeachWeight(float x, float z, float h, Biome b)
            => Smooth(0.05f, 0.022f, LandMask(x, z)) * (1f - b.lagoon) * Smooth(2.8f, 1.8f, h);

        /// <summary>Dunya noktasinin oyun biyomu (PrimalWorldMap izgarasi ve capalar icin).</summary>
        static Primal.Gameplay.PrimalBiome ClassifyBiome(float x, float z)
        {
            float h = Height(x, z);
            if (RiverQuery(x, z, out var q) && q.d < q.hw + 2f && (q.wet > 0.5f || h < 0.3f)) return Primal.Gameplay.PrimalBiome.River;
            if (h < 0.1f) return Primal.Gameplay.PrimalBiome.Water;
            if (InLake(x, z, h)) return Primal.Gameplay.PrimalBiome.Water;
            var b = GetBiome(x, z, h);
            if (BeachWeight(x, z, h, b) > 0.5f) return Primal.Gameplay.PrimalBiome.Beach;
            if (b.tundra > 0.5f) return Primal.Gameplay.PrimalBiome.Tundra;
            if (b.lagoon > 0.55f) return Primal.Gameplay.PrimalBiome.Lagoon;
            float best = 0.45f;
            var kind = Primal.Gameplay.PrimalBiome.Meadow;
            if (b.bad > best) { best = b.bad; kind = Primal.Gameplay.PrimalBiome.Badlands; }
            if (b.grove > best) { best = b.grove; kind = Primal.Gameplay.PrimalBiome.Grove; }
            if (b.jungle > best) { best = b.jungle; kind = Primal.Gameplay.PrimalBiome.Jungle; }
            if (b.conifer > best) { best = b.conifer; kind = Primal.Gameplay.PrimalBiome.Conifer; }
            return kind;
        }

        static Color L(string hex) => PrimalPalette.Hex(hex).linear;

        static readonly Color CMeadow = L("6DAE3F");
        static readonly Color CMeadowLight = L("8FC04E");
        static readonly Color CJungle = L("3F9238");
        static readonly Color CConifer = L("5C8E43");
        static readonly Color CBad = L("C9A04A");       // kuru altin bozkir cimeni
        static readonly Color CDesertSand = L("DDB67C");
        static readonly Color CDesertSandLight = L("E9CB93");
        static readonly Color CHardpan = L("C09062");   // sert, kirmizimsi col zemini
        static readonly Color CDesertRock = L("B3734C");  // kumtasi
        static readonly Color CDesertRockDark = L("8C5940");
        static readonly Color CLakeBed = L("5E6B4A");
        static readonly Color COasisBed = L("C9C29A");
        static readonly Color CBadDirt = L("C27C4A");
        static readonly Color CDirt = L("98724E");
        static readonly Color CRock = L("9A928A");
        static readonly Color CRockDark = L("7C766F");
        static readonly Color CSand = L("E2C893");      // sicak, opak kum
        static readonly Color CSandLight = L("EBD6A6");
        static readonly Color CWetSand = L("B59A6C");   // su cizgisi: koyu islak kum
        static readonly Color CShingle = L("A8A49B");   // tundra kiyisi: gri cakil
        static readonly Color CSeabed = L("A89C74");
        static readonly Color CDeep = L("4E6E78");
        static readonly Color CMud = L("6E6A45");
        static readonly Color CCaveFloor = L("6B5E50");
        // tundra
        static readonly Color CTundra = L("A7AE7F");     // soluk adacayi / saman
        static readonly Color CTundraDry = L("BDB38A");
        static readonly Color CTundraDirt = L("8A7B66");
        static readonly Color CTundraRock = L("8B9097");
        static readonly Color CSnow = L("EDF2F7");
        static readonly Color CFrostGround = L("B4BDA9");   // kiragili soluk cimen
        // nehir
        static readonly Color CRiverBed = L("7A6E55");
        static readonly Color CGravel = L("A59A86");
        static readonly Color CRiverMud = L("6F5E46");
        static readonly Color CPath = L("9C7E5A");
        static readonly Color CPathBad = L("B9835A");
        static readonly Color CPathTundra = L("8E826E");

        static Color GrassColor(float x, float z, Biome b)
        {
            float v = Mathf.PerlinNoise(x * 0.04f + 300f, z * 0.04f + 100f);
            var c = Color.Lerp(CMeadow, CMeadowLight, v * 0.6f);
            c = Color.Lerp(c, CJungle, b.jungle);
            c = Color.Lerp(c, CConifer, b.conifer);
            c = Color.Lerp(c, Color.Lerp(CBad, L("B79A5A"), v), Mathf.Max(b.dry * 0.85f, b.bad));
            c = Color.Lerp(c, Color.Lerp(CTundra, CTundraDry, v), b.tundra);
            return c;
        }

        /// <summary>
        /// Tundrada kar ortusu agirligi (0..1): kuzeye ve yukari dogru artar; cukurlarda ve kuzeye bakan (golgeli)
        /// yamaclarda birikir, ruzgarli sirtlarda ve dik yamacta azalir. Kenarlari shader gurultuyle kirar.
        /// </summary>
        public static bool SnowTerraceFix = true;
        public static bool SnowLapFix = true;   // round 15c r2
        public static bool SeaRockFix = true;
        public static bool SeaStackFix = true;
        public static float SeaSnowH0 = 10f, SeaSnowH1 = 4f;

        static float SnowWeight(float x, float z, float h, Vector3 n, Biome b)
        {
            if (b.tundra <= 0.001f) return 0f;
            const float r = 7f;
            float lap = (Height(x + r, z) + Height(x - r, z) + Height(x, z + r) + Height(x, z - r)) * 0.25f - h;
            if (SnowLapFix && !_legacy)
            {
                // round 15c r2: 7 m egrilik tek basina karar verince dag eteginde duz bir kirisim cizgisi boyunca kar aniden
                // bitiyor, karin ortasinda duz kenarli kuru cimen yamasi kaliyordu (~400,393). 14 m egrilikle karisir, etkisi gurultuyle degisir.
                const float r2 = 14f;
                float lap2 = (Height(x + r2, z) + Height(x - r2, z) + Height(x, z + r2) + Height(x, z - r2)) * 0.25f - h;
                float ln = Mathf.PerlinNoise(x * 0.031f + 61f, z * 0.031f + 17f);
                lap = Mathf.Lerp(lap, lap2 * 0.6f, 0.55f) * Mathf.Lerp(0.35f, 1.15f, ln);
            }
            return SnowWeightL(x, z, h, n, b, lap);
        }

        static float SnowWeightL(float x, float z, float h, Vector3 n, Biome b, float lap)
        {
            if (b.tundra <= 0.001f) return 0f;
            float slope = 1f - n.y;
            float sn = Mathf.PerlinNoise(x * 0.011f + 210f, z * 0.011f + 130f) * 0.6f
                     + Mathf.PerlinNoise(x * 0.047f + 20f, z * 0.047f + 70f) * 0.3f
                     + Mathf.PerlinNoise(x * 0.13f + 5f, z * 0.13f + 9f) * 0.1f;
            float alt = Smooth(24f, 62f, h);
            float deep = TundraDeep(x, z);
            // cukur (+) / sirt (-): 7 m komsulukla yaklasik egrilik (lap)
            float cover = sn + alt * 0.45f + deep * 0.36f + (b.tundra - 1f) * 0.4f
                          + Mathf.Clamp(lap, -1.2f, 1.2f) * 0.2f + n.z * 0.55f;
            float w = b.tundra * Smooth(0.46f, 0.66f, cover);
            w = Mathf.Max(w, Smooth(52f, 70f, h));
            w *= 1f - Smooth(0.35f, 0.6f, slope) * 0.75f;
            return w;
        }

        /// <summary>Zemin katmanlari: taban renk (vertex rengi) + ust katman (renk + agirlik, shader keskin gurultulu kenarla karistirir).</summary>
        static void GroundLayers(float x, float z, float h, Vector3 n, out Color baseC, out Color over, out float grain)
        {
            var b = GetBiome(x, z, h);
            var c = GrassColor(x, z, b);
            float v = Mathf.PerlinNoise(x * 0.09f + 40f, z * 0.09f + 40f);
            c *= Mathf.Lerp(0.9f, 1.06f, v);
            // tundra derinliginde kiragili, soluk zemin
            if (b.tundra > 0.01f) c = Color.Lerp(c, CFrostGround, b.tundra * TundraDeep(x, z) * 0.45f);
            // col: sert kirmizimsi zemin (ustune gevsek kum katmani asagida)
            if (b.bad > 0.01f)
            {
                float hv = Mathf.PerlinNoise(x * 0.05f + 70f, z * 0.05f + 30f);
                c = Color.Lerp(c, Color.Lerp(CHardpan, CDesertSand, hv * 0.6f), Smooth(0.15f, 0.7f, b.bad));
            }
            Color dirtC = Color.Lerp(Color.Lerp(CDirt, CTundraDirt, b.tundra), CHardpan, Mathf.Max(b.bad, b.dry * 0.5f));
            // kuru / toprak lekeleri
            float dry = Mathf.PerlinNoise(x * 0.025f + 90f, z * 0.025f + 20f);
            if (dry > 0.66f) c = Color.Lerp(c, dirtC, Smooth(0.66f, 0.8f, dry) * 0.55f);
            // egim: toprak -> kaya
            float slope = 1f - n.y;
            // round 15: basamakli kayada dar raflar cimen / toprak rengi alip uzaktan renkli kontur cizgileri gibi gorunuyordu:
            // renk egimi basamak oncesi (dogal) egimden; raflar kaya kalir, isigi geometri verir (genis raf / hafif yamac yesil kalir)
            if (CliffV3 && !_legacy)
            {
                float tw0 = TerraceW(x, z);
                if (tw0 > 0.001f)
                {
                    float s0 = TerraceS(x, z);
                    float sp = 1f - 1f / Mathf.Sqrt(1f + s0 * s0);
                    slope = Mathf.Lerp(slope, Mathf.Max(slope, sp), tw0 * 0.85f) + 0.1f * tw0;   // orta egimli raflarda turuncu toprak seritleri olmasin
                }
            }
            c = Color.Lerp(c, dirtC, Smooth(0.28f, 0.42f, slope));
            // round 15: yukseklige bagli sinus bantlari kontur cizgisi gibi duruyordu; kaya tonu artik basamak tabakasindan
            // (her tabaka + blok kendi tonu, geometrik basamakla ayni yerde degisir) ya da basamak yoksa duz gurultuden
            float ttone = -1f;
            if (CliffV3 && !_legacy) TerraceDelta(x, z, HeightPre(x, z), out ttone);
            float tnoise = Fbm(x * 0.035f + 5f, z * 0.035f + 2f, 2) * 0.5f + 0.5f;
            float strata = ttone >= 0f ? Mathf.Lerp(tnoise, ttone, 0.75f) : tnoise;
            var rockC = Color.Lerp(Color.Lerp(CRock, CRockDark, strata), CTundraRock, b.tundra * 0.7f);
            // colde katmanli kumtasi (plato yamaclari belirgin bantli)
            float bands = ttone >= 0f ? Mathf.Lerp(tnoise, (ttone * 7.31f) % 1f, 0.8f) : 1f - tnoise;
            rockC = Color.Lerp(rockC, Color.Lerp(CDesertRock, CDesertRockDark, bands), Smooth(0.2f, 0.6f, b.bad + b.dry * 0.3f));
            c = Color.Lerp(c, rockC, Smooth(0.42f, 0.55f, slope));
            // lagun kenari camur
            c = Color.Lerp(c, CMud, b.lagoon * Smooth(2.5f, 0.6f, h) * 0.8f);
            // magara onu: ezilmis toprak patika
            float cw = CaveWeight(x, z, out float e);
            c = Color.Lerp(c, CDirt, cw * 0.5f * Smooth(1.0f, 1.3f, e));
            c = Color.Lerp(c, CCaveFloor, Smooth(1.08f, 0.95f, e));

            grain = Mathf.Lerp(0.45f, 0.8f, Smooth(0.28f, 0.5f, slope));
            Color oc = Color.black; float wsum = 0f, wmax = 0f;
            System.Action<Color, float> add = (col, w) =>
            {
                if (w <= 0.001f) return;
                oc += col * w; wsum += w; wmax = Mathf.Max(wmax, w);
            };

            // kumsal: kuru kum ust katman; su cizgisinde islak kum taban (net cizgi)
            float beach = BeachWeight(x, z, h, b);
            // round 15c: sarp kiyi kayasinin dibi kum / deniz tabani rengi alinca 3 m ucgenlerde yukari dogru soluk testere
            // disleri ciziyordu: dik yuzde dip islak koyu kaya kalir (kumsal tabani da sarp yuzde kaya)
            float steepRock = SeaRockFix && !_legacy ? Smooth(0.36f, 0.5f, 1f - n.y) * (1f - b.lagoon) : 0f;
            var wetRock = rockC * 0.62f; wetRock.a = 1f;
            var sandC = Color.Lerp(Color.Lerp(CSand, CSandLight, Mathf.PerlinNoise(x * 0.06f + 7f, z * 0.06f + 3f)), CShingle, b.tundra);
            add(sandC, beach * Smooth(0.28f, 0.62f, h) * (1f - steepRock));
            grain = Mathf.Lerp(grain, 1f, beach);
            // kumsalin icinde taban da kum: ust katman su cizgisinde incelince altindan yesil cimen sizmasin
            // (yalniz derin kumsalda; kenarda taban cimen kalir, gecisi shader'in kirik kenari yapar)
            c = Color.Lerp(c, sandC * 0.96f, Smooth(0.7f, 0.9f, beach) * (1f - steepRock));
            if (h < 0.6f)
            {
                var wet = Color.Lerp(CWetSand, CShingle * 0.8f, b.tundra);
                c = Color.Lerp(c, wet, Smooth(0.6f, 0.2f, h) * Mathf.Max(beach, 1f - b.lagoon) * (1f - steepRock));
                c = Color.Lerp(c, wetRock, steepRock * Smooth(1.2f, 0.2f, h));
            }

            // nehir: yatak, islak kiyi, gecit / icme noktasi cakili
            if (RiverQuery(x, z, out var q) && q.d < q.hw + q.bankW + 8f)
            {
                float inBed = Smooth(q.hw + 0.6f, q.hw - 0.4f, q.d);
                float under = Smooth(q.W + 0.25f, q.W - 0.1f, h);
                var bed = Color.Lerp(CRiverBed, Color.Lerp(CRiverBed, CDeep, 0.35f), Smooth(0.3f, 1.6f, q.W - h));
                c = Color.Lerp(c, bed, Mathf.Max(inBed, under));
                // islak kiyi bandi
                float wetBand = Smooth(q.W + 0.55f, q.W + 0.12f, h) * Smooth(q.hw + q.bankW, q.hw, q.d) * (1f - inBed);
                add(CRiverMud, wetBand * 0.85f);
                // gecit ve icme noktasi: cakil / camur yelpazesi
                float gv = q.gravel * Smooth(q.hw + 10f, q.hw + 2f, q.d);
                add(Color.Lerp(CGravel, CRiverMud, 0.35f * Mathf.PerlinNoise(x * 0.2f, z * 0.2f)), gv);
                grain = Mathf.Lerp(grain, 1f, Mathf.Max(gv, inBed));
            }

            // col: gevsek kum birikintileri (kumul alaninda tam, duzlukte lekeler, egimde yok)
            if (b.bad > 0.05f)
            {
                float drift = Mathf.PerlinNoise(x * 0.03f + 15f, z * 0.03f + 85f) * 0.7f + Mathf.PerlinNoise(x * 0.11f, z * 0.11f) * 0.3f;
                float field = Smooth(0.42f, 0.6f, Mathf.PerlinNoise(x / S * 0.011f + 300f, z / S * 0.011f + 120f));
                float sandW = b.bad * Mathf.Max(Smooth(0.42f, 0.62f, drift), field) * Smooth(0.4f, 0.25f, slope);
                add(Color.Lerp(CDesertSand, CDesertSandLight, Mathf.PerlinNoise(x * 0.07f + 5f, z * 0.07f + 9f)), sandW);
                grain = Mathf.Lerp(grain, 1f, b.bad);
            }

            // goller: kiyida camur / kiragi halkasi, altinda gol tabani
            var lake = NearLake(x, z, out float lq);
            if (lake != null)
            {
                float dh = h - lake.level;
                if (lake.kind == 1)
                {
                    // kiyi: karla ortulu, ruzgarin buz ustune surukledigi kar dilleri; daire degil kirik kenar
                    float rn = Fbm(x * 0.07f + 11f, z * 0.07f + 5f, 3);
                    float streak = Mathf.PerlinNoise((x * 0.8f + z * 0.6f) * 0.03f + 7f, (z * 0.8f - x * 0.6f) * 0.12f + 3f);
                    float rim = Smooth(0.8f + rn * 0.7f + streak * 0.6f, 0.0f, dh) * Smooth(1.3f + rn * 0.35f + streak * 0.3f, 1.0f, lq);
                    var glaze = Color.Lerp(CSnow, L("D2E1EA"), Smooth(0.25f, -0.1f, dh) * 0.7f);
                    add(glaze, Mathf.Clamp01(rim * 1.1f));
                }
                else
                {
                    var mud = lake.kind == 0 ? CRiverMud : Color.Lerp(CMud, CRiverMud, 0.5f);
                    add(mud, Smooth(0.55f, 0.08f, dh) * Smooth(1.8f, 1.0f, lq) * 0.9f);
                    if (dh < 0f) c = Color.Lerp(c, lake.kind == 2 ? COasisBed : Color.Lerp(CLakeBed, CDeep, Smooth(0.2f, 2.5f, -dh)), Smooth(0f, -0.25f, dh));
                }
            }
            // buzul vadisi: cakilli moren
            float gq = GlacierQ(x, z, out float gtt);
            if (gq < 2.1f)
            {
                float gn = Fbm(x * 0.06f + 2f, z * 0.06f + 9f, 3);
                // buzun dibine yigilmis kar (buz duvariyla zemin arasinda sert cizgi kalmasin)
                float driftW = Smooth(1.5f + gn * 0.35f, 0.95f, gq);
                // daha disarida cakilli moren, kar dilleriyle kirik
                float mor = Smooth(2.1f, 1.45f, gq) * Smooth(1.0f, 1.3f, gq + gn * 0.2f) * Smooth(0.38f, 0.6f, Mathf.PerlinNoise(x * 0.08f + 4f, z * 0.08f));
                add(Color.Lerp(CGravel, CTundraRock, Mathf.PerlinNoise(x * 0.15f, z * 0.15f)), mor * 0.75f * (1f - driftW));
                add(Color.Lerp(CSnow, L("D6E2EA"), Smooth(1.1f, 0.95f, gq) * 0.6f), driftW);
            }

            // kar lekeleri
            float sw = SnowWeight(x, z, h, n, b) * (1f - beach) * (1f - steepRock * Smooth(SeaSnowH0, SeaSnowH1, h));
            add(CSnow, sw);
            grain = Mathf.Lerp(grain, 0.3f, sw);

            // deniz tabani
            if (h < 0.3f && !(q.d < q.hw + q.bankW && q.wet > 0.5f))
            {
                var underC = Color.Lerp(CWetSand, CSeabed, Smooth(0.3f, -1.5f, h));
                underC = Color.Lerp(underC, L("8FA79A"), Smooth(-1.5f, -5f, h));
                underC = Color.Lerp(underC, CDeep, Smooth(-6f, -22f, h));
                if (b.lagoon > 0.5f) underC = Color.Lerp(CMud, L("4F6B50"), Smooth(0.3f, -3f, h));
                c = Color.Lerp(underC, wetRock, steepRock * Smooth(-4f, -0.5f, h));
            }

            baseC = c;
            over = wsum > 0f ? oc / wsum : Color.black;
            over.a = Mathf.Clamp01(wmax);
        }

        public static Color GroundColor(float x, float z, float h, Vector3 n)
        {
            GroundLayers(x, z, h, n, out var c, out var o, out float g);
            return Color.Lerp(c, o, Smooth(0.42f, 0.58f, o.a));
        }

        // ==================================================================
        // Arazi

        static void BuildTerrain(Transform root, Material mat)
        {
            var parent = new GameObject("Arazi").transform;
            parent.SetParent(root);
            int chunks = Cells / ChunkCells;
            int idx = 0;
            for (int cz = 0; cz < chunks; cz++)
            for (int cx = 0; cx < chunks; cx++)
            {
                float ox = -Half + cx * ChunkCells * Cell;
                float oz = -Half + cz * ChunkCells * Cell;
                var mesh = TerrainChunkMesh(cx, cz, "IslandChunk_" + idx);
                SaveMesh(mesh, "IslandChunk_" + idx);
                var go = new GameObject("Arazi " + cx + "_" + cz);
                go.transform.SetParent(parent, false);
                go.transform.position = new Vector3(ox, 0, oz);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = mat;
                go.AddComponent<MeshCollider>().sharedMesh = mesh;
                go.isStatic = true;
                go.layer = 6; // "Ground": hayvanlar zemini bununla bulur
                idx++;
            }
        }

        /// <summary>Bir arazi parcasi: koseden (ox,oz) cells x cells hucre; vertex rengi taban, uv1 ust katman, uv2.x tane.</summary>
        /// <summary>Round 15: parca (cx,cz) meshi; basamakli parcalar ince izgara + dikisli kenar.</summary>
        static Mesh TerrainChunkMesh(int cx, int cz, string name)
        {
            var hs = ChunkHeights(cx, cz, out int rf);
            return TerrainMesh(-Half + cx * ChunkCells * Cell, -Half + cz * ChunkCells * Cell, ChunkCells * rf, Cell / rf, name, hs);
        }

        static Mesh TerrainMesh(float ox, float oz, int cells, float cell, string name, float[] hs = null)
        {
            int n = cells + 1;
            var verts = new Vector3[n * n];
            var norms = new Vector3[n * n];
            var cols = new Color[n * n];
            var lay = new List<Vector4>(n * n);
            var lay2 = new List<Vector2>(n * n);
            for (int iz = 0; iz < n; iz++)
            for (int ix = 0; ix < n; ix++)
            {
                float x = ox + ix * cell, z = oz + iz * cell;
                int i = iz * n + ix;
                float h = hs != null ? hs[i] : Height(x, z);
                Vector3 nr;
                // ince parcada normal izgaradan (4 Height cagrisi daha az; 1 m'de Normal() ile ayni olcek)
                if (hs != null && cell < Cell * 0.9f && ix > 0 && iz > 0 && ix < cells && iz < cells)
                    nr = new Vector3(-(hs[i + 1] - hs[i - 1]), 2f * cell, -(hs[i + n] - hs[i - n])).normalized;
                else nr = Normal(x, z);
                verts[i] = new Vector3(x - ox, h, z - oz);
                norms[i] = nr;
                GroundLayers(x, z, h, nr, out var c, out var over, out float grain);
                // round 15: basamakli kayada kirisler: raf dudagi (disbukey) hafif acik, duvar dibi (icbukey) koyu -> basamaklar uzaktan okunur
                if (hs != null && cell < Cell * 0.9f && ix > 0 && iz > 0 && ix < cells && iz < cells)
                {
                    float lap = (hs[i - 1] + hs[i + 1] + hs[i - n] + hs[i + n]) * 0.25f - h;
                    float tw = TerraceW(x, z);
                    if (tw > 0.01f)
                    {
                        float k = Mathf.Clamp(lap / (0.35f * cell), -1f, 1f) * tw;
                        c *= k > 0f ? 1f - 0.3f * k : 1f - 0.16f * k;
                    }
                }
                c.a = 0f;   // alfa = ruzgar maskesi: zemin sabit
                cols[i] = c;
                lay.Add(new Vector4(over.r, over.g, over.b, over.a));
                lay2.Add(new Vector2(grain, 0f));
            }
            var tris = new int[cells * cells * 6];
            int t = 0;
            for (int iz = 0; iz < cells; iz++)
            for (int ix = 0; ix < cells; ix++)
            {
                int a = iz * n + ix, bI = a + 1, c = a + n, d = c + 1;
                // kosegeni egime gore sec: daha duzgun yuzey
                if (Mathf.Abs(verts[a].y - verts[d].y) < Mathf.Abs(verts[bI].y - verts[c].y))
                {
                    tris[t++] = a; tris[t++] = c; tris[t++] = d;
                    tris[t++] = a; tris[t++] = d; tris[t++] = bI;
                }
                else
                {
                    tris[t++] = a; tris[t++] = c; tris[t++] = bI;
                    tris[t++] = bI; tris[t++] = c; tris[t++] = d;
                }
            }
            var mesh = new Mesh { name = name };
            if (n * n > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.vertices = verts;
            mesh.normals = norms;
            mesh.colors = cols;
            mesh.SetUVs(1, lay);
            mesh.SetUVs(2, lay2);
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            return mesh;
        }

        static void BuildOcean(Transform root, Material mat)
        {
            // Kutupsal izgara: kiyi bandinda sik (dalgalar icin), uzakta seyrek, ufka kadar.
            var radii = new List<float> { 0f };
            float r = 0f;
            while (r < 6500f)
            {
                float step = r < 380f * S ? 3.5f : r < 700f * S ? 8f : r < 1500f * S ? 30f : 200f;
                r += step;
                radii.Add(r);
            }
            int seg = 480;
            var verts = new List<Vector3>();
            var tris = new List<int>();
            verts.Add(Vector3.zero);
            for (int i = 1; i < radii.Count; i++)
                for (int s = 0; s < seg; s++)
                {
                    float a = s * Mathf.PI * 2f / seg;
                    verts.Add(new Vector3(Mathf.Cos(a) * radii[i], 0f, Mathf.Sin(a) * radii[i]));
                }
            for (int s = 0; s < seg; s++)
            {
                int a = 1 + s, b = 1 + (s + 1) % seg;
                tris.Add(0); tris.Add(b); tris.Add(a);
            }
            for (int i = 1; i < radii.Count - 1; i++)
            {
                int r0 = 1 + (i - 1) * seg, r1 = 1 + i * seg;
                for (int s = 0; s < seg; s++)
                {
                    int n = (s + 1) % seg;
                    tris.Add(r0 + s); tris.Add(r0 + n); tris.Add(r1 + s);
                    tris.Add(r0 + n); tris.Add(r1 + n); tris.Add(r1 + s);
                }
            }
            var mesh = new Mesh { name = "Ocean", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(14000f, 20f, 14000f));
            SaveMesh(mesh, "Ocean");
            var go = new GameObject("Okyanus");
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
        }

        /// <summary>Nehir suyu: arazi izgarasiyla hizali parcalar, su seviyesi nehir boyunca iner (akis yonu uv0'da).</summary>
        static void BuildRiverWater(Transform root, Material mat)
        {
            var parent = new GameObject("Nehir").transform;
            parent.SetParent(root);
            int chunks = Cells / ChunkCells;
            int idx = 0, quads = 0;
            for (int cz = 0; cz < chunks; cz++)
            for (int cx = 0; cx < chunks; cx++)
            {
                float ox = -Half + cx * ChunkCells * Cell;
                float oz = -Half + cz * ChunkCells * Cell;
                var mesh = RiverMesh(ox, oz, ChunkCells, Cell, "River_" + idx, ref quads);
                if (mesh == null) continue;
                SaveMesh(mesh, "River_" + idx);
                var go = new GameObject("Nehir " + idx);
                go.transform.SetParent(parent, false);
                go.transform.position = new Vector3(ox, 0f, oz);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                go.isStatic = true;
                idx++;
            }
            Debug.Log("[Primal] Nehir: " + idx + " parca, " + quads + " dortgen, ust kol " + Mathf.RoundToInt(_upperLen) + " m");
        }

        /// <summary>Nehir suyu parcasi (yoksa null): arazi izgarasiyla hizali, uv0 = akis, uv1.x = calkanti.</summary>
        static Mesh RiverMesh(float ox, float oz, int cells, float cell, string name, ref int quads)
        {
            float span = cells * cell;
            // hizli eleme: parca merkezi nehirden uzaksa atla
            if (!RiverQuery(ox + span * 0.5f, oz + span * 0.5f, out var cq) || cq.d > span) return null;
            int n = cells + 1;
            var inside = new bool[n * n];
            var wl = new float[n * n];
            var flow = new Vector2[n * n];
            var turb = new float[n * n];
            bool any = false;
            for (int iz = 0; iz < n; iz++)
            for (int ix = 0; ix < n; ix++)
            {
                float x = ox + ix * cell, z = oz + iz * cell;
                int i = iz * n + ix;
                if (!RiverQuery(x, z, out var q)) { wl[i] = -99f; continue; }
                wl[i] = q.W;
                float spd = Mathf.Clamp(0.45f + q.grade * 40f, 0.45f, 2.4f);
                flow[i] = new Vector2(q.fx, q.fz).normalized * spd;
                turb[i] = Mathf.Clamp01(Smooth(0.006f, 0.04f, q.grade) + q.gravel * 0.45f);
                inside[i] = q.wet > 0.5f && q.W > 0.18f && q.d < q.hw + 3.2f;
                any |= inside[i];
            }
            if (!any) return null;
            var verts = new List<Vector3>();
            var uv0 = new List<Vector2>();
            var uv1 = new List<Vector2>();
            var tris = new List<int>();
            var map = new int[n * n];
            for (int i = 0; i < map.Length; i++) map[i] = -1;
            System.Func<int, int, int> V = (ix, iz) =>
            {
                int i = iz * n + ix;
                if (map[i] >= 0) return map[i];
                map[i] = verts.Count;
                verts.Add(new Vector3(ix * cell, wl[i], iz * cell));
                uv0.Add(flow[i]);
                uv1.Add(new Vector2(turb[i], 0f));
                return map[i];
            };
            for (int iz = 0; iz < cells; iz++)
            for (int ix = 0; ix < cells; ix++)
            {
                int a = iz * n + ix;
                if (!(inside[a] || inside[a + 1] || inside[a + n] || inside[a + n + 1])) continue;
                if (wl[a] < -50f || wl[a + 1] < -50f || wl[a + n] < -50f || wl[a + n + 1] < -50f) continue;
                int va = V(ix, iz), vb = V(ix + 1, iz), vc = V(ix, iz + 1), vd = V(ix + 1, iz + 1);
                tris.Add(va); tris.Add(vc); tris.Add(vd);
                tris.Add(va); tris.Add(vd); tris.Add(vb);
                quads++;
            }
            var mesh = new Mesh { name = name };
            if (verts.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uv0);
            mesh.SetUVs(1, uv1);
            mesh.SetTriangles(tris, 0);
            var nrm = new Vector3[verts.Count];
            for (int i = 0; i < nrm.Length; i++) nrm[i] = Vector3.up;
            mesh.normals = nrm;
            mesh.RecalculateBounds();
            return mesh;
        }

        // ==================================================================
        // Dunya haritasi (PrimalWorldMap): biyom izgarasi, nehir, su noktalari, patikalar

        static void FillWorldMap(GameObject root)
        {
            var map = root.GetComponent<Primal.Gameplay.PrimalWorldMap>();
            if (map == null) map = root.AddComponent<Primal.Gameplay.PrimalWorldMap>();
            map.Half = Half;
            map.Res = 256;
            var grid = new byte[map.Res * map.Res];
            float cell = 2f * map.Half / map.Res;
            var counts = new int[11];
            for (int iz = 0; iz < map.Res; iz++)
            for (int ix = 0; ix < map.Res; ix++)
            {
                float x = -map.Half + (ix + 0.5f) * cell, z = -map.Half + (iz + 0.5f) * cell;
                byte k;
                if (LandMask(x, z) < -0.15f) k = (byte)Primal.Gameplay.PrimalBiome.Water;
                else k = (byte)ClassifyBiome(x, z);
                grid[iz * map.Res + ix] = k;
                counts[k]++;
            }
            map.Biomes = grid;
            // nehir orta cizgisi: ust kol (kaynak -> lagun) + lagun merkezi + cikis kolu (-> deniz)
            var line = new List<Vector3>();
            var widths = new List<float>();
            for (int i = 0; i < _upperCount; i += 4)
            {
                var r = _rs[i];
                line.Add(new Vector3(r.p.x, r.W, r.p.y)); widths.Add(r.hw);
            }
            line.Add(new Vector3(Lagoon.x, 0f, Lagoon.y)); widths.Add(40f * S);
            for (int i = _upperCount; i < _rs.Count; i += 4)
            {
                var r = _rs[i];
                line.Add(new Vector3(r.p.x, 0f, r.p.y)); widths.Add(r.hw);
            }
            map.RiverLine = line.ToArray();
            map.RiverHalfWidth = widths.ToArray();
            map.Fords = _fords.ToArray();
            map.WaterPoints = _waterPts.ToArray();
            map.WaterFacing = _waterFacing.ToArray();
            map.Paths = new List<Primal.Gameplay.PrimalWorldMap.GamePath>();
            foreach (var p in _paths)
                map.Paths.Add(new Primal.Gameplay.PrimalWorldMap.GamePath { Points = p.pts.ToArray(), Biome = p.biome, WaterPoint = p.water });
            // capalar: patika baslari + su noktalari (River) + birkac kumsal noktasi (Beach)
            var anchors = new List<Vector3>(_anchors);
            var kinds = new List<byte>(_anchorKinds);
            foreach (var w in _waterPts) { anchors.Add(w); kinds.Add((byte)Primal.Gameplay.PrimalBiome.River); }
            for (int a = 0; a < 360; a += 45)
            {
                var dir = new Vector2(Mathf.Cos(a * Mathf.Deg2Rad), Mathf.Sin(a * Mathf.Deg2Rad));
                for (float r = IslandR * 0.6f; r < IslandR * 1.6f; r += 3f)
                {
                    var p = dir * r;
                    if (LandMask(p.x, p.y) > 0.03f) continue;
                    if (ClassifyBiome(p.x, p.y) != Primal.Gameplay.PrimalBiome.Beach) continue;
                    anchors.Add(new Vector3(p.x, Height(p.x, p.y), p.y)); kinds.Add((byte)Primal.Gameplay.PrimalBiome.Beach);
                    break;
                }
            }
            map.BiomeAnchors = anchors.ToArray();
            map.BiomeAnchorKinds = kinds.ToArray();
            EditorUtility.SetDirty(map);
            var sb = new System.Text.StringBuilder("[Primal] Dunya haritasi: ");
            for (int i = 0; i < counts.Length; i++) sb.Append((Primal.Gameplay.PrimalBiome)i).Append('=').Append(counts[i]).Append(' ');
            sb.Append("| su noktasi ").Append(_waterPts.Count).Append(", patika ").Append(_paths.Count).Append(", gecit ").Append(_fords.Count);
            Debug.Log(sb.ToString());
        }

        // ==================================================================
        // Simgeler

        static void BuildCave(Transform root, SpatialHash occ)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ModelFolder + "Cave.fbx");
            if (prefab == null) { Debug.LogWarning("[Primal] Cave.fbx yok"); return; }
            var cave = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root);
            cave.name = "Magara";
            cave.transform.SetPositionAndRotation(_cavePos, _caveRot);
            foreach (var mf in cave.GetComponentsInChildren<MeshFilter>())
            {
                mf.gameObject.isStatic = true;
                if (mf.name.Contains("Rock")) mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
                if (mf.name.Contains("Paint")) mf.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            }
            // Dagin kapladigi alan dolu sayilsin
            for (float lx = -46f; lx <= 44f; lx += 5f)
            for (float lz = -38f; lz <= 38f; lz += 5f)
            {
                if ((lx / 46f) * (lx / 46f) + (lz / 38f) * (lz / 38f) > 1f) continue;
                var w = _cavePos + _caveRot * new Vector3(lx, 0, lz);
                occ.Add(new Vector2(w.x, w.z), 5f);
            }
            // Giris koridoru bos kalsin
            for (float lx = -95f; lx <= -40f; lx += 4f)
            {
                var w = _cavePos + _caveRot * new Vector3(lx, 0, -3.5f);
                occ.Add(new Vector2(w.x, w.z), 7f);
            }

            // Ic mekan: parlayan mantar kumeleri, kristal isiklari
            var inner = new GameObject("Magara Ici").transform;
            inner.SetParent(cave.transform, false);
            var chamber = new Vector3(7f, 0f, 0f);  // Blender (7,0,1.5) -> Unity yerel (x, z, y)
            var rng = new System.Random(99);
            string[] clusters = { "ShroomCluster_teal_1", "ShroomCluster_violet_2" };
            for (int i = 0; i < 16; i++)
            {
                float a = (float)rng.NextDouble() * Mathf.PI * 2f;
                float rr = Mathf.Lerp(7f, 11.5f, (float)rng.NextDouble());
                var lp = chamber + new Vector3(Mathf.Cos(a) * rr, 0f, Mathf.Sin(a) * rr * 0.85f);
                var go = SpawnModel(clusters[i % 2], inner);
                if (go == null) continue;
                go.transform.localPosition = lp;
                go.transform.localRotation = Quaternion.Euler(0, (float)rng.NextDouble() * 360f, 0);
                go.transform.localScale = Vector3.one * Mathf.Lerp(1.2f, 2.2f, (float)rng.NextDouble());
            }
            // tunelde de birkac tane: iceri cagirsin
            for (int i = 0; i < 6; i++)
            {
                var lp = new Vector3(Mathf.Lerp(-30f, -6f, i / 5f), 0f, (i % 2 == 0 ? 1 : -1) * 2.6f + 2f);
                var go = SpawnModel(clusters[i % 2], inner);
                if (go == null) continue;
                go.transform.localPosition = lp;
                go.transform.localScale = Vector3.one * 1.3f;
            }
            AddLight(inner, chamber + new Vector3(4f, 1.2f, 6f), new Color(0.35f, 0.95f, 0.9f), 4f, 14f);
            AddLight(inner, chamber + new Vector3(-3f, 1.2f, -7f), new Color(0.75f, 0.5f, 1f), 3.5f, 12f);
            AddLight(inner, chamber + new Vector3(10f, 1.5f, -1f), new Color(0.45f, 0.9f, 1f), 3f, 12f);
            AddLight(inner, new Vector3(-18f, 1.4f, 3f), new Color(0.4f, 0.9f, 0.85f), 2.5f, 10f);
        }

        static void AddLight(Transform parent, Vector3 lp, Color c, float intensity, float range)
        {
            var go = new GameObject("Isik");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = lp;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = c;
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.None;
        }

        static void BuildLandmarks(Transform root, SpatialHash occ, System.Random rng)
        {
            var lm = new GameObject("Simgeler").transform;
            lm.SetParent(root);

            // Dev araucaria korusu (bati) + adaya dagilmis birkac dev
            var giants = new List<Vector2>();
            for (int i = 0; i < 600 && giants.Count < 16; i++)
            {
                var p = Grove + new Vector2(Range(rng, -55f, 55f), Range(rng, -55f, 55f)) * S;
                if (!IsLand(p.x, p.y, 3f) || Slope(p.x, p.y) > 0.3f || occ.Blocked(p, 14f)) continue;
                giants.Add(p);
                occ.Add(p, 9f);
            }
            Vector2[] lone = { new Vector2(40f, 30f), new Vector2(-60f, -160f), new Vector2(-20f, 90f), new Vector2(-110f, -100f), new Vector2(105f, 45f) };
            foreach (var p0 in lone)
            {
                var p = p0 * S;
                if (IsLand(p.x, p.y, 3f) && !occ.Blocked(p, 10f)) { giants.Add(p); occ.Add(p, 9f); }
            }
            for (int i = 0; i < giants.Count; i++)
            {
                var p = giants[i];
                var go = Place("Araucaria_" + (1 + i % 2), lm, p, rng, Range(rng, 0.9f, 1.25f), 0.3f);
                if (go != null) AddCapsule(go, 1.0f, 12f);
            }

            // Fosil (dinozor kaburgasi), yarisi gomulu
            {
                var p = Fossil;
                var go = Place("FossilRibs_1", lm, p, rng, 1f, 0.6f);
                if (go != null)
                {
                    go.transform.rotation = Quaternion.Euler(0f, 35f, 0f);
                    AddMeshColliders(go, true);
                }
                occ.Add(p, 15f);
            }

            // Dogu: kaya kuleleri, kemer, bazalt
            var badSpots = new List<Vector2>();
            for (int i = 0; i < 3000 && badSpots.Count < 34; i++)
            {
                var p = new Vector2(Range(rng, 30f, 310f), Range(rng, -240f, 80f)) * S;
                if (!IsLand(p.x, p.y, 2.5f) || occ.Blocked(p, 16f)) continue;
                if (DesertW(p.x / S, p.y / S) < 0.55f || OasisW(p.x, p.y) > 0.05f || Slope(p.x, p.y) > 0.3f) continue;
                if (PathDist(p.x, p.y) < 6f || NearLake(p.x, p.y, out float lq0) != null) continue;
                badSpots.Add(p);
                occ.Add(p, 6f);
                string name = badSpots.Count <= 22 ? "Spire_" + (1 + i % 2) : "Basalt_" + (1 + i % 2);
                var go = Place(name, lm, p, rng, Range(rng, 0.8f, 1.35f), 0.8f);
                if (go != null) { AddMeshColliders(go, true); RockVariant(go, 1); }
            }
            Vector2[] arches = { new Vector2(225f, 10f), new Vector2(-235f, -95f), new Vector2(200f, -120f) };
            foreach (var a in arches)
            {
                var p = a * S;
                for (int k = 0; k < 40 && !IsLand(p.x, p.y, 2f); k++) p *= 0.95f;
                var go = Place("Arch_1", lm, p, rng, Range(rng, 1.0f, 1.2f), 1.2f);
                if (go != null) { AddMeshColliders(go, false); if (DesertW(p.x / S, p.y / S) > 0.4f) RockVariant(go, 1); }
                occ.Add(p, 14f);
            }

            // (eski turkuaz mantar vadisi kaldirildi: yerinde gollu cayir var)
        }

        // ==================================================================
        // Goller ve buz: donmus goller (parlak, catlakli buz), buzul dili + buz falezi, buz bloklari, deniz buzu

        static Material _iceMat, _iceLakeMat, _trailMat;
        static readonly Dictionary<int, Material> _lakeMats = new Dictionary<int, Material>();

        static Material GetShaderMat(string name, string shader, System.Action<Material> setup)
        {
            var sh = Shader.Find(shader);
            if (sh == null) { Debug.LogWarning("[Primal] Shader yok: " + shader); sh = Shader.Find("Primal/LowPolyLit"); }
            Material m;
            if (_previewBuild) m = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
            else
            {
                string path = MatFolder + name + ".mat";
                m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
                m.shader = sh;
            }
            setup(m);
            if (!_previewBuild) EditorUtility.SetDirty(m);
            return m;
        }

        static Material IceMat()
        {
            if (_iceMat == null || _previewBuild)
                _iceMat = GetShaderMat("M_Ice", "Primal/Ice", m =>
                {
                    m.SetFloat("_SnowCover", 0.45f); m.SetFloat("_CrackStrength", 0.3f); m.SetFloat("_SpecStrength", 1.3f); m.SetFloat("_Detail", 0.5f);
                    m.SetColor("_DeepColor", new Color(0.32f, 0.54f, 0.68f)); m.SetColor("_IceColor", new Color(0.76f, 0.89f, 0.95f));
                });
            return _iceMat;
        }

        static Material IceLakeMat()
        {
            if (_iceLakeMat == null || _previewBuild)
                _iceLakeMat = GetShaderMat("M_IceLake", "Primal/Ice", m =>
                {
                    m.SetFloat("_SnowCover", 0.36f); m.SetFloat("_CrackStrength", 0.7f); m.SetFloat("_SpecStrength", 1.8f);
                    m.SetColor("_DeepColor", new Color(0.09f, 0.3f, 0.45f)); m.SetColor("_IceColor", new Color(0.5f, 0.76f, 0.86f));
                    m.SetFloat("_CrackScale", 0.32f);
                });
            return _iceLakeMat;
        }

        static Material GlacierMat()
        {
            return GetShaderMat("M_Glacier", "Primal/Ice", m =>
            {
                m.SetFloat("_SnowCover", 0.6f); m.SetFloat("_CrackStrength", 0.18f); m.SetFloat("_SpecStrength", 1.1f); m.SetFloat("_Detail", 0.55f);
                m.SetColor("_DeepColor", new Color(0.3f, 0.52f, 0.66f)); m.SetColor("_IceColor", new Color(0.74f, 0.88f, 0.94f));
            });
        }

        static Material TrailMat()
        {
            if (_trailMat == null || _previewBuild)
                _trailMat = GetShaderMat("M_GameTrail", "Primal/Trail", m => { m.renderQueue = 2050; });
            return _trailMat;
        }

        static Material LakeWaterMat(int kind)
        {
            if (!_previewBuild && _lakeMats.TryGetValue(kind, out var cm) && cm != null) return cm;
            string name = kind == 2 ? "M_OasisWater" : kind == 3 ? "M_MudWater" : "M_LakeWater";
            var mat = GetShaderMat(name, "Primal/Water", m =>
            {
                m.SetFloat("_FlowMode", 0f);
                m.SetFloat("_WaveAmp", 0f);
                m.SetFloat("_FoamDistance", 0.22f);
                m.SetFloat("_FoamNoiseScale", 1.6f);
                m.SetFloat("_ShoreFade", 0.1f);
                m.SetFloat("_Refraction", 0.02f);
                m.SetFloat("_SpecStrength", 1.2f);
                if (kind == 2)
                {   // vaha: berrak turkuaz
                    m.SetColor("_ShallowColor", new Color(0.4f, 0.85f, 0.78f)); m.SetColor("_MidColor", new Color(0.12f, 0.6f, 0.62f));
                    m.SetColor("_DeepColor", new Color(0.05f, 0.35f, 0.45f)); m.SetFloat("_DepthMid", 0.9f); m.SetFloat("_DepthDeep", 2.8f);
                    m.SetFloat("_Clarity", 0.8f); m.SetFloat("_ShoreTint", 0.45f);
                }
                else if (kind == 3)
                {   // camurlu birikinti: bulanik, kahve-yesil
                    m.SetColor("_ShallowColor", new Color(0.5f, 0.45f, 0.3f)); m.SetColor("_MidColor", new Color(0.34f, 0.32f, 0.2f));
                    m.SetColor("_DeepColor", new Color(0.22f, 0.21f, 0.14f)); m.SetFloat("_DepthMid", 0.25f); m.SetFloat("_DepthDeep", 0.8f);
                    m.SetFloat("_Clarity", 0.15f); m.SetFloat("_ShoreTint", 0.2f);
                }
                else
                {   // tatli gol: koyu yesil-mavi
                    m.SetColor("_ShallowColor", new Color(0.38f, 0.7f, 0.6f)); m.SetColor("_MidColor", new Color(0.13f, 0.42f, 0.45f));
                    m.SetColor("_DeepColor", new Color(0.05f, 0.22f, 0.3f)); m.SetFloat("_DepthMid", 1.0f); m.SetFloat("_DepthDeep", 3.0f);
                    m.SetFloat("_Clarity", 0.65f); m.SetFloat("_ShoreTint", 0.35f);
                }
            });
            if (!_previewBuild) _lakeMats[kind] = mat;
            return mat;
        }

        /// <summary>Gol yuzeyi (kutupsal): kiyi cizgisi arazi kesisiminden dogal cikar. Renk alfa = kiyi kiragisi.</summary>
        static Mesh LakeMesh(Lake l, float yOff, string name)
        {
            const int R = 18, A = 80;
            var v = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
            System.Func<float, float, Color> col = (x, z) =>
            {
                float dh = Height(x, z) - l.level;
                float shade = 0.92f + 0.16f * Mathf.PerlinNoise(x * 0.05f + 3f, z * 0.05f + 7f);
                return new Color(shade, shade, shade, Smooth(-0.7f, 0.05f, dh));
            };
            v.Add(new Vector3(0f, l.level + yOff, 0f)); c.Add(col(l.c.x, l.c.y));
            for (int k = 1; k <= R; k++)
            {
                float q = 1.32f * k / R;
                for (int a = 0; a < A; a++)
                {
                    float ang = a * Mathf.PI * 2f / A;
                    float rr = LakeRadius(l, ang) * q;
                    float x = Mathf.Cos(ang) * rr, z = Mathf.Sin(ang) * rr;
                    v.Add(new Vector3(x, l.level + yOff, z)); c.Add(col(l.c.x + x, l.c.y + z));
                }
            }
            for (int a = 0; a < A; a++) { t.Add(0); t.Add(1 + (a + 1) % A); t.Add(1 + a); }
            for (int k = 1; k < R; k++)
            {
                int r0 = 1 + (k - 1) * A, r1 = 1 + k * A;
                for (int a = 0; a < A; a++)
                {
                    int b = (a + 1) % A;
                    t.Add(r0 + a); t.Add(r0 + b); t.Add(r1 + a);
                    t.Add(r0 + b); t.Add(r1 + b); t.Add(r1 + a);
                }
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(v); mesh.SetColors(c); mesh.SetTriangles(t, 0);
            var nr = new Vector3[v.Count];
            for (int i = 0; i < nr.Length; i++) nr[i] = Vector3.up;
            mesh.normals = nr;
            mesh.RecalculateBounds();
            return mesh;
        }

        static void BuildLakes(Transform root)
        {
            var parent = new GameObject("Goller").transform;
            parent.SetParent(root);
            int idx = 0, frozen = 0;
            foreach (var l in _lakes)
            {
                if (_useRegion && !_region.Overlaps(new Rect(l.c.x - l.r * 1.4f, l.c.y - l.r * 1.4f, l.r * 2.8f, l.r * 2.8f))) continue;
                bool ice = l.kind == 1;
                var mesh = LakeMesh(l, ice ? 0.04f : 0f, "Lake_" + idx);
                SaveMesh(mesh, "Lake_" + idx);
                var go = new GameObject(ice ? "Donmus Gol " + idx : "Gol " + idx);
                go.transform.SetParent(parent, false);
                go.transform.position = new Vector3(l.c.x, 0f, l.c.y);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = ice ? IceLakeMat() : LakeWaterMat(l.kind);
                mr.shadowCastingMode = ShadowCastingMode.Off;
                if (ice)
                {
                    // buzun ustunde yurunur (oyuncu, hayvanlar, izler)
                    go.AddComponent<MeshCollider>().sharedMesh = mesh;
                    go.layer = 6;
                    frozen++;
                }
                go.isStatic = true;
                idx++;
            }
            Debug.Log("[Primal] Goller: " + idx + " (" + frozen + " donmus)");
        }

        // --- buz blogu meshleri (kirik, yuzeyli; ikosahedron + kesme duzlemleri)
        static Mesh[] _iceChunks;

        static Mesh IceChunkMesh(int seed, string name)
        {
            var rng = new System.Random(seed);
            float t = (1f + Mathf.Sqrt(5f)) / 2f;
            var pv = new List<Vector3>
            {
                new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
                new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
                new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1)
            };
            int[] f0 = { 0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                         3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1 };
            var faces = new List<int>(f0);
            // bir alt bolme
            var mid = new Dictionary<long, int>();
            System.Func<int, int, int> midpt = (a, b) =>
            {
                long k = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                if (mid.TryGetValue(k, out int r)) return r;
                pv.Add(((pv[a] + pv[b]) * 0.5f));
                mid[k] = pv.Count - 1;
                return pv.Count - 1;
            };
            var nf = new List<int>();
            for (int i = 0; i < faces.Count; i += 3)
            {
                int a = faces[i], b = faces[i + 1], c = faces[i + 2];
                int ab = midpt(a, b), bc = midpt(b, c), ca = midpt(c, a);
                nf.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
            }
            faces = nf;
            var sc = new Vector3(Range(rng, 1f, 1.55f), Range(rng, 0.6f, 1.15f), Range(rng, 0.85f, 1.3f));
            for (int i = 0; i < pv.Count; i++)
            {
                var p = pv[i].normalized * Range(rng, 0.82f, 1.1f);
                pv[i] = Vector3.Scale(p, sc);
            }
            // kesme duzlemleri: duz, keskin kirik yuzeyler
            int cuts = rng.Next(3, 6);
            for (int k = 0; k < cuts; k++)
            {
                var n = new Vector3(Range(rng, -1f, 1f), Range(rng, -0.3f, 1f), Range(rng, -1f, 1f)).normalized;
                float d = Range(rng, 0.45f, 0.75f);
                for (int i = 0; i < pv.Count; i++)
                {
                    float dd = Vector3.Dot(pv[i], n) - d * Mathf.Abs(Vector3.Dot(sc, new Vector3(Mathf.Abs(n.x), Mathf.Abs(n.y), Mathf.Abs(n.z))));
                    if (dd > 0f) pv[i] -= n * dd;
                }
            }
            float floorY = -0.45f * sc.y;
            for (int i = 0; i < pv.Count; i++) if (pv[i].y < floorY) pv[i] = new Vector3(pv[i].x, floorY, pv[i].z);
            // duz golgeli: yuz basina ayri koseler, yuz basina hafif renk farki
            var v = new List<Vector3>(); var nrm = new List<Vector3>(); var col = new List<Color>(); var tri = new List<int>();
            for (int i = 0; i < faces.Count; i += 3)
            {
                var a = pv[faces[i]]; var b = pv[faces[i + 1]]; var c = pv[faces[i + 2]];
                var fn = Vector3.Cross(b - a, c - a);
                if (fn.sqrMagnitude < 1e-8f) continue;
                fn.Normalize();
                if (Vector3.Dot(fn, (a + b + c)) < 0f) { var tmp = b; b = c; c = tmp; fn = -fn; }
                float sh = Range(rng, 0.86f, 1.08f);
                var cc = new Color(sh, sh, sh, 0f);
                int o = v.Count;
                v.Add(a); v.Add(b); v.Add(c);
                nrm.Add(fn); nrm.Add(fn); nrm.Add(fn);
                col.Add(cc); col.Add(cc); col.Add(cc);
                tri.Add(o); tri.Add(o + 1); tri.Add(o + 2);
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(v); mesh.SetNormals(nrm); mesh.SetColors(col); mesh.SetTriangles(tri, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        static GameObject PlaceIce(Transform parent, Vector3 pos, float scale, System.Random rng, bool collider, float tilt)
        {
            var mesh = _iceChunks[rng.Next(_iceChunks.Length)];
            var go = new GameObject("Buz");
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(Range(rng, -tilt, tilt), Range(rng, 0f, 360f), Range(rng, -tilt, tilt));
            go.transform.localScale = new Vector3(scale * Range(rng, 0.85f, 1.2f), scale * Range(rng, 0.8f, 1.15f), scale * Range(rng, 0.85f, 1.2f));
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = IceMat();
            if (collider) { var mc = go.AddComponent<MeshCollider>(); mc.sharedMesh = mesh; mc.convex = true; }
            go.isStatic = true;
            return go;
        }

        static void BuildIce(Transform root, SpatialHash occ, System.Random rng)
        {
            var parent = new GameObject("Buz").transform;
            parent.SetParent(root);
            _iceChunks = new Mesh[6];
            for (int i = 0; i < _iceChunks.Length; i++)
            {
                _iceChunks[i] = IceChunkMesh(Seed + 400 + i * 17, "IceChunk_" + i);
                SaveMesh(_iceChunks[i], "IceChunk_" + i);
            }
            int nChunks = 0;

            // 1) buzul dili: kalin, karli ust yuzey; yanlarda ve burunda mavi buz duvari
            {
                var A = GlacierA * S; var B = GlacierB * S;
                float pad = 14f * S;
                float x0 = Mathf.Min(A.x, B.x) - pad, x1 = Mathf.Max(A.x, B.x) + pad;
                float z0 = Mathf.Min(A.y, B.y) - pad, z1 = Mathf.Max(A.y, B.y) + pad;
                if (!_useRegion || _region.Overlaps(new Rect(x0, z0, x1 - x0, z1 - z0)))
                {
                    const float gc = 1.5f;
                    int nx = Mathf.CeilToInt((x1 - x0) / gc) + 1, nz = Mathf.CeilToInt((z1 - z0) / gc) + 1;
                    var th = new float[nx * nz];
                    var v = new List<Vector3>(); var col = new List<Color>(); var guv = new List<Vector2>(); var map = new int[nx * nz];
                    for (int i = 0; i < map.Length; i++) map[i] = -1;
                    for (int iz = 0; iz < nz; iz++)
                    for (int ix = 0; ix < nx; ix++)
                        th[iz * nx + ix] = GlacierThickness(x0 + ix * gc, z0 + iz * gc);
                    var tri = new List<int>();
                    System.Func<int, int, int> vid = (ix, iz) =>
                    {
                        int k = iz * nx + ix;
                        if (map[k] >= 0) return map[k];
                        float x = x0 + ix * gc, z = z0 + iz * gc;
                        float t = th[k];
                        float y = Height(x, z) + (t > 0f ? t : -0.5f);
                        v.Add(new Vector3(x - A.x, y, z - A.y));
                        GlacierQ(x, z, out float gt);
                        col.Add(new Color(1f, 1f, 1f, 1f - Smooth(0.08f, 0.42f, gt)));   // ust kisim karli (zirve kariyla birlesir)
                        // duvar dibine ruzgarla yigilan kar: zemine yakin buz karla birlesir (kirik, gurultulu)
                        float dn = Mathf.PerlinNoise(x * 0.09f + 5f, z * 0.09f + 3f);
                        guv.Add(new Vector2(Smooth(1.2f + dn * 3.2f, 0f, t) * (0.55f + 0.45f * dn), 0f));
                        map[k] = v.Count - 1;
                        return map[k];
                    };
                    for (int iz = 0; iz < nz - 1; iz++)
                    for (int ix = 0; ix < nx - 1; ix++)
                    {
                        int k = iz * nx + ix;
                        if (th[k] <= 0f && th[k + 1] <= 0f && th[k + nx] <= 0f && th[k + nx + 1] <= 0f) continue;
                        int a = vid(ix, iz), b = vid(ix + 1, iz), c = vid(ix, iz + 1), d = vid(ix + 1, iz + 1);
                        tri.Add(a); tri.Add(c); tri.Add(d);
                        tri.Add(a); tri.Add(d); tri.Add(b);
                    }
                    if (tri.Count > 0)
                    {
                        var mesh = new Mesh { name = "Glacier" };
                        if (v.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
                        mesh.SetVertices(v); mesh.SetColors(col); mesh.SetUVs(0, guv); mesh.SetTriangles(tri, 0);
                        mesh.RecalculateNormals(); mesh.RecalculateBounds();
                        SaveMesh(mesh, "Glacier");
                        var go = new GameObject("Buzul Dili");
                        go.transform.SetParent(parent, false);
                        go.transform.position = new Vector3(A.x, 0f, A.y);
                        go.AddComponent<MeshFilter>().sharedMesh = mesh;
                        go.AddComponent<MeshRenderer>().sharedMaterial = GlacierMat();
                        go.AddComponent<MeshCollider>().sharedMesh = mesh;
                        go.layer = 6;
                        go.isStatic = true;
                    }
                    // burun onunde ve kenarlarda kopmus buz bloklari
                    for (int i = 0; i < 400 && nChunks < 34; i++)
                    {
                        float ang = Range(rng, 0f, Mathf.PI * 2f);
                        var p = B + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * Range(rng, 6f, 34f) * (i % 3 == 0 ? 1.6f : 1f);
                        if (!InRegion(p) || GlacierThickness(p.x, p.y) > 0f || occ.Blocked(p, 2.5f)) continue;
                        float h = Height(p.x, p.y);
                        if (RiverQuery(p.x, p.y, out var rq) && rq.d < rq.hw + 1f) continue;
                        float s = Range(rng, 0.9f, 3.6f);
                        PlaceIce(parent, new Vector3(p.x, h - s * 0.25f, p.y), s, rng, true, 18f);
                        occ.Add(p, s * 0.9f);
                        nChunks++;
                    }
                }
            }

            // 2) tundraya dagilmis buz bloklari / buzul tasi buz (kuzeye ve kiyiya dogru sik)
            int tries = Budget(9000 * Area, 60f), want = Budget(85 * Area, 60f), placed = 0;
            for (int i = 0; i < tries && placed < want; i++)
            {
                var p = SampleIsland(rng, 60f);
                if (!InRegion(p)) continue;
                float xd = p.x / S, zd = p.y / S;
                float tb = TundraBand(xd, zd);
                if (tb < 0.6f) continue;
                float h = Height(p.x, p.y);
                if (h < 0.25f) continue;
                if (Blocked(p.x, p.y, h, 1.1f) || PathDist(p.x, p.y) < 2f) continue;
                float slope = Slope(p.x, p.y);
                if (slope > 0.35f) continue;
                float coast = Smooth(0.08f, 0.01f, LandMask(p.x, p.y));
                float dens = 0.05f + TundraDeep(p.x, p.y) * 0.35f + coast * 0.6f;
                if (rng.NextDouble() > dens) continue;
                if (occ.Blocked(p, 3f)) continue;
                float s = rng.NextDouble() < 0.2 ? Range(rng, 1.8f, 3.4f) : Range(rng, 0.5f, 1.6f);
                PlaceIce(parent, new Vector3(p.x, h - s * 0.3f, p.y), s, rng, s > 0.9f, 12f);
                occ.Add(p, s * 0.8f);
                placed++;
            }
            nChunks += placed;

            // 3) donmus gol kenarlarinda basinc sirtlari (kalkmis buz levhalari)
            foreach (var l in _lakes)
            {
                if (l.kind != 1 || l.r < 12f) continue;
                int k = Mathf.RoundToInt(l.r / 5f);
                for (int j = 0; j < k; j++)
                {
                    float ang = Range(rng, 0f, Mathf.PI * 2f);
                    var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                    var p = l.c + dir * LakeRadius(l, ang) * Range(rng, 0.88f, 1.0f);
                    if (!InRegion(p)) continue;
                    float s = Range(rng, 0.45f, 1.1f);
                    var go = PlaceIce(parent, new Vector3(p.x, l.level + 0.05f, p.y), s, rng, false, 35f);
                    go.transform.localScale = Vector3.Scale(go.transform.localScale, new Vector3(1.4f, 0.45f, 0.9f));
                    nChunks++;
                }
            }

            // 4) deniz buzu: kuzeybati koyunda paket buz (ic kisimda sik, aciga dogru seyrek) + kuzey kiyisinda yuzen bloklar
            int floes = 0;
            {
                var bay = Bays[2];
                var bc = new Vector2(bay.x, bay.y) * S;
                float br = bay.z * S;
                var inward = (-bc).normalized;
                var fv = new List<Vector3>(); var fc = new List<Color>(); var fn = new List<Vector3>(); var ft = new List<int>();
                var socc = new SpatialHash(8f);
                for (int i = 0; i < 9000 && floes < 420; i++)
                {
                    var p = bc + new Vector2(Range(rng, -1.25f, 1.25f), Range(rng, -1.25f, 1.25f)) * br;
                    if (!InRegion(p)) continue;
                    float dd = (p - bc).magnitude / br;
                    if (dd > 1.2f) continue;
                    float inner = Smooth(-0.35f, 0.55f, Vector2.Dot((p - bc).normalized, inward) * Mathf.Min(1f, dd * 1.6f));
                    if (rng.NextDouble() > 0.15f + 0.85f * inner) continue;
                    if (Height(p.x, p.y) > -0.5f) continue;
                    float rad = Mathf.Lerp(Range(rng, 1.5f, 4f), Range(rng, 3.5f, 9f), inner);
                    if (socc.Blocked(p, rad + 0.6f)) continue;
                    int nv = rng.Next(6, 10);
                    var ring = new Vector2[nv];
                    bool ok = true;
                    float a0 = Range(rng, 0f, 6.28f);
                    for (int k = 0; k < nv; k++)
                    {
                        float ang = a0 + k * Mathf.PI * 2f / nv + Range(rng, -0.25f, 0.25f);
                        ring[k] = p + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * rad * Range(rng, 0.7f, 1.05f);
                        if (Height(ring[k].x, ring[k].y) > -0.15f) ok = false;
                    }
                    if (!ok) continue;
                    socc.Add(p, rad);
                    float top = Range(rng, 0.18f, 0.3f), bot = -0.6f;
                    float shade = Range(rng, 0.9f, 1.05f);
                    var cTop = new Color(shade, shade, shade, Range(rng, 0.2f, 0.7f));
                    var cSide = new Color(shade * 0.92f, shade * 0.95f, shade, 0f);
                    int c0 = fv.Count;
                    fv.Add(new Vector3(p.x, top + 0.02f, p.y)); fn.Add(Vector3.up); fc.Add(cTop);
                    for (int k = 0; k < nv; k++) { fv.Add(new Vector3(ring[k].x, top, ring[k].y)); fn.Add(Vector3.up); fc.Add(cTop); }
                    for (int k = 0; k < nv; k++) { ft.Add(c0); ft.Add(c0 + 1 + (k + 1) % nv); ft.Add(c0 + 1 + k); }
                    for (int k = 0; k < nv; k++)
                    {
                        var a = ring[k]; var b = ring[(k + 1) % nv];
                        var en = new Vector3(b.y - a.y, 0f, -(b.x - a.x)).normalized;
                        if (Vector2.Dot((a + b) * 0.5f - p, new Vector2(en.x, en.z)) < 0f) en = -en;
                        int s0 = fv.Count;
                        fv.Add(new Vector3(a.x, top, a.y)); fv.Add(new Vector3(b.x, top, b.y));
                        fv.Add(new Vector3(a.x, bot, a.y)); fv.Add(new Vector3(b.x, bot, b.y));
                        for (int q = 0; q < 4; q++) { fn.Add(en); fc.Add(cSide); }
                        ft.Add(s0); ft.Add(s0 + 2); ft.Add(s0 + 1);
                        ft.Add(s0 + 1); ft.Add(s0 + 2); ft.Add(s0 + 3);
                    }
                    floes++;
                }
                if (ft.Count > 0)
                {
                    // ic yuzu yukari bakan ucgenler icin sarim kontrolu: ust yuzey normal yukari olmali
                    for (int i = 0; i < ft.Count; i += 3)
                    {
                        var a = fv[ft[i]]; var b = fv[ft[i + 1]]; var c = fv[ft[i + 2]];
                        var nn = Vector3.Cross(b - a, c - a);
                        if (Vector3.Dot(nn, fn[ft[i]]) < 0f) { int tmp = ft[i + 1]; ft[i + 1] = ft[i + 2]; ft[i + 2] = tmp; }
                    }
                    var mesh = new Mesh { name = "SeaIce", indexFormat = IndexFormat.UInt32 };
                    mesh.SetVertices(fv); mesh.SetNormals(fn); mesh.SetColors(fc); mesh.SetTriangles(ft, 0);
                    mesh.RecalculateBounds();
                    SaveMesh(mesh, "SeaIce");
                    var go = new GameObject("Deniz Buzu");
                    go.transform.SetParent(parent, false);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = IceLakeMat();
                    go.isStatic = true;
                }
            }
            // kuzey kiyisi aciginda yuzen buz daglari parcaciklari
            int bergs = 0;
            for (int i = 0; i < 3000 && bergs < 26; i++)
            {
                float ang = Range(rng, 20f, 165f) * Mathf.Deg2Rad;
                var p = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * Range(rng, 0.95f, 1.35f) * IslandR * 1.05f;
                if (!InRegion(p) || TundraBand(p.x / S, p.y / S) < 0.7f) continue;
                float h = Height(p.x, p.y);
                if (h > -1.2f || h < -14f) continue;
                float s = Range(rng, 1.6f, 5.5f);
                PlaceIce(parent, new Vector3(p.x, -s * 0.28f, p.y), s, rng, false, 10f);
                bergs++;
            }
            Debug.Log("[Primal] Buz: " + nChunks + " blok, " + floes + " deniz buzu levhasi, " + bergs + " yuzen blok");
            BuildIceSpikes(parent, occ, new System.Random(Seed + 77));
        }

        // ------------------------------------------------------------------
        // Buz sivrileri: buzul ustunde seraklar, buzul kenari / donmus kiyilarda kristal kuleler.
        // Kume meshleri birim olcekte (en uzun sivri ~1 m) uretilir; yerlestirmede olcek = yukseklik (m).
        class SpireCap { public Vector3 a, b; public float r; }
        static Mesh[] _spireMeshes;
        static List<SpireCap>[] _spireCaps;
        static Material _spireMat;

        static Material SpireMat()
        {
            if (_spireMat == null || _previewBuild)
                _spireMat = GetShaderMat("M_IceSpire", "Primal/Ice", m =>
                {
                    m.SetFloat("_SnowCover", 0.5f); m.SetFloat("_CrackStrength", 0.08f); m.SetFloat("_SpecStrength", 1.4f); m.SetFloat("_SpecPower", 180f);
                    m.SetFloat("_Detail", 0.65f); m.SetFloat("_FresnelStrength", 0.5f); m.SetFloat("_Wrap", 0.35f);
                    m.SetColor("_DeepColor", new Color(0.13f, 0.4f, 0.62f)); m.SetColor("_IceColor", new Color(0.6f, 0.86f, 0.97f));
                    m.SetColor("_ShadowTint", new Color(0.62f, 0.74f, 0.98f));
                });
            return _spireMat;
        }

        static void SpireTri(List<Vector3> v, List<Vector3> nr, List<Color> col, List<Vector2> uv, List<int> tri,
                             Vector3 a, Vector3 b, Vector3 c, Vector3 axA, Vector3 axB, float shade, float baseY, float flatTop)
        {
            var fn = Vector3.Cross(b - a, c - a);
            if (fn.sqrMagnitude < 1e-10f) return;
            fn.Normalize();
            var cen = (a + b + c) / 3f;
            var ax = axB - axA;
            float tt = Mathf.Clamp01(Vector3.Dot(cen - axA, ax) / Mathf.Max(1e-6f, ax.sqrMagnitude));
            var outw = cen - (axA + ax * tt);
            if (flatTop > 0.5f) outw = Vector3.up;
            if (Vector3.Dot(fn, outw) < 0f) { var tmp = b; b = c; c = tmp; fn = -fn; }
            // yukari bakan yuzeyde kar (serak tepesi tam, kristal yuzeyde toz)
            float snowA = flatTop > 0.5f ? 1f : Smooth(0.35f, 0.7f, fn.y) * 0.8f;
            var cc = new Color(shade, shade, shade, snowA);
            int o = v.Count;
            v.Add(a); v.Add(b); v.Add(c);
            for (int k = 0; k < 3; k++)
            {
                nr.Add(fn); col.Add(cc);
                float hy = (k == 0 ? a.y : k == 1 ? b.y : c.y) - baseY;
                uv.Add(new Vector2(Smooth(0.07f, 0f, hy), 1f));   // tabanda kar birikintisi, y=1: kristal
            }
            tri.Add(o); tri.Add(o + 1); tri.Add(o + 2);
        }

        /// <summary>
        /// Tek buz kutlesi (gercek serak / buz kulesi gibi): genis, kabarik taban; yavas incelen, yuzeyleri kirik (koseli) govde;
        /// tepe KESIK: egik bir kirilma duzlemi (pinnacle'da 18-40 derece, blokta 4-14 derece) + alcak kut tepe. Kilic gibi sivri uc yok.
        /// blocky: serak (kutu gibi blok, karli duz tepe), degilse buz kulesi (daha uzun, kirik egik tepe).
        /// </summary>
        static void AddSpire(List<Vector3> v, List<Vector3> nr, List<Color> col, List<Vector2> uv, List<int> tri, List<SpireCap> caps,
                             System.Random rng, Vector3 basePos, float height, float radius, Vector3 lean, bool blocky)
        {
            int sides = blocky ? rng.Next(4, 7) : rng.Next(5, 8);
            int rings = 4;
            float a0 = Range(rng, 0f, 6.283f), twist = Range(rng, -0.18f, 0.18f);
            var axis = Vector3.up * height + lean * height;
            var b0 = basePos - Vector3.up * Mathf.Max(radius * 0.5f, height * 0.06f);   // taban zemine gomulu
            float topR = blocky ? Range(rng, 0.62f, 0.85f) : Range(rng, 0.36f, 0.55f);
            // kesme duzlemi: egim yonu + acisi
            float cutAng = (blocky ? Range(rng, 4f, 14f) : Range(rng, 18f, 40f)) * Mathf.Deg2Rad;
            float cutDir = Range(rng, 0f, 6.283f);
            var cutV = new Vector3(Mathf.Cos(cutDir), 0f, Mathf.Sin(cutDir));
            // govdede bir kirik kayma (shear): orta halka yana kayar -> kirilip oturmus blok hissi
            var shear = new Vector3(Range(rng, -1f, 1f), 0f, Range(rng, -1f, 1f)) * radius * (blocky ? 0.08f : 0.14f);
            var rs = new List<Vector3[]>();
            for (int k = 0; k <= rings; k++)
            {
                float f = (float)k / rings;
                // profil: taban genis (etek), govde yavas incelir; hafif karin
                float prof = Mathf.Lerp(1.18f, topR, Mathf.Pow(f, 0.8f)) + (k == 1 || k == 2 ? Range(rng, 0f, 0.08f) : 0f);
                float rr = radius * prof;
                var cpos = k == 0 ? b0 : basePos + axis * f + (k == 2 ? shear : (k > 2 ? shear * 0.6f : Vector3.zero));
                var r = new Vector3[sides];
                for (int j = 0; j < sides; j++)
                {
                    float ang = a0 + twist * k + j * Mathf.PI * 2f / sides + Range(rng, -0.25f, 0.25f);
                    var dirj = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                    var p = cpos + dirj * rr * Range(rng, 0.78f, 1.16f);
                    if (k > 0 && k < rings) p.y += Range(rng, -0.05f, 0.05f) * height;
                    if (k == rings) p.y += Vector3.Dot(p - cpos, cutV) * Mathf.Tan(cutAng);   // egik kirik yuz
                    r[j] = p;
                }
                rs.Add(r);
            }
            float baseY = basePos.y;
            var topC = Vector3.zero; foreach (var q in rs[rings]) topC += q; topC /= sides;
            for (int k = 0; k < rs.Count - 1; k++)
            for (int j = 0; j < sides; j++)
            {
                int j1 = (j + 1) % sides;
                float sh = Range(rng, 0.72f, 1.15f);
                SpireTri(v, nr, col, uv, tri, rs[k][j], rs[k][j1], rs[k + 1][j1], b0, topC, sh, baseY, 0f);
                SpireTri(v, nr, col, uv, tri, rs[k][j], rs[k + 1][j1], rs[k + 1][j], b0, topC, sh * Range(rng, 0.95f, 1.05f), baseY, 0f);
            }
            // tepe: kirik yuzun ortasi biraz kabarik (kut), blokta karli
            var top = rs[rings];
            var tc = topC + Vector3.up * height * (blocky ? Range(rng, 0.01f, 0.05f) : Range(rng, 0.03f, 0.09f));
            for (int j = 0; j < sides; j++) SpireTri(v, nr, col, uv, tri, top[j], top[(j + 1) % sides], tc, b0, topC, blocky ? 1f : Range(rng, 0.95f, 1.1f), baseY, blocky ? 1f : 0f);
            if (height > 0.12f) caps.Add(new SpireCap { a = basePos, b = tc, r = radius * 0.85f });
        }

        static Mesh SpireClusterMesh(int seed, bool serac, string name, List<SpireCap> caps)
        {
            var rng = new System.Random(seed);
            var v = new List<Vector3>(); var nr = new List<Vector3>(); var col = new List<Color>(); var uv = new List<Vector2>(); var tri = new List<int>();
            // az sayida, kalin kutleler: ana kule + 2-4 yandas (disa egik) + tabanda 1-3 dusmus blok
            int n = serac ? rng.Next(3, 6) : rng.Next(3, 6);
            for (int i = 0; i < n; i++)
            {
                float d = i == 0 ? 0f : Range(rng, 0.22f, serac ? 0.6f : 0.5f);
                float ang = Range(rng, 0f, 6.283f);
                var off = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * d;
                float hgt = i == 0 ? 1f : Range(rng, 0.35f, 0.8f) * (1f - d * 0.5f);
                // kumenin disina dogru egilen kutleler (bazilari belirgin egik)
                float lk = rng.NextDouble() < 0.35 ? Range(rng, 0.15f, 0.28f) : Range(rng, 0.03f, 0.12f);
                var lean = off.normalized * lk * (d > 0f ? 1f : 0f) + new Vector3(Range(rng, -0.07f, 0.07f), 0f, Range(rng, -0.07f, 0.07f));
                float rad = serac ? hgt * Range(rng, 0.38f, 0.55f) : hgt * Range(rng, 0.26f, 0.38f);
                AddSpire(v, nr, col, uv, tri, caps, rng, off, hgt, rad, lean, serac);
            }
            int chunks = rng.Next(1, 4);
            for (int i = 0; i < chunks; i++)
            {
                float ang = Range(rng, 0f, 6.283f);
                var off = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * Range(rng, 0.45f, 0.8f);
                float hgt = Range(rng, 0.1f, 0.2f);
                var lean = new Vector3(Range(rng, -0.3f, 0.3f), 0f, Range(rng, -0.3f, 0.3f));
                AddSpire(v, nr, col, uv, tri, caps, rng, off, hgt, hgt * Range(rng, 1.1f, 1.6f), lean, true);
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(v); mesh.SetNormals(nr); mesh.SetColors(col); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        static GameObject PlaceSpire(Transform parent, int kind, Vector3 pos, float height, System.Random rng)
        {
            var mesh = _spireMeshes[kind];
            var go = new GameObject(kind < 3 ? "Serak" : "Buz Sivrisi");
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(Range(rng, -4f, 4f), Range(rng, 0f, 360f), Range(rng, -4f, 4f));
            go.transform.localScale = Vector3.one * height;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = SpireMat();
            // carpisma: her sivri icin dik kapsul (kucukler haric)
            foreach (var c in _spireCaps[kind])
            {
                if ((c.b - c.a).magnitude * height < 0.8f) continue;
                if (Mathf.Max(c.a.y, c.b.y) * height + c.r * height < 0.45f) continue;   // bugs: zemine gomulu alcak blok (ustunden gecilir)
                var cc = go.AddComponent<CapsuleCollider>();
                cc.direction = 1;
                cc.center = new Vector3((c.a.x + c.b.x) * 0.5f, (c.a.y + c.b.y) * 0.5f, (c.a.z + c.b.z) * 0.5f);
                cc.height = Mathf.Max(c.b.y - c.a.y, c.r * 2f);
                cc.radius = c.r;
            }
            go.isStatic = true;
            return go;
        }

        /// <summary>
        /// Adanin geri kalanina dokunmadan yalniz buz sivrilerini yeniden uretir (bugs, round12): yeni kalin / kirik tepeli
        /// kume meshleri yazilir, sahnedeki "Buz Sivrileri" cocuklari ayni yerde yeniden kurulur. Kucuk (&lt;2.6 m) kristal
        /// igneler cogunlukla kaldirilir; kalan kristal kuleler kalinlastigi icin ~%25 alcaltilir. Sonra sahneyi kaydedin.
        /// </summary>
        [MenuItem("Primal/Faz 0/Buz Sivrilerini Yenile (yalniz buz)")]
        public static void RebuildIceSpikesOnly()
        {
            var spGo = GameObject.Find("Buz Sivrileri");
            if (spGo == null) { Debug.LogWarning("[Primal] 'Buz Sivrileri' bulunamadi"); return; }
            var sp = spGo.transform;
            _previewBuild = false;
            const int kinds = 8;
            _spireMeshes = new Mesh[kinds];
            _spireCaps = new List<SpireCap>[kinds];
            for (int i = 0; i < kinds; i++)
            {
                _spireCaps[i] = new List<SpireCap>();
                _spireMeshes[i] = SpireClusterMesh(Seed + 900 + i * 31, i < 3, "IceSpire_" + i, _spireCaps[i]);
                SaveMesh(_spireMeshes[i], "IceSpire_" + i);
            }
            _spireMat = null;
            var rng = new System.Random(Seed + 4242);
            var olds = new List<Transform>();
            foreach (Transform c in sp) olds.Add(c);
            int removed = 0, made = 0;
            foreach (var o in olds)
            {
                bool serac = o.name == "Serak";
                float h = o.localScale.y;
                Vector3 pos = o.position;
                Object.DestroyImmediate(o.gameObject);
                if (!serac && h < 2.6f && rng.NextDouble() < 0.75) { removed++; continue; }
                float nh = serac ? h : Mathf.Max(2.2f, h * 0.75f);
                int kind = serac ? rng.Next(0, 3) : rng.Next(3, kinds);
                // eski taban derinligi korunur; alcalan kule icin taban biraz yukari
                pos.y += (h - nh) * 0.04f;
                PlaceSpire(sp, kind, pos, nh, rng);
                made++;
            }
            AssetDatabase.SaveAssets();
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(spGo.scene);
            Debug.Log("[Primal] Buz sivrileri yenilendi: " + made + " kume, " + removed + " ufak igne kaldirildi");
        }

        /// <summary>
        /// Round 14 (world): yalniz cimeni yeniden uretir (tum cimen / cicek / pamuk otu tabani render edilen arazi ucgenine oturur,
        /// egimde biraz gomulu) ve havada kalan calilari / otlari / kayalari zemine indirir. Sonra sahneyi kaydedin.
        /// </summary>
        [MenuItem("Primal/Faz 0/Cimenleri Yenile (yalniz cimen + yer hizasi)")]
        public static void RebuildGrassOnly()
        {
            PrepareForPreview();
            var rootGo = GameObject.Find(RootName);
            if (rootGo == null) { Debug.LogWarning("[Primal] ada koku bulunamadi"); return; }
            Material mat = null;
            var old = rootGo.transform.Find("Cimenler");
            if (old != null)
            {
                var mr = old.GetComponentInChildren<MeshRenderer>();
                if (mr != null) mat = mr.sharedMaterial;
                Object.DestroyImmediate(old.gameObject);
            }
            if (mat == null) mat = GetMat("M_IslandGrass", SetupGrassMat);
            _previewBuild = false; _useRegion = false; _gridH = null;
            AssetDatabase.StartAssetEditing();
            try { BuildGrass(rootGo.transform, mat, new System.Random(Seed + 5)); }
            finally { AssetDatabase.StopAssetEditing(); AssetDatabase.SaveAssets(); }
            int moved = RegroundPlants(rootGo.transform);
            EditorSceneManager.MarkSceneDirty(rootGo.scene);
            Debug.Log("[Primal] Cimen yenilendi; " + moved + " bitki/kaya zemine indirildi");
        }

        /// <summary>Bitki ortusu (calı, eğrelti, at kuyrugu, mantar) ve kayalarin dibi render zeminden yukarida ise indirir.</summary>
        static int RegroundPlants(Transform root)
        {
            EnsureGrid();
            int moved = 0;
            foreach (var grp in new[] { "Bitki Ortusu", "Kayalar" })
            {
                var t = root.Find(grp);
                if (t == null) continue;
                bool rock = grp == "Kayalar";
                float tol = rock ? 0.1f : 0.08f, want = rock ? -0.3f : -0.12f;
                foreach (Transform c in t)
                {
                    var pos = c.position;
                    float g = RenderedHeight(pos.x, pos.z);
                    if (pos.y - g > tol) { pos.y = g + want; c.position = pos; moved++; }
                }
            }
            return moved;
        }

        /// <summary>
        /// Round 14 (world): yalniz dag bolgesindeki arazi parcalarini yeni (yuvarlak, kirik) dag sekliyle yeniden uretir; ustundeki
        /// agac / kaya / buz / bitki eski ile yeni yukseklik farki kadar kaydirilir. Sonra "Cimenleri Yenile" ve sahneyi kaydedin.
        /// Yedek: eski parca meshleri Captures/agents/world14/backup/chunks/ altina kopyalanir.
        /// </summary>
        [MenuItem("Primal/Faz 0/Daglari Yenile (yalniz dag arazisi)")]
        public static string RebuildMountainsOnly()
        {
            PrepareForPreview();
            var rootGo = GameObject.Find(RootName);
            if (rootGo == null) return "ada koku yok";
            _previewBuild = false; _useRegion = false; _gridH = null;
            var arazi = rootGo.transform.Find("Arazi");
            int chunks = Cells / ChunkCells;
            float span = ChunkCells * Cell;
            // aday bolgeler (iki dag + pay)
            var boxes = new[] { new Rect(-Half, -Half, 2f * Half, 2f * Half) };
            var changed = new List<int>();
            System.IO.Directory.CreateDirectory("Captures/agents/world14/backup/chunks");
            var dirty = new List<Rect>();
            AssetDatabase.StartAssetEditing();
            try
            {
                for (int cz = 0; cz < chunks; cz++)
                for (int cx = 0; cx < chunks; cx++)
                {
                    float ox = -Half + cx * span, oz = -Half + cz * span;
                    var r = new Rect(ox, oz, span, span);
                    bool cand = false;
                    foreach (var bx in boxes) if (bx.Overlaps(r)) cand = true;
                    if (!cand) continue;
                    float maxD = 0f;
                    for (int iz = 0; iz <= ChunkCells; iz++)
                    for (int ix = 0; ix <= ChunkCells; ix++)
                    {
                        float x = ox + ix * Cell, z = oz + iz * Cell;
                        KnobV2 = true; float hn = Height(x, z);
                        KnobV2 = false; float ho = Height(x, z);
                        maxD = Mathf.Max(maxD, Mathf.Abs(hn - ho));
                    }
                    KnobV2 = true;
                    if (maxD < 0.01f) continue;
                    int idx = cz * chunks + cx;
                    var go = arazi.Find("Arazi " + cx + "_" + cz);
                    if (go == null) continue;
                    string path = $"{MeshFolder}/IslandChunk_{idx}.asset";
                    if (System.IO.File.Exists(path)) System.IO.File.Copy(path, "Captures/agents/world14/backup/chunks/IslandChunk_" + idx + ".asset", true);
                    var mesh = TerrainChunkMesh(cx, cz, "IslandChunk_" + idx);
                    SaveMesh(mesh, "IslandChunk_" + idx);
                    go.GetComponent<MeshFilter>().sharedMesh = mesh;
                    var mc = go.GetComponent<MeshCollider>();
                    mc.sharedMesh = null; mc.sharedMesh = mesh;
                    changed.Add(idx); dirty.Add(r);
                }
            }
            finally { AssetDatabase.StopAssetEditing(); AssetDatabase.SaveAssets(); }
            KnobV2 = true;
            // ustundekiler: delta kadar kaydir
            int moved = 0;
            foreach (var grp in new[] { "Simgeler", "Buz", "Agaclar", "Bitki Ortusu", "Kayalar" })
            {
                var t = rootGo.transform.Find(grp);
                if (t != null) moved += ShiftByDelta(t, dirty, 0);
            }
            EditorSceneManager.MarkSceneDirty(rootGo.scene);
            _gridH = null;
            return "dag parcalari: " + changed.Count + ", kaydirilan nesne: " + moved;
        }

        // ==================================================================
        // Round 15: onizleme (ayar denemesi) + arazi yeniden uretimi (yalniz degisen parcalar)

        static readonly List<GameObject> _pvObjs = new List<GameObject>();
        static readonly List<MeshRenderer> _pvHidden = new List<MeshRenderer>();

        /// <summary>Alandaki arazi parcalarini mevcut ayarlarla gecici (kaydedilmeyen) meshlerle degistirir. PreviewTerrainEnd ile geri al.</summary>
        public static string PreviewTerrainBegin(Rect area)
        {
            PreviewTerrainEnd();
            PrepareWorld();
            var rootGo = GameObject.Find(RootName);
            var arazi = rootGo.transform.Find("Arazi");
            int chunks = Cells / ChunkCells; float span = ChunkCells * Cell;
            int cnt = 0, fine = 0;
            _previewBuild = true;
            try
            {
                for (int cz = 0; cz < chunks; cz++)
                for (int cx = 0; cx < chunks; cx++)
                {
                    var r = new Rect(-Half + cx * span, -Half + cz * span, span, span);
                    if (!r.Overlaps(area)) continue;
                    var old = arazi.Find("Arazi " + cx + "_" + cz);
                    if (old == null) continue;
                    var omr = old.GetComponent<MeshRenderer>();
                    var go = new GameObject("_pvTerrain") { hideFlags = HideFlags.HideAndDontSave };
                    go.transform.position = old.position;
                    go.AddComponent<MeshFilter>().sharedMesh = TerrainChunkMesh(cx, cz, "pv");
                    go.AddComponent<MeshRenderer>().sharedMaterial = omr.sharedMaterial;
                    go.layer = old.gameObject.layer;
                    _pvObjs.Add(go);
                    if (omr.enabled) { omr.enabled = false; _pvHidden.Add(omr); }
                    cnt++; if (IsRefined(cx, cz)) fine++;
                }
            }
            finally { _previewBuild = false; }
            return "preview chunks=" + cnt + " fine=" + fine;
        }

        public static void PreviewTerrainEnd()
        {
            foreach (var g in _pvObjs) if (g != null) { var mf = g.GetComponent<MeshFilter>(); if (mf != null && mf.sharedMesh != null) Object.DestroyImmediate(mf.sharedMesh); Object.DestroyImmediate(g); }
            _pvObjs.Clear();
            foreach (var r in _pvHidden) if (r != null) r.enabled = true;
            _pvHidden.Clear();
        }

        public static string RefineStats()
        {
            PrepareForPreview(); TerraceW(0f, 0f);
            int c = 0; foreach (var b in _refine) if (b) c++;
            return "refined chunks=" + c + "/" + _refine.Length;
        }

        static float RayCol(MeshCollider mc, float x, float z, out bool ok)
        {
            ok = false;
            if (mc == null) return 0f;
            if (mc.Raycast(new Ray(new Vector3(x, 900f, z), Vector3.down), out RaycastHit hit, 2000f)) { ok = true; return hit.point.y; }
            return 0f;
        }

        /// <summary>
        /// Round 15 (world): arazi parcalarini guncel Height ile (kaya basamaklari + yuvarlak sirt) yeniden uretir; yalniz degisen parcalar.
        /// Ustundeki nesneler (simge, buz, agac, bitki, kaya, sahnedeki hayvanlar) eski / yeni render zemini farki kadar kaydirilir,
        /// hayvan izleri ve istenirse cimen yeniden kurulur. Eski parca meshleri backupDir altina kopyalanir.
        /// </summary>
        /// <summary>Round 15c: yukseklik degismese de yeniden uretilecek parcalar (bayat vertex rengi).</summary>
        public static HashSet<int> ForceChunks;

        /// <summary>Round 15c: vertex rengi guncel GroundColor'dan cok farkli parcalari bulur (eski gol / nehir rengi kalmis).</summary>
        public static string FindStaleChunks(float thr, float frac)
        {
            PrepareForPreview();
            var rootGo = GameObject.Find(RootName); var arazi = rootGo.transform.Find("Arazi");
            int chunks = Cells / ChunkCells; float span = ChunkCells * Cell;
            ForceChunks = new HashSet<int>();
            var sb = new System.Text.StringBuilder();
            for (int cz = 0; cz < chunks; cz++)
            for (int cx = 0; cx < chunks; cx++)
            {
                var go = arazi.Find("Arazi " + cx + "_" + cz); if (go == null) continue;
                var m = go.GetComponent<MeshFilter>().sharedMesh; if (m == null) continue;
                var v = m.vertices; var nr = m.normals; var col = m.colors;
                float ox = -Half + cx * span, oz = -Half + cz * span;
                int n = 0, bad = 0;
                for (int i = 0; i < v.Length; i += 41)
                {
                    float x = ox + v[i].x, z = oz + v[i].z;
                    if (v[i].y < 0.6f) continue;
                    if (TerraceW(x, z) > 0.01f) continue;
                    GroundLayers(x, z, v[i].y, nr[i], out var c, out var over, out float gr);
                    n++;
                    if (Mathf.Abs(c.r - col[i].r) + Mathf.Abs(c.g - col[i].g) + Mathf.Abs(c.b - col[i].b) > thr) bad++;
                }
                if (n > 0 && bad > frac * n) { ForceChunks.Add(cz * chunks + cx); sb.Append(cx + "_" + cz + " " + bad + "/" + n + "  "); }
            }
            return "stale=" + ForceChunks.Count + " " + sb;
        }

        /// <summary>Round 15c r2: ust katman (kar) agirligi guncel GroundLayers'tan farkli parcalari ForceChunks'a ekler.</summary>
        public static string FindLayerStaleChunks(float thr, float frac)
        {
            PrepareForPreview();
            var rootGo = GameObject.Find(RootName); var arazi = rootGo.transform.Find("Arazi");
            int chunks = Cells / ChunkCells; float span = ChunkCells * Cell;
            if (ForceChunks == null) ForceChunks = new HashSet<int>();
            var sb = new System.Text.StringBuilder(); int cnt = 0;
            var uv1 = new List<Vector4>();
            for (int cz = 0; cz < chunks; cz++)
            for (int cx = 0; cx < chunks; cx++)
            {
                var go = arazi.Find("Arazi " + cx + "_" + cz); if (go == null) continue;
                var m = go.GetComponent<MeshFilter>().sharedMesh; if (m == null) continue;
                var v = m.vertices; var nr = m.normals; m.GetUVs(1, uv1);
                if (uv1.Count != v.Length) continue;
                float ox = -Half + cx * span, oz = -Half + cz * span;
                int n = 0, bad = 0;
                for (int i = 0; i < v.Length; i += 23)
                {
                    float x = ox + v[i].x, z = oz + v[i].z;
                    if (v[i].y < 0.6f) continue;
                    if (GetBiome(x, z, v[i].y).tundra <= 0.001f) continue;
                    GroundLayers(x, z, v[i].y, nr[i], out var c, out var over, out float gr);
                    n++;
                    if (Mathf.Abs(over.a - uv1[i].w) > thr) bad++;
                }
                if (n > 0 && bad > frac * n) { ForceChunks.Add(cz * chunks + cx); cnt++; sb.Append(cx + "_" + cz + " " + bad + "/" + n + "  "); }
            }
            return "layerStale=" + cnt + " " + sb;
        }

        /// <summary>Round 15c r2: dik (> ~60 derece) yuzlere yapismis / havada duran kucuk kaya ve buz parcalarini siler.</summary>
        public static string RemoveSteepProps(bool apply)
        {
            var rootGo = GameObject.Find(RootName); if (rootGo == null) return "ada koku yok";
            int removed = 0; var sb = new System.Text.StringBuilder();
            var kill = new List<GameObject>();
            foreach (var grp in new[] { "Buz", "Kayalar" })
            {
                var t = rootGo.transform.Find(grp); if (t == null) continue;
                foreach (Transform c in t)
                {
                    if (c.GetComponent<MeshFilter>() != null && c.name != "Buz") continue;   // buzul dili vb. tek parca mesh
                    var r = c.GetComponentInChildren<Renderer>(); if (r == null) continue;
                    var bnd = r.bounds; if (bnd.size.x > 4.5f || bnd.size.z > 4.5f) continue;
                    var p = c.position;
                    // cevredeki 4 nokta + merkez: en dik zemin normali
                    float minY = 1f;
                    float rr = Mathf.Max(0.8f, bnd.extents.x);
                    for (int k = 0; k < 5; k++)
                    {
                        float dx = k == 1 ? rr : k == 2 ? -rr : 0f, dz = k == 3 ? rr : k == 4 ? -rr : 0f;
                        RaycastHit hit;
                        if (Physics.Raycast(new Vector3(p.x + dx, p.y + 6f, p.z + dz), Vector3.down, out hit, 14f, 1 << 6)) minY = Mathf.Min(minY, hit.normal.y);
                    }
                    if (minY < 0.5f) { kill.Add(c.gameObject); if (sb.Length < 1500) sb.Append(c.name).Append(' ').Append(p.ToString("F0")).Append(' '); }
                }
            }
            if (apply) foreach (var g in kill) { Undo.DestroyObjectImmediate(g); removed++; }
            return (apply ? "removed=" : "would remove=") + kill.Count + " " + sb;
        }

        public static string RebuildTerrainV3(bool grass, string backupDir) => RebuildTerrainV3(grass, backupDir, 0, 1 << 20, true);

        /// <summary>Parca indeksi [from, to) araligi; uzun suren yeniden uretimi parcalara bolmek icin. trails: sonda hayvan izleri.</summary>
        public static string RebuildTerrainV3(bool grass, string backupDir, int from, int to, bool trails)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            if (_terrW == null || !_pathsReady) PrepareWorld();
            var rootGo = GameObject.Find(RootName);
            if (rootGo == null) return "ada koku yok";
            _previewBuild = false; _useRegion = false;
            var arazi = rootGo.transform.Find("Arazi");
            int chunks = Cells / ChunkCells; float span = ChunkCells * Cell;
            var cols = new MeshCollider[chunks * chunks];
            var gos = new Transform[chunks * chunks];
            var newHs = new Dictionary<int, float[]>();
            var rfs = new Dictionary<int, int>();
            var dirty = new List<Rect>();
            for (int cz = 0; cz < chunks; cz++)
            for (int cx = 0; cx < chunks; cx++)
            {
                int idx = cz * chunks + cx;
                var go = arazi.Find("Arazi " + cx + "_" + cz);
                if (go == null) continue;
                gos[idx] = go; cols[idx] = go.GetComponent<MeshCollider>();
                if (idx < from || idx >= to) continue;
                var hs = ChunkHeights(cx, cz, out int rf);
                var om = go.GetComponent<MeshFilter>().sharedMesh;
                bool ch = om == null || om.vertexCount != hs.Length || (ForceChunks != null && ForceChunks.Contains(idx));
                if (!ch)
                {
                    var ov = om.vertices;
                    for (int i = 0; i < ov.Length && !ch; i++) if (Mathf.Abs(ov[i].y - hs[i]) > 0.01f) ch = true;
                }
                if (!ch) continue;
                newHs[idx] = hs; rfs[idx] = rf;
                dirty.Add(new Rect(-Half + cx * span, -Half + cz * span, span, span));
            }
            System.Func<float, float, int> chunkOf = (x, z) =>
            {
                int cx = Mathf.FloorToInt((x + Half) / span), cz = Mathf.FloorToInt((z + Half) / span);
                if (cx < 0 || cz < 0 || cx >= chunks || cz >= chunks) return -1;
                return cz * chunks + cx;
            };
            // kaydirilacak birimler: grup cocuklari + sahne kokundeki zemin ustu nesneler
            var units = new List<Transform>();
            foreach (var grp in new[] { "Simgeler", "Buz", "Agaclar", "Bitki Ortusu", "Kayalar" })
            {
                var t = rootGo.transform.Find(grp);
                if (t != null) foreach (Transform c in t) units.Add(c);
            }
            foreach (var g in rootGo.scene.GetRootGameObjects())
            {
                if (g == rootGo || g.GetComponent<Light>() != null || g.GetComponent<Volume>() != null) continue;
                units.Add(g.transform);
            }
            var oldG = new List<float>(); var unitsIn = new List<Transform>();
            foreach (var u in units)
            {
                var p = u.position;
                int ci = chunkOf(p.x, p.z);
                if (ci < 0 || !newHs.ContainsKey(ci)) continue;
                float g = RayCol(cols[ci], p.x, p.z, out bool ok);
                if (!ok || p.y - g > 4f || p.y - g < -3f) continue;
                unitsIn.Add(u); oldG.Add(g);
            }
            // yedek + yeni meshler
            if (!string.IsNullOrEmpty(backupDir)) System.IO.Directory.CreateDirectory(backupDir);
            int fine = 0;
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var kv in newHs)
                {
                    int idx = kv.Key, cx = idx % chunks, cz = idx / chunks, rf = rfs[idx];
                    string path = $"{MeshFolder}/IslandChunk_{idx}.asset";
                    if (!string.IsNullOrEmpty(backupDir) && System.IO.File.Exists(path)) System.IO.File.Copy(path, backupDir + "/IslandChunk_" + idx + ".asset", true);
                    var mesh = TerrainMesh(-Half + cx * span, -Half + cz * span, ChunkCells * rf, Cell / rf, "IslandChunk_" + idx, kv.Value);
                    SaveMesh(mesh, "IslandChunk_" + idx);
                    gos[idx].GetComponent<MeshFilter>().sharedMesh = mesh;
                    var mc = cols[idx]; mc.sharedMesh = null; mc.sharedMesh = mesh;
                    if (rf > 1) fine++;
                }
            }
            finally { AssetDatabase.StopAssetEditing(); AssetDatabase.SaveAssets(); }
            long tMesh = sw.ElapsedMilliseconds;
            int moved = 0; float maxMove = 0f;
            for (int i = 0; i < unitsIn.Count; i++)
            {
                var u = unitsIn[i]; var p = u.position;
                int ci = chunkOf(p.x, p.z);
                float g = RayCol(cols[ci], p.x, p.z, out bool ok);
                if (!ok) continue;
                float d = g - oldG[i];
                if (Mathf.Abs(d) < 0.02f) continue;
                p.y += d; u.position = p; moved++; maxMove = Mathf.Max(maxMove, Mathf.Abs(d));
            }
            // hayvan izleri: yeni zemine gore yeniden
            _gridH = null; _fineH.Clear();
            var oldTr = trails ? rootGo.transform.Find("Hayvan Izleri") : null;
            if (oldTr != null) EnsureGrid();
            if (oldTr != null)
            {
                int sib = oldTr.GetSiblingIndex();
                Object.DestroyImmediate(oldTr.gameObject);
                AssetDatabase.StartAssetEditing();
                try { BuildTrails(rootGo.transform, TrailMat()); }
                finally { AssetDatabase.StopAssetEditing(); }
                var nt = rootGo.transform.Find("Hayvan Izleri"); if (nt != null) nt.SetSiblingIndex(sib);
            }
            string gr = "";
            if (grass) { RebuildGrassOnly(); gr = " cimen yenilendi"; }
            EditorSceneManager.MarkSceneDirty(rootGo.scene);
            return "degisen parca=" + newHs.Count + " (ince " + fine + ") kaydirilan=" + moved + " max=" + maxMove.ToString("F2") + " mesh ms=" + tMesh + " toplam ms=" + sw.ElapsedMilliseconds + gr;
        }

        static int ShiftByDelta(Transform t, List<Rect> dirty, int depth)
        {
            int moved = 0;
            foreach (Transform c in t)
            {
                var p = c.position;
                bool inDirty = false;
                foreach (var r in dirty) if (r.Contains(new Vector2(p.x, p.z))) { inDirty = true; break; }
                bool leaf = c.GetComponent<MeshFilter>() != null || c.childCount == 0 || depth >= 2;
                if (!leaf && c.GetComponent<MeshFilter>() == null)
                {
                    moved += ShiftByDelta(c, dirty, depth + 1);
                    continue;
                }
                if (!inDirty) continue;
                KnobV2 = true; float hn = Height(p.x, p.z);
                KnobV2 = false; float ho = Height(p.x, p.z);
                KnobV2 = true;
                float d = hn - ho;
                if (Mathf.Abs(d) < 0.02f) continue;
                p.y += d; c.position = p; moved++;
            }
            return moved;
        }

        /// <summary>Izgara dugumlerinde sivri tepe sayimi: dugum, 8 komsusunun hepsinden yuksek ve komsu ortalamasindan en az thr m yuksek.</summary>
        public static string AuditSpikes(float thr, float maxH)
        {
            PrepareForPreview(); _gridH = null; EnsureGrid();
            int n = Cells + 1, cnt = 0, hi = 0; var sb = new System.Text.StringBuilder(); float best = 0;
            for (int iz = 1; iz < n - 1; iz++)
            for (int ix = 1; ix < n - 1; ix++)
            {
                float h = _gridH[iz * n + ix];
                if (h < 1f || h > maxH) continue;
                float sum = 0f, mx = -999f; bool top = true;
                for (int dz = -1; dz <= 1 && top; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dz == 0) continue;
                    float o = _gridH[(iz + dz) * n + ix + dx];
                    if (o >= h) { top = false; break; }
                    sum += o; if (o > mx) mx = o;
                }
                if (!top) continue;
                float pr = h - mx;   // en yuksek komsudan fark: kiyi/ucurum kosesi degil, tek vertex tepe
                if (pr < thr) continue;
                cnt++; if (pr > 2f * thr) hi++;
                if (pr > best) { best = pr; sb.Clear(); sb.Append("worst at " + (-Half + ix * Cell).ToString("F0") + "," + (-Half + iz * Cell).ToString("F0") + " h=" + h.ToString("F1") + " prom=" + pr.ToString("F2")); }
            }
            _gridH = null;
            return "spikes(prom>" + thr + ", h<" + maxH + ")=" + cnt + " (>2x:" + hi + ") " + sb;
        }

        static bool SpireSiteOk(Vector2 p, float rad, SpatialHash occ, bool allowWater)
        {
            if (!InRegion(p)) return false;
            if (PathDist(p.x, p.y) < rad + 4f) return false;                     // patikalari kapatma
            foreach (var w in _waterPts)                                         // icme noktalarina erisim acik
                if ((new Vector2(w.x, w.z) - p).sqrMagnitude < (rad + 14f) * (rad + 14f)) return false;
            foreach (var a in _anchors)
                if ((new Vector2(a.x, a.z) - p).sqrMagnitude < (rad + 8f) * (rad + 8f)) return false;
            if (RiverQuery(p.x, p.y, out var rq) && rq.d < rq.hw + rad + 4f) return false;
            float h = Height(p.x, p.y);
            if (!allowWater && (h < 0.15f || InLake(p.x, p.y, h, 0.3f))) return false;
            if (occ.Blocked(p, rad + 1.5f)) return false;
            return true;
        }

        static void BuildIceSpikes(Transform parent, SpatialHash occ, System.Random rng)
        {
            const int kinds = 8;   // 0..2 serak (kesik, karli bloklar), 3..7 kristal kuleler
            _spireMeshes = new Mesh[kinds];
            _spireCaps = new List<SpireCap>[kinds];
            for (int i = 0; i < kinds; i++)
            {
                _spireCaps[i] = new List<SpireCap>();
                _spireMeshes[i] = SpireClusterMesh(Seed + 900 + i * 31, i < 3, "IceSpire_" + i, _spireCaps[i]);
                SaveMesh(_spireMeshes[i], "IceSpire_" + i);
            }
            var sp = new GameObject("Buz Sivrileri").transform;
            sp.SetParent(parent, false);
            int nGl = 0, nEdge = 0, nCoast = 0, nLake = 0, nSea = 0;

            // 1) buzul ustu: catlak bantlarinda ve burna dogru seraklar + kristal kuleler
            for (int i = 0; i < 1500 && nGl < 22; i++)
            {
                float tt = Mathf.Lerp(0.3f, 0.97f, Mathf.Pow((float)rng.NextDouble(), 0.6f));
                var A = GlacierA * S; var B = GlacierB * S;
                var axis = (B - A); var perp = new Vector2(-axis.y, axis.x).normalized;
                var p = A + axis * tt + perp * Range(rng, -0.8f, 0.8f) * Mathf.Lerp(14f, 10f, tt) * S;
                if (!InRegion(p)) continue;
                float th = GlacierThickness(p.x, p.y);
                if (th < 2.5f || occ.Blocked(p, 3f)) continue;
                bool serac = rng.NextDouble() < 0.55;
                float hgt = serac ? Range(rng, 2.5f, 7f) : Range(rng, 2.5f, 8f) * Mathf.Lerp(0.75f, 1.15f, tt);   // bugs: kalin kutleler, daha alcak
                float y = Height(p.x, p.y) + th - hgt * 0.04f;
                PlaceSpire(sp, serac ? rng.Next(0, 3) : rng.Next(3, kinds), new Vector3(p.x, y, p.y), hgt, rng);
                occ.Add(p, hgt * (serac ? 0.4f : 0.25f));
                nGl++;
            }
            // 2) buzul kenari ve burnu: zeminden yukselen kristal kuleler (buyuk 6-15 m burun onunde)
            for (int i = 0; i < 2500 && nEdge < 12; i++)
            {
                var A = GlacierA * S; var B = GlacierB * S;
                float tt = Range(rng, 0.15f, 1.15f);
                var axis = (B - A); var perp = new Vector2(-axis.y, axis.x).normalized;
                float sideQ = Range(rng, 0.95f, 1.7f) * (rng.NextDouble() < 0.5 ? -1f : 1f);
                var p = A + axis * Mathf.Min(tt, 1f) + perp * sideQ * Mathf.Lerp(14f, 10f, Mathf.Min(tt, 1f)) * S
                        + axis.normalized * Mathf.Max(0f, tt - 1f) * 40f;
                if (GlacierThickness(p.x, p.y) > 0f) continue;
                float rad = 3f;
                if (!SpireSiteOk(p, rad, occ, false)) continue;
                float slope = Slope(p.x, p.y);
                if (slope > 0.45f) continue;
                float hgt = tt > 0.85f ? Range(rng, 4f, 11f) : Range(rng, 2.5f, 6f);
                PlaceSpire(sp, rng.Next(3, kinds), new Vector3(p.x, Height(p.x, p.y) - hgt * 0.03f, p.y), hgt, rng);
                occ.Add(p, hgt * 0.25f + 1f);
                nEdge++;
            }
            // 3) donmus kuzey kiyisi: kiyi seridinde ve sig suda buz kuleleri (kuzeye dogru sik)
            for (int i = 0; i < 30000 && nCoast < 16; i++)
            {
                var p = SampleIsland(rng, 40f);
                float tb = TundraBand(p.x / S, p.y / S);
                if (tb < 0.8f) continue;
                float h = Height(p.x, p.y);
                if (h < -2.5f || h > 3.5f) continue;
                if (Smooth(0.07f, 0.0f, LandMask(p.x, p.y)) < 0.3f) continue;
                if (!SpireSiteOk(p, 3f, occ, true)) continue;
                if (h > 0.15f && Slope(p.x, p.y) > 0.4f) continue;
                float hgt = rng.NextDouble() < 0.25 ? Range(rng, 5f, 10f) : Range(rng, 2.5f, 5.5f);
                PlaceSpire(sp, rng.NextDouble() < 0.25 ? rng.Next(0, 3) : rng.Next(3, kinds), new Vector3(p.x, h - hgt * 0.06f - (h < 0f ? 0.3f : 0f), p.y), hgt, rng);
                occ.Add(p, hgt * 0.25f + 1f);
                nCoast++;
            }
            // 4) buyuk donmus gollerin kiyisi: basinc sirtindan kalkan kucuk kristal kumeleri
            foreach (var l in _lakes)
            {
                if (l.kind != 1 || l.r < 14f) continue;
                int k = Mathf.RoundToInt(l.r / 40f);   // bugs: kar/gol cevresinde ufak igne kumeleri azaltildi
                for (int j = 0, tries = 0; j < k && tries < 40; tries++)
                {
                    float ang = Range(rng, 0f, Mathf.PI * 2f);
                    var p = l.c + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * LakeRadius(l, ang) * Range(rng, 0.97f, 1.08f);
                    if (!SpireSiteOk(p, 2f, occ, true)) continue;
                    float hgt = Range(rng, 1.8f, 3.2f);
                    PlaceSpire(sp, rng.Next(3, kinds), new Vector3(p.x, Mathf.Max(Height(p.x, p.y), l.level) - hgt * 0.05f, p.y), hgt, rng);
                    occ.Add(p, hgt * 0.3f + 1f);
                    j++; nLake++;
                }
            }
            // 5) paket buz koyu: buz levhalari arasindan yukselen sivri buz daglari
            {
                var bay = Bays[2];
                var bc = new Vector2(bay.x, bay.y) * S;
                float br = bay.z * S;
                for (int i = 0; i < 2000 && nSea < 9; i++)
                {
                    var p = bc + new Vector2(Range(rng, -1f, 1f), Range(rng, -1f, 1f)) * br;
                    if (!InRegion(p) || (p - bc).magnitude > br) continue;
                    float h = Height(p.x, p.y);
                    if (h > -3f || occ.Blocked(p, 10f)) continue;
                    float hgt = Range(rng, 6f, 12f);
                    PlaceSpire(sp, rng.Next(3, kinds), new Vector3(p.x, -hgt * 0.12f, p.y), hgt, rng);
                    occ.Add(p, hgt * 0.4f);
                    nSea++;
                }
            }
            Debug.Log("[Primal] Buz sivrileri: buzul " + nGl + ", kenar " + nEdge + ", kiyi " + nCoast + ", gol " + nLake + ", deniz " + nSea);
        }

        // ==================================================================
        // Bitki ortusu

        // onizleme: yalniz bir bolgede uret (_useRegion), mesh varligi yazilmaz (_previewBuild)
        static bool _useRegion;
        static Rect _region;
        static bool _previewBuild;

        static Vector2 SampleIsland(System.Random rng, float pad)
        {
            if (_useRegion) return new Vector2(Range(rng, _region.xMin, _region.xMax), Range(rng, _region.yMin, _region.yMax));
            return new Vector2(Range(rng, -LandExtent - pad, LandExtent + pad), Range(rng, -LandExtent - pad, LandExtent + pad));
        }

        /// <summary>Bolgesel onizlemede deneme/adet sayilari alan oraninda kuculur (yogunluk ayni kalir).</summary>
        static int Budget(float n, float pad)
        {
            if (!_useRegion) return (int)n;
            float full = (2f * (LandExtent + pad)) * (2f * (LandExtent + pad));
            return Mathf.Max(1, Mathf.CeilToInt(n * _region.width * _region.height / full));
        }

        static bool InRegion(Vector2 p) => !_useRegion || _region.Contains(p);

        /// <summary>Tundranin kuzeye dogru derinligi (0 = siniri, 1 = kuzey kiyisi): kar ve seyreklik icin.</summary>
        static float TundraDeep(float x, float z) => Smooth(150f, 250f, z / S + Fbm(x / S * 0.01f + 8f, z / S * 0.01f + 2f, 2) * 18f);

        static void BuildVegetation(Transform root, SpatialHash occ, System.Random rng)
        {
            var trees = new GameObject("Agaclar").transform; trees.SetParent(root);
            var under = new GameObject("Bitki Ortusu").transform; under.SetParent(root);
            var rocks = new GameObject("Kayalar").transform; rocks.SetParent(root);

            int nTree = 0, nUnder = 0, nRock = 0, nSnowy = 0;
            // Agaclar
            int treeTries = Budget(60000 * Area, 70f), treeMax = Budget(1500 * Dens, 70f);
            for (int i = 0; i < treeTries && nTree < treeMax; i++)
            {
                var p = SampleIsland(rng, 70f);
                float h = Height(p.x, p.y);
                if (h < 2.2f) continue;
                float slope = Slope(p.x, p.y);
                if (slope > 0.38f) continue;
                if (new Vector2(p.x - Spawn.x, p.y - Spawn.y).magnitude < 22f) continue;
                if (PathDist(p.x, p.y) < 2.4f) continue;   // izin ustune agac dikilmesin
                if (Blocked(p.x, p.y, h, 1.15f)) continue;
                var b = GetBiome(p.x, p.y, h);
                float density = 0.42f
                                + b.jungle * 0.45f + b.conifer * 0.5f + b.grove * 0.2f - b.dry * 0.28f;
                // ciplak cayir aciklik lekeleri
                float clearing = Mathf.PerlinNoise(p.x * 0.012f + 7f, p.y * 0.012f + 3f);
                density *= Smooth(0.28f, 0.48f, clearing);
                // col: neredeyse agacsiz; vahada sikas / agac egrelti kumesi
                density = Mathf.Lerp(density, 0.006f, Smooth(0.3f, 0.7f, b.bad));
                density = Mathf.Max(density, b.oasis * 0.6f);
                // tundra: acik bozkir; ignelier yalniz kucuk, kuytu topluluklar halinde (kuzeye dogru seyrelir)
                if (b.tundra > 0.01f)
                {
                    float grp = Mathf.PerlinNoise(p.x * 0.018f + 61f, p.y * 0.018f + 13f);
                    float deep = TundraDeep(p.x, p.y);
                    float td = 0.02f + 0.55f * Smooth(0.58f, 0.74f, grp) * (1f - deep * 0.75f);
                    td *= 1f - Smooth(40f, 60f, h);   // dag yamacinda agac yok
                    density = Mathf.Lerp(density, td, b.tundra);
                }
                if (rng.NextDouble() > density) continue;
                bool tundra = b.tundra > 0.5f;
                float spacing = tundra ? 4.2f : b.conifer > 0.5f ? 5.2f : 6.0f;
                if (occ.Blocked(p, spacing)) continue;

                string name;
                float radius = 0.35f, colH = 5f;
                float s = Range(rng, 0.85f, 1.3f);
                double roll = rng.NextDouble();
                if (tundra) { name = "Conifer_" + (1 + rng.Next(4)); radius = 0.4f; colH = 6f; s = Range(rng, 0.6f, 1.15f); }
                else if (b.conifer > 0.5f && roll < 0.85) { name = "Conifer_" + (1 + rng.Next(4)); radius = 0.4f; colH = 6f; }
                else if (b.jungle > 0.45f)
                {
                    if (roll < 0.55) { name = "TreeFern_" + (1 + rng.Next(3)); radius = 0.3f; colH = 4f; }
                    else if (roll < 0.75) { name = "Cycad_" + (1 + rng.Next(2)); radius = 0.45f; colH = 2f; }
                    else name = "Broadleaf_" + (1 + rng.Next(3));
                }
                else if (b.oasis > 0.35f) { name = roll < 0.55 ? "Cycad_" + (1 + rng.Next(2)) : "TreeFern_" + (1 + rng.Next(3)); radius = 0.4f; colH = 3f; }
                else if (b.bad > 0.5f) { name = "Cycad_" + (1 + rng.Next(2)); s = Range(rng, 0.6f, 0.9f); }
                else if (b.dry > 0.5f)
                {
                    // kuru bozkir: tek tuk genis tacli agac ve ardic
                    if (roll < 0.55) name = "Broadleaf_" + (1 + rng.Next(3));
                    else { name = "Conifer_" + (1 + rng.Next(4)); radius = 0.4f; colH = 6f; s = Range(rng, 0.7f, 1.05f); }
                }
                else
                {
                    if (roll < 0.45) name = "Broadleaf_" + (1 + rng.Next(3));
                    else if (roll < 0.8) { name = "Conifer_" + (1 + rng.Next(4)); radius = 0.4f; colH = 6f; }
                    else { name = "TreeFern_" + (1 + rng.Next(3)); radius = 0.3f; colH = 4f; }
                }
                var go = Place(name, trees, p, rng, s, 0.25f);
                if (go == null) continue;
                AddCapsule(go, radius, colH);
                float tsn = TreeSnow(p.x, p.y, h, b);
                if (tsn > 0.05f) { ApplySnow(go, tsn); nSnowy++; }
                occ.Add(p, spacing * 0.55f);
                nTree++;
            }

            // Lagun kiyisi: dev at kuyruklari
            for (int i = 0; i < 4000; i++)
            {
                float a = Range(rng, 0f, Mathf.PI * 2f);
                float d = Range(rng, 30f, 62f) * S;
                var p = Lagoon + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * d;
                if (!InRegion(p)) continue;
                float h = Height(p.x, p.y);
                if (h < 0.2f || h > 4f || occ.Blocked(p, 3.5f)) continue;
                var go = Place("Horsetail_" + (1 + rng.Next(2)), under, p, rng, Range(rng, 0.8f, 1.4f), 0.15f);
                if (go == null) continue;
                occ.Add(p, 2f);
                nUnder++;
                if (nUnder > 160) break;
            }

            // Calilar, egrelti, sikas, mantar kumeleri; tundrada bodur karli calilar
            int underTries = Budget(90000 * Area, 60f), underMax = Budget(3600 * Dens, 60f);
            for (int i = 0, nu = 0; i < underTries && nu < underMax; i++)
            {
                var p = SampleIsland(rng, 60f);
                float h = Height(p.x, p.y);
                if (h < 1.9f) continue;
                float slope = Slope(p.x, p.y);
                if (slope > 0.42f) continue;
                if (PathDist(p.x, p.y) < 1.2f) continue;
                if (Blocked(p.x, p.y, h, 1.05f)) continue;
                var b = GetBiome(p.x, p.y, h);
                float density = 0.25f + b.jungle * 0.6f + b.conifer * 0.15f + b.oasis * 0.5f;
                density = Mathf.Lerp(density, 0.08f, Smooth(0.3f, 0.7f, b.bad));   // colde seyrek kuru calilar
                density += 0.22f * Smooth(0.2f, 0.5f, b.dry) * (1f - Smooth(0.3f, 0.7f, b.bad));   // gecis kusaginda cali kumeleri
                density = Mathf.Lerp(density, 0.07f * (1f - TundraDeep(p.x, p.y) * 0.6f), b.tundra);
                if (rng.NextDouble() > density) continue;
                if (occ.Blocked(p, 1.6f)) continue;
                string name;
                float s;
                double roll = rng.NextDouble();
                bool snowy = false;
                float dryTint = 0f;
                if (b.tundra > 0.5f)
                {
                    // bodur sogut / ardic: alcak, karli
                    if (SnowWeight(p.x, p.y, h, Normal(p.x, p.y), b) > 0.6f) continue;
                    name = "Bush_" + (1 + rng.Next(3)); s = Range(rng, 0.45f, 0.8f); snowy = true;
                }
                else if (b.oasis > 0.4f)
                {
                    if (roll < 0.5) { name = "Fern_" + (1 + rng.Next(3)); s = Range(rng, 1.2f, 2.0f); }
                    else { name = "Horsetail_" + (1 + rng.Next(2)); s = Range(rng, 0.6f, 1.0f); }
                }
                else if (b.bad > 0.5f)
                {
                    // kuru, bodur col calisi
                    name = "Bush_" + (1 + rng.Next(3)); s = Range(rng, 0.35f, 0.75f); dryTint = 1f;
                }
                else if (b.jungle > 0.4f)
                {
                    if (roll < 0.7) { name = "Fern_" + (1 + rng.Next(3)); s = Range(rng, 1.4f, 2.4f); }
                    else if (roll < 0.96) { name = "Bush_" + (1 + rng.Next(3)); s = Range(rng, 0.8f, 1.3f); }
                    else { name = "ShroomCluster_red_3"; s = Range(rng, 0.9f, 1.4f); }   // orman tabaninda kucuk mantar
                }
                else
                {
                    if (b.dry > 0.55f) { if (roll < 0.35) continue; name = "Bush_" + (1 + rng.Next(3)); s = Range(rng, 0.5f, 0.95f); dryTint = 0.6f; }
                    else if (roll < 0.45) { name = "Fern_" + (1 + rng.Next(3)); s = Range(rng, 1.2f, 2.0f); }
                    else { name = "Bush_" + (1 + rng.Next(3)); s = Range(rng, 0.8f, 1.3f); }
                }
                var go = Place(name, under, p, rng, s, 0.08f);
                if (go == null) continue;
                if (snowy) { go.transform.localScale = Vector3.Scale(go.transform.localScale, new Vector3(1.25f, 0.7f, 1.25f)); ApplySnow(go, 0.5f + TundraDeep(p.x, p.y) * 0.5f); }
                if (dryTint > 0f) { go.transform.localScale = Vector3.Scale(go.transform.localScale, new Vector3(1.15f, 0.75f, 1.15f)); ApplyDry(go, dryTint > 0.8f); }
                occ.Add(p, 0.9f);
                nUnder++; nu++;
            }

            // Kayalar ve devrik kutukler (tundrada buzul tasimasi iri kayalar daha sik)
            var rockGrid = new Dictionary<long, List<Vector3>>();
            int rockTries = Budget(30000 * Area, 70f), rockMax = Budget(520 * Area, 70f);
            for (int i = 0; i < rockTries && nRock < rockMax; i++)
            {
                var p = SampleIsland(rng, 70f);
                float h = Height(p.x, p.y);
                if (h < -1.5f) continue;
                if (h > 0.6f && PathDist(p.x, p.y) < 1.6f) continue;
                if (Blocked(p.x, p.y, h, 0.9f)) continue;
                float slope = Slope(p.x, p.y);
                var b = GetBiome(p.x, p.y, h);
                float density = 0.12f + slope * 1.2f + b.conifer * 0.2f + b.bad * 0.4f + b.dry * 0.12f + b.tundra * 0.14f + Smooth(2.5f, 0.5f, h) * 0.15f;
                if (rng.NextDouble() > density) continue;
                bool log = b.jungle + b.conifer > 0.6f && b.tundra < 0.3f && rng.NextDouble() < 0.12 && slope < 0.2f && h > 2.6f && LandMask(p.x, p.y) > 0.09f;
                bool big = rng.NextDouble() < 0.22 + b.tundra * 0.14f;
                float s = log ? Range(rng, 0.8f, 1.2f) : big ? Range(rng, 2.0f, 4.0f) : Range(rng, 0.5f, 1.3f);
                // kayalar birbirine girmesin (ic ice gecen bloklar zikzak dikis / delik gibi gorunuyordu)
                float rr = log ? 2.6f : s * 1.3f;
                if (occ.Blocked(p, Mathf.Max(2.5f, rr + 0.4f)) || RockOverlap(rockGrid, p, rr)) continue;
                var go = Place(log ? "Log_1" : "Boulder_" + (1 + rng.Next(4)), rocks, p, rng, s, log ? 0.35f : s * 0.3f);
                if (go == null) continue;
                if (!log) go.transform.localScale = new Vector3(s * Range(rng, 0.9f, 1.25f), s * Range(rng, 0.8f, 1.15f), s * Range(rng, 0.9f, 1.25f));
                AddMeshColliders(go, true);
                if (!log) RockVariant(go, b.bad > 0.45f ? 1 : b.tundra > 0.5f ? 2 : 0);
                if (!log && b.bad <= 0.45f && b.tundra > 0.5f && !_previewBuild) AddRockSnow(go);   // bugs: tundra kayalarinda kar
                occ.Add(p, big ? s * 1.1f : 1.2f);
                AddRock(rockGrid, p, rr);
                nRock++;
            }
            Debug.Log($"[Primal] {nTree} agac ({nSnowy} karli), {nUnder} bitki, {nRock} kaya");
        }

        // ==================================================================
        // Cimen (birlestirilmis parcalar; uzakta LOD ile kapanir)

        // ------------------------------------------------------------------
        // Cimen "zemin" olcumu: render edilen arazi 2.99 m'lik izgara ucgenleridir (TerrainMesh); cimen onceden analitik Height
        // ile dikildigi icin ucgen ile gercek arasindaki fark (dik yamac, dar sirt, kivrim) cimeni havada birakiyordu.
        // RenderedHeight, TerrainMesh'in koseleri + kosegen secimini aynen tekrarlar.
        static float[] _gridH;
        static void EnsureGrid()
        {
            if (_gridH != null) return;
            int n = Cells + 1;
            _gridH = new float[n * n];
            for (int iz = 0; iz < n; iz++)
                for (int ix = 0; ix < n; ix++)
                    _gridH[iz * n + ix] = Height(-Half + ix * Cell, -Half + iz * Cell);
        }

        static float RenderedHeight(float x, float z)
        {
            if (FineRenderedHeight(x, z, out float fy)) return fy;
            int n = Cells + 1;
            float fx = (x + Half) / Cell, fz = (z + Half) / Cell;
            int ix = Mathf.Clamp(Mathf.FloorToInt(fx), 0, Cells - 1), iz = Mathf.Clamp(Mathf.FloorToInt(fz), 0, Cells - 1);
            float u = Mathf.Clamp01(fx - ix), v = Mathf.Clamp01(fz - iz);
            int a = iz * n + ix;
            float ha = _gridH[a], hb = _gridH[a + 1], hc = _gridH[a + n], hd = _gridH[a + n + 1];
            if (Mathf.Abs(ha - hd) < Mathf.Abs(hb - hc))
                return v >= u ? ha + u * (hd - hc) + v * (hc - ha) : ha + u * (hb - ha) + v * (hd - hb);
            return u + v <= 1f ? ha + u * (hb - ha) + v * (hc - ha) : hd + (1f - u) * (hc - hd) + (1f - v) * (hb - hd);
        }

        static bool _snapGrass;
        static Vector3 _gCenter;
        static float _gSink = 0.05f;
        /// <summary>Cimen yerel noktasinin (yerel xz) altindaki render zemini, yerel y olarak; sink kadar icine gomulu.</summary>
        static float GY(float lx, float lz)
            => RenderedHeight(lx + _gCenter.x, lz + _gCenter.z) - _gCenter.y - _gSink;

        static void BuildGrass(Transform root, Material mat, System.Random rng)
        {
            var parent = new GameObject("Cimenler").transform;
            parent.SetParent(root);
            const float chunk = 32f;
            int idx = 0;
            _snapGrass = !_previewBuild;
            if (_snapGrass) EnsureGrid();
            for (float cz = -LandExtent; cz < LandExtent; cz += chunk)
            for (float cx = -LandExtent; cx < LandExtent; cx += chunk)
            {
                if (_useRegion && !_region.Overlaps(new Rect(cx, cz, chunk, chunk))) continue;
                var center = new Vector3(cx + chunk * 0.5f, 0, cz + chunk * 0.5f);
                if (LandMask(center.x, center.z) < -0.12f) continue;
                center.y = Height(center.x, center.z);
                _gCenter = center;
                var b = new FlatMeshBuilder();
                int tufts = 0;
                for (int i = 0; i < 1100; i++)
                {
                    float x = cx + (float)rng.NextDouble() * chunk;
                    float z = cz + (float)rng.NextDouble() * chunk;
                    float h = Height(x, z);
                    if (h < 2.0f) continue;
                    var n = Normal(x, z);
                    float slope = 1f - n.y;
                    if (slope > 0.3f) continue;
                    if (CaveWeight(x, z, out float e) > 0.3f && e < 1.3f) continue;
                    if (Blocked(x, z, h, 1.02f)) continue;
                    var bio = GetBiome(x, z, h);
                    float patch = Mathf.PerlinNoise(x * 0.09f + 500f, z * 0.09f + 500f);
                    float dens = 0.75f - bio.conifer * 0.35f - bio.jungle * 0.2f;
                    // colde yalniz tek tuk kuru tutam; vahada gur
                    dens = Mathf.Lerp(dens, 0.05f, Smooth(0.25f, 0.7f, bio.bad));
                    dens = Mathf.Max(dens, bio.oasis * 0.9f);
                    // hayvan izinde cimen ezilmis: seyrek ve kisa (tamamen temiz degil)
                    float pw = Trample(x, z);
                    dens *= 1f - pw * 0.65f;
                    // tundra: karin ustunde cimen yok, kenarinda uclari karli
                    float sw = 0f;
                    if (bio.tundra > 0.01f)
                    {
                        sw = SnowWeight(x, z, h, n, bio);
                        dens *= Smooth(0.6f, 0.3f, sw);
                    }
                    if (patch < 0.36f || rng.NextDouble() > dens) continue;
                    var p = new Vector3(x, h - 0.05f, z) - center;
                    _gSink = 0.05f + 0.3f * slope;   // egimde biraz daha gomulu
                    var gc = GrassColor(x, z, bio);
                    float tall = (1f + bio.dry * 0.45f) * Mathf.Lerp(1f, 0.6f, bio.bad) * Mathf.Lerp(1f, 0.72f, bio.tundra) * (1f - pw * 0.5f);
                    float frost = bio.tundra * Mathf.Lerp(0.25f, 0.75f, Mathf.Max(sw, TundraDeep(x, z)));
                    AddTuft(b, p, rng, patch, gc, tall, frost);
                    float meadow = (1f - Mathf.Clamp01(bio.jungle + bio.conifer + bio.bad + bio.dry)) * (1f - bio.tundra);
                    if (rng.NextDouble() < 0.06f * meadow)
                        AddFlower(b, p + new Vector3(Range(rng, -0.25f, 0.25f), 0, Range(rng, -0.25f, 0.25f)), rng);
                    else if (bio.tundra > 0.5f && rng.NextDouble() < 0.05f)
                        AddCotton(b, p + new Vector3(Range(rng, -0.2f, 0.2f), 0, Range(rng, -0.2f, 0.2f)), rng);
                    tufts++;
                }
                if (tufts == 0) continue;
                var mesh = b.ToMesh("Grass_" + idx);
                SaveMesh(mesh, "Grass_" + idx);
                var go = new GameObject("Cimen " + idx);
                go.transform.SetParent(parent, false);
                go.transform.position = center;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                var lod = go.AddComponent<LODGroup>();
                lod.SetLODs(new[] { new LOD(0.035f, new Renderer[] { mr }) });
                lod.fadeMode = LODFadeMode.None;
                go.isStatic = true;
                idx++;
            }
            _snapGrass = false;
        }

        static readonly Color CFrostTip = L("DCE3DA");

        static void AddTuft(FlatMeshBuilder b, Vector3 p, System.Random rng, float lush, Color baseC, float tall, float frost = 0f)
        {
            int blades = rng.Next(5, 8);
            var root = baseC * 0.9f;
            var tip = Color.Lerp(baseC, Color.Lerp(baseC, new Color(0.75f, 0.85f, 0.35f), 0.35f), (float)rng.NextDouble()) * 1.12f;
            // kiragi: tundrada uclar soluk, buzlu
            if (frost > 0f) tip = Color.Lerp(tip, CFrostTip, frost * Range(rng, 0.6f, 1f));
            float hm = Mathf.Lerp(0.75f, 1.3f, lush) * tall;
            for (int i = 0; i < blades; i++)
            {
                float a = Range(rng, 0f, Mathf.PI * 2f);
                var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                var side = new Vector3(-dir.z, 0, dir.x);
                float w = Range(rng, 0.08f, 0.13f);
                float h = Range(rng, 0.3f, 0.6f) * hm;
                var bp = p + dir * Range(rng, 0f, 0.14f);
                var tp = bp + Vector3.up * h + dir * Range(rng, 0.1f, 0.25f);
                var bl = bp - side * w; var br = bp + side * w;
                if (_snapGrass)
                {
                    // her yaprak tabani kendi altindaki render zemine oturur (egimde sol/sag farkli yukseklik)
                    bl.y = GY(bl.x, bl.z); br.y = GY(br.x, br.z);
                    float gy = GY(bp.x, bp.z);
                    tp.y = gy + h;
                }
                b.AddTriColors(bl, tp, br, root, tip, root, Vector3.up, 0f, 1f, 0f);
            }
        }

        /// <summary>Pamuk otu (tundra): ince sap + beyaz puskul.</summary>
        static void AddCotton(FlatMeshBuilder b, Vector3 p, System.Random rng)
        {
            var stem = L("7E8A5A");
            var white = L("F4F4EE");
            for (int k = 0; k < 3; k++)
            {
                var q = p + new Vector3(Range(rng, -0.12f, 0.12f), 0f, Range(rng, -0.12f, 0.12f));
                if (_snapGrass) q.y = GY(q.x, q.z);
                float h = Range(rng, 0.38f, 0.6f);
                var top = q + new Vector3(Range(rng, -0.05f, 0.05f), h, Range(rng, -0.05f, 0.05f));
                b.AddTriColors(q + new Vector3(-0.015f, 0, 0), top, q + new Vector3(0.015f, 0, 0), stem, stem, stem, Vector3.up, 0f, 0.8f, 0f);
                float r = Range(rng, 0.035f, 0.05f);
                // iki capraz baklava: her yonden yuvarlak puskul gibi
                for (int j = 0; j < 2; j++)
                {
                    var sd = j == 0 ? new Vector3(r, 0, 0) : new Vector3(0, 0, r);
                    var up = Vector3.up * r * 1.6f;
                    b.AddTriColors(top - sd, top + up, top + sd, white, white, white, Vector3.up, 0.8f, 0.8f, 0.8f);
                    b.AddTriColors(top - sd, top + sd, top - up * 0.6f, white, white, white, Vector3.up, 0.8f, 0.8f, 0.8f);
                }
            }
        }

        static readonly Color[] FlowerCols = { L("E86FB0"), L("F4D35E"), L("F3EFE6"), L("A77BE0"), L("F08A4B") };

        static void AddFlower(FlatMeshBuilder b, Vector3 p, System.Random rng)
        {
            var col = FlowerCols[rng.Next(FlowerCols.Length)];
            if (_snapGrass) p.y = GY(p.x, p.z);
            float h = Range(rng, 0.45f, 0.75f);
            var stem = L("4E8A34");
            b.AddTriColors(p + new Vector3(-0.025f, 0, 0), p + Vector3.up * h, p + new Vector3(0.025f, 0, 0), stem, stem, stem, Vector3.up, 0, 0.8f, 0);
            var c = p + Vector3.up * h;
            float r = Range(rng, 0.13f, 0.19f);
            var center = L("F6C744");
            for (int i = 0; i < 6; i++)
            {
                float a0 = i * Mathf.PI * 2f / 6f;
                float a1 = a0 + Mathf.PI * 2f / 6f;
                float am = (a0 + a1) * 0.5f;
                var p0 = c + new Vector3(Mathf.Cos(a0) * r * 0.35f, 0.02f, Mathf.Sin(a0) * r * 0.35f);
                var p1 = c + new Vector3(Mathf.Cos(a1) * r * 0.35f, 0.02f, Mathf.Sin(a1) * r * 0.35f);
                var pm = c + new Vector3(Mathf.Cos(am) * r, 0.06f, Mathf.Sin(am) * r);
                b.AddTriColors(p0, pm, p1, col, col, col, Vector3.up, 0.8f, 0.8f, 0.8f);
                b.AddTriColors(c + Vector3.up * 0.03f, p0, p1, center, col, col, Vector3.up, 0.8f, 0.8f, 0.8f);
            }
        }

        // ==================================================================
        // Gokyuzu: bulutlar + uzak volkan

        static void BuildSky(Transform root, Material cloudMat, Material smokeMat, System.Random rng)
        {
            var sky = new GameObject("Gokyuzu").transform;
            sky.SetParent(root);
            for (int i = 0; i < 60; i++)
            {
                float a = Range(rng, 0f, Mathf.PI * 2f);
                float d = Range(rng, 120f, 1100f * S);
                var go = SpawnModel("Cloud_" + (1 + rng.Next(4)), sky);
                if (go == null) continue;
                go.transform.position = new Vector3(Mathf.Cos(a) * d, Range(rng, 120f, 190f), Mathf.Sin(a) * d);
                go.transform.rotation = Quaternion.Euler(0, Range(rng, 0, 360), 0);
                float cs = Range(rng, 1.3f, 2.6f);
                go.transform.localScale = new Vector3(cs, cs * 0.78f, cs);
                foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
                {
                    r.sharedMaterial = cloudMat;
                    r.shadowCastingMode = ShadowCastingMode.Off;
                }
            }

            var volcano = SpawnModel("Volcano_1", sky);
            if (volcano != null)
            {
                volcano.name = "Uzak Volkan";
                volcano.transform.position = new Vector3(620f, -2f, -560f) * S;
                volcano.transform.localScale = Vector3.one * 1.5f;
                foreach (var r in volcano.GetComponentsInChildren<MeshRenderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
                var plume = new GameObject("Duman").transform;
                plume.SetParent(volcano.transform, false);
                plume.localPosition = new Vector3(0, 58f, 0);
                var cloudMesh = AssetDatabase.LoadAssetAtPath<GameObject>(ModelFolder + "Cloud_1.fbx");
                for (int i = 0; i < 14; i++)
                {
                    var puff = SpawnModel("Cloud_" + (1 + i % 4), plume);
                    if (puff == null) continue;
                    foreach (var r in puff.GetComponentsInChildren<MeshRenderer>())
                    {
                        r.sharedMaterial = smokeMat;
                        r.shadowCastingMode = ShadowCastingMode.Off;
                    }
                }
                var sp = plume.gameObject.AddComponent<PrimalSmokePlume>();
                sp.riseSpeed = 4f; sp.height = 110f; sp.startScale = 0.5f; sp.endScale = 2.6f;
                sp.wind = new Vector3(5f, 0, 2f);
            }
        }

        /// <summary>Tundraya girince soguk sis / isik ve kar yagisi (PrimalClimate, oyun aninda calisir).</summary>
        static void SetupClimate(GameObject root)
        {
            var cl = root.AddComponent<PrimalClimate>();
            cl.ColdStartZ = 96f * S;
            cl.ColdFullZ = 150f * S;
            cl.HotCenter = new Vector2(190f, -70f) * S;
            cl.HotInner = 60f * S;
            cl.HotOuter = 125f * S;
            cl.ColdHeight = 55f;
            string path = MatFolder + "M_Snowflake.mat";
            var sh = Shader.Find("Primal/Snowflake");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null && sh != null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            if (m != null)
            {
                m.shader = sh;
                m.SetColor("_Color", new Color(1f, 1f, 1f, 0.85f));
                EditorUtility.SetDirty(m);
            }
            cl.SnowMaterial = m;
        }

        static void SetupAtmosphere()
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 70f;
            RenderSettings.fogEndDistance = 1900f;
            RenderSettings.fogColor = new Color(0.80f, 0.87f, 0.90f);
            // gokyuzunun ufuk alti, sis rengiyle ayni olsun: denizle gok arasinda bant kalmasin
            var sky = RenderSettings.skybox;
            if (sky != null && sky.HasProperty("_HorizonColor"))
            {
                sky.SetColor("_HorizonColor", RenderSettings.fogColor);
                sky.SetColor("_BottomColor", RenderSettings.fogColor);
                sky.SetFloat("_SunSize", 0.0022f);
                sky.SetFloat("_SunGlow", 0.35f);
                sky.SetFloat("_SunGlowPower", 14f);
                EditorUtility.SetDirty(sky);
            }
        }

        // ------------------------------------------------------------------
        // Isik, post-process ve gun / gece dongusu (sahnedeki degerler = ogle tabani)
        const string SettingsFolder = "Assets/_Game/Settings/";

        static VolumeProfile GetProfile(string name)
        {
            string path = SettingsFolder + name + ".asset";
            var p = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (p == null) { p = ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(p, path); }
            return p;
        }

        static T Comp<T>(VolumeProfile p) where T : VolumeComponent
        {
            if (!p.TryGet<T>(out var c))
            {
                c = p.Add<T>(false);
                c.name = typeof(T).Name;
                AssetDatabase.AddObjectToAsset(c, p);
            }
            c.active = true;
            EditorUtility.SetDirty(c);
            return c;
        }

        static Volume AddVolume(Transform parent, string name, VolumeProfile prof, float priority)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var v = go.AddComponent<Volume>();
            v.isGlobal = true; v.priority = priority; v.weight = 0f; v.sharedProfile = prof;
            return v;
        }

        [MenuItem("Primal/Faz 0/Isik ve Post-Process")]
        public static void SetupLightingMenu()
        {
            var root = GameObject.Find(RootName);
            if (root == null) { Debug.LogWarning("[Primal] Ada yok"); return; }
            SetupAtmosphere();
            SetupLighting(root);
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(root.scene);
        }

        static void SetupLighting(GameObject root)
        {
            // --- ogle tabani: gunes, ortam, sis
            Light sun = RenderSettings.sun;
            if (sun == null) foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional) { sun = l; break; }
            if (sun != null)
            {
                sun.color = new Color(1f, 0.93f, 0.83f);
                sun.intensity = 1.3f;
                sun.shadows = LightShadows.Soft;
                sun.shadowStrength = 0.88f;
                sun.shadowBias = 0.04f; sun.shadowNormalBias = 0.35f;
                sun.transform.rotation = Quaternion.Euler(38f, 325f, 0f);
                RenderSettings.sun = sun;
            }
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.6f, 0.68f, 0.82f);
            RenderSettings.ambientEquatorColor = new Color(0.58f, 0.61f, 0.6f);
            RenderSettings.ambientGroundColor = new Color(0.33f, 0.31f, 0.27f);
            RenderSettings.fogStartDistance = 45f;
            RenderSettings.fogEndDistance = 1750f;
            var sky = RenderSettings.skybox;
            if (sky != null && sky.HasProperty("_TopColor"))
            {
                sky.SetColor("_TopColor", new Color(0.25f, 0.52f, 0.9f));
                sky.SetFloat("_HorizonSharpness", 2.6f);
                sky.SetColor("_SunColor", new Color(1f, 0.9f, 0.72f));
                EditorUtility.SetDirty(sky);
            }

            // --- URP: golge mesafesi / kademeleri, SSAO
            var urp = GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
            if (urp != null)
            {
                urp.shadowDistance = 130f;
                urp.shadowCascadeCount = 4;
                urp.cascade4Split = new Vector3(0.07f, 0.19f, 0.45f);
                EditorUtility.SetDirty(urp);
                var so = new SerializedObject(urp);
                var rl = so.FindProperty("m_RendererDataList");
                for (int i = 0; rl != null && i < rl.arraySize; i++)
                {
                    var rd = rl.GetArrayElementAtIndex(i).objectReferenceValue as UnityEngine.Rendering.Universal.ScriptableRendererData;
                    if (rd == null) continue;
                    foreach (var f in rd.rendererFeatures)
                    {
                        if (f == null || f.GetType().Name != "ScreenSpaceAmbientOcclusion") continue;
                        var fs = new SerializedObject(f);
                        var pI = fs.FindProperty("m_Settings.Intensity"); if (pI != null) pI.floatValue = 0.85f;
                        var pR = fs.FindProperty("m_Settings.Radius"); if (pR != null) pR.floatValue = 0.6f;
                        var pD = fs.FindProperty("m_Settings.DirectLightingStrength"); if (pD != null) pD.floatValue = 0.2f;
                        fs.ApplyModifiedPropertiesWithoutUndo();
                    }
                }
            }

            // --- ana profil (ogle): yumusak bloom, hafif kontrast / doygunluk, hafif vinyet
            var gv = Object.FindObjectsByType<Volume>(FindObjectsSortMode.None);
            VolumeProfile main = null;
            foreach (var v in gv) if (v.isGlobal && v.sharedProfile != null && v.transform.root != root.transform) { main = v.sharedProfile; break; }
            if (main != null)
            {
                var tm = Comp<UnityEngine.Rendering.Universal.Tonemapping>(main);
                tm.mode.Override(UnityEngine.Rendering.Universal.TonemappingMode.Neutral);
                var bl = Comp<UnityEngine.Rendering.Universal.Bloom>(main);
                bl.threshold.Override(1.0f); bl.intensity.Override(0.38f); bl.scatter.Override(0.72f);
                bl.highQualityFiltering.Override(true); bl.tint.Override(new Color(1f, 0.94f, 0.86f));
                var ca = Comp<UnityEngine.Rendering.Universal.ColorAdjustments>(main);
                ca.contrast.Override(14f); ca.saturation.Override(8f); ca.postExposure.Override(0.05f);
                var wb = Comp<UnityEngine.Rendering.Universal.WhiteBalance>(main);
                wb.temperature.Override(4f);
                var vg = Comp<UnityEngine.Rendering.Universal.Vignette>(main);
                vg.intensity.Override(0.2f); vg.smoothness.Override(0.5f); vg.color.Override(new Color(0.1f, 0.08f, 0.16f));
                EditorUtility.SetDirty(main);
            }

            // --- saat / biyom profilleri (agirliklari PrimalDayNight surer)
            var night = GetProfile("VP_Night");
            {
                var ca = Comp<UnityEngine.Rendering.Universal.ColorAdjustments>(night);
                ca.postExposure.Override(0.35f); ca.saturation.Override(-28f); ca.contrast.Override(18f);
                ca.colorFilter.Override(new Color(0.82f, 0.9f, 1f));
                var wb = Comp<UnityEngine.Rendering.Universal.WhiteBalance>(night); wb.temperature.Override(-22f); wb.tint.Override(4f);
                var vg = Comp<UnityEngine.Rendering.Universal.Vignette>(night); vg.intensity.Override(0.32f); vg.color.Override(new Color(0.02f, 0.03f, 0.08f));
                var bl = Comp<UnityEngine.Rendering.Universal.Bloom>(night); bl.intensity.Override(0.6f); bl.threshold.Override(0.8f); bl.tint.Override(new Color(0.75f, 0.85f, 1f));
                var smh = Comp<UnityEngine.Rendering.Universal.ShadowsMidtonesHighlights>(night);
                smh.shadows.Override(new Vector4(0.9f, 0.96f, 1.12f, 0.04f));
                EditorUtility.SetDirty(night);
            }
            var golden = GetProfile("VP_Golden");
            {
                var ca = Comp<UnityEngine.Rendering.Universal.ColorAdjustments>(golden);
                ca.saturation.Override(14f); ca.contrast.Override(16f); ca.colorFilter.Override(new Color(1f, 0.93f, 0.82f));
                var wb = Comp<UnityEngine.Rendering.Universal.WhiteBalance>(golden); wb.temperature.Override(24f); wb.tint.Override(-2f);
                var bl = Comp<UnityEngine.Rendering.Universal.Bloom>(golden); bl.intensity.Override(0.75f); bl.threshold.Override(0.85f); bl.tint.Override(new Color(1f, 0.82f, 0.65f));
                var vg = Comp<UnityEngine.Rendering.Universal.Vignette>(golden); vg.intensity.Override(0.26f); vg.color.Override(new Color(0.16f, 0.06f, 0.1f));
                EditorUtility.SetDirty(golden);
            }
            var cold = GetProfile("VP_Cold");
            {
                var ca = Comp<UnityEngine.Rendering.Universal.ColorAdjustments>(cold);
                ca.saturation.Override(-4f); ca.contrast.Override(18f);
                var wb = Comp<UnityEngine.Rendering.Universal.WhiteBalance>(cold); wb.temperature.Override(-10f); wb.tint.Override(2f);
                var smh = Comp<UnityEngine.Rendering.Universal.ShadowsMidtonesHighlights>(cold);
                smh.shadows.Override(new Vector4(0.92f, 0.97f, 1.1f, 0f)); smh.highlights.Override(new Vector4(0.99f, 1f, 1.03f, 0f));
                EditorUtility.SetDirty(cold);
            }
            var hot = GetProfile("VP_Hot");
            {
                var ca = Comp<UnityEngine.Rendering.Universal.ColorAdjustments>(hot);
                ca.saturation.Override(12f); ca.contrast.Override(9f); ca.colorFilter.Override(new Color(1f, 0.96f, 0.9f));
                var wb = Comp<UnityEngine.Rendering.Universal.WhiteBalance>(hot); wb.temperature.Override(14f);
                var smh = Comp<UnityEngine.Rendering.Universal.ShadowsMidtonesHighlights>(hot);
                smh.shadows.Override(new Vector4(1.06f, 1f, 0.94f, 0.03f));
                EditorUtility.SetDirty(hot);
            }

            var oldL = root.transform.Find("Isik ve Gun Dongusu");
            if (oldL != null) Object.DestroyImmediate(oldL.gameObject);
            var lightRoot = new GameObject("Isik ve Gun Dongusu").transform;
            lightRoot.SetParent(root.transform, false);
            var dn = lightRoot.gameObject.AddComponent<PrimalDayNight>();
            dn.ColdVolume = AddVolume(lightRoot, "PP Soguk", cold, 1f);
            dn.HotVolume = AddVolume(lightRoot, "PP Sicak", hot, 1f);
            dn.GoldenVolume = AddVolume(lightRoot, "PP Altin Saat", golden, 2f);
            dn.NightVolume = AddVolume(lightRoot, "PP Gece", night, 3f);
        }

        // ==================================================================
        // Yerlestirme yardimcilari

        static bool IsLand(float x, float z, float minH) => Height(x, z) > minH;

        static GameObject SpawnModel(string model, Transform parent)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ModelFolder + model + ".fbx");
            if (prefab == null) { Debug.LogWarning("[Primal] Model yok: " + model); return null; }
            return (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        }

        static GameObject Place(string model, Transform parent, Vector2 p, System.Random rng, float scale, float sink)
        {
            var go = SpawnModel(model, parent);
            if (go == null) return null;
            // egimli zeminde koklerin havada kalmamasi icin en alcak noktaya otur
            float h = Height(p.x, p.y);
            float r = 0.6f * scale;
            h = Mathf.Min(h, Height(p.x + r, p.y), Height(p.x - r, p.y), Height(p.x, p.y + r), Height(p.x, p.y - r));
            go.transform.position = new Vector3(p.x, h - sink, p.y);
            go.transform.rotation = Quaternion.Euler(Range(rng, -2f, 2f), Range(rng, 0f, 360f), Range(rng, -2f, 2f));
            go.transform.localScale = new Vector3(scale, scale * Range(rng, 0.92f, 1.1f), scale);
            go.isStatic = true;
            foreach (Transform t in go.transform) t.gameObject.isStatic = true;
            return go;
        }

        static void AddCapsule(GameObject go, float radius, float height)
        {
            var cap = go.AddComponent<CapsuleCollider>();
            cap.radius = radius;
            cap.height = height;
            cap.center = new Vector3(0, height * 0.5f, 0);
        }

        static void AddMeshColliders(GameObject go, bool convex)
        {
            // LOD0 mesh'i (veya tek mesh) carpisma icin
            MeshFilter best = null;
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
                if (best == null || mf.name.EndsWith("_LOD0")) best = mf;
            if (best == null) return;
            var mc = best.gameObject.AddComponent<MeshCollider>();
            mc.sharedMesh = best.sharedMesh;
            mc.convex = convex;
        }

        static float Range(System.Random rng, float a, float b) => a + (float)rng.NextDouble() * (b - a);

        class SpatialHash
        {
            readonly float _cell;
            readonly Dictionary<long, List<Vector3>> _map = new Dictionary<long, List<Vector3>>();
            public SpatialHash(float cell) { _cell = cell; }
            long Key(int x, int z) => ((long)x << 32) ^ (uint)z;

            public void Add(Vector2 p, float radius)
            {
                int x = Mathf.FloorToInt(p.x / _cell), z = Mathf.FloorToInt(p.y / _cell);
                long k = Key(x, z);
                if (!_map.TryGetValue(k, out var list)) _map[k] = list = new List<Vector3>();
                list.Add(new Vector3(p.x, p.y, radius));
            }

            /// <summary>p etrafinda minDist icinde (kayitli yaricap dahil) bir sey var mi?</summary>
            public bool Blocked(Vector2 p, float minDist)
            {
                int range = Mathf.CeilToInt((minDist + 16f) / _cell);
                int cx = Mathf.FloorToInt(p.x / _cell), cz = Mathf.FloorToInt(p.y / _cell);
                for (int dz = -range; dz <= range; dz++)
                for (int dx = -range; dx <= range; dx++)
                {
                    if (!_map.TryGetValue(Key(cx + dx, cz + dz), out var list)) continue;
                    foreach (var q in list)
                    {
                        float r = Mathf.Max(minDist, q.z);
                        float ddx = q.x - p.x, ddz = q.y - p.y;
                        if (ddx * ddx + ddz * ddz < r * r) return true;
                    }
                }
                return false;
            }
        }

        // ==================================================================
        // Varlik yardimcilari

        static Material GetMat(string name, System.Action<Material> setup)
        {
            string path = MatFolder + name + ".mat";
            var sh = Shader.Find("Primal/LowPolyLit");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            BaseMatSetup(m);
            setup(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        static void SetupGroundMat(Material m)
        {
            m.SetFloat("_Wrap", 0.25f); m.SetFloat("_RimStrength", 0.05f); m.SetFloat("_WindStrength", 0f);
            m.SetFloat("_AmbientStrength", 0.9f);
            // zemin katmanlari: kum/kar/patika/cakil net ve dogal kenarli, yakinda tane dokusu
            m.SetFloat("_GroundLayers", 1f); m.EnableKeyword("_GROUND_LAYERS");
            m.SetFloat("_LayerSharpness", 0.07f); m.SetFloat("_LayerBreakup", 0.6f);
            m.SetFloat("_GrainStrength", 0.32f); m.SetFloat("_MacroStrength", 0.09f);
        }

        static void SetupGrassMat(Material m)
        {
            m.SetFloat("_Wrap", 0.45f); m.SetFloat("_RimStrength", 0f); m.SetFloat("_WindStrength", 0.85f);
            m.SetFloat("_Cull", 0f); m.SetFloat("_OcclusionStrength", 0.3f); m.SetFloat("_Translucency", 0.25f);
            m.SetFloat("_BackfaceFlip", 0f);
        }

        static void BaseMatSetup(Material m)
        {
            m.shader = Shader.Find("Primal/LowPolyLit");
            m.SetFloat("_UseVertexColor", 1f);
            m.SetFloat("_FlatShading", 0f);
            m.DisableKeyword("_FLATSHADING_ON");
            m.SetColor("_ShadowTint", new Color(0.86f, 0.86f, 0.96f));
            m.SetFloat("_Cull", 2f);
            m.SetFloat("_Translucency", 0f);
            m.SetColor("_EmissionColor", Color.black);
            m.SetFloat("_EmissionFromVertex", 0f);
            m.SetFloat("_OcclusionStrength", 1f);
            m.SetFloat("_AmbientStrength", 1f);
            m.SetFloat("_BackfaceFlip", 1f);
            m.enableInstancing = true;
        }

        static Material GetWaterMat()
        {
            string path = MatFolder + "M_Water.mat";
            var sh = Shader.Find("Primal/Water");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            SetupOceanMat(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        static void SetupOceanMat(Material m)
        {
            m.shader = Shader.Find("Primal/Water");
            // kopuk dar ve kirik; sig su dibi gostersin ama kuru kumdan ayrilsin
            m.SetFloat("_FoamDistance", 0.6f);
            m.SetFloat("_FoamNoiseScale", 0.55f);
            m.SetFloat("_Clarity", 0.6f);
            m.SetFloat("_ShoreTint", 0.6f);
            m.SetFloat("_ShoreFade", 0.1f);
            m.SetFloat("_WaveAmp", 0.18f);
        }

        static Material GetRiverMat()
        {
            string path = MatFolder + "M_RiverWater.mat";
            var sh = Shader.Find("Primal/Water");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            SetupRiverMat(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        static void SetupRiverMat(Material m)
        {
            m.shader = Shader.Find("Primal/Water");
            // berrak, yesilimsi tatli su; dalga yok, akis var
            m.SetColor("_ShallowColor", new Color(0.42f, 0.78f, 0.66f));
            m.SetColor("_MidColor", new Color(0.16f, 0.5f, 0.52f));
            m.SetColor("_DeepColor", new Color(0.07f, 0.3f, 0.38f));
            m.SetFloat("_DepthMid", 1.1f);
            m.SetFloat("_DepthDeep", 3.2f);
            m.SetFloat("_Clarity", 0.82f);
            m.SetFloat("_Refraction", 0.03f);
            m.SetFloat("_FoamDistance", 0.32f);
            m.SetFloat("_FoamNoiseScale", 1.4f);
            m.SetFloat("_WaveAmp", 0f);
            m.SetFloat("_SpecStrength", 1.3f);
            m.SetFloat("_ShoreFade", 0.08f);
            m.SetFloat("_ShoreTint", 0.35f);
            m.SetFloat("_FlowMode", 1f);
            m.SetFloat("_FlowRippleScale", 0.55f);
            m.SetFloat("_FlowFoam", 0.9f);
        }

        // Tundra agaclari/calilari icin karli malzeme kopyalari (yalniz Primal/LowPolyLit malzemeler)
        static readonly Dictionary<Material, Material> _snowMats = new Dictionary<Material, Material>();

        static readonly Dictionary<Material, Material>[] _snowLv = { new Dictionary<Material, Material>(), new Dictionary<Material, Material>(), new Dictionary<Material, Material>() };
        static readonly float[] SnowLvAmount = { 0.47f, 0.62f, 0.75f };

        /// <summary>Agac karinin miktari (0 = yok): tundra derinligi ve yukseklikle artar; tundra kenarinda ve iglinde
        /// ince kiragi, kuzeyde / yuksekte agir kar. Kenar gurultulu: tek cizgide birden karli agac baslamasin.</summary>
        static float TreeSnow(float x, float z, float h, Biome b)
        {
            float n = Mathf.PerlinNoise(x * 0.03f + 61f, z * 0.03f + 17f) - 0.5f;
            float s = Smooth(0.25f, 0.75f, b.tundra + n * 0.3f) * (0.35f + 0.4f * TundraDeep(x, z)) + Smooth(38f, 70f, h + n * 12f) * 0.45f;
            return Mathf.Clamp01(s);
        }

        static Material SnowVariant(Material src, float amount)
        {
            int lv = amount < 0.4f ? 0 : amount < 0.7f ? 1 : 2;
            if (src == null || src.shader == null || src.shader.name != "Primal/LowPolyLit") return src;
            if (lv == 1) return SnowVariant(src);
            if (_snowLv[lv].TryGetValue(src, out var m) && m != null) return m;
            string path = MatFolder + src.name + (lv == 0 ? "_Frost.mat" : "_SnowHeavy.mat");
            m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(src); AssetDatabase.CreateAsset(m, path); }
            m.shader = src.shader;
            m.CopyPropertiesFromMaterial(src);
            m.SetFloat("_SnowAmount", SnowLvAmount[lv]);
            m.SetColor("_SnowColor", lv == 0 ? new Color(0.84f, 0.89f, 0.94f) : new Color(0.92f, 0.95f, 0.98f));
            EditorUtility.SetDirty(m);
            _snowLv[lv][src] = m;
            return m;
        }

        static Material SnowVariant(Material src)
        {
            if (src == null || src.shader == null || src.shader.name != "Primal/LowPolyLit") return src;
            if (_snowMats.TryGetValue(src, out var m) && m != null) return m;
            string path = MatFolder + src.name + "_Snow.mat";
            m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(src); AssetDatabase.CreateAsset(m, path); }
            m.shader = src.shader;
            m.CopyPropertiesFromMaterial(src);
            m.SetFloat("_SnowAmount", 0.62f);
            m.SetColor("_SnowColor", new Color(0.9f, 0.93f, 0.97f));
            EditorUtility.SetDirty(m);
            _snowMats[src] = m;
            return m;
        }

        // Biyom kaya malzemeleri: colde yosunsuz sicak kumtasi, tundrada yosunsuz soguk / kiragili gri
        static readonly Dictionary<string, Material> _rockVar = new Dictionary<string, Material>();
        static void RockVariant(GameObject go, int kind)
        {
            if (kind == 0) return;
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    var src = mats[i];
                    if (src == null || !src.HasProperty("_Saturation")) continue;
                    string key = src.name + (kind == 1 ? "_Desert" : "_Tundra");
                    if (!_rockVar.TryGetValue(key, out var m) || m == null)
                    {
                        string path = MatFolder + key + ".mat";
                        m = _previewBuild ? null : AssetDatabase.LoadAssetAtPath<Material>(path);
                        if (m == null)
                        {
                            m = new Material(src);
                            if (_previewBuild) m.hideFlags = HideFlags.HideAndDontSave; else AssetDatabase.CreateAsset(m, path);
                        }
                        m.shader = src.shader;
                        m.CopyPropertiesFromMaterial(src);
                        var bc = src.GetColor("_BaseColor");
                        var tint = kind == 1 ? new Color(1.2f, 0.94f, 0.72f) : new Color(1.02f, 1.07f, 1.16f);
                        m.SetColor("_BaseColor", new Color(bc.r * tint.r, bc.g * tint.g, bc.b * tint.b, bc.a));
                        m.SetFloat("_Saturation", kind == 1 ? 0.38f : 0.22f);
                        if (!_previewBuild) EditorUtility.SetDirty(m);
                        _rockVar[key] = m;
                    }
                    mats[i] = m;
                }
                r.sharedMaterials = mats;
            }
        }

        // ---- tundra kayalarinda kar ortusu (bugs, round12): kaya malzemesi (PrimalCreature) kar desteklemiyor; ayni mesh ile
        // ikinci bir "Kar" katmani cizilir (Primal/RockSnowCap: yalniz ust yuzeyler, kenari dalgali). LOD grubuna eklenir.
        static Material _rockSnowMat;
        static Material RockSnowMat()
        {
            if (_rockSnowMat != null) return _rockSnowMat;
            var sh = Shader.Find("Primal/RockSnowCap");
            if (sh == null) return null;
            string path = MatFolder + "M_RockSnowCap.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            m.shader = sh;
            m.enableInstancing = true;
            m.SetFloat("_Amount", 0.45f);
            m.SetFloat("_Offset", 0.035f);
            EditorUtility.SetDirty(m);
            return _rockSnowMat = m;
        }

        static int AddRockSnow(GameObject go)
        {
            var mat = RockSnowMat();
            if (mat == null) return 0;
            var lg = go.GetComponent<LODGroup>();
            LOD[] lods = lg != null ? lg.GetLODs() : null;
            int n = 0;
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.name == "Kar" || mf.transform.Find("Kar") != null) continue;
                var mr = mf.GetComponent<MeshRenderer>();
                if (mr == null || mf.sharedMesh == null) continue;
                var c = new GameObject("Kar");
                c.transform.SetParent(mf.transform, false);
                c.isStatic = true;
                c.layer = mf.gameObject.layer;
                c.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                var r = c.AddComponent<MeshRenderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = true;
                if (lods != null)
                    for (int i = 0; i < lods.Length; i++)
                        if (System.Array.IndexOf(lods[i].renderers, mr) >= 0)
                        {
                            var l = new List<Renderer>(lods[i].renderers) { r };
                            lods[i].renderers = l.ToArray();
                        }
                n++;
            }
            if (lg != null && n > 0) lg.SetLODs(lods);
            return n;
        }

        /// <summary>Mevcut sahnede tundra kayalarina kar ortusu ekler (ada yeniden kurulmadan). Sonra sahneyi kaydedin.</summary>
        [MenuItem("Primal/Faz 0/Tundra Kayalarina Kar Ekle")]
        public static void SnowCapTundraRocks()
        {
            var ada = GameObject.Find("== ADA (uretilmis) ==");
            var rocks = ada != null ? ada.transform.Find("Kayalar") : null;
            if (rocks == null) { Debug.LogWarning("[Primal] Kayalar bulunamadi"); return; }
            int nRock = 0;
            foreach (Transform t in rocks)
            {
                bool tundra = false;
                foreach (var r in t.GetComponentsInChildren<MeshRenderer>())
                    foreach (var m in r.sharedMaterials)
                        if (m != null && m.name.EndsWith("_Tundra")) tundra = true;
                if (tundra && AddRockSnow(t.gameObject) > 0) nRock++;
            }
            EditorSceneManager.MarkSceneDirty(rocks.gameObject.scene);
            Debug.Log("[Primal] Kar ortusu: " + nRock + " tundra kayasi");
        }

        static void AddRock(Dictionary<long, List<Vector3>> g, Vector2 p, float r)
        {
            long k = ((long)Mathf.FloorToInt(p.x / 10f) << 32) ^ (uint)Mathf.FloorToInt(p.y / 10f);
            if (!g.TryGetValue(k, out var l)) g[k] = l = new List<Vector3>();
            l.Add(new Vector3(p.x, p.y, r));
        }

        /// <summary>Yeni kaya (yaricap r) mevcut bir kayaya degiyor mu? (yaricaplar toplami + bosluk)</summary>
        static bool RockOverlap(Dictionary<long, List<Vector3>> g, Vector2 p, float r)
        {
            int cx = Mathf.FloorToInt(p.x / 10f), cz = Mathf.FloorToInt(p.y / 10f);
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                if (!g.TryGetValue(((long)(cx + dx) << 32) ^ (uint)(cz + dz), out var l)) continue;
                foreach (var q in l)
                {
                    float need = q.z + r + 0.6f;
                    float ddx = q.x - p.x, ddz = q.y - p.y;
                    if (ddx * ddx + ddz * ddz < need * need) return true;
                }
            }
            return false;
        }

        /// <summary>Gol / nehir suyu, buzul veya donmus gol uzerinde mi? (bitki, kaya, cimen dikilmez)</summary>
        static bool Blocked(float x, float z, float h, float lakeQ)
        {
            var l = NearLake(x, z, out float q);
            if (l != null && q < lakeQ && h < l.level + 0.6f) return true;
            if (RiverQuery(x, z, out var rq) && rq.d < rq.hw + 1.2f && rq.wet > 0.5f) return true;
            return GlacierThickness(x, z) > 0f;
        }

        // Col calilari icin kuru, solgun yaprak malzemeleri
        static readonly Dictionary<Material, Material> _dryMats = new Dictionary<Material, Material>();
        static Material DryVariant(Material src, bool full)
        {
            if (src == null || src.shader == null || src.shader.name != "Primal/LowPolyLit") return src;
            var key = src;
            if (!full) { if (_dryMats.TryGetValue(src, out var hm) && hm != null && hm.name.EndsWith("_Dry2")) return hm; }
            string path = MatFolder + src.name + (full ? "_Dry" : "_Dry2") + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(src);
                if (_previewBuild) m.hideFlags = HideFlags.HideAndDontSave; else AssetDatabase.CreateAsset(m, path);
            }
            m.shader = src.shader;
            m.CopyPropertiesFromMaterial(src);
            var bc = src.HasProperty("_BaseColor") ? src.GetColor("_BaseColor") : Color.white;
            var tint = full ? new Color(1.22f, 0.72f, 0.55f) : new Color(1.12f, 0.86f, 0.7f);
            m.SetColor("_BaseColor", new Color(bc.r * tint.r, bc.g * tint.g, bc.b * tint.b, bc.a));
            m.SetFloat("_Translucency", 0.08f);
            if (!_previewBuild) EditorUtility.SetDirty(m);
            if (!full) _dryMats[src] = m;
            return m;
        }
        static readonly Dictionary<Material, Material> _dryFull = new Dictionary<Material, Material>();
        static void ApplyDry(GameObject go, bool full)
        {
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (full)
                    {
                        if (!_dryFull.TryGetValue(mats[i], out var dm) || dm == null) { dm = DryVariant(mats[i], true); if (mats[i] != null) _dryFull[mats[i]] = dm; }
                        mats[i] = dm;
                    }
                    else mats[i] = DryVariant(mats[i], false);
                }
                r.sharedMaterials = mats;
            }
        }

        static void ApplySnow(GameObject go, float amount)
        {
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) mats[i] = SnowVariant(mats[i], amount);
                r.sharedMaterials = mats;
            }
        }

        static void ApplySnow(GameObject go)
        {
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) mats[i] = SnowVariant(mats[i]);
                r.sharedMaterials = mats;
            }
        }

        static void SaveMesh(Mesh mesh, string name)
        {
            if (_previewBuild) return;   // onizleme: bellekte kalir
            string path = $"{MeshFolder}/{name}.asset";
            if (System.IO.File.Exists(path)) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
