using System.IO;
using Primal.Gameplay;
using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>
    /// Birinci sahis eller: malzemeleri ve Resources/PrimalHandsKit.asset'i kurar (idempotent).
    /// Oyun tarafi kendi kendine baglanir: PrimalSpearThrower Start'ta seti Resources'tan yukler,
    /// sahneye / oyuncuya dokunmaya gerek yok.
    /// Onizleme: her durum icin gecici (HideAndDontSave) kamera + viewmodel ile ekran disi cekim,
    /// Captures/agents/hands/after_*.png. Sahne degismez, kaydedilmez.
    /// </summary>
    public static class PrimalHandsSetup
    {
        const string ModelDir = "Assets/_Game/Art/Models/Hands/";
        const string TexDir = "Assets/_Game/Art/Textures/Hands/";
        const string MatDir = "Assets/_Game/Art/Materials/Hands";
        const string ResDir = "Assets/_Game/Resources";
        const string KitPath = ResDir + "/PrimalHandsKit.asset";
        const string SpearPath = "Assets/_Game/Art/Models/Actors/Spear.fbx";
        const string ShaderName = "Primal/Viewmodel";

        [MenuItem("Primal/Hands/Apply (materials + kit)")]
        public static void Apply()
        {
            if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/_Game/Art/Materials", "Hands");
            if (!AssetDatabase.IsValidFolder(ResDir)) AssetDatabase.CreateFolder("Assets/_Game", "Resources");
            var shader = Shader.Find(ShaderName);
            if (shader == null) { Debug.LogError("[Hands] shader yok: " + ShaderName); return; }

            // ---- el malzemesi: dokulu ten + kurk + deri (Blender'da pisirildi)
            var hand = LoadOrCreate(MatDir + "/M_Hands.mat", shader);
            hand.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + "Hands_A.png"));
            hand.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + "Hands_N.png"));
            hand.SetFloat("_UseTex", 1f);
            hand.SetColor("_BaseColor", new Color(1f, 0.97f, 0.95f));
            hand.SetFloat("_BumpScale", 1.1f);
            hand.SetFloat("_Saturation", 1.02f);
            hand.SetFloat("_Wrap", 0.5f);
            hand.SetFloat("_Scatter", 0.5f);
            hand.SetColor("_ScatterColor", new Color(1f, 0.42f, 0.27f));
            hand.SetFloat("_AmbientStrength", 1.1f);
            hand.SetFloat("_RimStrength", 0.22f);
            hand.SetFloat("_SpecStrength", 0.3f);
            hand.SetFloat("_Gloss", 0.3f);
            hand.SetFloat("_VMDepth", 0.12f);
            EditorUtility.SetDirty(hand);

            // ---- eldeki mizrak: ayni gorunum (vertex renk), ama viewmodel derinligi (duvara girmez)
            var spear = LoadOrCreate(MatDir + "/M_SpearView.mat", shader);
            spear.SetFloat("_UseTex", 0f);
            spear.SetColor("_BaseColor", Color.white);
            spear.SetFloat("_Saturation", 1.0f);
            spear.SetFloat("_Scatter", 0f);
            spear.SetFloat("_Wrap", 0.35f);
            spear.SetFloat("_RimStrength", 0.15f);
            spear.SetFloat("_SpecStrength", 0.25f);
            spear.SetFloat("_Gloss", 0.2f);
            spear.SetFloat("_VMDepth", 0.12f);
            EditorUtility.SetDirty(spear);

            // ---- set
            var kit = AssetDatabase.LoadAssetAtPath<PrimalHandsKit>(KitPath);
            if (kit == null)
            {
                kit = ScriptableObject.CreateInstance<PrimalHandsKit>();
                AssetDatabase.CreateAsset(kit, KitPath);
            }
            kit.HandL = AssetDatabase.LoadAssetAtPath<GameObject>(ModelDir + "Hand_L.fbx");
            kit.HandR = AssetDatabase.LoadAssetAtPath<GameObject>(ModelDir + "Hand_R.fbx");
            kit.HandMaterial = hand;
            kit.SpearMaterial = spear;
            EditorUtility.SetDirty(kit);
            AssetDatabase.SaveAssets();

            bool skinned = kit.HandR != null && kit.HandR.GetComponentInChildren<SkinnedMeshRenderer>(true) != null;
            if (!skinned && kit.HandR != null)
            {
                // eski ithalat (Rig: None) iskeleti atmis olabilir: postprocessor ayarlariyla yeniden ice al
                AssetDatabase.ImportAsset(ModelDir + "Hand_L.fbx", ImportAssetOptions.ForceUpdate);
                AssetDatabase.ImportAsset(ModelDir + "Hand_R.fbx", ImportAssetOptions.ForceUpdate);
            }
            Debug.Log("[Hands] Apply tamam: " + KitPath + (skinned ? "" : " (eller yeniden ice alindi)"));
        }

        static Material LoadOrCreate(string path, Shader shader)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader);
                AssetDatabase.CreateAsset(m, path);
            }
            else if (m.shader != shader) m.shader = shader;
            return m;
        }

        // ------------------------------------------------------------------ onizleme

        static readonly string[][] States =
        {
            new[] { "idle", "0" }, new[] { "toss1", "0.15" }, new[] { "toss2", "0.5" }, new[] { "toss3", "0.85" },
            new[] { "raised", "0.3" }, new[] { "charge", "0.5" }, new[] { "full", "0.3" }, new[] { "release", "0.6" },
            new[] { "follow", "0.4" }, new[] { "reload", "0.45" }, new[] { "grab", "0.92" }, new[] { "cut", "0.45" }, new[] { "carry", "0.2" },
        };

        [MenuItem("Primal/Hands/Render Previews")]
        public static void RenderPreviewsMenu() { RenderPreviews(null, 1280, 720); }

        /// <summary>Durumlari ekran disi cizer. pos/yaw verilmezse PlayerSpawn'dan (yoksa sahne kamerasindan) bakar.</summary>
        /// <summary>Bos degilse ciktilar buraya (proje kokune gore). Disaridan bakis: kameraya gore konum/hedef.</summary>
        public static string OutDirOverride;
        public static bool SideView;
        /// <summary>Onizleme aticisina ayar uygulamak icin (deneme / ayar).</summary>
        public static System.Action<PrimalSpearThrower> PreviewSetup;
        public static Vector3 SideViewPos = new Vector3(0.9f, 0.05f, 0.35f), SideViewTarget = new Vector3(0.15f, -0.2f, 0.4f);

        public static string RenderPreviews(string only, int w, int h)
        {
            var kit = AssetDatabase.LoadAssetAtPath<PrimalHandsKit>(KitPath);
            if (kit == null || !kit.IsValid) return "kit yok: once Apply";
            string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "../" + (string.IsNullOrEmpty(OutDirOverride) ? "Captures/agents/hands" : OutDirOverride)));
            Directory.CreateDirectory(outDir);

            Vector3 eye; Quaternion look;
            var spawn = GameObject.Find("PlayerSpawn");
            if (spawn != null)
            {
                eye = spawn.transform.position + Vector3.up * 1.62f;
                look = Quaternion.Euler(4f, spawn.transform.eulerAngles.y + 15f, 0f);
            }
            else { eye = new Vector3(0, 2, 0); look = Quaternion.identity; }

            var root = new GameObject("~HandsPreview") { hideFlags = HideFlags.HideAndDontSave };
            var camGo = new GameObject("~HandsPreviewCam") { hideFlags = HideFlags.HideAndDontSave };
            camGo.transform.SetParent(root.transform, false);
            camGo.transform.SetPositionAndRotation(eye, look);
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 74f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 1500f;
            cam.enabled = false;
            var main = Camera.main;
            if (main != null) { cam.clearFlags = main.clearFlags; cam.backgroundColor = main.backgroundColor; cam.cullingMask = main.cullingMask | (1 << PrimalLayers.Player); }

            var thrGo = new GameObject("~HandsPreviewThrower") { hideFlags = HideFlags.HideAndDontSave };
            thrGo.transform.SetParent(root.transform, false);
            thrGo.SetActive(false);   // Awake/Start/Update hic calismasin (oynatma acikken bile oyun kamerasina dokunmaz)
            var thr = thrGo.AddComponent<PrimalSpearThrower>();
            thr.Hands = kit;
            thr.SpearModel = AssetDatabase.LoadAssetAtPath<GameObject>(SpearPath);
            if (PreviewSetup != null) PreviewSetup(thr);

            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            var sb = new System.Text.StringBuilder();
            try
            {
                foreach (var st in States)
                {
                    if (!string.IsNullOrEmpty(only) && !only.Contains(st[0])) continue;
                    string state = st[0] == "grab" ? "reload" : st[0].TrimEnd('1', '2', '3');
                    thr.PreviewPose(cam, state, float.Parse(st[1], System.Globalization.CultureInfo.InvariantCulture));
                    foreach (var t in camGo.GetComponentsInChildren<Transform>(true)) t.gameObject.hideFlags = HideFlags.HideAndDontSave;
                    if (SideView)
                    {
                        // disaridan bakis: ayni goruntu kamerasi gecici olarak tasinir, viewmodel yerinde kalir
                        Transform vmT = camGo.transform.Find("ViewModel");
                        if (vmT != null) vmT.SetParent(root.transform, true);
                        Vector3 sp = eye + look * SideViewPos, tp = eye + look * SideViewTarget;
                        camGo.transform.SetPositionAndRotation(sp, Quaternion.LookRotation(tp - sp, Vector3.up));
                        float fov = cam.fieldOfView; cam.fieldOfView = 40f;
                        Shader.SetGlobalFloat("_PrimalVMFovScale", 0f);
                        cam.Render();
                        cam.fieldOfView = fov;
                        camGo.transform.SetPositionAndRotation(eye, look);
                        if (vmT != null) vmT.SetParent(camGo.transform, true);
                    }
                    else cam.Render();
                    RenderTexture.active = rt;
                    tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                    tex.Apply();
                    RenderTexture.active = null;
                    string file = Path.Combine(outDir, (SideView ? "side_" : "after_") + st[0] + ".png");
                    File.WriteAllBytes(file, tex.EncodeToPNG());
                    sb.AppendLine(file);
                }
            }
            finally
            {
                thr.PreviewCleanup();
                cam.targetTexture = null;
                Object.DestroyImmediate(rt);
                Object.DestroyImmediate(tex);
                Object.DestroyImmediate(root);
            }
            return sb.ToString();
        }
    }
}
