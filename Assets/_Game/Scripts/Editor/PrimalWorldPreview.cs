using System.IO;
using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>
    /// Ada gelistirme yardimcilari (cografya): ust bakis harita onizlemesi (builder fonksiyonlarindan, sahne kurmadan)
    /// ve gecici kamerayla sahne goruntusu. Ciktilar: Captures/agents/world/.
    /// </summary>
    public static class PrimalWorldPreview
    {
        public const string OutDir = "D:/unity oyun/primal/Captures/agents/world/";

        /// <summary>Gecici kamera ile sahneden PNG (oyun kamerasi ayarlarini kopyalar).</summary>
        public static string Shot(Vector3 pos, Vector3 look, float fov, string name, int w = 1600, int h = 900, int mask = -1)
        {
            Directory.CreateDirectory(OutDir);
            var go = new GameObject("_worldShotCam");
            go.hideFlags = HideFlags.HideAndDontSave;
            var cam = go.AddComponent<Camera>();
            var main = Camera.main;
            if (main != null) cam.CopyFrom(main);
            var data = go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.requiresDepthTexture = true;
            data.requiresColorTexture = true;
            cam.transform.position = pos;
            cam.transform.rotation = Quaternion.LookRotation((look - pos).normalized, Vector3.up);
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 7000f;
            if (mask != -1) cam.cullingMask = mask;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt;
            // yeni shader varyantlari camgobegi yer tutucu ile cizilmesin: esli derle
            bool async = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            try { cam.Render(); cam.Render(); }
            finally { ShaderUtil.allowAsyncCompilation = async; }
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            string file = OutDir + name + ".png";
            File.WriteAllBytes(file, tex.EncodeToPNG());
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(go);
            return file;
        }

        /// <summary>Zemin noktasindan bakis: (x,z) + goz yuksekligi, hedef (tx,tz) + yukseklik.</summary>
        public static string GroundShot(float x, float z, float eye, float tx, float tz, float tEye, float fov, string name)
        {
            float y = GroundY(x, z) + eye;
            float ty = GroundY(tx, tz) + tEye;
            return Shot(new Vector3(x, y, z), new Vector3(tx, ty, tz), fov, name);
        }

        public static float GroundY(float x, float z)
        {
            RaycastHit hit;
            if (Physics.Raycast(new Vector3(x, 800f, z), Vector3.down, out hit, 2000f, 1 << 6)) return Mathf.Max(hit.point.y, 0f);
            return Mathf.Max(PrimalIslandBuilder.Height(x, z), 0f);
        }

        /// <summary>Builder fonksiyonlarindan ust bakis harita (renk + golgeleme + nehir/patika/su noktasi isaretleri).</summary>
        [MenuItem("Primal/Faz 0/Gelistirici/Harita Onizleme PNG")]
        public static void MapMenu() { Debug.Log(Map("map_preview", 1024)); }

        public static string Map(string name, int res)
        {
            Directory.CreateDirectory(OutDir);
            var tex = new Texture2D(res, res, TextureFormat.RGB24, false);
            var px = new Color[res * res];
            PrimalIslandBuilder.PrepareForPreview();
            float half = 1150f;
            float cell = 2f * half / res;
            var sun = new Vector3(-0.5f, 0.8f, 0.35f).normalized;
            for (int iz = 0; iz < res; iz++)
            for (int ix = 0; ix < res; ix++)
            {
                float x = -half + (ix + 0.5f) * cell, z = -half + (iz + 0.5f) * cell;
                float h = PrimalIslandBuilder.Height(x, z);
                var n = PrimalIslandBuilder.PreviewNormal(x, z);
                Color c;
                float wl;
                if (PrimalIslandBuilder.PreviewRiverWater(x, z, out wl) && wl > h)
                    c = Color.Lerp(new Color(0.3f, 0.75f, 0.8f), new Color(0.1f, 0.4f, 0.6f), Mathf.Clamp01((wl - h) / 2f));
                else if (h < 0f)
                    c = Color.Lerp(new Color(0.35f, 0.8f, 0.8f), new Color(0.05f, 0.25f, 0.5f), Mathf.Clamp01(-h / 12f));
                else
                {
                    c = PrimalIslandBuilder.GroundColor(x, z, h, n).gamma;
                    float l = Mathf.Clamp01(Vector3.Dot(n, sun)) * 0.6f + 0.55f;
                    c *= l;
                }
                px[iz * res + ix] = c;
            }
            // isaretler: patikalar, su noktalari, biyom capalari
            var map = PrimalIslandBuilder.PreviewMap();
            if (map != null)
            {
                System.Action<Vector3, Color, int> dot = (p, col, r) =>
                {
                    int cx = Mathf.RoundToInt((p.x + half) / cell), cz = Mathf.RoundToInt((p.z + half) / cell);
                    for (int dz = -r; dz <= r; dz++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        int qx = cx + dx, qz = cz + dz;
                        if (qx < 0 || qz < 0 || qx >= res || qz >= res) continue;
                        px[qz * res + qx] = col;
                    }
                };
                if (map.Paths != null)
                    foreach (var gp in map.Paths)
                        if (gp.Points != null)
                            for (int i = 0; i + 1 < gp.Points.Length; i++)
                                for (float t = 0; t < 1f; t += 0.1f)
                                    dot(Vector3.Lerp(gp.Points[i], gp.Points[i + 1], t), new Color(0.55f, 0.3f, 0.1f), 0);
                if (map.WaterPoints != null) foreach (var w in map.WaterPoints) dot(w, Color.red, 3);
                if (map.BiomeAnchors != null) foreach (var a in map.BiomeAnchors) dot(a, Color.magenta, 2);
            }
            tex.SetPixels(px);
            tex.Apply();
            string file = OutDir + name + ".png";
            File.WriteAllBytes(file, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            return file;
        }

        /// <summary>Biyom izgarasini renkli PNG olarak yazar (kontrol icin).</summary>
        public static string BiomeMap(string name)
        {
            var map = PrimalIslandBuilder.PreviewMap();
            if (map == null || map.Biomes == null) return "yok";
            int res = map.Res;
            var cols = new[]
            {
                new Color(0.55f, 0.8f, 0.3f), new Color(0.1f, 0.45f, 0.15f), new Color(0.25f, 0.5f, 0.35f), new Color(0.2f, 0.8f, 0.75f),
                new Color(0.85f, 0.65f, 0.3f), new Color(0.4f, 0.3f, 0.6f), new Color(0.4f, 0.45f, 0.2f), new Color(0.95f, 0.9f, 0.6f),
                new Color(0.92f, 0.95f, 1f), new Color(0.2f, 0.5f, 1f), new Color(0.05f, 0.15f, 0.4f)
            };
            var tex = new Texture2D(res, res, TextureFormat.RGB24, false);
            for (int z = 0; z < res; z++)
            for (int x = 0; x < res; x++)
                tex.SetPixel(x, z, cols[Mathf.Min(map.Biomes[z * res + x], cols.Length - 1)]);
            tex.Apply();
            string file = OutDir + name + ".png";
            File.WriteAllBytes(file, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            return file;
        }
    }
}
