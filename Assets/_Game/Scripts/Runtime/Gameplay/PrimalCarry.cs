using UnityEngine;
using UnityEngine.InputSystem;

namespace Primal.Gameplay
{
    /// <summary>
    /// Les tutma / tasima. [E] ile bakilan lesi tutar ya da birakir.
    /// Kasaplik yalniz bicakla: [F] bicagi ceker (PrimalSpearThrower), sonra [Sol tik basili] bakilan bolgeyi keser.
    /// Mizrakla kesmeye calisinca ipucu: "Kesmek için bıçağı çek (F)".
    /// Bir Neandertal 500 kg ceker; ayni lesi tutan oyuncularin gucleri toplanir (2 kisi 1000 kg, 3 kisi 1500 kg...).
    /// Guc yetmiyorsa les yerinden oynamaz ve oyuncu ipi gerince ilerleyemez.
    /// </summary>
    [RequireComponent(typeof(PrimalPlayer))]
    public class PrimalCarry : MonoBehaviour
    {
        [Tooltip("Bu Neandertalin cekebildigi agirlik (kg)")]
        public float Strength = 500f;
        public float Reach = 3.2f;
        [Tooltip("Govdeden bir seferde kesilen dilimin en buyuk agirligi (kg); bir Neandertal 500 cekebilir")]
        public float ChunkKg = 400f;
        [Tooltip("Et paketi modeli (bos ise ilkel)")]
        public GameObject BundleModel;

        public bool IsCarrying { get { return carcass != null; } }
        public PrimalCarcass Carcass { get { return carcass; } }
        public Rigidbody GrabBody { get; private set; }
        public Vector3 GrabLocal { get; private set; }
        public Vector3 HoldTarget { get; private set; }
        public Vector3 PlayerVelocity { get { return player.Velocity; } }
        /// <summary>Kesilebilir bir les bolgesine bakiliyor (sol tik burada kesme / ipucu; yakin dovus yok).</summary>
        public bool LooksAtCut { get; private set; }
        /// <summary>Test kancasi (editor testleri): sol tik basili / basildi gibi davran.</summary>
        [System.NonSerialized] public bool DebugLmbHeld, DebugLmbPress;

        PrimalSpearThrower thrower;
        float hintAt = -10f;

        PrimalPlayer player;
        PrimalCarcass carcass;
        float holdDist;
        float grabbedAt;
        PrimalButcher lastBu;
        const float StrokeLen = 0.66f;   // c15b: sakin, ASMR gibi testere (eskiden bas 2.6 sn'de kopuyordu)
        /// <summary>Kesme sahnesi (bicak, sol el, yarik, parcayi disari alma); PrimalSpearThrower elleri buradan okur.</summary>
        public readonly PrimalCutAnim CutAnim = new PrimalCutAnim();

        void ResetCut() { CutAnim.Pause(); }

        /// <summary>Kesim surerken her kare: ilerlet, bitince asil kesimi yap. true: bu kare kesimindir (nisan kilitli).</summary>
        bool UpdateCut(Camera cam, bool held, PrimalHud hud)
        {
            var head = player.Head != null ? player.Head : cam.transform;
            if (CutAnim.State == PrimalCutAnim.Phase.Cut && (!held || !CutAnim.Aimed(head, transform.position, Reach))) CutAnim.Pause();
            CutAnim.Tick(head, cam.transform, Time.deltaTime);
            if (CutAnim.Busy) player.CarryMultiplier = 0.3f;
            if (CutAnim.State == PrimalCutAnim.Phase.Pull) { LooksAtCut = true; hud.PromptText = null; return true; }
            if (CutAnim.State != PrimalCutAnim.Phase.Cut) return false;
            LooksAtCut = true;
            if (CutAnim.Done)
            {
                // parca yerinden asilip cikarilir (PrimalMeatPiece.PullOut); etiket + vurgu yere oturunca
                var bu = CutAnim.Target; var reg = CutAnim.Region; Vector3 hp = CutAnim.HitWorld;
                PrimalButcher.CutterPosition = transform.position;
                CutAnim.Prepare(transform.position);
                var made = bu.Cut(reg, hp);
                PrimalButcher.CutterPosition = null;
                CutAnim.Released(made.Count > 0 ? made[0] : null);
                PrimalFeel.Shake(0.16f);
                hud.PromptText = null;
                return true;
            }
            int bars = Mathf.Clamp(Mathf.RoundToInt(CutAnim.Progress * 10f), 0, 10);
            hud.PromptText = (CutAnim.Region.Kind == PrimalButcher.Kind.Torso ? "Parça kesiliyor  " : "Kesiliyor  ") + new string('■', bars) + new string('□', 10 - bars);
            return true;
        }

