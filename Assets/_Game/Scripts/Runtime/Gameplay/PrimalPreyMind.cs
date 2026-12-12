using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// AI sayaclari (test / sayim): av baslangici (gunun dilimine gore), kavgalar, oldurmeler, insana saldiri / kacinma.
    /// Anahtarlar: "hunt.&lt;tur&gt;.&lt;dilim&gt;", "fight.&lt;a&gt;-&lt;b&gt;", "kill.&lt;avci&gt;&gt;&lt;av&gt;", "human.attack.&lt;tur&gt;.&lt;neden&gt;", ...
    /// </summary>
    public static class PrimalAiStats
    {
        public static readonly SortedDictionary<string, int> Counts = new SortedDictionary<string, int>();
        public static readonly List<string> Log = new List<string>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Reset()
        {
            Counts.Clear();
            Log.Clear();
            PrimalPrey.CountQuestionInCombat = 0;
        }

        public static void Add(string key, int n = 1)
        {
            int c;
            Counts.TryGetValue(key, out c);
            Counts[key] = c + n;
        }

        public static int Get(string key) { int c; return Counts.TryGetValue(key, out c) ? c : 0; }

        public static int Sum(string prefix)
        {
            int s = 0;
            foreach (var kv in Counts) if (kv.Key.StartsWith(prefix)) s += kv.Value;
            return s;
        }

        public static void Note(string s)
        {
            Log.Add("[" + PrimalEcology.Hour.ToString("00.0") + "h] " + s);
            if (Log.Count > 60) Log.RemoveAt(0);
        }

        public static string Report()
        {
            var sb = new StringBuilder();
            foreach (var kv in Counts) sb.Append(kv.Key).Append('=').Append(kv.Value).Append('\n');
            sb.Append("question-after-combat=").Append(PrimalPrey.CountQuestionInCombat).Append('\n');
            foreach (var l in Log) sb.Append("  ").Append(l).Append('\n');
            return sb.ToString();
        }
    }

    /// <summary>
    /// Hayvan zihni (PrimalPrey'in parcasi):
    ///  Yas / deneyim: yavrular kucuk, az canli, zayif vurur, gec tepki verir, sik iskalar, erken kacar, annesinin dibinde kalir.
    ///  Yirtici duzeni: aksam / gece avlanir; gunduz tok yirtici dinlenir. Aclik kritik + av basarisiz = caresiz: gunduz da avlanir,
    ///   daha iri / riskli ava ve insana saldirir.
    ///  Insan: yirtici normalde insandan kacinir (tiris uzaklasir; 1.5 t ustu devler umursamaz). Insan onu / surusunu avlarsa
    ///   (mizrak atar, yaralar, oldurur) kin tutar ve saldirir. Sikisirsa (cok yakin) ya da lesini korurken saldirabilir.
    ///  Koku: ruzgarla tasinir - ruzgar altinda uzaktan, ruzgar ustunde ancak dibinde; yapraktan gecer, yavas birikir.
    ///  Savas odagi: savasa giren hayvan hedef olene / bayilana ya da LoseTime sn menzil disinda kalana kadar birakmaz;
    ///   cani kacma esiginin altina dusunce gercekten kacar (en az birkac sn, geri donmez). Savas / kacis sirasinda "?" yok.
    ///  Les kapismasi: ac yirtici baska bir yirticinin lesine gelir; kucuk olani kovar, denk olanla kavga eder.
    /// </summary>
    public partial class PrimalPrey
    {
        /// <summary>Test: tum hayvanlar en az orta kademede (av / kavga her yerde). Yalniz sayim testleri icin.</summary>
        public static bool DebugAllNear;
        /// <summary>Savas / kacis bittikten sonraki 3 sn icinde gosterilen "?" sayisi (0 olmali).</summary>
        public static int CountQuestionInCombat;

        // ================================================================ yas / deneyim

        float age01 = 1f;
        /// <summary>Yas 0..1 (yetiskin 1). Yavru 0.3..0.75.</summary>
        public float Age01 { get { return age01; } }
        float AgeHp { get { return Mathf.Lerp(0.3f, 1f, age01); } }
        float AgeDmg { get { return Mathf.Lerp(0.25f, 1f, age01); } }
        /// <summary>Yavru ek tepki gecikmesi (sn).</summary>
        float AgeReact { get { return (1f - age01) * 0.5f; } }
        public string SpeciesId { get { return PrimalEcology.IdOf(Species); } }

        /// <summary>Dogumda: surunun kucuk olcekli uyeleri yavru (yas 0.3-0.75) ve gorunur sekilde kucuk.</summary>
        void InitAge()
        {
            age01 = 1f;
            IsJuvenile = false;
            if (Herd == null || Species == null || Herd.Members.Count < 3 || Herd.Members[0] == this) return;
            Vector2 sr = Species.ScaleRange;
            if (scale >= sr.x + (sr.y - sr.x) * 0.28f) return;
            IsJuvenile = true;
            age01 = Random.Range(0.3f, 0.75f);
            transform.localScale *= Mathf.Lerp(0.6f, 0.9f, Mathf.InverseLerp(0.3f, 0.75f, age01));
            scale = transform.localScale.y;
        }

        // ================================================================ yirtici duzeni / caresizlik

        int failedHunts;
        float huntedByHumanAt = -100f;
        const float HumanKg = 70f;

        /// <summary>Avlanan ve savasabilen tur.</summary>
        public bool IsPredator { get { return Species != null && Species.Hunts && CanFight; } }
        /// <summary>Aclik kritik ve av basarisiz (ya da cok uzun sure ac): gunduz de avlanir, riskli ava ve insana saldirir.</summary>
        public bool Desperate { get { return IsPredator && Hunger >= 0.8f && (failedHunts > 0 || Hunger >= 0.92f); } }
        public int FailedHunts { get { return failedHunts; } }
        /// <summary>Normal av saati (aksam / gece) ya da caresiz.</summary>
        bool MayHunt { get { return PrimalEcology.IsHuntTime || Desperate; } }
        /// <summary>Caresizken av agirligi siniri carpani.</summary>
        float RiskK { get { return Desperate ? 1.5f : 1f; } }
        // ================================================================ agir yaralar (PrimalInjury)

        PrimalInjury injury;
        bool quietDeath;
        public PrimalInjury Injury { get { return injury; } }

        void InitInjury()
        {
            injury = GetComponent<PrimalInjury>();
            if (injury == null) injury = gameObject.AddComponent<PrimalInjury>();
            injury.OnWoundDeath = DieOfWounds;
        }

        /// <summary>Her kare: zorlanma (kosu) pihtilasmayi yavaslatir; kirik bacak rig'e; ates can yenilenmesini keser.</summary>
        void InjuryTick()
        {
            if (injury == null) return;
            injury.Exerting = speed > WalkSpeed * scale * 2f;
            if (rig != null) rig.BrokenLegMask = injury.BrokenLegMask;
            if (injury.Blood01 < 0.45f) WeakTick();
        }

        // ---------------------------------------------------------------- kan kaybi davranisi (creature c15)
        // Eskiden %3 kanla 2.9 m/s yuruyor, suruyle suya gidiyor, sendelemeden olup yikiliyordu. Simdi:
        //  kan < 0.45: ara sira yalpalar (yana sarsilma + dizler bosalir), giderek sik ve belirgin;
        //  kan < 0.30 (halsiz): sakin islerini birakir, basi asagida ayakta durur, suruyu yonetmez / izlemez
        //                     (tehlikede yine yavasca kacar);
        //  kan < 0.16: yatar, kalkmaz; kan kaybindan olum yatarken gelir.
        public const float FaintBlood = 0.30f, CollapseBlood = 0.16f;
        float staggerAt;
        /// <summary>Kan kaybindan halsiz (durur, basi duser, yatacak).</summary>
        public bool IsFaint { get { return !IsDead && injury != null && injury.Blood01 < FaintBlood; } }
        bool Collapsed { get { return injury != null && injury.Blood01 < CollapseBlood; } }

        void WeakTick()
        {
            if (IsDead) return;
            float b = injury.Blood01;
            float k = Mathf.Clamp01((0.45f - b) / 0.3f);
            if (lod < 2 && rig != null && Time.time >= staggerAt)
            {
                staggerAt = Time.time + Random.Range(1.2f, 2.8f) * Mathf.Lerp(1.5f, 0.8f, k);
                if (!IsLying) rig.Flinch(transform.right * (Random.value < 0.5f ? -1f : 1f), Mathf.Lerp(0.05f, 0.2f, k) / Mathf.Max(1f, Mathf.Sqrt(bodyR * 0.5f)));
            }
            if (b >= FaintBlood) return;
            bool collapse = b < CollapseBlood;
            bool busy = state == State.Flee || Fighting || state == State.Pounce || state == State.Hunt || state == State.Stalk;
            if (busy && !collapse) return;
            if (state != State.Rest)
            {
                if (sentinelUntil > 0f && Herd != null) Herd.DropSentinel(this);
                target = null; foe = null; contesting = false; pack = null;
                SetState(State.Rest, 9999f);
                lying = false; bedPending = false;
            }
            stateUntil = Time.time + 9999f;
            if (collapse && !lying) lying = true;
        }

        static int LegBitOf(Transform part)
        {
            if (part == null) return -1;
            string n = part.name;
            bool front = n.Contains("Arm") || n.Contains("CannonF") || n.Contains("HoofF");
            bool hind = n.Contains("Thigh") || n.Contains("Shin") || n.Contains("CannonB") || n.Contains("HoofB");
            if (!front && !hind) return -1;
            bool left = n.EndsWith("_L") || n.Contains("_L.") || n.Contains("_L_");
            return (front ? 0 : 2) + (left ? 0 : 1);
        }

        /// <summary>Mizrak darbesi (olmedi): bolgeye gore yara / goz / kirik bacak.</summary>
        void WoundFromSpear(HitInfo info, float dmg)
        {
            if (injury == null || info.Damage >= 5000f) return;
            int zone = 0, bit = -1;
            if (info.Zone != null)
            {
                if (info.Zone.IsHead) zone = 1;
                else { bit = LegBitOf(info.Zone.Part != null ? info.Zone.Part : info.Zone.transform); if (bit >= 0) zone = 2; }
            }
            if (rig != null && rig.IsBiped && bit >= 0 && bit < 2) { bit = -1; zone = 0; }   // iki ayaklinin kollari: govde yarasi
            // kanama: mizragin kendi gucu (bolge / kafa carpani haric, kalin deri yari dusulur) ve vurulan yerin damarlari
            float zm = info.Zone != null ? Mathf.Max(0.1f, info.Zone.Multiplier) : 1f;
            float intensity = Mathf.Clamp((info.Damage / zm - (Species != null ? Species.Hide * 0.5f : 0f)) / 45f, 0.05f, 1.3f);
            Transform part = info.Zone != null ? (info.Zone.Part != null ? info.Zone.Part : info.Zone.transform) : null;
            float zb = PrimalInjury.ZoneBleed(part != null ? part.name : "", info.Zone != null && info.Zone.IsHead);
            int k = injury.TakeHeavyHit(dmg / Mathf.Max(1f, MaxHealth), dmg, zone, bit, false, info.Point, intensity, zb);
            if (k >= 2) PrimalAiStats.Add((k == 2 ? "injury.eye." : "injury.leg.") + SpeciesId);
            if (k >= 0) PrimalAiStats.Add("injury.wound");
        }

        /// <summary>Isirik / pence: %15 bas, %30 bacak, gerisi govde.</summary>
        void WoundFromAnimal(PrimalPrey attacker, float dmg, Vector3 at)
        {
            if (injury == null) return;
            float r = Random.value;
            int zone = r < 0.15f ? 1 : (r < 0.45f ? 2 : 0);
            int bit = zone == 2 ? (rig != null && rig.IsBiped ? Random.Range(2, 4) : Random.Range(0, 4)) : -1;
            Vector3 p = zone == 1 ? EyePos : at;
            int k = injury.TakeHeavyHit(dmg / Mathf.Max(1f, MaxHealth), dmg, zone, bit, true, p);
            if (k >= 2) PrimalAiStats.Add((k == 2 ? "injury.eye." : "injury.leg.") + SpeciesId);
            if (k >= 0) PrimalAiStats.Add("injury.wound");
        }

        /// <summary>Kan kaybi / enfeksiyon olumu: sessiz (av yazisi yok), les olusur.</summary>
        void DieOfWounds(string cause)
        {
            if (IsDead) return;
            PrimalAiStats.Add("death." + cause + "." + SpeciesId);
            PrimalAiStats.Note(DisplayName + " oldu: " + cause);
            quietDeath = true;
            Die(new HitInfo { Damage = 9999f, Point = transform.position + Vector3.up * hipH, Direction = transform.forward, Impulse = 0f });
        }

        /// <summary>Hedef magaranin icinde (6 m payla) ve bu tur magaraya girmiyor (yalnizca ayi girer).</summary>
        bool CaveBarred(Vector3 t) { return !PrimalEcology.CaveDweller(Species) && PrimalEcology.InCave(t, 6f); }

        /// <summary>Ada kenarinin (25 m pay) disinda ya da deniz seviyesinde.</summary>
        static bool OffIsland(Vector3 p) { return new Vector2(p.x, p.z).magnitude > PrimalWorld.IslandRadius - 25f || p.y < PrimalWorld.WaterLevel + 0.2f; }

        float nextLandCheck;

        /// <summary>Denize / ada disina dusmus hayvan: yurdunu karaya alir, karaya yurur. Durum degistiyse true.</summary>
        bool RescueToLand()
        {
            if (Time.time < nextLandCheck) return false;
            nextLandCheck = Time.time + 2f;
            Vector3 pos = transform.position;
            if (!OffIsland(pos)) return false;
            if (Herd != null && !PrimalEcology.OnLand(Herd.Home, 30f)) Herd.Home = PrimalEcology.ToLand(Herd.Home);
            Vector3 t = PrimalEcology.ToLand(pos, 40f);
            if ((t - pos).sqrMagnitude < 1f) return false;
            WakeUp();
            walkTarget = t;
            SetState(State.Walk, Flat(t - pos).magnitude / Mathf.Max(0.5f, WalkSpeed * scale) + 10f);
            PrimalAiStats.Add("rescue.land." + SpeciesId);
            return true;
        }

        bool HumanIsPrey { get { return Species != null && Species.Hunts && HumanKg >= Species.PreyWeight.x * 0.5f && HumanKg <= Species.PreyWeight.y * 1.5f; } }

        void HuntFailed()
        {
            failedHunts++;
            PrimalAiStats.Add("huntfail." + SpeciesId);
        }

        void CountHunt(string what)
        {
            string b = PrimalEcology.TimeBucket;
            PrimalAiStats.Add("hunt." + SpeciesId + "." + b);
            PrimalAiStats.Add("huntT." + b + (Desperate ? ".desperate" : ""));
            PrimalAiStats.Note(DisplayName + " ava cikti -> " + what + " (" + b + (Desperate ? ", caresiz" : "") + ")");
        }

        /// <summary>Av bulamayan yirtici (aksam / gece ya da caresiz): yurdu icindeki en yakin av surusune dogru dolasir.</summary>
        bool Prowl()
        {
            if (Species == null || Herd == null) return false;
            if (PackCapable && Herd.Leader != this) return false;
            Vector3 pos = transform.position;
            PrimalHerd best = null; float bd = float.MaxValue;
            float maxW = Species.PreyWeight.y * RiskK;
            foreach (var h in PrimalHerd.All)
            {
                if (h == Herd || h.Species == null || h.Species == Species || h.AliveCount == 0) continue;
                float w = h.Species.WeightKg;
                if (w < Species.PreyWeight.x || w > maxW) continue;
                if (h.Species.Hunts && !Desperate) continue;
                Vector3 c = h.Centroid;
                if (Flat(c - Herd.Home).magnitude > Herd.HomeRadius * 1.6f + 40f) continue;
                float d = Flat(c - pos).magnitude;
                if (d > 380f || d < 30f) continue;
                if (d < bd) { bd = d; best = h; }
            }
            if (best == null) return false;
            Vector3 to = Flat(best.Centroid - pos);
            Vector3 t = pos + to.normalized * Mathf.Min(60f, Mathf.Max(0f, to.magnitude - 35f));
            if (Unsafe(t, pos.y, 80f) || CaveBarred(t)) return false;
            walkTarget = t;
            lying = false;
            SetState(State.Walk, Flat(t - pos).magnitude / Mathf.Max(0.5f, WalkSpeed * scale * 1.8f) + 3f);
            walkPace = 1.8f;
            PrimalAiStats.Add("prowl." + SpeciesId);
            return true;
        }

        // ================================================================ insan karsisinda

        PrimalPlayer grudge;
        float grudgeUntil = -1f;
        float humanCalmUntil = -1f, cornerRollAt = -1f;
        bool cornerBold;
        bool slink;
        float fleeMinUntil = -1f;
        float lastCombatT = -100f;
        float walkPace = 1f;

        bool HasGrudge(PrimalPlayer p) { return p != null && grudge == p && Time.time < grudgeUntil; }

        /// <summary>Insan bu yirticiyi (ya da surusunu) avladi / yaraladi / oldurdu: kin. Surunun saglam uyeleri de saldirir.</summary>
        void Grudge(PrimalPlayer p, bool pack)
        {
            if (p == null || !IsPredator) return;
            grudge = p;
            grudgeUntil = Time.time + 150f;
            if (!pack || Herd == null) return;
            foreach (var m in Herd.Members)
            {
                if (m == null || m == this || m.IsDead || !m.IsPredator) continue;
                if ((m.transform.position - transform.position).sqrMagnitude > 90f * 90f) continue;
                m.grudge = p;
                m.grudgeUntil = Time.time + 150f;
                if (m.Fighting || m.state == State.Flee || m.pack != null || m.Health < m.MaxHealth * m.FleeFrac) continue;
                if (p.IsDown) continue;
                m.HumanAttack(p, "pack");
            }
        }

        /// <summary>
        /// Yirtici bir insani fark etti. Kin / caresizlik / sikisma (ya da lesini korurken cok yakin) varsa saldirir;
        /// yoksa sessizce uzaklasir; 1.5 t ustu devler umursamaz. Ele alindiysa true.
        /// </summary>
        bool PredatorMeetsHuman(PrimalPlayer p, float d)
        {
            if (!IsPredator || p == null || p.IsDown) return false;
            float now = Time.time;
            bool wounded = Health < MaxHealth * FleeFrac;
            if (now > cornerRollAt) { cornerRollAt = now + 12f; cornerBold = Random.value < (IsJuvenile ? 0.15f : 0.55f); }
            bool cornered = cornerBold && (d < bodyR + 3f || (state == State.Feed && d < bodyR + 8f && WeightKg > 150f));
            bool angry = HasGrudge(p);
            bool hungry = Desperate && HumanIsPrey;
            // avla / kavgayla mesgul: uzaktaki insani umursamaz
            if ((pack != null || foe != null) && d > bodyR + 10f && !angry) { Calm(5f); return true; }
            if (!wounded && (angry || hungry || cornered))
            {
                HumanAttack(p, angry ? "grudge" : (hungry ? "desperate" : "cornered"));
                return true;
            }
            if (!wounded && WeightKg > 1500f) { Calm(8f); return true; }
            SlinkFrom(p.transform.position);
            return true;
        }

        void HumanAttack(PrimalPlayer p, string why)
        {
            PrimalAiStats.Add("human.attack." + SpeciesId + "." + why);
            PrimalAiStats.Note(DisplayName + " insana saldiriyor (" + why + ")");
            pack = null;     // suru avindan kopar (koordinator uyeyi listeden duser)
            float d = Flat(p.transform.position - transform.position).magnitude;
            lying = false; bedPending = false;
            if (Pouncer && d > 16f + bodyR * 2f && !IsJuvenile)
            {
                target = p; foe = null; lostSince = -1f;
                engageUntil = Time.time + 30f;
                SetState(State.Stalk, Random.Range(6f, 10f));
                return;
            }
            Engage(p, true);
        }

        /// <summary>Insani umursamaz: farkindalik duser, birkac sn "?" gostermez.</summary>
        void Calm(float t)
        {
            float th = Species ? Species.AwarenessToFlee : 1f;
            Awareness = Mathf.Min(Awareness, th * 0.25f);
            humanCalmUntil = Mathf.Max(humanCalmUntil, Time.time + t);
        }

        /// <summary>Insandan sessizce (tiris) uzaklasir: panik yok, etiket yok; lesini de birakir.</summary>
        void SlinkFrom(Vector3 from)
        {
            if (state != State.Flee || !slink) PrimalAiStats.Add("human.avoid." + SpeciesId);
            threat = from;
            target = null;
            foe = null;
            contesting = false;
            lying = false; bedPending = false;
            SetState(State.Flee, Random.Range(6f, 10f));
            slink = true;
            fleeMinUntil = Time.time + 3f;
            Calm(6f);
        }

        /// <summary>Kacis (panik): en az minT sn geri donmez; savastan / yaralanmadan sonra.</summary>
        void FleeFrom(Vector3 from, float minT, bool label)
        {
            bool was = state == State.Flee && !slink;
            threat = from;
            target = null;
            foe = null;
            contesting = false;
            slink = false;
            lying = false; bedPending = false;
            Awareness = Mathf.Max(Awareness, 1f);
            Vector2 ft = Species ? Species.FleeTime : new Vector2(7f, 11f);
            SetState(State.Flee, Mathf.Max(minT, Random.Range(ft.x, ft.y)));
            fleeMinUntil = Mathf.Max(fleeMinUntil, Time.time + minT);
            spookedUntil = Time.time + 60f;
            lastCombatT = Time.time;
            if (!was && lod == 0 && label)
            {
                PrimalHud.Label(LabelPos, "!", new Color(1f, 0.55f, 0.2f), 1.1f);
                if (Random.value < 0.6f) PrimalSfx.Play(PrimalSfx.Id.Bleat, EyePos, 0.7f, Random.Range(1.1f, 1.35f) * Voice);
            }
        }

        /// <summary>Kacis bitti: yarali saklanip dinlenir, saglam yururken toparlanir. "?" yok.</summary>
        void EndFlee()
        {
            slink = false;
            lastCombatT = Time.time;
            Calm(6f);
            spookedUntil = Time.time + 40f;
            if (Health < MaxHealth * Mathf.Max(FleeFrac, 0.35f))
            {
                lying = Random.value < 0.6f;
                SetState(State.Rest, Random.Range(20f, 40f));
                return;
            }
            SetState(State.Walk, Random.Range(3f, 6f));
            walkTarget = transform.position + transform.forward * 8f;
        }

        /// <summary>Savas bitti (hedef dustu / kayboldu): surusune / annesine sakin doner; "?" yok, hemen tekrar urkmez.</summary>
        void AfterCombat()
        {
            lastCombatT = Time.time;
            lostSince = -1f;
            Calm(8f);
            spookedUntil = Time.time + 45f;
            Vector3 pos = transform.position;
            Vector3 away = Flat(pos - threat);
            if (away.sqrMagnitude < 0.01f) away = -transform.forward;
            walkTarget = pos + away.normalized * (8f + bodyR * 2f);
            var g = Guardian;
            if (g != null) walkTarget = g.transform.position;
            else if (Herd != null && Herd.AliveCount > 1) walkTarget = Herd.Centroid;
            SetState(State.Walk, Random.Range(5f, 9f));
        }

        void ShowQuestion()
        {
            if (Time.time - lastCombatT < 3f) CountQuestionInCombat++;
            PrimalHud.Label(LabelPos, "?", new Color(1f, 0.95f, 0.7f), 0.9f);
        }

        // ================================================================ koku

        float SmellRange { get { return Species != null && Species.SmellRange > 0f ? Species.SmellRange : (Species != null && Species.Hunts ? 55f : 35f); } }

        /// <summary>
        /// Koku (farkindalik/sn): ruzgar kaynaktan bana esiyorsa (ben ruzgar altindaysam) range'e kadar, yandan ~%40,
        /// ruzgar ustunden ~%12 (dibinde). Gorus hatti gerekmez (yapraktan gecer); abartisiz, yavas birikir.
        /// </summary>
        static float ScentGain(Vector3 src, Vector3 me, float range)
        {
            if (range <= 0f) return 0f;
            Vector3 d = me - src; d.y = 0f;
            float m = d.magnitude;
            if (m > range) return 0f;
            float k = m > 0.1f ? Vector3.Dot(d / m, PrimalEcology.Wind) : 1f;
            float r = range * Mathf.Lerp(0.12f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.6f, 0.85f, k)));
            if (m >= r) return 0f;
            return (1f - m / r) * 0.65f;
        }

        // ================================================================ savas odagi

        float lostSince = -1f;
        /// <summary>Hedef bu kadar sn kovalama menzili disinda kalirsa savas biter.</summary>
        const float LoseTime = 4f;

        /// <summary>Kovalama menzili: avcilar / saldirganlar uzun, savunanlar kisa (yurdunu korur, peşine dusmez).</summary>
        float ChaseRange
        {
            get
            {
                float ag = Species ? Species.AggroRange : 25f;
                bool hunter = Temper == PreyTemper.Aggressive || (Species != null && Species.Hunts);
                return (hunter ? Mathf.Max(ag * 1.8f, 40f) : Mathf.Max(ag * 1.2f, 24f)) + bodyR;
            }
        }

        /// <summary>
        /// Savas bitti mi? Hedef oldu / bayildi, ya da LoseTime sn'dir menzil disinda (histerezis: kisa kopmalar sayilmaz).
        /// Hayvan avi / kavgasi ayrica sure dolunca biter, ama ancak temas yoksa.
        /// </summary>
        bool CombatOver()
        {
            float now = Time.time;
            if (foe != null)
            {
                if (foe.IsDead) return true;
                float d = Flat(foe.transform.position - transform.position).magnitude - foe.bodyR;
                if (Lost(d > ChaseRange + (foeIsHunt ? 25f : 0f), now)) return true;
                return now > engageUntil && d > Reach * 2f + bodyR + 4f;
            }
            if (target == null || target.IsDown) return true;
            return Lost(Flat(target.transform.position - transform.position).magnitude > ChaseRange, now);
        }

        bool Lost(bool outOfRange, float now)
        {
            if (!outOfRange) { lostSince = -1f; return false; }
            if (lostSince < 0f) lostSince = now;
            return now - lostSince > LoseTime;
        }

        /// <summary>Yavru (annesi yakindaysa) savasa girmez, annesinin arkasina kacar.</summary>
        bool ShyJuvenile(Vector3 threatPos)
        {
            if (!IsJuvenile || Guardian == null) return false;
            if (Flat(threatPos - transform.position).magnitude < bodyR + 2.5f && Random.value < 0.3f) return false;   // dibinde: ısırır
            FleeFrom(threatPos, 3f, true);
            return true;
        }

        // ================================================================ les yiyicilik (PrimalCarcass API)

        PrimalCarcass meal;
        float nextBiteAt, nextScavengeAt;

        /// <summary>Ac etcil / hepcil koku ile yakindaki lesi bulur (curuk les daha uzaktan kokar), basina gidip yer.</summary>
        bool TryScavenge()
        {
            if (!IsPredator || pack != null || Hunger < 0.35f || Time.time < nextScavengeAt) return false;
            nextScavengeAt = Time.time + Random.Range(4f, 8f);
            Vector3 pos = transform.position;
            float r = Mathf.Max(60f, SmellRange * 2.5f);
            var c = PrimalCarcass.FindNearestEdible(pos, r);
            if (c == null || c.gameObject == gameObject) return false;
            if (c.Species == Species && !Desperate) return false;         // kendi turunu ancak caresizken
            // lesi iri bir baska yirtici yiyorsa bulasmaz (denkse TryContestKill kapisir)
            foreach (var o in All)
                if (o != this && !o.IsDead && o.meal == c && o.Species != Species && o.WeightKg > WeightKg * 1.6f) return false;
            if (PrimalEcology.CrossesRiver(pos, c.Center)) return false;
            PrimalAiStats.Add("scavenge." + SpeciesId);
            PrimalAiStats.Note(DisplayName + " les buldu: " + c.DisplayName + " (" + Flat(c.Center - pos).magnitude.ToString("0") + " m, kalan " + c.RemainingKg.ToString("0") + " kg, curuk " + c.Rot01.ToString("0.0") + ")");
            BeginFeed(c.Center);
            BindMeal(c, true);
            stateUntil = Time.time + Flat(c.Center - pos).magnitude / Mathf.Max(0.5f, WalkSpeed * scale) + 50f;
            // ayni sürünün aclari da gelir
            if (Herd != null)
                foreach (var m in Herd.Members)
                    if (m != null && m != this && !m.IsDead && m.IsCalm && m.Hunger > 0.3f && (m.transform.position - pos).sqrMagnitude < 60f * 60f)
                    { m.BeginFeed(c.Center); m.BindMeal(c, true); m.stateUntil = stateUntil; }
            return true;
        }

        /// <summary>Yenen lesi bagla; restand: lesin bana bakan yuzune, ağzi lese degecek kadar geride dur.</summary>
        void BindMeal(PrimalCarcass c, bool restand)
        {
            meal = c;
            nextBiteAt = Time.time + 0.5f;
            if (c == null) return;
            Vector3 fp = c.FeedPoint(transform.position);
            feedFace = fp;
            if (!restand) return;
            Vector3 outw = Flat(transform.position - fp);
            if (outw.sqrMagnitude < 0.01f) outw = -transform.forward;
            feedAt = fp + outw.normalized * (bodyR * 0.85f + 0.2f);
        }

        /// <summary>Kendi / surunun avinda: dusen avin les bileseni (DieByAnimal ayni karede ekler).</summary>
        void BindMealNear(Vector3 at, bool restand)
        {
            var c = PrimalCarcass.FindNearestEdible(at, 4f + bodyR);
            if (c != null) BindMeal(c, restand);
        }

        /// <summary>Feed durumunda (RoutineTick): saniyede bir isirik; aclik yenen kg'ye gore azalir. Lesi yoksa eski hiz.</summary>
        void FeedTick(float dt)
        {
            bool atMeal = Flat(feedAt - transform.position).magnitude < bodyR + 3f;
            if (meal == null) { if (atMeal) Hunger = Mathf.Max(0f, Hunger - dt / 12f); return; }
            if (!meal.Edible || Flat(meal.Center - feedFace).magnitude > 4f + bodyR) { meal = null; stateUntil = Mathf.Min(stateUntil, Time.time + 1f); return; }
            if (!atMeal || Time.time < nextBiteAt) return;
            nextBiteAt = Time.time + Random.Range(0.8f, 1.3f);
            float kg = Mathf.Clamp(WeightKg * 0.012f, 0.3f, 60f);
            Vector3 mouth = rig != null && rig.HeadBone != null ? Vector3.Lerp(rig.HeadBone.position, feedFace, 0.6f) : feedFace;
            float eaten = meal.Bite(mouth, kg, this);
            if (eaten <= 0f) return;
            Hunger = Mathf.Max(0f, Hunger - eaten / Mathf.Max(0.5f, WeightKg * 0.15f));
            PrimalAiStats.Add("eat.kg." + SpeciesId, Mathf.Max(1, Mathf.RoundToInt(eaten)));
            if (lod == 0 && Random.value < 0.5f) PrimalSfx.Play(PrimalSfx.Id.Flesh, mouth, 0.45f, Random.Range(0.8f, 1.1f));
            // doydu: sofradan kalkar
            if (Hunger < 0.05f) stateUntil = Mathf.Min(stateUntil, Time.time + Random.Range(1f, 3f));
        }

        // ================================================================ les kapismasi (yirtici - yirtici)

        Vector3 contestFeed;
        bool contesting;
        float nextContestAt;

        float PackStrength()
        {
            float k = 1f;
            if (Herd != null)
                foreach (var m in Herd.Members)
                    if (m != null && m != this && !m.IsDead && (m.transform.position - transform.position).sqrMagnitude < 40f * 40f) k += 0.6f;
            return k;
        }

        /// <summary>Ac yirtici baska turden bir yirticinin lesine gelir: cok kucugu kovar, denkle kavga eder, cok iriye bulasmaz.</summary>
        bool TryContestKill()
        {
            if (!IsPredator || Hunger < 0.4f || pack != null || Health < MaxHealth * 0.6f || IsJuvenile) return false;
            if (Time.time < nextContestAt) return false;
            nextContestAt = Time.time + Random.Range(6f, 12f);
            Vector3 pos = transform.position;
            PrimalPrey best = null; float bd = 85f;
            foreach (var o in All)
            {
                if (o == this || o.IsDead || o.state != State.Feed || o.Species == null || o.Species == Species || !o.IsPredator) continue;
                if (o.Herd != null && o.Herd == Herd) continue;
                float d = Flat(o.transform.position - pos).magnitude;
                if (d < bd) { bd = d; best = o; }
            }
            if (best == null) return false;
            float ratio = best.WeightKg * best.PackStrength() / Mathf.Max(1f, WeightKg * PackStrength());
            if (ratio > 2.2f) return false;
            if (Random.value > (Desperate ? 0.95f : 0.6f)) return false;
            if (ActiveAnimalFights() >= MaxAnimalFights + 1) return false;
            contestFeed = best.feedFace;
            contesting = true;
            PrimalAiStats.Add("contest." + SpeciesId + ">" + best.SpeciesId);
            PrimalAiStats.Note(DisplayName + " lese geldi: " + best.DisplayName + (ratio < 0.45f ? " kovuluyor" : " ile kavga"));
            EngageAnimal(best, true, false);
            engageUntil = Time.time + 14f;
            if (ratio < 0.45f)
            {
                best.FleeFrom(transform.position, 4f, true);
                best.chaser = this;
            }
            else
            {
                best.EngageAnimal(this, true, false);
                best.engageUntil = Time.time + 14f;
                best.contestFeed = best.feedFace;
                best.contesting = true;
            }
            return true;
        }
    }
}
