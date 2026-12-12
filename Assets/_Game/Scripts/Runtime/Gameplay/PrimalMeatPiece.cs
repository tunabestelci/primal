using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Kesilen parcanin "sahnesi": lesten kisa bir yayla kesenin onune firlar (kan fiskirir), yere dusunce ezilip toparlanir,
    /// toz kalkar, kisa bir parlama ile vurgulanir ve "Ön bacak · 820 kg" etiketi cikar. Tasima/satma PrimalCarcass'ta.
    /// </summary>
    public class PrimalMeatPiece : MonoBehaviour
    {
        public string Label;
        public PrimalButcher.Kind Kind;
        public bool Landed { get; private set; }

        public delegate void PoseFn(ref Vector3 pos, ref Quaternion rot);
        /// <summary>Elle cikarma: parca onizlemenin son pozundan baslar, asilip kopar, disari alinip kesenin onune konur
        /// (agir parca kaldirilmaz, yerde suruklenir). PrimalCutAnim, Cut'tan hemen once Next'e yazar.</summary>
        public class PullOut { public float Kg, Radius; public Transform Body; public Vector3 Cutter, Normal, Center; public PoseFn Pose; }
        public static PullOut Next;
        public bool Pulling { get { return pull != null; } }
        /// <summary>0..1 disari alma ilerlemesi, anlik asilma siddeti.</summary>
        public float PullK { get; private set; }
        public float Jerk { get; private set; }
        bool handPulled;
        PullOut pull; float pullT, pullDur, heavy, baseY; Vector3 pA, pB, pC, lastPos; Quaternion rA, rC; bool hadCol; RigidbodyInterpolation oldInterp;
        const float TugTime = 0.3f;

        Rigidbody rb;
        Collider col;
        readonly List<Collider> ignored = new List<Collider>();
        float born, landT = -1f, ext;
        int bodySub;
        Mesh mesh;
        MaterialPropertyBlock mpb;
        Vector3 baseScale = Vector3.one;
        float squash;
        static readonly int AlphaId = Shader.PropertyToID("_Alpha");
        static readonly List<Vector4> recent = new List<Vector4>();
        static readonly Color LabelColor = new Color(1f, 0.86f, 0.5f);

        public void Launch(string label, PrimalButcher.Kind kind, float extent, Vector3 carcassCenter, Vector3? cutter, Vector3 vel,
            List<Collider> ignore, int sub, Vector3 capN)
        {
            Label = label; Kind = kind; ext = Mathf.Max(0.1f, extent); bodySub = sub;
            rb = GetComponent<Rigidbody>();
            col = GetComponent<Collider>();
            var mf = GetComponent<MeshFilter>();
            mesh = mf != null ? mf.sharedMesh : null;
            born = Time.time;
            baseScale = transform.localScale;
            if (col != null && ignore != null && col.gameObject.scene.IsValid())
                foreach (var c in ignore) if (c != null && c != col && c.gameObject.scene.IsValid()) { Physics.IgnoreCollision(col, c, true); ignored.Add(c); }

            var mine = Next; Next = null;
            if (mine != null && mine.Pose != null)
            {
                Vector3 pp = transform.position; Quaternion pr = transform.rotation;
                mine.Pose(ref pp, ref pr);
                transform.SetPositionAndRotation(pp, pr);
                if (rb != null) { rb.position = pp; rb.rotation = pr; }
            }
            Vector3 start = transform.position;
            Vector3 landAt = start;
            if (rb != null)
            {
                if (cutter.HasValue)
                {
                    Vector3 cp = cutter.Value;
                    Vector3 dir = start - cp; dir.y = 0f;
                    if (dir.sqrMagnitude < 0.01f) { dir = start - carcassCenter; dir.y = 0f; }
                    float dist = dir.magnitude;
                    dir = dir.sqrMagnitude > 1e-6f ? dir / Mathf.Max(1e-3f, dist) : Vector3.forward;
                    // kesenin 1-2.5 m onu (parcanin boyuna gore), ama parcanin bulundugu yerden daha uzaga degil
                    float land = Mathf.Clamp(1.1f + ext * 0.75f, 0.9f, Mathf.Max(0.9f, dist - 0.25f));
                    Vector3 target = cp + dir * land;
                    // ayni anda kesilen parcalar ust uste yigilmasin: yakin zamanda secilmis inis noktalarindan yana kay
                    Vector3 side = Vector3.Cross(Vector3.up, dir);
                    recent.RemoveAll(x => Time.time - x.w > 6f);
                    for (int tr = 0; tr < 7; tr++)
                    {
                        float o = ((tr + 1) / 2) * ((tr & 1) == 1 ? 1f : -1f) * (ext + 0.5f);
                        Vector3 cand = target + side * o;
                        bool free = true;
                        foreach (var x in recent)
                        {
                            Vector3 q = cand - new Vector3(x.x, cand.y, x.z);
                            if (q.magnitude < ext + 0.6f) { free = false; break; }
                        }
                        if (free) { target = cand; break; }
                    }
                    recent.Add(new Vector4(target.x, target.y, target.z, Time.time));
                    target.y = start.y - ext * 0.3f;
                    RaycastHit hit;
                    int mask = ~((1 << PrimalLayers.Prey) | (1 << PrimalLayers.Player) | (1 << 2));
                    if (Physics.Raycast(target + Vector3.up * 4f, Vector3.down, out hit, 30f, mask, QueryTriggerInteraction.Ignore))
                        target.y = hit.point.y + ext * 0.35f;
                    landAt = target; landAt.y = hit.collider != null ? hit.point.y : target.y - ext * 0.35f;
                    Vector3 flat = target - start; flat.y = 0f;
                    float T = Mathf.Clamp(0.5f + 0.1f * flat.magnitude, 0.5f, 0.85f);
                    Vector3 v = (target - start) / T - 0.5f * Physics.gravity * T;
                    v.y = Mathf.Clamp(v.y, 1.5f, 7f);
                    rb.linearVelocity = v;
                    rb.angularVelocity = Vector3.Cross(Vector3.up, dir) * Random.Range(1.2f, 2.2f) + Random.insideUnitSphere * 0.4f;
                }
                else
                {
                    Vector3 away = start - carcassCenter; away.y = 0f;
                    rb.linearVelocity = vel * 0.5f + away.normalized * 1.6f + Vector3.up * 2.6f;
                    rb.angularVelocity = Random.insideUnitSphere * 1.2f;
                }
            }
            if (mine != null && rb != null && cutter.HasValue) { BeginPull(mine, start, landAt); return; }
            // kopma: kesitten kan fiskirir, parca hafifce gerilip toparlanir
            Color blood = new Color(0.5f, 0.035f, 0.04f);
            PrimalFx.Chunks(start, Vector3.Lerp(capN, Vector3.up, 0.4f).normalized, blood, 16, 0.06f, 3.4f, 0.45f, 1.0f);
            PrimalFx.Burst(start, capN, blood, 8, 0.1f, 2.2f, 0.5f, 0.5f);
            squash = -0.12f;
        }

        void BeginPull(PullOut p, Vector3 start, Vector3 land)
        {
            pull = p; pullT = 0f; PullK = 0f; handPulled = true;
            heavy = Mathf.Clamp01((p.Kg - 120f) / 260f);
            pullDur = Mathf.Lerp(0.85f, 1.5f, heavy);
            oldInterp = rb.interpolation; rb.interpolation = RigidbodyInterpolation.None;
            rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; rb.isKinematic = true;
            var b = col != null ? col.bounds : new Bounds(start, Vector3.one * ext);
            baseY = Mathf.Max(0.02f, start.y - b.min.y);
            if (col != null) { hadCol = col.enabled; col.enabled = false; }
            pA = start; rA = transform.rotation;
            // once kesitten disari (N) + kesene + yukari kisa asilma
            Vector3 toMe = p.Cutter - start; toMe.y = 0f; toMe = toMe.sqrMagnitude > 1e-4f ? toMe.normalized : Vector3.forward;
            pB = start + (p.Normal * 0.75f + toMe * 0.35f + Vector3.up * Mathf.Lerp(0.55f, 0.12f, heavy)).normalized * Mathf.Lerp(0.16f, 0.2f, heavy);
            pC = land + Vector3.up * (baseY + Mathf.Lerp(0.07f, 0.02f, heavy));
            float turn = Vector3.SignedAngle(Vector3.ProjectOnPlane(p.Normal, Vector3.up), Vector3.Cross(Vector3.up, toMe), Vector3.up);
            rC = Quaternion.AngleAxis(Mathf.Clamp(turn, -25f, 25f), Vector3.up) * rA;
            lastPos = start;
            PrimalFx.CutRelease(p.Center, p.Normal, p.Radius, transform, p.Body);
            PrimalSfx.Play(PrimalSfx.Id.Flesh, p.Center, 0.8f, Mathf.Lerp(0.85f, 0.6f, heavy));
        }

        static float Sm(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

        void TickPull()
        {
            float dt = Time.deltaTime; if (dt <= 0f) return;
            pullT += dt;
            Vector3 p; Quaternion r;
            if (pullT < TugTime)
            {
                // direnir, sonra birden gelir
                float k = pullT / TugTime;
                float e = k < 0.45f ? 0.16f * Mathf.Sin(k / 0.45f * Mathf.PI) : Sm((k - 0.45f) / 0.55f);
                p = Vector3.LerpUnclamped(pA, pB, e); r = rA;
                Jerk = k < 0.45f ? k / 0.45f : 1f - Sm((k - 0.45f) / 0.55f) * 0.7f;
                PullK = 0f;
            }
            else
            {
                float k = Mathf.Clamp01((pullT - TugTime) / pullDur);
                // agir: uc asilmada suruklenir (her biri yavaslayip tekrar baslar), hafif: tek akici kaldirma
                float puls = k - Mathf.Sin(k * 3f * 2f * Mathf.PI) / (3f * 2f * Mathf.PI) * 0.8f;
                float e = Mathf.Lerp(Sm(k), Mathf.Lerp(puls, Sm(k), 0.35f), heavy);
                Jerk = Mathf.Lerp(0.3f * (1f - k), (0.5f - 0.5f * Mathf.Cos(k * 6f * Mathf.PI)) * (1f - k * 0.5f), heavy);
                PullK = k;
                p = Vector3.Lerp(pB, pC, e);
                float arc = 4f * e * (1f - e) * Mathf.Lerp(0.22f + 0.12f * ext, 0f, heavy);
                // agir parca once govdeden iner, sonra zemini izler
                float y = Mathf.Lerp(pB.y, pC.y, Mathf.Lerp(e, Sm(e * 2.2f), heavy)) + arc;
                float gh; Vector3 gn;
                if (PrimalWorld.GroundHeight(p, out gh, out gn)) y = Mathf.Max(y, gh + baseY * Mathf.Lerp(0.6f, 1f, e));
                p.y = y;
                r = Quaternion.Slerp(rA, rC, Sm(k)) * Quaternion.identity;
            }
            lastPos = transform.position;
            transform.SetPositionAndRotation(p, r);
            rb.position = p; rb.rotation = r;
            if (pullT >= TugTime + pullDur) EndPull((p - lastPos) / dt);
        }

        void EndPull(Vector3 v)
        {
            pull = null; PullK = 1f; Jerk = 0f;
            if (col != null) col.enabled = hadCol;
            rb.isKinematic = false; rb.interpolation = oldInterp;
            rb.linearVelocity = Vector3.ClampMagnitude(v, 0.6f) + Vector3.down * 0.4f; rb.angularVelocity = Vector3.zero;
            born = Time.time;
        }

        void Update()
        {
            if (pull != null) { TickPull(); return; }
            float now = Time.time;
            if (ignored.Count > 0 && now - born > 0.45f)
            {
                foreach (var c in ignored) if (c != null && col != null) Physics.IgnoreCollision(col, c, false);
                ignored.Clear();
            }
            if (!Landed && now - born > 1.6f) OnLand(transform.position);

            // ezilme/toparlanma (sonumlu yay)
            if (Mathf.Abs(squash) > 0.002f)
            {
                float t = now - (Landed ? landT : born);
                float a = squash * Mathf.Exp(-t * 7f) * Mathf.Cos(t * 22f);
                if (t > 0.6f) { a = 0f; squash = 0f; }
                transform.localScale = new Vector3(baseScale.x * (1f + a * 0.6f), baseScale.y * (1f - a), baseScale.z * (1f + a * 0.6f));
            }

            // kisa vurgu: inis sonrasi ~2 sn nabiz, sonra soner
            var hl = PrimalButcher.HighlightMat;
            if (hl != null && mesh != null && bodySub < mesh.subMeshCount)
            {
                float t = Landed ? now - landT : 0f;
                // elle cikarilan parca vurgulanmaz (oyuncu onu zaten tutuyordu; sari parlama taze kesigin uzerinden geciyordu)
                float k = Landed && !handPulled ? Mathf.Clamp01(1f - (t - 1.4f) / 0.8f) : 0f;
                if (k > 0f)
                {
                    if (mpb == null) mpb = new MaterialPropertyBlock();
                    mpb.SetFloat(AlphaId, 0.32f * k * (0.75f + 0.25f * Mathf.Sin(now * 9f)));
                    var rp = new RenderParams(hl) { matProps = mpb, layer = gameObject.layer, shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off, receiveShadows = false };
                    Graphics.RenderMesh(rp, mesh, bodySub, transform.localToWorldMatrix);
                }
            }
        }

        void OnCollisionEnter(Collision c)
        {
            if (Landed || Time.time - born < 0.12f) return;
            Vector3 p = c.contactCount > 0 ? c.GetContact(0).point : transform.position;
            OnLand(p);
        }

        void OnLand(Vector3 p)
        {
            Landed = true; landT = Time.time;
            float k = Mathf.Clamp01(ext / 1.5f);
            squash = 0.1f + 0.08f * k;
            PrimalFx.Burst(p, Vector3.up, PrimalFx.Dust, 8 + (int)(10 * k), 0.12f + 0.1f * k, 1.4f + k, 0.9f, 0.7f);
            PrimalSfx.Play(PrimalSfx.Id.Thud, p, 0.6f + 0.4f * k, Random.Range(0.75f, 0.95f));
            PrimalFeel.ShakeAt(p, 0.05f + 0.1f * k, 8f);
            if (!string.IsNullOrEmpty(Label)) PrimalHud.Label(transform.position + Vector3.up * (ext * 0.6f + 0.45f), Label, LabelColor, 1.3f);
        }

        void OnDisable()
        {
            if (pull != null && rb != null) EndPull(Vector3.zero);
            foreach (var c in ignored) if (c != null && col != null) Physics.IgnoreCollision(col, c, false);
            ignored.Clear();
        }
    }
}
