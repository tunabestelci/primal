using System.IO;
using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>
    /// Kaya/sunak doku kontrolu icin edit-mode ekran goruntuleri (sahneye dokunmaz; gecici HideAndDontSave kamera).
    /// Ornek: PrimalRockShots.Rock("Boulder_2", 0, 2.2f, 25f, 40f, "after_boulder2_close")
    /// </summary>
    public static class PrimalRockShots
    {
        public const string OutDir = "D:/unity oyun/primal/Captures/agents/rocks/";

        /// <summary>Sahnede adi model ile baslayan k. ornegi (buyuklugune gore siralanmis, en buyukten) bulur.</summary>
        public static GameObject Find(string model, int index)
        {
            var list = new System.Collections.Generic.List<GameObject>();
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                var root = PrefabUtility.GetOutermostPrefabInstanceRoot(r.gameObject) ?? r.gameObject;
                if (!root.name.StartsWith(model) || list.Contains(root)) continue;
                var src = PrefabUtility.GetCorrespondingObjectFromSource(root);
                if (src != null && src.name != model) continue;
                list.Add(root);
            }
            list.Sort((a, b) => Bounds(b).size.magnitude.CompareTo(Bounds(a).size.magnitude));
            return list.Count == 0 ? null : list[Mathf.Clamp(index, 0, list.Count - 1)];
        }

        public static Bounds Bounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            var b = rs.Length > 0 ? rs[0].bounds : new Bounds(go.transform.position, Vector3.one);
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        /// <summary>dist: sinir yaricapinin kati; yaw/pitch derece.</summary>
        public static string Rock(string model, int index, float dist, float pitch, float yaw, string name, float fov = 50f)
        {
            var go = Find(model, index);
            if (go == null) return model + ": sahnede yok";
            var b = Bounds(go);
            float rad = b.extents.magnitude;
            var pos = b.center + Quaternion.Euler(pitch, yaw, 0f) * Vector3.back * rad * dist;
            return Shot(pos, b.center, fov, name) + " @" + go.name + " " + b.center;
        }

        public static string Shot(Vector3 pos, Vector3 look, float fov, string name, int w = 1600, int h = 1000)
        {
            Directory.CreateDirectory(OutDir);
            var go = new GameObject("_rockShotCam");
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
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 7000f;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt;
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
    }
}
