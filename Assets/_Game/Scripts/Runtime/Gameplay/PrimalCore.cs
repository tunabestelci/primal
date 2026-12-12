using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>Proje genelinde kullanilan katmanlar ve sabitler.</summary>
    public static class PrimalLayers
    {
        public const int Ground = 6;   // ada arazisi (hayvanlar zemini bununla bulur)
        public const int Prey = 7;     // av hayvanlari ve leşleri
        public const int Player = 8;   // oyuncu ve elindeki model

        public const int GroundMask = 1 << Ground;
        public const int PreyMask = 1 << Prey;
        /// <summary>Mizragin carpabilecegi her sey (oyuncu ve "Ignore Raycast" haric).</summary>
        public const int SpearMask = ~((1 << Player) | (1 << 2));
        /// <summary>Hayvanlarin kacindigi engeller: agac, kaya vb. (zemin, hayvan, oyuncu haric).</summary>
        public const int ObstacleMask = ~((1 << Ground) | (1 << Prey) | (1 << Player) | (1 << 2));
    }

    public static class PrimalWorld
    {
        /// <summary>Okyanus ve lagun ayni duzlemde.</summary>
        public const float WaterLevel = 0f;
        /// <summary>Ada yaricapi (sahnedeki PrimalHuntGame ayarlar).</summary>
        public static float IslandRadius = 510f;

        public static bool GroundHeight(Vector3 p, out float h, out Vector3 normal)
        {
            RaycastHit hit;
            if (Physics.Raycast(new Vector3(p.x, p.y + 60f, p.z), Vector3.down, out hit, 400f, PrimalLayers.GroundMask, QueryTriggerInteraction.Ignore))
            {
                h = hit.point.y; normal = hit.normal; return true;
            }
            h = p.y; normal = Vector3.up; return false;
        }
    }

    /// <summary>Bir vurusun tum bilgisi (ag kodu geldiginde de bu yapi aynen gonderilecek).</summary>
    public struct HitInfo
    {
        public float Damage;
        public Vector3 Point;
        public Vector3 Direction;
        public float Impulse;
        public PrimalHitZone Zone;
        public Transform Attacker;
    }
}