        void Awake() { player = GetComponent<PrimalPlayer>(); thrower = GetComponent<PrimalSpearThrower>(); }

        void OnDisable() { Release(false); CutAnim.Clear(); }

        void Update()
        {
            var hud = PrimalHud.I;
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            LooksAtCut = false;
            bool ePressed = player.InputActive && kb != null && kb.eKey.wasPressedThisFrame;
            var cam = player.Cam;
            if (cam == null) return;

            if (carcass == null)
            {
                player.CarryMultiplier = 1f;
                hud.CarryLabel = null;
                hud.PromptText = null;
                bool knife = thrower == null || thrower.KnifeOut;
                bool lmb = DebugLmbHeld || (player.InputActive && mouse != null && mouse.leftButton.isPressed);
                bool lmbPress = DebugLmbPress || (player.InputActive && mouse != null && mouse.leftButton.wasPressedThisFrame);
                DebugLmbPress = false;
                if (UpdateCut(cam, knife && lmb && !player.IsDown, hud)) return;
                if (player.IsDown) return;
                var target = LookAtCarcass(cam, out RaycastHit hit);
                if (target != null)
                {
                    int others = target.Holders.Count;
                    float capAll = Strength + others * Strength;
                    string need = target.WeightKg > capAll
                        ? "   <color=#FF9A7A>(" + Mathf.CeilToInt(target.WeightKg / Strength) + " Neandertal gerekli)</color>"
                        : "";
                    string prompt = "[E] Tut  —  " + target.DisplayName + "  ·  " + Mathf.RoundToInt(target.WeightKg) + " kg  ·  " + target.SaleValue + " Kabuk" + need;

                    // kasaplik: bicak elde + [Sol tik basili] -> nisangahin baktigi bolgeyi kes (bacak / bas / kuyruk / govdeden dilim)
                    bool f = knife && lmb;
                    var bu = PrimalButcher.Get(target);
                    if (lastBu != null && lastBu != bu) lastBu.ClearAim();
                    lastBu = bu;
                    PrimalButcher.Region reg = bu != null ? bu.Aim(hit.point) : null;
                    // yarim kalan kesimin uzerinde nisan vurgusu (sari) cizilmez: taze kesigin dokusuna karisiyordu
                    if (reg != null && CutAnim.CanResume(bu, reg)) bu.ClearAim();
                    if (reg != null && bu.CanCutNow(reg))
                    {
                        float kg = Mathf.Round(bu.AimMass / 5f) * 5f;
                        int strokes = Mathf.Clamp(Mathf.RoundToInt(4f + bu.AimMass / 70f), 5, 10);
                        string verb = PrimalButcher.CutVerb(reg) + "  (≈" + kg + " kg)";
                        LooksAtCut = true;
                        if (!knife && lmbPress && Time.time - hintAt > 1.2f)
                        {
                            hintAt = Time.time;
                            PrimalHud.Toast("Kesmek için bıçağı çek (F)", new Color(1f, 0.85f, 0.55f));
                        }
                        if (f && !CutAnim.Busy)
                        {
                            CutAnim.Begin(bu, reg, hit, strokes, StrokeLen, cam);
                            hud.PromptText = null;
                            return;
                        }
                        bool resume = CutAnim.CanResume(bu, reg);
                        prompt += knife ? "\n[Sol tık basılı] " + (resume ? "Kesmeye devam et  (%" + Mathf.RoundToInt(CutAnim.Progress * 100f) + ")" : verb) : "\n[F] Bıçağı çek  —  " + verb;
                    }
                    else { ResetCut(); if (bu != null) bu.ClearAim(); }
                    hud.PromptText = prompt;
                    if (ePressed) Grab(target, hit);
                }
                else { ResetCut(); if (lastBu != null) { lastBu.ClearAim(); lastBu = null; } }
                return;
            }

            UpdateCut(cam, false, hud);
            if (carcass.Sold || carcass == null) { Release(false); return; }
            hud.PromptText = null;

            // tutma noktasi: kameranin onunde, zemine yakin (agir les yerde surunur, hafif les havada)
            float w = carcass.WeightKg;
            float cap = Mathf.Max(1f, carcass.Capacity);
            float lightK = Mathf.Clamp01(Mathf.InverseLerp(0.6f, 0.2f, w / cap));
            Vector3 fwd = cam.transform.forward; fwd.y = 0; fwd.Normalize();
            Vector3 p = transform.position + fwd * holdDist;
            float gh; Vector3 gn;
            float ground = PrimalWorld.GroundHeight(p, out gh, out gn) ? gh : transform.position.y;
            p.y = ground + Mathf.Lerp(0.55f, 1.15f, lightK) + Mathf.Clamp(cam.transform.forward.y, -0.4f, 0.4f) * 0.5f * lightK;
            HoldTarget = p;

            float ratio = carcass.Ratio;
            bool canMove = ratio >= 1f;
            Vector3 grabW = GrabBody != null ? GrabBody.transform.TransformPoint(GrabLocal) : carcass.Center;
            Vector3 toGrab = grabW - transform.position; toGrab.y = 0;
            float dist = toGrab.magnitude;

            if (canMove)
            {
                // agirlik oraniyla yavaslama: tam guc sinirinda yarim hiz
                player.CarryMultiplier = Mathf.Lerp(0.95f, 0.5f, Mathf.Clamp01(w / cap));
                if (dist > holdDist + 3.5f) { Release(false); PrimalHud.Toast("Elinden kaydı!", new Color(1f, 0.7f, 0.5f)); return; }
            }
            else
            {
                // ip gerildi: lesten uzaklasamaz
                Vector3 v = player.Velocity; v.y = 0;
                bool away = dist > holdDist + 0.6f && Vector3.Dot(v, -toGrab) > 0f;
                player.CarryMultiplier = away ? 0.05f : 0.6f;
                if (dist > holdDist + 2.5f) Release(false);
            }

            int n = carcass.Holders.Count;
            string who = n == 1 ? "1 Neandertal" : n + " Neandertal";
            string status = canMove ? "" : "   —   ÇOK AĞIR! " + Mathf.CeilToInt(w / Strength) + " Neandertal gerekli";
            hud.CarryLabel = carcass.DisplayName + "  " + Mathf.RoundToInt(w) + " kg   |   Güç " + Mathf.RoundToInt(cap) + " kg (" + who + ")" + status;
            hud.CarryRatio = ratio;

            if (ePressed && Time.time - grabbedAt > 0.2f) Release(true);
        }

