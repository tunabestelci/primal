using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>Hayvanin vurulabilir bir bolgesi (kafa, govde, bacak). Collider ile ayni objede durur.</summary>
    public class PrimalHitZone : MonoBehaviour
    {
        public PrimalPrey Owner;
        [Tooltip("Hasar carpani: kafa 2, govde 1, bacak 0.6")]
        public float Multiplier = 1f;
        public bool IsHead;
        [Tooltip("Zirh (kabuk, plaka, kalkan): mizrak sekip duser, hasar yok")]
        public bool Armored;
        [Tooltip("0: her yonden zirh (kabuk). 1: yalniz onden (yaka). 2: yalniz ustten (sirt plakalari)")]
        public int ArmorFacing;

        /// <summary>Bu dogrultudan (mizragin hiz yonu) gelen darbe zirha mi denk geliyor?</summary>
        public bool Deflects(Vector3 travelDir, Vector3 hitNormal)
        {
            if (!Armored) return false;
            if (ArmorFacing == 1)
            {
                var root = Owner != null ? Owner.transform : transform;
                return Vector3.Dot(travelDir.normalized, root.forward) < -0.35f;   // karsidan gelen
            }
            if (ArmorFacing == 2) return hitNormal.y > 0.45f;                          // sirt ustu
            return true;
        }
        [Tooltip("Ragdoll'da kuvvetin uygulanacagi parca (bos ise en yakin Rigidbody)")]
        public Transform Part;
    }
}
