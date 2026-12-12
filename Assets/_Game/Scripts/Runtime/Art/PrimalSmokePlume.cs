using UnityEngine;

namespace Primal.Art
{
    /// <summary>
    /// Tombul, stilize duman: cocuk "puf" nesneleri yukselir, buyur, ruzgarla kayar,
    /// tepede kuculup kaybolur ve dibe geri doner. Seffaflik gerektirmez (How-to tarzi tiknaz VFX).
    /// </summary>
    [ExecuteAlways]
    public class PrimalSmokePlume : MonoBehaviour
    {
        public float riseSpeed = 6f;
        public float height = 90f;
        public float startScale = 0.6f;
        public float endScale = 3.2f;
        public Vector3 wind = new Vector3(4f, 0f, 1.5f);
        public float spin = 8f;

        Transform[] _puffs;
        float[] _phase;
        Vector3[] _jitter;

        void OnEnable()
        {
            Cache();
            // Editorde de duman gorunsun: sabit bir an cizilir (sahne her karede kirlenmesin)
            if (!Application.isPlaying) Apply(7.3f);
        }

        void Cache()
        {
            int n = transform.childCount;
            _puffs = new Transform[n];
            _phase = new float[n];
            _jitter = new Vector3[n];
            var rng = new System.Random(n * 31 + 7);
            for (int i = 0; i < n; i++)
            {
                _puffs[i] = transform.GetChild(i);
                _phase[i] = (float)i / n;
                _jitter[i] = new Vector3((float)rng.NextDouble() - 0.5f, 0f, (float)rng.NextDouble() - 0.5f) * 8f;
            }
        }

        void Update()
        {
            if (!Application.isPlaying) return;
            Apply(Time.time);
        }

        void Apply(float time)
        {
            if (_puffs == null || _puffs.Length != transform.childCount) Cache();
            float cycle = height / Mathf.Max(0.01f, riseSpeed);
            for (int i = 0; i < _puffs.Length; i++)
            {
                float t = Mathf.Repeat(_phase[i] + time / cycle, 1f);
                var p = _puffs[i];
                p.localPosition = Vector3.up * (t * height) + wind * (t * t * cycle * 0.5f) + _jitter[i] * t;
                float grow = Mathf.Lerp(startScale, endScale, Mathf.Sqrt(t));
                float fade = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.08f, t)) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1f, 0.75f, t));
                p.localScale = Vector3.one * (grow * fade);
                p.localRotation = Quaternion.Euler(0f, spin * time + i * 47f, 0f);
            }
        }
    }
}
