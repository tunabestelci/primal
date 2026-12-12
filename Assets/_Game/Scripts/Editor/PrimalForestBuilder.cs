using System.Collections.Generic;
using System.IO;
using Primal.Art;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>
    /// Faz 0 "Orman Acikligi" gorsel hedef sahnesini prosedurel olarak kurar.
    /// Menu: Primal > Faz 0 > Orman Acikligini Olustur
    /// Ayni seed ile her calistirmada ayni sonucu verir; eski uretimi silip bastan kurar.
    /// </summary>
    public static class PrimalForestBuilder
    {
        const string MeshFolder = "Assets/_Game/Art/Meshes/Generated";
        const string MatFolder = "Assets/_Game/Art/Materials";
        const string RootName = "== ORMAN (uretilmis) ==";

        const int Seed = 1907;
        const float HalfSize = 95f;     // arazi yaricapi (kare)
        const float Cell = 2.5f;        // ucgen boyu
        const float ClearingRadius = 16f;

        [MenuItem("Primal/Faz 0/Orman Acikligini Olustur")]
        public static void Build()
        {
            EnsureFolder(MeshFolder);

            var matGround = GetMaterial("M_Ground", flat: true, wind: 0f, cullOff: false, rim: 0.12f);
            var matRock = GetMaterial("M_Rock", flat: true, wind: 0f, cullOff: false, rim: 0.2f);
            var matTree = GetMaterial("M_Tree", flat: true, wind: 0.35f, cullOff: false, rim: 0.22f);
            var matGrass = GetMaterial("M_Grass", flat: false, wind: 0.8f, cullOff: true, rim: 0.0f);
            matGrass.SetFloat("_OcclusionStrength", 0.25f);
            var matCloud = GetMaterial("M_Cloud", flat: true, wind: 0f, cullOff: false, rim: 0.35f);
            matCloud.SetColor("_EmissionColor", new Color(0.18f, 0.2f, 0.24f));
            var matFar = GetMaterial("M_FarMountain", flat: true, wind: 0f, cullOff: false, rim: 0.05f);
            var matEmber = GetMaterial("M_Ember", flat: true, wind: 0f, cullOff: false, rim: 0f);
            matEmber.SetColor("_EmissionColor", PrimalPalette.Ember * 3.5f);

            var old = GameObject.Find(RootName);
            if (old != null) Object.DestroyImmediate(old);
            var root = new GameObject(RootName);

            var rng = new System.Random(Seed);

            // 1) Arazi
            var terrainMesh = BuildTerrain(rng);
            SaveMesh(terrainMesh, "Terrain");
            var terrain = CreateObject("Arazi", root.transform, terrainMesh, matGround);
            terrain.AddComponent<MeshCollider>().sharedMesh = terrainMesh;
            terrain.isStatic = true;

            // 2) Uzak daglar (ufuk silueti)
            var far = BuildFarMountains(rng);
            SaveMesh(far, "FarMountains");
            var farGo = CreateObject("Uzak Daglar", root.transform, far, matFar);
            farGo.isStatic = true;
            farGo.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // 3) Model varyasyonlari
            var pines = new List<Mesh>();
            var broads = new List<Mesh>();
            var rocks = new List<Mesh>();
            var bushes = new List<Mesh>();
            for (int i = 0; i < 4; i++) { var m = BuildPine(new System.Random(Seed + 100 + i)); SaveMesh(m, "Pine_" + i); pines.Add(m); }
            for (int i = 0; i < 4; i++) { var m = BuildBroadleaf(new System.Random(Seed + 200 + i)); SaveMesh(m, "Broadleaf_" + i); broads.Add(m); }
            for (int i = 0; i < 5; i++) { var m = BuildRock(new System.Random(Seed + 300 + i)); SaveMesh(m, "Rock_" + i); rocks.Add(m); }
            for (int i = 0; i < 3; i++) { var m = BuildBush(new System.Random(Seed + 400 + i)); SaveMesh(m, "Bush_" + i); bushes.Add(m); }

            // 4) Agaclar
            var treeRoot = new GameObject("Agaclar").transform; treeRoot.SetParent(root.transform);
            var placed = new List<Vector3>();
            int treeCount = 0;
            for (int attempt = 0; attempt < 12000 && treeCount < 340; attempt++)
            {
                float x = Range(rng, -HalfSize + 4, HalfSize - 4);
                float z = Range(rng, -HalfSize + 4, HalfSize - 4);
                float r = new Vector2(x, z).magnitude;
                if (r < ClearingRadius + 3f) continue;
                // aciklik kenarinda seyrek, uzakta sik: aciklik ormanla cevrili hissettirsin
                float density = Mathf.InverseLerp(ClearingRadius + 3f, ClearingRadius + 16f, r);
                density *= 0.6f + 0.4f * Mathf.PerlinNoise(x * 0.04f + 11f, z * 0.04f + 7f);
                if (rng.NextDouble() > density) continue;
                if (Slope(x, z) > 0.55f) continue;
                if (TooClose(placed, x, z, 3.6f)) continue;
                placed.Add(new Vector3(x, 0, z));

                bool pine = Mathf.PerlinNoise(x * 0.02f + 50f, z * 0.02f) > 0.45f;
                var mesh = pine ? pines[rng.Next(pines.Count)] : broads[rng.Next(broads.Count)];
                var go = CreateObject(pine ? "Cam" : "Agac", treeRoot, mesh, matTree);
                go.transform.position = new Vector3(x, Height(x, z) - 0.15f, z);
                go.transform.rotation = Quaternion.Euler(0, Range(rng, 0, 360), 0);
                float s = Range(rng, 0.85f, 1.3f);
                go.transform.localScale = new Vector3(s, s * Range(rng, 0.9f, 1.15f), s);
                var cap = go.AddComponent<CapsuleCollider>();
                cap.radius = 0.35f; cap.height = 4f; cap.center = new Vector3(0, 2f, 0);
                go.isStatic = true;
                treeCount++;
            }

            // Aciklik icinde cerceve olusturan birkac agac
            Vector3[] framing = { new Vector3(-12f, 0, 9f), new Vector3(13f, 0, -6f), new Vector3(-6f, 0, -14f) };
            foreach (var f in framing)
            {
                var go = CreateObject("Agac (aciklik)", treeRoot, broads[rng.Next(broads.Count)], matTree);
                go.transform.position = new Vector3(f.x, Height(f.x, f.z) - 0.15f, f.z);
                go.transform.rotation = Quaternion.Euler(0, Range(rng, 0, 360), 0);
                go.transform.localScale = Vector3.one * Range(rng, 1.1f, 1.35f);
                var cap = go.AddComponent<CapsuleCollider>();
                cap.radius = 0.4f; cap.height = 4f; cap.center = new Vector3(0, 2f, 0);
                go.isStatic = true;
                placed.Add(f);
            }

            // 5) Kayalar
            var rockRoot = new GameObject("Kayalar").transform; rockRoot.SetParent(root.transform);
            int rockCount = 0;
            for (int attempt = 0; attempt < 3000 && rockCount < 70; attempt++)
            {
                float x = Range(rng, -HalfSize + 3, HalfSize - 3);
                float z = Range(rng, -HalfSize + 3, HalfSize - 3);
                float r = new Vector2(x, z).magnitude;
                if (r < 7f) continue;
                if (TooClose(placed, x, z, 2.5f)) continue;
                bool big = rng.NextDouble() < 0.18;
                float s = big ? Range(rng, 2.2f, 4.2f) : Range(rng, 0.5f, 1.4f);
                var go = CreateObject(big ? "Buyuk Kaya" : "Kaya", rockRoot, rocks[rng.Next(rocks.Count)], matRock);
                go.transform.position = new Vector3(x, Height(x, z) - s * 0.25f, z);
                go.transform.rotation = Quaternion.Euler(Range(rng, -8, 8), Range(rng, 0, 360), Range(rng, -8, 8));
                go.transform.localScale = new Vector3(s * Range(rng, 0.9f, 1.3f), s, s * Range(rng, 0.9f, 1.3f));
                var mc = go.AddComponent<MeshCollider>(); mc.convex = true;
                go.isStatic = true;
                placed.Add(new Vector3(x, 0, z));
                rockCount++;
            }

            // 6) Calilar
            var bushRoot = new GameObject("Calilar").transform; bushRoot.SetParent(root.transform);
            int bushCount = 0;
            for (int attempt = 0; attempt < 3000 && bushCount < 90; attempt++)
            {
                float x = Range(rng, -HalfSize + 3, HalfSize - 3);
                float z = Range(rng, -HalfSize + 3, HalfSize - 3);
                float r = new Vector2(x, z).magnitude;
                if (r < ClearingRadius - 2f) continue;
                if (TooClose(placed, x, z, 1.6f)) continue;
                var go = CreateObject("Cali", bushRoot, bushes[rng.Next(bushes.Count)], matTree);
                float s = Range(rng, 0.7f, 1.4f);
                go.transform.position = new Vector3(x, Height(x, z) - 0.1f, z);
                go.transform.rotation = Quaternion.Euler(0, Range(rng, 0, 360), 0);
                go.transform.localScale = new Vector3(s, s * Range(rng, 0.8f, 1.1f), s);
                go.isStatic = true;
                bushCount++;
            }

            // 7) Cimen + cicek obekleri (parca parca birlestirilmis)
            var grassRoot = new GameObject("Cimenler").transform; grassRoot.SetParent(root.transform);
            BuildGrassChunks(grassRoot, matGrass, rng);

            // 8) Bulutlar
            BuildClouds(root.transform, matCloud, new System.Random(Seed + 900));

            // 9) Kamp atesi
            BuildCampfire(root.transform, matRock, matTree, matEmber, rocks[0], rng);

            // 10) Kamera: aciklikta goz hizasindan ormana bakis
            var cam = Camera.main;
            if (cam != null)
            {
                var camPos = new Vector3(4f, 0, -9f);
                camPos.y = Height(camPos.x, camPos.z) + 1.7f;
                cam.transform.position = camPos;
                cam.transform.rotation = Quaternion.Euler(4f, 20f, 0f);
            }

            var spawn = GameObject.Find("PlayerSpawn") ?? new GameObject("PlayerSpawn");
            spawn.transform.position = new Vector3(0, Height(0, -6f) + 0.1f, -6f);

            EditorSceneManager.MarkSceneDirty(root.scene);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Primal] Orman olusturuldu: {treeCount + framing.Length} agac, {rockCount} kaya, {bushCount} cali.");
        }

        // ==================================================================
        // Arazi

        public static float Height(float x, float z)
        {
            float r = Mathf.Sqrt(x * x + z * z);
            float n1 = Fbm(x * 0.018f + 100f, z * 0.018f + 100f, 3) * 7f;
            float n2 = Fbm(x * 0.07f + 300f, z * 0.07f + 300f, 2) * 1.2f;
            float hills = n1 + n2;
            float clearing = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(ClearingRadius - 2f, ClearingRadius + 22f, r));
            float inner = Fbm(x * 0.08f, z * 0.08f, 2) * 1.0f;
            float h = Mathf.Lerp(inner, hills, clearing);
            // Kenarlarda yukselen tepeler: aciklik bir canak gibi hissettirsin
            float rim = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(55f, 92f, r)) * (14f + Fbm(x * 0.03f + 7f, z * 0.03f + 3f, 2) * 10f);
            return h + rim;
        }

        static float Slope(float x, float z)
        {
            const float e = 1f;
            float hx = Height(x + e, z) - Height(x - e, z);
            float hz = Height(x, z + e) - Height(x, z - e);
            var n = new Vector3(-hx, 2f * e, -hz).normalized;
            return 1f - n.y;
        }

        static Mesh BuildTerrain(System.Random rng)
        {
            int cells = Mathf.RoundToInt(HalfSize * 2f / Cell);
            var pts = new Vector3[cells + 1, cells + 1];
            for (int iz = 0; iz <= cells; iz++)
            for (int ix = 0; ix <= cells; ix++)
            {
                float x = -HalfSize + ix * Cell;
                float z = -HalfSize + iz * Cell;
                bool edge = ix == 0 || iz == 0 || ix == cells || iz == cells;
                if (!edge)
                {
                    // ucgenler kusursuz izgara gibi durmasin
                    x += Range(rng, -0.35f, 0.35f) * Cell;
                    z += Range(rng, -0.35f, 0.35f) * Cell;
                }
                pts[ix, iz] = new Vector3(x, Height(x, z), z);
            }

            var b = new FlatMeshBuilder();
            for (int iz = 0; iz < cells; iz++)
            for (int ix = 0; ix < cells; ix++)
            {
                var p00 = pts[ix, iz]; var p10 = pts[ix + 1, iz];
                var p01 = pts[ix, iz + 1]; var p11 = pts[ix + 1, iz + 1];
                if (((ix + iz) & 1) == 0)
                {
                    AddGroundTri(b, p00, p01, p11, rng);
                    AddGroundTri(b, p00, p11, p10, rng);
                }
                else
                {
                    AddGroundTri(b, p00, p01, p10, rng);
                    AddGroundTri(b, p01, p11, p10, rng);
                }
            }
            return b.ToMesh("Terrain");
        }

        static void AddGroundTri(FlatMeshBuilder b, Vector3 a, Vector3 c1, Vector3 c2, System.Random rng)
        {
            var center = (a + c1 + c2) / 3f;
            var n = Vector3.Cross(c1 - a, c2 - a).normalized;
            float slope = 1f - n.y;
            float pick = Mathf.PerlinNoise(center.x * 0.09f + 40f, center.z * 0.09f + 40f);
            Color col = pick < 0.38f ? PrimalPalette.GrassB : pick < 0.68f ? PrimalPalette.GrassA : PrimalPalette.GrassC;
            float dry = Mathf.PerlinNoise(center.x * 0.03f + 90f, center.z * 0.03f + 20f);
            if (dry > 0.68f) col = Color.Lerp(col, PrimalPalette.GrassDry, 0.6f);
            if (slope > 0.32f) col = Color.Lerp(col, PrimalPalette.Dirt, Mathf.InverseLerp(0.32f, 0.5f, slope));
            if (slope > 0.55f) col = PrimalPalette.Vary(PrimalPalette.RockWarm, 0.05f, rng);
            // kamp atesi etrafinda ezilmis toprak
            float rc = new Vector2(center.x - 1.5f, center.z - 2f).magnitude;
            if (rc < 4.5f) col = Color.Lerp(PrimalPalette.Dirt, col, Mathf.InverseLerp(2.5f, 4.5f, rc));
            b.AddTri(a, c1, c2, PrimalPalette.Vary(col, 0.07f, rng));
        }

        static Mesh BuildFarMountains(System.Random rng)
        {
            var b = new FlatMeshBuilder();
            int count = 26;
            for (int i = 0; i < count; i++)
            {
                float a = i * Mathf.PI * 2f / count + Range(rng, -0.08f, 0.08f);
                float dist = Range(rng, 175f, 235f);
                var basePos = new Vector3(Mathf.Cos(a) * dist, -6f, Mathf.Sin(a) * dist);
                float rad = Range(rng, 38f, 70f);
                float h = Range(rng, 34f, 70f);
                var col = rng.NextDouble() < 0.5 ? PrimalPalette.MountainA : PrimalPalette.MountainB;
                b.AddCone(basePos, rad, h, 9, col, rng, 0.45f, 0, 0, 0f);
                // yanina daha alcak bir omuz: duzgun piramit gibi durmasin
                var tangent = new Vector3(-Mathf.Sin(a), 0, Mathf.Cos(a));
                var shoulder = basePos + tangent * rad * Range(rng, -0.7f, 0.7f) + basePos.normalized * Range(rng, -15f, 10f);
                b.AddCone(shoulder, rad * Range(rng, 0.55f, 0.8f), h * Range(rng, 0.45f, 0.7f), 8, PrimalPalette.Vary(col, 0.06f, rng), rng, 0.45f, 0, 0, 0f);
            }
            return b.ToMesh("FarMountains");
        }

        // ==================================================================
        // Modeller

        static Mesh BuildPine(System.Random rng)
        {
            var b = new FlatMeshBuilder();
            float trunkH = Range(rng, 1.2f, 1.7f);
            b.AddFrustum(Vector3.zero + Vector3.down * 0.3f, 0.32f, 0.22f, trunkH + 0.3f, 6, PrimalPalette.Bark, rng, 0.2f, 0, 0.05f, false);
            int tiers = rng.Next(3, 5);
            float y = trunkH;
            float radius = Range(rng, 1.9f, 2.3f);
            float total = trunkH + tiers * 1.3f + 1.2f;
            Color[] greens = { PrimalPalette.PineA, PrimalPalette.PineB, PrimalPalette.PineC };
            for (int t = 0; t < tiers; t++)
            {
                float h = radius * Range(rng, 1.05f, 1.3f);
                var col = greens[rng.Next(greens.Length)];
                b.AddCone(new Vector3(Range(rng, -0.1f, 0.1f), y, Range(rng, -0.1f, 0.1f)), radius, h, 7, col, rng, 0.25f,
                    Mathf.Clamp01(y / total) * 0.6f, Mathf.Clamp01((y + h) / total));
                y += h * 0.48f;
                radius *= Range(rng, 0.72f, 0.8f);
            }
            return b.ToMesh("Pine");
        }

        static Mesh BuildBroadleaf(System.Random rng)
        {
            var b = new FlatMeshBuilder();
            float trunkH = Range(rng, 2.4f, 3.2f);
            var lean = new Vector3(Range(rng, -0.35f, 0.35f), 0, Range(rng, -0.35f, 0.35f));
            b.AddFrustum(Vector3.down * 0.3f, 0.38f, 0.2f, trunkH + 0.3f, 6, PrimalPalette.Bark, rng, 0.2f, 0, 0.08f, false, false, lean);
            var top = new Vector3(lean.x, trunkH, lean.z);
            // bir iki dal
            for (int i = 0; i < 2; i++)
            {
                float a = Range(rng, 0, Mathf.PI * 2f);
                var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                b.AddFrustum(top - Vector3.up * 0.8f, 0.13f, 0.06f, 1.1f, 5, PrimalPalette.BarkDark, rng, 0.1f, 0.05f, 0.2f, true, false, d * 0.9f);
            }
            Color[] greens = { PrimalPalette.LeafA, PrimalPalette.LeafB, PrimalPalette.LeafC };
            int blobs = rng.Next(3, 5);
            float maxY = trunkH + 3.5f;
            for (int i = 0; i < blobs; i++)
            {
                var c = top + new Vector3(Range(rng, -1.3f, 1.3f), Range(rng, 0.6f, 1.9f), Range(rng, -1.3f, 1.3f));
                float s = Range(rng, 1.35f, 1.9f);
                var baseCol = greens[rng.Next(greens.Length)];
                b.AddBlob(c, new Vector3(s, s * Range(rng, 0.75f, 0.95f), s), 1, 0.14f,
                    n => PrimalPalette.Vary(n.y > 0.55f ? Color.Lerp(baseCol, PrimalPalette.GrassTip, 0.25f) : baseCol, 0.05f, rng),
                    rng, p => Mathf.Clamp01(p.y / maxY));
            }
            return b.ToMesh("Broadleaf");
        }

        static Mesh BuildRock(System.Random rng)
        {
            var b = new FlatMeshBuilder();
            var baseCol = rng.NextDouble() < 0.5 ? PrimalPalette.RockA : PrimalPalette.RockB;
            b.AddBlob(Vector3.up * 0.35f, new Vector3(1f, 0.68f, Range(rng, 0.8f, 1.1f)), 1, 0.22f,
                n => n.y > 0.72f && rng.NextDouble() < 0.7 ? PrimalPalette.Vary(PrimalPalette.Moss, 0.06f, rng) : PrimalPalette.Vary(baseCol, 0.07f, rng),
                rng);
            return b.ToMesh("Rock");
        }

        static Mesh BuildBush(System.Random rng)
        {
            var b = new FlatMeshBuilder();
            int blobs = rng.Next(2, 4);
            for (int i = 0; i < blobs; i++)
            {
                var c = new Vector3(Range(rng, -0.5f, 0.5f), Range(rng, 0.35f, 0.6f), Range(rng, -0.5f, 0.5f));
                float s = Range(rng, 0.55f, 0.85f);
                var baseCol = rng.NextDouble() < 0.5 ? PrimalPalette.LeafC : PrimalPalette.LeafA;
                b.AddBlob(c, new Vector3(s, s * 0.8f, s), 1, 0.15f,
                    n => PrimalPalette.Vary(n.y > 0.5f ? Color.Lerp(baseCol, PrimalPalette.GrassTip, 0.2f) : baseCol, 0.05f, rng),
                    rng, p => Mathf.Clamp01(p.y / 1.2f) * 0.6f);
            }
            return b.ToMesh("Bush");
        }

        // ==================================================================
        // Cimen

        static void BuildGrassChunks(Transform parent, Material mat, System.Random rng)
        {
            const float chunk = 24f;
            const float grassRadius = 70f;
            int idx = 0;
            for (float cz = -grassRadius; cz < grassRadius; cz += chunk)
            for (float cx = -grassRadius; cx < grassRadius; cx += chunk)
            {
                var b = new FlatMeshBuilder();
                var chunkCenter = new Vector3(cx + chunk * 0.5f, 0, cz + chunk * 0.5f);
                chunkCenter.y = Height(chunkCenter.x, chunkCenter.z);
                int tufts = 0;
                for (int i = 0; i < 1500; i++)
                {
                    float x = cx + (float)rng.NextDouble() * chunk;
                    float z = cz + (float)rng.NextDouble() * chunk;
                    float r = new Vector2(x, z).magnitude;
                    if (r > grassRadius) continue;
                    // obek obek: gurultu esigi
                    float patch = Mathf.PerlinNoise(x * 0.11f + 500f, z * 0.11f + 500f);
                    if (patch < 0.38f) continue;
                    if (Slope(x, z) > 0.35f) continue;
                    float rc = new Vector2(x - 1.5f, z - 2f).magnitude;
                    if (rc < 3.2f) continue;
                    var p = new Vector3(x, Height(x, z) - 0.04f, z) - chunkCenter;
                    float flowerRoll = (float)rng.NextDouble();
                    AddTuft(b, p, rng, patch);
                    if (flowerRoll < 0.07f) AddFlower(b, p + new Vector3(Range(rng, -0.2f, 0.2f), 0, Range(rng, -0.2f, 0.2f)), rng);
                    tufts++;
                }
                if (tufts == 0) continue;
                var mesh = b.ToMesh("GrassChunk_" + idx);
                SaveMesh(mesh, "GrassChunk_" + idx);
                var go = CreateObject("Cimen Parca " + idx, parent, mesh, mat);
                go.transform.position = chunkCenter;
                go.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                go.isStatic = true;
                idx++;
            }
        }

        static void AddTuft(FlatMeshBuilder b, Vector3 p, System.Random rng, float lushness)
        {
            int blades = rng.Next(4, 7);
            var baseCol = PrimalPalette.Vary(PrimalPalette.GrassB, 0.05f, rng);
            var tipCol = PrimalPalette.Vary(Color.Lerp(PrimalPalette.GrassC, PrimalPalette.GrassTip, (float)rng.NextDouble()), 0.05f, rng);
            float heightMul = Mathf.Lerp(0.7f, 1.25f, lushness);
            for (int i = 0; i < blades; i++)
            {
                float a = Range(rng, 0, Mathf.PI * 2f);
                var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                var side = new Vector3(-dir.z, 0, dir.x);
                float w = Range(rng, 0.06f, 0.1f);
                float h = Range(rng, 0.28f, 0.55f) * heightMul;
                var basePos = p + dir * Range(rng, 0f, 0.12f);
                var tip = basePos + Vector3.up * h + dir * Range(rng, 0.08f, 0.22f);
                b.AddTriColors(basePos - side * w, tip, basePos + side * w, baseCol, tipCol, baseCol, Vector3.up, 0f, 1f, 0f);
            }
        }

        static void AddFlower(FlatMeshBuilder b, Vector3 p, System.Random rng)
        {
            Color[] cols = { PrimalPalette.FlowerPink, PrimalPalette.FlowerYellow, PrimalPalette.FlowerWhite, PrimalPalette.FlowerPurple };
            var col = cols[rng.Next(cols.Length)];
            float h = Range(rng, 0.35f, 0.55f);
            var stemCol = PrimalPalette.GrassB;
            b.AddTriColors(p + new Vector3(-0.02f, 0, 0), p + Vector3.up * h, p + new Vector3(0.02f, 0, 0), stemCol, stemCol, stemCol, Vector3.up, 0, 0.8f, 0);
            // cicek basi: kucuk bes yaprakli yildiz
            var c = p + Vector3.up * h;
            float r = Range(rng, 0.07f, 0.11f);
            for (int i = 0; i < 5; i++)
            {
                float a0 = i * Mathf.PI * 2f / 5f;
                float a1 = a0 + Mathf.PI * 2f / 5f;
                var p0 = c + new Vector3(Mathf.Cos(a0), 0.15f, Mathf.Sin(a0)) * r;
                var p1 = c + new Vector3(Mathf.Cos(a1), 0.15f, Mathf.Sin(a1)) * r;
                b.AddTriColors(c, p1, p0, col, col, col, Vector3.up, 0.8f, 0.8f, 0.8f);
            }
        }

        // ==================================================================
        // Bulutlar

        static void BuildClouds(Transform parent, Material mat, System.Random rng)
        {
            var cloudRoot = new GameObject("Bulutlar").transform;
            cloudRoot.SetParent(parent);
            var meshes = new List<Mesh>();
            for (int v = 0; v < 4; v++)
            {
                var b = new FlatMeshBuilder();
                int puffs = rng.Next(3, 6);
                float span = 0f;
                for (int i = 0; i < puffs; i++)
                {
                    float s = Range(rng, 5f, 9f) * (i == puffs / 2 ? 1.3f : 1f);
                    var c = new Vector3(span, Range(rng, -0.5f, 1.5f), Range(rng, -2f, 2f));
                    b.AddBlob(c, new Vector3(s, s * 0.55f, s * 0.8f), 1, 0.12f,
                        n => n.y < -0.3f ? new Color(0.86f, 0.89f, 0.95f) : new Color(1f, 1f, 1f), rng);
                    span += s * Range(rng, 0.9f, 1.3f);
                }
                var mesh = b.ToMesh("Cloud_" + v);
                SaveMesh(mesh, "Cloud_" + v);
                meshes.Add(mesh);
            }
            for (int i = 0; i < 16; i++)
            {
                float a = Range(rng, 0, Mathf.PI * 2f);
                float d = Range(rng, 70f, 210f);
                var go = CreateObject("Bulut", cloudRoot, meshes[rng.Next(meshes.Count)], mat);
                go.transform.position = new Vector3(Mathf.Cos(a) * d, Range(rng, 55f, 85f), Mathf.Sin(a) * d);
                go.transform.rotation = Quaternion.Euler(0, Range(rng, 0, 360), 0);
                go.transform.localScale = Vector3.one * Range(rng, 0.8f, 1.5f);
                go.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        // ==================================================================
        // Kamp atesi

        static void BuildCampfire(Transform parent, Material rockMat, Material woodMat, Material emberMat, Mesh rockMesh, System.Random rng)
        {
            var center = new Vector3(1.5f, 0, 2f);
            center.y = Height(center.x, center.z);
            var fire = new GameObject("Kamp Atesi").transform;
            fire.SetParent(parent);
            fire.position = center;

            for (int i = 0; i < 9; i++)
            {
                float a = i * Mathf.PI * 2f / 9f;
                var go = CreateObject("Tas", fire, rockMesh, rockMat);
                go.transform.localPosition = new Vector3(Mathf.Cos(a) * 0.85f, -0.08f, Mathf.Sin(a) * 0.85f);
                go.transform.localRotation = Quaternion.Euler(0, Range(rng, 0, 360), 0);
                go.transform.localScale = Vector3.one * Range(rng, 0.32f, 0.42f);
            }

            var wood = new FlatMeshBuilder();
            for (int i = 0; i < 4; i++)
            {
                float a = i * Mathf.PI * 0.5f + 0.4f;
                var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                // kutukler ortada birlesen cadir gibi
                wood.AddFrustum(d * 0.55f, 0.08f, 0.06f, 0.6f, 5, PrimalPalette.BarkDark, rng, 0.1f, 0, 0, true, true, -d * 0.5f);
            }
            var woodMesh = wood.ToMesh("CampfireWood");
            SaveMesh(woodMesh, "CampfireWood");
            CreateObject("Odunlar", fire, woodMesh, woodMat);

            var ember = new FlatMeshBuilder();
            ember.AddBlob(Vector3.up * 0.05f, new Vector3(0.42f, 0.12f, 0.42f), 1, 0.25f, n => PrimalPalette.Ember, rng);
            var emberMesh = ember.ToMesh("CampfireEmber");
            SaveMesh(emberMesh, "CampfireEmber");
            var emberGo = CreateObject("Kor", fire, emberMesh, emberMat);
            emberGo.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var lightGo = new GameObject("Ates Isigi");
            lightGo.transform.SetParent(fire);
            lightGo.transform.localPosition = new Vector3(0, 0.8f, 0);
            var l = lightGo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(1f, 0.55f, 0.25f);
            l.intensity = 2.5f;
            l.range = 7f;
            l.shadows = LightShadows.None;
        }

        // ==================================================================
        // Yardimcilar

        static GameObject CreateObject(string name, Transform parent, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        static Material GetMaterial(string name, bool flat, float wind, bool cullOff, float rim)
        {
            string path = $"{MatFolder}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            var shader = Shader.Find("Primal/LowPolyLit");
            if (mat == null)
            {
                mat = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;
            mat.SetFloat("_UseVertexColor", 1f);
            mat.SetFloat("_FlatShading", flat ? 1f : 0f);
            if (flat) mat.EnableKeyword("_FLATSHADING_ON"); else mat.DisableKeyword("_FLATSHADING_ON");
            mat.SetFloat("_WindStrength", wind);
            mat.SetFloat("_Cull", cullOff ? 0f : 2f);
            mat.SetFloat("_RimStrength", rim);
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static void SaveMesh(Mesh mesh, string name)
        {
            string path = $"{MeshFolder}/{name}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        static bool TooClose(List<Vector3> pts, float x, float z, float minDist)
        {
            float m2 = minDist * minDist;
            foreach (var p in pts)
            {
                float dx = p.x - x, dz = p.z - z;
                if (dx * dx + dz * dz < m2) return true;
            }
            return false;
        }

        static float Range(System.Random rng, float min, float max) => min + (float)rng.NextDouble() * (max - min);

        static float Fbm(float x, float z, int octaves)
        {
            float sum = 0, amp = 1, freq = 1, norm = 0;
            for (int i = 0; i < octaves; i++)
            {
                sum += (Mathf.PerlinNoise(x * freq, z * freq) * 2f - 1f) * amp;
                norm += amp;
                amp *= 0.5f;
                freq *= 2.03f;
            }
            return sum / norm;
        }
    }
}
