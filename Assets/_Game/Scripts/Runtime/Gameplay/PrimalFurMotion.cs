using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Kil/kurk ikincil hareketi: kalca ve bas kemiginin dunya hareketinden yay-sondurucu ile atalet hesaplar ve
    /// SkinnedMeshRenderer'a (MaterialPropertyBlock) yazar. Shader (Primal/Creature kil kilitleri + Primal/CreatureFur
    /// kabuklari) uclari bu ataletle savurur: hayvan kosarken yele geriye akar, durunca one sallanir, adim
    /// zipladikca etek/yele hafif sekerek salinir, bas cevirince bas killari gecikir. Ruzgar shader'da.
    /// Kemikler kodla oynatildigi icin LateUpdate'te (PrimalCreatureRig'den sonra) olculur.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(1000)]
    public class PrimalFurMotion : MonoBehaviour
    {
        [Tooltip("Yay frekansi (Hz): buyuk hayvanda dusuk (agir, yavas salinim)")]
        public float Frequency = 2.2f;
        [Range(0.05f, 1f)] public float Damping = 0.3f;
        [Tooltip("Ivmeye tepki (boy basina yer degistirme / m/s^2)")]
        public float AccelGain = 0.05f;
        [Tooltip("Hiza karsi geriye akis (boy basina / m/s)")]
        public float DragGain = 0.05f;
        public float MaxOffset = 1.1f;

        static readonly int MotionAId = Shader.PropertyToID("_FurMotionA");
        static readonly int MotionBId = Shader.PropertyToID("_FurMotionB");
        static readonly int HipsId = Shader.PropertyToID("_FurHipsWS");
        static readonly int HeadId = Shader.PropertyToID("_FurHeadWS");

        struct Spring
        {
            public Vector3 Prev, PrevVel, X, V;
            public bool Init;

            public Vector3 Step(Vector3 pos, float dt, float w, float zeta, float accGain, float drag, float max)
            {
                if (!Init) { Prev = pos; PrevVel = Vector3.zero; X = V = Vector3.zero; Init = true; return X; }
                Vector3 vel = (pos - Prev) / dt;
                // isinlanma (yeniden dogma, ragdoll baslangici) -> sifirla
                if (vel.sqrMagnitude > 900f) { Prev = pos; PrevVel = Vector3.zero; return X; }
                Vector3 acc = (vel - PrevVel) / dt;
                acc = Vector3.ClampMagnitude(acc, 60f);
                Prev = pos;
                PrevVel = Vector3.Lerp(PrevVel, vel, 0.6f);
                // denge noktasi: hiza karsi geriye akis + ivmenin tersine savrulma (durunca one, kalkinca geriye)
                Vector3 target = -vel * drag - acc * accGain;
                target.y *= 0.6f;
                // yari kapali entegrasyon (buyuk dt'de patlamaz)
                Vector3 a = (target - X) * (w * w) - V * (2f * zeta * w);
                V += a * dt;
                X += V * dt;
                if (X.magnitude > max) { X = X.normalized * max; V *= 0.5f; }
                return X;
            }
        }

        Renderer smr;
        Transform hips, head;
        MaterialPropertyBlock mpb;
        Spring sa, sb;

        void Awake()
        {
            smr = GetComponentInChildren<SkinnedMeshRenderer>();
            hips = FindDeep(transform, "Hips") ?? (smr != null ? ((SkinnedMeshRenderer)smr).rootBone : null) ?? transform;
            head = FindDeep(transform, "Head") ?? hips;
            mpb = new MaterialPropertyBlock();
        }

        public void Retarget(Renderer r) { smr = r; }

        void OnEnable() { sa.Init = false; sb.Init = false; }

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

        void LateUpdate()
        {
            if (smr == null) return;
            float dt = Time.deltaTime;
            if (dt <= 1e-5f) return;
            dt = Mathf.Min(dt, 0.05f);
            if (!smr.isVisible) { sa.Init = false; sb.Init = false; return; }
            float w = Mathf.PI * 2f * Frequency;
            Vector3 hp = hips.position, dp = head.position;
            Vector3 ma = sa.Step(hp, dt, w, Damping, AccelGain, DragGain, MaxOffset);
            // bas daha hafif ve hizli salinir (yele, favori)
            Vector3 mb = sb.Step(dp, dt, w * 1.25f, Damping, AccelGain * 1.2f, DragGain, MaxOffset);
            smr.GetPropertyBlock(mpb);
            mpb.SetVector(MotionAId, ma);
            mpb.SetVector(MotionBId, mb);
            mpb.SetVector(HipsId, hp);
            mpb.SetVector(HeadId, dp);
            smr.SetPropertyBlock(mpb);
        }

        /// <summary>Hayvan boyuna gore yay ayari (buyuk hayvan agir ve yavas sallanir).</summary>
        public void TuneForSize(float bodyLength)
        {
            Frequency = Mathf.Clamp(2.8f - bodyLength * 0.25f, 1.1f, 2.8f);
        }
    }
}
