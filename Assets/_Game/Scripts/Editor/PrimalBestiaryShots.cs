using System.IO;
using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>
    /// "Primal/Faz 0/Hayvan Fotograflari": her tur prefab'ini adada, oyun isigi altinda tek tek cekip
    /// Captures/bestiary/ klasorune PNG yazar (grafik kontrolu icin). Sahneyi degistirmez.
    /// </summary>
    public static class PrimalBestiaryShots
    {
        [MenuItem("Primal/Faz 0/Hayvan Fotograflari")]
        public static void Shoot()
        {
            string dir = Path.Combine(Application.dataPath, "../Captures/bestiary");
            Directory.CreateDirectory(dir);
            var spawn = GameObject.Find("PlayerSpawn");
            Vector3 basePos = spawn != null ? spawn.transform.position : Vector3.zero;

            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/_Game/Prefabs/Creatures" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                ShootOne(prefab, basePos + new Vector3(30f, 0, 25f), Path.Combine(dir, prefab.name + ".png"));
            }
            Debug.Log("[Primal] hayvan fotograflari: " + dir);
        }

        public static void ShootOne(GameObject prefab, Vector3 at, string file, float yaw = 35f, int w = 1280, int h = 720, float zoom = 1f, float pitch = 12f)
        {
            Physics.SyncTransforms();
            RaycastHit hit;
            if (Physics.Raycast(at + Vector3.up * 300f, Vector3.down, out hit, 600f, 1 << 6)) at = hit.point;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            go.transform.position = at;
            go.transform.rotation = Quaternion.Euler(0, 180f, 0);
            go.hideFlags = HideFlags.DontSave;
            var furLod = go.GetComponent<Primal.Gameplay.PrimalFurLod>();
            if (furLod != null) furLod.ForceNear();

            var smr = go.GetComponentInChildren<SkinnedMeshRenderer>();
            Bounds b = smr != null ? smr.bounds : new Bounds(at, Vector3.one);
            float size = Mathf.Max(b.size.x, b.size.y, b.size.z);

            var camGo = new GameObject("_shotcam");
            camGo.hideFlags = HideFlags.DontSave;
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 32f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 2000f;
            var main = Camera.main;
            if (main != null)
            {
                cam.clearFlags = main.clearFlags;
                cam.backgroundColor = main.backgroundColor;
            }
            var data = camGo.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing;

            Vector3 c = b.center;
            Vector3 dir = Quaternion.Euler(pitch, yaw, 0) * Vector3.forward;   // asagi-ileri bakis; hayvan -Z yonune (kameraya) bakar
            float dist = size * 0.5f / Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 1.25f / zoom;
            cam.transform.position = c - dir * dist;
            cam.transform.rotation = Quaternion.LookRotation(dir);

            // kamera ile hayvan arasindaki bitki/kayalari gecici gizle (gorus engeli olmasin)
            var hidden = new System.Collections.Generic.List<Renderer>();
            var island = GameObject.Find("== ADA (uretilmis) ==");
            if (island != null)
            {
                Vector3 a = cam.transform.position, bb = c;
                foreach (Transform grp in island.transform)
                {
                    if (grp.name == "Arazi" || grp.name == "Okyanus" || grp.name == "Gokyuzu") continue;
                    foreach (var r in grp.GetComponentsInChildren<Renderer>())
                    {
                        if (!r.enabled) continue;
                        Vector3 p = r.bounds.center;
                        Vector3 ab = bb - a;
                        float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude);
                        float d = (a + ab * t - p).magnitude;
                        if (d < r.bounds.extents.magnitude + size * 0.7f) { r.enabled = false; hidden.Add(r); }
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
            File.WriteAllBytes(file, tex.EncodeToPNG());

            foreach (var r in hidden) r.enabled = true;
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(camGo);
            Object.DestroyImmediate(go);
        }
    }
}
