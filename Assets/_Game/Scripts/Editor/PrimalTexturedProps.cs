using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>
    /// Blender'da pisirilen dekor dokulari (Textures/Props/<Ad>_A.png + _N.png) icin malzeme uretir
    /// ve ilgili modelleri yeniden ice aktarir (PRIMAL_Tex_<Ad> -> M_<Ad>).
    /// </summary>
    public static class PrimalTexturedProps
    {
        public const string TexDir = "Assets/_Game/Art/Textures/Props/";
        public const string MatDir = "Assets/_Game/Art/Materials/Props/";

        [MenuItem("Primal/Faz 0/Dokulu Dekor Malzemeleri")]
        public static void Ensure()
        {
            System.IO.Directory.CreateDirectory(MatDir);
            var sh = Shader.Find("Primal/Creature");
            int made = 0;
            foreach (var g in AssetDatabase.FindAssets("t:Texture2D", new[] { TexDir.TrimEnd('/') }))
            {
                string tp = AssetDatabase.GUIDToAssetPath(g);
                string file = System.IO.Path.GetFileNameWithoutExtension(tp);
                if (!file.EndsWith("_A")) continue;
                string name = file.Substring(0, file.Length - 2);
                string mp = MatDir + "M_" + name + ".mat";
                var m = AssetDatabase.LoadAssetAtPath<Material>(mp);
                if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, mp); made++; }
                m.shader = sh;
                m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(tp));
                m.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + name + "_N.png"));
                m.SetFloat("_UseTex", 1f);
                m.SetFloat("_BumpScale", 1.0f);
                m.SetTexture("_DetailNormal", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Game/Art/Textures/DetailNoise_N.png"));
                m.SetFloat("_DetailTiling", 28f);
                m.SetFloat("_DetailStrength", 0.22f);
                if (m.HasProperty("_LockData")) m.SetFloat("_LockData", 0f);   // kaya: kilit UV'si yok (salinim/kesim kapali)
                // tas v2: oyuk koyulugu zaten albedoda (AO); normalden gelen ek kararma catlak gibi gorunmesin
                m.SetFloat("_Cavity", 0.3f);
                if (m.HasProperty("_Wrap")) m.SetFloat("_Wrap", 0.3f);
                if (m.HasProperty("_Scatter")) m.SetFloat("_Scatter", 0.1f);
                if (m.HasProperty("_BackRim")) m.SetFloat("_BackRim", 0f);
                if (m.HasProperty("_SpecStrength")) m.SetFloat("_SpecStrength", 0.3f);
                if (m.HasProperty("_SkinSpec")) m.SetFloat("_SkinSpec", 0.12f);
                if (m.HasProperty("_RimStrength")) m.SetFloat("_RimStrength", 0.05f);
                if (m.HasProperty("_FurLength")) m.SetFloat("_FurLength", 0f);
                if (m.HasProperty("_FurRootDark")) m.SetFloat("_FurRootDark", 0f);
                EditorUtility.SetDirty(m);
            }
            AssetDatabase.SaveAssets();
            // malzemeyi kullanan modelleri yeniden ice aktar (remap ancak simdi bulunur)
            foreach (var g in AssetDatabase.FindAssets("t:Model", new[] { "Assets/_Game/Art/Models" }))
            {
                string mp = AssetDatabase.GUIDToAssetPath(g);
                string n = System.IO.Path.GetFileNameWithoutExtension(mp);
                if (AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + n + "_A.png") != null || n == "TradeAltar")
                    AssetDatabase.ImportAsset(mp, ImportAssetOptions.ForceUpdate);
            }
            Debug.Log("[Primal] Dokulu dekor malzemeleri hazir (" + made + " yeni).");
        }
    }
}
