using UnityEngine;
using UnityEngine.InputSystem;

namespace Primal.Gameplay
{
    /// <summary>
    /// Mizrak atma. Birinci sahis iki el (Resources/PrimalHandsKit: iskeletli Neandertal elleri).
    ///  * Bekleme: iki el sapin alt kisminda, yumruklar ust uste (HoldSlide, LeftAhead); sap ileri, tas uc
    ///    gorus ortasina yakin. Nisan baslarken sol el birakir, yeni mizrak gelince sapa doner (leftHold).
    ///  * Sag tik basili = nisan: el mizragi hafifce havaya atar, mizrak donerken el altina doner ve
    ///    omuz ustunde cirit tutusuyla (alttan, uc serce parmak tarafinda) yakalar ("fup fup"),
    ///    yakalayinca kisa cokme + sikma. Sonra basili tuttukca geriye cekilir (guc dolar, tam gerilmede
    ///    titreme). Birak = firlat (atis, takip, el acilir), sonra el asagidan yeni mizrakla tasima tutusuna doner.
    ///  * Sol tik (nisan sirasinda) = vazgec: mizrak ayni hareketle tasima tutusuna geri atilir. F de vazgecer (bicaga gecer).
    ///  * Sol tik (nisan yokken) = yakin dovus: kisa geri cekme, kol+mizrak one saplar, toparlanma (2.2 m, PrimalSpearThrower.Melee.cs).
    ///  * F = bicak (kemerden cekilir / geri konur; PrimalSpearThrower.Knife.cs). Kasaplik yalniz bicakla.
    ///  * PlayCut(): kasaplik icin kisa tutup asagi saplama (mizrak ucuna dogru kavranir), sol el destekler.
    ///  * Les tasirken iki el yumruk olup lese uzanir, agirlik oraninda zorlanma titremesi.
    ///  * Yurume/kosma salinimi, nefes, bakis gecikmesi, inis cokmesi.
    /// El seti yoksa eski tek parca kol modeline (ArmModel) duser.
    /// </summary>
    public partial class PrimalSpearThrower : MonoBehaviour
    {
        /// <summary>Sahnede calisan (oyuncu) atici; PrimalHandRig.PlayCut() buraya iletir.</summary>
        public static PrimalSpearThrower Active { get; private set; }

        [Header("Modeller")]
        public GameObject SpearModel;     // Actors/Spear.fbx
        public GameObject ArmModel;       // Actors/ArmR.fbx (yedek: el seti yoksa)
        public Material LineMaterial;     // Primal/FX
        [Tooltip("Bos ise Resources/PrimalHandsKit yuklenir")]
        public PrimalHandsKit Hands;

        [Header("Atis")]
        public float ChargeTime = 0.8f;
        public float MinSpeed = 15f;
        public float MaxSpeed = 46f;
        public float Cooldown = 0.45f;
        [Tooltip("Atistan yeni mizragin ele oturmasina kadar (sn). Cooldown'dan kisa olamaz.")]
        public float ReloadTime = 0.62f;
        public bool ShowArc = true;

        /// <summary>Sag el anahtar pozu (kamera uzayi). Pos: sapin avuctaki merkezi, Aim: mizrak ucunun yonu,
        /// Palm: avucun baktigi yon, Elbow: bilekten dirsege yon, Thumb: 1 = uc basparmak tarafinda
        /// (ustten tasima tutusu), 0 = uc serce parmak tarafinda (alttan cirit tutusu).</summary>
        [System.Serializable]
        public struct HandKey
        {
            public Vector3 Pos, Aim, Palm, Elbow;
            [Range(0f, 1f)] public float Thumb;
            [Tooltip("Bu pozda bilegin en fazla bukulmesi (derece); 0 = genel MaxWristBend")]
            public float Bend;

            public static HandKey L(HandKey a, HandKey b, float t)
            {
                float u = Mathf.Clamp01(t);
                return new HandKey
                {
                    Pos = Vector3.LerpUnclamped(a.Pos, b.Pos, t),
                    Aim = Vector3.Slerp(a.Aim.normalized, b.Aim.normalized, u),
                    Palm = Vector3.Slerp(a.Palm.normalized, b.Palm.normalized, u),
                    Elbow = Vector3.Slerp(a.Elbow.normalized, b.Elbow.normalized, u),
                    Thumb = Mathf.Lerp(a.Thumb, b.Thumb, u),
                    Bend = Mathf.Lerp(a.Bend, b.Bend, u)
                };
            }

            public HandKey Moved(Vector3 dp, Vector3 dAim)
            {
                var k = this;
                k.Pos += dp;
                k.Aim = Aim.normalized + dAim;
                return k;
            }
        }

        static HandKey K(Vector3 p, Vector3 a, Vector3 n, Vector3 e, float thumb, float bend = 42f)
        {
            return new HandKey { Pos = p, Aim = a, Palm = n, Elbow = e, Thumb = thumb, Bend = bend };
        }

        // Bekleme (round 15, ref_spear.png): sag el sap dibine yakin, sag omzun onunde alttan (avuc yukari) tutar, goruntu disinda;
        // sol el sapta onde, yumruk alt kenardan (ortanin biraz sagi) cikar; sap bakis yonune neredeyse paralel uzanir,
        // tas uc goruntu ortasinin biraz solu / altinda (guclu perspektif kisalmasi). Asagi bakinca sag el gorunur.
        static readonly HandKey DefCarryGrip = K(new Vector3(0.16f, -0.297f, 0.142f), new Vector3(-0.011f, 0.104f, 0.995f), new Vector3(-0.3f, 1f, 0f), new Vector3(0.35f, -0.85f, -0.4f), 1f, 45f);
        static readonly HandKey DefRaisedGrip = K(new Vector3(0.23f, -0.09f, 0.37f), new Vector3(-0.1f, 0.03f, 1f), new Vector3(-0.8f, -0.5f, 0.3f), new Vector3(0.45f, -0.85f, -0.2f), 0f, 65f);   // round 15c: avuc asagi-ice (kameraya acilmaz), biraz daha uzak
        static readonly HandKey DefDrawnGrip = K(new Vector3(0.36f, -0.065f, -0.3f), new Vector3(-0.24f, 0.05f, 1f), new Vector3(-0.85f, 0.35f, 0.2f), new Vector3(0.3f, -0.62f, -0.72f), 0f);
        static readonly HandKey DefThrowGrip = K(new Vector3(0.1f, -0.12f, 0.62f), new Vector3(-0.12f, -0.22f, 1f), new Vector3(-0.75f, -0.4f, 0.3f), new Vector3(0.3f, -0.4f, -0.85f), 0f);
        static readonly HandKey DefFollowGrip = K(new Vector3(-0.02f, -0.46f, 0.42f), new Vector3(-0.5f, -0.6f, 1f), new Vector3(-0.5f, -0.75f, 0.3f), new Vector3(0.4f, -0.5f, -0.7f), 0f);
        static readonly HandKey DefCutGrip = K(new Vector3(0.23f, -0.27f, 0.5f), new Vector3(-0.14f, -0.5f, 1f), new Vector3(-0.85f, 0.5f, 0f), new Vector3(0.55f, 0.35f, -0.75f), 1f, 60f);

        /// <summary>Poz surumu: kod varsayilanlari degisince sahnedeki eski kayitli pozlar bir kez sifirlanir.</summary>
        const int PoseVersion = 10;
        [SerializeField, HideInInspector] int poseVersion;

        void UpgradePoses()
        {
            if (poseVersion >= PoseVersion) return;
            CarryGrip = DefCarryGrip; RaisedGrip = DefRaisedGrip; DrawnGrip = DefDrawnGrip;
            if (poseVersion < 6) { FlipTime = 0.36f; TossRelease = 0.34f; }
            ThrowGrip = DefThrowGrip; FollowGrip = DefFollowGrip; CutGrip = DefCutGrip;
            poseVersion = PoseVersion;
        }

        void OnValidate() { UpgradePoses(); }

        [Header("Sag el anahtar pozlari (kamera uzayi)")]
        [Tooltip("Tasima: dik gevsek tutus, uc ileri-yukari, bilek duz")]
        public HandKey CarryGrip = DefCarryGrip;
        [Tooltip("Yakalama sonrasi: omuz ustunde alttan cirit tutusu")]
        public HandKey RaisedGrip = DefRaisedGrip;
        [Tooltip("Tam gerilme: geriye cekilmis")]
        public HandKey DrawnGrip = DefDrawnGrip;
        [Tooltip("Birakis ani (one savrulmus)")]
        public HandKey ThrowGrip = DefThrowGrip;
        [Tooltip("Takip: kol capraz asagi")]
        public HandKey FollowGrip = DefFollowGrip;
        [Tooltip("Kasaplik: kisa tutup asagi saplama")]
        public HandKey CutGrip = DefCutGrip;

