using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Takas Sunagi: lesi buraya surukle, kabuga (para) donussun.
    /// Halka icine giren lesi satar; uzaktan gorunsun diye tepesinde isik ve yanip sonen halka var.
    /// </summary>
    public class PrimalSellAltar : MonoBehaviour
    {
        public float Radius = 6f;
        public Transform Ring;      // yanip sonen halka (istege bagli)
        public Light Glow;

        float pulse;

        void Update()
        {
            Vector3 c = transform.position;
            foreach (var k in PrimalCarcass.All.ToArray())
            {
                if (k == null || k.Sold) continue;
                Vector3 d = k.Center - c; d.y = 0;
                if (d.magnitude < Radius + Mathf.Sqrt(k.WeightKg) * 0.01f)
                {
                    k.Sell(c);
                    pulse = 1f;
                }
            }

            // yakinda tasinan les varken halka parlar
            bool carrying = false;
            foreach (var k in PrimalCarcass.All)
                if (k != null && k.Holders.Count > 0 && (k.Center - c).sqrMagnitude < 60f * 60f) carrying = true;
            pulse = Mathf.Max(0f, pulse - Time.deltaTime * 1.2f);
            float wave = 0.5f + 0.5f * Mathf.Sin(Time.time * (carrying ? 6f : 2f));
            if (Ring != null)
                Ring.localScale = Vector3.one * (1f + 0.04f * wave + 0.25f * pulse);
            if (Glow != null)
                Glow.intensity = (carrying ? 3.5f : 1.8f) + wave * 0.8f + pulse * 8f;
        }

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.8f, 0.3f, 0.5f);
            Gizmos.DrawWireSphere(transform.position, Radius);
        }
    }
}
