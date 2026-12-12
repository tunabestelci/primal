using System.Collections.Generic;
using System.IO;
using Primal.Gameplay;
using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>Kasaplik gorsel testi icin yardimcilar (execute_code'dan cagrilir). Play modunda calisir.</summary>
    public static class PrimalButcherShots
    {
        public static string Dir = "D:/unity oyun/primal/Captures/agents/butcher5/";
        public static PrimalPrey Prey;
        public static PrimalCarcass Carcass;
        public static readonly List<PrimalCarcass> Pieces = new List<PrimalCarcass>();
        public static Vector3 Cutter;

        public static string Species()
        {
            var h = new HashSet<string>();
            foreach (var p in PrimalPrey.All) if (p != null && p.Species != null) h.Add(p.Species.name);
            return string.Join(",", new List<string>(h).ToArray());
        }

        public static string Kill(string species)
        {
            Prey = null; Carcass = null; Pieces.Clear();
            float best = float.MaxValue;
            foreach (var p in PrimalPrey.All)
            {
                if (p == null || p.Species == null || p.Species.name != species || !p.isActiveAndEnabled) continue;
                float d = p.transform.position.sqrMagnitude;
                if (d < best) { best = d; Prey = p; }
            }
            if (Prey == null) return "yok: " + species;
            Prey.TakeHit(new HitInfo { Damage = 99999f, Point = Prey.transform.position + Vector3.up, Direction = Vector3.forward, Impulse = 0f });
            return "oldu " + species + " @" + Prey.transform.position;
        }

        public static void Step(int n) { for (int i = 0; i < n; i++) EditorApplication.Step(); }

        public static PrimalCarcass FindCarcass()
        {
            if (Prey == null) return Carcass;
            float best = float.MaxValue; PrimalCarcass bc = null;
            foreach (var c in PrimalCarcass.All)
            {
                if (c == null || c.IsChunk) continue;
                float d = (c.transform.position - Prey.transform.position).sqrMagnitude;
                if (d < best) { best = d; bc = c; }
            }
            Carcass = bc;
            if (bc != null) { var r = bc.Center; Cutter = r + Quaternion.Euler(0, 35, 0) * Vector3.forward * 4f; Cutter.y = r.y; }
            return bc;
        }

        public static readonly List<Vector3> CutPoints = new List<Vector3>();
        public static string CutLimbs(bool torso) { return CutSome(9, true, true, torso); }

        /// <summary>legs adet bacak (+bas, kuyruk), sonra bir govde dilimi. Sure + kg dondurur.</summary>
        public static string CutSome(int legs, bool head, bool tail, bool torso)
        {
            CutPoints.Clear();
            var bu = PrimalButcher.Get(Carcass);
            if (bu == null) return "butcher yok";
            var sb = new System.Text.StringBuilder();
            PrimalButcher.CutterPosition = Cutter;
            var regs = new List<PrimalButcher.Region>(bu.Regions);
            foreach (var r in regs)
            {
                if (r.Cut || r.Kind == PrimalButcher.Kind.Torso) continue;
                if (r.Kind == PrimalButcher.Kind.Leg) { if (legs <= 0) continue; legs--; }
                if (r.Kind == PrimalButcher.Kind.Head && !head) continue;
                if (r.Kind == PrimalButcher.Kind.Tail && !tail) continue;
                if (r.Root != null) CutPoints.Add(r.Root.position);
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var made = bu.Cut(r, r.Root != null ? r.Root.position : Carcass.Center);
                sb.Append(r.Name + ":" + sw.ElapsedMilliseconds + "ms ");
                foreach (var m in made) { Pieces.Add(m); sb.Append("[" + m.DisplayName + " " + Mathf.RoundToInt(m.WeightKg) + "kg] "); }
            }
            if (torso && Carcass != null)
            {
                bu = PrimalButcher.Get(Carcass);
                if (bu != null)
                    foreach (var r in bu.Regions)
                        if (r.Kind == PrimalButcher.Kind.Torso && bu.CanCutNow(r))
                        {
                            var sw = System.Diagnostics.Stopwatch.StartNew();
                            var made = bu.Cut(r, Carcass.Center + Carcass.transform.forward * 3f);
                            sb.Append("govde:" + sw.ElapsedMilliseconds + "ms ");
                            foreach (var m in made) { Pieces.Add(m); sb.Append("[" + m.DisplayName + " " + Mathf.RoundToInt(m.WeightKg) + "kg] "); }
                            break;
                        }
            }
            return sb.ToString();
        }

        /// <summary>Tum tur testi: oldur, bekle, once foto, kes, bekle, sonra foto + kesit yakin planlari + parca fotolari.</summary>
        public static string RunSpecies(string species, string tag, int legs, bool head, bool tail, bool torso)
        {
            string r = Kill(species);
            if (Prey == null) return r;
            Step(600);
            var c = FindCarcass();
            if (c == null) return r + " les yok";
            ShotOf(tag + "_before.png", c.gameObject, 35, 28, 0.75f);
            var bu = PrimalButcher.Get(c);
            if (bu == null) return r + " kasap yok (" + c.WeightKg + " kg)";
            var sw = System.Diagnostics.Stopwatch.StartNew();
            string cut = CutSome(legs, head, tail, torso);
            Step(180);
            if (Carcass != null)
            {
                foreach (var p in Pieces) if (p != null) p.gameObject.SetActive(false);
                ShotOf(tag + "_after.png", Carcass.gameObject, 35, 28, 0.75f);
                ShotOf(tag + "_after_b.png", Carcass.gameObject, 215, 28, 0.75f);
                CapShots(Carcass.gameObject, tag + "_stumpcap");
                foreach (var p in Pieces) if (p != null) p.gameObject.SetActive(true);
            }
            for (int i = 0; i < Pieces.Count; i++)
                if (Pieces[i] != null)
                {
                    ShotOf(tag + "_piece" + i + ".png", Pieces[i].gameObject, 140 + 90 * i, 30, 0.9f);
                    CapShots(Pieces[i].gameObject, tag + "_piececap" + i);
                }
            if (Carcass != null) { var all = new List<GameObject> { Carcass.gameObject }; foreach (var p in Pieces) if (p != null) all.Add(p.gameObject); var b = BoundsOf(all[0]); foreach (var g in all) b.Encapsulate(BoundsOf(g)); Shot(tag + "_scene.png", b.center, b.extents.magnitude * 0.8f, 35, 38); }
            return r + " | " + c.WeightKg + "kg | " + cut;
        }

        /// <summary>Kesit kapaklarina (merkez koselerinden) normal yonunden yakin plan; ilk 2 kapak.</summary>
        public static void CapShots(GameObject g, string prefix)
        {
            int k = 0;
            foreach (var mf in g.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.name != "Cut" || mf.sharedMesh == null) continue;
                var m = mf.sharedMesh; var V = m.vertices; var N = m.normals; var u1 = new List<Vector2>(); m.GetUVs(1, u1);
                if (u1.Count != V.Length) continue;
                float bestR = 0f;
                for (int i = 0; i < V.Length && k < 2; i++)
                {
                    // merkez kosesi: uv0 = 0 ve uv1.x = 1
                    if (u1[i].x != 1f || u1[i].y < 0.05f) continue;
                    if (u1[i].y < bestR * 0.3f) continue;
                    bestR = Mathf.Max(bestR, u1[i].y);
                    var w = mf.transform.TransformPoint(V[i]); var n = mf.transform.TransformDirection(N[i]).normalized;
                    var v = (n + Vector3.up * 0.2f).normalized;
                    Shot(prefix + k + ".png", w, u1[i].y * 1.7f, Mathf.Atan2(-v.x, -v.z) * Mathf.Rad2Deg, Mathf.Asin(v.y) * Mathf.Rad2Deg);
                    k++;
                }
            }
        }

        public static Bounds BoundsOf(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            var b = new Bounds(go.transform.position, Vector3.one * 0.2f);
            foreach (var r in rs) if (!(r is ParticleSystemRenderer)) b.Encapsulate(r.bounds);
            return b;
        }

        /// <summary>Hedefe az (yaw,pitch) yonunden, sinirlara sigacak mesafeden 960x540 PNG.</summary>
        public static string Shot(string file, Vector3 target, float radius, float yaw, float pitch, int w = 960, int h = 540)
        {
            var go = new GameObject("ShotCam");
            var cam = go.AddComponent<Camera>();
            if (Camera.main != null) cam.CopyFrom(Camera.main);
            cam.fieldOfView = 40f; cam.nearClipPlane = 0.05f; cam.farClipPlane = 600f;
            Vector3 dir = Quaternion.Euler(pitch, yaw, 0f) * Vector3.back;
            go.transform.position = target - dir * -1f * 0f + dir * (radius / Mathf.Sin(20f * Mathf.Deg2Rad));
            go.transform.LookAt(target);
            var hidden = new List<Renderer>();
            float dist = (go.transform.position - target).magnitude;
            var ray = new Ray(go.transform.position, (target - go.transform.position).normalized);
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || r.gameObject.layer == PrimalLayers.Prey || r.bounds.size.magnitude > 40f || r is ParticleSystemRenderer) continue;
                float d; var rb = r.bounds; rb.Expand(1f);
                if (rb.IntersectRay(ray, out d) && d < dist - radius * 0.6f) { r.enabled = false; hidden.Add(r); }
            }
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            rt.antiAliasing = 4;
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;
            foreach (var r in hidden) r.enabled = true;
            Directory.CreateDirectory(Dir);
            File.WriteAllBytes(Dir + file, tex.EncodeToPNG());
            Object.DestroyImmediate(tex); Object.DestroyImmediate(rt); Object.DestroyImmediate(go);
            return Dir + file;
        }

        /// <summary>Nokta etrafinda, verilen yonden (dunya) yakin plan.</summary>
        public static string ShotDir(string file, Vector3 target, float radius, Vector3 viewFrom)
        {
            viewFrom.y = Mathf.Max(viewFrom.y, 0.35f);
            viewFrom.Normalize();
            float yaw = Mathf.Atan2(-viewFrom.x, -viewFrom.z) * Mathf.Rad2Deg;
            float pitch = Mathf.Asin(viewFrom.y) * Mathf.Rad2Deg;
            return Shot(file, target, radius, yaw, pitch);
        }

        public static string ShotOf(string file, GameObject g, float yaw, float pitch, float pad = 1f)
        {
            var b = BoundsOf(g);
            return Shot(file, b.center, b.extents.magnitude * pad, yaw, pitch);
        }

        /// <summary>Birden cok PNG'yi tek bir kontak sayfasina (cols sutun) dizer, her kare kucultulur.</summary>
        public static string Sheet(string outFile, string[] files, int cols, int cw, int ch)
        {
            int rows = (files.Length + cols - 1) / cols;
            var o = new Texture2D(cols * cw, rows * ch, TextureFormat.RGB24, false);
            var px = new Color[cols * cw * rows * ch];
            for (int i = 0; i < px.Length; i++) px[i] = new Color(0.1f, 0.1f, 0.1f);
            o.SetPixels(px);
            for (int i = 0; i < files.Length; i++)
            {
                if (!File.Exists(Dir + files[i])) continue;
                var t = new Texture2D(2, 2);
                t.LoadImage(File.ReadAllBytes(Dir + files[i]));
                int cx = (i % cols) * cw, cy = (rows - 1 - i / cols) * ch;
                for (int y = 0; y < ch; y++)
                    for (int x = 0; x < cw; x++)
                        o.SetPixel(cx + x, cy + y, t.GetPixelBilinear((x + 0.5f) / cw, (y + 0.5f) / ch));
                Object.DestroyImmediate(t);
            }
            o.Apply();
            File.WriteAllBytes(Dir + outFile, o.EncodeToPNG());
            Object.DestroyImmediate(o);
            return Dir + outFile;
        }

        /// <summary>Edit modunda tur galerisi: prefab'i sahnede (at noktasinda, araziye oturtup) kurar, kurk kabuklarini
        /// (PrimalFurLod.Near) takar, views kadar acidan (yaw,pitch ciftleri) cekip kaldirir. Dosya: prefix_Tur_i.png</summary>
        public static string Gallery(string prefix, string names, Vector3 at, float[] views, float pad = 0.62f)
        {
            var files = new List<string>();
            var t = Terrain.activeTerrain;
            if (t != null) at.y = t.SampleHeight(at) + t.transform.position.y;
            foreach (var n in names.Split(','))
            {
                var pf = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Creatures/" + n + ".prefab");
                if (pf == null) continue;
                var g = (GameObject)Object.Instantiate(pf, at, Quaternion.identity);
                g.hideFlags = HideFlags.DontSave;
                var lod = g.GetComponent<PrimalFurLod>();
                var smr = g.GetComponentInChildren<SkinnedMeshRenderer>();
                if (lod != null && smr != null && lod.Near != null && lod.Near.Length > 0)
                    smr.sharedMaterials = PrimalFurLod.Fit(lod.Near, smr.sharedMesh.subMeshCount);
                if (smr != null) { smr.updateWhenOffscreen = true; smr.forceMatrixRecalculationPerRender = true; }
                var b = BoundsOf(g);
                for (int i = 0; i + 1 < views.Length; i += 2)
                {
                    string f = prefix + "_" + n + "_" + (i / 2) + ".png";
                    Shot(f, b.center, b.extents.magnitude * pad, views[i], views[i + 1]);
                    files.Add(f);
                }
                Object.DestroyImmediate(g);
            }
            int per = Mathf.Max(1, views.Length / 2);
            int cols = per == 1 ? 4 : per * (per >= 3 ? 1 : 2);
            return Sheet(prefix + "_sheet.png", files.ToArray(), cols, 480, 270) + " n=" + files.Count;
        }

        /// <summary>Kontak sayfasi tam karolarla (960x540) birden cok sayfa halinde.</summary>
        public static string SheetFull(string outPrefix, string[] files, int cols, int perPage)
        {
            var outs = new List<string>();
            for (int p = 0; p * perPage < files.Length; p++)
            {
                int n = Mathf.Min(perPage, files.Length - p * perPage);
                var sub = new string[n];
                System.Array.Copy(files, p * perPage, sub, 0, n);
                outs.Add(Sheet(outPrefix + p + ".png", sub, cols, 960, 540));
            }
            return string.Join(" ", outs.ToArray());
        }
    }
}
