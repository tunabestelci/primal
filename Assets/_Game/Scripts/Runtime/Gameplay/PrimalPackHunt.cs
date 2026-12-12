using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Suru avi (kurt, raptor; ikili yasayan avcilar da): acikan suru onderi avi secer, suru birlikte avlanir.
    ///  Toplan  : uyeler onderin yanina gelir (uyuyan uyanir).
    ///  Sokul   : avin RUZGAR ALTINA (koku avdan bize eser, bizden ava degil) alcak ve yavas yaklasilir.
    ///  Kusat   : surucu (onder) ruzgar altinda bekler; kanatlar avin iki yanina yay cizerek (gorunmeden) yerlesir;
    ///            4+ suruda biri avin ote yanina (kesici) gecer.
    ///  Hucum   : surucu atilir, av ondan (kanatlara / kesiciye dogru) kacar; kanatlar onunu keser.
    ///            Bayrak: kosan yorulunca (8-12 sn) geri duser, dinc olan devralir.
    ///  Vazgec  : av cok acilir ya da sure dolar; suru toplanir.
    ///  Ziyafet : av dusunce hepsi lesin cevresine dizilip yer; tok suru sonra dinlenir / uyur.
    /// Seyrek (4 Hz) calisir; PrimalHerd.TickAll surer.
    /// </summary>
    public class PrimalPackHunt
    {
        public static readonly List<PrimalPackHunt> Active = new List<PrimalPackHunt>();
        /// <summary>Sayac (test / sayim): baslayan, basarili, vazgecilen av.</summary>
        public static int CountStarted, CountKills, CountGaveUp;
        /// <summary>Son olaylar (sayim icin kisa gunluk).</summary>
        public static readonly List<string> Log = new List<string>();

        public enum Phase { Gather, Stalk, Flank, Rush, Feast, Done }

        public PrimalHerd Pack;
        public PrimalPrey Target;
        public Phase Now;
        public float Started, PhaseAt, RushAt, LostSince = -1f;
        public readonly List<PrimalPrey> Members = new List<PrimalPrey>();
        public Vector3 Approach;
        public int Relays;
        Vector3 killPos;

        // kanat acilari (ruzgar ekseninden; 0 = surucu, ruzgar alti): sag/sol kanat, kesici (ote yan), genis kanatlar
        static readonly float[] roleAngle = { 0f, 100f, -100f, 180f, 140f, -140f };

        public static PrimalPackHunt Of(PrimalHerd h)
        {
            for (int i = 0; i < Active.Count; i++) if (Active[i].Pack == h) return Active[i];
            return null;
        }

        public static void Note(string s)
        {
            Log.Add("[" + Time.time.ToString("0") + "] " + s);
            if (Log.Count > 14) Log.RemoveAt(0);
        }

        /// <summary>Onder bir av secti: suru toplanir. Yeterli uye yoksa null (onder yalniz avlanir).</summary>
        public static PrimalPackHunt Begin(PrimalPrey leader, PrimalPrey target)
        {
            if (leader == null || target == null || leader.Herd == null) return null;
            var h = new PrimalPackHunt { Pack = leader.Herd, Target = target, Started = Time.time, PhaseAt = Time.time, Now = Phase.Gather };
            h.Members.Add(leader);
            foreach (var m in leader.Herd.Members)
            {
                if (m == null || m == leader || m.IsDead || m.IsUpset || m.InPack) continue;
                if ((m.transform.position - leader.transform.position).sqrMagnitude > 110f * 110f) continue;
                h.Members.Add(m);
            }
            if (h.Members.Count < 2) return null;
            for (int i = 0; i < h.Members.Count; i++) h.Members[i].JoinPack(h);
            Active.Add(h);
            CountStarted++;
            Note(leader.DisplayName + " surusu (" + h.Members.Count + ") av secti: " + target.DisplayName + (target.IsAsleep ? " (uyuyor)" : target.IsDrinking ? " (su iciyor)" : target.IsJuvenile ? " (yavru)" : ""));
            return h;
        }

        static float nextTick;

        /// <summary>Alan yeniden yuklemesiz Play: onceki oturumun avlari / sayaclari kalmasin.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Active.Clear(); Log.Clear();
            CountStarted = CountKills = CountGaveUp = 0;
            nextTick = 0f;
        }

        public static void TickAll()
        {
            if (Time.time < nextTick && nextTick - Time.time < 1f) return;
            nextTick = Time.time + 0.25f;
            for (int i = Active.Count - 1; i >= 0; i--)
            {
                var h = Active[i];
                h.Tick(Time.time);
                if (h.Now == Phase.Done) Active.RemoveAt(i);
            }
        }

        void SetPhase(Phase p, float now) { Now = p; PhaseAt = now; }

        void Tick(float now)
        {
            for (int i = Members.Count - 1; i >= 0; i--)
            {
                var m = Members[i];
                if (m == null || m.IsDead || !m.InPackOf(this)) Members.RemoveAt(i);
            }
            if (Members.Count == 0) { Note((Pack != null && Pack.Species != null ? Pack.Species.DisplayName : "?") + " surusu dagildi (avcilar oldu / ayrildi)"); End(now, false, null); return; }
            if (Now == Phase.Feast) { TickFeast(now); return; }
            if (Target == null) { End(now, false, "av kayboldu"); return; }
            if (Target.IsDead) { StartFeast(now); return; }

            Vector3 tp = Target.transform.position;
            Vector3 wind = PrimalEcology.Wind;
            float tr = Target.BodyRadius;
            var lead = Members[0];
            switch (Now)
            {
                case Phase.Gather:
                    {
                        bool all = true;
                        Vector3 lp = lead.transform.position;
                        Vector3 toT = Flat(tp - lp).normalized;
                        lead.HuntOrder(lp, tp, 0f, false);
                        for (int i = 1; i < Members.Count; i++)
                        {
                            var m = Members[i];
                            Vector3 slot = lp - toT * (2f + i * 1.5f) + Vector3.Cross(Vector3.up, toT) * ((i % 2 == 0) ? 1f : -1f) * (1.5f + m.BodyRadius * 2f);
                            m.HuntOrder(slot, tp, m.TrotSpeed, false);
                            if (Flat(m.transform.position - lp).magnitude > 16f + m.BodyRadius * 2f) all = false;
                        }
                        if (all || now - PhaseAt > 12f) SetPhase(Phase.Stalk, now);
                    }
                    break;

                case Phase.Stalk:
                    {
                        float R = 30f + tr * 2.5f;
                        Approach = tp + wind * R;
                        float dl = Flat(lead.transform.position - tp).magnitude;
                        // ruzgar ustundeysek avin yanindan gecmeyiz: genis bir yayla ruzgar altina dolanilir
                        Vector3 rel = Flat(lead.transform.position - tp);
                        float cur = Vector3.SignedAngle(wind, rel, Vector3.up);
                        float next = Mathf.MoveTowardsAngle(cur, 0f, 40f);
                        // yay boyunca dolanirken yaricap korunur; ruzgar altina geldikce daralir
                        float off = Mathf.Clamp01(Mathf.Abs(Mathf.DeltaAngle(cur, 0f)) / 70f);
                        float rr = Mathf.Lerp(R, Mathf.Max(R, Mathf.Min(dl, R + 35f)), off);
                        Vector3 via = tp + Quaternion.Euler(0f, next, 0f) * wind * rr;
                        Vector3 dirV = Flat(tp - via).normalized;
                        Vector3 side = Vector3.Cross(Vector3.up, dirV);
                        for (int i = 0; i < Members.Count; i++)
                        {
                            var m = Members[i];
                            Vector3 slot = via + side * ((i - (Members.Count - 1) * 0.5f) * (3f + m.BodyRadius * 2f)) - dirV * (i == 0 ? 0f : 3f);
                            float dm = Flat(m.transform.position - tp).magnitude;
                            // uzaktayken tiris (gorunmez), yaklasinca alcalip suruklenir
                            bool low = dm < R + 15f;
                            m.HuntOrder(slot, tp, low ? (off > 0.35f ? m.FlankSpeed : m.StalkSpeed) : m.TrotSpeed, low);
                        }
                        if (Flat(lead.transform.position - Approach).magnitude < 6f + lead.BodyRadius || now - PhaseAt > 50f) SetPhase(Phase.Flank, now);
                        if (Target.IsFleeing || dl < 14f + tr) BeginRush(now);
                    }
                    break;

                case Phase.Flank:
                    {
                        float R = 24f + tr * 2.5f;
                        bool ready = true;
                        lead.HuntOrder(tp + wind * (R + 4f), tp, lead.StalkSpeed, true);
                        for (int i = 1; i < Members.Count; i++)
                        {
                            var m = Members[i];
                            float goal = roleAngle[Mathf.Min(i, roleAngle.Length - 1)];
                            Vector3 rel = Flat(m.transform.position - tp);
                            float cur = Vector3.SignedAngle(wind, rel, Vector3.up);
                            // yay cizerek dolanir: hedef aciya 35 derecelik adimlarla, sabit yaricapta
                            float next = Mathf.MoveTowardsAngle(cur, goal, 35f);
                            float rr = Mathf.Max(R, Mathf.Min(rel.magnitude, R + 10f));
                            Vector3 slot = tp + Quaternion.Euler(0f, next, 0f) * wind * rr;
                            m.HuntOrder(slot, tp, m.FlankSpeed, true);
                            if (Mathf.Abs(Mathf.DeltaAngle(cur, goal)) > 25f || Mathf.Abs(rel.magnitude - R) > 9f) ready = false;
                        }
                        if (ready || now - PhaseAt > 30f || Target.IsFleeing || Target.IsAlerted) BeginRush(now);
                    }
                    break;

                case Phase.Rush:
                    TickRush(now, tp, tr);
                    break;
            }
        }

        void BeginRush(float now)
        {
            SetPhase(Phase.Rush, now);
            RushAt = now;
            // surucu atilir: av ondan, kanatlara dogru kacar
            Members[0].PackEngage(Target);
            Note(Members[0].DisplayName + " surusu hucuma kalkti (" + Members.Count + " avci, " + Target.DisplayName + ")");
        }

        void TickRush(float now, Vector3 tp, float tr)
        {
            int active = 0;
            float nearest = float.MaxValue;
            Vector3 tv = Target.Velocity;
            for (int i = 0; i < Members.Count; i++)
            {
                var m = Members[i];
                float d = Flat(m.transform.position - tp).magnitude;
                nearest = Mathf.Min(nearest, d);
                if (m.Foe == Target)
                {
                    // bayrak: kosan yoruldu ve ava yetisemiyor -> geri duser, digeri devralir
                    if (m.Exhausted && d > 9f + tr * 2f) { m.DropOut(now); Relays++; continue; }
                    active++;
                    continue;
                }
                if (m.Foe != null) continue;      // baska bir seyle ugrasiyor
                // kesme: avin gidecegi yere
                float lead = Mathf.Clamp(d / Mathf.Max(1f, m.TopSpeed), 0.4f, 2.5f);
                Vector3 icpt = tp + tv * lead;
                bool coming = Vector3.Dot(tv, Flat(m.transform.position - tp)) > 0f;   // av bana dogru kaciyor
                if (!m.Resting(now) && (d < 15f + tr * 2f || (coming && d < 32f + tr * 2f))) { m.PackEngage(Target); active++; continue; }
                m.HuntOrder(icpt, tp, m.Resting(now) ? m.TrotSpeed : m.ChaseSpeed, false);
            }
            if (active == 0)
            {
                // kimse kosmuyor: en dinc ve yakin olan devralir
                PrimalPrey best = null; float bs = float.MaxValue;
                for (int i = 0; i < Members.Count; i++)
                {
                    var m = Members[i];
                    if (m.Foe != null || m.Resting(now)) continue;
                    float s = Flat(m.transform.position - tp).magnitude + m.SprintUsed * 6f;
                    if (s < bs) { bs = s; best = m; }
                }
                if (best != null) best.PackEngage(Target);
            }
            // vazgecme
            if (nearest > 70f + tr * 2f) { if (LostSince < 0f) LostSince = now; }
            else LostSince = -1f;
            // yaraliysa ve dibindeyseler biraz daha zorlarlar
            float limit = nearest < 15f + tr * 2f ? (Target.Health01 < 0.75f ? 90f : 70f) : 50f;
            if ((LostSince > 0f && now - LostSince > 5f) || now - RushAt > limit)
                End(now, false, "av kacti (" + (now - RushAt).ToString("0") + " sn kovalamaca, " + Relays + " bayrak)");
        }

        void StartFeast(float now)
        {
            killPos = Target.CarcassPoint;
            SetPhase(Phase.Feast, now);
            CountKills++;
            Note(Members[0].DisplayName + " surusu avladi: " + Target.DisplayName + " (" + (now - Started).ToString("0") + " sn, " + Relays + " bayrak) - ziyafet");
            int n = Members.Count;
            for (int i = 0; i < n; i++)
            {
                float a = i * 360f / n + 20f;
                Vector3 dir = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
                Vector3 slot = killPos + dir * (Target.BodyRadius * 0.8f + Members[i].BodyRadius * 0.9f + 0.4f);
                Members[i].PackFeed(slot, killPos);
            }
        }

        void TickFeast(float now)
        {
            bool any = false;
            for (int i = 0; i < Members.Count; i++) if (Members[i].IsFeeding) { any = true; break; }
            if (!any || now - PhaseAt > 80f) End(now, true, null);
        }

        void End(float now, bool success, string why)
        {
            if (Now == Phase.Done) return;
            Now = Phase.Done;
            if (!success) { CountGaveUp++; if (why != null && Members.Count > 0) Note(Members[0].DisplayName + " surusu vazgecti: " + why); }
            for (int i = 0; i < Members.Count; i++) Members[i].LeavePack(success, now);
            Members.Clear();
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
    }

    // ==================================================================== avcinin suru avi tarafi

    public partial class PrimalPrey
    {
        PrimalPackHunt pack;
        Vector3 huntGoal, huntFace;
        float huntSpeed;
        bool huntLow;
        float sprintT, sprintMax = 10f, sprintRestUntil;

        public bool InPack { get { return pack != null; } }
        public bool InPackOf(PrimalPackHunt h) { return pack == h; }
        public PrimalPackHunt Pack { get { return pack; } }
        public bool Exhausted { get { return sprintT > sprintMax; } }
        public float SprintUsed { get { return sprintT; } }
        public bool Resting(float now) { return now < sprintRestUntil; }
        public float TopSpeed { get { return RunSpeed * scale; } }
        public float TrotSpeed { get { return Mathf.Max(WalkSpeed * 2.2f, RunSpeed * 0.38f); } }
        public float StalkSpeed { get { return WalkSpeed * 1.05f; } }
        public float FlankSpeed { get { return Mathf.Max(WalkSpeed * 1.6f, RunSpeed * 0.3f); } }
        public float ChaseSpeed { get { return RunSpeed * 0.72f; } }
        public Vector3 CarcassPoint { get { return CarcassPos; } }

        internal void JoinPack(PrimalPackHunt h)
        {
            pack = h;
            WakeUp();
            if (sentinelUntil > 0f && Herd != null) Herd.DropSentinel(this);
            huntGoal = transform.position;
            huntFace = h.Target != null ? h.Target.transform.position : transform.position + transform.forward;
            huntSpeed = 0f;
            huntLow = false;
            sprintT = 0f;
            SetState(State.Hunt, 999f);
        }

        /// <summary>Koordinatorden emir: su noktaya su hizla (alcak / dik) git, ava bak.</summary>
        internal void HuntOrder(Vector3 goal, Vector3 face, float spd, bool low)
        {
            if (state != State.Hunt) return;
            huntGoal = goal; huntFace = face; huntSpeed = spd; huntLow = low;
        }

        internal void PackEngage(PrimalPrey t)
        {
            if (t == null || t.IsDead) return;
            huntLow = false;
            if (state != State.Hunt) SetState(State.Hunt, 999f);
            EngageAnimal(t, false, true);
            // kovalamacayi koordinator bitirir
            engageUntil = Time.time + 60f;
        }

        /// <summary>Bayrak: yoruldu, kovalamacadan duser (tiris takip eder, sonra yine devralabilir).</summary>
        internal void DropOut(float now)
        {
            foe = null;
            target = null;
            sprintRestUntil = now + Random.Range(5f, 8f);
            sprintT = sprintMax * 0.4f;
            rig.Leap = 0f;
            SetState(State.Hunt, 999f);
        }

        internal void PackFeed(Vector3 slot, Vector3 carcass)
        {
            BeginFeed(slot);
            feedFace = carcass;
            BindMealNear(carcass, false);
        }

        internal void LeavePack(bool success, float now)
        {
            var p = pack;
            pack = null;
            if (!success) HuntFailed();     // basarisiz av: caresizlige bir adim (gunduz de avlanir)
            if (Species != null && Herd != null && Herd.Leader == this)
                nextHuntAt = now + (success ? Random.Range(Species.HuntInterval.x, Species.HuntInterval.y) : Random.Range(35f, 80f));
            if (state == State.Hunt) { foe = null; target = null; ChooseActivity(); }
            else if (!success && foe != null && p != null && foe == p.Target) { engageUntil = Mathf.Min(engageUntil, Time.time + 1f); }
        }

        /// <summary>Suru onderi: acikmissa avi kollayip suruyu avlanmaya kaldirir.</summary>
        bool TryPackHunt()
        {
            if (Herd == null || Hunger < 0.5f && Herd.AvgHunger < 0.55f) return false;
            if (ActiveAnimalFights() >= MaxAnimalFights) { nextHuntAt = Time.time + Random.Range(15f, 30f); return false; }
            float range = Mathf.Max(140f, Species.SightRange * 3f);
            Vector3 pos = transform.position;
            PrimalPrey best = null; float bs = float.MaxValue;
            // suru daha iri avi devirebilir; caresiz suru cok iri / tehlikeli ava da (gergedan, mamut yavrusu) girisir
            float maxW = Species.PreyWeight.y * Mathf.Clamp(0.5f + Herd.AliveCount * 0.25f, 0.8f, 1.6f) * (Desperate ? 2.5f : 1f);
            foreach (var o in All)
            {
                if (o == this || o.IsDead || o.Species == null || o.Species == Species || o.Fighting) continue;
                float w = o.WeightKg;
                if (w < Species.PreyWeight.x || w > maxW) continue;
                float d = Flat(o.transform.position - pos).magnitude;
                if (d > range) continue;
                float s = PreyScore(o, d);
                if (s >= bs) continue;
                if (PrimalEcology.CrossesRiver(pos, o.transform.position)) continue;   // nehrin karsisindaki av olmaz
                bs = s; best = o;
            }
            if (best == null) { nextHuntAt = Time.time + Random.Range(10f, 20f); return Prowl(); }
            nextHuntAt = Time.time + 30f;
            CountHunt(best.SpeciesId + " (suru)");
            var h = PrimalPackHunt.Begin(this, best);
            if (h == null) { StartHunt(best); return true; }
            return true;
        }
    }
}
