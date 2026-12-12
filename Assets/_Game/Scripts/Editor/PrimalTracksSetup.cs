using System.Collections.Generic;
using System.IO;
using Primal.Gameplay;
using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>
    /// Iz sistemi kurulumu ve gorsel testleri.
    ///  Apply()      : M_Track malzemesini (Primal/Track) hazirlar. Idempotent. Sahneye dokunmaz; PrimalHuntGame.TrackMaterial'a
    ///                 bu malzeme atanmali (PrimalHuntSetup zaten atar). Atanmazsa PrimalTracks yedek malzeme kurar.
    ///  Testler      : atlas PNG, adadaki duz bir yerde tum turlerin izleri, tur basina sentetik iz yolu (gercek iskelet
    ///                 adimlariyla) ve hazir iz yolu (oyun basi) goruntuleri. Gecici gizli nesneler kullanir, sonra siler.
    ///  Ciktilar     : Captures/agents/tracks/.
    /// </summary>
    public static class PrimalTracksSetup
    {
        public const string MatPath = "Assets/_Game/Art/Materials/M_Track.mat";
        public const string OutDir = "D:/unity oyun/primal/Captures/agents/tracks2/";

        public static Material Apply()
        {
            var sh = Shader.Find("Primal/Track");
            var m = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
            if (m == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(MatPath));
                m = new Material(sh);
                AssetDatabase.CreateAsset(m, MatPath);
            }
            if (m.shader != sh) { m.shader = sh; EditorUtility.SetDirty(m); }
            m.enableInstancing = false;
            AssetDatabase.SaveAssetIfDirty(m);
            return m;
        }

        // ================================================================ atlas

        public static string RenderAtlas(int cellPx = 128)
        {
            Directory.CreateDirectory(OutDir);
            int w, h;
            var data = PrimalPrintShapes.Build(cellPx, out w, out h);
            // ham kanallar yerine okunur bir onizleme: soldan isik, nemli taban, kan kirmizi
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            var px = new Color32[w * h];
            Vector3 L = new Vector3(-0.5f, 0.6f, 0.62f).normalized;
            for (int i = 0; i < w * h; i++)
            {
                int cell = (i / w / cellPx) * PrimalPrintShapes.Cols + (i % w) / cellPx;
                float nx = data[i * 4] / 255f * 2f - 1f, ny = data[i * 4 + 1] / 255f * 2f - 1f;
                float nz = Mathf.Sqrt(Mathf.Max(0f, 1f - nx * nx - ny * ny));
                float b = data[i * 4 + 2] / 255f, a = data[i * 4 + 3] / 255f;
                Color soil = new Color(0.55f, 0.45f, 0.33f);
                Color c;
                if (cell >= PrimalPrintShapes.BloodCell0)
                    c = Color.Lerp(soil, new Color(0.42f, 0.02f, 0.015f) * Mathf.Lerp(0.6f, 1.15f, Mathf.Clamp01(b * 1.6f)), a * 0.92f);
                else
                {
                    float hgt = (b - 0.5f) / 0.38f, depth = Mathf.Clamp01(-hgt), rim = Mathf.Clamp01(hgt);
                    float d0 = 0.45f + 0.9f * L.z;
                    float d1 = 0.45f * (1f - depth * 0.5f) + 0.9f * Mathf.Clamp01(nx * L.x + ny * L.y + nz * L.z);
                    float f = (1f + (d1 / d0 - 1f) * 1.25f) * (1f - 0.42f * depth) * (1f + 0.12f * rim);
                    c = soil * Mathf.Lerp(1f, f, a);
                }
                px[i] = c;
            }
            tex.SetPixels32(px);
            tex.Apply();
            string file = OutDir + "atlas_unity.png";
            File.WriteAllBytes(file, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            return file;
        }

        // ================================================================ sahne testleri

        sealed class Rig
        {
            public readonly List<GameObject> Temp = new List<GameObject>();
            public PrimalTracks Tracks;
            public Material Mat;

            public Rig()
            {
                Mat = Apply();
                var go = new GameObject("_tracksTest") { hideFlags = HideFlags.HideAndDontSave };
                Temp.Add(go);
                Tracks = go.AddComponent<PrimalTracks>();
                Tracks.Material = Mat;
                PrimalTracks.EditorBind(Tracks);
                PrimalTracks.BuildAtlasNow(128);
            }

            public void ShowMeshes(float now)
            {
                Tracks.EditorPushGlobals(now, 0f, Vector3.zero);
                foreach (var m in Tracks.EditorBuildMeshes())
                {
                    var go = new GameObject("_tracksMesh") { hideFlags = HideFlags.HideAndDontSave };
                    go.AddComponent<MeshFilter>().sharedMesh = m;
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = Mat;
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    Temp.Add(go);
                }
            }

            public GameObject Spawn(PreySpecies sp, Vector3 pos, Vector3 fwd, float scale)
            {
                var go = (GameObject)Object.Instantiate(sp.Prefab, pos, Quaternion.LookRotation(fwd, Vector3.up));
                go.hideFlags = HideFlags.HideAndDontSave;
                go.transform.localScale = Vector3.one * scale;
                Temp.Add(go);
                return go;
            }

            public void Dispose()
            {
                Tracks.EditorResetForTests();
                PrimalTracks.EditorBind(null);
                for (int i = Temp.Count - 1; i >= 0; i--) if (Temp[i] != null) Object.DestroyImmediate(Temp[i]);
            }
        }

        static PreySpecies Species(string id)
        {
            return AssetDatabase.LoadAssetAtPath<PreySpecies>("Assets/_Game/Data/Species/Species_" + id + ".asset");
        }

        /// <summary>Adada genis, duz, kuru, engelsiz bir yer bul (ayni tohumla hep ayni yer).</summary>
        public static bool FindFlat(float radius, out Vector3 at, int seed = 7)
        {
            var rng = new System.Random(seed);
            for (int t = 0; t < 4000; t++)
            {
                float x = (float)(rng.NextDouble() * 2 - 1) * 450f, z = (float)(rng.NextDouble() * 2 - 1) * 450f;
                float h; Vector3 n;
                if (!PrimalWorld.GroundHeight(new Vector3(x, 300f, z), out h, out n)) continue;
                if (h < 2f || n.y < 0.97f) continue;
                bool ok = true;
                for (int k = 0; k < 12 && ok; k++)
                {
                    float a = k / 12f * Mathf.PI * 2f;
                    Vector3 q = new Vector3(x + Mathf.Cos(a) * radius, 300f, z + Mathf.Sin(a) * radius);
                    float h2; Vector3 n2;
                    if (!PrimalWorld.GroundHeight(q, out h2, out n2) || Mathf.Abs(h2 - h) > radius * 0.12f || n2.y < 0.93f || h2 < 1.5f) ok = false;
                }
                if (!ok) continue;
                if (Physics.CheckSphere(new Vector3(x, h + radius * 0.5f, z), radius * 0.6f, PrimalLayers.ObstacleMask, QueryTriggerInteraction.Ignore)) continue;
                at = new Vector3(x, h, z);
                return true;
            }
            at = Vector3.zero;
            return false;
        }

        /// <summary>Tum turlerin on/arka (sag ve aynali sol) izleri yan yana, gercek boyutlariyla, adadaki zeminde.</summary>
        public static string Gallery()
        {
            Vector3 c;
            if (!FindFlat(14f, out c)) return "duz yer bulunamadi";
            Physics.SyncTransforms();
            var r = new Rig();
            try
            {
                int cols = 5;
                for (int i = 1; i <= PrimalPrintShapes.SpeciesCount; i++)
                {
                    var p = (PrimalPrint)i;
                    float ox = ((i - 1) % cols - (cols - 1) * 0.5f) * 2.6f, oz = -((i - 1) / cols - 1.5f) * 2.6f;
                    for (int k = 0; k < 4; k++)
                    {
                        bool front = k < 2, left = k % 2 == 0;
                        float L = PrimalPrintShapes.DefaultLength(p, front);
                        Vector3 pos = c + new Vector3(ox + (left ? -0.5f : 0.5f) * Mathf.Max(0.4f, L * 1.1f), 0f, oz + (front ? 0.45f : -0.45f) * Mathf.Max(0.5f, L * 1.3f));
                        float h; Vector3 n;
                        PrimalWorld.GroundHeight(pos + Vector3.up * 5f, out h, out n);
                        pos.y = h;
                        PrimalTracks.AddPrint(pos, n, Vector3.forward, L, p, front, left, 0f, 1f, null);
                    }
                }
                r.ShowMeshes(10f);
                return PrimalWorldPreview_Shot(c + new Vector3(0f, 11.5f, -6.5f), c + new Vector3(0, 0, -0.3f), 50f, "gallery");
            }
            finally { r.Dispose(); }
        }

        /// <summary>
        /// Tur icin sentetik iz yolu: hayvan kivrimli bir rotada yurur (ilk yari) ve kosar (ikinci yari); izler GERCEK iskeletin
        /// ayak basma olaylarindan gelir. Rotanin sonunda hayvan durur; kamera arkasindan bakar.
        /// </summary>
        public static string Trail(string id, float hurt = 0f, string tag = "")
        {
            var sp = Species(id);
            if (sp == null || sp.Prefab == null) return id + ": tur yok";
            float br = Mathf.Pow(Mathf.Max(1f, sp.WeightKg), 1f / 3f) * 0.12f;
            Vector3 c;
            if (!FindFlat(Mathf.Clamp(br * 9f, 14f, 32f), out c, 11)) return "duz yer bulunamadi";
            Physics.SyncTransforms();
            var r = new Rig();
            try
            {
                float len = Mathf.Clamp(sp.WalkStride * 9f, 9f, 30f);
                var route = new List<Vector3>();
                for (int i = 0; i <= 60; i++)
                {
                    float t = i / 60f;
                    Vector3 q = c + new Vector3(Mathf.Sin(t * 3.2f) * len * 0.18f, 0f, (t - 0.85f) * len);
                    float h; Vector3 n;
                    PrimalWorld.GroundHeight(q + Vector3.up * 5f, out h, out n);
                    q.y = h;
                    route.Add(q);
                }
                var go = r.Spawn(sp, route[0], (route[1] - route[0]).normalized, 1f);
                var rig = go.GetComponent<PrimalCreatureRig>();
                rig.EditorInit();
                rig.WalkSpeed = sp.WalkSpeed; rig.RunSpeed = sp.RunSpeed; rig.WalkStride = sp.WalkStride; rig.RunStride = sp.RunStride;
                var em = go.AddComponent<PrimalTrailEmitter>();
                em.EditorSetup(rig, sp, 1f);

                // yuru: rota boyunca 60 Hz adimlarla (ilk %55 yurume, sonra tiris/kosu, sonda yavasla)
                float total = 0f;
                for (int i = 1; i < route.Count; i++) total += Vector3.Distance(route[i - 1], route[i]);
                float s = 0f, dt = 1f / 60f, speed = 0f;
                int seg = 0;
                int contacts = 0;
                rig.OnFootContact += _ => contacts++;
                for (int guard = 0; guard < 20000 && seg < route.Count - 1; guard++)
                {
                    float u = s / total;
                    float target = u < 0.55f ? sp.WalkSpeed : (u < 0.9f ? Mathf.Min(sp.RunSpeed * 0.55f, sp.WalkSpeed * 3.5f) : sp.WalkSpeed * 0.8f);
                    speed = Mathf.MoveTowards(speed, target, 6f * dt);
                    s += speed * dt;
                    float acc = 0f; seg = 0;
                    while (seg < route.Count - 1)
                    {
                        float l = Vector3.Distance(route[seg], route[seg + 1]);
                        if (acc + l >= s) break;
                        acc += l; seg++;
                    }
                    if (seg >= route.Count - 1) break;
                    float k = (s - acc) / Mathf.Max(1e-4f, Vector3.Distance(route[seg], route[seg + 1]));
                    Vector3 pos = Vector3.Lerp(route[seg], route[seg + 1], k);
                    Vector3 f = route[seg + 1] - route[seg]; f.y = 0f;
                    go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(f.normalized, Vector3.up));
                    rig.Speed = speed;
                    rig.Pose = speed > sp.WalkSpeed * 2f ? PrimalCreatureRig.HeadPose.Run : PrimalCreatureRig.HeadPose.Neutral;
                    rig.EditorStep(dt);
                }
                if (hurt > 0f) em.EditorBleed(route[route.Count / 3], route[route.Count - 1], hurt, sp.WalkSpeed * 3f);
                // son: dinlenme pozunda dur
                rig.Speed = 0f;
                for (int i = 0; i < 30; i++) rig.EditorStep(dt);
                r.ShowMeshes(Time.realtimeSinceStartup + 5f);

                Vector3 end = go.transform.position;
                float back = Mathf.Clamp(br * 9f, 4.5f, 16f);
                Vector3 eye = end + new Vector3(len * 0.05f, back * 0.75f, -len * 0.55f - back * 0.2f);
                string file = PrimalWorldPreview_Shot(eye, end + new Vector3(0f, 0f, -len * 0.35f), 55f, "trail_" + id + tag);
                return file + "  basma=" + contacts + " iz=" + PrimalTracks.TotalPrints;
            }
            finally { r.Dispose(); }
        }

        /// <summary>Oyun basindaki hazir iz yolu: hayvanin dogdugu yerde biten rota (ustten ve yerden bakis).</summary>
        public static string Pretrail(string id)
        {
            var sp = Species(id);
            if (sp == null || sp.Prefab == null) return id + ": tur yok";
            Vector3 c;
            if (!FindFlat(10f, out c, 23)) return "duz yer bulunamadi";
            Physics.SyncTransforms();
            var r = new Rig();
            try
            {
                var go = r.Spawn(sp, c, Vector3.forward, 1f);
                var rig = go.GetComponent<PrimalCreatureRig>();
                rig.EditorInit();
                var em = go.AddComponent<PrimalTrailEmitter>();
                em.EditorSetup(rig, sp, 1f);
                float now = 2000f;
                var sw = System.Diagnostics.Stopwatch.StartNew();
                int steps = em.EditorPretrail(c, Vector3.forward, now);
                long ms = sw.ElapsedMilliseconds;
                r.ShowMeshes(now);
                string a = PrimalWorldPreview_Shot(c + new Vector3(0f, 60f, -1f), c, 60f, "pretrail_" + id + "_top");
                string b = PrimalWorldPreview_Shot(c + new Vector3(0.5f, 3.2f, 6.5f), c + new Vector3(0f, 0f, -6f), 60f, "pretrail_" + id + "_ground");
                return a + " | " + b + "  iz=" + PrimalTracks.TotalPrints + " parca=" + PrimalTracks.ChunkCount + " adim=" + steps + " sure=" + ms + "ms";
            }
            finally { r.Dispose(); }
        }

        /// <summary>
        /// Ayak-iz hizasi dogrulamasi: duz yolda sabit hizla yurut/kostur; her basista ayak tabaninin yere uzakligini,
        /// ayagin sonraki yarim donguda (dayanma) izden kaymasini ve basis sayisini olc; sonra ustten (yakin) gorsel al.
        /// </summary>
        public static string Verify(string id, bool run)
        {
            var sp = Species(id);
            if (sp == null || sp.Prefab == null) return id + ": tur yok";
            Vector3 c;
            if (!FindFlat(22f, out c, 11)) return "duz yer bulunamadi";
            Physics.SyncTransforms();
            var r = new Rig();
            try
            {
                var go = r.Spawn(sp, c, Vector3.forward, 1f);
                var rig = go.GetComponent<PrimalCreatureRig>();
                rig.EditorInit();
                rig.WalkSpeed = sp.WalkSpeed; rig.RunSpeed = sp.RunSpeed; rig.WalkStride = sp.WalkStride; rig.RunStride = sp.RunStride;
                var em = go.GetComponent<PrimalTrailEmitter>(); if (em == null) em = go.AddComponent<PrimalTrailEmitter>();
                em.EditorSetup(rig, sp, 1f);
                float speed = run ? sp.RunSpeed * 0.8f : sp.WalkSpeed;
                float dt = 1f / 60f;
                int n = rig.LegCount;
                var pend = new List<float[]>();   // {leg, frame, x, z, maxSlide}
                int frame = 0, contacts = 0;
                var perLeg = new int[n];
                float maxHeight = 0f;
                int stanceFrames = 0;
                var hist = new List<Vector3>[n];
                for (int i = 0; i < n; i++) hist[i] = new List<Vector3>();
                rig.OnFootContact += ct =>
                {
                    contacts++; perLeg[ct.Leg]++;
                    float h; Vector3 nn;
                    PrimalWorld.GroundHeight(ct.Tip, out h, out nn);
                    maxHeight = Mathf.Max(maxHeight, Mathf.Abs(ct.Tip.y - h));
                    float back = 0f; var hl = hist[ct.Leg];
                    for (int q = 1; q <= stanceFrames && q <= hl.Count; q++) { Vector3 t0 = hl[hl.Count - q]; back = Mathf.Max(back, Vector2.Distance(new Vector2(t0.x, t0.z), new Vector2(ct.Tip.x, ct.Tip.z))); }
                    pend.Add(new float[] { ct.Leg, frame, ct.Tip.x, ct.Tip.z, back });
                };
                Vector3 pos = c;
                float stride = run ? sp.RunStride : sp.WalkStride;
                stanceFrames = Mathf.RoundToInt(stride / speed * 0.25f / dt);
                for (int i = 0; i < 480; i++)
                {
                    frame = i;
                    pos += Vector3.forward * speed * dt;
                    float h; Vector3 nn;
                    PrimalWorld.GroundHeight(pos + Vector3.up * 5f, out h, out nn);
                    pos.y = h;
                    go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(Vector3.forward, Vector3.up));
                    rig.Speed = speed;
                    rig.Pose = run ? PrimalCreatureRig.HeadPose.Run : PrimalCreatureRig.HeadPose.Neutral;
                    rig.EditorStep(dt);
                    for (int l = 0; l < n; l++) hist[l].Add(rig.LegTipWorld(l));
                    foreach (var p in pend)
                    {
                        int age = frame - (int)p[1];
                        if (age > 0 && age <= stanceFrames)
                        {
                            Vector3 t = rig.LegTipWorld((int)p[0]);
                            p[4] = Mathf.Max(p[4], Vector2.Distance(new Vector2(t.x, t.z), new Vector2(p[2], p[3])));
                        }
                    }
                }
                float worst = 0f, sum = 0f; int cnt = 0;
                for (int i = 0; i < pend.Count - n; i++) { worst = Mathf.Max(worst, pend[i][4]); sum += pend[i][4]; cnt++; }
                r.ShowMeshes(Time.realtimeSinceStartup + 5f);
                Vector3 end = go.transform.position;
                string file = PrimalWorldPreview_Shot(end + new Vector3(0f, 3.2f, -3.0f * Mathf.Max(0.6f, stride * 0.5f)) - Vector3.forward * stride * 0.0f, end - Vector3.forward * stride * 0.6f, 50f, "verify_" + id + (run ? "_run" : "_walk"));
                string legs = ""; for (int i = 0; i < n; i++) legs += perLeg[i] + (i < n - 1 ? "," : "");
                return file + "  basma=" + contacts + " bacak=[" + legs + "] iz=" + PrimalTracks.TotalPrints + " maxYerYuksekligi=" + maxHeight.ToString("F3")
                     + " kayma(ort/max)=" + (sum / Mathf.Max(1, cnt)).ToString("F3") + "/" + worst.ToString("F3") + " adimUzunlugu=" + stride + " beklenen/bacak=" + (480 * dt * speed / stride).ToString("F1");
            }
            finally { r.Dispose(); }
        }

        static string PrimalWorldPreview_Shot(Vector3 eye, Vector3 look, float fov, string name)
        {
            string f = PrimalWorldPreview.Shot(eye, look, fov, "_tmp_tracks_" + name, 1400, 900);
            Directory.CreateDirectory(OutDir);
            string dst = OutDir + name + ".png";
            File.Copy(f, dst, true);
            File.Delete(f);
            return dst;
        }
    }
}
