using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Hayvanin gunluk duzeni (PrimalPrey'in parcasi).
    ///  Ihtiyaclar: aclik, susuzluk, yorgunluk - her bireyde farkli hizla artar (kisilik), suru uyeleri ayni anda ayni seyi yapmaz.
    ///  Etkinlikler (sakin hal): Otla (bas asagi, agir adim), Gez, Dinlen (ayakta uyuklama ya da yatma), Uyu (yatak yeri:
    ///   surunun ortasi; gunduzcu gece, gececi gunduz), Nobet (suru uyurken 1-2 nobetci uyanik kalir, nobet devredilir).
    ///  Secim: fayda puani (ihtiyac + gunun saati + surunun ne yaptigi + kisilik + biraz rastgele), seyrek (~3 Hz, dagitilmis).
    ///  Yirtici algisi: uyanik hayvan yakindaki yirticiyi gorur (sinsi yaklasan zor), ruzgar altindaysa kokusunu alir;
    ///   nobetci daha uzagi gorur. Tehlike: kacis + suru alarmi (uyuyanlar gec kalkar). Suru birlikte kacar.
    /// </summary>
    public partial class PrimalPrey
    {
        /// <summary>Aclik 0 (tok) .. 1.</summary>
        public float Hunger { get; private set; }
        /// <summary>Susuzluk 0 .. 1.</summary>
        public float Thirst { get; private set; }
        /// <summary>Yorgunluk 0 (dinc) .. 1.</summary>
        public float Fatigue { get; private set; }
        /// <summary>Surudeki yavru (kucuk olcekli): annesinin (en iri yetiskin) yanindan ayrilmaz.</summary>
        public bool IsJuvenile { get; private set; }
        public bool IsAsleep { get { return !IsDead && state == State.Sleep; } }
        public bool IsResting { get { return !IsDead && state == State.Rest; } }
        public bool IsGrazing { get { return !IsDead && state == State.Graze; } }
        public bool IsDrinking { get { return !IsDead && state == State.Drink; } }
        public bool IsAlerted { get { return !IsDead && state == State.Alert; } }
        public bool IsFeeding { get { return !IsDead && state == State.Feed; } }
        /// <summary>Nobetci (suru uyurken uyanik kalan).</summary>
        public bool IsSentinel { get { return !IsDead && sentinelUntil > Time.time; } }
        /// <summary>Yere yatmis (dinlenme / uyku).</summary>
        public bool IsLying { get { return lying && (state == State.Rest || (state == State.Sleep && !bedPending)); } }
        /// <summary>Sakin etkinlikte (otlama, gezinti, dinlenme, uyku, nobet).</summary>
        public bool IsCalm { get { return state == State.Graze || state == State.Walk || state == State.Rest || state == State.Sleep || state == State.Watch; } }
        public PrimalDiel Diel { get { return PrimalEcology.DielOf(Species); } }
        /// <summary>Hayvanlarin ustunde etkinlik etiketi (hata ayiklama). Primal/Debug menusu ya da execute_code ile acilir.</summary>
        public static bool DebugLabels;

        float hungerMul = 1f, thirstMul = 1f, fatigueMul = 1f, persona;
        float nextRoutine, lastRoutineT, debugLabelAt;
        bool lying, bedPending;
        float bedDeadline;
        Vector3 bedSpot, watchSpot, watchFace = Vector3.forward;
        Vector3 feedFace;
        float sentinelUntil = -1f, lastWatchEnd = -100f;
        Vector3 herdFleeDir;
        int drankTrip = -1;
        PrimalPrey guardian;
        float guardianAt;

        bool DrankUp { get { return Herd != null && drankTrip == Herd.TripId; } }
        float fleeRunT;

        /// <summary>
        /// Yirtici kovalarken kacis dayanikliligi: uzun kosuda yavaslar (yorgun ve yavru daha cabuk) - suru avcilarinin
        /// bayrakla yorarak avlamasi bunun icin ise yarar. Oyuncudan kacarken degismez (oyuncu dengesi ayni kalir).
        /// </summary>
        float FleeStamina
        {
            get
            {
                if (chaser == null || chaser.IsDead) return 1f;
                float k = Mathf.Lerp(1f, 0.7f, Mathf.InverseLerp(7f, 24f, fleeRunT)) * (1f - Fatigue * 0.12f);
                return IsJuvenile ? k * 0.88f : k;
            }
        }
        /// <summary>Suru avcisi: avlanan ve surusu olan (kurt, raptor; ikili yasayan domuz / kus da birlikte avlanir).</summary>
        bool PackCapable { get { return Species != null && Species.Hunts && Herd != null && Herd.AliveCount >= 2; } }

        /// <summary>Lesin (ragdoll govdesinin) yeri.</summary>
        Vector3 CarcassPos { get { return rig != null && rig.HipsBone != null ? rig.HipsBone.position : transform.position; } }

        /// <summary>Alarm gelince kalkma gecikmesi (sn): uyuyan / yatan gec davranir.</summary>
        float WakeDelay
        {
            get
            {
                if (state == State.Sleep) return Random.Range(0.6f, 1.6f);
                if (IsLying) return Random.Range(0.25f, 0.6f);
                return 0f;
            }
        }

        void InitRoutine()
        {
            // kisilik: her bireyin ihtiyaci farkli hizda artar; baslangic degerleri suruye ozgu bir tohum etrafinda dagilir
            hungerMul = Random.Range(0.75f, 1.3f);
            thirstMul = Random.Range(0.8f, 1.25f);
            fatigueMul = Random.Range(0.75f, 1.3f);
            persona = Random.Range(-1f, 1f);
            float seedT = Herd != null ? Herd.NeedSeed : Random.value;
            Thirst = Mathf.Clamp01(seedT * 0.55f + Random.Range(-0.12f, 0.12f));
            Hunger = Species != null && Species.Hunts ? Random.Range(0.25f, 0.7f) : Random.Range(0.1f, 0.6f);
            Fatigue = Mathf.Clamp01(Random.Range(0.1f, 0.5f) + (PrimalEcology.SleepDrive(Diel) > 0.5f ? 0.3f : 0f));
            sprintMax = Random.Range(8f, 12f) * Mathf.Lerp(0.6f, 1f, age01);
            lastRoutineT = Time.time;
            nextRoutine = Time.time + Random.value * 0.35f;
            // yavru / yas: Start'ta InitAge (PrimalPreyMind.cs)
            // dogarken zaten gece ise: suru uyuyor olsun (hepsi birden uyanmasin)
            ChooseActivity();
        }

        // ================================================================ seyrek dongu (~3 Hz, uzakta 1 Hz)

        void RoutineTick()
        {
            float now = Time.time;
            float dt = Mathf.Clamp(now - lastRoutineT, 0f, 2f);
            lastRoutineT = now;
            nextRoutine = now + (lod == 2 ? 0.9f : 0.3f) + Random.value * 0.1f;
            UpdateNeeds(dt);
            DungTick(dt);   // diski birakma (PrimalPreyDung.cs)
            herdFleeDir = Vector3.zero;
            if (state == State.Flee) UpdateHerdFlee();
            if (lod <= 1 && state != State.Flee && !Fighting && pack == null) SensePredators();
            if (state == State.Flee && speed > RunSpeed * 0.5f) fleeRunT += dt;
            else fleeRunT = Mathf.Max(0f, fleeRunT - dt * 0.4f);
            // suru avinda kosu dayanikliligi (bayrak yarisi)
            if (foe != null && speed > RunSpeed * 0.5f) sprintT += dt;
            else sprintT = Mathf.Max(0f, sprintT - dt * 0.6f);
            if (DebugLabels && lod == 0 && now >= debugLabelAt) { debugLabelAt = now + 1.1f; DebugLabel(); }
        }

        /// <summary>Test (creature c15): tur basina x = burun sudayken icme suresi, y = kiyida ama burun uzak, z = icerken en buyuk burun-su (m).</summary>
        public static readonly System.Collections.Generic.Dictionary<string, Vector3> DrinkStats = new System.Collections.Generic.Dictionary<string, Vector3>();
        public static bool DrinkStatsOn;

        void UpdateNeeds(float dt)
        {
            if (dt <= 0f || Species == null) return;
            bool hunter = Species.Hunts;
            bool asleep = state == State.Sleep && !bedPending;
            bool exert = state == State.Flee || state == State.Charge || state == State.Pounce || state == State.Circle || state == State.Retreat
                         || (state == State.Hunt && speed > WalkSpeed * 1.8f);
            float slow = asleep ? 0.3f : (state == State.Rest ? 0.7f : 1f);

            float dIv = (Species.DrinkInterval.x + Species.DrinkInterval.y) * 0.5f;
            Thirst = Mathf.Clamp01(Thirst + dt * thirstMul / Mathf.Max(30f, dIv) * slow * (exert ? 2f : 1f));
            // creature c15: yalniz burun suya ~0.8 m'den yakinken (kuru kiyida bas havadayken susuzluk gecmez)
            bool atBank = state == State.Drink && !DrankUp && speed < 0.5f && Herd != null && Herd.Now == PrimalHerd.Phase.Drinking && Herd.FrontRow(this);
            if (atBank && DrinkStatsOn && Species != null)
            {
                Vector3 st; DrinkStats.TryGetValue(Species.name, out st);
                if (MouthDist < DrinkReach) { st.x += dt; st.z = Mathf.Max(st.z, MouthDist); } else st.y += dt;
                DrinkStats[Species.name] = st;
            }
            // c15 r2: bas egik (icme pozu; arada basini kaldirip etrafi kollarken icmez) ve burun suda / ~0.5 m icinde
            if (atBank && MouthDist < DrinkReach && (rig == null || !rig.enabled || rig.Pose == PrimalCreatureRig.HeadPose.Drink))
            {
                float dTime = (Species.DrinkTime.x + Species.DrinkTime.y) * 0.5f;
                Thirst = Mathf.Max(0f, Thirst - dt / Mathf.Max(3f, dTime * 0.75f));
            }

            if (hunter)
            {
                // yirtici gunde bir buyuk av: yedikten ~8 oyun saati sonra ac (0.45), ~14 saatte kritik (0.8) -
                // gece avi basarisizsa ertesi gun caresiz kalir
                float dayLen = Mathf.Max(60f, PrimalEcology.DayLength);
                Hunger = Mathf.Clamp01(Hunger + dt * hungerMul / (dayLen * 0.7f) * (asleep ? 0.4f : 1f) * (exert ? 1.5f : 1f));
                if (state == State.Feed) FeedTick(dt);   // lesten isirik (PrimalPreyMind)
            }
            else
            {
                Hunger = Mathf.Clamp01(Hunger + dt * hungerMul / 260f * (asleep ? 0.15f : slow));
                if (state == State.Graze) Hunger = Mathf.Max(0f, Hunger - dt / 75f);
            }

            float day = Mathf.Max(60f, PrimalEcology.DayLength);
            if (asleep) Fatigue = Mathf.Max(0f, Fatigue - dt / (day * 0.16f));
            else if (state == State.Rest) Fatigue = Mathf.Max(0f, Fatigue - dt / (day * 0.13f));
            else Fatigue = Mathf.Min(1f, Fatigue + dt * fatigueMul / (day * 0.55f) * (exert ? 3f : 1f));
        }

        // ================================================================ etkinlik secimi

        /// <summary>Sakin etkinliklerden birini secer (otla / gez / dinlen / uyu / nobet).</summary>
        void ChooseActivity()
        {
            if (IsDead) return;
            if (IsSentinel) { BeginWatch(); return; }
            bool hunter = Species != null && Species.Hunts;
            float now = Time.time;
            float drive = PrimalEcology.SleepDrive(Diel);
            float fSleep = 0f, fRest = 0f, fGraze = 0f;
            if (Herd != null && Herd.AliveCount > 1) { fSleep = Herd.FracSleep; fRest = Herd.FracRest; fGraze = Herd.FracGraze; }
            bool spooked = now < spookedUntil;

            float sSleep = drive * 1.0f + Fatigue * 0.55f - 0.5f + fSleep * 0.35f + persona * 0.06f;
            if (drive < 0.35f && Fatigue < 0.85f) sSleep -= 0.45f;   // gunduz uykusu yalniz cok yorgunken
            if (spooked) sSleep -= 0.6f;
            float heat = Diel == PrimalDiel.Diurnal ? PrimalEcology.Heat : 0f;
            float sRest = Fatigue * 0.6f + (1f - Hunger) * 0.26f + heat * 0.18f + fRest * 0.25f + drive * 0.15f - 0.26f - persona * 0.08f;
            if (spooked) sRest -= 0.25f;
            float sGraze = hunter ? -1f : Hunger * 0.95f + fGraze * 0.15f + 0.04f + persona * 0.05f;
            float sWalk = 0.1f + (hunter ? 0.12f + Hunger * 0.3f : 0f);
            if (hunter)
            {
                // aksam / gece: ac yirtici av icin dolasir; gunduz tok yirtici dinlenir
                float act = PrimalEcology.PredatorActivity;
                sWalk += act * Hunger * 0.45f;
                sRest += (1f - act) * 0.12f;
                if (Desperate) { sSleep -= 1f; sRest -= 0.5f; sWalk += 0.6f; }
            }

            // suruden kopmus: once suruye katil (yavru: annesine)
            bool rejoin = false;
            Vector3 pos = transform.position;
            var g = Guardian;
            if (g != null && Flat(g.transform.position - pos).magnitude > 9f + g.bodyR * 2f) rejoin = true;
            else if (Herd != null && Herd.AliveCount > 1 && Flat(Herd.Centroid - pos).magnitude > Herd.CohesionRadius) rejoin = true;
            if (rejoin) { sWalk += 0.9f; sSleep -= 0.4f; sRest -= 0.3f; }

            sSleep += Random.Range(0f, 0.14f); sRest += Random.Range(0f, 0.14f);
            sGraze += Random.Range(0f, 0.14f); sWalk += Random.Range(0f, 0.14f);
            // aliskanlik: yaptigi isi biraz daha surdurur (titreme olmasin)
            switch (state)
            {
                case State.Sleep: sSleep += 0.12f; break;
                case State.Rest: sRest += 0.1f; break;
                case State.Graze: sGraze += 0.08f; break;
            }

            if (sSleep >= sRest && sSleep >= sGraze && sSleep >= sWalk) { BeginSleep(); return; }
            if (sRest >= sGraze && sRest >= sWalk) { BeginRest(); return; }
            if (sGraze >= sWalk) { BeginGraze(); return; }
            if (rejoin)
            {
                Vector3 c = g != null ? g.transform.position : Herd.Centroid;
                Vector2 r = Random.insideUnitCircle * (2f + bodyR);
                walkTarget = c + new Vector3(r.x, 0f, r.y);
                SetState(State.Walk, Flat(walkTarget - pos).magnitude / Mathf.Max(0.5f, WalkSpeed * scale) + 4f);
                lying = false;
                return;
            }
            lying = false;
            PickWalkTarget();
        }

        void BeginGraze()
        {
            lying = false;
            SetState(State.Graze, Random.Range(6f, 14f) * (0.6f + Hunger));
        }

        void BeginRest()
        {
            bool cont = state == State.Rest;
            SetState(State.Rest, Random.Range(18f, 45f));
            if (!cont) lying = Random.value < LieChance(false) + Fatigue * 0.2f;
        }

        void BeginSleep()
        {
            bool cont = state == State.Sleep;
            SetState(State.Sleep, Random.Range(45f, 100f));
            if (cont) return;
            lying = Random.value < LieChance(true);
            bedPending = false;
            Vector3 pos = transform.position;
            bedSpot = pos;
            // yatak: surunun ortasi (yavru annesinin dibinde) - suru toplu uyur
            var g = Guardian;
            Vector3 c = pos; bool has = false;
            if (g != null) { c = g.transform.position; has = true; }
            else if (Herd != null && Herd.AliveCount > 1) { c = Herd.Centroid; has = true; }
            if (!has) return;
            float spread = g != null ? g.bodyR + bodyR + 0.6f : 1.5f + bodyR * 2.2f + Mathf.Sqrt(Herd.AliveCount) * bodyR * 0.9f;
            Vector2 r = Random.insideUnitCircle.normalized * Random.Range(0.4f, 1f) * spread;
            Vector3 b = c + new Vector3(r.x, 0f, r.y);
            if (Flat(b - pos).magnitude < 2f + bodyR * 0.5f) return;
            if (Unsafe(b, pos.y, Flat(b - pos).magnitude + 2f)) return;
            bedSpot = b;
            bedPending = true;
            bedDeadline = Time.time + Flat(b - pos).magnitude / Mathf.Max(0.4f, WalkSpeed * 0.75f * scale) + 6f;
        }

        /// <summary>Nobete gecer: surunun ruzgar altindaki kenarinda durup ufku tarar.</summary>
        void BeginWatch()
        {
            lying = false;
            bedPending = false;
            Vector3 w = PrimalEcology.Wind;
            Vector3 c = Herd != null && Herd.AliveCount > 1 ? Herd.Centroid : transform.position;
            float side = (Herd != null ? Herd.SentinelIndex(this) : 0) == 0 ? 1f : -1f;
            Vector3 d = Quaternion.Euler(0f, side * 35f, 0f) * w;
            watchSpot = c + d * (5f + bodyR * 3f);
            if (Unsafe(watchSpot, transform.position.y, 30f)) watchSpot = transform.position;
            watchFace = d;
            SetState(State.Watch, Mathf.Max(8f, sentinelUntil - Time.time));
        }

        /// <summary>Suru nobetci atadi (uyuyorsa uyanir).</summary>
        public void MakeSentinel(float until)
        {
            if (IsDead) return;
            sentinelUntil = until;
            if (IsCalm) BeginWatch();
        }

        /// <summary>Nobet bitti: nobetci dinlenmeye / uykuya cekilir.</summary>
        public void EndWatch()
        {
            sentinelUntil = -1f;
            lastWatchEnd = Time.time;
            if (state == State.Watch) { Fatigue = Mathf.Clamp01(Fatigue + 0.1f); ChooseActivity(); }
        }

        public float LastWatchEnd { get { return lastWatchEnd; } }

        float LieChance(bool sleep)
        {
            if (Species != null && Species.LieDownChance >= 0f) return Mathf.Clamp01(Species.LieDownChance + (sleep ? 0.3f : 0f));
            if (bodyR > 3.5f) return sleep ? 0.55f : 0.2f;          // devler cogu kez ayakta uyuklar
            if (bodyR > 1.6f) return sleep ? 0.85f : 0.45f;
            return sleep ? 0.95f : 0.6f;
        }

        /// <summary>Uyuyorsa / yatiyorsa kalkar (suru yola cikiyor vb.).</summary>
        void WakeUp()
        {
            lying = false;
            bedPending = false;
        }

        /// <summary>Annesi: surunun en iri yetiskini (yavrular icin). Seyrek guncellenir.</summary>
        PrimalPrey Guardian
        {
            get
            {
                if (!IsJuvenile || Herd == null) return null;
                if (guardian != null && !guardian.IsDead && Time.time < guardianAt) return guardian;
                guardianAt = Time.time + 5f;
                guardian = null;
                float best = 0f;
                foreach (var m in Herd.Members)
                    if (m != null && m != this && !m.IsDead && !m.IsJuvenile && m.WeightKg > best) { best = m.WeightKg; guardian = m; }
                return guardian;
            }
        }

        // ================================================================ algi carpanlari

        void SenseMul(out float sightK, out float hearK, out float alertK)
        {
            sightK = 1f; hearK = 1f; alertK = 1f;
            switch (state)
            {
                case State.Sleep: if (!bedPending) { sightK = 0f; hearK = 0.5f; alertK = 0.6f; } break;
                case State.Rest: sightK = lying ? 0.6f : 0.75f; break;
                case State.Graze: sightK = 0.8f; break;
                case State.Drink: if (!DrankUp) sightK = 0.7f; else alertK = 1.3f; break;
                case State.Watch: sightK = 1.35f; alertK = 1.5f; break;
            }
        }

        // ================================================================ yirtici algisi

        static readonly List<PrimalPrey> hunters = new List<PrimalPrey>();
        static float huntersAt = -10f;

        static List<PrimalPrey> Hunters()
        {
            if (Time.time >= huntersAt || Time.time < huntersAt - 5f)
            {
                huntersAt = Time.time + 1f;
                hunters.Clear();
                for (int i = 0; i < All.Count; i++) { var p = All[i]; if (p != null && p.Species != null && p.Species.Hunts) hunters.Add(p); }
            }
            return hunters;
        }

        void SensePredators()
        {
            if (Species == null) return;
            bool asleep = state == State.Sleep && !bedPending;
            bool sentinel = state == State.Watch || (state == State.Drink && DrankUp);
            float sk, hk, ak;
            SenseMul(out sk, out hk, out ak);
            float sight = Species.SightRange * sk;
            Vector3 pos = transform.position;
            Vector3 wind = PrimalEcology.Wind;
            float w = WeightKg;
            PrimalPrey seen = null; float bestD = float.MaxValue; bool danger = false;
            var hs = Hunters();
            for (int i = 0; i < hs.Count; i++)
            {
                var h = hs[i];
                if (h == null || h == this || h.IsDead || h.Species == Species) continue;
                if (h.Herd != null && h.Herd == Herd) continue;
                if (w < h.Species.PreyWeight.x || w > h.Species.PreyWeight.y * 1.2f) continue;   // beni avlamaz
                Vector3 to = h.transform.position - pos; to.y = 0f;
                float d = to.magnitude;
                if (d > 95f) continue;
                bool sneaky = h.state == State.Stalk || h.state == State.Ambush || (h.state == State.Hunt && h.huntLow) || h.state == State.Sleep || h.state == State.Rest;
                bool hunting = h.foe != null || h.state == State.Hunt || h.state == State.Stalk || h.state == State.Ambush;
                float r = sight * (sneaky ? 0.4f : 1f) * (hunting ? 1f : 0.55f);
                if (injury != null) r *= injury.EyeFactor(to);   // kor taraftan gelen yirtici gec fark edilir
                // koku: ruzgar avcidan bana esiyor (ben ruzgar altindayim)
                if (d > 0.1f && Vector3.Dot(-to / d, wind) > 0.55f) r = Mathf.Max(r, (asleep ? 16f : 42f) * (sneaky ? 0.8f : 1f));
                r = Mathf.Max(r, bodyR + h.bodyR + (asleep ? 3f : 7f));    // dibinde: her turlu fark eder
                if (d > r) continue;
                bool charging = h.foe == this && (h.state == State.Charge || h.state == State.Pounce || h.state == State.Circle);
                if (!charging && Random.value > (sentinel ? 0.6f : 0.3f)) continue;
                if (d < bestD) { bestD = d; seen = h; danger = charging || d < r * 0.5f || (hunting && !sneaky); }
            }
            if (seen == null) return;
            threat = seen.transform.position;
            WakeUp();
            if (danger)
            {
                if (seen.foe == this) chaser = seen;
                // iri ve savasabilen: yirticiya dikilir, surusu de gelir
                if (CanFight && Health > MaxHealth * FleeFrac && WeightKg > seen.WeightKg * 0.45f) { EngageAnimal(seen, true, false); AlarmAnimal(seen); return; }
                Startle(seen.transform.position, true);
                return;
            }
            if (state == State.Alert || Time.time < humanCalmUntil) return;
            // kuskulandi: basini kaldirip bakar; komsulari da (nobetci uyarirsa uyuyanlar da) basini kaldirir
            SetState(State.Alert, Random.Range(2.5f, 4.5f));
            if (lod == 0) ShowQuestion();
            if (Herd == null) return;
            foreach (var o in Herd.Members)
            {
                if (o == null || o == this || o.IsDead || !o.IsCalm) continue;
                if (o.state == State.Sleep && !sentinel) continue;
                if ((o.transform.position - pos).sqrMagnitude > 35f * 35f || Random.value > 0.7f) continue;
                o.WakeUp();
                o.threat = threat;
                o.SetState(State.Alert, Random.Range(1.5f, 3.5f));
            }
        }

        void UpdateHerdFlee()
        {
            if (Herd == null) return;
            Vector3 sum = Vector3.zero; int n = 0;
            Vector3 pos = transform.position;
            foreach (var o in Herd.Members)
            {
                if (o == null || o == this || o.IsDead || o.state != State.Flee) continue;
                if ((o.transform.position - pos).sqrMagnitude > 35f * 35f) continue;
                sum += o.transform.forward; n++;
            }
            if (n > 0) { sum.y = 0f; herdFleeDir = sum.normalized; }
        }

        // ================================================================ av secimi (yalniz ve suru avcilari ortak)

        /// <summary>Av puani (dusuk = cekici): yakin, yarali, hafif, uyuyan, su icen, yalniz, suruden kopmus, yavru.</summary>
        float PreyScore(PrimalPrey o, float d)
        {
            float w = o.WeightKg;
            float s = d * (o.Health < o.MaxHealth * 0.6f ? 0.5f : 1f) * (0.6f + w / Mathf.Max(1f, Species.PreyWeight.y));
            if (o.state == State.Flee) s *= 1.5f;
            if (o.state == State.Drink) s *= 0.65f;
            if (o.state == State.Sleep) s *= 0.6f; else if (o.IsLying) s *= 0.8f;
            if (o.state == State.Watch || o.state == State.Alert) s *= 1.4f;
            if (o.Herd == null || o.Herd.AliveCount <= 2) s *= 0.7f;
            else if (Flat(o.transform.position - o.Herd.Centroid).magnitude > o.Herd.CohesionRadius * 0.8f) s *= 0.7f;   // kopmus
            if (o.IsJuvenile || o.scale < 0.93f) s *= 0.75f;
            if (o.Species.Hunts) s *= o.WeightKg > WeightKg * 2f ? 40f : 2.5f;   // yirtici yirticiya ancak baska av yoksa (iri olana hic) bulasir
            // karsi koyan iri av (surusu de gelir): ancak baska care yoksa
            if (o.CanFight && o.WeightKg > WeightKg * 1.5f) s *= Desperate ? 1.3f : (o.Herd != null && o.Herd.AliveCount > 1 ? 3f : 1.8f);
            return s;
        }

        // ================================================================ hata ayiklama

        /// <summary>Etkinlik adi (sayim / etiket).</summary>
        public string ActivityName
        {
            get
            {
                switch (state)
                {
                    case State.Graze: return Species != null && Species.Hunts ? "Idle" : "Graze";
                    case State.Walk: return "Walk";
                    case State.Rest: return lying ? "RestLie" : "RestStand";
                    case State.Sleep: return bedPending ? "ToBed" : (lying ? "Sleep" : "SleepStand");
                    case State.Watch: return "Sentinel";
                    case State.Drink: return DrankUp ? "DrinkDone" : "Drink";
                    case State.Travel: return Herd != null ? "Travel" + Herd.Now : "Travel";
                    case State.Hunt: return pack != null ? "Pack" + pack.Now : "Pack";
                    case State.Feed: return "Feed";
                    case State.Ambush: return "Ambush";
                    case State.Flee: return "Flee";
                    case State.Alert: return "Alert";
                    default: return foe != null ? "HuntAnimal" : (target != null ? "FightPlayer" : state.ToString());
                }
            }
        }

        void DebugLabel()
        {
            var cam = Camera.main;
            if (cam == null || (cam.transform.position - transform.position).sqrMagnitude > 80f * 80f) return;
            Color c = state == State.Sleep ? new Color(0.5f, 0.6f, 1f) : state == State.Rest ? new Color(0.6f, 0.9f, 1f)
                    : state == State.Watch ? new Color(1f, 0.85f, 0.2f) : state == State.Graze ? new Color(0.5f, 1f, 0.4f)
                    : state == State.Drink ? new Color(0.3f, 0.8f, 1f) : state == State.Hunt || foe != null ? new Color(1f, 0.3f, 0.2f) : Color.white;
            PrimalHud.Label(LabelPos, ActivityName + " h" + (int)(Hunger * 9.9f) + " t" + (int)(Thirst * 9.9f) + " f" + (int)(Fatigue * 9.9f), c, 0.32f);
        }

        // ================================================================ test yardimcilari

        /// <summary>Test: ihtiyaclari ayarla (negatif = degistirme).</summary>
        public void DebugSetNeeds(float hunger, float thirst, float fatigue)
        {
            if (hunger >= 0f) Hunger = Mathf.Clamp01(hunger);
            if (thirst >= 0f) Thirst = Mathf.Clamp01(thirst);
            if (fatigue >= 0f) Fatigue = Mathf.Clamp01(fatigue);
        }

        /// <summary>Test: hemen yeni etkinlik sec.</summary>
        public void DebugRethink() { if (IsCalm) ChooseActivity(); }

        /// <summary>Test: av zamanlayicilarini sifirla.</summary>
        public void DebugHuntNow() { nextHuntAt = 0f; nextEcoCheck = 0f; nextContestAt = 0f; nextScavengeAt = 0f; }

        /// <summary>Test: bu avi hemen avla (surusu de katilir).</summary>
        public void DebugHunt(PrimalPrey t)
        {
            if (t == null || t.IsDead || IsDead || !IsPredator) return;
            WakeUp();
            CountHunt(t.SpeciesId + " (test)");
            StartHunt(t);
            HuntWithPack(t);
        }

        /// <summary>Test: avi / suru avini / kavgayi birak, uyan, sakin bir etkinlik sec, zamanlayicilari sifirla.</summary>
        public void DebugCalm()
        {
            if (IsDead) return;
            if (pack != null) LeavePack(true, Time.time);
            foe = null; target = null; failedHunts = 0; meal = null;
            WakeUp();
            SetState(State.Walk, 2f);
            walkTarget = transform.position;
            DebugHuntNow();
        }

        /// <summary>Test: basarisiz av say (caresizlik icin).</summary>
        public void DebugFailHunt() { failedHunts++; }

        /// <summary>Test: insan bu hayvani avladi (kin) ve hemen saldirsin.</summary>
        public void DebugProvoke(PrimalPlayer p)
        {
            if (p == null || IsDead) return;
            if (IsPredator) { Grudge(p, true); if (!Fighting) HumanAttack(p, "test"); }
            else if (CanFight) Engage(p, false);
        }

        /// <summary>Test: savasta mi (tehdit, hucum, saldiri, cember, pusu...)?</summary>
        public bool DebugFighting { get { return Fighting; } }
        /// <summary>Test: oyuncu hedefi.</summary>
        public PrimalPlayer DebugTarget { get { return target; } }
    }
}
