using System.Collections.Generic;
using Primal.Gameplay;
using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>(blood c15) Edit modu denetimleri: kesit yuzu (sentetik guduk), zemin golleri (cimen / kum). DebugClock ile.</summary>
    public static class PrimalBloodC15
    {
        public const string Dir = "D:/unity oyun/primal/Captures/agents/blood15/c15/";
        static Camera cam; static RenderTexture rt; static readonly List<GameObject> made = new List<GameObject>();

        static void Open(int w, int h, float fov)
        {
            var g = new GameObject("C15Cam") { hideFlags = HideFlags.HideAndDontSave };
            cam = g.AddComponent<Camera>(); cam.enabled = false; cam.fieldOfView = fov; cam.nearClipPlane = 0.02f; cam.farClipPlane = 600f;
            var m = Camera.main; if (m != null) { cam.clearFlags = m.clearFlags; cam.backgroundColor = m.backgroundColor; }
            rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 }; cam.targetTexture = rt;
        }
        static void Close()
        {
            if (cam != null) Object.DestroyImmediate(cam.gameObject); RenderTexture.active = null; if (rt != null) Object.DestroyImmediate(rt);
            foreach (var g in made) if (g != null) Object.DestroyImmediate(g); made.Clear();
            PrimalLiquid.DebugClock = float.NaN;
        }
        static Texture2D Snap(Vector3 at, Vector3 from)
        {
            cam.transform.position = from; cam.transform.LookAt(at); cam.Render(); RenderTexture.active = rt;
            var t = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); t.Apply(); RenderTexture.active = null; return t;
        }
        static void Sheet(string file, List<Texture2D> l, int cols)
        {
            int w = l[0].width, h = l[0].height, rows = (l.Count + cols - 1) / cols;
            var o = new Texture2D(w * cols + (cols - 1) * 4, h * rows + (rows - 1) * 4, TextureFormat.RGB24, false);
            var fill = new Color32[o.width * o.height]; for (int i = 0; i < fill.Length; i++) fill[i] = new Color32(230, 230, 230, 255); o.SetPixels32(fill);
            for (int i = 0; i < l.Count; i++) { o.SetPixels32((i % cols) * (w + 4), (rows - 1 - i / cols) * (h + 4), w, h, l[i].GetPixels32()); Object.DestroyImmediate(l[i]); }
            o.Apply(); System.IO.Directory.CreateDirectory(Dir); System.IO.File.WriteAllBytes(Dir + file, o.EncodeToPNG()); Object.DestroyImmediate(o); l.Clear();
        }
        static Vector3 Ground(Vector3 p)
        {
            RaycastHit h; if (Physics.Raycast(p + Vector3.up * 60f, Vector3.down, out h, 200f, PrimalLayers.GroundMask, QueryTriggerInteraction.Ignore)) return h.point; return p;
        }
        static Material Mat(Color c) { var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { hideFlags = HideFlags.HideAndDontSave }; m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", 0.25f); return m; }

        /// <summary>Sentetik guduk: yerde yatan R yaricapli silindir 'boyun', ucunda kirmizi et kesiti; normal yatayda yaw, yukari tilt (derece).
        /// CutRelease cagrilir (gercek yol), times sn'de iki gorunus.</summary>
        public static string Stump(Vector3 at, float yaw, float tilt, float R, float[] times, string file)
        {
            Open(420, 320, 40f); var la = new List<Texture2D>(); var lb = new List<Texture2D>(); string s = "";
            try
            {
                PrimalFx.IgnoreCamDistance = true; Random.InitState(5);
                PrimalLiquid.DebugClock = 100f; PrimalLiquid.PushClock(); PrimalLiquid.I.ClearAll();
                Vector3 g = Ground(at);
                Vector3 N = Quaternion.Euler(-tilt, yaw, 0f) * Vector3.forward;
                float len = R * 5f;
                Vector3 C = g + Vector3.up * (R + 0.01f + Mathf.Max(0f, N.y) * len * 0.5f);
                var neck = GameObject.CreatePrimitive(PrimitiveType.Cylinder); neck.hideFlags = HideFlags.HideAndDontSave; made.Add(neck); Object.DestroyImmediate(neck.GetComponent<Collider>());
                neck.transform.position = C - N * len * 0.5f; neck.transform.rotation = Quaternion.FromToRotation(Vector3.up, N); neck.transform.localScale = new Vector3(R * 2f, len * 0.5f, R * 2f);
                neck.GetComponent<Renderer>().sharedMaterial = Mat(new Color(0.42f, 0.27f, 0.16f));
                var cap = GameObject.CreatePrimitive(PrimitiveType.Cylinder); cap.hideFlags = HideFlags.HideAndDontSave; made.Add(cap); Object.DestroyImmediate(cap.GetComponent<Collider>());
                cap.transform.position = C - N * 0.002f; cap.transform.rotation = neck.transform.rotation; cap.transform.localScale = new Vector3(R * 1.96f, 0.002f, R * 1.96f);
                cap.GetComponent<Renderer>().sharedMaterial = Mat(new Color(0.45f, 0.06f, 0.06f));
                var piece = new GameObject("C15Piece") { hideFlags = HideFlags.HideAndDontSave }; made.Add(piece); piece.transform.position = C + N * 0.5f;
                PrimalLiquid.I.CutRelease(C, N, R, piece.transform, neck.transform);
                Vector3 gp = Vector3.down - N * Vector3.Dot(Vector3.down, N); Vector3 sd = Vector3.Cross(N, Vector3.up).normalized;
                float t = 100f;
                foreach (float tt in times)
                {
                    while (t < 100f + tt - 1e-4f) { t += 1f / 30f; PrimalLiquid.DebugClock = t; PrimalLiquid.PushClock(); PrimalLiquid.I.Tick(); }
                    la.Add(Snap(C + gp * R * 0.3f, C + (N * 1f + sd * 0.45f + Vector3.up * 0.25f).normalized * R * 5.5f));
                    lb.Add(Snap(C - N * R * 0.7f + gp * R * 0.2f, C - N * R * 0.7f + (sd * 1f + N * 0.4f + Vector3.down * 0.05f).normalized * R * 6.5f));
                    s += tt + "s verts " + PrimalLiquid.LastVerts + "; ";
                }
                la.AddRange(lb); Sheet(file, la, times.Length);
            }
            finally { Close(); }
            return s + " stumps " + PrimalLiquid.I.StumpCount;
        }

        /// <summary>Zeminde akan kan: p noktasina rate L/sn (damla damla) dur sn boyunca; times'da ust + alcak gorunus.</summary>
        public static string Pool(Vector3 at, float rate, float dur, float[] times, string file, float camD = 2.4f)
        {
            Open(420, 320, 45f); var la = new List<Texture2D>(); var lb = new List<Texture2D>(); string s = "";
            try
            {
                PrimalFx.IgnoreCamDistance = true; Random.InitState(7);
                PrimalLiquid.DebugClock = 100f; PrimalLiquid.PushClock(); PrimalLiquid.I.ClearAll();
                Vector3 g = Ground(at); float t = 100f, acc = 0f;
                foreach (float tt in times)
                {
                    while (t < 100f + tt - 1e-4f)
                    {
                        t += 1f / 30f; PrimalLiquid.DebugClock = t; PrimalLiquid.PushClock();
                        if (t - 100f < dur) { acc += rate / 30f; if (acc > 0.004f) { PrimalLiquid.I.Feed(g + new Vector3(Random.Range(-0.02f, 0.02f), 0f, Random.Range(-0.02f, 0.02f)), acc); acc = 0f; } }
                        PrimalLiquid.I.Tick();
                    }
                    la.Add(Snap(g, g + new Vector3(0.3f, camD, -0.5f)));
                    lb.Add(Snap(g, g + new Vector3(camD * 0.75f, camD * 0.28f, -camD * 0.35f)));
                    s += tt + "s " + PrimalLiquid.I.PoolStats() + " | ";
                }
                la.AddRange(lb); Sheet(file, la, times.Length);
            }
            finally { Close(); }
            return s;
        }

        /// <summary>Sahil noktasi bul (su seviyesinin hemen ustu, duz): kum golu testi icin.</summary>
        public static string FindBeach(Vector3 near, float rmax)
        {
            float wl = PrimalWorld.WaterLevel; var rng = new System.Random(3);
            for (int i = 0; i < 4000; i++)
            {
                float a = (float)rng.NextDouble() * 6.283f, r = (float)rng.NextDouble() * rmax;
                Vector3 p = near + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r); RaycastHit h;
                if (!Physics.Raycast(p + Vector3.up * 200f, Vector3.down, out h, 400f, PrimalLayers.GroundMask, QueryTriggerInteraction.Ignore)) continue;
                if (h.point.y < wl + 0.5f || h.point.y > wl + 1.4f || h.normal.y < 0.97f) continue;
                return h.point.ToString("F2");
            }
            return "yok";
        }

        // ================================================================ (c15 fix r2) oyun ici denetim
        public const string R2 = "D:/unity oyun/primal/Captures/agents/blood15/r2/";
        static string Rn(string f, Vector3 target, Vector3 from, float fov) { PrimalWoundsPlay.Dir = R2; System.IO.Directory.CreateDirectory(R2); return PrimalWoundsPlay.Render(f, target, from, fov); }

        /// <summary>Kacan hayvan (yapay zeka acik) secs sn; iz: ust (6 m), goz hizasi boyunca, goz hizasi asagi.</summary>
        public static string Flee(string sp, float secs, int fps, string tag)
        {
            PrimalFx.IgnoreCamDistance = true; PrimalWoundsPlay.Dir = R2;
            var v = PrimalWoundsPlay.Find(sp); if (v == null) return "yok " + sp;
            string bone = null; float best = 0f;
            foreach (var cc in v.GetComponentsInChildren<CapsuleCollider>())
            {
                float r = cc.radius * cc.transform.lossyScale.x * (cc.name.Contains("Spine") || cc.name.Contains("Chest") ? 2f : 1f);
                if (r > best) { best = r; bone = cc.name; }
            }
            string res = PrimalWoundsPlay.Throw(sp, bone, 90f, 18f, 22f, false, tag + "_hit");
            if (PrimalWoundsPlay.Shots.Count == 0) return "atis yok: " + res;
            var sh = PrimalWoundsPlay.Shots[PrimalWoundsPlay.Shots.Count - 1]; if (sh.Prey == null) return "hayvan yok: " + res;
            var pr = sh.Prey; var path = new List<Vector3>(); path.Add(pr.transform.position);
            int cf = Time.captureFramerate; Time.captureFramerate = fps; float end = Time.time + secs; int n = 0;
            PrimalLiquid.TrailStains = 0;
            while (Time.time < end && n < 3000) { EditorApplication.Step(); n++; if (pr == null) break; if (n % 3 == 0) path.Add(pr.transform.position); }
            Time.captureFramerate = cf;
            if (pr == null) return "hayvan gitti";
            float L = 0f; int mi = 0; for (int i = 1; i < path.Count; i++) { L += Vector3.Distance(path[i - 1], path[i]); if (L < 10f) mi = i; }
            Vector3 m = Ground(path[mi]), d = path[Mathf.Min(path.Count - 1, mi + 2)] - path[Mathf.Max(0, mi - 2)]; d.y = 0f; d = d.sqrMagnitude > 1e-4f ? d.normalized : Vector3.forward;
            Vector3 sd = Vector3.Cross(Vector3.up, d);
            string o = Rn(tag + "_top6.png", m, m + Vector3.up * 6f + sd * 0.6f - d * 0.8f, 60f);
            o += " " + Rn(tag + "_eye_follow.png", Ground(m + d * 4f), Ground(m - d * 2.5f) + Vector3.up * 1.7f + sd * 0.3f, 60f);
            o += " " + Rn(tag + "_eye_down.png", Ground(m + d * 1.5f), Ground(m - d * 1.0f) + Vector3.up * 1.7f - sd * 0.4f, 60f);
            var bl = pr.GetComponent<PrimalBleeder>();
            return res + " | moved " + L.ToString("F1") + " m in " + n + " steps; stains " + PrimalLiquid.TrailStains + " fails " + PrimalLiquid.DropFails + "; " + (bl != null ? bl.Report() : "no bleeder") + " | " + o;
        }

        /// <summary>Son hayvani durdur, secs izle, yandan 3 m / 5 m goz hizasi + yara yakini + gol.</summary>
        public static string StandWatch(float secs, int fps, string tag)
        {
            if (PrimalWoundsPlay.Shots.Count == 0) return "atis yok";
            var sh = PrimalWoundsPlay.Shots[PrimalWoundsPlay.Shots.Count - 1]; if (sh.Prey == null) return "hayvan yok";
            sh.Prey.enabled = false;
            var rb = sh.Prey.GetComponent<Rigidbody>(); if (rb != null && !rb.isKinematic) rb.linearVelocity = Vector3.zero;
            int cf = Time.captureFramerate; Time.captureFramerate = fps; float end = Time.time + secs; int n = 0;
            while (Time.time < end && n < 3000) { EditorApplication.Step(); n++; }
            Time.captureFramerate = cf;
            PrimalWoundsPlay.Dir = R2;
            string a = PrimalWoundsPlay.Close(sh, tag + "_wound");
            var smr = sh.Prey.GetComponentInChildren<SkinnedMeshRenderer>(); Bounds b = smr.bounds;
            Vector3 side = sh.Prey.transform.right; if (sh.Spear != null && Vector3.Dot(sh.Spear.transform.position - b.center, side) < 0f) side = -side;
            Vector3 tg = new Vector3(b.center.x, Mathf.Lerp(b.min.y, b.center.y, 0.45f), b.center.z), g = Ground(b.center + side * (b.extents.magnitude * 0.0f));
            a += " " + Rn(tag + "_side3.png", tg, Ground(b.center + side * (3f + Mathf.Min(b.extents.x, b.extents.z))) + Vector3.up * 1.7f, 55f);
            a += " " + Rn(tag + "_side5.png", tg, Ground(b.center + side * (5f + Mathf.Min(b.extents.x, b.extents.z))) + Vector3.up * 1.7f - sh.Prey.transform.forward * 1f, 55f);
            Vector3 pg = Ground(b.center + side * Mathf.Min(b.extents.x, b.extents.z) * 0.6f);
            a += " " + Rn(tag + "_pool_eye.png", pg, Ground(pg + side * 3.2f) + Vector3.up * 1.7f, 50f);
            a += " " + Rn(tag + "_pool_top.png", pg, pg + side * 1.2f + Vector3.up * 3.2f, 55f);
            var bl = sh.Prey.GetComponent<PrimalBleeder>();
            return "steps " + n + "; " + PrimalLiquid.I.PoolStats() + "; " + (bl != null ? bl.Report() : "no bleeder") + " | " + a;
        }

        /// <summary>Gercek bicak kesimi (PrimalHandsPlay), sonra kesit yuzu t=1/5/11 sn (dis kamera, eller haric) + genis.</summary>
        public static string Cut(string sp, string kind, int n, int stepsPer)
        {
            PrimalFx.IgnoreCamDistance = true;
            PrimalHandsPlay.Dir = R2 + "cut/"; System.IO.Directory.CreateDirectory(PrimalHandsPlay.Dir);
            int s0 = PrimalLiquid.I.StumpCount;
            string r = PrimalHandsPlay.RunCut(sp, kind, "rc", n, stepsPer);
            int guard = 0; while (PrimalLiquid.I.StumpCount <= s0 && guard++ < 40) PrimalHandsPlay.Step(15);
            Vector3 c, nn; float R;
            if (!PrimalLiquid.I.StumpPose(out c, out nn, out R)) return r + " | NO STUMP";
            r += " | stump " + PrimalLiquid.I.StumpInfo();
            float t0 = Time.time; float[] ts = { 1f, 5f, 11f };
            Vector3 sd = Vector3.Cross(nn, Vector3.up); if (sd.sqrMagnitude < 0.01f) sd = Vector3.right; sd.Normalize();
            foreach (float t in ts)
            {
                while (Time.time - t0 < t) PrimalHandsPlay.Step(10);
                PrimalLiquid.I.StumpPose(out c, out nn, out R);
                string k = "t" + t.ToString("F0");
                PrimalHandsPlay.Ext("stump_front_" + k, c + (nn * 1f + Vector3.up * 0.25f).normalized * Mathf.Max(0.55f, R * 5f), c);
                PrimalHandsPlay.Ext("stump_side_" + k, c + (nn * 0.6f + sd * 0.8f + Vector3.up * 0.3f).normalized * Mathf.Max(0.6f, R * 5.5f), c - nn * R * 0.5f);
            }
            PrimalHandsPlay.Ext("stump_wide", c + (nn * 0.8f + Vector3.up * 1.3f + sd * 0.4f).normalized * 3f, c - nn * 0.6f);
            return r + " | " + PrimalLiquid.I.StumpInfo() + " | " + PrimalLiquid.I.PoolStats();
        }
    }
}