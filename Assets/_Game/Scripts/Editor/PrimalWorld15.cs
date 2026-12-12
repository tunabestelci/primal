using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>Round 15 "world": sabit kameralardan once/sonra cekimleri, sivri tepe taramasi, arazi onizleme. execute_code'dan (edit modu).</summary>
    public static class PrimalWorld15
    {
        public const string Dir = "D:/unity oyun/primal/Captures/agents/world15/";

        struct View { public string name; public Vector3 pos, tgt; public float fov; }
        static View V(string n, float px, float py, float pz, float tx, float ty, float tz, float fov = 58f)
            => new View { name = n, pos = new Vector3(px, py, pz), tgt = new Vector3(tx, ty, tz), fov = fov };

        // round 14 sahnesinden (once) hesaplanmis sabit kameralar
        static readonly View[] Views =
        {
            V("far_range", 470f, 14.46f, 40f, 500f, 45f, 330f, 55f),
            V("far_mountain", 60f, 8.81f, 250f, 90f, 80f, 580f, 55f),
            V("near_range", 505.38f, 54.45f, 366.45f, 488f, 54.45f, 342f, 60f),
            V("near_mtn", 161.72f, 102.63f, 544.62f, 128f, 101.63f, 554f, 60f),
            V("near_mesa", 266.22f, 24.41f, -128.71f, 286f, 25.41f, -144f, 60f),
            V("mid_range", 436.30f, 54.16f, 432.20f, 416f, 48.16f, 360f, 55f),
            V("coast_cliff", 743.65f, 17.96f, -70.86f, 732f, 17.96f, -12f, 55f),
            V("pyr1", -44f, 14.33f, -375f, -44f, 30f, -329f, 55f),
            V("pyr2", -167f, 29.33f, -250f, -167f, 29f, -206f, 55f),
            V("pyr4", -423.5f, 33f, -340f, -423.5f, 33f, -296.5f, 55f),
            V("pyr5", 149.5f, 30f, -100f, 149.5f, 29f, -56.5f, 55f),
        };

        public static float Ground(float x, float z)
        {
            RaycastHit hit;
            if (Physics.Raycast(new Vector3(x, 500f, z), Vector3.down, out hit, 1000f, 1 << 6)) return hit.point.y;
            return PrimalIslandBuilder.Height(x, z);
        }

        public static string Shot(string file, Vector3 pos, Vector3 target, float fov, int w = 1280, int h = 720)
        {
            var main = Camera.main;
            var go = new GameObject("_w15shot") { hideFlags = HideFlags.HideAndDontSave };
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
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllBytes(file, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
            }
            finally { RenderTexture.active = null; cam.targetTexture = null; Object.DestroyImmediate(rt); Object.DestroyImmediate(go); }
            return file;
        }

        /// <summary>Sabit gorunumler (filter: virgullu ad listesi ya da bos = hepsi). Kamera zeminin altina dusmesin diye en az zemin+1.5.</summary>
        public static string ShotAll(string prefix, string filter = "")
        {
            var sb = new StringBuilder();
            foreach (var v in Views)
            {
                if (!string.IsNullOrEmpty(filter) && ("," + filter + ",").IndexOf("," + v.name + ",") < 0) continue;
                var p = v.pos; p.y = Mathf.Max(p.y, Ground(p.x, p.z) + 1.5f);
                Shot(Dir + prefix + v.name + ".png", p, v.tgt, v.fov);
                sb.Append(v.name).Append(' ');
            }
            return sb.ToString();
        }

        /// <summary>Gecici arazi onizlemesi (kaydedilmez) + cekimler; sahne her durumda geri alinir.</summary>
        public static string PreviewShots(string prefix, string filter, float x0, float z0, float x1, float z1)
        {
            string r;
            try
            {
                r = PrimalIslandBuilder.PreviewTerrainBegin(Rect.MinMaxRect(x0, z0, x1, z1));
                r += " | " + ShotAll(prefix, filter);
            }
            finally { PrimalIslandBuilder.PreviewTerrainEnd(); }
            return r;
        }

        /// <summary>Alcak arazide (h 0.5..45) sivri tepe taramasi: 7x7 yerel en yuksek, 9 m halka ortalamasindan 2 m+ yuksek; apex = 3 m halkaya fark.</summary>
        public static string PeakScan(bool rendered, float apexThr)
        {
            PrimalIslandBuilder.PrepareForPreview();
            float step = 2.9915f, o = -1400f; int n0 = (int)(520 / step), n1 = (int)(2280 / step); int N = n1 - n0;
            var H = new float[N * N];
            for (int j = 0; j < N; j++)
                for (int i = 0; i < N; i++)
                {
                    float x = o + (n0 + i) * step, z = o + (n0 + j) * step;
                    H[j * N + i] = rendered ? Ground(x, z) : PrimalIslandBuilder.Height(x, z);
                }
            int c1 = 0, c2 = 0; float worst = 0f; string ws = "";
            var list = new StringBuilder();
            for (int j = 6; j < N - 6; j++)
                for (int i = 6; i < N - 6; i++)
                {
                    float h = H[j * N + i]; if (h < 0.5f || h > 45f) continue;
                    bool top = true;
                    for (int dj = -3; dj <= 3 && top; dj++) for (int di = -3; di <= 3; di++) { if (di == 0 && dj == 0) continue; if (H[(j + dj) * N + i + di] > h) { top = false; break; } }
                    if (!top) continue;
                    float a1 = 0f, a3 = 0f;
                    for (int k = 0; k < 16; k++)
                    {
                        float an = k * Mathf.PI / 8f;
                        a1 += H[(j + Mathf.RoundToInt(Mathf.Sin(an))) * N + i + Mathf.RoundToInt(Mathf.Cos(an))];
                        a3 += H[(j + Mathf.RoundToInt(Mathf.Sin(an) * 3f)) * N + i + Mathf.RoundToInt(Mathf.Cos(an) * 3f)];
                    }
                    float apex = h - a1 / 16f, p3 = h - a3 / 16f;
                    if (p3 < 2f || apex < apexThr) continue;
                    float x = o + (n0 + i) * step, z = o + (n0 + j) * step;
                    string bi = PrimalIslandBuilder.PreviewBiome(x, z);
                    if (bi == "Badlands") c2++; else c1++;
                    if (bi != "Badlands" && apex > worst) { worst = apex; ws = (int)x + "," + (int)z; }
                    if (list.Length < 3000) list.Append((int)x).Append(',').Append((int)z).Append(" h=").Append(h.ToString("F1")).Append(" apex=").Append(apex.ToString("F2")).Append(" p9=").Append(p3.ToString("F1")).Append(' ').Append(bi).Append('\n');
                }
            return "apex>" + apexThr + ": nonDesert=" + c1 + " desert=" + c2 + " worstNonDesert=" + worst.ToString("F2") + " at " + ws + "\n" + list;
        }

        /// <summary>Round 15c: yamaca bakan kamera: hedefin yatay normali yonunde dist m geride, zeminden 1.7 m.</summary>
        public static string ShotCliff(string file, float x, float z, float dist, float fov = 60f)
        {
            PrimalIslandBuilder.PrepareForPreview();
            float gy = Ground(x, z);
            var n = PrimalIslandBuilder.PreviewNormal(x, z); var d = new Vector3(n.x, 0f, n.z);
            if (d.sqrMagnitude < 1e-4f) d = Vector3.forward; d.Normalize();
            var c = new Vector3(x, 0f, z) + d * dist; c.y = Mathf.Max(Ground(c.x, c.z) + 1.7f, gy + 1.7f);
            return Shot(file, c, new Vector3(x, gy + Mathf.Max(2f, dist * 0.25f), z), fov);
        }

        static readonly View[] ViewsC =
        {
            V("seacliff_sea", -262f, 2.6f, 766f, -214f, 12f, 778f, 58f),
            V("seacliff_shore", -226f, 2.0f, 752f, -206f, 9f, 800f, 62f),
            V("seacliff_far", -300f, 3.0f, 700f, -212f, 10f, 778f, 55f),
            V("stack_sea", 792f, 2.6f, -22f, 734f, 10f, -10f, 55f),
            V("range_far", 400f, 22f, 150f, 420f, 45f, 320f, 55f),
            V("near_range", 505.38f, 54.45f, 366.45f, 488f, 54.45f, 342f, 60f),
            V("near_mtn", 161.72f, 102.63f, 544.62f, 128f, 101.63f, 554f, 60f),
            V("cave_sliver", 21f, 21f, 435f, 8f, 38f, 440f, 60f),
        };

        public static string ShotC(string prefix, string filter = "")
        {
            var sb = new StringBuilder();
            foreach (var v in ViewsC)
            {
                if (!string.IsNullOrEmpty(filter) && ("," + filter + ",").IndexOf("," + v.name + ",") < 0) continue;
                var p = v.pos; p.y = Mathf.Max(p.y, Ground(p.x, p.z) + 1.5f);
                Shot(Dir + prefix + v.name + ".png", p, v.tgt, v.fov);
                sb.Append(v.name).Append(' ');
            }
            if (string.IsNullOrEmpty(filter) || filter.Contains("cliffs"))
            {
                ShotCliff(Dir + prefix + "cl_336_312.png", 336f, 312f, 14f);
                ShotCliff(Dir + prefix + "cl_584_232.png", 584f, 232f, 14f);
                ShotCliff(Dir + prefix + "cl_8_440.png", 8f, 440f, 14f);
                ShotCliff(Dir + prefix + "cl_48_648.png", 48f, 648f, 45f);
                ShotCliff(Dir + prefix + "cl_-56_568.png", -56f, 568f, 45f);
                ShotCliff(Dir + prefix + "cl_736_224.png", 736f, 224f, 45f);
                sb.Append("cliffs");
            }
            return sb.ToString();
        }

        /// <summary>Onizleme arazisiyle (kaydedilmez) ShotC.</summary>
        public static string PreviewShotsC(string prefix, string filter, float x0, float z0, float x1, float z1)
        {
            string r;
            try
            {
                r = PrimalIslandBuilder.PreviewTerrainBegin(Rect.MinMaxRect(x0, z0, x1, z1));
                r += " | " + ShotC(prefix, filter);
            }
            finally { PrimalIslandBuilder.PreviewTerrainEnd(); }
            return r;
        }
    }
}