        // ---- iki elli bekleme: sap elde one kaydirilir (alttan tutulur), sol el sag elin hemen onunde
        [System.NonSerialized] public float HoldSlide = 0.64f;
        [System.NonSerialized] public float LeftAhead = 0.38f;
        [System.NonSerialized] public Vector3 LeftHoldPalm = new Vector3(-0.866f, -0.5f, 0f);   // round 15c: parmaklar sapin ustunden (kameraya bakan yuz) sarar
        [System.NonSerialized] public Vector3 LeftHoldElbow = new Vector3(-0.35f, -0.9f, -0.25f);
        [System.NonSerialized] public float LeftHoldBend = 80f;
        [Tooltip("Sol el sapta: basparmak sap boyunca uzanir (0 = sarili)")]
        [System.NonSerialized] public float LeftHoldThumb = 0f;
        /// <summary>round 15b: sapi tutan sol elin boyu (sap ayni; kavrama bu olcege gore cozulur) ve parmaklari
        /// yan yana toplama (derece; araliksiz yumruk, boğum sirasi).</summary>
        [System.NonSerialized] public float LeftHoldScale = 1f;
        [System.NonSerialized] public float LeftHoldAdduct = 35f;
        /// <summary>Sol el basparmagi: avucun onune gelme (derece; sapi sarip isaret parmaginin ustune kapanir) ve
        /// parmaklara dogru toplanma (- derece).</summary>
        [System.NonSerialized] public float LeftHoldThumbOpp = 0f;
        [System.NonSerialized] public float LeftHoldThumbSpread = -20f;
        /// <summary>Sol el yumrugu: cozucu temas pozuna ek kivrilma (derece; kok / orta / uc eklem). Parmaklar sapi
        /// sikica sarar, uc boğumlar kameraya doner (tirnak sirasi). Stagger: serceye dogru ek oran.</summary>
        [System.NonSerialized] public float LeftHoldMcp = 5f, LeftHoldWrapMid = 15f, LeftHoldWrapTip = 20f, LeftHoldWrapStagger = 0.25f;   // round 15c2: sapa temasla sarar (sapin icine gomulmez), parmaklar bitisik, serceye dogru siki
        [System.NonSerialized] public float LeftHoldThumbBend = -60f;   // round 15c2: uzun, kalin basparmak sap boyunca (ref)
        /// <summary>round 15c: sol el kavrama cozucusu (sap avuca daha derin oturur: avuc ici boslugu kalmaz) ve
        /// basparmak boyu/kalinligi (iki el). Negatif = rig varsayilani.</summary>
        [System.NonSerialized] public float LeftHoldGripBack = 0.03f, LeftHoldPalmHalf = 0.012f, LeftHoldGripDiag = -1f;
        [System.NonSerialized] public float ThumbScale = 1.5f, ThumbScaleR = 1.1f;   // round 15c2: kalin basparmak yalniz sapi tutan sol elde
        /// <summary>round 15c: bekleme tutusunda sag elin (omuz onunde, alttan) ek sarma kivrilmasi: parmaklar sapin
        /// altinda gevsek / acik durmasin (asagi bakinca gorunur).</summary>
        [System.NonSerialized] public float RightHoldMcp = 8f, RightHoldMid = 18f, RightHoldTip = 20f;
        /// <summary>round 15c: atip-yakalamada sol elin saptan birakirken acilma orani (0 = acilmaz, gevsek) ve
        /// asagi dusme (m): avuc kameraya acilip "yelpaze" olmasin.</summary>
        [System.NonSerialized] public float LeftReleaseOpen = 0f, LeftReleaseDrop = 0.2f;
        /// <summary>round 15c2: atip-yakalama / yakalama sonrasi bos sol elin goruntu altina inisi (kamera uzayi, m).</summary>
        [System.NonSerialized] public Vector3 LeftTossHide = new Vector3(-0.02f, -0.24f, -0.1f);
        /// <summary>round 15c: yakalamada el, yakalama noktasinin bu kadar onunde-altinda bekler (kamera uzayi, m) ve
        /// canak el kavrama sekline bu oranda yakin kalir (1 = tam kavrama C'si, 0 = gevsek yumruk).</summary>
        [System.NonSerialized] public Vector3 CatchWait = new Vector3(0.04f, -0.07f, 0.1f);
        [System.NonSerialized] public float CatchGripShape = 1f;
        /// <summary>round 15c: gerilme yolunun ortasinda elin disa-asagi kavsi (kamera uzayi, m).</summary>
        [System.NonSerialized] public Vector3 DrawArcOut = new Vector3(0.11f, -0.04f, 0f);
        /// <summary>Atip-yakalamada sag elin ara yolda kameradan uzaklasmasi (kamera uzayi, m), yumruk kapanikligi ve
        /// parmak toplama: el kameranin dibinde buyuk / acik "pence" gibi gorunmesin.</summary>
        [System.NonSerialized] public Vector3 TossHandAway = new Vector3(0.06f, -0.13f, 0.2f);
        [System.NonSerialized] public float TossFist = 1f;
        [System.NonSerialized] public float TossAdduct = 20f;
        /// <summary>Ara pozda avucu yukari yerine iceri (sola) cevirme orani: avuc ici kameraya acilmaz.</summary>
        [System.NonSerialized] public float TossPalmIn = 1f;
        float tossFistK;
        [System.NonSerialized] public float TossOpenAt = 0.9f, TossOpenLen = 0.06f;

        [Header("Firlat-yakala (tasimadan cirit tutusuna)")]
        [Tooltip("Atip yakalama suresi (sn)")] public float FlipTime = 0.36f;
        [Tooltip("Mizragin yakalama noktasinin ustune cikisi (m)")] public float TossHeight = 0.08f;
        [Tooltip("Firlatma anlik oran (0..1): once kucuk bir silkme")] [Range(0.05f, 0.5f)] public float TossRelease = 0.34f;
        [Tooltip("Ucusta mizrak ucunun kalkip inmesi (derece)")] public float TossSpin = 8f;
        [Tooltip("Yakalayinca elin cokmesi (m)")] public float CatchDip = 0.028f;
        [Tooltip("Atip-yakalamada elin ara pozu: parmak ve avuc yonu (kamera uzayi)")]
        public Vector3 TossTurnFingers = new Vector3(-0.45f, 0.25f, 1f);
        public Vector3 TossTurnPalm = new Vector3(-0.35f, 0.95f, 0.1f);
        [Tooltip("Kasaplikta mizragi ucuna dogru kisaltma (m)")] public float CutChokeUp = 0f;
        /// <summary>Atip-yakalamadan once mizragin iki elle kaldirilmasi (kamera uzayi, m): alcak tutustan
        /// atis mizragin yuze yakin gecmesin.</summary>
        [System.NonSerialized] public Vector3 TossLift = new Vector3(0.005f, 0f, 0.22f);   // round 15c2: sag el kaldirista goruntu altinda kalir (kameraya yakin buyuk el yok)
        [Tooltip("Saplamanin ileri itisi (m)")] public float CutReach = 0.16f;

        [Header("Sol el (kamera uzayi: bilek, parmak yonu, avuc yonu, dirsek yonu)")]
        public Vector3 LeftRestPos = new Vector3(-0.25f, -0.38f, 0.45f);
        public Vector3 LeftRestFingers = new Vector3(0.2f, -0.45f, 1f);
        public Vector3 LeftRestPalm = new Vector3(0.95f, 0.15f, 0.1f);
        public Vector3 LeftRestElbow = new Vector3(-0.3f, -0.4f, -0.87f);
        [Tooltip("Gerilirken one-sola uzanan nisan / denge kolu")]
        public Vector3 LeftAimArmPos = new Vector3(-0.3f, -0.19f, 0.66f);
        public Vector3 LeftAimArmFingers = new Vector3(0.12f, 0.3f, 1f);
        public Vector3 LeftAimArmPalm = new Vector3(0.6f, -0.65f, 0.35f);
        public Vector3 LeftAimArmElbow = new Vector3(-0.12f, -0.3f, -1f);
        public Vector3 LeftDropPos = new Vector3(-0.3f, -0.48f, 0.36f);
        public Vector3 LeftDropFingers = new Vector3(0.3f, -0.3f, 1f);
        public Vector3 LeftDropPalm = new Vector3(0.9f, 0f, -0.1f);
        public Vector3 LeftDropElbow = new Vector3(-0.3f, -0.6f, -0.75f);
        public Vector3 LeftCutPos = new Vector3(-0.13f, -0.4f, 0.5f);
        public Vector3 LeftCutFingers = new Vector3(0.25f, -0.55f, 1f);
        public Vector3 LeftCutPalm = new Vector3(0.1f, -1f, 0.15f);
        public Vector3 LeftCutElbow = new Vector3(-0.3f, 0.3f, -0.9f);

        [Header("Tasima (iki el yumruk; sag icin x aynalanir)")]
        public Vector3 CarryPos = new Vector3(-0.17f, -0.3f, 0.44f);
        public Vector3 CarryFingers = new Vector3(0.15f, -0.5f, 1f);
        public Vector3 CarryPalm = new Vector3(0.55f, -0.55f, -0.3f);
        public Vector3 CarryElbow = new Vector3(-0.3f, -0.55f, -0.75f);

        [Header("Bilek")]
        public float MaxWristBend = 42f;

        /// <summary>Kesme darbesinin en dip aninda (mizrak ucu ete girerken) cagrilir.</summary>
        public System.Action OnCutHit;

        PrimalPlayer player;
        Camera cam;
        Transform vm, grip, heldSpear, legacyArm;
        PrimalHandRig rigR, rigL;
        PrimalHandsKit kit;
        LineRenderer arc;
        float charge;          // 0..1 ham
        bool charging;         // yakalandi, geriliyor
        bool aiming;           // sol tik basili (atip yakalama dahil)
        bool throwQueued;      // yakalamadan once birakildi: yakalayinca hemen at
        float flipK;           // 0 tasima tutusu, 1 cirit tutusu (atip-yakalama ilerlemesi)
        int flipDir;           // +1 kaldiriliyor, -1 indiriliyor
        float caughtAt = -10f;
        float readyAt;
        float thrownAt = -10f;
        float releaseCharge;   // birakis anindaki gerilme (atis animasyonu buradan baslar)
        bool grabbedSound = true;
        float carryK;          // 0 mizrak, 1 tasima pozu
        float visK = 1f;       // eller gorunurlugu
        Vector2 sway;
        Vector3 swayVel;
        bool ignoreLeft, ignoreRight;
        /// <summary>Test kancasi (editor): sag tik basiliymis gibi.</summary>
        [System.NonSerialized] public bool DebugRmb;
        float leftHold = 1f;   // sol el sapta (1) / serbest (0)
        float drawK;           // gerilme animasyonu 0..1 (guc egrisinden bagimsiz: sona dogru agirlasir)
        float releaseDraw;
        float flexK, flexVel;  // sap esnemesi (yay)
        float clock;           // animasyon zamani (onizlemede elle verilir)
        bool previewMode;
        bool previewCarry;
        float previewCarryStrain;
        // kesme
        float cutStart = -10f, cutStrokeTime = 0.42f;
        int cutStrokes;
        int cutHitsFired;

        PrimalHandRig.Pose poseR, poseL, tmpA, tmpB;

