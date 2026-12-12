using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Birinci sahis el seti: iskeletli sol/sag el modelleri ve viewmodel malzemeleri.
    /// Resources/PrimalHandsKit.asset olarak durur; PrimalSpearThrower calisirken kendisi yukler,
    /// boylece sahnede/oyuncu prefabinda hicbir sey degistirmeye gerek kalmaz.
    /// Olusturan: Primal > Hands > Apply (Editor/PrimalHandsSetup.cs).
    /// </summary>
    public class PrimalHandsKit : ScriptableObject
    {
        public const string ResourcePath = "PrimalHandsKit";

        public GameObject HandL;              // Art/Models/Hands/Hand_L.fbx
        public GameObject HandR;              // Art/Models/Hands/Hand_R.fbx
        public Material HandMaterial;         // Art/Materials/Hands/M_Hands.mat (Primal/Viewmodel)
        public Material SpearMaterial;        // Art/Materials/Hands/M_SpearView.mat (Primal/Viewmodel, vertex renk)
        [Tooltip("Ellerin sabit gorus acisi (derece). Kamera FOV'u degisse de eller bozulmaz.")]
        public float ViewmodelFov = 64f;
        [Tooltip("Mizrak sapinin tutulan yerdeki yaricapi (m) — kavrama cozucu icin")]
        public float ShaftRadius = 0.024f;
        [Tooltip("Mizrak merkezinden tutulan noktaya (m, mizrak ekseni boyunca, geriye)")]
        public float GripOffset = 0.12f;
        [Tooltip("Cakmaktasi bicak (Art/Models/Actors/Knife.fbx, pivot sap ortasi, agiz +Z)")]
        public GameObject KnifeModel;

        public static PrimalHandsKit Load()
        {
            return Resources.Load<PrimalHandsKit>(ResourcePath);
        }

        public bool IsValid { get { return HandL != null && HandR != null; } }
    }
}
