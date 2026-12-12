using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Iskeletli yaratiklarin prosedurel animasyonu ve ragdoll'u. Blender hattindaki ortak kemik adlari:
    ///   Hips, Spine, Neck1, Neck2, Head, Jaw, Tail1..Tail4, Ear_L/R, Trunk1..Trunk3, Arm_L/R
    ///   Dort ayakli: UpperArm_X > Forearm_X > CannonF_X > HoofF_X  ve  Thigh_X > Shin_X > CannonB_X > HoofB_X
    ///   Iki ayakli (teropod, kus): yalnizca arka bacaklar (on bacak zincirleri yok) -> sira sira adim.
    /// Tum donusler yaratigin kendi eksenleri etrafinda uygulanir (kemik eksenlerinden bagimsiz).
    /// Canliyken kemiklerdeki Rigidbody'ler kinematiktir; olunce serbest birakilir (ragdoll).
    /// Ayak basma olayi: her bacagin adim evresi yere basma anina geldiginde OnFootContact, ayak kemiginin
    /// GERCEK taban noktasiyla (kemik kuyrugu, ayak bileginden kemik ekseni boyunca zemine) tetiklenir.
    /// Iz sistemi (PrimalTrailEmitter) bunu dinler; iskelet kapaliyken (uzak LOD) ayni yuruyus duzenini
    /// LegRestTip / LegPhaseOffset ile kendisi taklit eder.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public class PrimalCreatureRig : MonoBehaviour
    {
        public enum HeadPose { Neutral, Graze, Alert, Run, Threat, Attack, Stalk, Drink, Rest, Sleep, Watch }

        [Header("Yuruyus")]
        public float WalkSpeed = 1.4f;
        public float RunSpeed = 11f;
        public float WalkStride = 1.1f;
        public float RunStride = 3.2f;
        [Tooltip("Adim acisi (derece): yurume / kosu")]
        public Vector2 SwingAngle = new Vector2(20f, 40f);
        [Tooltip("Diz kirma acisi (derece): yurume / kosu")]
        public Vector2 FlexAngle = new Vector2(40f, 85f);
        [Tooltip("Otlarken boyun egilmesi (derece)")]
        public float GrazePitch = 78f;

        // yapay zeka her kare yazar
        [System.NonSerialized] public float Speed;
        [System.NonSerialized] public HeadPose Pose;
        [System.NonSerialized] public bool HasLook;
        [System.NonSerialized] public Vector3 LookTarget;
        [System.NonSerialized] public float SlopePitch;
        [System.NonSerialized] public int AttackStyle;
        /// <summary>Yatma hedefi 0 (ayakta) .. 1 (yere yatmis). Gecis yumusak: once on, sonra arka bacaklar katlanir; kalkarken tersi.</summary>
        [System.NonSerialized] public float Lie;
        /// <summary>ai: kirik bacaklar (bit0 on-sol, bit1 on-sag, bit2 arka-sol, bit3 arka-sag). Dort ayakli kirik bacagi havada tutar, iki ayakli seker.</summary>
        [System.NonSerialized] public int BrokenLegMask;
        float limpDip;
        bool Broken(Leg l) { return BrokenLegMask != 0 && (BrokenLegMask & (1 << ((l.Front ? 0 : 2) + (l.Left ? 0 : 1)))) != 0; }
        /// <summary>Su anki yatma miktari 0..1.</summary>
        public float LieAmount { get { return lieK; } }

        /// <summary>Ayak yere basti bilgisi.</summary>
        public struct FootContact
        {
            /// <summary>Ayak tabaninin ucu (dunya; parmak ucu, zeminde).</summary>
            public Vector3 Tip;
            /// <summary>Yaratigin gidis yonu (yatay, birim).</summary>
            public Vector3 Forward;
            public int Leg;
            public bool Front, Left, Running;
            /// <summary>Yaratigin hizi (m/s, olceksiz).</summary>
            public float Speed;
        }

        /// <summary>Her ayak yere bastiginda (iskelet etkinken).</summary>
        public event System.Action<FootContact> OnFootContact;

        public bool IsRagdoll { get; private set; }
        public bool IsBiped { get; private set; }
        public Transform HeadBone { get { return head; } }
        public Transform HipsBone { get { return hips.T; } }

        class Bone
        {
            public Transform T;
            public Quaternion Rest;
            public Bone(Transform t) { T = t; Rest = t ? t.localRotation : Quaternion.identity; }
            public bool Ok { get { return T != null; } }
            public void Set(params Quaternion[] worldRots)
            {
                if (T == null) return;
                Quaternion q = Quaternion.identity;
                foreach (var r in worldRots) q = r * q;
                // dunya uzayindaki ek donusu ebeveyn uzayina cevir, dinlenme pozunun onune uygula
                Quaternion pr = T.parent.rotation;
                T.localRotation = Quaternion.Inverse(pr) * q * pr * Rest;
            }
        }

        class Leg
        {
            public Bone Upper, Mid, Lower, Foot;
            public bool Front, Left;
            public float OffWalk, OffRun;
            public Vector3 TipLocal;      // ayak kemigi uzayinda taban ucu
            public Vector3 RestTipRoot;   // dinlenme pozunda yaratik koku uzayinda taban ucu
            public float PrevCos;
            public int LastFrame = -10;
            public float LastContact = -10f;
            public float HipLen = 1f;     // kalca (ust bacak kemigi) yuksekligi, kok uzayinda
            public bool Pending;          // ayak one basti, dayanma ortasi (en alt nokta) bekleniyor
            // ---- ayak kilidi / IK (yalniz yakin kademe)
            public float Reach = 0.3f;    // dayanmada kalcanin altindan one/arkaya en fazla uzanma (kok uzayi)
            public Vector3 BendRoot = Vector3.right;   // diz bukulme ekseni (kok uzayi, dinlenme pozu)
            public Quaternion FootRestRoot = Quaternion.identity;
            public float U, Cs;           // adim evresi (0 = yere basis) ve egri kosinusu
            public bool InStance, Locked, Stepping, Free;
            public float W;               // kilit agirligi 0..1
            public Vector3 Lock, LockN = Vector3.up;   // kilitli taban ucu (zeminde) ve zemin normali
            public Vector3 StepFrom, StepTo, StepN = Vector3.up;
            public float StepT, StepDur = 0.3f;
            public Vector3 FkTip; public Quaternion FkRot;
        }

        Bone hips, spine, neck1, neck2, headB, jaw, earL, earR, armL, armR;
        Bone[] tail, trunk;
        Transform head;
        Leg[] legs;
        Vector3 hipsRestLocal;
        float height = 1f;

        float phase;
        float neckPitch, headYaw, earPitch, tailLift, jawOpen;
        float flinch, flinchVel, dip, dipVel;
        float earTwitchAt, earTwitchSide, earTwitch;
        float seed;
        float crouchK;
        float attackStart = -10f, attackWind = 0.3f;
        float roarStart = -10f;
        float lieK, lieFront, lieHind, breathPh, lieRoll;
        bool snapLie;

        // uzak kademeden donunce (iskelet kapaliydi) yatan hayvan bir anda yatmis gorunsun, kalkis animasyonu oynamasin
        void OnEnable() { snapLie = true; }

        void Awake() { Init(); }

        /// <summary>Editor testleri: Awake calismayan (oyun disi) bir kopyayi kurar.</summary>
        public void EditorInit() { if (legs == null) Init(); }

        /// <summary>Editor testleri: bir kare animasyon (ayak basma olaylari dahil).</summary>
        public void EditorStep(float dt) { Tick(dt); }

        float clock;

        void Init()
        {
            hips = new Bone(Find("Hips"));
            spine = new Bone(Find("Spine"));
            neck1 = new Bone(Find("Neck1"));
            neck2 = new Bone(Find("Neck2"));
            headB = new Bone(Find("Head"));
            head = headB.T;
            jaw = new Bone(Find("Jaw"));
            earL = new Bone(Find("Ear_L"));
            earR = new Bone(Find("Ear_R"));
            armL = new Bone(Find("Arm_L"));
            armR = new Bone(Find("Arm_R"));
            tail = new[] { new Bone(Find("Tail1")), new Bone(Find("Tail2")), new Bone(Find("Tail3")), new Bone(Find("Tail4")) };
            trunk = new[] { new Bone(Find("Trunk1")), new Bone(Find("Trunk2")), new Bone(Find("Trunk3")) };

            var fl = MakeLeg("UpperArm_L", "Forearm_L", "CannonF_L", "HoofF_L", true, 0f, 0f);
            IsBiped = !fl.Upper.Ok;
            if (IsBiped)
            {
                legs = new[]
                {
                    MakeLeg("Thigh_L", "Shin_L", "CannonB_L", "HoofB_L", false, 0f, 0f),
                    MakeLeg("Thigh_R", "Shin_R", "CannonB_R", "HoofB_R", false, Mathf.PI, Mathf.PI),
                };
            }
            else
            {
                legs = new[]
                {
                    fl,
                    MakeLeg("UpperArm_R", "Forearm_R", "CannonF_R", "HoofF_R", true, Mathf.PI, 0.5f),
                    MakeLeg("Thigh_L", "Shin_L", "CannonB_L", "HoofB_L", false, Mathf.PI, Mathf.PI + 0.55f),
                    MakeLeg("Thigh_R", "Shin_R", "CannonB_R", "HoofB_R", false, 0f, Mathf.PI + 1.0f),
                };
            }
            foreach (var leg in legs) InitTip(leg);
            reachMin = float.MaxValue;
            foreach (var leg in legs) if (leg.Upper.Ok && leg.Foot.Ok) reachMin = Mathf.Min(reachMin, leg.Reach);
            if (reachMin == float.MaxValue) reachMin = 0.3f;
            if (hips.Ok)
            {
                hipsRestLocal = hips.T.localPosition;
                height = Mathf.Max(0.2f, transform.InverseTransformPoint(hips.T.position).y);
            }
            seed = Random.value * 50f;

            // kendi colliderlari birbirine carpmasin
            // (prefab varligi uzerinde cagrilirsa atla: Physics.IgnoreCollision yalniz sahnedeki colliderlarda gecerli)
            IgnoreSelf();
            foreach (var rb in GetComponentsInChildren<Rigidbody>())
            {
                rb.isKinematic = true;
                rb.interpolation = RigidbodyInterpolation.None;
            }
            // eklemsiz govde (kisa boyunlularda Neck1 govdesi yok -> Head eklemsiz kaliyordu): dinlenme pozunda bagla
            if (gameObject.scene.IsValid()) EnsureJoints();
            InitMuzzle();
            var anim = GetComponentInChildren<Animator>();
            if (anim) anim.enabled = false;
            // iz birakici: her yaratik kendi izini ve (yaraliyken) kan izini birakir
            if (Application.isPlaying && GetComponent<PrimalTrailEmitter>() == null) gameObject.AddComponent<PrimalTrailEmitter>();
        }

        /// <summary>
        /// Olumde: basin govde carpistiricisinin disinda kalan uclari (dis / boynuz / hortum kokleri, burun) icin bas govdesine
        /// kucuk kureler eklenir; yoksa les basi yere yatinca uzun disler zemine gomulur (mamut: dis ucu yerden cikiyordu).
        /// </summary>
        bool tipsAdded;
        void AddHeadTipColliders()
        {
            if (head == null) return;
            var rb = head.GetComponent<Rigidbody>();
            if (rb == null || tipsAdded) return;
            tipsAdded = true;
            var hc = head.GetComponents<Collider>();
            var smr = GetComponentInChildren<SkinnedMeshRenderer>();
            if (hc.Length == 0 || smr == null || smr.sharedMesh == null || !smr.sharedMesh.isReadable) return;
            int hi = System.Array.IndexOf(smr.bones, head);
            if (hi < 0) return;
            Physics.SyncTransforms();
            float sc = Mathf.Max(1e-3f, Mathf.Abs(head.lossyScale.x));
            float r = Mathf.Clamp(0.035f * height * Mathf.Abs(transform.lossyScale.y), 0.05f, 0.22f);
            // basa bagli koseler (bas kemigi uzayinda), bastan uzak olandan yakina: dis / boynuz boyunca kureler
            var mesh = smr.sharedMesh; var bw = mesh.boneWeights; var vv = mesh.vertices; var bp = mesh.bindposes[hi];
            var cand = new System.Collections.Generic.List<Vector3>();
            for (int i = 0; i < vv.Length; i += 2)
                if (bw[i].boneIndex0 == hi && bw[i].weight0 > 0.6f) cand.Add(bp.MultiplyPoint3x4(vv[i]));
            cand.Sort((a, b) => b.sqrMagnitude.CompareTo(a.sqrMagnitude));
            var added = new System.Collections.Generic.List<Vector3>();
            for (int k = 0; k < cand.Count && added.Count < 16; k++)
            {
                Vector3 w = head.TransformPoint(cand[k]);
                bool covered = false;
                foreach (var c in hc) if (c != null && !c.isTrigger && (c.ClosestPoint(w) - w).sqrMagnitude < r * r * 4f) { covered = true; break; }
                foreach (var a in added) if ((a - w).sqrMagnitude < r * r * 4f) { covered = true; break; }
                if (covered) continue;
                added.Add(w);
                var s = head.gameObject.AddComponent<SphereCollider>();
                s.center = head.InverseTransformPoint(w - (w - head.position).normalized * r);
                s.radius = r / sc;
                s.sharedMaterial = hc[0].sharedMaterial;
            }
        }

        void IgnoreSelf()
        {
            var cols = gameObject.scene.IsValid() ? GetComponentsInChildren<Collider>() : new Collider[0];
            for (int i = 0; i < cols.Length; i++)
                for (int j = i + 1; j < cols.Length; j++)
                    Physics.IgnoreCollision(cols[i], cols[j], true);
        }

        /// <summary>
        /// Ragdoll kurucusu (PrimalHuntSetup) bazi turlerde ebeveyn govdesi olmayan bir govdeyi eklemsiz birakiyordu (kisa boyunlu
        /// Entelodon / Yunlu Gergedan / Magara Ayisi / Mamut: Neck1'de govde yok -> Head serbest). Olunce bas tek basina yuvarlanip
        /// boyun derisini "sumuk gibi" geriyordu. Kok (Hips) disindaki her eklemsiz govde en yakin ata govdesine, DINLENME
        /// pozunda (Awake), kurucunun bas eklemi sinirlariyla baglanir. Eklenen sayi doner.
        /// </summary>
        public int EnsureJoints()
        {
            if (!hips.Ok) return 0;
            int n = 0;
            float size = 1f;
            var smr = GetComponentInChildren<SkinnedMeshRenderer>();
            if (smr != null && smr.sharedMesh != null) size = smr.sharedMesh.bounds.size.magnitude * Mathf.Abs(transform.lossyScale.y);
            foreach (var rb in GetComponentsInChildren<Rigidbody>(true))
            {
                var t = rb.transform;
                if (t == hips.T || !t.IsChildOf(hips.T) || rb.GetComponent<Joint>() != null) continue;
                if (rb.GetComponent<PrimalHitZone>() == null) continue;   // saplanmis mizrak vb. iskelet disi govde degil
                Rigidbody parent = null;
                for (var p = t.parent; p != null && parent == null; p = p.parent) parent = p.GetComponent<Rigidbody>();
                if (parent == null) continue;
                bool isHead = t == head;
                var j = rb.gameObject.AddComponent<CharacterJoint>();
                j.autoConfigureConnectedAnchor = true;
                j.connectedBody = parent;
                j.anchor = Vector3.zero;
                j.axis = t.InverseTransformDirection(transform.right);
                j.swingAxis = t.InverseTransformDirection(transform.forward);
                j.lowTwistLimit = new SoftJointLimit { limit = isHead ? -40f : -25f };
                j.highTwistLimit = new SoftJointLimit { limit = isHead ? 40f : 25f };
                j.swing1Limit = new SoftJointLimit { limit = 30f };
                j.swing2Limit = new SoftJointLimit { limit = 20f };
                j.enableProjection = true;
                j.projectionDistance = 0.02f * size;
                j.projectionAngle = 8f;
                j.enablePreprocessing = false;
                n++;
            }
            return n;
        }

        // ------------------------------------------------------------ agiz / burun ucu (bas zemine girmesin, icerken suya degsin)

        class MuzzleData { public Vector3[] Pts; public bool[] Jaw; }
        static readonly System.Collections.Generic.Dictionary<Mesh, MuzzleData> muzzleCache = new System.Collections.Generic.Dictionary<Mesh, MuzzleData>();
        MuzzleData mz;
        float mzFix, mzGroundY, mzSurfY, mzGroundAt = -10f;
        bool mzGroundOk;
        /// <summary>Son karedeki en alt bas noktasinin zemine (icerken su yuzeyine) gore yuksekligi (m; negatif = icinde). Olcum.</summary>
        public float MuzzleClearance { get; private set; }
        /// <summary>Son karedeki en alt bas noktasi (dunya).</summary>
        public Vector3 MuzzleLow { get; private set; }
        /// <summary>Kalca cokmesi (m, ayak IK).</summary>
        public float PelvisDrop { get { return pelvisDrop * ikK; } }

        static readonly Vector3[] mzDirs = BuildDirs();
        static Vector3[] BuildDirs()
        {
            var l = new System.Collections.Generic.List<Vector3>();
            for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) for (int z = -1; z <= 1; z++)
                    if (x != 0 || y != 0 || z != 0) l.Add(new Vector3(x, y, z).normalized);
            return l.ToArray();
        }

        /// <summary>Bas / cene kemigine bagli kose noktalarindan 26 yonde en uctakiler (bas kemigi uzayinda, olcuye bagli degil).</summary>
        void InitMuzzle()
        {
            mz = null;
            if (head == null) return;
            var smr = GetComponentInChildren<SkinnedMeshRenderer>();
            if (smr == null || smr.sharedMesh == null) return;
            var mesh = smr.sharedMesh;
            if (muzzleCache.TryGetValue(mesh, out mz)) { if (mz == null) return; }
            else
            {
                if (!mesh.isReadable) { muzzleCache[mesh] = null; return; }
                var bones = smr.bones;
                int hi = System.Array.IndexOf(bones, head), ji = jaw.Ok ? System.Array.IndexOf(bones, jaw.T) : -1;
                if (hi < 0) { muzzleCache[mesh] = null; return; }
                var bp = mesh.bindposes;
                var v = mesh.vertices;
                var w = mesh.boneWeights;
                var best = new Vector3[mzDirs.Length];
                var bestJ = new bool[mzDirs.Length];
                var bestD = new float[mzDirs.Length];
                for (int k = 0; k < bestD.Length; k++) bestD[k] = float.MinValue;
                bool any = false;
                Matrix4x4 jawToHead = ji >= 0 ? bp[hi] * bp[ji].inverse : Matrix4x4.identity;
                for (int i = 0; i < v.Length && i < w.Length; i++)
                {
                    int b = w[i].boneIndex0;
                    if (w[i].weight0 < 0.5f || (b != hi && b != ji)) continue;
                    Vector3 lp = bp[b].MultiplyPoint3x4(v[i]);
                    // cene noktasi: yon secimi bas kemigi uzayinda (dinlenme); calisirken cene kemigiyle izlenir
                    Vector3 hp = b == hi ? lp : jawToHead.MultiplyPoint3x4(lp);
                    any = true;
                    for (int k = 0; k < mzDirs.Length; k++)
                    {
                        float d = Vector3.Dot(hp, mzDirs[k]);
                        if (d > bestD[k]) { bestD[k] = d; best[k] = lp; bestJ[k] = b != hi; }
                    }
                }
                mz = any ? new MuzzleData { Pts = best, Jaw = bestJ } : null;
                muzzleCache[mesh] = mz;
            }
        }

        /// <summary>
        /// Bas zemine gomulmesin; otlarken burun zemine, icerken su yuzeyine degsin. Bir kare gecikmeli duzeltme: en alt bas
        /// noktasinin hedefe uzakligi boyun egimine (derece) cevrilir, sonraki karede boyuna eklenir.
        /// </summary>
        void MuzzlePass(float dt, bool graze, float s)
        {
            if (mz == null || head == null) { mzFix = Mathf.MoveTowards(mzFix, 0f, 60f * dt); return; }
            float low = float.MaxValue; Vector3 lp = head.position;
            for (int k = 0; k < mz.Pts.Length; k++)
            {
                Vector3 p = mz.Jaw[k] && jaw.Ok ? jaw.T.TransformPoint(mz.Pts[k]) : head.TransformPoint(mz.Pts[k]);
                if (p.y < low) { low = p.y; lp = p; }
            }
            MuzzleLow = lp;
            float hW = height * Mathf.Abs(transform.lossyScale.y);
            bool drink = Pose == HeadPose.Drink;
            // zemin (icerken su yuzeyi) ~4 Hz isin; arada onbellek
            if (Time.time >= mzGroundAt || !Application.isPlaying)
            {
                mzGroundAt = Time.time + 0.22f + (seed % 1f) * 0.08f;
                Vector3 hp, n;
                mzGroundOk = GroundAt(lp, hW + 0.5f, out hp, out n);
                mzGroundY = hp.y;
                mzSurfY = mzGroundY;
                if (drink && Application.isPlaying)
                {
                    float dep = PrimalEcology.WaterDepth(lp, false);
                    if (dep > 0f && dep < 5f) mzSurfY = mzGroundY + dep;
                }
            }
            float tgt = drink ? mzSurfY - 0.02f * hW : mzGroundY + (graze ? 0.015f : 0.03f) * hW;
            float err = low - tgt;                                  // + : yukarida
            MuzzleClearance = low - (drink ? mzSurfY : mzGroundY);
            Vector3 pivot = neck1.Ok ? neck1.T.position : head.position;
            Vector3 arm = lp - pivot; arm.y = 0f;
            float lever = Mathf.Max(0.15f * hW, arm.magnitude);
            float dAng = Mathf.Atan2(err, lever) * Mathf.Rad2Deg;
            float k1 = 1f - Mathf.Exp(-12f * dt);
            if (graze && mzGroundOk && lieK < 0.3f)
            {
                // ulas: en fazla +48 derece daha egil (toplam boyun egimi ~128 dereceyi gecmesin), ya da kaldir
                // (bugs r12: uzun bacakli turler 22 dereceyle 0.4-1 m havada kaliyordu: icerken burun suya degmiyordu)
                float hiLim = Mathf.Clamp(128f - neckPitch, 0f, 48f);
                mzFix = Mathf.Clamp(mzFix + dAng * k1, -45f, hiLim);
            }
            else if (err < 0f) mzFix = Mathf.Clamp(mzFix + dAng * k1, -45f, 0f);   // gomulme: kaldir
            else mzFix = Mathf.MoveTowards(mzFix, Mathf.Min(0f, mzFix + dAng), 40f * dt);
        }

        /// <summary>
        /// Taban ucu: Blender ayak kemigi (HoofX) ayak bileginden (bas) zemindeki uca (kuyruk) uzanir; FBX'te uc kemigi yok,
        /// ama kemigin yerel +Y ekseni kemik boyuncadir. Dinlenme pozunda bastan +Y boyunca kok uzayinda y=0'a (zemin) inilir.
        /// </summary>
        void InitTip(Leg leg)
        {
            var foot = leg.Foot.T;
            if (foot == null) { leg.RestTipRoot = Vector3.zero; return; }
            Vector3 head = transform.InverseTransformPoint(foot.position);
            Vector3 ax = transform.InverseTransformDirection(foot.up).normalized;
            Vector3 tip;
            if (ax.y < -0.1f && head.y > 0f) tip = head + ax * Mathf.Min(head.y / -ax.y, head.y * 6f + 0.05f);
            else tip = new Vector3(head.x, 0f, head.z);
            tip.y = 0f;
            leg.RestTipRoot = tip;
            if (leg.Upper.Ok) leg.HipLen = Mathf.Max(0.15f, transform.InverseTransformPoint(leg.Upper.T.position).y);
            leg.TipLocal = foot.InverseTransformPoint(transform.TransformPoint(tip));
            leg.FootRestRoot = Quaternion.Inverse(transform.rotation) * foot.rotation;
            if (leg.Upper.Ok && leg.Mid.Ok)
            {
                // IK geometrisi: kalca -> diz (Mid) -> bilek (ayak kemigi basi); diz ile bilek arasi katidir
                Vector3 h = transform.InverseTransformPoint(leg.Upper.T.position), m = transform.InverseTransformPoint(leg.Mid.T.position);
                Vector3 n = Vector3.Cross(h - m, head - m);
                leg.BendRoot = n.sqrMagnitude > 1e-8f ? n.normalized : Vector3.right;
                float L = (m - h).magnitude + (head - m).magnitude;
                // dayanma: kalca en fazla ~%9 coker, bacak %97'ye kadar gerilir -> one/arkaya uzanma payi
                float dv = Mathf.Max(0.05f, h.y - head.y - 0.09f * leg.HipLen);
                leg.Reach = Mathf.Sqrt(Mathf.Max(0.04f * L * L, 0.97f * 0.97f * L * L - dv * dv));
            }
        }

        // ---- yuruyus duzeni (iz sistemi icin) ----
        public int LegCount { get { return legs != null ? legs.Length : 0; } }
        public bool LegOk(int i) { return legs[i].Upper.Ok && legs[i].Foot.Ok; }
        public bool LegFront(int i) { return legs[i].Front; }
        public bool LegLeft(int i) { return legs[i].Left; }
        /// <summary>Dinlenme pozunda taban ucu, yaratik koku uzayinda (olceksiz).</summary>
        public Vector3 LegRestTip(int i) { return legs[i].RestTipRoot; }
        /// <summary>Bacagin adim evresi kaymasi (radyan); runK 0 yurume, 1 kosu.</summary>
        public float LegPhaseOffset(int i, float runK) { return Mathf.Lerp(legs[i].OffWalk, legs[i].OffRun, runK); }
        /// <summary>Su anki taban ucu (dunya).</summary>
        public Vector3 LegTipWorld(int i) { var f = legs[i].Foot.T; return f != null ? f.TransformPoint(legs[i].TipLocal) : transform.TransformPoint(legs[i].RestTipRoot); }
        /// <summary>Ayak yere kilitli mi (dayanma, tam agirlik; olcum / testler icin).</summary>
        public bool LegPlanted(int i) { return legs[i].Locked && legs[i].W * ikK > 0.98f && (legs[i].InStance || idle); }
        /// <summary>Ayak kilidinin dunya noktasi.</summary>
        public Vector3 LegLock(int i) { return legs[i].Lock; }

        /// <summary>Ayak kilidi + IK (yalniz yakin kademede acik; PrimalPrey her kare yazar).</summary>
        [System.NonSerialized] public bool FootIK = true;
        float ikK, pelvisDrop, reachMin = 0.3f, duty = 0.6f, curStride = 1f;
        bool idle = true;
        float lieSide, lieSideT, lieSideAt;

        Leg MakeLeg(string a, string b, string c, string d, bool front, float offWalk, float offRun)
        {
            return new Leg { Upper = new Bone(Find(a)), Mid = new Bone(Find(b)), Lower = new Bone(Find(c)), Foot = new Bone(Find(d)), Front = front, Left = d.EndsWith("_L"), OffWalk = offWalk, OffRun = offRun };
        }

        Transform Find(string n) { return FindDeep(transform, n); }

        static Transform FindDeep(Transform t, string n)
        {
            if (t.name == n) return t;
            foreach (Transform c in t)
            {
                var r = FindDeep(c, n);
                if (r != null) return r;
            }
            return null;
        }

        /// <summary>Vurulma tepkisi: yana sarsilma + cokme.</summary>
        public void Flinch(Vector3 worldDir, float strength = 1f)
        {
            float side = Vector3.Dot(worldDir, transform.right) >= 0 ? -1f : 1f;
            flinchVel += side * 300f * strength;
            dipVel -= 1.6f * strength;
        }

        /// <summary>Saldiri animasyonu (hazirlik suresi wind, sonra darbe).</summary>
        public void Attack(float wind)
        {
            attackStart = Time.time;
            attackWind = Mathf.Max(0.1f, wind);
        }

        /// <summary>Kukreme / bogurme: bas kalkar, cene acilir.</summary>
        public void Roar() { roarStart = Time.time; }

        /// <summary>Gelen mizraktan basini yana ceker (side: +1 saga, -1 sola).</summary>
        public void HeadDodge(float side) { dodgeStart = Time.time; dodgeSide = Mathf.Sign(side); }

        /// <summary>Sicrama: 0..1 (havada). Govde one uzanir, bacaklar toplanir.</summary>
        [System.NonSerialized] public float Leap;
        float dodgeStart = -10f, dodgeSide = 1f;

        void LateUpdate() { Tick(Time.deltaTime); }

        void Tick(float dt)
        {
            if (IsRagdoll || !hips.Ok) return;
            if (dt <= 0f) return;
            clock += dt;

            Vector3 R = transform.right, U = transform.up, F = transform.forward;
            float s = height;

            float walkK = Mathf.Clamp01(Speed / Mathf.Max(0.01f, WalkSpeed));
            float runK = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(WalkSpeed * 1.3f, RunSpeed * 0.6f, Speed));
            // yavaslarken adim kisalir (ayni adim uzunluguyla agir cekim bacak gorunmesin)
            float stride = Mathf.Lerp(WalkStride, RunStride, runK) * Mathf.Lerp(0.5f, 1f, walkK);
            curStride = stride;
            phase += Speed / Mathf.Max(0.1f, stride) * Mathf.PI * 2f * dt;
            // dayanma orani (duty): bacak boyuna gore; dayanmada govdenin aldigi yol (duty * adim) bacagin
            // one-arkaya uzanabildigi kadar olur -> kilitli ayak gerilmeden / kaymadan tasinir. Kosuda kisa dayanma + ucus.
            float dutyT = Mathf.Clamp(2f * reachMin / Mathf.Max(0.05f, stride), 0.2f, Mathf.Lerp(0.66f, 0.5f, runK));
            duty = Mathf.Lerp(duty, dutyT, 1f - Mathf.Exp(-5f * dt));

            // yaylar
            for (float rem = Mathf.Min(dt, 1f); rem > 1e-6f; rem -= 0.016f) { float hh = Mathf.Min(rem, 0.016f); flinchVel += (-flinch * 170f - flinchVel * 10f) * hh; flinch += flinchVel * hh; dipVel += (-dip * 200f - dipVel * 12f) * hh; dip += dipVel * hh; }   // creature c15: alt adim (x8/x16 zamanda patlamasin)
            if (!(Mathf.Abs(flinch) + Mathf.Abs(flinchVel) + Mathf.Abs(dip) + Mathf.Abs(dipVel) < 1e5f)) flinch = flinchVel = dip = dipVel = 0f;   // creature c15: NaN/sonsuz kalici olmasin

            // saldiri / kukreme egrileri
            float at = Time.time - attackStart;
            float atEnd = attackWind + 0.45f;
            float windK = at < attackWind ? Mathf.SmoothStep(0f, 1f, at / attackWind) : 0f;
            float hitK = at >= attackWind && at < atEnd ? Mathf.Sin(Mathf.Clamp01((at - attackWind) / 0.45f) * Mathf.PI) : 0f;
            float rt = Time.time - roarStart;
            float roarK = rt < 1.3f ? Mathf.Sin(Mathf.Clamp01(rt / 1.3f) * Mathf.PI) : 0f;
            int st = AttackStyle;

            // ---- govde
            float bob, rock, sway = 0f;
            if (IsBiped)
            {
                bob = Mathf.Abs(Mathf.Sin(phase)) * (0.03f * walkK + 0.06f * runK) - 0.02f * walkK;
                rock = 0f;
                sway = Mathf.Sin(phase) * (4f * walkK + 2f * runK);
            }
            else
            {
                bob = Mathf.Sin(phase * 2f) * 0.018f * walkK * (1f - runK) + Mathf.Sin(phase) * 0.075f * runK;
                rock = Mathf.Cos(phase) * 7f * runK;
            }
            // ---- yatma / kalkma (on bacaklar once diz cokter, arka sonra; kalkarken arka once)
            float lieT = Mathf.Clamp01(Lie);
            if (Speed > WalkSpeed * 0.3f) lieT = 0f;
            if (snapLie) { lieK = lieT; lieFront = lieT; lieHind = lieT; snapLie = false; }
            bool rising = lieT < lieK;
            lieK = Mathf.MoveTowards(lieK, lieT, (rising ? (Speed > 0.5f ? 2.6f : 0.9f) : 0.55f) * dt);
            float lf = IsBiped ? lieK : Mathf.SmoothStep(0f, 1f, rising ? Mathf.InverseLerp(0.35f, 1f, lieK) : Mathf.InverseLerp(0f, 0.6f, lieK));
            float lh = IsBiped ? lieK : Mathf.SmoothStep(0f, 1f, rising ? Mathf.InverseLerp(0f, 0.65f, lieK) : Mathf.InverseLerp(0.4f, 1f, lieK));
            lieFront = lf; lieHind = lh;
            float lieS = (lf + lh) * 0.5f;
            bool sleeping = Pose == HeadPose.Sleep, resting = Pose == HeadPose.Rest;
            // nefes: uyurken yavas ve derin, dinlenirken orta
            breathPh += dt * Mathf.PI * 2f * (sleeping ? 0.2f : (resting ? 0.32f : 0.45f));
            float breath = Mathf.Sin(breathPh) * (sleeping ? 1f : (resting ? 0.7f : 0.35f));
            // yan egim: yatan govde yamaca yaslanir (yokus tarafi govdeye girmesin); seyrek iki isin
            if (lieK > 0.01f && Time.realtimeSinceStartup > lieSideAt)
            {
                lieSideAt = Time.realtimeSinceStartup + 0.6f;
                float wS = Mathf.Max(0.25f, height * Mathf.Abs(transform.lossyScale.y) * 0.45f);
                Vector3 pL, pR, nn;
                GroundAt(transform.position - R * wS, height * 1.5f + 0.5f, out pL, out nn);
                GroundAt(transform.position + R * wS, height * 1.5f + 0.5f, out pR, out nn);
                lieSideT = Mathf.Clamp(Mathf.Atan2(pR.y - pL.y, 2f * wS) * Mathf.Rad2Deg, -25f, 25f);
            }
            else if (lieK <= 0.01f) lieSideT = 0f;
            lieSide = Mathf.Lerp(lieSide, lieSideT, 1f - Mathf.Exp(-3f * dt));
            lieRoll = Mathf.Lerp(lieRoll, lieS * ((seed > 25f ? 7f : -7f) + lieSide), 1f - Mathf.Exp(-2f * dt));
            float lieDrop = lieS * (IsBiped ? 0.58f : 0.56f) - breath * 0.006f;
            float liePitch = IsBiped ? lieS * 6f : (lf - lh) * 16f + lieS * 7f;

            bool graze = Pose == HeadPose.Graze || Pose == HeadPose.Drink;
            float lean = graze ? (IsBiped ? (Pose == HeadPose.Drink ? 22f : 12f) : (Pose == HeadPose.Drink ? 8f : 5f)) : 0f;
            // ezme (3): on taraf kalkar ve yere carpar; boynuz (0): darbe aninda one yuklenir
            float rear = st == 3 ? (-22f * windK + 10f * hitK) : 0f;
            float lunge = st == 0 ? (-4f * windK + 8f * hitK) : (st == 1 ? 6f * hitK : 0f);
            float twist = st == 2 ? (-14f * windK + 22f * hitK) : 0f;
            float crouch = Pose == HeadPose.Stalk ? 0.09f : 0f;
            crouchK = Mathf.Lerp(crouchK, crouch, 1f - Mathf.Exp(-6f * dt));
            float leapK = Mathf.Clamp01(Leap);
            lunge += -10f * Mathf.Sin(leapK * Mathf.PI) + 6f * (leapK > 0.6f ? 1f : 0f) * (leapK - 0.6f) * 2.5f;
            hips.T.localPosition = hipsRestLocal + hips.T.parent.InverseTransformVector(U * ((bob + dip * 0.08f - crouchK - lieDrop) * s));
            hips.Set(Quaternion.AngleAxis(SlopePitch + rock + lean + rear + lunge + liePitch, R), Quaternion.AngleAxis(flinch + sway * 0.5f + lieRoll, F), Quaternion.AngleAxis(twist, U));
            spine.Set(Quaternion.AngleAxis(-rock * 0.6f + rear * 0.3f - breath * 1.4f, R), Quaternion.AngleAxis(-flinch * 0.4f - lieRoll * 0.4f, F), Quaternion.AngleAxis(twist * 0.6f, U));

            // ---- boyun / bas
            float targetPitch;
            switch (Pose)
            {
                case HeadPose.Graze: targetPitch = GrazePitch + Mathf.Sin(Time.time * 2.7f + seed) * 5f; break;
                // icme: boyun suya kadar iner, ara sira yudum (kucuk inip kalkma)
                case HeadPose.Drink: targetPitch = GrazePitch + 8f + Mathf.Max(0f, Mathf.Sin(Time.time * 1.9f + seed)) * 6f - liePitch; break;
                // dinlenme: ayaktaysa bas yarim egik (uyuklama), yatiyorsa bas dik, gevis / etrafa bakinma
                case HeadPose.Rest: targetPitch = Mathf.Lerp(24f + Mathf.Sin(Time.time * 0.23f + seed) * 6f, 6f + Mathf.Sin(Time.time * 0.31f + seed) * 5f, lieS) - liePitch; break;
                // uyku: bas yere / ayaklarin ustune birakilir, nefesle hafif oynar
                case HeadPose.Sleep: targetPitch = Mathf.Lerp(30f, IsBiped ? 28f : 40f, lieS) + breath * 2f - liePitch; break;
                // nobetci: bas yukarda, ufku tarar
                case HeadPose.Watch: targetPitch = -14f + Mathf.Sin(Time.time * 0.5f + seed) * 3f; break;
                case HeadPose.Alert: targetPitch = -22f; break;
                case HeadPose.Run: targetPitch = (IsBiped ? 8f : 14f) + Mathf.Cos(phase) * 6f; break;
                case HeadPose.Threat: targetPitch = st == 0 ? 32f + Mathf.Sin(Time.time * 9f) * 4f : (st == 1 ? 10f + Mathf.Sin(Time.time * 3.1f + seed) * 4f : -20f); break;
                case HeadPose.Stalk: targetPitch = 16f + Mathf.Sin(Time.time * 1.7f + seed) * 3f; break;
                case HeadPose.Attack:
                    if (st == 0) targetPitch = 38f * windK - 28f * hitK;        // boynuzla asagidan yukari
                    else if (st == 1) targetPitch = -18f * windK + 30f * hitK;  // isirik: geri cek, ileri at
                    else targetPitch = -10f;
                    break;
                default: targetPitch = 4f + Mathf.Sin(phase * 2f) * 3f * walkK; break;
            }
            targetPitch -= roarK * 25f;
            float targetYaw = 0f;
            if (HasLook && head != null)
            {
                Vector3 l = transform.InverseTransformPoint(LookTarget);
                targetYaw = Mathf.Clamp(Mathf.Atan2(l.x, l.z) * Mathf.Rad2Deg, -70f, 70f);
            }
            float k = 1f - Mathf.Exp(-(Pose == HeadPose.Alert || Pose == HeadPose.Attack ? 12f : (sleeping ? 1.2f : 3.5f)) * dt);
            neckPitch = Mathf.Lerp(neckPitch, targetPitch, k);
            headYaw = Mathf.Lerp(headYaw, targetYaw, k);
            // kafa kacirma: hizli yana cekis, yavas geri donus
            float dtd = Time.time - dodgeStart;
            float dodge = dtd < 0.7f ? (dtd < 0.1f ? dtd / 0.1f : Mathf.Exp(-(dtd - 0.1f) * 5f)) * 62f * dodgeSide : 0f;
            // mzFix: bas zemine girmesin / burun zemine-suya degsin (MuzzlePass, bir kare gecikmeli); boyun govdesi yoksa bas alir
            float mzN1 = neck1.Ok ? 0.55f : 0f, mzN2 = neck2.Ok ? 0.3f : 0f, mzH = 1f - mzN1 - mzN2;
            neck1.Set(Quaternion.AngleAxis(neckPitch * 0.45f + mzFix * mzN1 - Mathf.Abs(dodge) * 0.15f, R), Quaternion.AngleAxis(headYaw * 0.35f + dodge * 0.45f, U), Quaternion.AngleAxis(-dodge * 0.25f, F));
            neck2.Set(Quaternion.AngleAxis(neckPitch * 0.35f + mzFix * mzN2, R), Quaternion.AngleAxis(headYaw * 0.35f + dodge * 0.35f, U));
            headB.Set(Quaternion.AngleAxis(neckPitch * 0.2f + mzFix * mzH - (Pose == HeadPose.Alert ? 8f : 0f), R), Quaternion.AngleAxis(headYaw * 0.3f + dodge * 0.2f, U));

            // ---- cene
            float jt = 0f;
            if (Pose == HeadPose.Threat && st == 1) jt = 0.55f + 0.35f * Mathf.Sin(Time.time * 6f);
            if (Pose == HeadPose.Stalk) jt = 0.15f;
            if (leapK > 0.05f && st == 1) jt = Mathf.Max(jt, 0.9f * Mathf.Sin(leapK * Mathf.PI * 0.9f));
            if (Pose == HeadPose.Attack && st == 1) jt = windK * (1f - hitK);
            if (graze) jt = Mathf.Max(0f, Mathf.Sin(Time.time * (Pose == HeadPose.Drink ? 7f : 5f) + seed)) * (Pose == HeadPose.Drink ? 0.15f : 0.25f);
            if (resting && lieS > 0.5f) jt = Mathf.Max(0f, Mathf.Sin(Time.time * 3.4f + seed)) * 0.12f;   // gevis
            jt = Mathf.Max(jt, roarK);
            jawOpen = Mathf.Lerp(jawOpen, jt, 1f - Mathf.Exp(-18f * dt));
            jaw.Set(Quaternion.AngleAxis(jawOpen * 32f, R));

            // ---- hortum
            if (trunk[0].Ok)
            {
                float tw = Mathf.Sin(Time.time * 1.3f + seed);
                float curl = graze ? 35f : (Pose == HeadPose.Threat || roarK > 0.1f ? -55f * Mathf.Max(roarK, 0.6f) : 8f);
                for (int i = 0; i < trunk.Length; i++)
                    trunk[i].Set(Quaternion.AngleAxis(curl * (0.5f + i * 0.35f) + Mathf.Sin(Time.time * 2f + i + seed) * 6f, R), Quaternion.AngleAxis(tw * 10f * (i + 1), U));
            }

            // ---- kulaklar: tetikte one diker, ara sira seyirir; tehditte acilir
            float ep = Pose == HeadPose.Alert || Pose == HeadPose.Watch ? -25f : (Pose == HeadPose.Run ? 30f : (Pose == HeadPose.Threat ? -40f : (sleeping ? 28f : (resting ? 12f : 0f))));
            earPitch = Mathf.Lerp(earPitch, ep, 1f - Mathf.Exp(-10f * dt));
            if (Time.time > earTwitchAt)
            {
                earTwitchAt = Time.time + Random.Range(1.5f, 5f) * (sleeping ? 3f : 1f);
                earTwitchSide = Random.value < 0.5f ? -1f : 1f;
                earTwitch = 1f;
            }
            earTwitch = Mathf.Max(0f, earTwitch - dt * 6f);
            float twc = Mathf.Sin(earTwitch * Mathf.PI * 3f) * 18f * earTwitch;
            earL.Set(Quaternion.AngleAxis(earPitch + (earTwitchSide < 0 ? twc : 0f), R));
            earR.Set(Quaternion.AngleAxis(earPitch + (earTwitchSide > 0 ? twc : 0f), R));

            // ---- kuyruk (zincir)
            float lift = Pose == HeadPose.Run ? (IsBiped ? -8f : -45f) : (Pose == HeadPose.Alert ? -20f : (IsBiped ? lieS * 10f : 0f));
            if (Pose == HeadPose.Threat && st == 2) lift = -25f;
            tailLift = Mathf.Lerp(tailLift, lift, 1f - Mathf.Exp(-5f * dt));
            float swishF = Pose == HeadPose.Run ? 9f : 2.2f;
            float swishA = (IsBiped ? 6f : (Pose == HeadPose.Run ? 10f : 16f)) * (sleeping ? 0.15f : (resting ? 0.5f : 1f));
            float swing = st == 2 ? (-65f * windK + 85f * hitK) : 0f;        // kuyruk savurma
            if (Pose == HeadPose.Threat && st == 2) swing = Mathf.Sin(Time.time * 4f) * 30f;
            for (int i = 0; i < tail.Length; i++)
            {
                if (!tail[i].Ok) continue;
                float ph = Time.time * swishF + seed - i * 0.7f;
                float sw = Mathf.Sin(ph) * swishA * (0.6f + i * 0.3f) - (IsBiped ? sway * (i + 1) * 0.6f : 0f);
                tail[i].Set(Quaternion.AngleAxis(tailLift * (i == 0 ? 1f : 0.35f), R), Quaternion.AngleAxis(sw + swing * (i == 0 ? 0.5f : 0.3f), U));
            }

            // ---- kollar (iki ayaklilarin kucuk kollari)
            float armSw = Mathf.Sin(phase) * 10f * walkK;
            armL.Set(Quaternion.AngleAxis(armSw - roarK * 20f, R));
            armR.Set(Quaternion.AngleAxis(-armSw - roarK * 20f, R));

            // ---- bacaklar
            float flexMax = Mathf.Lerp(FlexAngle.x, FlexAngle.y, runK) * walkK;
            float ampFade = Mathf.SmoothStep(0f, 1f, walkK / 0.3f);
            float sweep = duty * stride * 0.5f;              // dayanmada ayagin kalcaya gore one/arkaya yolu (yarim)
            foreach (var leg in legs)
            {
                if (!leg.Upper.Ok) continue;
                float o = Mathf.Lerp(leg.OffWalk, leg.OffRun, runK);
                // evre: u 0 = yere basis, u < duty dayanma (ayak geriye), sonra savrulma (one). Egri: dayanmada
                // -pi/2..pi/2, savrulmada pi/2..3pi/2 (cos < 0: diz kirik) -> ayni sin/cos bicimi, farkli sureler.
                float u = Mathf.Repeat((phase + o + Mathf.PI * 0.5f) / (Mathf.PI * 2f), 1f);
                float psi = u < duty ? -Mathf.PI * 0.5f + Mathf.PI * u / duty : Mathf.PI * 0.5f + Mathf.PI * (u - duty) / (1f - duty);
                float sn = Mathf.Sin(psi);
                float cs = Mathf.Cos(psi);
                leg.U = u;
                // sallanma genligi: dayanmada ayak kalcaya gore tam govdenin aldigi yol kadar gider (yer kilidi gerilmesin)
                float ampL = Mathf.Asin(Mathf.Clamp(sweep / leg.HipLen, 0f, 0.8f)) * Mathf.Rad2Deg * ampFade;
                ampL = Mathf.Min(ampL, SwingAngle.y * 1.3f);
                float swingL = sn * ampL;                     // + = geriye
                float flex = Mathf.Max(0f, -cs) * flexMax;    // one tasinirken diz kirilir
                float slopeFix = -SlopePitch - rear - lunge;  // bacaklar govdeyle egilmesin, dikey kalsin
                float tuck = Mathf.Sin(leapK * Mathf.PI);
                if (tuck > 0.01f) { swingL = leg.Front ? -45f * tuck : 40f * tuck; flex = 70f * tuck; }
                // yatarken bacaklar govdenin altina katlanir (on: dirsek/bilek, arka: diz one, incik geri)
                float fold = leg.Front ? lieFront : lieHind;
                if (fold > 0.001f)
                {
                    slopeFix = Mathf.Lerp(slopeFix, -liePitch * 0.5f, fold);
                    swingL = Mathf.Lerp(swingL, leg.Front ? (IsBiped ? -30f : -12f) : (IsBiped ? -48f : -30f), fold);
                    flex = Mathf.Lerp(flex, leg.Front ? 118f : (IsBiped ? 125f : 112f), fold);
                }
                // ai: kirik bacak - dort ayakli havada tutar (hafif sallanir), iki ayakli kisa ve kaskati adim atar
                if (Broken(leg) && fold < 0.001f && tuck < 0.01f)
                {
                    if (IsBiped) { swingL *= 0.4f; flex *= 0.45f; }
                    else { swingL = (leg.Front ? -22f : 18f) + sn * 5f * walkK; flex = leg.Front ? 85f : 70f; }
                    if (u < duty) limpDip = Mathf.Max(limpDip, Mathf.Sin(Mathf.PI * u / duty) * walkK);
                }
                if (leg.Front)
                {
                    float g = graze ? -4f : 0f;
                    float stomp = st == 3 ? -35f * windK : 0f;   // ezme: on ayaklar havaya
                    leg.Upper.Set(Quaternion.AngleAxis(swingL + slopeFix - lean + g - rock + stomp, R));
                    leg.Mid.Set(Quaternion.AngleAxis(-flex * 0.35f + stomp * 0.6f, R));
                    leg.Lower.Set(Quaternion.AngleAxis(flex, R));
                    leg.Foot.Set(Quaternion.AngleAxis(flex * 0.4f, R));
                }
                else
                {
                    leg.Upper.Set(Quaternion.AngleAxis(swingL + slopeFix - lean - rock, R));
                    leg.Mid.Set(Quaternion.AngleAxis(flex * 0.45f, R));
                    leg.Lower.Set(Quaternion.AngleAxis(-flex * 0.75f, R));
                    leg.Foot.Set(Quaternion.AngleAxis(flex * 0.5f, R));
                }
                leg.Cs = cs;
            }
            // ai: topallama - kirik bacak (iki ayaklida) ya da onun karsisindaki saglam bacak yuku alirken govde coker
            if (BrokenLegMask != 0 && walkK > 0.01f && hips.Ok)
            {
                float limpD = (IsBiped ? limpDip : Mathf.Abs(Mathf.Sin(phase))) * 0.07f * height * Mathf.Abs(transform.lossyScale.y) * walkK;
                hips.T.position -= transform.up * limpD;
            }
            limpDip = 0f;

            // ---- ayak kilidi + IK (dayanan ayak zemine sabit, egime oturur; kalkista yumusak birakir)
            FootPass(dt, walkK, leapK, stride, st, windK, hitK);

            // ---- ayak basma olaylari (IK sonrasi: iz tam kilitli tabanin altina)
            foreach (var leg in legs)
            {
                if (!leg.Upper.Ok) continue;
                DetectContact(leg, leg.Cs, walkK, runK, leapK, F);
                leg.PrevCos = leg.Cs;
            }

            // ---- bas / burun: zemine gomulme duzeltmesi, otlarken / icerken degme (sonraki kareye)
            MuzzlePass(dt, graze, s);
        }

        // ------------------------------------------------------------ ayak IK

        /// <summary>Zemin yuksekligi tahmini (govde egimi duzlemi; ucuz, savrulan ayak icin).</summary>
        float PlaneY(Vector3 p)
        {
            Vector3 f = transform.forward; f.y = 0f;
            float d = Vector3.Dot(p - transform.position, f.sqrMagnitude > 1e-4f ? f.normalized : Vector3.forward);
            return transform.position.y - Mathf.Tan(Mathf.Clamp(SlopePitch, -40f, 40f) * Mathf.Deg2Rad) * d;
        }

        bool GroundAt(Vector3 p, float up, out Vector3 hitP, out Vector3 n)
        {
            RaycastHit hit;
            if (Physics.Raycast(p + Vector3.up * up, Vector3.down, out hit, up * 2.5f + 1f, PrimalLayers.GroundMask, QueryTriggerInteraction.Ignore))
            {
                hitP = hit.point; n = hit.normal; return true;
            }
            hitP = new Vector3(p.x, PlaneY(p), p.z); n = transform.up; return false;
        }

        void Plant(Leg leg, Vector3 tip, float hW)
        {
            Vector3 hp, n;
            GroundAt(tip, hW * 0.8f + 0.3f, out hp, out n);
            leg.Lock = hp; leg.LockN = n; leg.Locked = true;
        }

        Quaternion PlantedRot(Leg leg, Vector3 n)
        {
            Vector3 up = transform.up;
            // dik yamacta tam yatmasin (en fazla 28 derece)
            n = Vector3.RotateTowards(up, n, 28f * Mathf.Deg2Rad, 0f);
            return Quaternion.FromToRotation(up, n) * transform.rotation * leg.FootRestRoot;
        }

        bool CanStep(Leg leg)
        {
            foreach (var o in legs)
                if (o != leg && o.Stepping && (o.Front == leg.Front || o.Left == leg.Left)) return false;
            return true;
        }

        void FootPass(float dt, float walkK, float leapK, float stride, int st, float windK, float hitK)
        {
            float sc = Mathf.Abs(transform.lossyScale.y);
            float hW = height * sc;
            bool want = FootIK && !IsRagdoll && lieK < 0.02f && Lie < 0.5f && leapK < 0.02f;
            ikK = Mathf.MoveTowards(ikK, want ? 1f : 0f, dt * 4f);
            if (ikK <= 0f)
            {
                foreach (var l in legs) { l.Locked = false; l.Stepping = false; l.W = 0f; l.InStance = false; }
                pelvisDrop = 0f;
                return;
            }
            if (idle) { if (walkK > 0.09f) idle = false; }
            else if (walkK < 0.045f) idle = true;
            float cyc = Mathf.Clamp(stride / Mathf.Max(0.05f, Speed), 0.12f, 3f);
            float upRate = 1f / Mathf.Max(0.025f, 0.04f * cyc);
            float downRate = 1f / Mathf.Max(0.04f, 0.2f * (1f - duty) * cyc);
            Vector3 U = transform.up;

            // 1) her bacagin hedefi: dayanmada kilit, durgunken kucuk ara adimlar
            foreach (var leg in legs)
            {
                if (!leg.Upper.Ok || !leg.Mid.Ok || !leg.Foot.Ok) continue;
                leg.FkTip = leg.Foot.T.TransformPoint(leg.TipLocal);
                leg.FkRot = leg.Foot.T.rotation;
                bool free = (leg.Front && st == 3 && (windK > 0.01f || hitK > 0.01f)) || (!IsBiped && Broken(leg));   // ezme: on ayaklar havada; ai: kirik bacak basmaz
                leg.Free = free;
                float wt;
                if (free) { wt = 0f; leg.Stepping = false; leg.InStance = false; }
                else if (!idle)
                {
                    if (leg.Stepping) { leg.Stepping = false; leg.Lock = Vector3.Lerp(leg.StepFrom, leg.StepTo, Mathf.SmoothStep(0f, 1f, leg.StepT)); leg.LockN = leg.StepN; }
                    bool stance = leg.U < duty;
                    // yeni basis: ayak, FK tabaninin altindaki zemine kilitlenir (onceki kilit hala tam agirliktaysa korunur)
                    if (stance && !leg.InStance && !(leg.Locked && leg.W > 0.5f)) Plant(leg, leg.FkTip, hW);
                    leg.InStance = stance;
                    wt = stance ? 1f : 0f;
                }
                else { leg.InStance = false; wt = leg.Locked || leg.Stepping ? 1f : 0f; }
                leg.W = Mathf.MoveTowards(leg.W, wt, dt * (wt > leg.W ? upRate : downRate));
                if (leg.W <= 0f && !leg.Stepping) leg.Locked = false;
            }
            if (idle) IdleSteps(dt, hW, sc);

            // 2) kalca cokmesi: kilitli ayaga uzanamayan bacak varsa govde biraz iner (bacak gerilip kaymasin)
            float need = 0f;
            foreach (var leg in legs)
            {
                if (!leg.Locked || leg.W <= 0f || !leg.Mid.Ok) continue;
                Vector3 tgt = Vector3.Lerp(leg.FkTip, LockPoint(leg, U, hW), leg.W * ikK);
                Quaternion qf = Quaternion.Slerp(leg.FkRot, PlantedRot(leg, leg.Stepping ? leg.StepN : leg.LockN), leg.W * ikK);
                Vector3 ank = tgt - qf * (Quaternion.Inverse(leg.FkRot) * (leg.FkTip - leg.Foot.T.position));
                Vector3 hp = leg.Upper.T.position;
                float a = (leg.Mid.T.position - hp).magnitude, b = (leg.Foot.T.position - leg.Mid.T.position).magnitude;
                Vector3 hv = ank - hp;
                float D = hv.magnitude, ex = D - 0.985f * (a + b);
                if (ex > 0f && D > 1e-4f)
                {
                    float vc = Mathf.Max(0.35f, -Vector3.Dot(hv / D, U));
                    need = Mathf.Max(need, ex / vc);
                }
            }
            need = Mathf.Min(need, 0.22f * hW);
            pelvisDrop = Mathf.Lerp(pelvisDrop, need, 1f - Mathf.Exp(-(need > pelvisDrop ? 40f : 7f) * dt));
            if (pelvisDrop > 1e-5f) hips.T.position -= U * (pelvisDrop * ikK);

            // 3) iki kemik IK
            foreach (var leg in legs)
            {
                if (!leg.Upper.Ok || !leg.Mid.Ok || !leg.Foot.Ok) continue;
                float w = leg.Locked ? leg.W * ikK : 0f;
                Vector3 fk = leg.Foot.T.TransformPoint(leg.TipLocal);   // kalca cokmesinden sonra
                Quaternion fr = leg.Foot.T.rotation;
                Vector3 tgt = w > 0f ? Vector3.Lerp(fk, LockPoint(leg, U, hW), w) : fk;
                Quaternion qf = w > 0f ? Quaternion.Slerp(fr, PlantedRot(leg, leg.Stepping ? leg.StepN : leg.LockN), w) : fr;
                // savrulan / birakilan ayak zemine girmesin (egimde yokus yukari)
                if (w < 0.999f)
                {
                    float gy = PlaneY(tgt) + 0.01f * hW;
                    if (tgt.y < gy) tgt.y = gy;
                }
                if ((tgt - fk).sqrMagnitude < 1e-8f && w <= 0f) continue;
                Vector3 ank = tgt - qf * (Quaternion.Inverse(fr) * (fk - leg.Foot.T.position));
                TwoBone(leg, ank);
                leg.Foot.T.rotation = qf;
            }
        }

        Vector3 LockPoint(Leg leg, Vector3 U, float hW)
        {
            if (!leg.Stepping) return leg.Lock;
            float t = Mathf.Clamp01(leg.StepT);
            float k = t * t * (3f - 2f * t);
            return Vector3.Lerp(leg.StepFrom, leg.StepTo, k) + U * ((0.07f * hW + 0.015f) * Mathf.Sin(t * Mathf.PI));
        }

        /// <summary>Durgunken (otlama, donme, yana kayma): kilitli ayak FK yerinden fazla uzaklasirsa kucuk bir adimla yer degistirir.
        /// Ayni anda en fazla capraz iki ayak (iki ayaklida bir ayak).</summary>
        void IdleSteps(float dt, float hW, float sc)
        {
            foreach (var l in legs)
            {
                if (!l.Stepping) continue;
                l.StepT += dt / l.StepDur;
                if (l.StepT >= 1f)
                {
                    l.Stepping = false; l.Lock = l.StepTo; l.LockN = l.StepN; l.Locked = true;
                    // durgun adim da iz birakir (kisa olanlar haric)
                    if (OnFootContact != null && (l.StepTo - l.StepFrom).sqrMagnitude > 0.2f * hW * 0.2f * hW && Application.isPlaying)
                    {
                        Vector3 fw = transform.forward; fw.y = 0f;
                        OnFootContact(new FootContact { Tip = l.StepTo, Forward = fw.sqrMagnitude > 1e-4f ? fw.normalized : Vector3.forward, Leg = System.Array.IndexOf(legs, l), Front = l.Front, Left = l.Left, Running = false, Speed = Speed });
                    }
                }
            }
            float thr = 0.11f * hW + 0.02f;
            Leg best = null; float bd = 0f;
            foreach (var l in legs)
            {
                if (!l.Upper.Ok || !l.Mid.Ok || !l.Foot.Ok || l.Stepping) continue;
                if (l.Free) continue;
                float d;
                if (!l.Locked) d = 1e6f;
                else
                {
                    Vector3 df = l.FkTip - l.Lock; df -= transform.up * Vector3.Dot(df, transform.up);
                    d = df.magnitude;
                    if (d < thr) continue;
                }
                if (d > bd && CanStep(l)) { best = l; bd = d; }
            }
            if (best == null) return;
            Vector3 hp, n;
            GroundAt(best.FkTip, hW * 0.8f + 0.3f, out hp, out n);
            best.StepFrom = best.Locked ? best.Lock : best.FkTip;
            best.StepTo = hp; best.StepN = n;
            best.StepT = 0f;
            best.StepDur = Mathf.Clamp(0.16f + 0.1f * hW, 0.16f, 0.45f) * (best.Locked ? 1f : 0.6f);
            best.Stepping = true; best.Locked = true;
        }

        /// <summary>Kalca -> diz -> bilek iki kemik cozumu: diz FK bukulme duzleminde kalir, sonra tum bacak hedefe cevrilir.</summary>
        void TwoBone(Leg leg, Vector3 ank)
        {
            Transform A = leg.Upper.T, B = leg.Mid.T, C = leg.Foot.T;
            Vector3 pa = A.position, pb = B.position, pc = C.position;
            Vector3 ba = pa - pb, bc = pc - pb;
            float a = ba.magnitude, b = bc.magnitude;
            if (a < 1e-4f || b < 1e-4f) return;
            float D = Mathf.Clamp((ank - pa).magnitude, Mathf.Abs(a - b) + 1e-3f, (a + b) * 0.999f);
            float cur = Vector3.Angle(ba, bc);
            float wantA = Mathf.Acos(Mathf.Clamp((a * a + b * b - D * D) / (2f * a * b), -1f, 1f)) * Mathf.Rad2Deg;
            Vector3 n = Vector3.Cross(ba, bc);
            if (n.sqrMagnitude < 1e-6f * a * b) n = transform.TransformDirection(leg.BendRoot);
            n.Normalize();
            if (Mathf.Abs(wantA - cur) > 0.01f) B.rotation = Quaternion.AngleAxis(wantA - cur, n) * B.rotation;
            Vector3 pc2 = C.position;
            Vector3 from = pc2 - pa, to = ank - pa;
            if (from.sqrMagnitude > 1e-8f && to.sqrMagnitude > 1e-8f) A.rotation = Quaternion.FromToRotation(from, to) * A.rotation;
        }

        /// <summary>
        /// Yere basma: ayak one tasinirken (cos &lt; 0, diz kirik) en one geldigi anda (cos negatiften pozitife gecerken) zemine iner.
        /// Kemikler bu karede yerlestirildikten sonra cagrilir: taban ucu gercek ayak konumudur.
        /// </summary>
        bool DetectContact(Leg leg, float cs, float walkK, float runK, float leapK, Vector3 F)
        {
            int fr = Time.frameCount;
            bool fresh = fr - leg.LastFrame <= 2 || !Application.isPlaying;
            leg.LastFrame = fr;
            if (!fresh || OnFootContact == null || !leg.Foot.Ok) { leg.Pending = false; return false; }
            if (leapK > 0.05f || walkK < 0.08f) { leg.Pending = false; return false; }   // havada / durgun: iz yok
            if (leg.Pending)
            {
                // dayanma ortasi: bacak dikey, ayak en altta ve yere tam oturmus (cos tepe noktasini gecti) -> iz tam burada
                if (cs < 0f) leg.Pending = false;
                else if (cs < leg.PrevCos) leg.Pending = false;
                else return false;
                if (cs < 0f) return false;
            }
            else
            {
                // ayak en one geldi (cos negatiften pozitife): yeni basis baslar; ayni ayagin iki basisi arasi en az yarim dongu
                if (!(leg.PrevCos < 0f && cs >= 0f)) return false;
                float cycle0 = curStride / Mathf.Max(0.05f, Speed);
                if (clock - leg.LastContact < cycle0 * 0.5f) return false;
                leg.LastContact = clock;
                leg.Pending = true;
                return false;
            }
            Vector3 fw = F; fw.y = 0f;
            if (fw.sqrMagnitude < 1e-4f) fw = Vector3.forward;
            int idx = System.Array.IndexOf(legs, leg);
            // kilitli ayak: iz tam kilit noktasina (taban oraya sabit); kilitsiz (uzak/orta kademe): gercek taban ucu
            Vector3 tipW = leg.Locked && leg.W * ikK > 0.98f && !leg.Stepping ? leg.Lock : leg.Foot.T.TransformPoint(leg.TipLocal);
            OnFootContact(new FootContact
            {
                Tip = tipW,
                Forward = fw.normalized,
                Leg = idx, Front = leg.Front, Left = leg.Left,
                Running = runK > 0.5f,
                Speed = Speed
            });
            return true;
        }

        // ------------------------------------------------------------ ragdoll

        /// <summary>Ragdoll'a gecer. hitDir: darbenin yonu; hayvan o tarafa, yanina devrilir.</summary>
        public void GoRagdoll(Vector3 velocity, Vector3 hitDir)
        {
            if (IsRagdoll) return;
            IsRagdoll = true;
            // olum aninda: eklemsiz govde kalmasin (sonradan eklenen govdeler dahil), kendi parcalari yine birbirine carpmasin
            EnsureJoints();
            AddHeadTipColliders();
            IgnoreSelf();
            float side = Vector3.Dot(hitDir, transform.right) >= 0f ? 1f : -1f;
            var all = GetComponentsInChildren<Rigidbody>();
            float tot = 0f;
            foreach (var rb in all) tot += rb.mass;
            float heavy = Mathf.InverseLerp(100f, 3000f, tot);          // 0: kucuk, 1: mamut
            // yatay hiz: agir hayvan hizli savrulmaz; dikey hiz yok (yoksa "topa tutulmus" gibi havalanir)
            velocity.y = 0f;
            velocity = Vector3.ClampMagnitude(velocity, Mathf.Lerp(5f, 2f, heavy));
            // devrilme: yan dogru yavas yuvarlanma, buyukte daha yavas
            Vector3 roll = transform.forward * (-side * Mathf.Lerp(2.2f, 0.7f, heavy) / Mathf.Max(1f, Mathf.Sqrt(height)));
            foreach (var rb in all)
            {
                rb.isKinematic = false;
                rb.interpolation = RigidbodyInterpolation.Interpolate;
                rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                rb.angularDamping = 2.5f;
                rb.linearDamping = 0.15f;
                rb.maxDepenetrationVelocity = 1.2f;       // icice gecen kapsuller yumusakca ayrilir
                rb.maxAngularVelocity = 6f;
                rb.solverIterations = 14; rb.solverVelocityIterations = 6;
                rb.sleepThreshold = 0.25f;
                rb.linearVelocity = velocity;
                rb.angularVelocity = roll + Random.insideUnitSphere * 0.1f;
            }
            StiffenJoints();
            CancelInvoke();
            Invoke("SettleDamping", 1.2f);
        }

        /// <summary>
        /// Ragdoll eklemleri: agir govdeye bagli hafif parcalar (hortum, bas, ayak) cozucude esnemesin diye kutle orani
        /// sinirlanir (connectedMassScale) ve izdusum (projection) sikilastirilir; olu govde oranlarini korur (kasaplik
        /// kesik yuzeyleri de duzgun kalir).
        /// </summary>
        void StiffenJoints()
        {
            float sc = Mathf.Max(0.1f, transform.lossyScale.y);
            foreach (var j in GetComponentsInChildren<CharacterJoint>())
            {
                var rb = j.GetComponent<Rigidbody>();
                var cb = j.connectedBody;
                j.enableProjection = true;
                j.projectionDistance = Mathf.Min(j.projectionDistance, 0.01f * sc);
                j.projectionAngle = Mathf.Min(j.projectionAngle, 4f);
                if (rb != null && cb != null && rb.mass > 0f)
                {
                    float r = cb.mass / rb.mass;
                    j.massScale = 1f;
                    j.connectedMassScale = r > 3f ? r / 3f : 1f;   // etkin ebeveyn kutlesi <= 3 x cocuk
                }
            }
        }

        void SettleDamping()
        {
            foreach (var rb in GetComponentsInChildren<Rigidbody>()) { rb.angularDamping = 4f; rb.linearDamping = 0.6f; }
        }

        public Rigidbody HipsBody { get { return hips.Ok ? hips.T.GetComponent<Rigidbody>() : null; } }
    }
}