        const int ArcPoints = 48;
        // atis zaman cizelgesi (sn, atistan beri)
        const float TRelease = 0.08f, TFollow = 0.3f, TRiseStart = 0.34f;

        PrimalCarry carry;

        void Awake()
        {
            UpgradePoses();
            player = GetComponent<PrimalPlayer>();
            carry = GetComponent<PrimalCarry>();
        }

        void OnEnable() { if (Application.isPlaying) Active = this; }

        void Start()
        {
            cam = player != null ? player.Cam : Camera.main;
            BuildViewModel(cam);
        }

        void OnDisable()
        {
            if (Active == this) Active = null;
            Shader.SetGlobalFloat("_PrimalVMFovScale", 0f);
        }

        float Reload { get { return Mathf.Max(Cooldown, ReloadTime, TRiseStart + 0.12f); } }

        /// <summary>Nisan alinmis (mizrak omuz ustunde, atisa hazir).</summary>
        public bool IsAiming { get { return aiming; } }
        public bool IsCutting { get { return clock - cutStart < CutDuration || (carry != null && carry.CutAnim.HandsIn); } }
        float CutDuration { get { return cutStrokes * cutStrokeTime + 0.12f; } }

        /// <summary>Kasaplik hareketi: mizragi ucuna yakin kavrayip asagi saplar (strokes kez).
        /// Nisan varsa iptal edilir. Her darbenin dibinde OnCutHit cagrilir.</summary>
        public void PlayCut(int strokes = 1, float strokeTime = 0.42f)
        {
            float t = Application.isPlaying ? Time.time : clock;
            if (IsCutting)
            {
                // suren kesmeye darbe ekle
                cutStrokes += Mathf.Max(1, strokes);
                return;
            }
            cutStart = t;
            cutStrokes = Mathf.Max(1, strokes);
            cutStrokeTime = Mathf.Max(0.18f, strokeTime);
            cutHitsFired = 0;
            aiming = false; charging = false; throwQueued = false; flipDir = -1;
            meleeStart = -10f;
        }

        // ------------------------------------------------------------------ kurulum

        /// <summary>Kamera altina viewmodel kurar (calisirken Start'ta; editor onizlemesinde elle).</summary>
        public void BuildViewModel(Camera camera)
        {
            cam = camera;
            if (cam == null || vm != null) return;
            vm = new GameObject("ViewModel").transform;
            vm.SetParent(cam.transform, false);
            grip = new GameObject("Grip").transform;
            grip.SetParent(vm, false);

            kit = Hands != null ? Hands : PrimalHandsKit.Load();
            if (kit != null && kit.IsValid)
            {
                rigR = SpawnHand(kit.HandR, false);
                rigL = SpawnHand(kit.HandL, true);
                if (rigR == null || rigL == null)
                {
                    if (rigR != null) Destroy(rigR.gameObject);
                    if (rigL != null) Destroy(rigL.gameObject);
                    rigR = rigL = null;
                }
            }
            if (rigR == null && ArmModel != null)
            {
                var arm = Instantiate(ArmModel, grip);
                arm.name = "Arm";
                arm.transform.localPosition = Vector3.zero;
                arm.transform.localRotation = Quaternion.identity;
                arm.transform.localScale = Vector3.one * 0.85f;
                SetupViewRenderer(arm, null);
                legacyArm = arm.transform;
            }
            if (SpearModel != null)
            {
                heldSpear = Instantiate(SpearModel, grip).transform;
                heldSpear.name = "HeldSpear";
                heldSpear.localPosition = new Vector3(0f, 0f, GripOffset);
                heldSpear.localRotation = Quaternion.identity;
                SetupViewRenderer(heldSpear.gameObject, kit != null ? kit.SpearMaterial : null);
            }
            BuildKnife();
            SetLayer(vm.gameObject, PrimalLayers.Player);

            poseR = PrimalHandRig.Pose.Make();
            poseL = PrimalHandRig.Pose.Make();
            tmpA = PrimalHandRig.Pose.Make();
            tmpB = PrimalHandRig.Pose.Make();

            if (arc == null && Application.isPlaying)
            {
                var arcGo = new GameObject("ThrowArc");
                arcGo.transform.SetParent(transform, false);
                arc = arcGo.AddComponent<LineRenderer>();
                arc.sharedMaterial = LineMaterial;
                arc.useWorldSpace = true;
                arc.positionCount = 0;
                arc.widthCurve = new AnimationCurve(new Keyframe(0, 0.0f), new Keyframe(0.08f, 0.045f), new Keyframe(1, 0.03f));
                arc.numCapVertices = 2;
                arc.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                arc.receiveShadows = false;
                arc.textureMode = LineTextureMode.Stretch;
            }
        }

        float GripOffset { get { return kit != null ? kit.GripOffset : 0.12f; } }

        PrimalHandRig SpawnHand(GameObject prefab, bool left)
        {
            var go = Instantiate(prefab, vm);
            go.name = left ? "HandL" : "HandR";
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            SetupViewRenderer(go, kit.HandMaterial);
            var rig = go.AddComponent<PrimalHandRig>();
            rig.IsLeft = left;
            if (left && LeftHoldGripBack >= 0f) rig.GripBack = LeftHoldGripBack;
            if (left && LeftHoldPalmHalf >= 0f) rig.PalmHalfThickness = LeftHoldPalmHalf;
            if (left && LeftHoldGripDiag >= 0f) rig.GripDiagonal = LeftHoldGripDiag;
            if (Mathf.Abs((left ? ThumbScale : ThumbScaleR) - 1f) > 1e-3f)
                foreach (var t in go.GetComponentsInChildren<Transform>(true)) if (t.name == "Thumb1") t.localScale = Vector3.one * (left ? ThumbScale : ThumbScaleR);
            if (!rig.Init(kit.ShaftRadius))
            {
                Debug.LogWarning("[Primal] El iskeleti bulunamadi: " + prefab.name);
                return null;
            }
            return rig;
        }

