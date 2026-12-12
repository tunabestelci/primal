using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Les yeme hareketi (carcass agent, round 13): kavra -> bas/boyun geri cekilir -> deri seridi gerilip kopar
    /// (kisa omurlu serit mesh: ust yuz post rengi, alt yuz kirmizi et) -> duraklama + cigneme.
    /// PrimalCreatureRig (sira 100) kemikleri her kare mutlak yazar; bu bilesen (sira 150) ustune ek donus uygular,
    /// rig dosyasina dokunmadan. PrimalDecay.OnBite tetikler (PrimalCarcass.Bite -> isiran).
    /// </summary>
    [DefaultExecutionOrder(150)]
    public class PrimalFeedAnim : MonoBehaviour
    {
        public const float Cycle = 1.15f;
        const float GripEnd = 0.18f, TearAt = 0.56f, PullEnd = 0.64f;

        Transform neck, head, jaw;
        float t0 = -10f, jawW;
        Transform carcassT; Vector3 biteLocal, axisR;
        Color hide;
        GameObject strip; Mesh mesh; Vector3[] vs; Color32[] cs; float[] edgeN;
        Vector3 tearPt; bool torn, edgeSet;
        const int Seg = 10;

        public static void Play(Component biter, PrimalCarcass c, Vector3 at, float jawWidth)
        {
            if (biter == null || c == null) return;
            var cam = Camera.main;
            if (!PrimalFx.IgnoreCamDistance && (cam == null || (cam.transform.position - at).sqrMagnitude > 60f * 60f)) return;
            var a = biter.GetComponent<PrimalFeedAnim>();
            if (a == null) a = biter.gameObject.AddComponent<PrimalFeedAnim>();
            if (Time.time - a.t0 < Cycle) return;
            a.Begin(c, at, jawWidth);
        }

        void Begin(PrimalCarcass c, Vector3 at, float jw)
        {
            if (head == null)
            {
                foreach (var t in GetComponentsInChildren<Transform>())
                {
                    if (t.name == "Neck1" && neck == null) neck = t;
                    else if (t.name == "Head") head = t;
                    else if (t.name == "Jaw") jaw = t;
                }
            }
            t0 = Time.time; jawW = Mathf.Max(0.06f, jw); torn = false; edgeSet = false;
            carcassT = c.transform; biteLocal = carcassT.InverseTransformPoint(at);
            float rot = c.Rot01;
            hide = Color.Lerp(new Color(0.46f, 0.33f, 0.22f), new Color(0.3f, 0.3f, 0.24f), rot);
            enabled = true;
        }

        void LateUpdate()
        {
            float t = Time.time - t0;
            if (t > Cycle) { if (strip != null) strip.SetActive(false); enabled = false; return; }
            axisR = transform.right;
            // ---- poz: kavra (bas hafif iner, cene acilip kapanir), cek (bas yukari-geri + sarsma), cigne
            float pitch, jawA, yaw = 0f;
            if (t < GripEnd) { float u = t / GripEnd; pitch = 9f * Mathf.Sin(u * Mathf.PI * 0.5f); jawA = 24f * Mathf.Sin(u * Mathf.PI); }
            else if (t < PullEnd)
            {
                float u = (t - GripEnd) / (PullEnd - GripEnd);
                pitch = Mathf.Lerp(9f, -17f, Mathf.SmoothStep(0f, 1f, u));
                yaw = Mathf.Sin(t * 32f) * 5f * (1f - u);
                jawA = 0f;
            }
            else
            {
                float u = (t - PullEnd) / (Cycle - PullEnd);
                pitch = Mathf.Lerp(-17f, 0f, Mathf.SmoothStep(0f, 1f, u));
                jawA = Mathf.Abs(Mathf.Sin(u * Mathf.PI * 3f)) * 14f * (1f - u * 0.4f);
            }
            Quaternion pq = Quaternion.AngleAxis(pitch, axisR), yq = Quaternion.AngleAxis(yaw, Vector3.up);
            if (neck != null) neck.rotation = yq * Quaternion.AngleAxis(pitch * 0.55f, axisR) * neck.rotation;
            if (head != null) head.rotation = Quaternion.AngleAxis(pitch * (neck != null ? 0.45f : 1f), axisR) * head.rotation;
            if (jaw != null) jaw.rotation = Quaternion.AngleAxis(jawA, axisR) * jaw.rotation;
            // ---- deri seridi
            if (carcassT == null || head == null) return;
            if (t < GripEnd * 0.8f) { if (strip != null) strip.SetActive(false); return; }
            Vector3 A = carcassT.TransformPoint(biteLocal);
            Vector3 B = Mouth();
            float stretch;
            if (t < TearAt) stretch = Mathf.InverseLerp(GripEnd, TearAt, t);
            else
            {
                if (!torn) { torn = true; tearPt = A; PrimalFx.Drip(A, 1.3f); PrimalFx.Drip(A + axisR * jawW * 0.2f, 1f); PrimalSfx.Play(PrimalSfx.Id.Flesh, A, 0.5f, Random.Range(0.85f, 1.05f)); }
                // koptu: kopan uc agza dogru geri sicrar, serit kisalir ve agizda kaybolur
                float u = Mathf.Clamp01((t - TearAt) / 0.34f);
                float ease = 1f - (1f - u) * (1f - u);
                A = Vector3.Lerp(tearPt, B, ease) + Vector3.up * Mathf.Sin(u * Mathf.PI) * jawW * 0.35f;
                stretch = 1f - u;
                if (u >= 1f) { if (strip != null) strip.SetActive(false); return; }
            }
            BuildStrip(A, B, stretch, t);
        }

        Vector3 Mouth()
        {
            Transform j = jaw != null ? jaw : head;
            return j.position + transform.forward * jawW * 0.55f - Vector3.up * jawW * 0.12f;
        }

        void BuildStrip(Vector3 A, Vector3 B, float stretch, float t)
        {
            if (strip == null)
            {
                strip = new GameObject("FeedStrip");
                mesh = new Mesh { name = "FeedStrip" }; mesh.MarkDynamic();
                strip.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = strip.AddComponent<MeshRenderer>();
                mr.sharedMaterial = PrimalFx.I.Material;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                int nv = (Seg + 1) * 4;
                vs = new Vector3[nv]; cs = new Color32[nv]; edgeN = new float[(Seg + 1) * 2];
                var tri = new int[Seg * 12];
                for (int i = 0; i < Seg; i++)
                {
                    int a = i * 4, b = (i + 1) * 4, k = i * 12;
                    // ust (post): 0,1   alt (et): 2,3
                    tri[k + 0] = a; tri[k + 1] = b; tri[k + 2] = a + 1; tri[k + 3] = a + 1; tri[k + 4] = b; tri[k + 5] = b + 1;
                    tri[k + 6] = a + 2; tri[k + 7] = a + 3; tri[k + 8] = b + 2; tri[k + 9] = a + 3; tri[k + 10] = b + 3; tri[k + 11] = b + 2;
                }
                mesh.vertices = vs; mesh.triangles = tri;
            }
            strip.SetActive(true);
            if (!edgeSet) { edgeSet = true; for (int i = 0; i < edgeN.Length; i++) edgeN[i] = Random.Range(0.7f, 1.15f); }
            Vector3 ab = B - A; float len = ab.magnitude;
            Vector3 fw = len > 1e-4f ? ab / len : transform.forward;
            Vector3 side = Vector3.Cross(fw, Vector3.up); if (side.sqrMagnitude < 1e-4f) side = axisR; side.Normalize();
            Vector3 nrm = Vector3.Cross(side, fw).normalized;
            float w0 = jawW * 0.42f;
            Color32 hc = new Color32((byte)(hide.r * 255f), (byte)(hide.g * 255f), (byte)(hide.b * 255f), 0);
            Color32 hd = new Color32((byte)(hide.r * 200f), (byte)(hide.g * 200f), (byte)(hide.b * 200f), 0);
            for (int i = 0; i <= Seg; i++)
            {
                float u = i / (float)Seg;
                float bell = Mathf.Sin(u * Mathf.PI);
                Vector3 c = A + ab * u - Vector3.up * bell * len * 0.12f * (1f - stretch * 0.6f) + side * Mathf.Sin(u * 7f + t * 9f) * jawW * 0.04f;
                float w = w0 * (1f - 0.55f * bell * stretch) * (0.75f + 0.25f * (1f - u));     // gerildikce ortadan incelir
                Vector3 l = side * w * edgeN[i * 2] * 0.5f, r = -side * w * edgeN[i * 2 + 1] * 0.5f;
                float th = jawW * 0.025f;
                int k = i * 4;
                vs[k] = c + l + nrm * th; vs[k + 1] = c + r + nrm * th;
                vs[k + 2] = c + l - nrm * th; vs[k + 3] = c + r - nrm * th;
                cs[k] = (i & 1) == 0 ? hc : hd; cs[k + 1] = hc;
                byte g = (byte)(18 + 30 * bell);
                cs[k + 2] = new Color32(150, g, 16, 0); cs[k + 3] = i % 3 == 0 ? new Color32(220, 190, 140, 0) : new Color32(130, 14, 12, 0);   // et + yag damari
            }
            mesh.vertices = vs; mesh.colors32 = cs;
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
        }

        void OnDisable() { if (strip != null) strip.SetActive(false); }
        void OnDestroy() { if (strip != null) Destroy(strip); if (mesh != null) Destroy(mesh); }

        /// <summary>Test: zamanda t anina sar (render icin).</summary>
        public void DebugAt(float t) { t0 = Time.time - t; enabled = true; LateUpdate(); }
    }
}
