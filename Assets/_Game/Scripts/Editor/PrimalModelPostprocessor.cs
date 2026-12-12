using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>
    /// Blender'dan gelen Primal modelleri icin ithalat ayarlari:
    /// Blender'in yumusak normalleri korunur, malzeme uretilmez (kendi shader'imizi atiyoruz),
    /// vertex renkleri (palet + ruzgar maskesi) aynen kalir.
    /// </summary>
    public class PrimalModelPostprocessor : AssetPostprocessor
    {
        const string Folder = "Assets/_Game/Art/Models/";

        static readonly string[][] Remaps =
        {
            new[] { "PRIMAL_Solid", "Assets/_Game/Art/Materials/M_Solid.mat" },
            new[] { "PRIMAL_Foliage", "Assets/_Game/Art/Materials/M_Foliage.mat" },
            new[] { "PRIMAL_Glow", "Assets/_Game/Art/Materials/M_Glow.mat" },
            new[] { "PRIMAL_Cave", "Assets/_Game/Art/Materials/M_Cave.mat" },
            new[] { "PRIMAL_Paint", "Assets/_Game/Art/Materials/M_Paint.mat" },
            new[] { "PRIMAL_Actor", "Assets/_Game/Art/Materials/M_Actor.mat" },
            new[] { "PRIMAL_Creature", "Assets/_Game/Art/Materials/M_Creature.mat" },
            new[] { "PRIMAL_CreatureParts", "Assets/_Game/Art/Materials/M_Creature.mat" },   // kurklu turlerde kilit/goz/dis alt-meshi
            new[] { "PRIMAL_Hands", "Assets/_Game/Art/Materials/Hands/M_Hands.mat" },
        };

        // Blender'da pisirilen yaratik/dekor dokulari: _A renk (+alfa kurk maskesi), _N normal haritasi
        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith("Assets/_Game/Art/Textures/")) return;
            var ti = (TextureImporter)assetImporter;
            string file = System.IO.Path.GetFileNameWithoutExtension(assetPath);
            ti.mipmapEnabled = true;
            ti.anisoLevel = 8;
            ti.wrapMode = TextureWrapMode.Repeat;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            if (file == "Tracks")
            {
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = false;
                ti.alphaSource = TextureImporterAlphaSource.FromInput;
                ti.alphaIsTransparency = false;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.maxTextureSize = 1024;
                return;
            }
            if (file == "FurNoise")
            {
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = false;
                ti.alphaSource = TextureImporterAlphaSource.None;
                ti.filterMode = FilterMode.Bilinear;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                return;
            }
            ti.wrapMode = file.StartsWith("Detail") ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            ti.maxTextureSize = assetPath.Contains("/Props/") ? 4096 : 2048;
            ti.filterMode = FilterMode.Trilinear;
            if (file.EndsWith("_N"))
            {
                ti.textureType = TextureImporterType.NormalMap;
            }
            else if (file.EndsWith("_M") && assetPath.Contains("/Creatures"))
            {
                // canli deri maskesi (R islaklik, G incelik, B AO): dogrusal veri
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = false;
                ti.alphaSource = TextureImporterAlphaSource.None;
                ti.maxTextureSize = 1024;
            }
            else
            {
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = true;
                ti.alphaSource = TextureImporterAlphaSource.FromInput;
                ti.alphaIsTransparency = false;
            }
        }

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(Folder)) return;
            var imp = (ModelImporter)assetImporter;
            // Blender malzeme adlari -> bizim malzemelerimiz (isimle eslenir, slot sirasindan bagimsiz)
            imp.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            imp.materialLocation = ModelImporterMaterialLocation.InPrefab;
            foreach (var pair in Remaps)
            {
                var mat = AssetDatabase.LoadAssetAtPath<Material>(pair[1]);
                if (mat != null) imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), pair[0]), mat);
            }
            // dokulu dekor (kaya, sunak): Blender'da PRIMAL_Tex_<Ad> malzemesi -> Materials/Props/M_<Ad>.mat
            foreach (var g in AssetDatabase.FindAssets("t:Material", new[] { PrimalTexturedProps.MatDir.TrimEnd('/') }))
            {
                var mp = AssetDatabase.GUIDToAssetPath(g);
                var mat = AssetDatabase.LoadAssetAtPath<Material>(mp);
                string nm = System.IO.Path.GetFileNameWithoutExtension(mp);
                if (mat != null && nm.StartsWith("M_")) imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "PRIMAL_Tex_" + nm.Substring(2)), mat);
            }
            imp.importNormals = ModelImporterNormals.Import;
            imp.importTangents = ModelImporterTangents.CalculateMikk;   // normal haritali yaratik ve dekorlar
            imp.importAnimation = false;
            imp.animationType = ModelImporterAnimationType.None;
            imp.importCameras = false;
            imp.importLights = false;
            imp.importBlendShapes = false;
            imp.meshCompression = ModelImporterMeshCompression.Off;
            imp.isReadable = assetPath.Contains("/Cave") || assetPath.Contains("/Creatures/");   // Creatures: kasaplik mesh dilimler
            imp.globalScale = 1f;
            imp.useFileScale = true;
            imp.bakeAxisConversion = true;
            imp.addCollider = false;
            // Aktorler (hayvanlar, kol, mizrak) parca hiyerarsisi korunur: kok her zaman dosya adiyla olusur.
            // (/CreaturesDev/: Derici gelistirme onizlemeleri icin gecici kopya; ayni ayarlar)
            bool creature = assetPath.Contains("/Creatures/") || assetPath.Contains("/CreaturesDev/");
            imp.preserveHierarchy = assetPath.Contains("/Actors/") || creature;

            // Yaratiklar: iskeletli (SkinnedMeshRenderer), animasyon klibi yok; kemikler kodla oynatilir.
            // UV0 doku, UV1 'Sway' (kil salinimi), UV2 'Strand' (kil cizgisi) korunur.
            if (creature)
            {
                imp.animationType = ModelImporterAnimationType.Generic;
                imp.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
                imp.optimizeGameObjects = false;
                imp.importAnimation = false;
                imp.skinWeights = ModelImporterSkinWeights.Standard;
            }

            // ---- Eller (birinci sahis viewmodel, Tools/Blender/primal_hands.py): iskeletli, kemik adlari
            // korunur (PrimalHands parmaklari adla bulur), animasyon yok; pozlar kodla kurulur.
            if (assetPath.Contains("/Models/Hands/"))
            {
                imp.preserveHierarchy = true;
                imp.animationType = ModelImporterAnimationType.Generic;
                imp.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
                imp.optimizeGameObjects = false;
                imp.importAnimation = false;
                imp.skinWeights = ModelImporterSkinWeights.Standard;
                imp.importTangents = ModelImporterTangents.CalculateMikk;
            }
        }

        /// <summary>
        /// Kurklu yaratiklar: kurk kabugu malzemeleri (alt-mesh sayisindan fazla malzemeler) Unity'de SON alt-meshi
        /// tekrar cizer, bu yuzden govde son alt-mesh olmalidir. FBX ithalati alt-meshleri ilk gorulen yuz sirasina
        /// gore diziyordu (govde = 0, kilit/goz/dis = 1): kabuklar govde yerine parcalari ciziyor, parcalarin kurk
        /// maskesi 0 oldugu icin hic piksel kalmiyordu -> kurk HIC gorunmuyordu. Burada en buyuk UV alanli alt-mesh
        /// (govde; parca UV adalari kucultulmus) sona tasinir.
        /// </summary>
        void OnPostprocessModel(GameObject g)
        {
            if (!(assetPath.Contains("/Creatures/") || assetPath.Contains("/CreaturesDev/"))) return;
            foreach (var smr in g.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                BodyLast(smr.sharedMesh, smr);
        }

        static void BodyLast(Mesh mesh, Renderer r)
        {
            if (mesh == null || mesh.subMeshCount < 2) return;
            var uv = mesh.uv;
            if (uv == null || uv.Length != mesh.vertexCount) return;
            int n = mesh.subMeshCount, best = 0;
            double bestA = -1;
            var tris = new int[n][];
            for (int s = 0; s < n; s++)
            {
                tris[s] = mesh.GetTriangles(s);
                double a = 0;
                var t = tris[s];
                for (int i = 0; i < t.Length; i += 3)
                {
                    Vector2 q0 = uv[t[i]], q1 = uv[t[i + 1]], q2 = uv[t[i + 2]];
                    a += System.Math.Abs((q1.x - q0.x) * (q2.y - q0.y) - (q2.x - q0.x) * (q1.y - q0.y));
                }
                if (a > bestA) { bestA = a; best = s; }
            }
            if (best == n - 1) return;
            var order = new System.Collections.Generic.List<int>();
            for (int s = 0; s < n; s++) if (s != best) order.Add(s);
            order.Add(best);
            var mats = r.sharedMaterials;
            var nm = new Material[mats.Length];
            for (int s = 0; s < mats.Length; s++) nm[s] = mats[s];
            for (int s = 0; s < n; s++)
            {
                mesh.SetTriangles(tris[order[s]], s, false);
                if (order[s] < mats.Length && s < nm.Length) nm[s] = mats[order[s]];
            }
            mesh.RecalculateBounds();
            r.sharedMaterials = nm;
        }
    }
}