        PrimalCarcass LookAtCarcass(Camera cam, out RaycastHit hit)
        {
            var ray = new Ray(cam.transform.position, cam.transform.forward);
            if (Physics.SphereCast(ray, 0.2f, out hit, Reach + 1.2f, PrimalLayers.PreyMask, QueryTriggerInteraction.Ignore))
            {
                if ((hit.point - transform.position).magnitude > Reach + 0.9f) return null;
                var c = hit.collider.GetComponentInParent<PrimalCarcass>();
                if (c != null && !c.Sold) return c;
            }
            return null;
        }

        void Grab(PrimalCarcass c, RaycastHit hit)
        {
            carcass = c;
            if (lastBu != null) { lastBu.ClearAim(); lastBu = null; }
            ResetCut();
            var fz = c.GetComponent<PrimalButcher>(); if (fz != null) fz.Unfreeze();
            GrabBody = hit.rigidbody != null ? hit.rigidbody : hit.collider.attachedRigidbody;
            if (GrabBody == null) { carcass = null; return; }
            GrabLocal = GrabBody.transform.InverseTransformPoint(hit.point);
            holdDist = Mathf.Clamp(1.4f + Mathf.Sqrt(c.WeightKg) * 0.035f, 1.4f, 4.5f);
            grabbedAt = Time.time;
            c.AddHolder(this);
            PrimalSfx.Play(PrimalSfx.Id.Flesh, hit.point, 0.4f, 0.7f);
        }

        public void Release(bool sound)
        {
            if (carcass != null)
            {
                carcass.RemoveHolder(this);
                if (sound) PrimalSfx.Play(PrimalSfx.Id.Thud, carcass.Center, 0.4f, 1.2f);
            }
            carcass = null;
            GrabBody = null;
            if (player != null) player.CarryMultiplier = 1f;
            var hud = PrimalHud.Current;
            if (hud != null) hud.CarryLabel = null;
        }
    }
}