        static void SetupViewRenderer(GameObject go, Material mat)
        {
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = true;
                r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                if (mat != null)
                {
                    var mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++) mats[i] = mat;
                    r.sharedMaterials = mats;
                }
                var smr = r as SkinnedMeshRenderer;
                if (smr != null) smr.updateWhenOffscreen = true;   // kameraya yapisik: sinir kutusu hatasiyla kaybolmasin
            }
        }

        static void SetLayer(GameObject go, int layer)
        {
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
        }

        // ------------------------------------------------------------------ oyun dongusu

        void Update()
        {
            if (cam == null || vm == null) return;
            clock = Time.time;
            var mouse = Mouse.current;
            bool active = player == null || player.InputActive;
            float dt = Time.deltaTime;

            // imleci kilitleyen tik atis / dovus sayilmasin
            if (!active) { ignoreLeft = true; ignoreRight = true; }
            bool lHeld = active && mouse != null && mouse.leftButton.isPressed;
            bool rHeld = active && mouse != null && mouse.rightButton.isPressed;
            bool lPress = active && mouse != null && mouse.leftButton.wasPressedThisFrame;
            var kb = Keyboard.current;
            bool fPress = active && kb != null && kb.fKey.wasPressedThisFrame;
            if (ignoreLeft) { if (!lHeld) ignoreLeft = false; lPress = false; }
            if (ignoreRight) { if (!rHeld) ignoreRight = false; rHeld = false; }
            // sag tik basili = nisan (kaldir + ger), birak = firlat
            bool down = rHeld || DebugRmb;
            // nisanda sol tik / F = vazgec
            bool cancel = aiming && (lPress || fPress);
            if (cancel) { lPress = false; ignoreLeft = true; ignoreRight = true; down = false; }
            // les tasirken / bayginken mizrak yok
            bool carrying = carry != null && carry.IsCarrying;
            bool busy = carrying || (player != null && player.IsDown);
            if (busy)
            {
                down = false; lPress = false; fPress = false; ignoreLeft = ignoreRight = true;
                aiming = charging = throwQueued = false;
                flipK = 0f; flipDir = 0;
                meleeStart = -10f;
                if (knifeTarget > 0f || knifeK > 0f) { knifeTarget = 0f; knifeK = 0f; }
            }

            // bicak: F ile cek / geri koy; bicak eldeyken sag tik once bicagi kaldirir (mizrak geri gelir)
            if (fPress && !cancel && !IsCutting && !MeleeBusy) ToggleKnife();
            if (down && knifeTarget > 0f && !IsCutting) { knifeTarget = 0f; PrimalSfx.Play2D(PrimalSfx.Id.Whoosh, 0.1f, 1.8f); }
            UpdateKnifeDraw(dt);

            bool ready = clock >= readyAt && carryK < 0.05f && !IsCutting && !MeleeBusy && knifeK <= 0f && knifeTarget <= 0f;
            if (down && ready && !aiming)
            {
                // nisan: mizragi havaya at, cirit tutusuyla yakala
                aiming = true;
                charging = false;
                throwQueued = false;
                charge = 0f;
                flipDir = 1;
            }
            if (aiming)
            {
                if (cancel)
                {
                    aiming = charging = throwQueued = false;
                    flipDir = -1;
                    PrimalSfx.Play2D(PrimalSfx.Id.Whoosh, 0.08f, 1.5f);
                    if (fPress) ToggleKnife();
                }
                else
                {
                    if (!down) throwQueued = true;
                    if (flipK >= 1f)
                    {
                        if (!charging)
                        {
                            charging = true;
                            charge = 0f;
                            if (!throwQueued) PrimalSfx.Play2D(PrimalSfx.Id.Draw, 0.25f, 1f);
                        }
                        else charge = Mathf.Clamp01(charge + dt / ChargeTime);
                        // hizli tik: yakalamayi gorsun, sonra at
                        if (throwQueued && clock - caughtAt >= 0.06f) Throw();
                    }
                }
            }
            else if (lPress && !busy)
            {
                // sol tik: yakin dovus (mizrak saplama / bicak darbesi). Kesilebilir lese bakiliyorsa PrimalCarry yonetir.
                bool cutLook = carry != null && carry.LooksAtCut;
                if (!cutLook) TryMelee();
            }
            UpdateMelee();

            // atip-yakalama ilerlemesi (olaylar: firlatma ve yakalama sesleri)
            float prevFlip = flipK;
            if (flipDir != 0)
            {
                flipK = Mathf.MoveTowards(flipK, flipDir > 0 ? 1f : 0f, dt / Mathf.Max(0.05f, FlipTime));
                if ((prevFlip - TossRelease) * (flipK - TossRelease) <= 0f && prevFlip != flipK)
                    PrimalSfx.Play2D(PrimalSfx.Id.Whoosh, 0.1f, 1.7f);
                if (flipDir > 0 && flipK >= 1f) { flipDir = 0; caughtAt = clock; PrimalSfx.Play2D(PrimalSfx.Id.SpearGrab, 0.5f, Random.Range(0.95f, 1.1f)); PrimalFeel.Shake(0.025f); }
                if (flipDir < 0 && flipK <= 0f) { flipDir = 0; caughtAt = clock; PrimalSfx.Play2D(PrimalSfx.Id.SpearGrab, 0.35f, Random.Range(0.85f, 0.95f)); }
            }

            float c = charging ? Ease(charge) : 0f;
            if (player != null)
            {
                player.FovOffset = -6f * c;
                player.SpeedMultiplier = charging ? 0.72f : aiming ? 0.85f : 1f;
            }
            PrimalHud.I.Charge = c;

            // tasima pozuna gecis; birakinca yeni mizrak asagidan gelir
            float carryTarget = carrying ? 1f : 0f;
            float prevCarry = carryK;
            carryK = Mathf.MoveTowards(carryK, carryTarget, dt / 0.28f);
            if (prevCarry > 0.5f && carryK <= 0.5f && !carrying) BeginRaise();
            visK = Mathf.MoveTowards(visK, player != null && player.IsDown ? 0f : 1f, dt / 0.3f);

            // kesme darbeleri
            if (IsCutting && OnCutHit != null)
            {
                float ph = (clock - cutStart - 0.06f) / cutStrokeTime;
                while (cutHitsFired < cutStrokes && ph >= cutHitsFired + 0.5f) { cutHitsFired++; OnCutHit(); }
            }

            UpdateArc(c);
            UpdateLean(dt);
        }

        void LateUpdate()
        {
            if (cam == null || vm == null || previewMode) return;
            float c = charging ? Ease(charge) : 0f;
            Animate(c, Time.deltaTime, Time.unscaledDeltaTime);
        }

        void BeginRaise()
        {
            // atis zaman cizelgesinin "asagidan yukselis" kismini oynat
            thrownAt = clock - TRiseStart;
            readyAt = Mathf.Max(readyAt, thrownAt + Reload);
            grabbedSound = false;
        }

        static float Ease(float x) { return 1f - (1f - x) * (1f - x); }
        /// <summary>Gerilme yolu: yumusak kalkis, uzun cekis, sona dogru agirlasir.</summary>
        static float DrawCurve(float x) { return 1f - Mathf.Pow(1f - Mathf.Pow(Mathf.Clamp01(x), 1.3f), 2.5f); }
        static float FullTension(float x) { float k = Mathf.Clamp01((x - 0.7f) / 0.3f); return k * k; }

        Vector3 leanP, leanE, leanPV, leanEV;

        /// <summary>Gerilirken govde / kamera geriye ve saga yatar (yuvarlanma + konum: nisangah yonu degismez), birakinca one savrulur.</summary>
        void UpdateLean(float dt)
        {
            if (player == null || dt <= 0f) return;
            Vector3 p = Vector3.zero, e = Vector3.zero;
            float st = 0.12f;
            float tS = clock - thrownAt;
            if (charging)
            {
                float d = DrawCurve(charge);
                // govde geriye-saga yaslanir, omuz acilir (konum + yuvarlanma: nisan yonu degismez)
                p = new Vector3(0.05f, -0.028f, -0.135f) * d;
                e = new Vector3(0f, 0f, -4.2f) * d;
            }
            else if (tS >= 0f && tS < 0.16f) { p = new Vector3(-0.02f, -0.035f, 0.13f) * releaseDraw; e = new Vector3(1.3f, 0f, 2.6f) * releaseDraw; st = 0.045f; }
            else st = 0.16f;
            CutLean(ref p, ref e, ref st);
            leanP = Vector3.SmoothDamp(leanP, p, ref leanPV, st, 100f, dt);
            leanE = Vector3.SmoothDamp(leanE, e, ref leanEV, st, 1000f, dt);
            player.LeanPos = leanP; player.LeanEuler = leanE;
        }
        static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }
        static float EaseOutBack(float x)
        {
            x = Mathf.Clamp01(x);
            const float c1 = 1.25f, c3 = c1 + 1f;
            float m = x - 1f;
            return 1f + c3 * m * m * m + c1 * m * m;
        }

        struct PalmT
        {
            public Vector3 Pos, Fingers, Palm, Elbow;
            public static PalmT L(PalmT a, PalmT b, float t)
            {
                return new PalmT
                {
                    Pos = Vector3.LerpUnclamped(a.Pos, b.Pos, t),
                    Fingers = Vector3.Slerp(a.Fingers.normalized, b.Fingers.normalized, Mathf.Clamp01(t)),
                    Palm = Vector3.Slerp(a.Palm.normalized, b.Palm.normalized, Mathf.Clamp01(t)),
                    Elbow = Vector3.Slerp(a.Elbow.normalized, b.Elbow.normalized, Mathf.Clamp01(t))
                };
            }
        }

        static PalmT P(Vector3 p, Vector3 f, Vector3 n, Vector3 e) { return new PalmT { Pos = p, Fingers = f, Palm = n, Elbow = e }; }
        static Vector3 MirX(Vector3 v) { return new Vector3(-v.x, v.y, v.z); }

        /// <summary>Kesme darbesi icin sapma: -geri cekme .. +saplama, ve zarf.</summary>
        float CutStab(out float env)
        {
            float t = clock - cutStart;
            float dur = CutDuration;
            env = (t < 0f || t > dur) ? 0f : Smooth(Mathf.Min(t / 0.1f, (dur - t) / 0.14f));
            if (env <= 0f) return 0f;
            float ph = Mathf.Max(0f, t - 0.06f) / cutStrokeTime;
            if (ph >= cutStrokes) return 0f;
            float p = ph - Mathf.Floor(ph);
            if (p < 0.38f) return -0.5f * Smooth(p / 0.38f);                         // kaldir (geri)
            if (p < 0.5f) { float k = (p - 0.38f) / 0.12f; return Mathf.Lerp(-0.5f, 1f, 1f - (1f - k) * (1f - k)); }  // sapla
            return 1f - Smooth((p - 0.56f) / 0.44f);                                 // kisa bekle, cek
        }

        /// <summary>Tum el pozu: zaman cizelgesi + salinimlar. c: gerilme (yumusatilmis 0..1).</summary>
        void Animate(float c, float dt, float udt)
        {
            float tS = clock - thrownAt;           // atistan beri
            bool inThrow = tS >= 0f && tS < Reload + 0.25f;

            // ---------------- sag el: anahtar poz
            HandKey hk = CarryGrip;
            bool spearFree = false;                // atip-yakalamada mizrak elden bagimsiz ucar
            float turnW = 0f;                      // atip-yakalamada elin avuc-yukari ara pozuna cekilmesi
            Vector3 spPos = Vector3.zero; Quaternion spRot = Quaternion.identity;
            float open = 0f;       // 1 = parmaklar acik
            float relax = 0f;      // 1 = gevsek (mizraksiz)
            float cup = 0f;        // 1 = yakalamaya hazir canak el (parmaklar hafif kivrik, yan yana; pence/yelpaze degil)
            float spearSlide = 0f; // yeni mizrak avuca kayarken
            bool spearVisible = true;
            float squeeze = 4f + 7f * c;   // kavrama sikiligi (derece)
            drawK = charging ? DrawCurve(charge) : 0f;
            float tension = charging ? FullTension(charge) : 0f;
            float slide = HoldSlide;       // sapin elde one kaymasi (bekleme: alttan tutulur; cirit: 0)
            float lCap = 1f;               // sol elin sapta kalabilecegi en buyuk oran
            HandKey lAnchor = CarryGrip; bool lOwnAnchor = false;   // ucusta sol el mizragi degil birakis noktasini izler

            // sol el
            PalmT lIdle = P(LeftRestPos, LeftRestFingers, LeftRestPalm, LeftRestElbow);
            PalmT lAim = P(LeftAimArmPos, LeftAimArmFingers, LeftAimArmPalm, LeftAimArmElbow);
            PalmT lBack = P(LeftDropPos, LeftDropFingers, LeftDropPalm, LeftDropElbow);
            float aimL = Smooth(flipK * 1.4f - 0.4f) * 0.35f + Smooth(c * 1.25f) * 0.65f;
            PalmT gL = PalmT.L(lIdle, lAim, aimL);
            float lReach = aimL;

            // yakalama sonrasi kisa cokme + sikma
            float ct = clock - caughtAt;
            float catchHump = ct >= 0f && ct < 0.2f ? Mathf.Sin(ct / 0.2f * Mathf.PI) * (1f - ct / 0.2f * 0.4f) : 0f;

            if (inThrow)
            {
                HandKey rel = HandKey.L(RaisedGrip, DrawnGrip, releaseDraw);
                rel.Pos += DrawArcOut * Mathf.Sin(Mathf.PI * Mathf.Clamp01(releaseDraw));
                lCap = 0f;
                HandKey low = CarryGrip.Moved(new Vector3(0.06f, -0.42f, -0.12f), new Vector3(0f, -0.5f, 0f));
                if (tS < TRelease)
                {
                    hk = HandKey.L(rel, ThrowGrip, Smooth(tS / TRelease));
                    open = Smooth(tS / 0.035f);
                    spearVisible = false;   // mizrak ucusta (ayri nesne)
                }
                else if (tS < TRiseStart)
                {
                    float k = (tS - TRelease) / (TFollow - TRelease);
                    hk = k < 1f ? HandKey.L(ThrowGrip, FollowGrip, Smooth(k)) : HandKey.L(FollowGrip, low, Smooth((tS - TFollow) / (TRiseStart - TFollow)));
                    open = 1f - Smooth(k - 0.3f) * 0.6f;
                    relax = Smooth(k);
                    spearVisible = false;
                }
                else
                {
                    // asagidan yeni mizrakla yukselis; parmaklar sapa kapanir (tasima tutusu)
                    float riseDur = Mathf.Max(0.12f, Reload - TRiseStart);
                    float rise = Mathf.Clamp01((tS - TRiseStart) / riseDur);
                    hk = HandKey.L(low, CarryGrip, EaseOutBack(rise));
                    float close = Smooth((rise - 0.45f) / 0.4f);
                    open = (1f - close) * 0.4f;
                    lCap = Smooth((rise - 0.35f) / 0.65f);
                    relax = 1f - close;
                    spearSlide = 1f - close;
                    if (!grabbedSound && close > 0.6f)
                    {
                        grabbedSound = true;
                        if (Application.isPlaying) PrimalSfx.Play2D(PrimalSfx.Id.SpearGrab, 0.45f, Random.Range(0.92f, 1.08f));
                    }
                    float settle = Mathf.Clamp01((rise - 0.85f) / 0.15f);
                    squeeze += Mathf.Sin(settle * Mathf.PI) * 6f;
                }
                // sol el: birakista geri cekilir, sonra dinlenmeye doner
                float relL = Mathf.Clamp01(releaseCharge * 1.25f);
                PalmT lRel = PalmT.L(lIdle, lAim, Smooth(relL));
                // denge kolu atisla birlikte asagi-geri kalcaya cekilir: on kol goruntunun alt kenarindan cikar
                // (gorus alaninda yarim kalan "on kol" kalmaz), sonra goruntu disinda dinlenmeye doner
                PalmT lOut = lBack;
                lOut.Pos += new Vector3(-0.06f, -0.34f, -0.16f);
                lOut.Fingers = Vector3.Slerp(lBack.Fingers.normalized, new Vector3(0.15f, -0.9f, 0.4f).normalized, 0.7f);
                lOut.Elbow = Vector3.Slerp(lBack.Elbow.normalized, new Vector3(-0.15f, -0.25f, -0.95f).normalized, 0.6f);
                const float tDrop = 0.24f;
                float k0 = Mathf.Clamp01(tS / tDrop);
                if (tS < tDrop) gL = PalmT.L(lRel, lOut, k0 * k0 * (3f - 2f * k0) * (0.6f + 0.4f * k0));
                else gL = PalmT.L(lOut, lIdle, Smooth((tS - tDrop) / 0.4f));
                lReach = 0f;
            }
            else if (flipK >= 1f)
            {
                // cirit tutusu: omuz ustunde, gerildikce geriye
                slide = 0f; lCap = 0f;
                hk = HandKey.L(RaisedGrip, DrawnGrip, drawK);
                hk.Pos += DrawArcOut * Mathf.Sin(Mathf.PI * Mathf.Clamp01(drawK));   // geriye cekerken el disa-asagi kavis: kameranin dibinden buyuk gecmez
                // tam gerilmede: agir nefes gibi yavas yaylanma
                hk.Pos += new Vector3(0f, Mathf.Sin(clock * 5.2f) * 0.004f, -0.012f * Mathf.Abs(Mathf.Sin(clock * 2.6f))) * tension;
                hk.Pos += Vector3.down * CatchDip * catchHump;
                squeeze += 8f * catchHump;
            }
            else if (flipK > 0f)
            {
                // ---- atip yakalama ("fup fup")
                float u = flipK;
                float rel = TossRelease;
                HandKey C = CarryGrip, R = RaisedGrip;
                lCap = 1f - Smooth((u - 0.06f) / 0.5f);
                Vector3 flick = new Vector3(0f, 0.045f, 0.015f);
                Vector3 flickAim = new Vector3(0f, 0.15f, 0f);
                if (u < rel)
                {
                    // kucuk cokme, sonra yukari silkme (mizrak elde)
                    float k = u / rel;
                    float y = -0.014f * Mathf.Sin(k * Mathf.PI) ;
                    hk = C.Moved(TossLift * Smooth(k) + flick * (k * k) + new Vector3(0f, y, 0f), flickAim * (k * k));
                    squeeze += 7f * k;
                }
                else
                {
                    float s = (u - rel) / (1f - rel);
                    slide = HoldSlide * (1f - Smooth(s));
                    flick += TossLift;   // round 15: once iki elle one-yukari kaldirilir, sonra atilir
                    lAnchor = C.Moved(flick, flickAim); lOwnAnchor = true;   // bob asagida eklenir
                    // mizrak: silkme noktasindan yakalama noktasina yay cizer, ucu kalkip iner
                    Vector3 s0 = C.Pos + flick;
                    spPos = Vector3.Lerp(s0, R.Pos, s) + Vector3.up * (TossHeight * 4f * s * (1f - s));
                    Quaternion q0 = Quaternion.LookRotation(C.Aim.normalized + flickAim, Vector3.up);
                    Quaternion q1 = Quaternion.LookRotation(R.Aim.normalized, Vector3.up);
                    spRot = Quaternion.Slerp(q0, q1, Smooth(s)) * Quaternion.Euler(-TossSpin * Mathf.Sin(s * Mathf.PI), 0f, 0f);
                    spearFree = true;
                    // el: mizragin altinda doner (avuc yukari/ice), yakalama noktasinin biraz altinda bekler, karsilar
                    const float meet = 0.8f;
                    Vector3 wait = R.Pos + CatchWait;
                    float h = Smooth(s / meet);
                    // ara poz: el avucu yukari donmus, mizragin altinda (iki donusun arasi tuhaf yoldan gecmesin)
                    turnW = Mathf.Sin(Mathf.Clamp01(s / meet) * Mathf.PI) * 0.85f;
                    hk = HandKey.L(C.Moved(flick, flickAim), R, h);
                    hk.Pos = s < meet ? Vector3.Lerp(s0, wait, h) : Vector3.Lerp(wait, R.Pos, Smooth((s - meet) / (1f - meet)));
                    cup = Smooth(s / 0.14f) * (1f - Smooth((s - 0.86f) / 0.14f));
                    hk.Pos += TossHandAway * Mathf.Sin(Mathf.Clamp01(s / meet) * Mathf.PI);
                    tossFistK = 1f - Smooth((s - TossOpenAt) / Mathf.Max(0.02f, TossOpenLen));   // yolda kapali, yakalamaya dogru canak acilir
                }
            }

            // round 15c2: atip-yakalamada ve yakalama sonrasi (gerilmeden once) bos sol el gevsek kapali kalir ve
            // goruntunun altina iner (kameraya acik avuc / pence gorunmez); gerildikce denge kolu yine one uzanir.
            if (!inThrow && flipK > 0f)
            {
                float lHide = Smooth(flipK * 2.5f) * (1f - Smooth(c * 1.6f));
                gL.Pos += LeftTossHide * lHide;
                lReach *= 1f - lHide;
            }

            // ---------------- bicak (cekme / tutus) ve yakin dovus
            bool knifeVisible;
            lCap *= 1f - Smooth(knifeK / 0.32f);
            AnimateKnifeAndMelee(ref hk, ref gL, ref lReach, ref squeeze, ref open, ref relax, ref spearVisible, ref spearFree, out knifeVisible);

            if (melee2H > 0f) slide = HoldSlide;
            // sol el sapta: saplamada sag elin yolunun ancak bir kismini izler, sap sol elin icinden kayar
            float lAhead = LeftAhead;
            if (melee2H > 0f) lAhead = Mathf.Clamp(LeftAhead - (1f - LeftSlideK) * Vector3.Dot(hk.Pos - CarryGrip.Pos, CarryGrip.Aim.normalized), 0.16f, 0.6f);

            // ---------------- kesme (kasaplik): bicak eldeyse testere gibi kesme, yoksa (eski) mizrakla saplama
            float cutEnv;
            float stab = CutStab(out cutEnv);
            if (cutEnv > 0f && KnifeOut)
            {
                AnimateKnifeCut(cutEnv, ref hk, ref gL, ref lReach, ref squeeze, ref open, ref relax);
                spearFree = false;
            }
            else if (cutEnv > 0f)
            {
                HandKey ck = CutGrip;
                Vector3 an = ck.Aim.normalized;
                ck.Pos += an * (CutReach * stab) + Vector3.up * (0.025f * Mathf.Max(0f, -stab));
                ck.Aim = an + new Vector3(0f, 0f, 0.12f * Mathf.Max(0f, -stab));
                hk = HandKey.L(hk, ck, cutEnv);
                squeeze += 6f * Mathf.Max(0f, stab) * cutEnv;
                open *= 1f - cutEnv;
                relax *= 1f - cutEnv;
                spearFree &= cutEnv < 0.5f;
                PalmT lc = P(LeftCutPos + new Vector3(0f, -0.012f, 0.01f) * Mathf.Max(0f, stab), LeftCutFingers, LeftCutPalm, LeftCutElbow);
                gL = PalmT.L(gL, lc, cutEnv);
                lReach *= 1f - cutEnv;
            }

            // ---------------- tasima (iki el yumruk, lese uzanir)
            float strain = 0f;
            if (carryK > 0f || previewCarry)
            {
                float ck = previewCarry ? 1f : Smooth(carryK);
                lCap *= 1f - Smooth(carryK * 2.5f);
                strain = previewCarry ? previewCarryStrain : CarryStrain();
                // yukaridan hizli gecis: mizrak / bicak once kaybolur
                spearVisible &= ck < 0.35f;
                knifeVisible &= ck < 0.35f;
                Vector3 toGrab = Vector3.zero;
                if (carry != null && carry.IsCarrying && carry.GrabBody != null)
                {
                    Vector3 gw = carry.GrabBody.transform.TransformPoint(carry.GrabLocal);
                    toGrab = vm.InverseTransformDirection(gw - cam.transform.position);
                }
                Vector3 pull = toGrab.sqrMagnitude > 0.01f ? Vector3.ClampMagnitude(new Vector3(toGrab.x, toGrab.y * 0.5f, 0f).normalized * 0.04f, 0.04f) : Vector3.zero;
                PalmT cl = P(CarryPos + pull, CarryFingers, CarryPalm, CarryElbow);
                gL = PalmT.L(gL, cl, ck);
                carryBlend = ck;
                carryR = P(MirX(CarryPos) + pull, MirX(CarryFingers), MirX(CarryPalm), MirX(CarryElbow));
            }
            else carryBlend = 0f;

            // ---------------- salinimlar (vm koku: bakis gecikmesi, hiz gecikmesi, inis)
            Vector2 look = player != null ? player.LookDelta : Vector2.zero;
            Vector2 target = Vector2.ClampMagnitude(new Vector2(-look.x, -look.y) * 0.0025f, 0.06f);
            sway = Vector2.Lerp(sway, target, 1f - Mathf.Exp(-10f * udt));
            Vector3 vmPos = new Vector3(sway.x, sway.y, 0f) * 0.8f;
            Quaternion vmRot = Quaternion.Euler(sway.y * 50f, -sway.x * 50f, sway.x * 60f);
            if (player != null)
            {
                Vector3 v = cam.transform.InverseTransformDirection(player.Velocity);
                Vector3 lag = new Vector3(-v.x * 0.004f, -v.y * 0.003f, -v.z * 0.003f);
                swayVel = Vector3.Lerp(swayVel, lag, 1f - Mathf.Exp(-6f * dt));
                vmPos += swayVel + new Vector3(0f, player.LandDip * 0.05f, 0f);
            }
            // nefes
            float br = Mathf.Sin(clock * 1.35f);
            vmPos += new Vector3(0f, br * 0.0035f, br * 0.0015f);
            vmRot *= Quaternion.Euler(br * 0.4f, 0f, 0f);
            // durgun beklemede agirlik kaymasi: cok yavas, kucuk savrulma (eller "yasar", mizrak ucu hafifce gezinir)
            float still = (1f - Mathf.Clamp01(player != null ? player.BobWeight * 2f : 0f)) * (1f - c) * (1f - flipK);
            if (still > 0f)
            {
                float t1 = clock * 0.21f, t2 = clock * 0.17f + 11.3f;
                float dx = Mathf.PerlinNoise(t1, 3.7f) - 0.5f, dy = Mathf.PerlinNoise(7.1f, t2) - 0.5f;
                vmPos += new Vector3(dx * 0.007f, dy * 0.005f, 0f) * still;
                vmRot *= Quaternion.Euler(dy * 0.9f * still, dx * 1.2f * still, dx * 0.8f * still);
            }
            // gorunurluk (bayilma)
            vmPos += new Vector3(0f, -0.5f * (1f - Smooth(visK)), 0f);
            // asagi bakis (yalniz mizrak tutusu): eller govdeyle kalir, bas egildikce goruntu ellerin ustune iner;
            // cok egilince omuz onunde alttan tutan sag el gorunur. Nisan / bicak / kesme / tasimada kapali.
            float downW = (1f - Smooth(knifeK * 3f)) * (1f - carryBlend) * (1f - Smooth(flipK * 2f)) * (1f - cutEnv);
            if (previewMode || dt <= 0f) lookDownW = downW;
            else lookDownW = Mathf.MoveTowards(lookDownW, downW, dt / 0.3f);
            float pitchDeg = PreviewPitch;
            if (player != null && !previewMode) pitchDeg = player.Pitch;
            float px = Mathf.Max(0f, pitchDeg - LookDownStart);
            float comp = Mathf.Min(LookDownMax, LookDownGain * (px - 10f * (1f - Mathf.Exp(-px / 10f)))) * lookDownW;
            if (comp > 0.01f)
            {
                Quaternion q = Quaternion.Euler(-comp, 0f, 0f);
                vmPos = NeckPivot + q * (vmPos - NeckPivot);
                vmRot = q * vmRot;
            }
            // asagi bakista on kollar uzar: dirsek ucu (kesik kol sonu) goruntuye girmesin
            lookArmS = 1f + 0.55f * Mathf.Clamp01(comp / 30f);
            vm.localPosition = vmPos;
            vm.localRotation = vmRot;

            // adim salinimi: eller adima kilitli sekiz cizer; kosarken sol kol pompalar
            float bw = player != null ? player.BobWeight : 0f;
            float ph = player != null ? player.BobPhase : 0f;
            float sprint = player != null && player.IsSprinting ? 1f : 0f;
            sprintK = Mathf.MoveTowards(sprintK, sprint, dt * 4f);
            lCap *= 1f - cutEnv;
            if (previewMode) leftHold = lCap;
            else leftHold = Mathf.MoveTowards(leftHold, lCap, dt / (lCap < leftHold ? 0.07f : 0.2f));
            float amp = bw * (1f + 0.9f * sprintK) * (1f - 0.6f * Mathf.Max(c, flipK * 0.5f));
            Vector3 bobR = new Vector3(Mathf.Cos(ph) * 0.011f, -Mathf.Abs(Mathf.Sin(ph)) * 0.014f + 0.006f, Mathf.Sin(ph) * 0.012f * sprintK) * amp;
            Vector3 bobL = new Vector3(Mathf.Cos(ph + Mathf.PI) * 0.01f, -Mathf.Abs(Mathf.Sin(ph + 0.6f)) * 0.014f + 0.006f, -Mathf.Sin(ph) * 0.05f * sprintK) * amp;

            // tam gerilmede titreme (konumda + parmaklarda)
            float tremble = 0f;
            if (charging) tremble = tension;
            tremble = Mathf.Max(tremble, strain);
            Vector3 trem = Vector3.zero;
            if (tremble > 0f)
            {
                float t = clock * 38f;
                trem = new Vector3(Mathf.PerlinNoise(t, 0f) - 0.5f, Mathf.PerlinNoise(0f, t) - 0.5f, Mathf.PerlinNoise(t, t) - 0.5f) * 0.007f * tremble;
            }

            // ---------------- sag el + mizrak uygula
            hk.Pos += bobR + trem;
            Vector3 knifeFlat;
            float cutW = CutHands(ref hk, ref squeeze, ref open, ref relax, out knifeFlat);
            if (rigR != null && cutW <= 0f) rigR.ArmScale = lookArmS;
            // adimda mizrak ucu hafifce sallanir (tasima)
            hk.Aim = hk.Aim.normalized + new Vector3(-bobR.x * 1.2f, bobR.y * 1.6f, 0f);
            Vector3 gpW = vm.TransformPoint(hk.Pos);
            Vector3 aimW = vm.TransformDirection(hk.Aim.normalized);
            Quaternion handRot = Quaternion.identity;
            Vector3 wrist = gpW;
            if (rigR != null)
            {
                Vector3 palmW = vm.TransformDirection(hk.Palm.normalized);
                if (hk.Thumb >= 0.999f) handRot = rigR.GripRotation(aimW, palmW, true);
                else if (hk.Thumb <= 0.001f) handRot = rigR.GripRotation(aimW, palmW, false);
                else handRot = Quaternion.Slerp(rigR.GripRotation(aimW, palmW, false), rigR.GripRotation(aimW, palmW, true), Smooth(hk.Thumb));
                if (turnW > 0f)
                {
                    Vector3 tpalm = Vector3.Slerp(TossTurnPalm.normalized, new Vector3(-0.95f, 0.3f, 0.05f).normalized, TossPalmIn);
                    Quaternion turn = rigR.PalmToHand(vm.TransformDirection(TossTurnFingers.normalized), vm.TransformDirection(tpalm));
                    handRot = Quaternion.Slerp(handRot, turn, turnW);
                }
                wrist = rigR.WristFor(gpW, handRot);
            }

            if (lOwnAnchor) lAnchor.Pos += bobR; else lAnchor = hk;

            // mizrak: elde ise sapin avuctaki merkezine, ucusta ise kendi yolunda
            if (spearFree)
            {
                grip.localPosition = spPos + bobR * 0.5f;
                grip.localRotation = spRot;
            }
            else
            {
                grip.position = gpW;
                grip.rotation = Quaternion.LookRotation(aimW, vm.up);
                if (cutW > 0f) grip.rotation = Quaternion.Slerp(grip.rotation, Quaternion.LookRotation(aimW, knifeFlat), cutW);
            }
            if (heldSpear != null)
            {
                heldSpear.gameObject.SetActive(spearVisible);
                heldSpear.localPosition = new Vector3(0f, 0f, GripOffset + 0.05f * spearSlide + slide * (1f - cutEnv) - CutChokeUp * cutEnv);
            }
            UpdateFlex(tension, tS, dt, spearVisible);
            if (heldKnife != null) heldKnife.gameObject.SetActive(knifeVisible);

            if (rigR != null)
            {
                Vector3 elbowW = vm.TransformDirection(hk.Elbow.normalized);
                Vector3 elbowFinal = elbowW;
                if (carryBlend > 0f)
                {
                    Vector3 cw = vm.TransformPoint(carryR.Pos + bobR + trem);
                    Quaternion cr = rigR.PalmToHand(vm.TransformDirection(carryR.Fingers), vm.TransformDirection(carryR.Palm));
                    wrist = Vector3.Lerp(wrist, cw, carryBlend);
                    handRot = Quaternion.Slerp(handRot, cr, carryBlend);
                    elbowFinal = Vector3.Slerp(elbowW, vm.TransformDirection(carryR.Elbow), carryBlend);
                }
                rigR.PlaceHand(wrist, handRot);
                float bend = hk.Bend > 0f ? hk.Bend : MaxWristBend;
                rigR.BendWrist(elbowFinal, Mathf.Lerp(bend, MaxWristBend, carryBlend));

                // parmaklar: kavrama (+sikma) / acik / gevsek / yumruk
                PrimalHandRig.Pose.Lerp(rigR.GripPose, rigR.GripPose, 0f, poseR);
                // sikma esas olarak koke (MCP) ve orta ekleme gider; uc eklemler sapi sarili kalir, kivrilip
                // "pence" olmaz. Cirit tutusunda (Thumb 0) basparmak sap boyunca uzanir (sarmaz).
                for (int i = 0; i < 15; i++)
                {
                    int j = i % 3;
                    poseR.Curl[i] += squeeze * (i < 3 ? (j == 0 ? 0.35f : 0.15f) : (j == 0 ? 1f : (j == 1 ? 0.45f : 0.12f)));
                }
                float rwrap = (HoldSlide > 0f ? Mathf.Clamp01(slide / HoldSlide) : 0f) * hk.Thumb * (1f - carryBlend) * (1f - cutEnv) * (spearFree ? 0f : 1f);
                if (rwrap > 0f)
                    for (int f = 1; f < 5; f++)
                    {
                        poseR.Curl[f * 3] += RightHoldMcp * rwrap;
                        poseR.Curl[f * 3 + 1] += RightHoldMid * rwrap;
                        poseR.Curl[f * 3 + 2] += RightHoldTip * rwrap;
                    }
                float jav = (1f - hk.Thumb) * (1f - carryBlend) * 0.3f;   // basparmak hafif uzanir ama yumruk kapali kalir
                if (jav > 0f)
                {
                    poseR.Curl[0] = Mathf.Lerp(poseR.Curl[0], 16f, jav);
                    poseR.Curl[1] = Mathf.Lerp(poseR.Curl[1], 8f, jav);
                    poseR.Curl[2] = Mathf.Lerp(poseR.Curl[2], 4f, jav);
                    poseR.Spread[0] = Mathf.Lerp(poseR.Spread[0], -4f, jav);
                }
                PrimalHandRig.Pose.Lerp(poseR, rigR.RelaxedPose, relax, tmpA);
                PrimalHandRig.Pose.Lerp(tmpA, rigR.OpenPose, open, poseR);
                if (cup > 0f)
                {
                    PrimalHandRig.Pose.Lerp(rigR.LooseFistPose, rigR.GripPose, CatchGripShape, tmpB);
                    PrimalHandRig.Pose.Lerp(poseR, tmpB, cup, tmpA);
                    PrimalHandRig.Pose.Lerp(tmpA, rigR.FistPose, cup * TossFist * tossFistK, poseR);
                    for (int i = 0; i < 3; i++) poseR.Curl[i] = Mathf.Lerp(poseR.Curl[i], rigR.FistPose.Curl[i], cup * 0.7f);   // round 15c2: canakta basparmak disari acilmaz
                    poseR.Spread[0] = Mathf.Lerp(poseR.Spread[0], rigR.FistPose.Spread[0], cup * 0.7f);
                    float ad = TossAdduct * cup;
                    poseR.Spread[1] -= ad; poseR.Spread[3] -= ad * 0.7f; poseR.Spread[4] -= ad * 1.4f;
                }
                if (carryBlend > 0f)
                {
                    PrimalHandRig.Pose.Lerp(poseR, rigR.FistPose, carryBlend, tmpA);
                    PrimalHandRig.Pose.Lerp(tmpA, tmpA, 0f, poseR);
                }
                rigR.ApplyFingers(poseR, tremble * 3f, 0f);
            }
            else if (legacyArm != null)
            {
                legacyArm.gameObject.SetActive(carryBlend < 0.5f && !spearFree);
            }

            // ---------------- sol el uygula
            if (rigL != null)
            {
                rigL.ArmScale = 1f + (lookArmS - 1f) * LookArmGrowL;   // kesimde CutLeftHand kendi olcegini koyar
                rigL.HandScale = 1f;
                Vector3 lw = vm.TransformPoint(gL.Pos + bobL + trem * 0.6f);
                Quaternion lr = rigL.PalmToHand(vm.TransformDirection(gL.Fingers), vm.TransformDirection(gL.Palm));
                rigL.PlaceHand(lw, lr);
                rigL.BendWrist(vm.TransformDirection(gL.Elbow), MaxWristBend);
                PrimalHandRig.Pose.Lerp(rigL.LooseFistPose, rigL.ReachPose, lReach, poseL);   // nisanda sol el acik, hedefi gosterir
                if (leftHold > 0f)
                {
                    // sol el sapta: sag elin hemen onunde, avuc alttan-iceri; birakirken / gelirken acilip avuc yonunde uzaklasir
                    Vector3 la = lAnchor.Aim.normalized;
                    Vector3 lpW = vm.TransformPoint(lAnchor.Pos + la * lAhead);
                    Vector3 lpalm = vm.TransformDirection(LeftHoldPalm.normalized);
                    Quaternion sr = rigL.GripRotation(vm.TransformDirection(la), lpalm, true);
                    float hs = Mathf.Clamp(LeftHoldScale, 0.6f, 1.2f);
                    rigL.HandScale = hs;
                    Vector3 sw = rigL.WristFor(lpW, sr);
                    PrimalHandRig.Pose holdPose = rigL.ScaledGrip(hs, LeftHoldThumbOpp, LeftHoldThumbSpread);   // PlaceHand'den once (cozum kemikleri sifirlar)
                    float lh = Smooth(leftHold);
                    rigL.HandScale = Mathf.Lerp(1f, hs, lh);
                    float away = Mathf.Sin(Mathf.Clamp01(lh) * Mathf.PI);
                    sw -= lpalm * 0.035f * (1f - lh);
                    Vector3 w2 = Vector3.Lerp(lw, sw, lh) - vm.up * (LeftReleaseDrop * away);
                    Quaternion r2 = Quaternion.Slerp(lr, sr, lh);
                    rigL.PlaceHand(w2, r2);
                    Vector3 lhElbow = vm.TransformDirection(Vector3.Slerp(gL.Elbow.normalized, LeftHoldElbow.normalized, lh));
                    float ldk = Mathf.Clamp01((lookArmS - 1f) / 0.55f);   // asagi bakis: on kol kameraya degil asagiya (kol sonu goruntuye girmez)
                    if (ldk > 0f) lhElbow = Vector3.Slerp(lhElbow, cam.transform.TransformDirection(LookDownElbow.normalized), ldk * LookDownElbowK);
                    rigL.BendWrist(lhElbow, Mathf.Lerp(MaxWristBend, LeftHoldBend + LookDownBendAdd * ldk, lh));
                    PrimalHandRig.Pose.Lerp(poseL, rigL.RelaxedPose, away * 0.6f, tmpA);
                    PrimalHandRig.Pose.Lerp(tmpA, rigL.OpenPose, away * LeftReleaseOpen, tmpB);
                    PrimalHandRig.Pose.Lerp(tmpB, holdPose, Smooth((lh - 0.75f) / 0.25f), poseL);   // round 15c2: saptan ayrilinca hemen gevsek yumruk
                    float lsq = squeeze * Smooth((lh - 0.7f) / 0.3f);
                    float lth = LeftHoldThumb * Smooth((lh - 0.55f) / 0.45f);
                    if (lth > 0f)
                    {
                        poseL.Curl[0] = Mathf.Lerp(poseL.Curl[0], 14f, lth);
                        poseL.Curl[1] = Mathf.Lerp(poseL.Curl[1], 6f, lth);
                        poseL.Curl[2] = Mathf.Lerp(poseL.Curl[2], 4f, lth);
                    }
                    for (int i = 0; i < 15; i++)
                    {
                        int j = i % 3;
                        poseL.Curl[i] += lsq * (i < 3 ? (j == 0 ? 0.35f : 0.15f) : (j == 0 ? 1f : (j == 1 ? 0.45f : 0.12f)));
                    }
                    float lad = LeftHoldAdduct * Smooth((lh - 0.55f) / 0.45f);
                    poseL.Spread[1] -= lad; poseL.Spread[3] -= lad * 0.7f; poseL.Spread[4] -= lad * 1.4f;
                    float lwk = Smooth((lh - 0.75f) / 0.25f);
                    for (int f = 1; f < 5; f++)
                    {
                        float stg = lwk * (1f + (f - 1) * LeftHoldWrapStagger);
                        poseL.Curl[f * 3] += LeftHoldMcp * stg;
                        poseL.Curl[f * 3 + 1] += LeftHoldWrapMid * stg;
                        poseL.Curl[f * 3 + 2] += LeftHoldWrapTip * stg;
                    }
                    float ltk = Smooth((lh - 0.8f) / 0.2f);   // round 15c2: basparmak yalniz tam kavramada uzanir (birakirken "isaret eden" basparmak olmaz)
                    poseL.Curl[1] += LeftHoldThumbBend * ltk; poseL.Curl[2] += LeftHoldThumbBend * 1.3f * ltk;
                }
                if (carryBlend > 0f)
                {
                    PrimalHandRig.Pose.Lerp(poseL, rigL.FistPose, carryBlend, tmpB);
                    PrimalHandRig.Pose.Lerp(tmpB, tmpB, 0f, poseL);
                }
                CutLeftHand(trem);
                rigL.ApplyFingers(poseL, tremble * 2f + (lReach > 0.9f && c > 0.98f ? 1.5f : 0f), 7.3f);
            }

            // sabit viewmodel FOV
            float vmFov = kit != null ? kit.ViewmodelFov : cam.fieldOfView;
            float fovK = VmFovK() + 0f * vmFov;   // cut15c hook: kesimde 1 (eller gercek boyda)
            Shader.SetGlobalFloat("_PrimalVMFovScale", rigR != null ? fovK : 0f);
        }

        static readonly int ShaftAId = Shader.PropertyToID("_PrimalShaftA"), ShaftAxisId = Shader.PropertyToID("_PrimalShaftAxis"), ShaftBendId = Shader.PropertyToID("_PrimalShaftBend");

        /// <summary>Sap esnemesi (yalniz gorsel, PrimalViewmodel.shader): tam gerilmede uc hafif asagi sarkar + titrer; saplamada yaylanir.</summary>
        void UpdateFlex(float tension, float sinceThrow, float dt, bool visible)
        {
            float target = -0.028f * tension + 0.01f * tension * Mathf.Sin(clock * 41f);
            float mt = clock - meleeStart - MWind;
            if (!meleeKnife && mt > 0f && mt < 0.45f) target += 0.05f * Mathf.Exp(-mt * 9f) * Mathf.Sin(mt * 55f);
            if (previewMode || dt <= 0f) { flexK = target; flexVel = 0f; }
            else flexK = Mathf.SmoothDamp(flexK, target, ref flexVel, 0.02f, 100f, dt);
            Shader.SetGlobalVector(ShaftAxisId, grip.forward);
            Shader.SetGlobalVector(ShaftBendId, grip.up);
            Vector3 g = grip.position;
            Shader.SetGlobalVector(ShaftAId, new Vector4(g.x, g.y, g.z, visible ? flexK : 0f));
        }

        float carryBlend, sprintK;
        float lookDownW, lookArmS = 1f;
        [Header("Asagi bakis (mizrak tutusu)")]
        [Tooltip("Bu egimden (derece) sonra eller bakisla birlikte inmez")] public float LookDownStart = 22f;
        [Tooltip("Egimin ellere yansimayan orani")] public float LookDownGain = 0.85f;
        public float LookDownMax = 46f;
        /// <summary>round 15c: cok asagi bakista sol on kolun yonu (kamera uzayi).</summary>
        [System.NonSerialized] public Vector3 LookDownElbow = new Vector3(0.3f, -1f, 0.4f);
        /// <summary>round 15c: asagi bakista sol on kolun uzama orani (1 = sag kol gibi). On kol esit olceklenir (kalinlasir):
        /// az tutulur, kol sonu yerine on kol yonu asagi cevrilir.</summary>
        [System.NonSerialized] public float LookArmGrowL = 0.4f, LookDownElbowK = 1f, LookDownBendAdd = 30f;
        [System.NonSerialized] public Vector3 NeckPivot = new Vector3(0f, -0.14f, -0.09f);
        /// <summary>Onizleme (editor): bas egimi.</summary>
        [System.NonSerialized] public float PreviewPitch;
        PalmT carryR;

        float CarryStrain()
        {
            if (carry == null || !carry.IsCarrying || carry.Carcass == null) return 0f;
            float ratio = carry.Carcass.Ratio;                 // guc / agirlik
            float load = Mathf.Clamp01(1f / Mathf.Max(0.01f, ratio));   // 1 = sinirda veya asiri
            return Mathf.Clamp01((load - 0.55f) / 0.45f) * 0.8f + (ratio < 1f ? 0.25f : 0f);
        }

        // ------------------------------------------------------------------ atis

        Vector3 SpawnPoint()
        {
            // cikis noktasi gorsel cekisten bagimsiz (eski omuz noktasi): atis yolu, hizi ve menzili degismesin
            if (aiming || charging)
            {
                Vector3 p = Vector3.Lerp(RaisedGrip.Pos, new Vector3(0.25f, -0.02f, 0.12f), Ease(charge));
                Vector3 a = Vector3.Slerp(RaisedGrip.Aim.normalized, new Vector3(-0.05f, 0.08f, 1f).normalized, Ease(charge));
                return vm.TransformPoint(p + a * GripOffset);
            }
            return heldSpear != null && heldSpear.gameObject.activeSelf ? heldSpear.position : grip.position;
        }

        /// <summary>Kamera merkezinden nisan noktasi; mizrak oraya dogru (yay ile) gider.</summary>
        Vector3 AimDirection(Vector3 from, float speed)
        {
            Ray r = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            Vector3 aim = r.origin + r.direction * 250f;
            RaycastHit h;
            if (Physics.Raycast(r, out h, 250f, PrimalLayers.SpearMask, QueryTriggerInteraction.Ignore)) aim = h.point;
            Vector3 d = (aim - from).normalized;
            // cok yakin hedefte el ofseti yuzunden sapmasin: kamera yonuyle karistir
            float near = Mathf.Clamp01(1f - Vector3.Distance(from, aim) / 6f);
            return Vector3.Slerp(d, r.direction, near).normalized;
        }

        Vector3 SafeSpawn()
        {
            Vector3 p = SpawnPoint();
            Vector3 o = cam.transform.position;
            // kamera ile el arasinda duvar varsa kameradan cik
            if (Physics.Linecast(o, p, PrimalLayers.SpearMask, QueryTriggerInteraction.Ignore)) p = o + cam.transform.forward * 0.3f;
            return p;
        }

        void Throw()
        {
            float c = Ease(charge);
            Vector3 from = SafeSpawn();
            releaseDraw = DrawCurve(charge);
            charging = false;
            aiming = false;
            throwQueued = false;
            charge = 0f;
            float speed = Mathf.Lerp(MinSpeed, MaxSpeed, c);

            Vector3 dir = AimDirection(from, speed);
            Vector3 v = dir * speed;
            if (player != null) v += Vector3.ProjectOnPlane(player.Velocity, Vector3.up) * 0.3f;

            if (SpearModel != null)
            {
                var go = Instantiate(SpearModel);
                go.name = "Spear (thrown)";
                foreach (var r in go.GetComponentsInChildren<Renderer>())
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                var sp = go.AddComponent<PrimalSpear>();
                sp.MaxSpeed = MaxSpeed;
                sp.Launch(from, v, transform, LineMaterial);
            }

            PrimalSfx.Play2D(PrimalSfx.Id.Whoosh, 0.35f + 0.45f * c, Mathf.Lerp(0.85f, 1.2f, c));
            PrimalFeel.Shake(0.08f + 0.12f * c);
            releaseCharge = c;
            thrownAt = clock;
            readyAt = clock + Reload;
            grabbedSound = false;
            flipK = 0f; flipDir = 0;   // yeni mizrak tasima tutusuyla gelir
        }

        void UpdateArc(float c)
        {
            if (arc == null) return;
            bool show = ShowArc && charging && c > 0.12f && LineMaterial != null;
            if (!show) { arc.positionCount = 0; return; }

            float speed = Mathf.Lerp(MinSpeed, MaxSpeed, c);
            Vector3 p = SpawnPoint();
            Vector3 v = AimDirection(p, speed) * speed;
            if (player != null) v += Vector3.ProjectOnPlane(player.Velocity, Vector3.up) * 0.3f;

            arc.positionCount = ArcPoints;
            float step = 0.045f;
            int count = ArcPoints;
            arc.SetPosition(0, p);
            for (int i = 1; i < ArcPoints; i++)
            {
                Vector3 v2 = v + Vector3.down * PrimalSpear.Gravity * step;
                v2 *= 1f - PrimalSpear.Drag * step;
                Vector3 np = p + (v + v2) * 0.5f * step;
                RaycastHit h;
                if (Physics.Linecast(p, np, out h, PrimalLayers.SpearMask, QueryTriggerInteraction.Ignore))
                {
                    arc.SetPosition(i, h.point);
                    count = i + 1;
                    break;
                }
                arc.SetPosition(i, np);
                p = np; v = v2;
            }
            arc.positionCount = count;
            float a = Mathf.InverseLerp(0.12f, 0.6f, c) * 0.4f;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(new Color(1f, 0.85f, 0.6f), 1) },
                      new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(a, 0.12f), new GradientAlphaKey(a * 0.8f, 0.7f), new GradientAlphaKey(0, 1) });
            arc.colorGradient = g;
        }

        // ------------------------------------------------------------------ editor onizlemesi

        /// <summary>Durum onizlemesi (editor, oynatmadan): state = idle | toss | raised | charge | full | release |
        /// follow | reload | carry | cut. t = durum icindeki an (0..1). Yalniz PrimalHandsSetup cagirir.</summary>
        public void PreviewPose(Camera camera, string state, float t)
        {
            previewMode = true;
            if (vm == null) BuildViewModel(camera);
            if (vm == null) return;
            clock = 100f;
            charging = false; aiming = false; charge = 0f; thrownAt = -100f; releaseCharge = 0f; releaseDraw = 1f;
            flipK = 0f; flipDir = 0; caughtAt = -100f; cutStart = -100f; cutStrokes = 0;
            knifeK = 0f; knifeTarget = 0f; knifeDir = 0; meleeStart = -100f;
            previewCarry = false; carryK = 0f; visK = 1f; grabbedSound = true;
            float c = 0f;
            switch (state)
            {
                case "toss": aiming = true; flipK = Mathf.Clamp(t, 0.001f, 0.999f); flipDir = 1; break;
                case "raised": aiming = true; flipK = 1f; caughtAt = clock - t * 0.2f; break;
                case "charge": aiming = true; flipK = 1f; charging = true; charge = t; c = Ease(charge); break;
                case "full": aiming = true; flipK = 1f; charging = true; charge = 1f; c = 1f; clock = 100f + t; break;
                case "release": releaseCharge = 1f; thrownAt = clock - Mathf.Lerp(0.02f, TRelease, t); break;
                case "follow": releaseCharge = 1f; thrownAt = clock - Mathf.Lerp(TRelease, TRiseStart, t); break;
                case "reload": releaseCharge = 1f; thrownAt = clock - Mathf.Lerp(TRiseStart, Reload, t); break;
                case "carry": previewCarry = true; previewCarryStrain = t; carryK = 1f; break;
                case "cut": cutStrokes = 1; cutStrokeTime = 0.42f; cutStart = clock - (0.06f + t * 0.42f); break;
                default: PreviewKnifeState(state, t); break;
            }
            Animate(c, 0f, 1f);
            // onizlemede sway/lag sifir
            vm.localPosition = new Vector3(0f, Mathf.Sin(clock * 1.35f) * 0.0035f, 0f);
            vm.localRotation = Quaternion.identity;
            Animate(c, 0f, 1f);
        }

        /// <summary>Onizleme bitince: viewmodel'i ve kamera FOV olcegini temizle.</summary>
        public void PreviewCleanup()
        {
            Shader.SetGlobalFloat("_PrimalVMFovScale", 0f);
            if (vm != null) DestroyImmediate(vm.gameObject);
            vm = null;
        }
    }
}
