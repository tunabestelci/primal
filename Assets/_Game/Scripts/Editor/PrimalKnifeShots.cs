using System.IO;
using Primal.Gameplay;
using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>
    /// Bicak / yakin dovus / yeni tutus onizlemeleri (edit modunda, oynatmadan: oynatma sonrasi kirli poz olmaz).
    /// Gecici (HideAndDontSave) kamera + PrimalSpearThrower.PreviewPose; "knifecut" icin kameranin onune
    /// yan yatmis bir av modeli (yalniz gorsel, bilesenleri kapali) konur. Ciktilar Captures/agents/player/.
    /// </summary>
    public static class PrimalKnifeShots
    {
        const string KitPath = "Assets/_Game/Resources/PrimalHandsKit.asset";
        const string SpearPath = "Assets/_Game/Art/Models/Actors/Spear.fbx";
        const string KnifePath = "Assets/_Game/Art/Models/Actors/Knife.fbx";
        public static string OutDir = "Captures/agents/player";
        public static System.Action<PrimalSpearThrower> Setup;
        public static string CarcassSpecies = "Assets/_Game/Data/Species/Species_Hipparion.asset";

        /// <summary>Kiti bicak modeline baglar (idempotent).</summary>
        [MenuItem("Primal/Hands/Bind Knife To Kit")]
        public static string BindKnife()
        {
            var kit = AssetDatabase.LoadAssetAtPath<PrimalHandsKit>(KitPath);
            var knife = AssetDatabase.LoadAssetAtPath<GameObject>(KnifePath);
            if (kit == null || knife == null) return "kit/knife yok";
            if (kit.KnifeModel != knife) { kit.KnifeModel = knife; EditorUtility.SetDirty(kit); AssetDatabase.SaveAssets(); }
            return "ok " + knife.name;
        }

        /// <summary>shots: "ad:durum:t" virgulle. side: disaridan bakis.</summary>
        public static string Render(string shots, int w, int h, bool side = false)
        {
            var kit = AssetDatabase.LoadAssetAtPath<PrimalHandsKit>(KitPath);
            if (kit == null || !kit.IsValid) return "kit yok";
            string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "../" + OutDir));
            Directory.CreateDirectory(outDir);

            Vector3 eye; Quaternion look;
            var spawn = GameObject.Find("PlayerSpawn");
            if (spawn != null)
            {
                eye = spawn.transform.position + Vector3.up * 1.62f;
                look = Quaternion.Euler(4f, spawn.transform.eulerAngles.y + 15f, 0f);
            }
            else { eye = new Vector3(0, 2, 0); look = Quaternion.identity; }

            var root = new GameObject("~KnifePreview") { hideFlags = HideFlags.HideAndDontSave };
            var camGo = new GameObject("~KnifePreviewCam") { hideFlags = HideFlags.HideAndDontSave };
            camGo.transform.SetParent(root.transform, false);
            camGo.transform.SetPositionAndRotation(eye, look);
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 74f; cam.nearClipPlane = 0.05f; cam.farClipPlane = 1500f; cam.enabled = false;
            var main = Camera.main;
            if (main != null) { cam.clearFlags = main.clearFlags; cam.backgroundColor = main.backgroundColor; cam.cullingMask = main.cullingMask | (1 << PrimalLayers.Player); }

            var thrGo = new GameObject("~KnifePreviewThrower") { hideFlags = HideFlags.HideAndDontSave };
            thrGo.transform.SetParent(root.transform, false);
            thrGo.SetActive(false);
            var thr = thrGo.AddComponent<PrimalSpearThrower>();
            thr.Hands = kit;
            thr.SpearModel = AssetDatabase.LoadAssetAtPath<GameObject>(SpearPath);
            thr.KnifeModel = AssetDatabase.LoadAssetAtPath<GameObject>(KnifePath);
            if (Setup != null) Setup(thr);

            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            var sb = new System.Text.StringBuilder();
            GameObject carcass = null;
            try
            {
                foreach (var shot in shots.Split(','))
                {
                    var parts = shot.Trim().Split(':');
                    if (parts.Length < 3) continue;
                    string name = parts[0], state = parts[1];
                    float t = float.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture);
                    bool withCarcass = parts.Length > 3 && parts[3] == "c";
                    Vector3 camEye = eye; Quaternion camLook = look;
                    if (withCarcass)
                    {
                        // kesme cekimi: asagi bakan kamera, onunde yere yatmis av
                        camLook = Quaternion.Euler(50f, look.eulerAngles.y, 0f);
                        if (carcass == null) carcass = SpawnCarcass(root.transform, eye, look);
                    }
                    if (carcass != null) carcass.SetActive(withCarcass);
                    camGo.transform.SetPositionAndRotation(camEye, camLook);
                    thr.PreviewPose(cam, state, t);
                    foreach (var tr in camGo.GetComponentsInChildren<Transform>(true)) tr.gameObject.hideFlags = HideFlags.HideAndDontSave;
                    if (side)
                    {
                        Transform vmT = camGo.transform.Find("ViewModel");
                        if (vmT != null) vmT.SetParent(root.transform, true);
                        Vector3 sp = camEye + camLook * new Vector3(0.9f, 0.05f, 0.35f), tp = camEye + camLook * new Vector3(0.15f, -0.2f, 0.4f);
                        camGo.transform.SetPositionAndRotation(sp, Quaternion.LookRotation(tp - sp, Vector3.up));
                        float fov = cam.fieldOfView; cam.fieldOfView = 40f;
                        Shader.SetGlobalFloat("_PrimalVMFovScale", 0f);
                        cam.Render();
                        cam.fieldOfView = fov;
                        camGo.transform.SetPositionAndRotation(camEye, camLook);
                        if (vmT != null) vmT.SetParent(camGo.transform, true);
                    }
                    else cam.Render();
                    RenderTexture.active = rt;
                    tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                    tex.Apply();
                    RenderTexture.active = null;
                    string file = Path.Combine(outDir, (side ? "side_" : "fp_") + name + ".png");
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

        static GameObject SpawnCarcass(Transform parent, Vector3 eye, Quaternion look)
        {
            var sp = AssetDatabase.LoadAssetAtPath<PreySpecies>(CarcassSpecies);
            if (sp == null || sp.Prefab == null) return null;
            var holder = new GameObject("~Carcass") { hideFlags = HideFlags.HideAndDontSave };
            holder.SetActive(false);   // bilesenler calismasin
            holder.transform.SetParent(parent, false);
            // prefabin kendisi degil yalniz gorunur kafesler (bilesen / OnValidate calismasin)
            var go = new GameObject("~CarcassMesh");
            go.transform.SetParent(holder.transform, false);
            Transform pr = sp.Prefab.transform;
            foreach (var r in sp.Prefab.GetComponentsInChildren<Renderer>(true))
            {
                Mesh m = null;
                var smr = r as SkinnedMeshRenderer;
                if (smr != null) m = smr.sharedMesh;
                else { var mf = r.GetComponent<MeshFilter>(); if (mf != null) m = mf.sharedMesh; }
                if (m == null || !r.enabled || !r.gameObject.activeSelf) continue;
                var part = new GameObject(r.name);
                part.transform.SetParent(go.transform, false);
                Matrix4x4 rel = pr.worldToLocalMatrix * r.transform.localToWorldMatrix;
                if (smr != null && smr.rootBone == null) rel = pr.worldToLocalMatrix * smr.transform.localToWorldMatrix;
                part.transform.localPosition = rel.GetColumn(3);
                part.transform.localRotation = rel.rotation;
                part.transform.localScale = rel.lossyScale;
                part.AddComponent<MeshFilter>().sharedMesh = m;
                part.AddComponent<MeshRenderer>().sharedMaterials = r.sharedMaterials;
            }
            foreach (var tr in go.GetComponentsInChildren<Transform>(true)) tr.gameObject.hideFlags = HideFlags.HideAndDontSave;
            Vector3 fwd = look * Vector3.forward; fwd.y = 0; fwd.Normalize();
            Vector3 p = eye + fwd * 1.35f;
            float gy = eye.y - 1.62f;
            RaycastHit hit;
            if (Physics.Raycast(p + Vector3.up * 3f, Vector3.down, out hit, 10f, PrimalLayers.GroundMask)) gy = hit.point.y;
            // yan yatmis: govde ekseni bakisa dik, sirt kameradan uzakta
            // govde bakis yonunde (bas uzakta, hafif capraz), yana yatmis: bacaklar sola uzanir
            Quaternion rot = Quaternion.LookRotation(Quaternion.Euler(0f, 28f, 0f) * fwd, Vector3.up) * Quaternion.Euler(0f, 0f, -92f);
            go.transform.SetPositionAndRotation(new Vector3(p.x, gy, p.z), rot);
            var b = new Bounds(go.transform.position, Vector3.zero);
            foreach (var r in go.GetComponentsInChildren<Renderer>(true)) b.Encapsulate(r.bounds);
            Vector3 off = new Vector3(p.x - b.center.x, gy - b.min.y + 0.02f, p.z - b.center.z);
            go.transform.position += off;
            holder.SetActive(true);
            return holder;
        }

        /// <summary>Dosyalari tek bir temas sayfasinda birlestirir (her hucreye etiket kutusu yok; dosya sirasi).</summary>
        public static string Sheet(string outFile, string[] files, int cols, int cw, int ch)
        {
            int rows = (files.Length + cols - 1) / cols;
            var sheet = new Texture2D(cols * cw, rows * ch, TextureFormat.RGB24, false);
            var px = new Color[cols * cw * rows * ch];
            for (int i = 0; i < px.Length; i++) px[i] = new Color(0.08f, 0.08f, 0.08f);
            sheet.SetPixels(px);
            for (int i = 0; i < files.Length; i++)
            {
                var src = new Texture2D(2, 2);
                src.LoadImage(File.ReadAllBytes(files[i]));
                int cx = (i % cols) * cw, cy = (rows - 1 - i / cols) * ch;
                for (int y = 2; y < ch - 2; y++)
                    for (int x = 2; x < cw - 2; x++)
                        sheet.SetPixel(cx + x, cy + y, src.GetPixelBilinear((float)x / cw, (float)y / ch));
                Object.DestroyImmediate(src);
            }
            sheet.Apply();
            File.WriteAllBytes(outFile, sheet.EncodeToPNG());
            Object.DestroyImmediate(sheet);
            return outFile;
        }
    }
}
