using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>
    /// Kasaplik icin: yaratik FBX'leri calisma zamaninda okunabilir (mesh dilimleme) ve kesit/vurgu malzemeleri.
    /// </summary>
    public class PrimalCreatureReadable : AssetPostprocessor
    {
        void OnPreprocessModel()
        {
            if (!assetPath.Contains("/Art/Models/Creatures/")) return;
            var mi = (ModelImporter)assetImporter;
            if (!mi.isReadable) mi.isReadable = true;
        }
    }

    public static class PrimalButcherSetup
    {
        [MenuItem("Primal/Kasaplik/Malzemeleri Kur")]
        public static void Ensure()
        {
            const string dir = "Assets/_Game/Resources/";
            var meat = AssetDatabase.LoadAssetAtPath<Material>(dir + "PrimalMeatCut.mat");
            if (meat == null)
            {
                var sh = Shader.Find("Universal Render Pipeline/Lit");
                meat = new Material(sh);
                meat.SetColor("_BaseColor", new Color(0.55f, 0.07f, 0.06f, 1f));
                meat.SetFloat("_Smoothness", 0.55f);
                meat.SetFloat("_Metallic", 0f);
                AssetDatabase.CreateAsset(meat, dir + "PrimalMeatCut.mat");
            }
            var hl = AssetDatabase.LoadAssetAtPath<Material>(dir + "PrimalCutHighlight.mat");
            if (hl == null)
            {
                hl = new Material(Shader.Find("Primal/CutHighlight"));
                AssetDatabase.CreateAsset(hl, dir + "PrimalCutHighlight.mat");
            }
            // kesit kapagi + kemik ucu: mermerli et / yag halkasi / kemik kesiti (cift yuzlu)
            var cap = AssetDatabase.LoadAssetAtPath<Material>(dir + "PrimalMeatCap.mat");
            if (cap == null)
            {
                cap = new Material(Shader.Find("Primal/MeatCut")) { enableInstancing = true };
                cap.SetFloat("_Cull", 0f);
                AssetDatabase.CreateAsset(cap, dir + "PrimalMeatCap.mat");
            }
            AssetDatabase.SaveAssets();
        }
    }
}
