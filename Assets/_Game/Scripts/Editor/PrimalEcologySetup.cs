using Primal.Gameplay;
using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>
    /// Ekoloji kurulumu: PrimalEcology tablosunu (yurt biyomlari, suru sayilari, gunluk su duzeni, av/kavga)
    /// Assets/_Game/Data/Species altindaki tur varliklarina yazar. Tekrar calistirilabilir (idempotent).
    /// Sahnede bir PrimalHuntGame varsa nufus ayarlarini da gunceller (sahneyi KAYDETMEZ, yalniz kirli isaretler).
    /// Kurulum yapilmasa da oyun basinda ayarlanmamis turlere ayni degerler verilir (PrimalHuntGame.Awake).
    /// </summary>
    public static class PrimalEcologySetup
    {
        const string SpeciesDir = "Assets/_Game/Data/Species";

        [MenuItem("Primal/Ekoloji/Tur Ekolojisini Uygula")]
        public static void Apply()
        {
            int n = ApplySpecies();
            var game = Object.FindAnyObjectByType<PrimalHuntGame>();
            if (game != null)
            {
                Undo.RecordObject(game, "Primal ekoloji");
                ApplyGame(game);
                EditorUtility.SetDirty(game);
                UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(game.gameObject.scene);
            }
            Debug.Log("[Primal] Ekoloji uygulandi: " + n + " tur" + (game != null ? ", av oyunu ayarlandi" : ""));
        }

        /// <summary>Yalniz tur varliklari. Guncellenen tur sayisini dondurur.</summary>
        public static int ApplySpecies()
        {
            int n = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:PreySpecies", new[] { SpeciesDir }))
            {
                var sp = AssetDatabase.LoadAssetAtPath<PreySpecies>(AssetDatabase.GUIDToAssetPath(guid));
                if (sp == null) continue;
                if (!PrimalEcology.Fill(sp, true))
                {
                    Debug.LogWarning("[Primal] Ekoloji tablosunda yok: " + sp.name);
                    continue;
                }
                EditorUtility.SetDirty(sp);
                n++;
            }
            AssetDatabase.SaveAssets();
            return n;
        }

        /// <summary>Av oyunu nufus ayarlari (PrimalHuntSetup oyunu kurduktan sonra cagrilabilir).</summary>
        public static void ApplyGame(PrimalHuntGame game)
        {
            if (game == null) return;
            game.MaxPopulation = 220;
            game.MinHerdsPerSpecies = 1f;
            game.HerdSpacing = 140f;
            game.RespawnMinDistance = 220f;
            game.PredatorStartDistance = 200f;
            game.RespawnDelay = 12f;
        }
    }
}
