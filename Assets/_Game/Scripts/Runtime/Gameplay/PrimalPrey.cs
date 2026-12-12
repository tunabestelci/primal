using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Hayvan beyni.
    ///  Algi: gorus acisi + gorus hatti (agac/kaya saklar), adim sesi, farkindalik birikir ("?" -> "!").
    ///  Mizaj (PreySpecies.Temper):
    ///   Skittish/Wary  : kacar, surusunu uyarir; iskalanan mizraktan da urker.
    ///   Defensive      : vurulunca (ya da cok yaklasilinca) tehdit gosterir ve HUCUM eder; sure dolunca ya da yaralaninca kacar.
    ///   Aggressive     : oyuncuyu gorunce avlamaya gelir (pusu, hucum, isirik); agir yaralaninca kacar.
    ///  Saldiri bicimleri: 0 kafa/boynuz darbesi, 1 isirik, 2 kuyruk savurma (arkasindakine), 3 ezme (altindakine).
    ///  Olunce ragdoll + les (PrimalCarcass): para icin sunaga tasinmali.
    ///  Ekoloji: suru (PrimalHerd) yurdunda otlar, vakti gelince patikadan nehre inip su icer, geri doner.
    ///   Etciller (Species.Hunts) uygun boydaki baska turleri avlar (suru halinde kusatir), bolgeci olanlar
    ///   rakipleriyle kavgaya tutusur. Hayvanin oldurdugu les oyuncuya az para kazandirir (yirtici artigi).
    ///  Agir govde yere yigilinca PrimalBodyFall -> PrimalFeel.HeavyImpact.
    ///  Performans: oyuncuya uzaklikla kademe (yakin tam, orta sade, uzak seyrek + iskelet animasyonu kapali).
    /// </summary>
    [RequireComponent(typeof(PrimalCreatureRig))]
    public partial class PrimalPrey : MonoBehaviour
    {
        public static readonly List<PrimalPrey> All = new List<PrimalPrey>();

        public PreySpecies Species;
        public Color BloodColor = new Color(0.72f, 0.1f, 0.1f);
        public Color FurColor = new Color(0.5f, 0.33f, 0.16f);

        public float Health { get; private set; }
        public bool IsDead { get; private set; }
        public float Awareness { get; private set; }
        public string DisplayName { get { return Species != null ? Species.DisplayName : name; } }
        public float BodyRadius { get { return bodyR; } }

        public Vector3 Velocity { get { return transform.forward * speed; } }
        /// <summary>Gercek agirlik (olcekle).</summary>
        public float WeightKg { get { float w = Species ? Species.WeightKg : 100f; return w * scale * scale * scale; } }
        /// <summary>0 yakin (tam), 1 orta (sade), 2 uzak (seyrek, iskelet kapali).</summary>
        public int LodTier { get { return lod; } }
        public string StateName { get { return state.ToString(); } }
        /// <summary>Savasta / kacista: suru gezisi iptal olur.</summary>
        public bool IsUpset { get { return state == State.Flee || Fighting; } }
        public bool IsTravelling { get { return state == State.Travel || state == State.Drink; } }
        /// <summary>Su an saldirdigi / avladigi hayvan (yoksa null).</summary>
        public PrimalPrey Foe { get { return foe; } }
        public float TravelSpeed { get { return Mathf.Max(WalkSpeed * 1.5f, Mathf.Lerp(WalkSpeed, RunSpeed, 0.16f)) * scale; } }

        // ---- disaridan okunan durum (iz/kan sistemi, arayuz) ----
        /// <summary>Can orani 0..1.</summary>
        public float Health01 { get { return Mathf.Clamp01(Health / Mathf.Max(1f, MaxHealth)); } }
        /// <summary>Kaciyor (oyuncudan, mizraktan ya da yirticidan).</summary>
        public bool IsFleeing { get { return !IsDead && state == State.Flee; } }
        /// <summary>Yarali (cani tam degil).</summary>
        public bool IsWounded { get { return !IsDead && Health < MaxHealth - 0.01f; } }
        /// <summary>Agirlik (kg, olcekle) - WeightKg ile ayni.</summary>
        public float MassKg { get { return WeightKg; } }
        /// <summary>Su anda baska bir hayvanla dovusuyor / onu avliyor.</summary>
        public bool IsFightingAnimal { get { return foe != null && !IsDead; } }

        /// <summary>Bagli oldugu suru (dogurucu atar).</summary>
        [System.NonSerialized] public PrimalHerd Herd;

        enum State { Graze, Walk, Alert, Flee, Threat, Charge, Attack, Stalk, Circle, Pounce, Retreat, Recover, Travel, Drink, Feed, Ambush, Rest, Sleep, Watch, Hunt }
        State state;
        float stateUntil;
        Vector3 walkTarget, threat;
        float fleeAt = -1f;
        Vector3 pendingThreat;
        bool pendingAlarm;
        float spookedUntil;
        float nextSense;
        float speed, yaw;
        float slope;
        int avoidSide = 1;
        float noiseSeed;
        PrimalCreatureRig rig;
        float scale = 1f;
        float bodyR = 0.9f;      // govde yari uzunlugu (m)
        float hipH = 0.9f;

        // savas
        PrimalPlayer target;
        float engageUntil, attackReadyAt, strikeAt;
        bool struck;
        float lastRoar = -100f;

        // vahsi savas
        int packSlot;
        float circleSide = 1f;
        Vector3 chargeDir;
        bool passed;
        Vector3 leapFrom, leapTo;
        float leapStart, leapDur, leapH;
        float nextPaw;

        // kacinma
        float spearPressure;
        int lastSpearId;
        float dodgeAt = -1f;
        Vector3 dodgeDir;
        bool dodgeHead;
        Vector3 dodgeVel;

        // iz

        // ekoloji: hayvan-hayvan av / kavga
        PrimalPrey foe;          // saldirdigi hayvan
        bool foeIsHunt;          // av mi (yoksa bolge kavgasi)
        PrimalPrey chaser;       // pesindeki yirtici (kacarken ondan uzaklasir)
        float nextHuntAt, nextClashAt, nextEcoCheck;
        // pusu (su basi)
        float nextAmbushAt, ambushScan;
        Vector3 ambushSpot, ambushFace;
        Vector3 feedAt;
        float travelPace = 1f;
        /// <summary>Hayvanlarin birbirine vurdugu hasar carpani (AttackDamage oyuncu canina gore ayarli).</summary>
        const float AnimalDamageMul = 1.6f;
        /// <summary>Ayni anda oyuncular cevresinde en fazla bu kadar hayvan-hayvan catismasi (kaos olmasin).</summary>
        const int MaxAnimalFights = 4;
        /// <summary>Yirtici artigi lesin degeri (tur degerinin orani).</summary>
        const float ScavengeValue = 0.3f;

        // mesafe kademesi (LOD)
        int lod;
        float lodCheckAt, lodAcc, nextTick, avoidAt, avoidOff;
        const float NearR = 150f, MidR = 420f, FarTick = 0.5f;

        /// <summary>Kucuk/cevik: govdesiyle yana sicrayip mizraktan kacabilir.</summary>
        bool Nimble { get { return bodyR < 1.6f; } }
        /// <summary>Pusu kuran, sicrayan avci (kurt, raptor, kilic disli).</summary>
        bool Pouncer { get { return CanFight && Style == 1 && bodyR < 2.6f; } }
        /// <summary>Boynuzlu/kafali hucumcu: hedefe kilitlenip dumduz gelir, gecer, doner.</summary>
        bool Rammer { get { return CanFight && Style == 0; } }

        PreyTemper Temper { get { return Species ? Species.Temper : PreyTemper.Skittish; } }
        float WalkSpeed { get { return Species ? Species.WalkSpeed : 1.4f; } }
        float RunSpeed { get { return Species ? Species.RunSpeed : 10f; } }
        /// <summary>En yuksek can (yavruda yasa gore az).</summary>
        public float MaxHealth { get { return (Species ? Species.MaxHealth : 60f) * AgeHp; } }
        float Voice { get { return Species ? Species.VoicePitch : 1f; } }
        int Style { get { return Species ? Species.AttackStyle : 0; } }
        /// <summary>Su an atilarak mi vuruyor (yara deseni oynatilan saldiriya uysun: PrimalWounds).</summary>
        public bool Pouncing { get { return state == State.Pounce; } }
        bool CanFight { get { return Species && Species.AttackDamage > 0f && (Temper == PreyTemper.Defensive || Temper == PreyTemper.Aggressive); } }

        void OnEnable() { if (!IsDead) All.Add(this); }
        void OnDisable() { All.Remove(this); }

        void Awake()
        {
            rig = GetComponent<PrimalCreatureRig>();
            Health = MaxHealth;
        }

        // Start: olcek dogurucu tarafindan Instantiate'ten sonra ayarlanir
        void Start()
        {
            scale = transform.localScale.y;
            InitAge();   // yavru: kucultulur, az can (PrimalPreyMind.cs)
            InitInjury();   // yara / kan / enfeksiyon (PrimalPreyMind.cs)
            Health = MaxHealth;
            if (Species)
            {
                rig.WalkSpeed = Species.WalkSpeed;
                rig.RunSpeed = Species.RunSpeed;
                // iskelet olceksiz birimlerle calisir (rig.Speed = hiz / olcek): adim da olceksiz
                rig.WalkStride = Species.WalkStride;
                rig.RunStride = Species.RunStride;
            }
            // beden olculeri (cok farkli boyutlarda turler var: 4 kg'lik kertenkeleden 30 tonluk sauropoda)
            var smr = GetComponentInChildren<SkinnedMeshRenderer>();
            if (smr != null)
            {
                var b = smr.sharedMesh.bounds;
                bodyR = Mathf.Max(0.15f, Mathf.Max(b.size.x, b.size.z) * 0.5f * scale);
            }
            if (rig.HipsBone != null) hipH = Mathf.Max(0.1f, rig.HipsBone.position.y - transform.position.y);
            for (int i = 0; i < rig.LegCount; i++) frontReach = Mathf.Max(frontReach, rig.LegRestTip(i).z * scale);
            LeaveWaterAtSpawn();
            yaw = transform.eulerAngles.y;
            noiseSeed = Random.value * 100f;
            SetState(State.Graze, Random.Range(1f, 8f));
            // av / kavga zamanlari dagitilsin: hepsi ayni anda acikmasin
            if (Species) nextHuntAt = Time.time + Random.Range(20f, Mathf.Max(30f, Species.HuntInterval.y));
            nextClashAt = Time.time + Random.Range(30f, 120f);
            nextEcoCheck = Time.time + Random.Range(1f, 3f);
            lodCheckAt = Time.time + Random.value * 0.4f;
            nextTick = Time.time + Random.value * FarTick;
            InitRoutine();
        }

        // ================================================================ mesafe kademesi

        void UpdateLod()
        {
            lodCheckAt = Time.time + 0.4f + Random.value * 0.2f;
            Vector3 p = transform.position;
            float best = float.MaxValue;
            foreach (var pl in PrimalPlayer.All)
            {
                if (pl == null) continue;
                float d = Flat(pl.transform.position - p).sqrMagnitude;
                if (d < best) best = d;
            }
            if (best == float.MaxValue)
            {
                var cam = Camera.main;
                best = cam != null ? Flat(cam.transform.position - p).sqrMagnitude : 0f;
            }
            // kucuk bir esik payi: sinirda gidip gelmesin
            float nr = NearR + (lod == 0 ? 15f : 0f), mr = MidR + (lod <= 1 ? 25f : 0f);
            int nl = best < nr * nr ? 0 : (best < mr * mr ? 1 : 2);
            if (foe != null || chaser != null || Fighting || pack != null || DebugAllNear) nl = Mathf.Min(nl, 1);
            if (nl == lod) return;
            if (lod == 2) { lodAcc = 0f; }
            lod = nl;
            rig.enabled = lod < 2;   // uzakta iskelet animasyonu yok (500 m'de fark edilmez)
        }

        void SetState(State s, float duration)
        {
            state = s;
            stateUntil = Time.time + duration;
            walkPace = 1f;
            if (s != State.Flee) slink = false;
        }

        Vector3 EyePos
        {
            get { return rig.HeadBone != null ? rig.HeadBone.position : transform.position + Vector3.up * hipH * 1.4f; }
        }

        Vector3 LabelPos { get { return EyePos + Vector3.up * (0.4f + bodyR * 0.15f); } }

        // ================================================================ dongu

        void Update()
        {
            if (IsDead) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            InjuryTick();

            if (Time.time >= lodCheckAt) UpdateLod();
            if (lod == 2)
            {
                // uzak: yarim saniyede bir, biriken sureyle tek adim (algi yok: oyuncu yuzlerce metre otede)
                lodAcc += dt;
                if (Time.time < nextTick) return;
                nextTick = Time.time + FarTick;
                dt = Mathf.Min(lodAcc, 1f);
                lodAcc = 0f;
                Awareness = Mathf.Max(0f, Awareness - 0.18f * dt);
            }

            if (fleeAt > 0f && Time.time >= fleeAt) { fleeAt = -1f; Startle(pendingThreat, pendingAlarm); }
            if (dodgeAt > 0f && Time.time >= dodgeAt) { dodgeAt = -1f; DoDodge(); }
            spearPressure = Mathf.Max(0f, spearPressure - dt * 0.22f);
            if (Fighting || state == State.Flee) lastCombatT = Time.time;
            if (lod < 2 && Time.time >= nextSense)
            {
                float si = lod == 0 ? 0.1f : 0.3f;
                Sense(si);
                nextSense = Time.time + si;
            }
            if (Time.time >= nextRoutine) RoutineTick();
            Think();
            Move(dt);
            if (lod == 2) return;

            rig.Speed = speed / Mathf.Max(0.3f, scale);
            rig.SlopePitch = slope;
            rig.FootIK = lod == 0;   // ayak kilidi / IK yalniz yakinda
            switch (state)
            {
                case State.Flee: case State.Charge: case State.Retreat: case State.Pounce: rig.Pose = PrimalCreatureRig.HeadPose.Run; break;
                case State.Stalk: case State.Ambush: rig.Pose = PrimalCreatureRig.HeadPose.Stalk; break;
                case State.Rest: rig.Pose = IsFaint && lying ? PrimalCreatureRig.HeadPose.Sleep : PrimalCreatureRig.HeadPose.Rest; break;   // creature c15: olmek uzere: bas yere
                case State.Sleep: rig.Pose = bedPending ? PrimalCreatureRig.HeadPose.Neutral : PrimalCreatureRig.HeadPose.Sleep; break;
                case State.Watch: rig.Pose = speed > 0.3f ? PrimalCreatureRig.HeadPose.Neutral : PrimalCreatureRig.HeadPose.Watch; break;
                case State.Hunt: rig.Pose = huntLow ? PrimalCreatureRig.HeadPose.Stalk : (speed > WalkSpeed * 1.8f ? PrimalCreatureRig.HeadPose.Run : PrimalCreatureRig.HeadPose.Neutral); break;
                case State.Circle: case State.Recover: rig.Pose = PrimalCreatureRig.HeadPose.Threat; break;
                case State.Alert: rig.Pose = PrimalCreatureRig.HeadPose.Alert; break;
                case State.Threat: rig.Pose = PrimalCreatureRig.HeadPose.Threat; break;
                case State.Attack: rig.Pose = PrimalCreatureRig.HeadPose.Attack; break;
                case State.Graze: case State.Feed: rig.Pose = PrimalCreatureRig.HeadPose.Graze; break;
                case State.Drink:
                    // icerken arada basini kaldirip etrafi kollar
                    // creature c15: arka sirada bekleyen kumda "icmez": basi dik bekler, etrafi kollar
                    bool backRow = Herd != null && !Herd.FrontRow(this);
                    bool look = speed < 0.3f && (DrankUp || backRow || Mathf.PerlinNoise(noiseSeed, Time.time * 0.18f) > 0.72f);
                    rig.Pose = speed > 0.3f ? PrimalCreatureRig.HeadPose.Neutral : (look ? (DrankUp || backRow ? PrimalCreatureRig.HeadPose.Watch : PrimalCreatureRig.HeadPose.Alert) : PrimalCreatureRig.HeadPose.Drink);
                    break;
                default: rig.Pose = PrimalCreatureRig.HeadPose.Neutral; break;
            }
            rig.AttackStyle = Style;
            rig.HasLook = state == State.Alert || state == State.Threat || state == State.Charge || state == State.Attack
                       || state == State.Stalk || state == State.Circle || state == State.Recover || state == State.Watch || state == State.Hunt;
            rig.Lie = IsLying ? 1f : 0f;
            float hopK = Time.time - hopT0;
            float hop = hopK >= 0f && hopK < hopDur ? Mathf.Sin(Mathf.PI * hopK / hopDur) * hopAmp : 0f;
            rig.Leap = state == State.Pounce ? Mathf.Clamp01((Time.time - leapStart) / Mathf.Max(0.05f, leapDur)) : hop;
            rig.LookTarget = HasTarget && state != State.Alert ? TargetLook : threat;
            if (state == State.Watch)
                rig.LookTarget = EyePos + Quaternion.Euler(0f, Mathf.Sin(Time.time * 0.33f + noiseSeed) * 70f, 0f) * transform.forward * 25f;
            else if (state == State.Hunt && pack != null && pack.Target != null) rig.LookTarget = pack.Target.EyePos;
        }

        // ================================================================ hedef (oyuncu ya da hayvan)

        bool HasTarget { get { return target != null || foe != null; } }
        Vector3 TargetPos { get { return target != null ? target.transform.position : (foe != null ? foe.transform.position : threat); } }
        Vector3 TargetVel { get { return target != null ? target.Velocity : (foe != null ? foe.Velocity : Vector3.zero); } }
        /// <summary>Hedef hayvanin govde yaricapi (oyuncu icin 0): iri hedefe daha uzaktan yetisir.</summary>
        float TargetR { get { return foe != null ? foe.bodyR : 0f; } }
        bool TargetFast { get { return target != null ? target.IsMovingFast : (foe != null && foe.speed > foe.WalkSpeed * 2f); } }
        Vector3 TargetLook
        {
            get
            {
                if (target != null) return target.Cam != null ? target.Cam.transform.position : target.transform.position + Vector3.up * 1.6f;
                return foe != null ? foe.EyePos : threat;
            }
        }

        // ================================================================ algi

        void Sense(float dt)
        {
            float sight = Species ? Species.SightRange : 30f;
            float fov = Species ? Species.SightAngle : 240f;
            float hearing = Species ? Species.HearingRange : 15f;
            float alert = (Species ? Species.Alertness : 1f) * (Time.time < spookedUntil ? 2f : 1f);
            // uyuyan gormez, yari duyar; yatan/otlayan daha az gorur; nobetci daha uzagi gorur
            float sk, hk, ak;
            SenseMul(out sk, out hk, out ak);
            sight *= sk; hearing *= hk; alert *= ak;
            alert *= Mathf.Lerp(0.6f, 1f, age01);        // yavru gec fark eder
            float smell = SmellRange * hk;               // koku: ruzgarla, yapraktan gecer

            float gain = 0f;
            Vector3 seen = threat;
            PrimalPlayer seenP = null;
            float best = float.MaxValue;
            foreach (var p in PrimalPlayer.All)
            {
                if (p.IsDown) continue;
                Vector3 pp = p.transform.position;
                float d = Vector3.Distance(pp, transform.position);
                float g = 0f;
                // cok yakin: her turlu fark eder
                if (d < 3.5f + bodyR * 1.3f) g += 10f;
                else
                {
                    float noise = p.Noise;
                    if (noise > 0f && d < hearing * noise) g += (1f - d / (hearing * noise)) * 1.6f;
                    g += ScentGain(pp, transform.position, smell);
                    float sightE = sight * (injury != null ? injury.EyeFactor(pp - transform.position) : 1f);   // kor taraf
                    if (d < sightE)
                    {
                        Vector3 to = pp - transform.position; to.y = 0;
                        if (sight > 0.5f && Vector3.Angle(transform.forward, to) < fov * 0.5f)
                        {
                            Vector3 eye = EyePos;
                            Vector3 tp = p.Cam != null ? p.Cam.transform.position - Vector3.up * 0.3f : pp + Vector3.up;
                            if (!Physics.Linecast(eye, tp, PrimalLayers.ObstacleMask, QueryTriggerInteraction.Ignore))
                            {
                                float vis = (1f - d / sightE) * p.Visibility * (p.IsMovingFast ? 1.4f : (p.IsMoving ? 1f : 0.35f));
                                g += vis * 1.7f;
                            }
                        }
                    }
                }
                if (g > 0f)
                {
                    gain += g;
                    if (d < best) { best = d; seen = pp; seenP = p; }
                }
            }

            if (gain > 0f)
            {
                threat = seen;
                if (seenP != null && (target == null || state != State.Charge)) lastSeen = seenP;
                Awareness += gain * alert * dt;
            }
            else Awareness = Mathf.Max(0f, Awareness - 0.18f * dt);
        }

        PrimalPlayer lastSeen;

        void Think()
        {
            float fleeAtAwareness = Species ? Species.AwarenessToFlee : 1f;
            bool fighting = Fighting;
            // creature c15: kan kaybindan halsiz dinlenen: kalkmaz (yatmissa hic); ancak gercek tehlikede yavasca kacar
            if (IsFaint && state == State.Rest && (Collapsed || Awareness < fleeAtAwareness)) return;

            if (state != State.Flee && !fighting)
            {
                if (Awareness >= fleeAtAwareness)
                {
                    // yirtici: insandan normalde kacinir; kin / caresizlik / sikisma varsa saldirir (PrimalPreyMind)
                    if (IsPredator && lastSeen != null && !lastSeen.IsDown
                        && PredatorMeetsHuman(lastSeen, Vector3.Distance(lastSeen.transform.position, transform.position))) return;
                    // saldirganlar gorunce avlanir; savunmacilar cok yaklasilirsa saldirir
                    if (CanFight && lastSeen != null && !IsPredator)
                    {
                        float d = Vector3.Distance(lastSeen.transform.position, transform.position);
                        if (Temper == PreyTemper.Aggressive && d < Species.AggroRange)
                        {
                            // avci uzaktaysa once sinsice yaklasir (pusu); yakindaysa kukreyip saldirir
                            if (Pouncer && d > 16f + bodyR * 2f) { target = lastSeen; SetState(State.Stalk, Random.Range(8f, 14f)); return; }
                            Engage(lastSeen, true); return;
                        }
                        if (Temper == PreyTemper.Defensive && d < bodyR + 6f) { Engage(lastSeen, true); return; }
                    }
                    Startle(threat, true);
                    return;
                }
                if (Awareness > fleeAtAwareness * 0.35f && state != State.Alert && state != State.Ambush && state != State.Hunt
                    && Time.time > humanCalmUntil)
                {
                    SetState(State.Alert, 2f);
                    ShowQuestion();
                    return;
                }
            }

            switch (state)
            {
                case State.Alert:
                    if (Awareness > fleeAtAwareness * 0.2f) stateUntil = Mathf.Max(stateUntil, Time.time + 0.5f);
                    if (Time.time > stateUntil) ChooseActivity();
                    break;
                case State.Flee:
                    // yirtici pesini biraktiysa artik ondan degil, son gorulen yerden kacar
                    if (chaser != null && (chaser.IsDead || chaser.foe != this)) chaser = null;
                    if (Time.time > stateUntil)
                    {
                        // kacis odagi: en az fleeMinUntil'e kadar ve tehditten yeterince uzaklasana kadar surer
                        float td = Vector3.Distance(transform.position, threat);
                        if (Time.time < fleeMinUntil || td < (slink ? 32f : 50f) || Awareness > 0.5f) stateUntil = Time.time + 1.5f;
                        else EndFlee();
                    }
                    break;
                case State.Graze:
                case State.Rest:
                case State.Sleep:
                case State.Watch:
                    if (CalmChecks()) break;
                    if (Time.time > stateUntil) ChooseActivity();
                    break;
                case State.Walk:
                    if (CalmChecks()) break;
                    if (Time.time > stateUntil || Flat(walkTarget - transform.position).magnitude < 1.2f)
                        ChooseActivity();
                    break;
                case State.Hunt:
                    if (pack == null || pack.Now == PrimalPackHunt.Phase.Done) { pack = null; ChooseActivity(); }
                    break;
                case State.Travel:
                    ThinkTravel();
                    break;
                case State.Drink:
                    if (Herd == null || Herd.Now != PrimalHerd.Phase.Drinking || Time.time > stateUntil)
                    {
                        if (Herd != null && Herd.Now == PrimalHerd.Phase.Return) BeginTravel();
                        else ChooseActivity();
                        break;
                    }
                    // susuzlugu gecti: siradakine yer acar, arkada bekleyip etrafi kollar
                    if (!DrankUp && Thirst < 0.04f) { drankTrip = Herd.TripId; Herd.DoneDrinking(this); }
                    // su basinda pusu: icmeye gelen avi kollar
                    if (lod <= 1 && Time.time >= nextEcoCheck)
                    {
                        nextEcoCheck = Time.time + Random.Range(1.5f, 2.6f);
                        if (SpotAmbusher()) break;
                        TryHunt();
                    }
                    break;
                case State.Ambush:
                    ThinkAmbush();
                    break;
                case State.Feed:
                    if (Time.time > stateUntil)
                    {
                        // tok: agirlasir, dinlenip uyur
                        meal = null;
                        Fatigue = Mathf.Clamp01(Fatigue + 0.35f);
                        ChooseActivity();
                    }
                    break;
                case State.Stalk:
                    if (CombatOver()) { Disengage(); break; }
                    {
                        float d = Flat(TargetPos - transform.position).magnitude - TargetR;
                        // fark edilince ya da yeterince yaklasinca atilir
                        if (d < 13f + bodyR * 2f || Time.time > stateUntil || TargetFast && d < 22f)
                        {
                            if (foe != null) EngageAnimal(foe, false, foeIsHunt);
                            else Engage(target, true);
                        }
                    }
                    break;
                case State.Threat:
                    if (CombatOver()) { Disengage(); break; }
                    if (Rammer && Time.time > nextPaw && lod == 0)
                    {
                        // toynakla yeri esele: toz, horultu
                        nextPaw = Time.time + Random.Range(0.35f, 0.55f);
                        Vector3 fp = transform.position + transform.forward * bodyR * 0.7f + transform.right * Random.Range(-0.3f, 0.3f) * bodyR;
                        PrimalFx.Burst(fp, -transform.forward + Vector3.up, PrimalFx.Dust, 6, 0.25f + bodyR * 0.08f, 2.5f, 0.7f, 0.6f);
                        PrimalSfx.Play(PrimalSfx.Id.Thud, fp, 0.35f, 0.7f);
                    }
                    if (Time.time > stateUntil) StartCharge();
                    break;
                case State.Charge:
                    if (CombatOver()) { Disengage(); break; }
                    if (Rammer)
                    {
                        if (!struck && InStrikeRange(1f)) { Strike(); passed = true; if (lod == 0) PrimalFeel.ShakeAt(transform.position, 0.25f, 20f); }
                        Vector3 to = Flat(TargetPos - transform.position);
                        if (Vector3.Dot(transform.forward, to.normalized) < -0.2f && (passed || to.magnitude > 4f + bodyR)) { passed = true; }
                        if ((passed && to.magnitude > 7f + bodyR * 1.5f) || Time.time > stateUntil)
                            SetState(State.Recover, Random.Range(0.9f, 1.5f));      // savrulup frenler, geri doner
                        break;
                    }
                    if (Pouncer)
                    {
                        float d = Flat(TargetPos - transform.position).magnitude;
                        // kacan avi cevirmeye ugrasmaz: yetisince atilir
                        float pc = foe != null && foe.state == State.Flee ? 0.8f : 0.45f;
                        if (d < PounceRange) { if (Random.value < pc) BeginPounce(); else StartCircle(); }
                        break;
                    }
                    // yavru: zamanlamasi kotu, menzile girmeden atilir
                    if (InStrikeRange(Mathf.Lerp(1.5f, 1f, age01)) && Time.time > attackReadyAt) BeginAttack();
                    break;
                case State.Circle:
                    if (CombatOver()) { Disengage(); break; }
                    {
                        float d = Flat(TargetPos - transform.position).magnitude;
                        if (d > PounceRange + 5f) SetState(State.Charge, 30f);
                        else if (Time.time > stateUntil && Time.time > attackReadyAt)
                        {
                            if (d < PounceRange && Pouncer) BeginPounce(); else SetState(State.Charge, 30f);
                        }
                        else if (Random.value < 0.004f) Snarl();
                    }
                    break;
                case State.Pounce:
                    if (!struck && Time.time >= leapStart + leapDur * 0.85f) Strike();
                    if (Time.time >= leapStart + leapDur)
                    {
                        if (CombatOver()) { Disengage(); break; }
                        // kacan av: geri cekilmez, kovalamaya devam
                        if (foe != null && foeIsHunt && foe.state == State.Flee) { SetState(State.Charge, 30f); break; }
                        // vur-kac: hemen geri cekilip yeniden cember
                        SetState(State.Retreat, Random.Range(0.5f, 0.9f));
                        circleSide = Random.value < 0.5f ? -1f : 1f;
                    }
                    break;
                case State.Retreat:
                    if (Time.time > stateUntil) { if (!CombatOver()) StartCircle(); else Disengage(); }
                    break;
                case State.Recover:
                    if (CombatOver()) { Disengage(); break; }
                    if (Time.time > stateUntil)
                    {
                        Snarl();
                        SetState(State.Threat, Random.Range(0.35f, 0.7f));
                    }
                    break;
                case State.Attack:
                    if (!struck && Time.time >= strikeAt) Strike();
                    if (Time.time > stateUntil)
                    {
                        if (CombatOver()) Disengage();
                        else if (Random.value < 0.35f) { SetState(State.Retreat, Random.Range(0.4f, 0.7f)); circleSide = Random.value < 0.5f ? -1f : 1f; }
                        else SetState(State.Charge, 30f);
                    }
                    break;
            }
        }

        bool TargetValid()
        {
            float lim = Species ? Mathf.Max(Species.AggroRange * 1.8f, 40f) : 40f;
            if (foe != null)
            {
                if (foe.IsDead) return false;
                return Flat(foe.transform.position - transform.position).magnitude < lim + (foeIsHunt ? 25f : 0f) + foe.bodyR;
            }
            if (target == null || target.IsDown) return false;
            return Vector3.Distance(target.transform.position, transform.position) < lim;
        }

        // ================================================================ savas

        /// <summary>Hucuma gecer (tehdit gosterisiyle). Yalnizca savasabilen turler.</summary>
        void Engage(PrimalPlayer p, bool display)
        {
            if (IsDead || p == null || !CanFight) return;
            bool already = Fighting && state != State.Stalk;
            if (!already && ShyJuvenile(p.transform.position)) return;   // yavru annesinin arkasina kacar
            if (target != p || !already) lostSince = -1f;
            foe = null;
            target = p;
            lastCombatT = Time.time;
            Vector2 ct = Species.ChargeTime;
            engageUntil = Time.time + Random.Range(ct.x, ct.y);
            if (already) return;
            PrimalAiStats.Add("human.engage." + SpeciesId);
            // suru avcilari hedefi cevirir: her biri farkli bir aciya yerlesir
            packSlot = 0;
            foreach (var o in All) if (o != this && o.target == p && o.Species == Species) packSlot++;
            circleSide = packSlot % 2 == 0 ? 1f : -1f;
            if (display)
            {
                SetState(State.Threat, Rammer ? Random.Range(1.0f, 1.6f) : Random.Range(0.5f, 0.9f));
                Roar();
                PrimalHud.Label(LabelPos, "!!", new Color(1f, 0.25f, 0.15f), 1.3f);
            }
            else StartCharge();
        }

        bool Fighting
        {
            get
            {
                return state == State.Threat || state == State.Charge || state == State.Attack || state == State.Stalk
                    || state == State.Circle || state == State.Pounce || state == State.Retreat || state == State.Recover;
            }
        }

        float PounceRange { get { return bodyR * 1.5f + 7.5f + TargetR; } }
        float CircleRadius { get { return bodyR * 1.3f + 5f + (packSlot % 3) * 1.2f + TargetR; } }

        void StartCharge()
        {
            struck = false;
            passed = false;
            if (HasTarget)
            {
                // hedefin gidecegi yere nisan al
                Vector3 tp = TargetPos + TargetVel * 0.5f;
                chargeDir = Flat(tp - transform.position).normalized;
            }
            SetState(State.Charge, Rammer ? 4.5f : 30f);
            if (Rammer && lod == 0) PrimalSfx.Play(PrimalSfx.Id.Bleat, EyePos, 0.9f, Voice * 0.6f);
            // av fark eder: kacar ya da (iri ve savasabilen ise) karsi koyar
            if (foe != null && foeIsHunt) foe.HuntedBy(this);
        }

        /// <summary>Hayvana saldirir (av ya da bolge kavgasi). Oyuncu hedefini birakir.</summary>
        void EngageAnimal(PrimalPrey f, bool display, bool hunt)
        {
            if (IsDead || f == null || f.IsDead || f == this || !CanFight) return;
            bool already = Fighting && state != State.Stalk;
            if (!hunt && !already && ShyJuvenile(f.transform.position)) return;   // yavru kavgaya girmez
            if (foe != f)
            {
                lostSince = -1f;
                // karsilikli kavga (av karsi koyuyor / bolge / les kapismasi) sayimi
                if (!hunt) PrimalAiStats.Add("fight." + SpeciesId + "-" + f.SpeciesId);
            }
            target = null;
            foe = f;
            foeIsHunt = hunt;
            lastCombatT = Time.time;
            Vector2 ct = Species.ChargeTime;
            engageUntil = Time.time + Random.Range(ct.x, ct.y) * (hunt ? 1.7f : 1.3f);
            if (already) return;
            packSlot = 0;
            foreach (var o in All) if (o != this && o.foe == f && o.Species == Species) packSlot++;
            circleSide = packSlot % 2 == 0 ? 1f : -1f;
            if (display)
            {
                SetState(State.Threat, Rammer ? Random.Range(1.0f, 1.6f) : Random.Range(0.5f, 0.9f));
                if (lod == 0) Roar(); else lastRoar = Time.time;
            }
            else StartCharge();
        }

        /// <summary>Bir yirtici bu hayvana atildi.</summary>
        void HuntedBy(PrimalPrey pred)
        {
            if (IsDead || pred == null) return;
            if (foe == pred && Fighting) return;
            // iri ve savasabilen: yirticiya karsi koyar, surusu de gelir
            if (CanFight && Health > MaxHealth * FleeFrac && WeightKg > pred.WeightKg * 0.45f && !Fighting && !(IsJuvenile && Guardian != null))
            {
                PrimalAiStats.Add("defend." + SpeciesId + "<" + pred.SpeciesId);
                EngageAnimal(pred, true, false);
                AlarmAnimal(pred);
                return;
            }
            if (Fighting) return;
            chaser = pred;
            if (state == State.Flee) return;
            pendingThreat = pred.transform.position;
            pendingAlarm = true;
            if (fleeAt < 0f) fleeAt = Time.time + Random.Range(0.12f, 0.45f) + AgeReact;
        }

        void StartCircle()
        {
            if (Random.value < 0.3f) circleSide = -circleSide;
            SetState(State.Circle, Random.Range(0.8f, 2.2f));
            attackReadyAt = Mathf.Max(attackReadyAt, Time.time + 0.4f);
        }

        void BeginPounce()
        {
            if (!HasTarget) return;
            bool tiny = WeightKg < 30f;
            if (tiny)
            {
                // kucuk suru: ayni anda yalnizca bir kisi atilir, digerleri cember cizer
                foreach (var o in All)
                    if (o != this && o.Species == Species && !o.IsDead && (o.state == State.Pounce || o.state == State.Attack) && (o.target == target && o.foe == foe))
                    { StartCircle(); attackReadyAt = Time.time + Random.Range(0.6f, 1.2f); return; }
            }
            // kacan avin onune atilir (kovalamacada sicrama suresince avin gidecegi yer)
            bool chase = foe != null && foeIsHunt && foe.state == State.Flee;
            Vector3 tp = TargetPos + TargetVel * (chase ? 0.5f : 0.25f);
            Vector3 to = Flat(tp - transform.position);
            float d = to.magnitude;
            leapFrom = transform.position;
            leapTo = transform.position + to.normalized * Mathf.Max(0f, d - Reach * 0.55f - TargetR * 0.8f);
            leapDur = Mathf.Clamp(d / (RunSpeed * 1.35f * Mathf.Max(0.6f, scale)), 0.32f, 0.75f);
            leapH = 0.35f + bodyR * 0.35f;
            // atilmadan once comelip belli eder (kacma / vurma firsati); yavru daha uzun hazirlanir
            float windUp = (tiny ? 0.42f : 0.28f) + (1f - age01) * 0.3f;
            leapStart = Time.time + windUp;
            if (rig != null) rig.Flinch(transform.right, tiny ? 0.5f : 0.3f);
            struck = false;
            yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
            attackReadyAt = Time.time + (Species ? Species.AttackCooldown : 1.4f);
            SetState(State.Pounce, leapDur + 0.05f + windUp);
            Snarl();
        }

        void Snarl()
        {
            if (lod != 0) return;
            if (Species != null && Species.Roars) PrimalSfx.Play(PrimalSfx.Id.Roar, EyePos, 0.55f, Voice * Random.Range(1.1f, 1.3f));
            else PrimalSfx.Play(PrimalSfx.Id.Bleat, EyePos, 0.6f, Voice * Random.Range(0.55f, 0.7f));
        }

        void Roar()
        {
            if (Time.time - lastRoar < 3f) return;
            lastRoar = Time.time;
            rig.Roar();
            if (Species != null && Species.Roars)
                PrimalSfx.Play(PrimalSfx.Id.Roar, EyePos, Mathf.Clamp(0.6f + bodyR * 0.1f, 0.6f, 1f), Voice);
            else
                PrimalSfx.Play(PrimalSfx.Id.Bleat, EyePos, 0.9f, Voice * 0.7f);
            PrimalFeel.ShakeAt(transform.position, Mathf.Clamp(bodyR * 0.05f, 0.05f, 0.4f), 25f + bodyR * 4f);
        }

        void Disengage()
        {
            target = null;
            rig.Leap = 0f;
            lostSince = -1f;
            var f = foe;
            bool wasHunt = foeIsHunt;
            foe = null;
            if (f != null)
            {
                // les kapismasi: rakip kacti / oldu -> lesi benim
                if (contesting)
                {
                    contesting = false;
                    if (f.IsDead || f.state == State.Flee) { BeginFeed(contestFeed); BindMealNear(contestFeed, true); return; }
                }
                // av dustu: etcil lesin basina gecip yer
                if (f.IsDead && Species != null && Species.Hunts) { BeginFeed(f.CarcassPos); BindMealNear(f.CarcassPos, true); return; }
                // suru avinda: av kacmadiysa suru duzenine (takip) doner
                if (pack != null && pack.Now == PrimalPackHunt.Phase.Rush && !f.IsDead) { SetState(State.Hunt, 999f); return; }
                if (wasHunt && !f.IsDead && pack == null) HuntFailed();
                threat = f.transform.position;
            }
            // savas bitti: "?" yok, kacis yok; surusune sakin doner (PrimalPreyMind.AfterCombat)
            AfterCombat();
        }

        /// <summary>Saldirinin degdigi nokta (bicime gore: burun, kuyruk ucu, govde alti).</summary>
        Vector3 StrikePoint
        {
            get
            {
                Vector3 p = transform.position;
                switch (Style)
                {
                    case 2: return p - transform.forward * bodyR * 1.15f;
                    case 3: return p + transform.forward * bodyR * 0.45f;
                    default: return p + transform.forward * bodyR * 0.95f;
                }
            }
        }

        float Reach { get { return (Species ? Species.AttackRange : 1.5f) * Mathf.Max(1f, scale); } }

        bool InStrikeRange(float mul)
        {
            if (!HasTarget) return false;
            Vector3 d = TargetPos - StrikePoint; d.y = 0;
            return d.magnitude < Reach * mul + 0.4f + TargetR * 0.7f;
        }

        void BeginAttack()
        {
            float cd = Species ? Species.AttackCooldown : 1.5f;
            attackReadyAt = Time.time + cd;
            // hazirlik (telgraf): ture ozel ya da govdeye gore; iri hayvan daha uzun belli eder; yavru beceriksiz ve yavas
            float wind = Species != null && Species.AttackWindup > 0f ? Species.AttackWindup
                       : (Style == 3 ? 0.55f : (Style == 2 ? 0.35f : 0.28f)) + Mathf.Clamp(bodyR * 0.05f, 0f, 0.35f);
            wind += (1f - age01) * 0.3f;
            strikeAt = Time.time + wind;
            struck = false;
            SetState(State.Attack, wind + 0.55f);
            rig.Attack(wind);
            if (lod == 0 && (Style == 1 || Random.value < 0.35f)) Roar();
        }

        void Strike()
        {
            struck = true;
            if (foe != null) { StrikeAnimal(); return; }
            if (target == null) return;
            float dmg = (Species ? Species.AttackDamage : 10f) * AgeDmg * (injury != null ? injury.AttackMul : 1f);
            float kb = (Species ? Species.Knockback : 6f) * Mathf.Lerp(0.5f, 1f, age01);
            PrimalAiStats.Add("human.strike." + SpeciesId);
            if (Style == 3)
            {
                // ezme: altindaki/onundeki herkes
                PrimalFeel.ShakeAt(StrikePoint, 0.6f, 30f);
                PrimalFx.Burst(StrikePoint, Vector3.up, PrimalFx.Dust, 22, 0.6f, 6f, 1f, 0.8f);
                PrimalSfx.Play(PrimalSfx.Id.Thud, StrikePoint, 1f, 0.6f);
                foreach (var p in PrimalPlayer.All)
                {
                    Vector3 d = p.transform.position - StrikePoint; d.y = 0;
                    if (d.magnitude < Reach * 1.2f + 0.5f)
                        p.TakeDamage(dmg, d.normalized * kb + Vector3.up * kb * 0.5f);
                }
                return;
            }
            // yavru: kotu zamanlama / nisan, sik iskalar
            bool clumsy = age01 < 1f && Random.value < (1f - age01) * 0.6f;
            if (clumsy || !InStrikeRange(1.35f * Mathf.Lerp(0.7f, 1f, age01)))
            {
                PrimalSfx.Play(PrimalSfx.Id.Whoosh, StrikePoint, 0.8f, 0.6f / Mathf.Sqrt(Mathf.Max(0.5f, bodyR)));
                PrimalAiStats.Add("human.miss." + SpeciesId);
                return;
            }
            Vector3 dir = target.transform.position - transform.position; dir.y = 0; dir.Normalize();
            if (Style == 2) dir = (dir + transform.right * Mathf.Sign(Vector3.Dot(dir, transform.right))).normalized;
            target.TakeDamage(dmg, dir * kb + Vector3.up * kb * 0.45f);
            PrimalAiStats.Add("human.hit." + SpeciesId);
            PrimalSfx.Play(PrimalSfx.Id.Thud, target.transform.position, 0.9f, 0.9f);
            PrimalFx.Burst(target.transform.position + Vector3.up, dir, PrimalFx.Dust, 8, 0.25f, 3f, 0.6f, 0.5f);
        }

        /// <summary>Hayvana vurus: hasar, savrulma; dusen les olur (oyuncuya para yok).</summary>
        void StrikeAnimal()
        {
            if (foe == null || foe.IsDead) return;
            float dmg = (Species ? Species.AttackDamage : 10f) * AnimalDamageMul * Mathf.Max(1f, scale) * AgeDmg * (injury != null ? injury.AttackMul : 1f);
            float kb = Species ? Species.Knockback : 6f;
            Vector3 fp = foe.transform.position;
            if (age01 < 1f && Random.value < (1f - age01) * 0.6f)
            {
                if (lod == 0) PrimalSfx.Play(PrimalSfx.Id.Whoosh, StrikePoint, 0.8f, 0.6f / Mathf.Sqrt(Mathf.Max(0.5f, bodyR)));
                return;
            }
            if (Style == 3)
            {
                Vector3 sd = Flat(fp - StrikePoint);
                if (lod == 0)
                {
                    PrimalFx.Burst(StrikePoint, Vector3.up, PrimalFx.Dust, 16, 0.6f, 6f, 1f, 0.8f);
                    PrimalSfx.Play(PrimalSfx.Id.Thud, StrikePoint, 1f, 0.6f);
                }
                if (sd.magnitude < Reach * 1.2f + 0.5f + foe.bodyR * 0.7f) foe.TakeAnimalHit(this, dmg, sd.normalized, kb);
                return;
            }
            if (!InStrikeRange(1.35f))
            {
                if (lod == 0) PrimalSfx.Play(PrimalSfx.Id.Whoosh, StrikePoint, 0.8f, 0.6f / Mathf.Sqrt(Mathf.Max(0.5f, bodyR)));
                return;
            }
            Vector3 dir = Flat(fp - transform.position).normalized;
            if (Style == 2) dir = (dir + transform.right * Mathf.Sign(Vector3.Dot(dir, transform.right))).normalized;
            if (lod == 0) PrimalSfx.Play(PrimalSfx.Id.Thud, fp, 0.9f, 0.8f);
            foe.TakeAnimalHit(this, dmg, dir, kb);
        }

        /// <summary>Baska bir hayvandan darbe yedi.</summary>
        public void TakeAnimalHit(PrimalPrey attacker, float dmg, Vector3 dir, float kb)
        {
            if (IsDead || attacker == null) return;
            Health -= dmg;
            PrimalWounds.OnAnimalHit(this, attacker, dir, dmg);   // saldiriya uyan yara deseni + kan (deri acildiysa)
            // savrulma: agir saldiran hafif kurbani daha cok firlatir
            float massK = Mathf.Clamp(Mathf.Sqrt(attacker.WeightKg / Mathf.Max(1f, WeightKg)), 0.15f, 2.2f);
            dodgeVel += dir * kb * massK * 0.8f;
            rig.Flinch(dir, Mathf.Clamp(massK, 0.35f, 1.4f));
            if (lod == 0)
            {
                Vector3 hp = transform.position + Vector3.up * hipH - dir * bodyR * 0.5f;
                PrimalSfx.Play(PrimalSfx.Id.Flesh, hp, 0.8f, 0.9f);
            }
            if (Health <= 0f) { DieByAnimal(attacker, dir); return; }
            WoundFromAnimal(attacker, dmg, transform.position + Vector3.up * hipH - dir * bodyR * 0.5f);

            threat = attacker.transform.position;
            // rakip (beni avlamiyor: bolge / les kavgasi) karsisinda yari canda pes eder; avlanan ise esigine kadar direnir
            bool rival = !(attacker.foe == this && attacker.foeIsHunt);
            bool wounded = Health < MaxHealth * (rival ? Mathf.Max(FleeFrac, 0.45f) : FleeFrac);
            if (CanFight && !wounded && !(IsJuvenile && Guardian != null))
            {
                // karsilik verir; surusu de gelir
                if (foe != attacker || !Fighting)
                {
                    if (state == State.Stalk) state = State.Walk;
                    EngageAnimal(attacker, !Fighting, false);
                }
                engageUntil = Mathf.Max(engageUntil, Time.time + 5f);
                AlarmAnimal(attacker);
            }
            else
            {
                // yenildi: gercekten kacar, birkac sn geri donmez (yarali: oyuncular bitirirse tam para)
                if (Fighting || contesting) PrimalAiStats.Add("yield." + SpeciesId);
                FleeFrom(attacker.transform.position, Random.Range(5f, 8f), true);
                Alarm(attacker.transform.position, 0.7f, null);
                chaser = attacker;
                speed = Mathf.Max(speed, RunSpeed * 0.5f);
                if (lod == 0) PrimalSfx.Play(PrimalSfx.Id.Bleat, EyePos, 0.9f, Random.Range(0.95f, 1.15f) * Voice);
            }
        }

        /// <summary>Surudeki savasabilen yetiskinler saldiran hayvana yuklenir; digerleri kacar.</summary>
        void AlarmAnimal(PrimalPrey attacker)
        {
            if (Herd == null) return;
            foreach (var o in Herd.Members)
            {
                if (o == null || o == this || o.IsDead) continue;
                if ((o.transform.position - transform.position).sqrMagnitude > 45f * 45f) continue;
                if (o.CanFight && o.Health > o.MaxHealth * o.FleeFrac && !(o.IsJuvenile && o.Guardian != null))
                {
                    if (!o.Fighting || o.state == State.Stalk) o.EngageAnimal(attacker, Random.value < 0.5f, false);
                    continue;
                }
                if (o.state == State.Flee || o.fleeAt > 0f) continue;
                o.chaser = attacker;
                o.pendingThreat = attacker.transform.position;
                o.pendingAlarm = false;
                o.fleeAt = Time.time + Random.Range(0.15f, 0.6f) + o.WakeDelay + o.AgeReact;
            }
        }

        void DieByAnimal(PrimalPrey killer, Vector3 dir)
        {
            IsDead = true;
            Health = 0f;
            All.Remove(this);
            rig.enabled = true;
            PrimalAiStats.Add("kill." + killer.SpeciesId + ">" + SpeciesId);
            if (injury != null) injury.MarkKilled();
            if (PrimalInjury.LogWounds) Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, null, "{0}", "[PrimalPrey] " + name + " OLDU (hayvan: " + killer.SpeciesId + ")");
            PrimalAiStats.Add("killT." + PrimalEcology.TimeBucket);
            PrimalAiStats.Note(killer.DisplayName + " oldurdu: " + DisplayName + (IsJuvenile ? " (yavru)" : ""));
            if (lod == 0)
            {
                PrimalSfx.Play(PrimalSfx.Id.Bleat, EyePos, 1f, 0.72f * Voice);
                if (bodyR > 2f) PrimalSfx.Play(PrimalSfx.Id.Thud, transform.position, 1f, 0.5f);
            }
            Alarm(killer.transform.position, 0.4f, null);
            rig.GoRagdoll(transform.forward * speed * 0.6f + dir * 1.5f, dir);
            PrimalBodyFall.Watch(gameObject, rig.HipsBody, WeightKg);

            // yirticinin artigi: les yiyiciligi odullendirilir ama avlamak kadar degil (yirtici da basinda bekler)
            float weight = Species ? Species.WeightKg : 100f;
            var carcass = gameObject.AddComponent<PrimalCarcass>();
            carcass.Species = Species;
            carcass.WeightKg = weight * scale * scale * scale;
            carcass.Value = Species ? Mathf.Max(1, Mathf.RoundToInt(Species.Value * ScavengeValue)) : 1;
            carcass.NameOverride = DisplayName + " (yırtıcı artığı)";
        }

        void BeginFeed(Vector3 at)
        {
            foe = null;
            target = null;
            meal = null;
            feedAt = at;
            feedFace = at;
            failedHunts = 0;
            lostSince = -1f;
            PrimalAiStats.Add("feed." + SpeciesId);
            SetState(State.Feed, Random.Range(25f, 45f));
            if (Species) nextHuntAt = Time.time + Random.Range(Species.HuntInterval.x, Species.HuntInterval.y) * 1.5f;
        }

        // ================================================================ ekoloji: av, kavga, yurt

        /// <summary>Sakin hallerde (otlama/yuruyus): suru gezisi, av, bolge kavgasi, yurda donus. Durum degistiyse true.</summary>
        bool CalmChecks()
        {
            if (RescueToLand()) return true;
            if (Herd != null && Herd.Now != PrimalHerd.Phase.Home) { WakeUp(); BeginTravel(); return true; }
            if (Time.time < nextEcoCheck) return false;
            nextEcoCheck = Time.time + Random.Range(1.5f, 2.6f);
            // uyurken av / kavga yok; caresiz (cok ac, avi basarisiz) yirtici ise uyanip avlanir
            if (state == State.Sleep)
            {
                if (!Desperate) return false;
                WakeUp();
                PrimalAiStats.Add("wake.desperate." + SpeciesId);
            }
            // av ve kavga yalnizca oyuncularin gorebilecegi yerde (uzakta nufus bosuna erimesin)
            if (lod <= 1 && (SpotAmbusher() || TryContestKill() || TryScavenge() || TryHunt() || TryAmbush() || TryClash())) return true;
            if (Herd != null)
            {
                float dh = Flat(Herd.Home - transform.position).magnitude;
                if (dh > Herd.HomeRadius * 1.8f + 30f) { BeginTravel(); return true; }
            }
            return false;
        }

        void BeginTravel()
        {
            bool homing = Herd == null || Herd.Now == PrimalHerd.Phase.Home;
            SetState(State.Travel, homing ? 150f : 900f);
            travelPace = 1f;
            lying = false;
            if (sentinelUntil > 0f && Herd != null) Herd.DropSentinel(this);
        }

        void ThinkTravel()
        {
            if (Herd == null) { SetState(State.Graze, 3f); return; }
            Vector3 pos = transform.position;
            if (Time.time > stateUntil)
            {
                // yurda varamadi (su/ucurum): yurdu biraz buraya kaydir
                if (Herd.Now == PrimalHerd.Phase.Home && Herd.Leader == this) Herd.Home = PrimalEcology.OnLand(pos, 30f) ? Vector3.Lerp(Herd.Home, pos, 0.5f) : PrimalEcology.ToLand(Herd.Home);
                SetState(State.Graze, Random.Range(3f, 6f));
                return;
            }
            switch (Herd.Now)
            {
                case PrimalHerd.Phase.Home:
                    walkTarget = Herd.Center;
                    travelPace = 1f;
                    if (Flat(Herd.Center - pos).magnitude < Herd.CenterRadius * 0.6f) ChooseActivity();
                    break;
                case PrimalHerd.Phase.ToWater:
                case PrimalHerd.Phase.Return:
                case PrimalHerd.Phase.Move:
                    if (Herd.Leader == this)
                    {
                        if (Herd.RouteIdx >= Herd.Route.Count) { Herd.LeaderArrived(Time.time); break; }
                        Vector3 wp = Herd.Route[Herd.RouteIdx];
                        bool last = Herd.RouteIdx == Herd.Route.Count - 1;
                        float reach = last ? 1.5f + bodyR * 0.9f : 4f + bodyR;
                        if (Flat(wp - pos).magnitude < reach) { Herd.RouteIdx++; break; }
                        walkTarget = wp;
                        // arkada kalanlari bekle (otlak degistirirken agir aksak)
                        travelPace = Herd.Now == PrimalHerd.Phase.Move ? 0.55f : 1f;
                        foreach (var m in Herd.Members)
                            if (m != null && m != this && !m.IsDead && (m.transform.position - pos).sqrMagnitude > 32f * 32f) { travelPace = 0.45f; break; }
                    }
                    else
                    {
                        var pred = Herd.Predecessor(this) ?? Herd.Leader;
                        if (pred == null || pred == this) { travelPace = 0f; break; }
                        Vector3 pp = pred.transform.position, pf = pred.transform.forward;
                        Vector3 slot = pp - pf * (pred.bodyR + bodyR + 1.2f);
                        if (Species != null && !Species.SingleFile)
                            slot += pred.transform.right * ((Herd.IndexOf(this) % 2 == 0) ? 1f : -1f) * (bodyR + 1f);
                        walkTarget = slot;
                        float d = Flat(slot - pos).magnitude;
                        travelPace = d < 0.8f ? 0f : Mathf.Clamp(d / 5f, 0.35f, 1.7f);
                    }
                    break;
                case PrimalHerd.Phase.Drinking:
                    {
                        Vector3 spot = Herd.DrinkSpot(this);
                        walkTarget = spot;
                        float d = Flat(spot - pos).magnitude;
                        travelPace = Mathf.Clamp(d / 4f, 0.35f, 1f);
                        if (d < 1.2f + bodyR * 0.25f) { SetState(State.Drink, 120f); lying = false; drinkCreep = 0f; mouthDist = 9f; mouthCheckAt = 0f; drinkFarT = 0f; }
                    }
                    break;
            }
        }

        /// <summary>Ayni anda suren hayvan-hayvan catisma sayisi (farkli hedefler).</summary>
        static int ActiveAnimalFights()
        {
            if (Time.time < fightsCountAt) return fightsCount;
            fightsCountAt = Time.time + 0.5f;
            fightFoes.Clear();
            foreach (var p in All) if (p.foe != null && !p.foe.IsDead) fightFoes.Add(p.foe.Herd != null ? (object)p.foe.Herd : p.foe);
            fightsCount = fightFoes.Count;
            return fightsCount;
        }
        static float fightsCountAt = -1f;
        static int fightsCount;
        static readonly HashSet<object> fightFoes = new HashSet<object>();

        bool TryHunt()
        {
            if (Species == null || !Species.Hunts || !CanFight || pack != null) return false;
            if (Time.time < nextHuntAt || Health < MaxHealth * 0.6f) return false;
            // normal duzen: aksam / gece avlanir; gunduz ancak caresizken (cok ac + avi basarisiz)
            if (!MayHunt) return false;
            // bedava et: yakinda les varsa ava cikmadan once onu yer (caresiz degilse)
            if (!Desperate) { nextScavengeAt = 0f; if (TryScavenge()) return true; }
            // tok yirtici avlanmaz (dinlenir); suru avcisinda avi onder baslatir, digerleri katilir
            if (PackCapable)
            {
                if (Herd.Leader == this) return TryPackHunt();
                var ld = Herd.Leader;
                if (ld != null && (ld.transform.position - transform.position).sqrMagnitude < 90f * 90f) return false;
            }
            if (Hunger < 0.45f) return false;
            if (ActiveAnimalFights() >= MaxAnimalFights) { nextHuntAt = Time.time + Random.Range(15f, 30f); return false; }
            float range = Mathf.Max(70f, Species.SightRange * 2f);
            float maxW = Species.PreyWeight.y * RiskK;      // caresiz: daha iri / riskli av
            Vector3 pos = transform.position;
            PrimalPrey best = null; float bs = float.MaxValue;
            foreach (var o in All)
            {
                if (o == this || o.IsDead || o.Species == null || o.Species == Species) continue;
                float w = o.WeightKg;
                if (w < Species.PreyWeight.x || w > maxW) continue;
                float d = Flat(o.transform.position - pos).magnitude;
                if (d > range) continue;
                float s = PreyScore(o, d);
                if (s < bs) { bs = s; best = o; }
            }
            // caresiz yirtici insani da av sayar (yakinda ve hayvandan kolay gorunuyorsa)
            if (Desperate && HumanIsPrey)
            {
                var hp = ClosestPlayer(pos, Mathf.Max(SmellRange, range * 0.8f));
                if (hp != null && Flat(hp.transform.position - pos).magnitude * 0.8f < bs)
                {
                    nextHuntAt = Time.time + Random.Range(Species.HuntInterval.x, Species.HuntInterval.y);
                    CountHunt("insan");
                    HumanAttack(hp, "desperate-hunt");
                    return true;
                }
            }
            if (best == null)
            {
                nextHuntAt = Time.time + Random.Range(8f, 16f);
                return Prowl();     // av yok: av surusune dogru dolas
            }
            nextHuntAt = Time.time + Random.Range(Species.HuntInterval.x, Species.HuntInterval.y);
            CountHunt(best.SpeciesId);
            StartHunt(best);
            HuntWithPack(best);
            return true;
        }

        /// <summary>Suru avcilari birlikte kusatir.</summary>
        void HuntWithPack(PrimalPrey best)
        {
            Vector3 pos = transform.position;
            if (Herd != null)
                foreach (var m in Herd.Members)
                    if (m != null && m != this && !m.IsDead && !m.IsUpset && (m.transform.position - pos).sqrMagnitude < 70f * 70f)
                    {
                        m.nextHuntAt = nextHuntAt;
                        m.StartHunt(best);
                    }
        }

        // ================================================================ pusu (su basinda bekleyen yirtici)

        /// <summary>Yirtici: yakindaki bir su noktasinin yaninda siper alip icmeye gelen avi bekler.</summary>
        bool TryAmbush()
        {
            if (Species == null || !Species.Hunts || !CanFight || Time.time < nextAmbushAt || pack != null) return false;
            nextAmbushAt = Time.time + Random.Range(25f, 60f);
            // pusu yalniz avcilarin isi (suru avcilari birlikte kusatir); tok olan pusu kurmaz; av saati disinda (caresiz degilse) yok
            if (PackCapable || Hunger < 0.4f || !MayHunt) return false;
            if (Health < MaxHealth * 0.6f || foe != null || Random.value > 0.5f) return false;
            var m = PrimalEcology.Map;
            if (m == null || m.WaterPoints == null || m.WaterPoints.Length == 0) return false;
            Vector3 pos = transform.position;
            // avin su icmeye geldigi (otcul suru olan) en yakin nokta
            int bi = -1; float bs = float.MaxValue;
            for (int i = 0; i < m.WaterPoints.Length; i++)
            {
                Vector3 w = m.WaterPoints[i];
                float d = Flat(w - pos).magnitude;
                if (d > 320f) continue;
                float sc = d - (PreyNear(w, 90f) ? 120f : 0f);
                if (sc < bs) { bs = sc; bi = i; }
            }
            if (bi < 0) return false;
            Vector3 face = m.WaterFacing != null && bi < m.WaterFacing.Length ? Flat(m.WaterFacing[bi]).normalized : Flat(m.WaterPoints[bi] - pos).normalized;
            if (face.sqrMagnitude < 0.1f) face = Vector3.forward;
            Vector3 side = Vector3.Cross(Vector3.up, face);
            for (int tries = 0; tries < 6; tries++)
            {
                Vector3 sp = m.WaterPoints[bi] - face * Random.Range(11f, 20f) + side * Random.Range(-10f, 10f);
                float h; Vector3 n;
                if (!PrimalWorld.GroundHeight(sp, out h, out n)) continue;
                sp.y = h;
                if (Unsafe(sp, h, 30f)) continue;
                ambushSpot = sp; ambushFace = face;
                float travel = Flat(sp - pos).magnitude / Mathf.Max(0.5f, WalkSpeed * scale * 0.85f);
                SetState(State.Ambush, travel + Random.Range(55f, 95f));
                ambushScan = Time.time + 1f;
                return true;
            }
            return false;
        }

        bool PreyNear(Vector3 p, float r)
        {
            foreach (var o in All)
            {
                if (o == this || o.IsDead || o.Species == null || o.Species == Species) continue;
                float w = o.WeightKg;
                if (w < Species.PreyWeight.x || w > Species.PreyWeight.y) continue;
                if (Flat(o.transform.position - p).sqrMagnitude < r * r) return true;
            }
            return false;
        }

        void ThinkAmbush()
        {
            if (Time.time > stateUntil || foe != null)
            {
                nextAmbushAt = Time.time + Random.Range(90f, 180f);
                SetState(State.Graze, Random.Range(3f, 6f));
                return;
            }
            if (lod > 1 || Time.time < ambushScan) return;
            ambushScan = Time.time + 0.3f;
            Vector3 pos = transform.position;
            if (Flat(ambushSpot - pos).magnitude > 3f + bodyR) return;     // henuz yerlesmedi
            PrimalPrey best = null; float bs = float.MaxValue;
            float strike = PounceRange * 2.4f + 6f;
            foreach (var o in All)
            {
                if (o == this || o.IsDead || o.Species == null || o.Species == Species || o.Fighting) continue;
                float w = o.WeightKg;
                if (w < Species.PreyWeight.x || w > Species.PreyWeight.y) continue;
                float d = Flat(o.transform.position - pos).magnitude;
                if (d > strike) continue;
                if (o.state == State.Flee || o.state == State.Alert) continue;     // tetikte olana atilmaz
                float s = d * (o.state == State.Drink ? 0.6f : 1f) * (o.Health < o.MaxHealth * 0.6f ? 0.6f : 1f) * (o.Herd == null || o.Herd.AliveCount <= 2 ? 0.75f : 1f);
                if (s < bs) { bs = s; best = o; }
            }
            if (best == null) return;
            AmbushBurst(best);
        }

        /// <summary>Siperden firlar: ava dogru atilir, suru avcilari da gelir.</summary>
        void AmbushBurst(PrimalPrey prey)
        {
            nextHuntAt = Time.time + Random.Range(Species.HuntInterval.x, Species.HuntInterval.y);
            nextAmbushAt = Time.time + Random.Range(90f, 180f);
            CountHunt(prey.SpeciesId + " (pusu)");
            EngageAnimal(prey, false, true);
            HuntWithPack(prey);
        }

        /// <summary>Su icen / otlayan hayvan yakinda gizlenen yirticiyi fark edebilir: surusu kacar, pusu patlar.</summary>
        bool SpotAmbusher()
        {
            if (Species == null || state == State.Flee || Fighting) return false;
            Vector3 pos = transform.position;
            foreach (var o in All)
            {
                if (o.state != State.Ambush || o.IsDead || o.Species == Species) continue;
                float d = Flat(o.transform.position - pos).magnitude;
                if (d > 22f + o.bodyR) continue;
                if (Random.value > 0.2f) continue;
                Startle(o.transform.position, true);
                o.nextAmbushAt = Time.time + Random.Range(60f, 120f);
                if (d < o.PounceRange * 2.4f + 6f && o.Species.Hunts) o.AmbushBurst(this);   // bozulan pusu: yine de atilir
                else o.SetState(State.Graze, 3f);
                return true;
            }
            return false;
        }

        void StartHunt(PrimalPrey f)
        {
            float d = Flat(f.transform.position - transform.position).magnitude;
            if (Pouncer && d > 16f + bodyR * 2f + f.bodyR)
            {
                // sinsice yaklas (pusu)
                target = null; foe = f; foeIsHunt = true;
                Vector2 ct = Species.ChargeTime;
                engageUntil = Time.time + Random.Range(ct.x, ct.y) * 1.7f + 14f;
                SetState(State.Stalk, Random.Range(8f, 14f));
                return;
            }
            EngageAnimal(f, false, true);
        }

        bool TryClash()
        {
            if (Species == null || !CanFight || Species.Territorial <= 0f || Time.time < nextClashAt) return false;
            nextClashAt = Time.time + Random.Range(40f, 80f);
            if (Health < MaxHealth * 0.7f || Random.value > Species.Territorial * 0.5f) return false;
            if (ActiveAnimalFights() >= MaxAnimalFights) return false;
            Vector3 pos = transform.position;
            float range = 26f + bodyR * 2f;
            PrimalPrey best = null; float bd = float.MaxValue;
            foreach (var o in All)
            {
                if (o == this || o.IsDead || !o.CanFight || o.Species == null) continue;
                if (o.Herd != null && o.Herd == Herd) continue;
                if (o.IsUpset || o.Health < o.MaxHealth * 0.6f) continue;
                // av degil, denk rakip (cok kucuk ya da cok iri olana bulasmaz)
                float ratio = o.WeightKg / Mathf.Max(1f, WeightKg);
                if (ratio < 0.3f || ratio > 3.5f) continue;
                if (Species.Hunts && o.WeightKg >= Species.PreyWeight.x && o.WeightKg <= Species.PreyWeight.y && o.Temper != PreyTemper.Aggressive) continue;
                float d = Flat(o.transform.position - pos).magnitude - o.bodyR;
                if (d > range || d > bd) continue;
                bd = d; best = o;
            }
            if (best == null) return false;
            // karsilikli gosteri: kukreme, sonra hucum
            EngageAnimal(best, true, false);
            best.nextClashAt = Time.time + Random.Range(60f, 120f);
            best.EngageAnimal(this, true, false);
            return true;
        }

        /// <summary>Zirha vurdu: hasar yok ama hayvan tepki verir.</summary>
        public void ArmorHit(Transform attacker)
        {
            if (IsDead) return;
            rig.Flinch(transform.right, 0.4f);
            var p = attacker != null ? attacker.GetComponent<PrimalPlayer>() : null;
            if (IsPredator && p != null) Grudge(p, true);
            if (CanFight && p != null) Engage(p, true);
            else Startle(attacker != null ? attacker.position : transform.position - transform.forward * 5f, true);
        }

        // ================================================================ urkme

        /// <summary>Kacisi baslatir (savasan turlerde hucum). alarm=true ise suru tepki verir.</summary>
        public void Startle(Vector3 from, bool alarm)
        {
            if (IsDead) return;
            if (Fighting) return;
            if (IsPredator && Health > MaxHealth * FleeFrac)
            {
                // yirtici: urkuten insansa ya kinle saldirir (insan onu avliyor: mizrak attı) ya da sessizce uzaklasir
                var hp = ClosestPlayer(from, 30f);
                if (hp != null)
                {
                    if (Time.time - huntedByHumanAt < 3f) Grudge(hp, true);
                    if (PredatorMeetsHuman(hp, Vector3.Distance(hp.transform.position, transform.position))) return;
                }
            }
            else if (Temper == PreyTemper.Aggressive && CanFight && Health > MaxHealth * FleeFrac)
            {
                // saldirgan (yirtici olmayan: gergedan) urkmez, gelir
                var p = ClosestPlayer(from, 25f);
                if (p != null) { Engage(p, true); return; }
            }
            FleeFrom(from, 0f, true);
            if (alarm) Alarm(from, 0.7f, null);
        }

        /// <summary>Cani bu oranin altina dusunce kacar. Yavru cok daha erken.</summary>
        float FleeFrac
        {
            get
            {
                float b = Species ? Species.FleeHealth : 0.3f;
                if (injury != null && b < 1f) b = Mathf.Min(0.95f, b + injury.FleeBonus);   // kirik bacak / kansiz erken kacar
                return IsJuvenile ? Mathf.Max(b, Mathf.Lerp(0.8f, 0.45f, Mathf.InverseLerp(0.3f, 0.75f, age01))) : b;
            }
        }

        static PrimalPlayer ClosestPlayer(Vector3 p, float max)
        {
            PrimalPlayer best = null;
            float bd = max;
            foreach (var pl in PrimalPlayer.All)
            {
                if (pl.IsDown) continue;
                float d = Vector3.Distance(pl.transform.position, p);
                if (d < bd) { bd = d; best = pl; }
            }
            return best;
        }

        /// <summary>Ses: mizrak saplandi vb. Yakindakiler kacar, uzaktakiler kulak kabartir.</summary>
        public static void Noise(Vector3 point, float radius, Transform source)
        {
            Vector3 from = source != null ? source.position : point;
            foreach (var p in All.ToArray())
            {
                float d = Vector3.Distance(p.transform.position, point) - p.bodyR;
                if (d < radius) p.Startle(from, true);
                else if (d < radius * 2.2f) { p.threat = point; p.Awareness = Mathf.Max(p.Awareness, 0.6f); }
            }
        }

        /// <summary>Mizrak havada yakindan gecti (iskalandi bile olsa urker).</summary>
        public static void SpearPass(Vector3 a, Vector3 b, Transform source)
        {
            foreach (var p in All.ToArray())
            {
                Vector3 c = p.transform.position + Vector3.up * p.hipH;
                Vector3 ab = b - a;
                float t = Mathf.Clamp01(Vector3.Dot(c - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-5f));
                float d = Vector3.Distance(c, a + ab * t);
                // tepki suresi: mizrak isabet edecekse once vurur, iskalarsa hayvan bir an sonra firlar
                if (d < 4f + p.bodyR && p.state != State.Flee && p.fleeAt < 0f)
                {
                    p.pendingThreat = source != null ? source.position : a;
                    p.pendingAlarm = true;
                    p.fleeAt = Time.time + Random.Range(0.22f, 0.38f) + p.AgeReact;
                    if (source != null && p.IsPredator) p.huntedByHumanAt = Time.time + p.AgeReact + 0.4f;   // insan onu avliyor
                }
            }
        }

        /// <summary>
        /// Ucan mizrak her karede bildirir. Hayvan mizragi gorup (farkindaysa) karar verir:
        ///  kucuk/cevik turler ara sira yana sicrar; buyukler govdeyle kacamaz ama
        ///  ust uste cok mizrak atilinca kafaya gelen mizraktan basini yana ceker.
        /// </summary>
        public static void SpearIncoming(int spearId, Vector3 tip, Vector3 vel, Transform owner)
        {
            float v2 = vel.sqrMagnitude;
            if (v2 < 1f) return;
            foreach (var p in All)
            {
                if (p.IsDead || p.lastSpearId == spearId) continue;
                Vector3 c = p.transform.position + Vector3.up * p.hipH;
                Vector3 rel = c - tip;
                if (rel.sqrMagnitude > 70f * 70f) continue;
                float t = Vector3.Dot(rel, vel) / v2;           // en yakin ana kadar sure
                if (t < 0f || t > 0.9f) continue;
                Vector3 close = tip + vel * t + Vector3.down * PrimalSpear.Gravity * 0.5f * t * t;
                float miss = Vector3.Distance(close, c);
                if (miss > p.bodyR * 1.1f + 1.2f) continue;
                p.lastSpearId = spearId;
                p.spearPressure += 1f;
                p.ConsiderDodge(close, vel, t);
            }
        }

        /// <summary>0 kucuk (&lt;70 kg): kisa yana siçrayis; 1 orta: nadir hafif egilme; 2 buyuk (&gt;=800 kg): yalniz basini oynatir.</summary>
        int DodgeClass { get { float w = WeightKg; return w < 70f ? 0 : (w < 800f ? 1 : 2); } }
        float nextDodgeOk;
        float dodgeStartT = -10f, dodgeDur = 0.4f, dodgeDist;
        float hopT0 = -10f, hopDur = 0.4f, hopAmp;

        void ConsiderDodge(Vector3 hitPoint, Vector3 vel, float tImpact)
        {
            if (Time.time < nextDodgeOk || dodgeAt > 0f) return;                 // ardisik atislarda tekrar kacmaz
            // habersiz / otlarken / paniginde duz kacarken kacinmaz
            bool panic = state == State.Flee && speed > RunSpeed * scale * 0.5f;
            bool aware = Awareness > 0.6f || Fighting || state == State.Alert;
            if (!aware || panic || state == State.Pounce || state == State.Attack || state == State.Drink) return;
            int cls = DodgeClass;
            float react = cls == 0 ? Random.Range(0.17f, 0.26f) : (cls == 1 ? Random.Range(0.24f, 0.34f) : Random.Range(0.3f, 0.45f));
            react += (1f - age01) * 0.15f;                                         // yavru gec tepki verir
            if (age01 < 1f && Random.value > age01) return;                        // ... ve cogu kez hic
            if (tImpact < react + 0.14f) return;                                  // cok yakin: tepki suresi yetmez
            if (vel.magnitude > 32f && tImpact < 0.5f) return;                    // hizli ve yakin mizrak
            Vector3 side = Vector3.Cross(Vector3.up, vel).normalized;
            Vector3 off = Flat(transform.position - hitPoint);
            float s = Vector3.Dot(off, side) >= 0f ? 1f : -1f;
            float chance;
            dodgeHead = false;
            if (cls == 0)
            {
                chance = Mathf.Min(0.34f, 0.2f + (Fighting ? 0.06f : 0f) + spearPressure * 0.04f);
                dodgeDist = Mathf.Clamp(0.45f + bodyR * 0.45f, 0.55f, 0.9f);
                dodgeDur = 0.34f;
                nextDodgeOk = Time.time + Random.Range(4.5f, 7f);
            }
            else if (cls == 1)
            {
                chance = Mathf.Min(0.16f, 0.06f + spearPressure * 0.03f);
                dodgeDist = Mathf.Clamp(0.25f + bodyR * 0.08f, 0.3f, 0.45f);
                dodgeDur = 0.5f;
                nextDodgeOk = Time.time + Random.Range(8f, 12f);
            }
            else
            {
                // dev: govde oynamaz; yalniz kafaya gelen ve ust uste atilan mizrakta basini hafifce ceker
                if (spearPressure < 2f || rig.HeadBone == null) return;
                float headMiss = Vector3.Distance(hitPoint, rig.HeadBone.position);
                if (headMiss > Mathf.Max(0.9f, bodyR * 0.35f)) return;
                chance = 0.3f;
                dodgeHead = true;
                s = Vector3.Dot(Flat(rig.HeadBone.position - hitPoint), side) >= 0f ? 1f : -1f;
                nextDodgeOk = Time.time + Random.Range(9f, 14f);
            }
            if (Random.value > chance) return;
            dodgeDir = side * s;
            dodgeAt = Time.time + react;
            // kisa hazirlik: comelip yaylanir (kucuk turler)
            if (cls == 0 && rig != null) rig.Flinch(dodgeDir, 0.22f);
        }

        void DoDodge()
        {
            if (IsDead) return;
            if (dodgeHead)
            {
                float local = Vector3.Dot(dodgeDir, transform.right) >= 0f ? 1f : -1f;
                rig.HeadDodge(local);
                return;
            }
            dodgeStartT = Time.time;
            if (DodgeClass == 0)
            {
                hopT0 = Time.time; hopDur = dodgeDur; hopAmp = 0.45f;
                PrimalFx.Burst(transform.position, Vector3.up - dodgeDir, PrimalFx.Dust, 3, 0.15f, 1.6f, 0.45f, 0.35f);
            }
            else rig.Flinch(-dodgeDir, 0.25f);
            if (Awareness < 1f) Awareness = 1f;
        }

        void Alarm(Vector3 from, float maxDelay, PrimalPlayer fightTarget)
        {
            foreach (var o in All)
            {
                if (o == this || o.IsDead) continue;
                if (o.Species != Species) continue;   // yalnizca kendi turu
                if ((o.transform.position - transform.position).sqrMagnitude > 45f * 45f) continue;
                if (fightTarget != null && o.CanFight)
                {
                    // savunan suru: yetiskinler birlikte hucum eder
                    if (!o.Fighting || o.state == State.Stalk) o.Engage(fightTarget, Random.value < 0.5f);
                    continue;
                }
                if (o.state == State.Flee || o.fleeAt > 0f) continue;
                o.pendingThreat = from;
                o.pendingAlarm = false;
                // uyuyan / yatan gec kalkar: geride kalan avcinin payi olur
                o.fleeAt = Time.time + Random.Range(0.15f, maxDelay) + o.WakeDelay;
            }
        }

        void PickWalkTarget()
        {
            Vector3 pos = transform.position;
            Vector3 herd = Vector3.zero; int n = 0;
            var mates = Herd != null ? Herd.Members : All;
            foreach (var o in mates)
            {
                if (o == null || o == this || o.IsDead || o.Species != Species) continue;
                if ((o.transform.position - pos).sqrMagnitude < 40f * 40f) { herd += o.transform.position; n++; }
            }
            Vector3 c = pos;
            if (n > 0) c = Vector3.Lerp(c, herd / n, 0.5f);
            float wander = 10f + bodyR * 2f;
            if (Species != null && Species.Hunts && Random.value < 0.4f) wander *= 2.6f;   // yirtici bolgesini gezer
            // yavru: annesinin (surunun en iri yetiskini) dibinden ayrilmaz
            var g = Guardian;
            if (g != null) { c = g.transform.position; wander = 3f + bodyR * 2f + g.bodyR; }
            // yumusak tasma: otlaktan (yirticida yurttan) uzaklastikca hedefler merkeze dogru kayar
            if (Herd != null)
            {
                Vector3 toHome = Flat(Herd.Center - c);
                float dh = toHome.magnitude;
                float pull = Mathf.InverseLerp(Herd.CenterRadius * 0.45f, Herd.CenterRadius * 1.1f, dh);
                if (dh > 0.1f) c += toHome / dh * Mathf.Min(dh, wander * 1.4f) * pull;
            }
            bool biome = Herd != null && Herd.UseBiome && Species != null && Species.HomeBiomes != null && Species.HomeBiomes.Length > 0 && PrimalEcology.MapReady;
            for (int tries = 0; tries < 8; tries++)
            {
                Vector2 r = Random.insideUnitCircle * wander;
                Vector3 t = c + new Vector3(r.x, 0, r.y);
                if (Unsafe(t, pos.y, wander + 2f) || CaveBarred(t)) continue;
                // biyomun disina adim atmaz (son denemelerde gevser)
                if (biome && tries < 6 && System.Array.IndexOf(Species.HomeBiomes, PrimalWorldMap.BiomeAt(t)) < 0) continue;
                if (!PrimalObstacleSteer.TargetOk(pos, t, bodyR)) continue;   // bugs: kaya icinde / ucurum-dik yamac uzerinden hedef yok
                walkTarget = t;
                SetState(State.Walk, Random.Range(5f, 10f) + bodyR);
                return;
            }
            SetState(State.Graze, 3f);
        }

        // ================================================================ hareket

        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }

        void Move(float dt)
        {
            Vector3 pos = transform.position;
            Vector3 fwd = transform.forward;
            Vector3 desired = fwd;
            float targetSpeed = 0f;
            float turnRate = 90f / Mathf.Max(1f, Mathf.Sqrt(bodyR));
            bool avoid = true;

            switch (state)
            {
                case State.Walk:
                    desired = Flat(walkTarget - pos).normalized;
                    targetSpeed = WalkSpeed * scale * walkPace;
                    break;
                case State.Graze:
                    // otlarken bas asagi, ara sira bir iki yavas adim (yonu hafifce kayar)
                    if (Mathf.PerlinNoise(noiseSeed, Time.time * 0.22f) > 0.6f)
                    {
                        desired = Quaternion.Euler(0f, (Mathf.PerlinNoise(noiseSeed + 7f, Time.time * 0.05f) - 0.5f) * 80f, 0f) * fwd;
                        targetSpeed = WalkSpeed * 0.22f * scale;
                        turnRate = 14f;
                    }
                    break;
                case State.Sleep:
                    if (bedPending)
                    {
                        // yatak yeri: surunun ortasi (yavru annesinin yani)
                        Vector3 to = Flat(bedSpot - pos);
                        if (to.magnitude < 0.9f + bodyR * 0.3f || Time.time > bedDeadline) bedPending = false;   // varamadiysa oldugu yere yatar
                        else { desired = to.normalized; targetSpeed = WalkSpeed * 0.75f * scale; }
                    }
                    break;
                case State.Watch:
                    {
                        // nobetci: surunun ruzgar altindaki kenarina gecer (koku oradan gelmez: gozle kollar)
                        Vector3 to = Flat(watchSpot - pos);
                        if (to.magnitude > 1.5f + bodyR * 0.4f) { desired = to.normalized; targetSpeed = WalkSpeed * 0.8f * scale; }
                        else { desired = watchFace; turnRate = 30f; }
                    }
                    break;
                case State.Hunt:
                    {
                        Vector3 to = Flat(huntGoal - pos);
                        float d = to.magnitude;
                        if (d > 1.2f + bodyR * 0.3f)
                        {
                            desired = to / d;
                            targetSpeed = Mathf.Min(huntSpeed * scale, huntSpeed * Mathf.Clamp01(d / 4f + 0.3f) * scale);
                            turnRate = huntLow ? 110f : 220f;
                        }
                        else { desired = Flat(huntFace - pos).normalized; turnRate = 90f; }
                    }
                    break;
                case State.Travel:
                    {
                        Vector3 to = Flat(walkTarget - pos);
                        desired = to.normalized;
                        targetSpeed = TravelSpeed * travelPace;
                        if (to.magnitude < 0.4f) targetSpeed = 0f;
                        // kiyiya son yaklasma: su "tehlikeli zemin" sayilmasin
                        if (Herd != null && (Herd.Now == PrimalHerd.Phase.Drinking || (Herd.Leader == this && Herd.RouteIdx >= Herd.Route.Count - 1))
                            && to.magnitude < 9f + bodyR * 2f) avoid = false;
                        // su basina inen patikanin son kismi alcak/islak zeminden gecer: orada sakinma yok
                        if (Herd != null && (Herd.Now == PrimalHerd.Phase.ToWater || Herd.Now == PrimalHerd.Phase.Drinking)
                            && Flat(Herd.Water - pos).magnitude < 22f + bodyR * 2f) avoid = false;
                    }
                    break;
                case State.Drink:
                    {
                        Vector3 face = Herd != null ? Herd.WaterFacing : fwd;
                        Vector3 spot = (Herd != null ? Herd.DrinkSpot(this) : pos) + Flat(face).normalized * drinkCreep;
                        Vector3 to = Flat(spot - pos);
                        // yerine (kiyida, on toynaklar su sinirinda) yanas; vardiktan sonra ancak belirgin kayarsa duzelt
                        // (histerezis: sirada bekleyenler yerinde titremesin); sonra suya don
                        float tm = to.magnitude;
                        if (tm > (drinkSettled ? 1.3f + bodyR * 0.3f : 0.3f + bodyR * 0.08f))
                        {
                            drinkSettled = false;
                            desired = to / tm;
                            targetSpeed = WalkSpeed * scale * Mathf.Clamp(tm * 0.4f, 0.25f, 0.6f);
                        }
                        else { drinkSettled = true; desired = face; }
                        // creature c15: burun suya yetismiyorsa (kiyi cizgisinde bas kuruda) yavasca bir iki adim one
                        if (drinkSettled && !DrankUp && Herd != null && Herd.FrontRow(this) && Time.time >= mouthCheckAt)
                        {
                            mouthCheckAt = Time.time + 0.4f;
                            mouthDist = MouthToWater(face);
                            // yalniz bas egikken (icme pozu) ve hayvan yerine yetismisken (sig su engeli varsa ileri kosmaz)
                            bool headDown = rig == null || !rig.enabled || rig.Pose == PrimalCreatureRig.HeadPose.Drink;
                            bool caught = tm < 0.5f + bodyR * 0.1f;
                            // c15 r2: burun suyun ustune gelene kadar (kopuk cizgisinde kalmasin) yanasir
                            // (yerine tam yetismemis olsa da: kiyi siginda tutulan / yanindakine yaslanan da yanasmayi dener; KeepDry yine sinirlar)
                            if (mouthDist > 0.2f && headDown && drinkCreep < 1.2f + bodyR * 1.1f) drinkCreep += 0.25f;
                            if (mouthDist < DrinkReach) { drinkFarT = 0f; Herd.StillDrinking(Time.time); }
                            else if (headDown && (!caught || drinkCreep >= 1.2f + bodyR * 1.1f)) drinkFarT += 0.4f;
                        }
                        else if (!drinkSettled && speed < 0.15f && Herd != null && !DrankUp) drinkFarT += dt;   // yerine yuruyemiyor (kiyi/derin su)
                        if (!drinkSettled) mouthDist = 9f;   // c15 r2: yer degistirirken (eski olcumle) icmez
                        // ~8 sn bu yerde icemedi: yanda baska yer; o da olmazsa siradakine birakir
                        if (drinkFarT > 8f && Herd != null)
                        {
                            drinkFarT = 0f; drinkCreep = 0f;
                            if (!Herd.ShiftSpot(this)) Herd.DoneDrinking(this);
                        }
                        turnRate = drinkSettled ? 50f : 90f;
                        avoid = false;
                    }
                    break;
                case State.Feed:
                    {
                        Vector3 to = Flat(feedAt - pos);
                        desired = to.normalized;
                        if (to.magnitude > bodyR * 0.5f + 1.2f) targetSpeed = WalkSpeed * scale;
                        else if ((feedFace - feedAt).sqrMagnitude > 0.5f) desired = Flat(feedFace - pos).normalized;   // lese doner
                        turnRate = 80f;
                        avoid = to.magnitude > bodyR + 4f;
                    }
                    break;
                case State.Flee:
                    if (chaser != null && !chaser.IsDead && chaser.foe == this) threat = chaser.transform.position;
                    desired = Flat(pos - threat).normalized;
                    float wob = (Mathf.PerlinNoise(noiseSeed, Time.time * 0.35f) - 0.5f) * 70f;
                    desired = Quaternion.Euler(0, wob, 0) * desired;
                    // suru birlikte kacar: kacan komsularin yonune uyar (kopan / geride kalan avcinin payi olur)
                    if (herdFleeDir.sqrMagnitude > 0.1f && (chaser == null || Flat(chaser.transform.position - pos).sqrMagnitude > 100f))
                        desired = (desired + herdFleeDir * 0.8f).normalized;
                    // yavru: annesinin arkasina (tehdidin ote yanina) kacar
                    if (IsJuvenile)
                    {
                        var gj = Guardian;
                        if (gj != null)
                        {
                            Vector3 gp = gj.transform.position;
                            Vector3 behind = gp + Flat(gp - threat).normalized * (gj.bodyR + bodyR + 2f);
                            Vector3 tg = Flat(behind - pos);
                            if (tg.magnitude > 1.5f && tg.magnitude < 45f) desired = (desired * 0.4f + tg.normalized).normalized;
                        }
                    }
                    targetSpeed = slink ? TrotSpeed * scale : RunSpeed * scale * FleeStamina;
                    turnRate = Species ? Species.TurnSpeedRun : 240f;
                    break;
                case State.Alert:
                case State.Threat:
                    desired = Flat(threat - pos).normalized;
                    if (state == State.Threat && HasTarget) desired = Flat(TargetPos - pos).normalized;
                    if (state == State.Threat && Style == 2) desired = -desired;  // kuyrugunu cevirir
                    turnRate = state == State.Threat ? 160f : 70f;
                    break;
                case State.Ambush:
                    {
                        // pusu yerine yavasca (dusuk) sinsice gider, oturunca kipirdamadan sulara bakar
                        Vector3 to = Flat(ambushSpot - pos);
                        if (to.magnitude > 1.5f + bodyR * 0.5f)
                        {
                            desired = to.normalized;
                            targetSpeed = WalkSpeed * 0.85f * scale;
                            turnRate = 70f;
                        }
                        else { desired = ambushFace; turnRate = 25f; avoid = false; }
                    }
                    break;
                case State.Stalk:
                    if (HasTarget)
                    {
                        // dusuk, yavas, siperden siper
                        desired = Flat(TargetPos - pos).normalized;
                        desired = Quaternion.Euler(0, Mathf.Sin(Time.time * 0.6f + noiseSeed) * 25f, 0) * desired;
                        targetSpeed = WalkSpeed * 1.1f * scale;
                        turnRate = 90f;
                    }
                    break;
                case State.Circle:
                case State.Retreat:
                    if (HasTarget)
                    {
                        Vector3 to = Flat(TargetPos - pos);
                        float d = to.magnitude;
                        Vector3 tn = to / Mathf.Max(d, 0.01f);
                        Vector3 tangent = Vector3.Cross(Vector3.up, tn) * circleSide;
                        if (state == State.Retreat)
                        {
                            desired = (-tn * 1.2f + tangent * 0.8f).normalized;
                            targetSpeed = RunSpeed * 0.6f * scale;
                            turnRate = 400f;
                        }
                        else
                        {
                            float rErr = (d - CircleRadius) / 3f;
                            desired = (tangent + tn * Mathf.Clamp(rErr, -1f, 1f)).normalized;
                            targetSpeed = Mathf.Lerp(WalkSpeed * 1.6f, RunSpeed * 0.42f, 0.5f) * scale;
                            turnRate = 260f;
                        }
                    }
                    break;
                case State.Recover:
                    if (HasTarget)
                    {
                        // frenle, toz kaldir, hedefe don
                        desired = Flat(TargetPos - pos).normalized;
                        turnRate = 150f;
                        targetSpeed = 0f;
                        if (lod == 0 && speed > RunSpeed * 0.3f && Random.value < 0.35f)
                            PrimalFx.Burst(pos + fwd * bodyR * 0.5f, Vector3.up - fwd, PrimalFx.Dust, 3, 0.3f + bodyR * 0.1f, 2f, 0.6f, 0.5f);
                    }
                    break;
                case State.Pounce:
                    desired = fwd;
                    targetSpeed = 0f;
                    avoid = false;
                    break;
                case State.Charge:
                    if (HasTarget && Rammer)
                    {
                        // kilitli hucum: cok az direksiyon, cok hizli; gecip gider
                        Vector3 to = Flat(TargetPos - pos);
                        if (!passed) chargeDir = Vector3.RotateTowards(chargeDir, to.normalized, 0.55f * dt, 0f);
                        desired = chargeDir;
                        float mul = Species ? Species.ChargeSpeedMul : 0.9f;
                        targetSpeed = RunSpeed * Mathf.Max(1f, mul * 1.15f) * scale;
                        turnRate = 45f;
                        avoid = to.magnitude > bodyR * 2f + 4f && !passed;
                        break;
                    }
                    if (HasTarget)
                    {
                        Vector3 tp = TargetPos;
                        Vector3 to = Flat(tp - pos);
                        if (Pouncer && to.magnitude > PounceRange * 0.8f)
                        {
                            // suru: hedefin etrafinda farkli acilara yayilarak gel
                            float ang = (packSlot == 0 ? 0f : (40f + 25f * ((packSlot - 1) / 2))) * circleSide;
                            Vector3 slot = tp - Quaternion.Euler(0, ang, 0) * to.normalized * CircleRadius;
                            to = Flat(slot - pos);
                        }
                        if (Style == 2)
                        {
                            // kuyruk savuran: oyuncuyu arkasina alir, yan yan doner, yaklasir
                            desired = -to.normalized;
                            targetSpeed = to.magnitude > Reach + bodyR ? WalkSpeed * 1.4f : 0f;
                            if (to.magnitude > Reach + bodyR) { desired = to.normalized; }
                            turnRate = 120f;
                        }
                        else
                        {
                            desired = to.normalized;
                            float mul = Species ? Species.ChargeSpeedMul : 0.9f;
                            targetSpeed = RunSpeed * mul * scale;
                            // menzile girince yavasla (ustunden gecmesin)
                            if (InStrikeRange(1.1f)) targetSpeed *= 0.25f;
                            turnRate = (Species ? Species.TurnSpeedRun : 200f) * 0.8f;
                        }
                        avoid = to.magnitude > bodyR * 2f + 3f;
                    }
                    break;
                case State.Attack:
                    if (HasTarget)
                    {
                        desired = Flat(TargetPos - pos).normalized;
                        if (Style == 2) desired = -desired;
                        turnRate = 60f;
                    }
                    targetSpeed = Style == 0 && !struck ? RunSpeed * 0.35f : 0f;  // boynuz darbesinde ileri atilir
                    break;
            }
            if (desired.sqrMagnitude < 0.01f) desired = fwd;
            // creature c15: suru yerel (A*) yol bacaginda: egim/ucurum zaten denetlendi, uçurum kacinmasi yolu kapatmasin
            bool localLeg = state == State.Travel && Herd != null && Herd.LocalLeg;
            if (targetSpeed > 0f && avoid && !localLeg)
            {
                if (lod == 0) desired = Avoid(pos, desired, targetSpeed, false);
                else
                {
                    // orta/uzak: engel taramasi seyrek (uzakta yalniz zemin, kure taramasi yok)
                    if (Time.time >= avoidAt)
                    {
                        avoidAt = Time.time + 0.3f;
                        Vector3 a = Avoid(pos, desired, targetSpeed, lod == 2);
                        avoidOff = Vector3.SignedAngle(desired, a, Vector3.up);
                    }
                    desired = Quaternion.Euler(0, avoidOff, 0) * desired;
                }
            }
            if (targetSpeed > 0f && avoid) desired = PrimalObstacleSteer.Steer(this, pos, desired, targetSpeed);   // bugs: kaya/buz/agac izgarasi
            if (PrimalObstacleSteer.Stuck(this, pos, targetSpeed, dt, state == State.Walk || state == State.Travel)) { if (state == State.Walk) PickWalkTarget(); else { PrimalObstacleSteer.Unstick(this); SetState(State.Graze, Random.Range(3f, 6f)); } }   // bugs: takilma bekcisi

            float targetYaw = Mathf.Atan2(desired.x, desired.z) * Mathf.Rad2Deg;
            if (state != State.Graze && state != State.Pounce) yaw = Mathf.MoveTowardsAngle(yaw, targetYaw, turnRate * dt);

            float align = Mathf.Clamp01(Vector3.Dot(Quaternion.Euler(0, yaw, 0) * Vector3.forward, desired));
            targetSpeed *= Mathf.Lerp(0.35f, 1f, align);
            if (injury != null) targetSpeed *= injury.SpeedMul;   // kirik bacak, kan kaybi, ates
            bool fast = state == State.Flee || state == State.Charge || state == State.Retreat || state == State.Circle;
            float acc = targetSpeed > speed ? (fast ? 16f / Mathf.Sqrt(Mathf.Max(1f, bodyR)) : 3f) : (state == State.Recover ? 9f / Mathf.Sqrt(Mathf.Max(1f, bodyR)) : 7f);
            speed = Mathf.MoveTowards(speed, targetSpeed, acc * dt);

            Quaternion rot = Quaternion.Euler(0, yaw, 0);
            pos += rot * Vector3.forward * speed * dt;
            // yana siçrama (mizraktan kacis): yarim sinus hiz profili, ani isinlanma yok
            float dtt = Time.time - dodgeStartT;
            if (dtt >= 0f && dtt < dodgeDur)
                pos += dodgeDir * (dodgeDist * Mathf.PI * 0.5f / dodgeDur * Mathf.Sin(Mathf.PI * dtt / dodgeDur) * dt);
            if (dodgeVel.sqrMagnitude > 0.01f)
            {
                pos += dodgeVel * dt;
                dodgeVel *= Mathf.Exp(-7f * dt);
            }
            float leapLift = 0f;
            if (state == State.Pounce)
            {
                float t = Mathf.Clamp01((Time.time - leapStart) / Mathf.Max(0.05f, leapDur));
                Vector3 lp = Vector3.Lerp(leapFrom, leapTo, t);
                pos.x = lp.x; pos.z = lp.z;
                leapLift = Mathf.Sin(t * Mathf.PI) * leapH;
                speed = Vector3.Distance(leapFrom, leapTo) / Mathf.Max(0.05f, leapDur);
            }

            // birbirinin icinden gecmesin: yakinda herkesle, uzakta yalniz surusuyle
            var others = lod == 0 || Herd == null ? All : Herd.Members;
            foreach (var o in others)
            {
                if (o == this || o == null) continue;
                float sep = (bodyR + o.bodyR) * 0.85f;
                Vector3 off = Flat(pos - o.transform.position);
                if (Mathf.Abs(off.x) > sep || Mathf.Abs(off.z) > sep) continue;
                float m = off.magnitude;
                if (m < sep && m > 0.001f) pos += off / m * (sep - m) * 2f * Mathf.Min(dt, 0.1f);
            }
            // oyuncunun icinden gecmesin (cok kucukler haric)
            if (bodyR > 0.4f && lod == 0)
                foreach (var p in PrimalPlayer.All)
                {
                    Vector3 off = Flat(pos - p.transform.position);
                    float m = off.magnitude, sep = bodyR * 0.55f + 0.4f;
                    if (m < sep && m > 0.001f) pos += off / m * (sep - m) * 3f * dt;
                }
            if (leapLift <= 0f) pos = PrimalObstacleSteer.PushOut(this, pos, rot, dt);   // bugs: kayanin icine girmesin
            if (leapLift <= 0f) pos = KeepDry(transform.position, pos, rot);

            float h; Vector3 n;
            if (PrimalWorld.GroundHeight(pos, out h, out n))
                pos.y = leapLift > 0f ? h + leapLift : (lod == 2 ? h : Mathf.Lerp(pos.y, h, 1f - Mathf.Exp(-18f * dt)));
            Vector3 f2 = rot * Vector3.forward;
            if (lod == 0 || (lod == 1 && (Time.frameCount + (int)(noiseSeed * 10f)) % 4 == 0))
            {
                float half = bodyR * 0.5f;
                float hf, hb; Vector3 tmp;
                PrimalWorld.GroundHeight(pos + f2 * half, out hf, out tmp);
                PrimalWorld.GroundHeight(pos - f2 * half, out hb, out tmp);
                float targetPitch = Mathf.Clamp(Mathf.Atan2(hb - hf, half * 2f) * Mathf.Rad2Deg, -22f, 22f);
                slope = Mathf.Lerp(slope, targetPitch, 1f - Mathf.Exp(-(lod == 0 ? 8f : 32f) * dt));
            }

            transform.SetPositionAndRotation(pos, rot);
        }

        static readonly float[] avoidAngles = { 35f, 70f, 105f, 140f, 175f };

        Vector3 Avoid(Vector3 pos, Vector3 dir, float spd, bool groundOnly)
        {
            float look = Mathf.Lerp(2.5f, 6.5f, spd / Mathf.Max(1f, RunSpeed)) + bodyR;
            if (!Blocked(pos, dir, look, groundOnly)) return dir;
            foreach (float a in avoidAngles)
                for (int si = 0; si < 2; si++)
                {
                    int side = si == 0 ? avoidSide : -avoidSide;
                    Vector3 d = Quaternion.Euler(0, a * side, 0) * dir;
                    if (!Blocked(pos, d, look, groundOnly)) { avoidSide = side; return d; }
                }
            return -dir;
        }

        bool Blocked(Vector3 pos, Vector3 dir, float look, bool groundOnly)
        {
            // buyuk hayvanlar kucuk engelleri (cali, ince agac) ezip gecer
            if (CaveBarred(pos + dir * look) && !CaveBarred(pos)) return true;   // magaraya girmez (ayi haric)
            // adanin disina / denize dusmus: merkeze yaklastiran her adim serbest (yoksa her yon "tehlikeli" sayilip donar)
            if (OffIsland(pos)) return Flat(pos + dir * look).magnitude >= Flat(pos).magnitude;
            if (bodyR > 4f || groundOnly) return Unsafe(pos + dir * look, pos.y, look);
            Vector3 o = pos + Vector3.up * Mathf.Max(0.3f, hipH * 0.8f);
            if (Physics.SphereCast(o, Mathf.Clamp(bodyR * 0.35f, 0.15f, 1.2f), dir, out RaycastHit _, look, PrimalLayers.ObstacleMask, QueryTriggerInteraction.Ignore)) return true;
            return Unsafe(pos + dir * look, pos.y, look);
        }

        static bool Unsafe(Vector3 p, float fromY, float dist)
        {
            if (Flat(p).magnitude > PrimalWorld.IslandRadius - 25f) return true;
            float h; Vector3 n;
            if (!PrimalWorld.GroundHeight(p, out h, out n)) return true;
            if (h < PrimalWorld.WaterLevel + 0.6f) return true;
            if (Mathf.Abs(h - fromY) > dist * 0.8f) return true;
            if (n.y < 0.6f) return true;
            // nehir yatagi deniz seviyesinin ustunde: suyu haritadan sor (sig gecitler serbest)
            if (PrimalEcology.InRiver(p)) return true;
            // goletler / goller / donmus goller: suyun icine ve kiyi seridine (~0.3 m yukseklik) hedef yok
            return PrimalEcology.NearWater(p, h, 1f) && PrimalEcology.WaterDepth(p) > -0.3f;
        }

        // ---- icme: burun suya degiyor mu (creature c15)
        float drinkCreep, mouthCheckAt, mouthDist = 9f, drinkFarT;
        /// <summary>Burnun (agzin en alt noktasi) suya uzakligi (m): burun suyun ustundeyse dikey, kuru zemin ustundeyse
        /// onundeki ilk suya yatay + dikey; 1 m icinde su yoksa 9. Uzakta (iskelet kapali) govdeden tahmin.</summary>
        public float MouthToWater(Vector3 face)
        {
            face = Flat(face); if (face.sqrMagnitude < 0.01f) face = transform.forward; face.Normalize();
            // uzakta (iskelet kapali) burun: on ayaklarin onunde, egik boyun boyu kadar ileride, zeminde
            Vector3 m = rig != null && rig.enabled && rig.HeadBone != null ? rig.MuzzleLow : transform.position + face * (FrontReach + bodyR * 0.8f + 0.3f);
            if (rig == null || !rig.enabled) m.y = GroundY(m) + 0.1f;
            for (float d = 0f; d <= 1.01f; d += 0.25f)
            {
                Vector3 q = m + face * d;
                if (PrimalEcology.InRiver(q)) return d + Mathf.Max(0f, m.y - GroundY(q) - 0.6f);
                float dep = PrimalEcology.WaterDepth(q, false);
                if (dep > 0.01f) return d + Mathf.Max(0f, m.y - (GroundY(q) + dep));
            }
            return 9f;
        }
        static float GroundY(Vector3 p) { float h; Vector3 n; p.y = 300f; return PrimalWorld.GroundHeight(p, out h, out n) ? h : p.y; }
        /// <summary>Son olculen burun-su uzakligi (icme durumunda guncellenir).</summary>
        public float MouthDist { get { return mouthDist; } }
        /// <summary>creature c15 r2: susuzlugun gectigi en buyuk burun-su uzakligi (m; yatay + dikey). 0.8 kopuk cizgisinde kuru kumda icmeye izin veriyordu.</summary>
        public const float DrinkReach = 0.6f;

        /// <summary>Govde merkezinden on ayak tabanina (dunya, m): su kiyisinda on toynaklar en fazla su sinirina gelir.</summary>
        public float FrontReach { get { return frontReach > 0f ? frontReach : bodyR * 0.6f; } }
        /// <summary>Yurunebilir sig su derinligi (m): kalca yuksekliginin ~%30'u, 0.15-0.45.</summary>
        public float ShallowWade { get { return Mathf.Clamp(hipH * 0.3f, 0.15f, 0.45f); } }
        /// <summary>creature c15: suru yolculugunda (yerel A* bacagi) gecilebilen dere / golet sigligi (m): kalcanin ~%55'i, 0.2-0.9.</summary>
        public float FordDepth { get { return Mathf.Clamp(hipH * 0.55f, 0.2f, 0.9f); } }
        float frontReach;
        bool drinkSettled;

        /// <summary>
        /// Suya girme engeli (her durum: otlama, sira, icme, kacis): on ayak ya da govde suya giriyorsa ve hareket
        /// onu daha islak yapiyorsa yatay hareket geri alinir. Suda kalmis hayvan yalniz kuruya dogru ilerleyebilir.
        /// </summary>
        Vector3 KeepDry(Vector3 old, Vector3 nu, Quaternion rot)
        {
            Vector3 d = Flat(nu - old);
            if (d.sqrMagnitude < 1e-8f) return nu;
            Vector3 f = rot * Vector3.forward;
            if (Vector3.Dot(d, f) < 0f) f = d.normalized;   // geri geri / yana: hareket yonundeki ucu yokla
            float reach = FrontReach + 0.05f;
            if (!PrimalEcology.NearWater(nu, old.y, reach + 2f)) return nu;
            float wn = Mathf.Max(PrimalEcology.WaterDepth(nu + f * reach, false), PrimalEcology.WaterDepth(nu, false) + 0.05f);
            if (wn <= 0.02f) return nu;
            // creature 15b: goletlerin / lagunun 10-20 cm'lik duz sig kenari yurunur (yoksa hayvan sig seritte donup kalir,
            // suya inemez); bacak boyunun ~%30'undan derine yine girilmez. Nehir (InRiver = 1 m) degismez.
            if (wn <= ShallowWade + 0.05f) return nu;
            // creature c15: suru A* ile dereden gecen bir yol buldu: kalca boyunun yarisina kadar sig dere/golet yurunur (nehir degil)
            if (state == State.Travel && Herd != null && Herd.LocalLeg && wn <= FordDepth && !PrimalEcology.InRiver(nu)) return nu;
            if ((state == State.Drink || (state == State.Travel && Herd != null && Herd.Now == PrimalHerd.Phase.Drinking)) && PrimalObstacleSteer.MayWade(this, nu, rot)) return nu;   // bugs: icerken sig suya girme payi
            float wo = Mathf.Max(PrimalEcology.WaterDepth(old + f * reach, false), PrimalEcology.WaterDepth(old, false) + 0.05f);
            if (wn < wo - 0.001f) return nu;   // kuruya dogru: serbest
            nu.x = old.x; nu.z = old.z;
            if (state == State.Drink || state == State.Travel) speed = Mathf.Min(speed, 0.3f);
            return nu;
        }

        /// <summary>Dogdugu yer suda / buzdaysa en yakin kuru, duz yere tasinir (golet / gol yuzeyleri dogurucuda gorunmez).</summary>
        void LeaveWaterAtSpawn()
        {
            Vector3 p = transform.position;
            if (!PrimalEcology.NearWater(p, p.y, bodyR + 2f) || PrimalEcology.WaterDepth(p) <= -0.3f) return;
            for (float r = 3f; r <= 90f; r += 3f)
                for (int k = 0; k < 12; k++)
                {
                    float a = (k + r * 0.37f) * Mathf.PI / 6f;
                    Vector3 q = p + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * r;
                    if (Unsafe(q, p.y, 1000f)) continue;
                    float h; Vector3 n;
                    if (!PrimalWorld.GroundHeight(q + Vector3.up * 200f, out h, out n)) continue;
                    q.y = h;
                    transform.position = q;
                    return;
                }
        }

        // ================================================================ hasar

        public void TakeHit(HitInfo info)
        {
            Vector3 dir = info.Direction;
            bool crit = info.Zone != null && info.Zone.IsHead;
            float fxK = Mathf.Clamp(Mathf.Sqrt(bodyR), 0.6f, 2.5f);

            PrimalFx.Burst(info.Point, -dir + Vector3.up * 0.4f, BloodColor, crit ? 12 : 8, 0.1f * fxK, 3.2f, 0.5f, 0.45f);
            PrimalFx.Chunks(info.Point, -dir + Vector3.up * 0.9f, BloodColor, crit ? 16 : 10, 0.07f * fxK, 4.5f, 0.6f, 1.1f);
            PrimalFx.Burst(info.Point, -dir, FurColor, 5, 0.15f, 2.5f, 0.8f, 0.5f);
            PrimalSfx.Play(PrimalSfx.Id.Flesh, info.Point, 1f, crit ? 0.85f : 1f);
            PrimalWounds.OnHit(this, info.Point, dir, info.Damage, info.Impulse < 2f);   // mizrak deligi / bicak yarigi (bicak itmesi 1.5) + kan

            if (IsDead)
            {
                Push(info, 0.6f);
                PrimalHud.HitMarker(false);
                return;
            }

            float dmg = EffectiveDamage(info, crit);
            Health -= dmg;
            PrimalHud.DamageNumber(info.Point, dmg, crit);
            PrimalHud.HitMarker(crit);
            if (crit) PrimalHud.Label(info.Point + Vector3.up * 0.35f, "KAFA!", new Color(1f, 0.5f, 0.15f), 0.65f);
            rig.Flinch(dir, (crit ? 1.3f : 1f) / Mathf.Max(1f, Mathf.Sqrt(bodyR * 0.5f)));

            if (Health <= 0f) { Die(info); return; }
            WoundFromSpear(info, dmg);

            PrimalFeel.Hitstop(crit ? 0.1f : 0.065f);
            PrimalFeel.Shake(crit ? 0.3f : 0.2f);
            PrimalSfx.Play(PrimalSfx.Id.Bleat, info.Point, 0.9f, Random.Range(0.95f, 1.15f) * Voice);
            Vector3 from = info.Attacker != null ? info.Attacker.position : info.Point - dir * 10f;
            threat = from;

            var attacker = info.Attacker != null ? info.Attacker.GetComponent<PrimalPlayer>() : null;
            bool wounded = Health < MaxHealth * FleeFrac;
            // creature c15: atan cok uzaktaysa (gorulemez) karsi koyamaz: kacar
            if (attacker != null && Flat(attacker.transform.position - transform.position).magnitude > Mathf.Max(70f, (Species ? Species.AggroRange : 30f) * 2.5f)) attacker = null;
            // yirtici: insan onu avliyor -> kin; surusu de saldirir (kendisi yaraliysa yine de kacar)
            if (attacker != null && IsPredator) Grudge(attacker, true);
            if (CanFight && attacker != null && !wounded && !(IsJuvenile && Guardian != null))
            {
                // savunan: vurana doner; suru de gelir
                if (state == State.Stalk) state = State.Walk;
                Engage(attacker, !Fighting);
                engageUntil = Mathf.Max(engageUntil, Time.time + 5f);
                if (Temper == PreyTemper.Defensive) Alarm(from, 0.6f, attacker);
            }
            else
            {
                // kacis esigi: gercekten kacar, birkac sn geri donmez (savas odagi -> kacis odagi)
                if (Fighting) PrimalAiStats.Add("panic." + SpeciesId);
                FleeFrom(from, wounded ? Random.Range(6f, 9f) : 1.5f, true);
                Alarm(from, 0.7f, null);
                speed = Mathf.Max(speed, RunSpeed * 0.5f);
            }
        }

        /// <summary>
        /// Mizrak hasari: kafa carpani tur varligindan (prefab bolgelerindeki eski deger yerine), kalin deri (Hide) sabit dusulur,
        /// devlerde tek darbe canin MaxHitFrac'indan fazlasini alamaz. Hata ayiklama oldurmeleri (&gt;= 5000) dokunulmaz.
        /// </summary>
        float EffectiveDamage(HitInfo info, bool crit)
        {
            float dmg = info.Damage;
            if (Species == null || dmg >= 5000f) return dmg;
            if (crit && info.Zone != null && info.Zone.Multiplier > 0.01f) dmg *= Species.HeadMultiplier / info.Zone.Multiplier;
            dmg = Mathf.Max(dmg * 0.25f, dmg - Species.Hide);
            if (Species.MaxHitFrac > 0f) dmg = Mathf.Min(dmg, MaxHealth * Species.MaxHitFrac);
            return dmg;
        }

        void Die(HitInfo info)
        {
            IsDead = true;
            Health = 0f;
            All.Remove(this);
            rig.enabled = true;
            if (injury != null) injury.MarkKilled();
            if (PrimalInjury.LogWounds && !quietDeath) Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, null, "{0}", "[PrimalPrey] " + name + " OLDU (darbe " + info.Damage.ToString("0") + ", can bitti" + (injury != null ? ", kan " + injury.Blood01.ToString("0.00") : "") + ")");
            float weight = Species ? Species.WeightKg : 100f;
            int value = Species ? Species.Value : 10;
            if (!quietDeath)
            {

            PrimalFeel.Hitstop(0.14f, 0.02f);
            PrimalFeel.SlowMo(1.0f, 0.28f);
            PrimalFeel.Shake(Mathf.Clamp(0.35f + bodyR * 0.05f, 0.35f, 0.8f));
            PrimalSfx.Play2D(PrimalSfx.Id.Kill, 0.55f);
            PrimalSfx.Play(PrimalSfx.Id.Bleat, info.Point, 1f, 0.72f * Voice);
            if (bodyR > 2f) PrimalSfx.Play(PrimalSfx.Id.Thud, transform.position, 1f, 0.5f);

            PrimalHud.Kill(DisplayName, weight);
            PrimalHud.Label(info.Point + Vector3.up * 0.8f, "AV!  " + value + " Kabuk değerinde", new Color(1f, 0.85f, 0.35f), 1.0f);

            Vector3 from = info.Attacker != null ? info.Attacker.position : info.Point - info.Direction * 10f;
            Alarm(from, 0.4f, null);
            // surudan biri insan eliyle oldu: yirtici suru kin tutar ve saldirir
            var killerP = info.Attacker != null ? info.Attacker.GetComponent<PrimalPlayer>() : null;
            if (killerP != null && IsPredator && info.Damage < 5000f) Grudge(killerP, true);
            PrimalAiStats.Add("kill.human>" + SpeciesId);
            }

            rig.GoRagdoll(transform.forward * speed * 0.6f, info.Direction);
            Push(info, 1f);
            PrimalBodyFall.Watch(gameObject, rig.HipsBody, WeightKg);

            var carcass = gameObject.AddComponent<PrimalCarcass>();
            carcass.Species = Species;
            carcass.WeightKg = weight * scale * scale * scale;
            carcass.Value = Mathf.RoundToInt(value * Mathf.Lerp(1f, scale * scale * scale, 0.6f));
        }

        void Push(HitInfo info, float k)
        {
            Rigidbody part = null;
            if (info.Zone != null && info.Zone.Part != null) part = info.Zone.Part.GetComponent<Rigidbody>();
            if (part == null) part = rig.HipsBody;
            if (part == null) return;
            // Darbe HIZ degisimi olarak verilir (kutleyle carpilir): eskiden tum govde kutlesi tek bir kemige itki oluyor,
            // mamut gibi devlerde kemik 30+ m/s ile havaya firliyordu. Artik en fazla ~2 m/s'lik yatay bir itis.
            float sizeK = 1f / Mathf.Max(1f, bodyR * 0.6f);
            float dv = Mathf.Clamp(info.Impulse * 0.14f * k * sizeK, 0f, 2.0f);
            Vector3 d = info.Direction; d.y = Mathf.Clamp(d.y, -0.3f, 0.08f);
            if (d.sqrMagnitude < 1e-4f) d = transform.forward;
            d.Normalize();
            part.AddForceAtPosition(d * dv * part.mass, info.Point, ForceMode.Impulse);
            var hipsRb = rig.HipsBody;
            if (hipsRb != null && hipsRb != part)
                hipsRb.AddForce(d * dv * 0.5f * hipsRb.mass, ForceMode.Impulse);
        }
    }
}
