using Primal.Art;
using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>Dunya gorselleri icin sabit kamera cekimleri (960x540, post-process acik). Saat verilirse gun / gece onizlemesi.</summary>
    public static class PrimalWorldShots
    {
        public const string Dir = "D:/unity oyun/primal/Captures/agents/world2/";

        /// <summary>hour &lt; 0: sahnenin mevcut (ogle) isigi.</summary>
        public static string Shot(string name, Vector3 pos, Vector3 target, float hour = -1f, float fov = 55f)
        {
            var main = Camera.main;
            var go = new GameObject("_worldshot") { hideFlags = HideFlags.HideAndDontSave };
            var cam = go.AddComponent<Camera>();
            if (main != null) cam.CopyFrom(main);
            var ad = go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            ad.renderPostProcessing = true;
            ad.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            var rt = new RenderTexture(960, 540, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt; cam.fieldOfView = fov;
            go.transform.position = pos; go.transform.LookAt(target);
            PrimalDayNight dn = hour >= 0f ? Object.FindAnyObjectByType<PrimalDayNight>() : null;
            float ms = 0f;
            try
            {
                if (dn != null) dn.ApplyHour(hour);
                cam.Render();
                var sw = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < 3; i++) cam.Render();
                ms = (float)sw.Elapsed.TotalMilliseconds / 3f;
                RenderTexture.active = rt;
                var tex = new Texture2D(960, 540, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, 960, 540), 0, 0); tex.Apply();
                System.IO.File.WriteAllBytes(Dir + name + ".png", tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
            }
            finally
            {
                if (dn != null) dn.Restore();
                RenderTexture.active = null; cam.targetTexture = null;
                Object.DestroyImmediate(rt); Object.DestroyImmediate(go);
            }
            return name + " " + ms.ToString("F1") + "ms";
        }
    }
}
