using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>Round 14 "world": cimen havada mi olcumu, dag/cimen onceki-sonraki cekimleri. execute_code'dan cagrilir (edit modu).</summary>
    public static class PrimalWorld14
    {
        public const string Dir = "D:/unity oyun/primal/Captures/agents/world14/";

        /// <summary>Her cimen / cicek / pamuk otu taban koseni (vertex alfa 0) render edilen zeminin (collider = gorunen mesh)
        /// uzerinden olcer. gap = taban y - zemin y. Pozitif = havada.</summary>
        public static string GrassAudit(string csvName)
        {
            var parent = GameObject.Find("Cimenler");
            if (parent == null) return "Cimenler yok";
            Physics.SyncTransforms();
            int total = 0, miss = 0;
            int hi03 = 0, hi06 = 0, hi10 = 0, above = 0, deep = 0, ok = 0;
            double sum = 0, max = -9;
            var slopeBins = new int[5]; var slopeBad = new int[5];
            var sb = new StringBuilder();
            var rows = new StringBuilder();
            var tr = parent.transform;
            for (int ci = 0; ci < tr.childCount; ci++)
            {
                var ch = tr.GetChild(ci);
                var mf = ch.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                var vs = mf.sharedMesh.vertices; var cols = mf.sharedMesh.colors;
                var m = ch.localToWorldMatrix;
                for (int i = 0; i < vs.Length; i++)
                {
                    if (cols[i].a > 0.001f) continue;
                    var w = m.MultiplyPoint3x4(vs[i]);
                    RaycastHit hit;
                    if (!Physics.Raycast(new Vector3(w.x, w.y + 60f, w.z), Vector3.down, out hit, 200f, 1 << 6)) { miss++; continue; }
                    float gap = w.y - hit.point.y;
                    total++; sum += gap; if (gap > max) max = gap;
                    if (gap > 0.3f) hi03++;
                    if (gap > 0.6f) hi06++;
                    if (gap > 1.0f) hi10++;
                    if (gap > 0.03f) above++;
                    if (gap < -0.35f) deep++;
                    if (gap <= 0.03f && gap >= -0.35f) ok++;
                    int sb2 = Mathf.Clamp((int)((1f - hit.normal.y) * 10f), 0, 4); // 0: <0.1 ... 4: >=0.4
                    slopeBins[sb2]++; if (gap > 0.03f) slopeBad[sb2]++;
                }
            }
            sb.Append("base verts=" + total + " miss=" + miss + " mean gap=" + (sum / Mathf.Max(1, total)).ToString("F3") + " max=" + max.ToString("F2") + "\n");
            sb.Append("floating(>0.03)=" + above + " (" + (100.0 * above / Mathf.Max(1, total)).ToString("F1") + "%)  >0.3=" + hi03 + "  >0.6=" + hi06 + "  >1.0=" + hi10 + "  too deep(<-0.35)=" + deep + "  ok=" + ok + "\n");
            sb.Append("by slope (1-n.y: <.1,<.2,<.3,<.4,>=.4) bases: ");
            for (int i = 0; i < 5; i++) sb.Append(slopeBins[i] + "/" + slopeBad[i] + " ");
            return sb.ToString();
        }

        /// <summary>Sahnedeki arazi parcalarinin kose yuksekligi ile PrimalIslandBuilder.Height farki (sahne eskimis mi?).</summary>
        public static string TerrainVsBuilder()
        {
            Primal.EditorTools.PrimalIslandBuilder.PrepareForPreview();
            var parent = GameObject.Find("Arazi");
            if (parent == null) return "Arazi yok";
            double sum = 0; float max = 0; int n = 0, bad = 0;
            foreach (Transform ch in parent.transform)
            {
                var mf = ch.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) continue;
                var vs = mf.sharedMesh.vertices;
                for (int i = 0; i < vs.Length; i += 7)
                {
                    var w = ch.TransformPoint(vs[i]);
                    float d = Mathf.Abs(w.y - Primal.EditorTools.PrimalIslandBuilder.Height(w.x, w.z));
                    sum += d; n++; if (d > max) max = d; if (d > 0.05f) bad++;
                }
            }
            return "terrain verts sampled=" + n + " mean|dy|=" + (sum / Mathf.Max(1, n)).ToString("F4") + " max=" + max.ToString("F3") + " >5cm=" + bad;
        }

        public static string Shot(string name, Vector3 pos, Vector3 target, float fov = 55f, int w = 1280, int h = 720)
        {
            var main = Camera.main;
            var go = new GameObject("_w14shot") { hideFlags = HideFlags.HideAndDontSave };
            var cam = go.AddComponent<Camera>();
            if (main != null) cam.CopyFrom(main);
            var ad = go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            ad.renderPostProcessing = true;
            ad.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt; cam.fieldOfView = fov; cam.nearClipPlane = 0.1f; cam.farClipPlane = 3000f;
            go.transform.position = pos; go.transform.LookAt(target);
            try
            {
                cam.Render(); cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
                Directory.CreateDirectory(Dir);
                File.WriteAllBytes(Dir + name + ".png", tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
            }
            finally { RenderTexture.active = null; cam.targetTexture = null; Object.DestroyImmediate(rt); Object.DestroyImmediate(go); }
            return Dir + name + ".png";
        }


        static long WKey(Vector3 p)
        {
            long x = Mathf.RoundToInt(p.x * 1500f), y = Mathf.RoundToInt(p.y * 1500f), z = Mathf.RoundToInt(p.z * 1500f);
            return (x & 0x1FFFFF) | ((y & 0x1FFFFF) << 21) | ((z & 0x1FFFFF) << 42);
        }

        /// <summary>Pozisyonla kaynastirilmis acik kenarlar. Kesit halkasi (Cut cocugunun kose noktalarina 1 cm icinde) disindakiler "delik".</summary>
        public static string OpenEdges(Mesh mesh, int sub, Mesh cap)
        {
            var v = mesh.vertices; var t = mesh.GetTriangles(sub);
            var cnt = new Dictionary<long, int>(); var ends = new Dictionary<long, Vector3[]>();
            var wid = new Dictionary<long, int>();
            System.Func<int, int> W = i => { long k = WKey(v[i]); int id; if (!wid.TryGetValue(k, out id)) { id = wid.Count; wid[k] = id; } return id; };
            for (int i = 0; i < t.Length; i += 3)
                for (int e = 0; e < 3; e++)
                {
                    int a = t[i + e], b = t[i + (e + 1) % 3]; int wa = W(a), wb = W(b);
                    if (wa == wb) continue;
                    long key = wa < wb ? ((long)wa << 32) | (uint)wb : ((long)wb << 32) | (uint)wa;
                    int c; cnt.TryGetValue(key, out c); cnt[key] = c + 1; ends[key] = new[] { v[a], v[b] };
                }
            var cv = cap != null ? cap.vertices : new Vector3[0];
            int open = 0, onCut = 0, holes = 0; float holeLen = 0f;
            foreach (var kv in cnt)
            {
                if (kv.Value != 1) continue;
                open++;
                var pe = ends[kv.Key];
                bool a1 = false, b1 = false;
                foreach (var c in cv) { if (!a1 && (c - pe[0]).sqrMagnitude < 1e-4f) a1 = true; if (!b1 && (c - pe[1]).sqrMagnitude < 1e-4f) b1 = true; if (a1 && b1) break; }
                if (a1 && b1) onCut++; else { holes++; holeLen += (pe[0] - pe[1]).magnitude; }
            }
            return "tris=" + t.Length / 3 + " open=" + open + " onCut=" + onCut + " holes=" + holes + " holeLen=" + holeLen.ToString("F2");
        }

        public static string OpenEdgesOf(GameObject g, int sub)
        {
            var mf = g.GetComponent<MeshFilter>(); if (mf == null) return "no mesh";
            Mesh cap = null; var ct = g.transform.Find("Cut"); if (ct != null) cap = ct.GetComponent<MeshFilter>().sharedMesh;
            return OpenEdges(mf.sharedMesh, sub, cap);
        }

        public static float Ground(float x, float z)
        {
            RaycastHit hit;
            if (Physics.Raycast(new Vector3(x, 500f, z), Vector3.down, out hit, 1000f, 1 << 6)) return hit.point.y;
            return Primal.EditorTools.PrimalIslandBuilder.Height(x, z);
        }
    }
}
