using System.Collections.Generic;
using System.IO;
using System.Linq;
using Primal.Gameplay;
using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>
    /// Derici: yaratik derisi + kurk malzemeleri ve kil hareketi kurulumu (idempotent).
    /// Apply(): her tur icin M_&lt;Tur&gt;.mat (Primal/Creature) ve M_&lt;Tur&gt;_FurK.mat kabuklarini tur tablosundaki
    /// degerlerle gunceller (canli deri maskesi _M, islak parlama, isik gecirgenligi, kurk tarama/salinim),
    /// creature prefab'larina PrimalFurMotion ekler ve PrimalFurLod yakin/uzak dizilerini yeniler.
    /// PrimalHuntSetup'in yaratik kurulumundan SONRA cagrilmalidir (o, malzemeleri M_Creature'dan yeniden kopyalar).
    /// </summary>
    public static class PrimalSkinSetup
    {
        const string MatDir = "Assets/_Game/Art/Materials/Creatures/";
        const string TexDir = "Assets/_Game/Art/Textures/Creatures/";
        const string PrefabDir = "Assets/_Game/Prefabs/Creatures/";
        const string ProtoPath = "Assets/_Game/Art/Materials/M_Creature.mat";

        public static readonly string[] Species =
        {
            "Hipparion", "Compsognathus", "Protoceratops", "Smilodon", "Entelodon", "Glyptodon", "Megaloceros", "Gastornis",
            "Parasaurolophus", "Mammoth", "Triceratops", "Stegosaurus", "TRex", "WoollyRhino", "CaveBear", "DireWolf",
            "Ankylosaurus", "Velociraptor", "Megatherium",
        };

        /// <summary>Tur gorunumu: kurk kabugu + deri ayarlari.</summary>
        public class Look
        {
            public float FurLen, Clump = 0.012f, Density = 380f, Droop = 0.6f, Comb = 0.8f, Thin = 1f, RootDark = 0.5f, TipLight = 0.1f;
            public int Shells;
            public float SkinSpec = 0f, Bump = 1f, Detail = 0.3f, DetailTiling = 34f, Cavity = 0.45f;
            public float SSS = 0.6f, WetGloss = 0.8f, AO = 0.8f, Saturation = 1.08f;
            public float Sway = 1f, Wind = 0.12f, StrandTiling = 1f, Strand = 0.55f, SplitStart = 0.55f;
            public float MotionFreq = 2.2f;
            public float Hang = 0f, Loft = 0.1f, HangLift = 0.25f;   // uzun yun: kokten Loft m kalkar, kalani yercekimiyle deriye teget sarkar
            public Color SSSColor = new Color(1f, 0.36f, 0.24f);
        }

        public static Look LookFor(string id)
        {
            switch (id)
            {
                // --- kurklu memeliler (kisa kil: yatik ve parlak; uzun yun: agir, sarkik, yavas salinim)
                // FurLen = en uzun kil (m, _A.png alfa = bu boyun orani), Clump = kil tutami eni (m) -> _FurDensity meshten
                case "Hipparion": return new Look { FurLen = 0.024f, Clump = 0.006f, Shells = 6, Droop = 0.25f, Comb = 1.1f, Thin = 1.0f, MotionFreq = 2.6f, StrandTiling = 1f };
                case "Smilodon": return new Look { FurLen = 0.03f, Clump = 0.007f, Shells = 7, Droop = 0.25f, Comb = 1.15f, Thin = 1.0f, MotionFreq = 2.5f };
                case "Megaloceros": return new Look { FurLen = 0.05f, Clump = 0.009f, Shells = 8, Droop = 0.45f, Comb = 1.0f, MotionFreq = 2.0f };
                case "Entelodon": return new Look { FurLen = 0.045f, Clump = 0.009f, Shells = 7, Thin = 0.8f, Droop = 0.2f, Comb = 0.7f, RootDark = 0.45f, Detail = 0.35f, MotionFreq = 2.2f, StrandTiling = 1f };
                // uzun kurklu turler (gergedan, magara ayisi, tembel hayvan) de _FurHang kullanir: kil kokten Loft kadar
                // kalkar, kalani govdeye teget sarkar (sicrayip duran 'diken' gorunumu yok, hayvan kalkinca da asagi duser)
                // mamut: uzun sarkan yun etegi (_FurHang): en uzun kil 0.85 m (yan alti), kokte 0.12 m kabarik alt yun,
                // kalan boy deriye teget sarkar (HangLift: hafif disa) -> yanlarda dikey yun tutamlari, karin altinda perde
                case "Mammoth": return new Look { FurLen = 0.85f, Clump = 0.05f, Shells = 22, Hang = 1f, Loft = 0.12f, HangLift = 0.15f, Droop = 1.0f, Comb = 0.85f, Thin = 1.0f, RootDark = 0.62f, TipLight = 0.22f, Sway = 0.9f, MotionFreq = 1.3f, StrandTiling = 1f, Strand = 0.65f, SplitStart = 0.45f };
                case "WoollyRhino": return new Look { FurLen = 0.26f, Clump = 0.028f, Shells = 14, Hang = 1f, Loft = 0.08f, HangLift = 0.18f, Droop = 0.95f, Comb = 0.85f, Thin = 1.0f, RootDark = 0.6f, TipLight = 0.2f, MotionFreq = 1.5f, StrandTiling = 1f, Strand = 0.65f };
                case "CaveBear": return new Look { FurLen = 0.13f, Clump = 0.024f, Shells = 12, Hang = 0.8f, Loft = 0.06f, HangLift = 0.3f, Droop = 0.7f, Comb = 0.85f, RootDark = 0.58f, TipLight = 0.2f, MotionFreq = 1.8f };
                case "DireWolf": return new Look { FurLen = 0.06f, Clump = 0.011f, Shells = 9, Droop = 0.45f, Comb = 1.05f, TipLight = 0.18f, MotionFreq = 2.4f };
                case "Megatherium": return new Look { FurLen = 0.28f, Clump = 0.03f, Shells = 14, Hang = 1f, Loft = 0.07f, HangLift = 0.2f, Droop = 1.1f, Comb = 0.8f, Thin = 1.0f, RootDark = 0.6f, TipLight = 0.2f, MotionFreq = 1.4f, StrandTiling = 1f, Strand = 0.65f };
                // --- tuylu kus: genis, yassi tuy demetleri
                case "Gastornis": return new Look { FurLen = 0.06f, Clump = 0.022f, Shells = 7, Thin = 1.15f, Droop = 0.8f, Comb = 1.2f, RootDark = 0.42f, MotionFreq = 2.0f, StrandTiling = 2f, Strand = 0.4f };
                // dinozor: kabuk kurk yok (tuy dokusu yalniz albedo + kilitler)
                case "Velociraptor": return new Look { SkinSpec = 0.3f, Bump = 0.9f, Detail = 0.3f, DetailTiling = 44f, Cavity = 0.4f, MotionFreq = 2.8f, StrandTiling = 2f, Strand = 0.4f };
                // --- zirh / kabuk
                case "Glyptodon": return new Look { SkinSpec = 0.25f, Bump = 1.05f, Detail = 0.3f, DetailTiling = 40f, Cavity = 0.5f, SSS = 0.35f };
                case "Ankylosaurus": return new Look { SkinSpec = 0.3f, Bump = 1.0f, Detail = 0.3f, DetailTiling = 46f, Cavity = 0.5f, SSS = 0.4f, MotionFreq = 1.5f };
                // --- pullu dinozorlar: yumusak yag parlamasi, olculu kabartma (kuru/catlak gorunmesin)
                case "TRex": return new Look { SkinSpec = 0.42f, Bump = 0.9f, Detail = 0.28f, DetailTiling = 48f, Cavity = 0.4f, SSS = 0.55f, MotionFreq = 1.5f, StrandTiling = 2f, Strand = 0.4f };
                case "Triceratops": return new Look { SkinSpec = 0.4f, Bump = 0.9f, Detail = 0.28f, DetailTiling = 48f, Cavity = 0.4f, SSS = 0.5f, MotionFreq = 1.5f };
                case "Stegosaurus": return new Look { SkinSpec = 0.4f, Bump = 0.9f, Detail = 0.28f, DetailTiling = 48f, Cavity = 0.4f, SSS = 0.5f, MotionFreq = 1.5f };
                case "Parasaurolophus": return new Look { SkinSpec = 0.4f, Bump = 0.9f, Detail = 0.28f, DetailTiling = 48f, Cavity = 0.4f, SSS = 0.55f, MotionFreq = 1.7f };
                case "Protoceratops": return new Look { SkinSpec = 0.38f, Bump = 0.9f, Detail = 0.3f, DetailTiling = 44f, Cavity = 0.42f, SSS = 0.6f, MotionFreq = 2.4f };
                case "Compsognathus": return new Look { SkinSpec = 0.38f, Bump = 0.85f, Detail = 0.3f, DetailTiling = 40f, Cavity = 0.4f, SSS = 0.7f, MotionFreq = 3.0f, StrandTiling = 2f, Strand = 0.4f };
                default: return new Look { SkinSpec = 0.4f, Bump = 0.9f, Detail = 0.28f, DetailTiling = 48f, Cavity = 0.4f };
            }
        }

        /// <summary>Tur malzemesini verilen dokularla ayarlar (kaydetmez).</summary>
        public static void Configure(Material m, Look lk, Texture2D albedo, Texture2D normal, Texture2D mask)
        {
            m.shader = Shader.Find("Primal/Creature");
            if (albedo != null) { m.SetTexture("_BaseMap", albedo); m.SetFloat("_UseTex", 1f); }
            if (normal != null) m.SetTexture("_BumpMap", normal);
            m.SetTexture("_FurNoise", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Game/Art/Textures/FurNoise.png"));
            m.SetTexture("_DetailNormal", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Game/Art/Textures/DetailNoise_N.png"));
            m.SetTexture("_MaskMap", mask);
            m.SetFloat("_UseMask", mask != null ? 1f : 0f);
            m.SetFloat("_Saturation", lk.Saturation);
            m.SetFloat("_BumpScale", lk.Bump);
            m.SetFloat("_SkinSpec", lk.SkinSpec);
            m.SetFloat("_DetailTiling", lk.DetailTiling);
            m.SetFloat("_DetailStrength", lk.Detail);
            m.SetFloat("_Cavity", lk.Cavity);
            m.SetFloat("_WetGloss", lk.WetGloss);
            m.SetFloat("_SSS", lk.SSS);
            m.SetColor("_SSSColor", lk.SSSColor);
            m.SetFloat("_AOStrength", lk.AO);
            m.SetFloat("_FurLength", lk.FurLen);
            m.SetFloat("_FurDensity", lk.Density);
            m.SetFloat("_FurDroop", lk.Droop);
            m.SetFloat("_FurComb", lk.Comb);
            m.SetFloat("_FurThin", lk.Thin);
            m.SetFloat("_FurRootDark", lk.RootDark);
            m.SetFloat("_FurTipLight", lk.TipLight);
            m.SetFloat("_ShellH", 0f);
            m.SetFloat("_SwayStrength", lk.Sway);
            m.SetFloat("_WindStrength", lk.Wind);
            m.SetFloat("_StrandTiling", lk.StrandTiling);
            m.SetFloat("_StrandStrength", lk.Strand);
            m.SetFloat("_LockSplitStart", lk.SplitStart);
            m.renderQueue = -1;
        }

        /// <summary>Taban malzemeden kurk kabuklari (kaydetmez).</summary>
        public static Material[] MakeShells(Material baseMat, Look lk)
        {
            if (lk.Shells <= 0 || lk.FurLen <= 0f) return new Material[0];
            var furShader = Shader.Find("Primal/CreatureFur");
            var shells = new Material[lk.Shells];
            for (int k = 0; k < lk.Shells; k++)
            {
                var f = new Material(baseMat) { shader = furShader };
                f.SetFloat("_ShellH", (k + 1f) / lk.Shells);
                f.SetFloat("_FurHang", lk.Hang);
                f.SetFloat("_FurLoft", lk.Loft);
                f.SetFloat("_FurHangLift", lk.HangLift);
                f.renderQueue = 2450 + k;
                shells[k] = f;
            }
            return shells;
        }

        static Mesh MeshOf(string id)
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + id + ".prefab");
            var smr = go != null ? go.GetComponentInChildren<SkinnedMeshRenderer>() : null;
            return smr != null ? smr.sharedMesh : null;
        }

        /// <summary>Govde alt-meshinin (son) ortalama doku olcegi: UV biriminin dunya karsiligi (m).</summary>
        public static float MetersPerUV(Mesh mesh)
        {
            var v = mesh.vertices; var uv = mesh.uv;
            if (uv == null || uv.Length != v.Length) return 4f;
            var t = mesh.GetTriangles(mesh.subMeshCount - 1);
            double a3 = 0, a2 = 0;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 p0 = v[t[i]], p1 = v[t[i + 1]], p2 = v[t[i + 2]];
                Vector2 q0 = uv[t[i]], q1 = uv[t[i + 1]], q2 = uv[t[i + 2]];
                a3 += Vector3.Cross(p1 - p0, p2 - p0).magnitude * 0.5;
                a2 += Mathf.Abs((q1.x - q0.x) * (q2.y - q0.y) - (q2.x - q0.x) * (q1.y - q0.y)) * 0.5;
            }
            return a2 > 1e-8 ? (float)System.Math.Sqrt(a3 / a2) : 4f;
        }

        static Material SaveMat(Material m, string path)
        {
            var old = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (old != null)
            {
                old.shader = m.shader;
                old.CopyPropertiesFromMaterial(m);
                old.renderQueue = m.renderQueue;
                EditorUtility.SetDirty(old);
                Object.DestroyImmediate(m);
                return old;
            }
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        [MenuItem("Primal/Derici/Deri ve Kurk Uygula")]
        public static void Apply()
        {
            if (!AssetDatabase.IsValidFolder(MatDir.TrimEnd('/')))
                AssetDatabase.CreateFolder("Assets/_Game/Art/Materials", "Creatures");
            var proto = AssetDatabase.LoadAssetAtPath<Material>(ProtoPath);
            int nm = 0, np = 0;
            foreach (var id in Species) if (ApplyOne(id, proto, ref np)) nm++;
            AssetDatabase.SaveAssets();
            Debug.Log("[Primal] Derici: " + nm + " tur malzemesi, " + np + " prefab guncellendi");
        }

        /// <summary>Tek tur icin malzeme + kabuklar + prefab (diger turlere dokunmaz).</summary>
        public static bool ApplyOne(string id)
        {
            int np = 0;
            bool ok = ApplyOne(id, AssetDatabase.LoadAssetAtPath<Material>(ProtoPath), ref np);
            AssetDatabase.SaveAssets();
            return ok;
        }

        static bool ApplyOne(string id, Material proto, ref int np)
        {
            {
                var albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + id + "_A.png");
                if (albedo == null) return false;
                var normal = AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + id + "_N.png");
                var mask = AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + id + "_M.png");
                var lk = LookFor(id);
                var m = proto != null ? new Material(proto) : new Material(Shader.Find("Primal/Creature"));
                Configure(m, lk, albedo, normal, mask);
                var mesh = MeshOf(id);
                if (mesh != null && lk.FurLen > 0f) m.SetFloat("_FurDensity", MetersPerUV(mesh) / lk.Clump);
                var baseMat = SaveMat(m, MatDir + "M_" + id + ".mat");
                var shells = MakeShells(baseMat, lk);
                for (int k = 0; k < shells.Length; k++) shells[k] = SaveMat(shells[k], MatDir + "M_" + id + "_Fur" + k + ".mat");
                // fazla kalan eski kabuklar (kabuk sayisi azaldiysa) prefab'dan cikar; dosyalar zararsiz kalir
                if (PatchPrefab(id, baseMat, shells, lk)) np++;
                return true;
            }
        }

        static bool PatchPrefab(string id, Material baseMat, Material[] shells, Look lk)
        {
            string path = PrefabDir + id + ".prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null) return false;
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var smr = root.GetComponentInChildren<SkinnedMeshRenderer>();
                if (smr == null) return false;
                int sub = smr.sharedMesh != null ? smr.sharedMesh.subMeshCount : 1;
                smr.sharedMaterials = PrimalFurLod.Fit(new[] { baseMat }, sub);
                var lod = root.GetComponent<PrimalFurLod>();
                if (shells.Length > 0)
                {
                    if (lod == null) lod = root.AddComponent<PrimalFurLod>();
                    lod.Far = PrimalFurLod.Fit(new[] { baseMat }, sub);
                    lod.Near = PrimalFurLod.Fit(new[] { baseMat }.Concat(shells).ToArray(), sub);
                    // orta mesafe: kabuklarin yarisi (tek siralar), ust kabuk her zaman dahil
                    lod.Mid = PrimalFurLod.Fit(new[] { baseMat }.Concat(shells.Where((x, k) => (shells.Length - 1 - k) % 2 == 0)).ToArray(), sub);
                }
                else if (lod != null) Object.DestroyImmediate(lod);
                var mot = root.GetComponent<PrimalFurMotion>();
                if (mot == null) mot = root.AddComponent<PrimalFurMotion>();
                mot.Frequency = lk.MotionFreq;
                PrefabUtility.SaveAsPrefabAsset(root, path);
                return true;
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        // ------------------------------------------------------------------ onizleme (gelistirme)

        /// <summary>
        /// Oyun isigi altinda ekran disi kare: modeli gecici (HideAndDontSave) kurar, tur malzemesini bellekte yapar,
        /// kamerayla cizer, PNG yazar ve her seyi siler. Sahne kaydedilmez/degismez.
        /// motion: kil ataletini taklit et (dunya uzayi, ornegin kosudan ani durus icin hayvanin onune dogru).
        /// </summary>
        public static string RenderPreview(string modelPath, string texDir, string id, string outFile, Vector3 at,
            float yaw = 35f, float pitch = 10f, float zoom = 1f, int w = 1280, int h = 720, Vector3 motion = default, float focusY = 0.5f,
            float focusZ = 0f, float wind = -1f)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (model == null) return "model yok: " + modelPath;
            var albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(texDir + id + "_A.png");
            var normal = AssetDatabase.LoadAssetAtPath<Texture2D>(texDir + id + "_N.png");
            var mask = AssetDatabase.LoadAssetAtPath<Texture2D>(texDir + id + "_M.png");
            var lk = LookFor(id);
            var proto = AssetDatabase.LoadAssetAtPath<Material>(ProtoPath);
            var baseMat = proto != null ? new Material(proto) : new Material(Shader.Find("Primal/Creature"));
            Configure(baseMat, lk, albedo, normal, mask);
            var pm = model.GetComponentInChildren<SkinnedMeshRenderer>();
            if (pm != null && pm.sharedMesh != null && lk.FurLen > 0f) baseMat.SetFloat("_FurDensity", MetersPerUV(pm.sharedMesh) / lk.Clump);
            if (wind >= 0f) baseMat.SetFloat("_WindStrength", wind);
            var shells = MakeShells(baseMat, lk);
            var temps = new List<Object> { baseMat };
            temps.AddRange(shells);

            RaycastHit hit;
            Physics.SyncTransforms();
            if (Physics.Raycast(at + Vector3.up * 300f, Vector3.down, out hit, 600f)) at = hit.point;
            var go = (GameObject)Object.Instantiate(model);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.transform.position = at;
            go.transform.rotation = Quaternion.Euler(0, 180f, 0);
            temps.Add(go);
            var smr = go.GetComponentInChildren<SkinnedMeshRenderer>();
            smr.sharedMaterials = PrimalFurLod.Fit(new[] { baseMat }.Concat(shells).ToArray(), smr.sharedMesh.subMeshCount);
            smr.updateWhenOffscreen = true;
            var mpb = new MaterialPropertyBlock();
            Transform hips = FindDeep(go.transform, "Hips"), head = FindDeep(go.transform, "Head");
            mpb.SetVector("_FurMotionA", motion);
            mpb.SetVector("_FurMotionB", motion * 1.2f);
            mpb.SetVector("_FurHipsWS", hips != null ? hips.position : at);
            mpb.SetVector("_FurHeadWS", head != null ? head.position : at + Vector3.forward);
            smr.SetPropertyBlock(mpb);

            Bounds b = smr.bounds;
            float size = Mathf.Max(b.size.x, b.size.y, b.size.z);
            var camGo = new GameObject("_skincam") { hideFlags = HideFlags.HideAndDontSave };
            temps.Add(camGo);
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 32f;
            cam.nearClipPlane = 0.03f;
            cam.farClipPlane = 2000f;
            var main = Camera.main;
            if (main != null) { cam.clearFlags = main.clearFlags; cam.backgroundColor = main.backgroundColor; }
            var data = camGo.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            Vector3 c = new Vector3(b.center.x, b.min.y + b.size.y * focusY, b.center.z + b.size.z * focusZ);
            Vector3 dir = Quaternion.Euler(pitch, yaw, 0) * Vector3.forward;
            float dist = size * 0.5f / Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 1.25f / zoom;
            cam.transform.position = c - dir * dist;
            cam.transform.rotation = Quaternion.LookRotation(dir);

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
            Directory.CreateDirectory(Path.GetDirectoryName(outFile));
            File.WriteAllBytes(outFile, tex.EncodeToPNG());
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
            foreach (var o in temps) if (o != null) Object.DestroyImmediate(o);
            return "ok " + outFile;
        }

        static Transform FindDeep(Transform t, string n)
        {
            if (t.name == n) return t;
            for (int i = 0; i < t.childCount; i++)
            {
                var r = FindDeep(t.GetChild(i), n);
                if (r != null) return r;
            }
            return null;
        }
    }
}
