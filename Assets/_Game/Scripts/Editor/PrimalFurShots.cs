using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>
    /// Kurk kontrol fotograflari (gelistirme): tur prefab'ini oyun isigi altinda ekran disi ceker, istege gore
    /// belirli mesafeden (PrimalFurLod'un o mesafede sececegi malzemelerle) ve birden cok kareyi tek sayfada birlestirir.
    /// Sahneyi degistirmez / kaydetmez.
    /// </summary>
    public static class PrimalFurShots
    {
        public static string Dir { get { return Path.GetFullPath(Application.dataPath + "/../Captures/agents/fur3/"); } }

        static Vector3 Ground(Vector3 at)
        {
            Physics.SyncTransforms();
            RaycastHit hit;
            if (Physics.Raycast(at + Vector3.up * 300f, Vector3.down, out hit, 600f, 1 << 6)) at = hit.point;
            return at;
        }

        public static Vector3 Spot()
        {
            var spawn = GameObject.Find("PlayerSpawn");
            return (spawn != null ? spawn.transform.position : Vector3.zero) + new Vector3(30f, 0, 25f);
        }

        /// <summary>dist &lt;= 0: cerceveye sigdir (zoom ile); dist &gt; 0: kamerayi o mesafeye koy, LOD mesafeye gore.</summary>
        public static Texture2D Shoot(string id, int w, int h, float yaw = 35f, float pitch = 10f, float zoom = 1f,
            float dist = 0f, float lenScale = 1f, float focusY = 0.5f)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Creatures/" + id + ".prefab");
            if (prefab == null) return null;
            Vector3 at = Ground(Spot());
            var go = Object.Instantiate(prefab);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.transform.position = at;
            go.transform.rotation = Quaternion.Euler(0, 180f, 0);
            var temps = new List<Object> { go };
            var smr = go.GetComponentInChildren<SkinnedMeshRenderer>();
            var lod = go.GetComponent<Primal.Gameplay.PrimalFurLod>();
            Bounds b = smr.bounds;
            float size = Mathf.Max(b.size.x, b.size.y, b.size.z);

            var camGo = new GameObject("_furcam") { hideFlags = HideFlags.HideAndDontSave };
            temps.Add(camGo);
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 32f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 2000f;
            var main = Camera.main;
            if (main != null) { cam.clearFlags = main.clearFlags; cam.backgroundColor = main.backgroundColor; }
            var data = camGo.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            Vector3 c = new Vector3(b.center.x, b.min.y + b.size.y * focusY, b.center.z);
            Vector3 dir = Quaternion.Euler(pitch, yaw, 0) * Vector3.forward;
            float d = dist > 0f ? dist : size * 0.5f / Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 1.25f / zoom;
            if (dist > 0f) cam.fieldOfView = Mathf.Clamp(2f * Mathf.Atan(size * 0.75f / d) * Mathf.Rad2Deg, 4f, 32f) / zoom;
            cam.transform.position = c - dir * d;
            cam.transform.rotation = Quaternion.LookRotation(dir);

            if (lod != null)
            {
                lod.ForceNear();
                if (dist > 0f)
                {
                    float sz = smr.bounds.extents.magnitude, dd = (cam.transform.position - smr.bounds.center).magnitude;
                    var mid = lod.Mid != null && lod.Mid.Length > 0 ? lod.Mid : lod.Near;
                    var arr = dd < lod.NearDistance + sz * 2f ? lod.Near : (dd < lod.Distance + sz * 4f ? mid : lod.Far);
                    smr.sharedMaterials = Primal.Gameplay.PrimalFurLod.Fit(arr, smr.sharedMesh.subMeshCount);
                }
            }
            if (lenScale != 1f)
            {
                var mats = smr.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = new Material(mats[i]);
                    m.SetFloat("_FurLength", m.GetFloat("_FurLength") * lenScale);
                    temps.Add(m);
                    mats[i] = m;
                }
                smr.sharedMaterials = mats;
            }

            var hidden = new List<Renderer>();
            var island = GameObject.Find("== ADA (uretilmis) ==");
            if (island != null)
            {
                Vector3 a = cam.transform.position;
                foreach (Transform grp in island.transform)
                {
                    if (grp.name == "Arazi" || grp.name == "Okyanus" || grp.name == "Gokyuzu") continue;
                    foreach (var r in grp.GetComponentsInChildren<Renderer>())
                    {
                        if (!r.enabled) continue;
                        Vector3 p = r.bounds.center, ab = c - a;
                        float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude);
                        if ((a + ab * t - p).magnitude < r.bounds.extents.magnitude + size * 0.7f) { r.enabled = false; hidden.Add(r); }
                    }
                }
            }
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt;
            bool async = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            cam.Render();
            cam.Render();
            ShaderUtil.allowAsyncCompilation = async;
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            foreach (var r in hidden) r.enabled = true;
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            foreach (var o in temps) if (o != null) Object.DestroyImmediate(o);
            return tex;
        }

        public static string Save(Texture2D t, string name)
        {
            Directory.CreateDirectory(Dir);
            string f = Dir + name;
            File.WriteAllBytes(f, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            return f;
        }

        /// <summary>Birden cok turu cols sutunlu tek sayfada (w x h hucre) birlestirir.</summary>
        public static string Sheet(string[] ids, string name, int cols = 3, int w = 600, int h = 375, float zoom = 1f, float yaw = 35f, float pitch = 10f)
        {
            int rows = (ids.Length + cols - 1) / cols;
            var sheet = new Texture2D(w * cols, h * rows, TextureFormat.RGB24, false);
            for (int i = 0; i < ids.Length; i++)
            {
                var t = Shoot(ids[i], w, h, yaw, pitch, zoom);
                if (t == null) continue;
                int cx = i % cols, cy = rows - 1 - i / cols;
                sheet.SetPixels(cx * w, cy * h, w, h, t.GetPixels());
                Object.DestroyImmediate(t);
            }
            sheet.Apply();
            return Save(sheet, name);
        }
    }
}
