using System.Collections.Generic;
using System.IO;
using Primal.Gameplay;
using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>Kan ve yara gorsel testi. EDIT modunda calisir (play kilidi gerekmez): PrimalLiquid.DebugClock ile zaman elle
    /// ilerletilir, her sey DontSave nesnelerle yapilir ve sonunda silinir.</summary>
    public static class PrimalBloodShots
    {
        public const string Dir = "D:/unity oyun/primal/Captures/agents/blood/";
        static Camera cam; static RenderTexture rt;
        static readonly List<GameObject> made = new List<GameObject>();

        static void Open(int w, int h, float fov)
        {
            var g = new GameObject("BloodCam") { hideFlags = HideFlags.HideAndDontSave };
            cam = g.AddComponent<Camera>(); cam.enabled = false; cam.fieldOfView = fov; cam.nearClipPlane = 0.02f; cam.farClipPlane = 900f;
            var m = Camera.main;
            if (m != null)
            {
                var a = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(m); var b = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(cam);
                b.renderPostProcessing = a.renderPostProcessing; b.antialiasing = a.antialiasing;
                cam.clearFlags = m.clearFlags; cam.backgroundColor = m.backgroundColor;
            }
            rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt;
            PrimalFx.IgnoreCamDistance = true;
            made.Add(g);
        }

        static void Close()
        {
            PrimalLiquid.I.ClearAll(); PrimalLiquid.DebugClock = float.NaN; PrimalFx.IgnoreCamDistance = false;
            Object.DestroyImmediate(PrimalLiquid.I.gameObject);
            foreach (var g in made) if (g != null) Object.DestroyImmediate(g);
            made.Clear();
            RenderTexture.active = null; Object.DestroyImmediate(rt);
        }

        static Texture2D Snap()
        {
            cam.Render();
            RenderTexture.active = rt;
            var t = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            t.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); t.Apply(); RenderTexture.active = null;
            return t;
        }

        static void Sheet(string file, List<Texture2D> l, int cols)
        {
            int w = l[0].width, h = l[0].height, rows = (l.Count + cols - 1) / cols;
            var o = new Texture2D(w * cols + (cols - 1) * 4, h * rows + (rows - 1) * 4, TextureFormat.RGB24, false);
            for (int i = 0; i < l.Count; i++) { o.SetPixels32((i % cols) * (w + 4), (rows - 1 - i / cols) * (h + 4), w, h, l[i].GetPixels32()); Object.DestroyImmediate(l[i]); }
            o.Apply(); File.WriteAllBytes((file.Contains("/") ? "D:/unity oyun/primal/Captures/agents/" : Dir) + file, o.EncodeToPNG()); Object.DestroyImmediate(o); l.Clear();
        }

        static Vector3 Ground(Vector3 p)
        {
            var t = Terrain.activeTerrain;
            RaycastHit hit;
            if (Physics.Raycast(new Vector3(p.x, 400f, p.z), Vector3.down, out hit, 900f, PrimalLayers.GroundMask)) return hit.point;
            if (t != null) p.y = t.SampleHeight(p) + t.transform.position.y;
            return p;
        }

        static void Look(Vector3 at, Vector3 from, float dist) { cam.transform.position = at + from.normalized * dist; cam.transform.LookAt(at); }

        static void Run(float from, float to, float fps) { for (float t = from; t < to - 1e-4f; t += 1f / fps) { PrimalLiquid.DebugClock = t; PrimalLiquid.I.Tick(); } }

        /// <summary>Fiskirma seridi: bos alanda. n kare, dt araliklarla; fps simulasyon hizi.</summary>
        public static string Spurt(string file, Vector3 at, float sev, float t0, float dt, int n, float fps, float dist, int w = 480, int h = 300)
        {
            Open(w, h, 40f); var l = new List<Texture2D>(); string s = "";
            try
            {
                Random.InitState(5);
                Vector3 g = Ground(at), p = g + Vector3.up * 1.25f;
                PrimalLiquid.DebugClock = 100f; PrimalLiquid.I.ClearAll();
                PrimalFx.BloodHit(p, Vector3.right, sev, null, 1f);
                Look(p + Vector3.right * 0.75f * (0.6f + sev) + Vector3.down * 0.45f, new Vector3(0.1f, 0.22f, -1f), dist);
                float t = 100f, worst = 0f;
                for (int i = 0; i < n; i++)
                {
                    float to = 100f + t0 + i * dt;
                    while (t < to - 1e-4f) { PrimalLiquid.DebugClock = t; PrimalLiquid.I.Tick(); worst = Mathf.Max(worst, PrimalLiquid.LastMs); t += 1f / fps; }
                    l.Add(Snap());
                    s += PrimalLiquid.LastVerts + " ";
                }
                Sheet(file, l, 4);
                s += "worst ms " + worst.ToString("F2");
            }
            finally { Close(); }
            return s;
        }

        // ------------------------------------------------------------------ hayvan uzerinde

        static Transform Find(Transform t, string n)
        {
            if (t.name == n) return t;
            for (int i = 0; i < t.childCount; i++) { var r = Find(t.GetChild(i), n); if (r != null) return r; }
            return null;
        }

        /// <summary>Prefabdan DontSave kopya: yakin kurk malzemeleri, fizik/yapay zeka kapali.</summary>
        static PrimalWounds Animal(string species, Vector3 at, out SkinnedMeshRenderer smr)
        {
            var pf = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Creatures/" + species + ".prefab");
            var g = (GameObject)Object.Instantiate(pf, Ground(at), Quaternion.identity); g.hideFlags = HideFlags.HideAndDontSave; made.Add(g);
            smr = g.GetComponentInChildren<SkinnedMeshRenderer>();
            var lod = g.GetComponent<PrimalFurLod>();
            if (lod != null && lod.Near != null && lod.Near.Length > 0) smr.sharedMaterials = PrimalFurLod.Fit(lod.Near, smr.sharedMesh.subMeshCount);
            smr.updateWhenOffscreen = true; smr.forceMatrixRecalculationPerRender = true;
            PrimalRestUV.Ensure(smr);
            Physics.SyncTransforms();
            return g.AddComponent<PrimalWounds>();
        }

        /// <summary>Dinlenme noktasinin dunya yeri ve normali (en yakin koseden).</summary>
        static void World(SkinnedMeshRenderer smr, Vector3 rest, out Vector3 p, out Vector3 n)
        {
            var m = smr.sharedMesh; var v = PrimalRestUV.Read(m); var bw = m.boneWeights; int b = 0; float bd = float.MaxValue;
            for (int i = 0; i < v.Length; i++) { float d = (v[i] - rest).sqrMagnitude; if (d < bd) { bd = d; b = i; } }
            var mt = PrimalLiquid.Skin(smr.bones, m.bindposes, ref bw[b]); p = mt.MultiplyPoint3x4(rest); n = mt.MultiplyVector(m.normals[b]).normalized;
        }

        /// <summary>Derideki nokta: from tarafindan at yuksekligine en yakin kose (collider degil gercek mesh).</summary>
        static Vector3 SkinAt(SkinnedMeshRenderer smr, Vector3 from, Vector3 at)
        {
            var bk = new Mesh(); smr.BakeMesh(bk, true); var v = bk.vertices; var m = smr.transform.localToWorldMatrix; Vector3 dir = (from - at); dir.y = 0f; dir.Normalize();
            float best = -1e9f; Vector3 r = at;
            for (int i = 0; i < v.Length; i++) { Vector3 p = m.MultiplyPoint3x4(v[i]), q = p - at; float al = Vector3.Dot(q, dir), off = (q - dir * al).magnitude; float s = al - off * 8f; if (s > best) { best = s; r = p; } }
            Object.DestroyImmediate(bk); return r;
        }

        static Vector3 Flank(GameObject g, float up, float fwd)
        {
            var t = g.transform; var b = PrimalButcherShots.BoundsOf(g); var sp = Find(t, "Spine") ?? t;
            Vector3 from = sp.position + t.forward * fwd + Vector3.up * up - t.right * (b.extents.magnitude + 1f), dir = t.right; float bd = float.MaxValue; Vector3 r = sp.position;
            foreach (var h in Physics.RaycastAll(from, dir, b.extents.magnitude * 2f + 2f)) if (h.collider.transform.IsChildOf(t) && h.distance < bd) { bd = h.distance; r = h.point; }
            return r;
        }

        /// <summary>Govdeden asagi akan kan: mizrak yarasi acilir, n kare.</summary>
        public static string Body(string file, string species, Vector3 at, float sev, float t0, float dt, int n, float distK, int w = 440, int h = 480)
        {
            Open(w, h, 34f); var l = new List<Texture2D>(); string s = "";
            try
            {
                Random.InitState(3); PrimalLiquid.DebugClock = 100f; PrimalLiquid.PushClock(); PrimalLiquid.I.ClearAll();
                SkinnedMeshRenderer smr; var wo = Animal(species, at, out smr); var g = wo.gameObject; var b = PrimalButcherShots.BoundsOf(g);
                Vector3 p = Flank(g, b.extents.y * 0.12f, 0f);
                var bone = wo.AddMark(p, PrimalWoundMarks.Mark.Spear, Vector3.up, sev, Mathf.Clamp(wo.BodySize / 3f, 0.9f, 2.1f));
                wo.Push(); Vector3 wp, wn; World(smr, wo.Wounds[0].Pos, out wp, out wn);
                PrimalFx.BloodHit(wp, wn, sev, bone, 1f);
                s = "L=" + (wo.Wounds[0].RunB.w * wo.MetersPerRest).ToString("F2") + "m ";
                float d = b.extents.y * distK;
                Look(wp - Vector3.up * d * 0.17f, (Vector3.Dot(wn, g.transform.right) > 0f ? g.transform.right : -g.transform.right) + g.transform.forward * 0.35f + Vector3.up * 0.12f, d);
                float t = 100f;
                for (int i = 0; i < n; i++)
                {
                    float to = 100f + t0 + i * dt;
                    while (t < to - 1e-4f) { PrimalLiquid.DebugClock = t; PrimalLiquid.PushClock(); PrimalLiquid.I.Tick(); t += 1f / 30f; }
                    wo.Push(); l.Add(Snap()); s += PrimalLiquid.LastVerts + " ";
                }
                Sheet(file, l, 5);
            }
            finally { Close(); }
            return s;
        }

        /// <summary>Kesim: bicak cizgisi boyunca kan, sonra kopus ipleri.</summary>
        public static string Cut(string file, string species, Vector3 at, float distK, int w = 440, int h = 340)
        {
            Open(w, h, 34f); var l = new List<Texture2D>(); string s = "";
            try
            {
                Random.InitState(3); PrimalLiquid.DebugClock = 100f; PrimalLiquid.PushClock(); PrimalLiquid.I.ClearAll();
                SkinnedMeshRenderer smr; var wo = Animal(species, at, out smr); var g = wo.gameObject; var b = PrimalButcherShots.BoundsOf(g);
                float e = b.extents.y; Transform sp = Find(g.transform, "Spine") ?? g.transform; Vector3 nm = -g.transform.right;
                Vector3 a = SkinAt(smr, sp.position + nm * 3f, sp.position + Vector3.up * e * 0.02f), c = SkinAt(smr, sp.position + nm * 3f, sp.position - Vector3.up * e * 0.36f);
                Look((a + c) * 0.5f - Vector3.up * e * 0.15f, nm + g.transform.forward * 0.4f + Vector3.up * 0.15f, e * distK);
                Vector3 cm = SkinAt(smr, sp.position + nm * 3f, sp.position - Vector3.up * e * 0.17f), cb = cm * 2f - (a + c) * 0.5f;       // puruzsuz egri (el yolu)
                float t = 100f; const int N = 12;
                var piece = GameObject.CreatePrimitive(PrimitiveType.Sphere); piece.hideFlags = HideFlags.HideAndDontSave; made.Add(piece); Object.DestroyImmediate(piece.GetComponent<Collider>());
                piece.transform.localScale = Vector3.one * e * 0.16f; piece.GetComponent<Renderer>().sharedMaterial = smr.sharedMaterials[0]; piece.SetActive(false); Vector3 mid = (a + c) * 0.5f; bool rel = false;
                for (int i = 0; i < N; i++)
                {
                    float to = 100f + (i < 7 ? 0.3f + i * 0.4f : 2.8f + (i - 6) * 0.14f);
                    while (t < to - 1e-4f)
                    {
                        PrimalLiquid.DebugClock = t; PrimalLiquid.PushClock();
                        float q = (t - 100f) / 2.8f;
                        if (q < 1f) PrimalFx.CutFlow(a, Vector3.Lerp(Vector3.Lerp(a, cb, q), Vector3.Lerp(cb, c, q), q), nm, q, Mathf.Abs(Mathf.Sin(q * 20f)), g.transform);
                        else
                        {
                            piece.SetActive(true); float k = t - 102.8f; piece.transform.position = mid + nm * (0.14f * e + k * 0.9f) - Vector3.up * (k * k * 1.5f);
                            if (!rel) { rel = true; PrimalFx.CutRelease(mid, nm, e * 0.22f, piece.transform, g.transform); }
                        }
                        PrimalLiquid.I.Tick(); t += 1f / 60f;
                    }
                    l.Add(Snap()); s += PrimalLiquid.LastVerts + " ";
                }
                Sheet(file, l, 4);
            }
            finally { Close(); }
            return s;
        }

        /// <summary>Round 15: uzun kesim (cutT sn) + birakma sonrasi; kareler 'times' (sn, kesim baslangicindan). Govde olu sayilir (les).
        /// Ust satir yakin (kesik), alt satir zemin (gol).</summary>
        public static string CutLong(string file, string species, Vector3 at, float distK, float cutT, float[] times, int w = 400, int h = 320)
        {
            Open(w, h, 34f); var l = new List<Texture2D>(); var lg = new List<Texture2D>(); string s = "";
            try
            {
                Random.InitState(3); PrimalLiquid.DebugClock = 100f; PrimalLiquid.PushClock(); PrimalLiquid.I.ClearAll(); PrimalBleeder.FedLitres = 0f;
                SkinnedMeshRenderer smr; var wo = Animal(species, at, out smr); var g = wo.gameObject; var b = PrimalButcherShots.BoundsOf(g);
                var bl = g.AddComponent<PrimalBleeder>(); bl.DebugDead = true; bl.DebugQ = 0f;
                float e = b.extents.y; Transform sp = Find(g.transform, "Spine") ?? g.transform; Vector3 nm = -g.transform.right;
                Vector3 a = SkinAt(smr, sp.position + nm * 3f, sp.position + Vector3.up * e * 0.02f), c = SkinAt(smr, sp.position + nm * 3f, sp.position - Vector3.up * e * 0.36f);
                Vector3 cm = SkinAt(smr, sp.position + nm * 3f, sp.position - Vector3.up * e * 0.17f), cb = cm * 2f - (a + c) * 0.5f;
                Vector3 gp = Ground((a + c) * 0.5f + nm * 0.3f);
                float t = 100f;
                var piece = GameObject.CreatePrimitive(PrimitiveType.Sphere); piece.hideFlags = HideFlags.HideAndDontSave; made.Add(piece); Object.DestroyImmediate(piece.GetComponent<Collider>());
                piece.transform.localScale = Vector3.one * e * 0.16f; piece.GetComponent<Renderer>().sharedMaterial = smr.sharedMaterials[0]; piece.SetActive(false); Vector3 mid = (a + c) * 0.5f; bool rel = false;
                for (int i = 0; i < times.Length; i++)
                {
                    float to = 100f + times[i];
                    while (t < to - 1e-4f)
                    {
                        PrimalLiquid.DebugClock = t; PrimalLiquid.PushClock();
                        float q = (t - 100f) / cutT;
                        // el ileri geri: kesik ucu sinus ile ilerler (gercek testere hareketi)
                        if (q < 1f) { float qq = Mathf.Clamp01(q + 0.03f * Mathf.Sin((t - 100f) * 7f)); PrimalFx.CutFlow(a, Vector3.Lerp(Vector3.Lerp(a, cb, qq), Vector3.Lerp(cb, c, qq), qq), nm, qq, Mathf.Sin((t - 100f) * 7f), g.transform, g.transform.forward); }
                        else
                        {
                            float k = t - 100f - cutT;
                            if (k < 1.2f) { piece.SetActive(true); piece.transform.position = mid + nm * (0.14f * e + k * 0.5f) + Vector3.up * (k * 0.2f); }
                            else piece.SetActive(false);
                            if (!rel) { rel = true; PrimalFx.CutRelease(mid, nm, e * 0.22f, piece.transform, g.transform); }
                        }
                        bl.Tick(); PrimalLiquid.I.Tick(); t += 1f / 60f;
                    }
                    Look((a + c) * 0.5f - Vector3.up * e * 0.15f, nm + g.transform.forward * 0.4f + Vector3.up * 0.15f, e * distK); l.Add(Snap());
                    Look(gp, nm * 0.6f + g.transform.forward * 0.5f + Vector3.up * 1.0f, e * distK * 1.1f); lg.Add(Snap());
                    s += times[i] + "s: " + PrimalLiquid.I.PoolStats() + " | ";
                }
                l.AddRange(lg); Sheet(file, l, times.Length);
                s += bl.Report();
            }
            finally { Close(); PrimalLiquid.DebugClock = float.NaN; }
            return s;
        }

        /// <summary>Desen sayfasi: her saldiran icin taze ve izlesmis hali yan yana (ust satir taze, alt satir iz). ages: iyilesme 0..1 satirlari.</summary>
        public static string Marks(string file, string victim, Vector3 at, string[] attackers, float[] ages, float sev, float inf = 0f, int w = 300, int h = 300)
        {
            Open(w, h, 30f); var l = new List<Texture2D>(); string s = "";
            try
            {
                for (int r = 0; r < ages.Length; r++)
                    for (int i = 0; i < attackers.Length; i++)
                    {
                        Random.InitState(7); PrimalLiquid.DebugClock = 100f; PrimalLiquid.PushClock(); PrimalLiquid.I.ClearAll();
                        SkinnedMeshRenderer smr; var wo = Animal(victim, at, out smr); var g = wo.gameObject; var b = PrimalButcherShots.BoundsOf(g);
                        string id = attackers[i]; bool pounce = id.EndsWith("*"); id = id.TrimEnd('*');
                        PrimalWoundMarks.Mark mk = id == "Spear" ? PrimalWoundMarks.Mark.Spear : (id == "Knife" ? PrimalWoundMarks.Mark.Knife : PrimalWoundMarks.For(id, 0, pounce));
                        var apf = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Creatures/" + id + ".prefab"); float sc = apf != null ? apf.transform.localScale.x : 1.3f;
                        wo.AddMark(Flank(g, b.extents.y * 0.1f, 0f), mk, Vector3.up, sev, sc);
                        if (wo.Wounds.Count == 0) { s += id + " YOK; "; l.Add(Snap()); made.Remove(g); Object.DestroyImmediate(g); continue; }
                        var o = wo.Wounds[0]; o.Born = wo.Now - ages[r] * PrimalWounds.HealHours; o.T0 = 100f - 2.5f - ages[r] * 100f; wo.Wounds[0] = o; wo.Infection = inf;
                        PrimalLiquid.I.ClearAll(); wo.Push();
                        Vector3 p, n; World(smr, o.Pos, out p, out n); float half = o.Radius * wo.MetersPerRest;
                        Look(p - Vector3.up * half * 0.2f, n + Vector3.up * 0.1f, half * 5.2f);
                        l.Add(Snap()); if (r == 0) s += mk + " " + (half * 200f).ToString("F0") + "cm; ";
                        made.Remove(g); Object.DestroyImmediate(g);
                    }
                Sheet(file, l, attackers.Length);
            }
            finally { Close(); }
            return s;
        }

        /// <summary>Goz cukuru: tur basina bir kare.</summary>
        public static string Eyes(string file, string[] sp, Vector3 at, float age, int w = 400, int h = 340)
        {
            Open(w, h, 30f); var l = new List<Texture2D>(); string s = "";
            try
            {
                foreach (var id in sp)
                {
                    PrimalLiquid.DebugClock = 100f; PrimalLiquid.PushClock();
                    SkinnedMeshRenderer smr; var wo = Animal(id, at, out smr); var g = wo.gameObject;
                    wo.AddEye(true); PrimalLiquid.DebugClock = 104f; PrimalLiquid.PushClock();
                    if (wo.Wounds.Count > 0)
                    {
                        var o = wo.Wounds[0]; o.Born = wo.Now - age * PrimalWounds.HealHours; wo.Wounds[0] = o; wo.Push();
                        Vector3 p, n; World(smr, o.Pos, out p, out n); Vector3 side = Mathf.Sign(Vector3.Dot(p - g.transform.position, g.transform.right)) * g.transform.right; float r = o.Radius * wo.MetersPerRest;
                        Look(p, side + g.transform.forward * 0.45f + Vector3.up * 0.1f, r * 14f); s += id + " r=" + r.ToString("F3") + "; ";
                    }
                    l.Add(Snap()); made.Remove(g); Object.DestroyImmediate(g);
                }
                Sheet(file, l, Mathf.Min(4, sp.Length));
            }
            finally { Close(); }
            return s;
        }

        public const string Dir15 = "D:/unity oyun/primal/Captures/agents/blood15/";

        /// <summary>Round 15: hayvan yanindan kanar (akis q0*exp(-t/tau) L/sn, ya da olu sizinti); times (sn) anlarinda kare.
        /// Ust satir yandan-yukaridan, alt satir tepeden. Her kare: yerdeki hacim ve alan.</summary>
        public static string Bleed(string file, string species, Vector3 at, float q0, float tau, float[] times, float camDist, bool dead, float sev, float yaw = 0f)
        {
            Open(420, 330, 40f); var l = new List<Texture2D>(); var top = new List<Texture2D>(); string s = "";
            try
            {
                Random.InitState(3); PrimalLiquid.DebugClock = 100f; PrimalLiquid.PushClock(); PrimalLiquid.I.ClearAll(); PrimalBleeder.FedLitres = 0f;
                SkinnedMeshRenderer smr; var wo = Animal(species, at, out smr); var g = wo.gameObject; g.transform.rotation = Quaternion.Euler(0f, yaw, 0f); Physics.SyncTransforms();
                var b = PrimalButcherShots.BoundsOf(g);
                Vector3 p = Flank(g, b.extents.y * 0.12f, 0f);
                wo.AddMark(p, PrimalWoundMarks.Mark.Spear, Vector3.up, sev, Mathf.Clamp(wo.BodySize / 3f, 0.9f, 2.1f));
                if (wo.Wounds.Count == 0) return "yara yok";
                wo.Push();
                var bl = g.AddComponent<PrimalBleeder>(); bl.DebugQ = q0; bl.DebugDead = dead;
                Vector3 wp, wn; World(smr, wo.Wounds[0].Pos, out wp, out wn);
                Vector3 side = Vector3.Dot(wn, g.transform.right) > 0f ? g.transform.right : -g.transform.right, gr = Ground(wp);
                Vector3 aim = gr + side * camDist * 0.12f;
                float t = 100f;
                foreach (float tm in times)
                {
                    float to = 100f + tm;
                    while (t < to - 1e-4f)
                    {
                        PrimalLiquid.DebugClock = t; PrimalLiquid.PushClock();
                        if (!dead) bl.DebugQ = q0 * Mathf.Exp(-(t - 100f) / tau);
                        bl.Tick(); PrimalLiquid.I.Tick(); t += 1f / 30f;
                    }
                    wo.Push();
                    Look(aim + Vector3.up * 0.15f, side * 1f + g.transform.forward * 0.45f + Vector3.up * 0.75f, camDist); l.Add(Snap());
                    Look(aim, side * 0.25f + Vector3.up * 1f + g.transform.forward * 0.05f, camDist * 1.25f); top.Add(Snap());
                    s += tm + "s: fed " + PrimalBleeder.FedLitres.ToString("F2") + " L, " + PrimalLiquid.I.PoolStats() + " | ";
                }
                l.AddRange(top); Sheet(file, l, times.Length);
                // yakin: alcak acidan parlaklik, kenar, renk
                Look(aim + Vector3.up * 0.02f, side * 1f - g.transform.forward * 0.3f + Vector3.up * 0.42f, camDist * 0.42f); l.Add(Snap());
                Look(aim + Vector3.up * 0.02f, -side * 0.15f + g.transform.forward * 1f + Vector3.up * 0.5f, camDist * 0.5f); l.Add(Snap());
                Sheet(file.Replace(".png", "_close.png"), l, 2);
                s += " lost " + bl.Lost.ToString("F2") + " L; " + bl.Report();
            }
            finally { Close(); }
            return s;
        }

        /// <summary>Zemin noktasi arama: merkez etrafinda r yaricapinda egimi [a0,a1] derece olan ilk acik yer.</summary>
        public static string FindSlope(Vector3 c, float r, float a0, float a1)
        {
            for (int i = 0; i < 4000; i++)
            {
                float ang = i * 2.39996f, rr = r * Mathf.Sqrt(i / 4000f);
                Vector3 q = c + new Vector3(Mathf.Cos(ang) * rr, 0f, Mathf.Sin(ang) * rr); RaycastHit h;
                if (!Physics.Raycast(new Vector3(q.x, 400f, q.z), Vector3.down, out h, 900f, ~0, QueryTriggerInteraction.Ignore)) continue;
                if (((1 << h.collider.gameObject.layer) & PrimalLayers.GroundMask) == 0 || h.point.y < 1f) continue;
                float a = Vector3.Angle(h.normal, Vector3.up); if (a < a0 || a > a1) continue;
                bool ok = true;
                for (int k = 0; k < 8 && ok; k++) { Vector3 o = h.point + Quaternion.Euler(0f, k * 45f, 0f) * Vector3.forward * 1.5f; RaycastHit h2; if (!Physics.Raycast(o + Vector3.up * 30f, Vector3.down, out h2, 60f, ~0, QueryTriggerInteraction.Ignore) || ((1 << h2.collider.gameObject.layer) & PrimalLayers.GroundMask) == 0 || Mathf.Abs(Vector3.Angle(h2.normal, Vector3.up) - a) > 6f) ok = false; }
                if (ok) return h.point.ToString("F2") + " n " + h.normal.ToString("F2") + " a " + a.ToString("F1");
            }
            return "yok";
        }

        /// <summary>Zemin golcukleri: gunes ve golge, taze ve kurumus.</summary>
        public static string Pools(string file, Vector3 at, float[] ageHours)
        {
            Open(480, 320, 36f); var l = new List<Texture2D>();
            try
            {
                for (int sh = 0; sh < 2; sh++)
                    foreach (float a in ageHours)
                    {
                        PrimalLiquid.DebugClock = 100f; PrimalLiquid.I.ClearAll(); Vector3 g = Ground(at);
                        GameObject roof = null;
                        if (sh == 1) { roof = GameObject.CreatePrimitive(PrimitiveType.Cube); roof.hideFlags = HideFlags.HideAndDontSave; roof.transform.position = g + Vector3.up * 6f; roof.transform.localScale = new Vector3(30f, 0.2f, 30f); roof.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly; made.Add(roof); }
                        PrimalLiquid.I.Puddle(g, 0.34f, a); Run(100f, 100.2f, 30f);
                        Look(g, new Vector3(0.1f, 0.7f, -1f), 1.9f); l.Add(Snap()); if (roof != null) Object.DestroyImmediate(roof);
                    }
                Sheet(file, l, ageHours.Length);
            }
            finally { Close(); }
            return "ok";
        }
    }
}
