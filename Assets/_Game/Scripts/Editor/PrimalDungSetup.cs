using System.Collections.Generic;
using System.IO;
using Primal.Gameplay;
using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>
    /// Diski + yetenek kurulumu ve gorsel testleri.
    ///  Primal/Yetenekler/... : hepsini ac / kilitle (PlayerPrefs), yetenek varliklarini kur (Resources/PrimalSkillTree).
    ///  Primal/Diski/Malzemeleri Kur : Resources/PrimalDung(.Steam).mat (shader'lar derlemeye girsin diye).
    ///  Shots(...) : sahnede gecici gizli kamera + diskilerle tur / yas karsilastirma goruntuleri (Captures/agents/dung/).
    /// Sahneye kalici bir sey eklemez.
    /// </summary>
    public static class PrimalDungSetup
    {
        public const string OutDir = "D:/unity oyun/primal/Captures/agents/dung/";
        const string ResDir = "Assets/_Game/Resources/";

        [MenuItem("Primal/Yetenekler/Hepsini Aç")]
        public static void UnlockAll() { PrimalSkills.UnlockAll(); Debug.Log("[Yetenekler] Hepsi açıldı."); }

        [MenuItem("Primal/Yetenekler/Hepsini Kilitle")]
        public static void LockAll() { PrimalSkills.LockAll(); Debug.Log("[Yetenekler] Hepsi kilitlendi."); }

        [MenuItem("Primal/Yetenekler/Yetenek Varlıklarını Kur")]
        public static void CreateSkillAssets()
        {
            string dir = ResDir + "Skills/";
            Directory.CreateDirectory(dir);
            var tree = AssetDatabase.LoadAssetAtPath<PrimalSkillTree>(ResDir + "PrimalSkillTree.asset");
            if (tree == null)
            {
                tree = ScriptableObject.CreateInstance<PrimalSkillTree>();
                AssetDatabase.CreateAsset(tree, ResDir + "PrimalSkillTree.asset");
            }
            foreach (var d in PrimalSkills.Defaults())
            {
                string path = dir + "Skill_" + d.Id + ".asset";
                var ex = AssetDatabase.LoadAssetAtPath<SkillDefinition>(path);
                if (ex == null) { AssetDatabase.CreateAsset(d, path); ex = d; }
                if (!tree.Skills.Contains(ex)) tree.Skills.Add(ex);
            }
            EditorUtility.SetDirty(tree);
            AssetDatabase.SaveAssets();
            PrimalSkills.Reload();
            Debug.Log("[Yetenekler] " + tree.Skills.Count + " yetenek: " + ResDir + "PrimalSkillTree.asset");
        }

        [MenuItem("Primal/Diski/Malzemeleri Kur")]
        public static void CreateMaterials()
        {
            MakeMat("PrimalDung", "Primal/Dung");
            MakeMat("PrimalDungSteam", "Primal/DungSteam");
            AssetDatabase.SaveAssets();
        }

        static Material MakeMat(string name, string shader)
        {
            string path = ResDir + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;
            var sh = Shader.Find(shader);
            if (sh == null) { Debug.LogError("Shader yok: " + shader); return null; }
            m = new Material(sh);
            m.enableInstancing = true;
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        // ================================================================ goruntuler

        /// <summary>Oyun icinde (play): diski durumu ozeti.</summary>
        public static string PlayReport()
        {
            if (!PrimalDung.Exists) return "PrimalDung yok";
            var d = PrimalDung.I;
            var per = new Dictionary<string, int>();
            int fresh = 0, mid = 0, old = 0;
            for (int i = 0; i < PrimalDung.MaxActive; i++)
            {
                float a = d.AgeHours(i);
                if (a < 0f) continue;
                var sp = d.SpeciesAt(i);
                string n = sp != null ? sp.DisplayName : "?";
                int c; per.TryGetValue(n, out c); per[n] = c + 1;
                if (a < 3f) fresh++; else if (a < 20f) mid++; else old++;
            }
            var sb = new System.Text.StringBuilder();
            sb.Append("dung=" + PrimalDung.Count + " eco=" + PrimalDung.EcoHours.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)
                      + " fresh<3h=" + fresh + " 3-20h=" + mid + " 20h+=" + old + " | ");
            foreach (var kv in per) sb.Append(kv.Key + ":" + kv.Value + " ");
            return sb.ToString();
        }

        /// <summary>Gecici kamerayla tek goruntu: hedefe camDist uzaktan, camHeight yukaridan, camYaw yonunden bakar.</summary>
        public static string Shot(string file, Vector3 target, float camDist, float camHeight, float camYaw, float fov = 40f, int w = 960, int h = 540)
        {
            Camera cam = null; RenderTexture rt = null;
            try
            {
                var camGo = new GameObject("DungShotCam") { hideFlags = HideFlags.HideAndDontSave };
                cam = camGo.AddComponent<Camera>();
                cam.fieldOfView = fov;
                cam.nearClipPlane = 0.05f; cam.farClipPlane = 600f;
                Vector3 back = Quaternion.Euler(0, camYaw, 0) * Vector3.back;
                cam.transform.position = target + back * camDist + Vector3.up * camHeight;
                cam.transform.LookAt(target);
                rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
                cam.targetTexture = rt;
                if (PrimalDung.Exists) PrimalDung.I.Render(cam.transform.position, true, cam);
                cam.Render();
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                Directory.CreateDirectory(OutDir);
                File.WriteAllBytes(OutDir + file, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                return OutDir + file;
            }
            finally
            {
                if (cam != null) { cam.targetTexture = null; Object.DestroyImmediate(cam.gameObject); }
                if (rt != null) { rt.Release(); Object.DestroyImmediate(rt); }
            }
        }

        /// <summary>
        /// Tur x yas izgarasi: her satir bir tur, her sutun bir yas (oyun saati). center: zemindeki duz bir nokta.
        /// Kamera hafif yukaridan bakar. Dondurur: kaydedilen PNG yolu.
        /// </summary>
        public static string GridShot(string file, Vector3 center, string[] speciesNames, float[] ages, float spacingX, float spacingZ, float camDist, float camHeight, float camYaw = 0f, int w = 960, int h = 540, float clockNow = 100f)
        {
            var go = new GameObject("DungShotTemp") { hideFlags = HideFlags.HideAndDontSave };
            var dung = go.AddComponent<PrimalDung>();
            Camera cam = null; RenderTexture rt = null;
            try
            {
                PrimalDung.EditorSetClock(clockNow);
                var sps = new List<PreySpecies>();
                foreach (var n in speciesNames)
                {
                    var guids = AssetDatabase.FindAssets("Species_" + n + " t:PreySpecies");
                    sps.Add(guids.Length > 0 ? AssetDatabase.LoadAssetAtPath<PreySpecies>(AssetDatabase.GUIDToAssetPath(guids[0])) : null);
                }
                Random.InitState(7);
                for (int s = 0; s < sps.Count; s++)
                    for (int a = 0; a < ages.Length; a++)
                    {
                        float x = (a - (ages.Length - 1) * 0.5f) * spacingX;
                        float z = ((sps.Count - 1) * 0.5f - s) * spacingZ;
                        var p = center + Quaternion.Euler(0, camYaw, 0) * new Vector3(x, 0, z);
                        dung.Add(sps[s], 1f, p, camYaw + 20f, clockNow - ages[a]);
                    }

                var camGo = new GameObject("DungShotCam") { hideFlags = HideFlags.HideAndDontSave };
                cam = camGo.AddComponent<Camera>();
                cam.fieldOfView = 40f;
                cam.nearClipPlane = 0.05f; cam.farClipPlane = 600f;
                Vector3 back = Quaternion.Euler(0, camYaw, 0) * Vector3.back;
                float gh; Vector3 gn;
                Vector3 c = center;
                if (PrimalWorld.GroundHeight(center, out gh, out gn)) c.y = gh;
                cam.transform.position = c + back * camDist + Vector3.up * camHeight;
                cam.transform.LookAt(c + Vector3.up * 0.1f);
                rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
                cam.targetTexture = rt;
                dung.DrawDistance = 200f;
                dung.FxDistance = 200f;
                dung.Render(cam.transform.position, true, cam);
                cam.Render();
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                Directory.CreateDirectory(OutDir);
                string path = OutDir + file;
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                return path;
            }
            finally
            {
                if (cam != null) { cam.targetTexture = null; Object.DestroyImmediate(cam.gameObject); }
                if (rt != null) { rt.Release(); Object.DestroyImmediate(rt); }
                Object.DestroyImmediate(go);
            }
        }
    }
}
