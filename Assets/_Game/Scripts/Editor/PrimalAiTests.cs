using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Primal.Gameplay;
using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>
    /// Yirtici AI testleri (Play modunda, odak calmadan EditorApplication.Step ile). execute_code ornegi:
    ///   Primal.EditorTools.PrimalAiTests.BeginRun(19.5f, 0, 0.05f);   // aksam, dogal aclik, adim basina 0.05 sn
    ///   return Primal.EditorTools.PrimalAiTests.Step(600);             // sayim ozeti
    ///   Primal.EditorTools.PrimalAiTests.EndRun();
    /// Savas odagi: CombatFocusBegin("Velociraptor") -> CombatFocusStep(n) ... -> CombatFocusReport().
    /// Sahne: StageFight("TRex","Triceratops") avciyi avin yanina tasir; ShotFight(dosya) suren kavgayi ceker.
    /// </summary>
    public static class PrimalAiTests
    {
        public const string Dir = "D:/unity oyun/primal/Captures/agents/ai/";

        [MenuItem("Primal/Debug/AI: Sayaclari Goster (log)")]
        static void MenuReport() { Debug.Log("[Primal AI]\n" + Summary()); }

        [MenuItem("Primal/Debug/AI: Aksam Yap (19:30) + Sayaci Sifirla")]
        static void MenuDusk()
        {
            if (!Application.isPlaying) { Debug.LogWarning("[Primal AI] Play modunda calisir"); return; }
            Debug.Log(BeginRun(19.5f, 0, 0f));
        }

        [MenuItem("Primal/Debug/AI: Yirticilari Caresiz Yap")]
        static void MenuDesperate()
        {
            if (!Application.isPlaying) { Debug.LogWarning("[Primal AI] Play modunda calisir"); return; }
            int n = 0;
            foreach (var p in PrimalPrey.All) if (p != null && p.IsPredator) { p.DebugSetNeeds(0.9f, -1f, -1f); p.DebugFailHunt(); p.DebugHuntNow(); n++; }
            Debug.Log("[Primal AI] caresiz yirtici: " + n);
        }

        // ================================================================ dogal sayim

        /// <summary>Saati ayarla, sayaclari sifirla, tum hayvanlari orta kademeye al. hungerMode: 0 dogal, 1 ac (0.55-0.75), 2 caresiz.</summary>
        public static string BeginRun(float hour, int hungerMode, float captureDt)
        {
            PrimalEcology.SetHour(hour);
            PrimalAiStats.Reset();
            PrimalPrey.DebugAllNear = true;
            if (captureDt > 0f) Time.captureDeltaTime = captureDt;
            int n = 0;
            foreach (var p in PrimalPrey.All)
            {
                if (p == null || p.IsDead || !p.IsPredator) continue;
                if (hungerMode == 1) p.DebugSetNeeds(Random.Range(0.55f, 0.75f), -1f, -1f);
                if (hungerMode == 2) { p.DebugSetNeeds(0.9f, -1f, -1f); p.DebugFailHunt(); }
                p.DebugHuntNow();
                n++;
            }
            return "saat=" + PrimalEcology.Hour.ToString("0.0") + " yirtici=" + n + " hayvan=" + PrimalPrey.All.Count + " av saati=" + PrimalEcology.IsHuntTime;
        }

        public static void EndRun()
        {
            PrimalPrey.DebugAllNear = false;
            Time.captureDeltaTime = 0f;
        }

        public static string Step(int steps)
        {
            float t0 = Time.time;
            for (int i = 0; i < steps; i++) EditorApplication.Step();
            return "oyun suresi +" + (Time.time - t0).ToString("0.0") + " sn, saat " + PrimalEcology.Hour.ToString("0.0") + "\n" + Summary();
        }

        /// <summary>Sayim ozeti: dilime gore av, ture gore av / kavga / oldurme, insan olaylari, "?" hatasi.</summary>
        public static string Summary()
        {
            var sb = new StringBuilder();
            sb.Append("AV (dilim): dawn=").Append(PrimalAiStats.Sum("huntT.dawn")).Append(" day=").Append(PrimalAiStats.Sum("huntT.day"))
              .Append(" (caresiz ").Append(PrimalAiStats.Get("huntT.day.desperate")).Append(")")
              .Append(" dusk=").Append(PrimalAiStats.Sum("huntT.dusk")).Append(" night=").Append(PrimalAiStats.Sum("huntT.night")).Append('\n');
            sb.Append("KAVGA (karsilikli)=").Append(PrimalAiStats.Sum("fight.")).Append(" savunma=").Append(PrimalAiStats.Sum("defend."))
              .Append(" les kapismasi=").Append(PrimalAiStats.Sum("contest.")).Append(" pes/kacis=").Append(PrimalAiStats.Sum("yield."))
              .Append(" | OLDURME=").Append(PrimalAiStats.Sum("kill.") - PrimalAiStats.Sum("kill.human>")).Append(" ziyafet=").Append(PrimalAiStats.Sum("feed."))
              .Append(" | INSAN: saldiri=").Append(PrimalAiStats.Sum("human.attack.")).Append(" kacinma=").Append(PrimalAiStats.Sum("human.avoid."))
              .Append(" vurus=").Append(PrimalAiStats.Sum("human.hit.")).Append(" iska=").Append(PrimalAiStats.Sum("human.miss."))
              .Append(" | ?-hatasi=").Append(PrimalPrey.CountQuestionInCombat).Append('\n');
            foreach (var kv in PrimalAiStats.Counts)
                if (kv.Key.StartsWith("hunt.") || kv.Key.StartsWith("fight.") || kv.Key.StartsWith("kill.") || kv.Key.StartsWith("defend.")
                    || kv.Key.StartsWith("contest.") || kv.Key.StartsWith("human.") || kv.Key.StartsWith("wake.") || kv.Key.StartsWith("huntfail."))
                    sb.Append("  ").Append(kv.Key).Append('=').Append(kv.Value).Append('\n');
            // yirticilarin su anki durumu
            var st = new SortedDictionary<string, int>();
            foreach (var p in PrimalPrey.All)
            {
                if (p == null || p.IsDead || !p.IsPredator) continue;
                string k = p.SpeciesId + ":" + p.ActivityName;
                int c; st.TryGetValue(k, out c); st[k] = c + 1;
            }
            sb.Append("YIRTICI DURUM: ");
            foreach (var kv in st) sb.Append(kv.Key).Append('=').Append(kv.Value).Append(' ');
            sb.Append('\n');
            int k0 = Mathf.Max(0, PrimalAiStats.Log.Count - 14);
            for (int i = k0; i < PrimalAiStats.Log.Count; i++) sb.Append("   ").Append(PrimalAiStats.Log[i]).Append('\n');
            return sb.ToString();
        }

        // ================================================================ savas odagi testi

        static readonly List<PrimalPrey> cfAnimals = new List<PrimalPrey>();
        static int cfSteps, cfForgot, cfFleeBroken, cfFleeSteps, cfQuestion0;
        static string cfLog;
        static PrimalPrey cfWounded;
        static float cfWoundedAt;
        static readonly Dictionary<PrimalPrey, string> cfLast = new Dictionary<PrimalPrey, string>();

        /// <summary>En kalabalik, karada (ada icinde, deniz seviyesi ustunde) duran surusu.</summary>
        public static PrimalHerd HerdOnLand(string id, int minCount)
        {
            PrimalHerd best = null;
            foreach (var h in PrimalHerd.All)
            {
                if (h.Species == null || PrimalEcology.IdOf(h.Species) != id || h.AliveCount < minCount) continue;
                Vector3 c = h.Centroid;
                if (new Vector2(c.x, c.z).magnitude > PrimalWorld.IslandRadius - 40f || c.y < PrimalWorld.WaterLevel + 1f) continue;
                if (best == null || h.AliveCount > best.AliveCount) best = h;
            }
            return best;
        }

        /// <summary>Magaranin icindeki (pay 0) canli hayvanlar, ture gore; ayrica magaraya en yakin mamut.</summary>
        public static string CaveCensus()
        {
            var st = new SortedDictionary<string, int>();
            float nearM = 9999f;
            int offN = 0;
            var g = GameObject.Find("Magara");
            foreach (var p in PrimalPrey.All)
            {
                if (p == null || p.IsDead) continue;
                if (PrimalEcology.InCave(p.transform.position, 0f)) { int c; st.TryGetValue(p.SpeciesId, out c); st[p.SpeciesId] = c + 1; }
                Vector3 q = p.transform.position; if (new Vector2(q.x, q.z).magnitude > PrimalWorld.IslandRadius - 25f || q.y < PrimalWorld.WaterLevel + 0.2f) offN++;
                if (g != null && p.SpeciesId == "Mammoth") nearM = Mathf.Min(nearM, Vector3.Distance(p.transform.position, g.transform.position));
            }
            var sb = new StringBuilder("magarada: ");
            foreach (var kv in st) sb.Append(kv.Key).Append('=').Append(kv.Value).Append(' ');
            sb.Append(" | en yakin mamut-magara merkezi=").Append(nearM.ToString("0")).Append(" m");
            sb.Append(" | ada disi/denizde=").Append(offN);
            return sb.ToString();
        }

        static PrimalPlayer Player { get { return PrimalPlayer.All.Count > 0 ? PrimalPlayer.All[0] : null; } }

        static void Heal(PrimalPlayer p)
        {
            if (p == null) return;
            var f = typeof(PrimalPlayer).GetField("<Health>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance);
            if (f != null) f.SetValue(p, p.MaxHealth);
        }

        /// <summary>Turun bir surusunu oyuncunun 14 m yanina getirir, kin verir: saldirsinlar. Oyuncu olumsuz (test).</summary>
        public static string CombatFocusBegin(string speciesId)
        {
            cfAnimals.Clear(); cfLast.Clear();
            cfSteps = cfForgot = cfFleeBroken = cfFleeSteps = 0; cfLog = ""; cfWounded = null;
            cfQuestion0 = PrimalPrey.CountQuestionInCombat;
            var h = HerdOnLand(speciesId, 1);
            var pl = Player;
            if (h == null || pl == null) return "surusu / oyuncu yok";
            Vector3 c = h.Centroid;
            PrimalEcologyTests.PlacePlayerNear(c, 14f);
            Heal(pl);
            foreach (var m in h.Members)
            {
                if (m == null || m.IsDead) continue;
                cfAnimals.Add(m);
                m.DebugProvoke(pl);
            }
            return "savas odagi: " + speciesId + " x" + cfAnimals.Count + " oyuncu " + Vector3.Distance(pl.transform.position, c).ToString("0") + " m";
        }

        /// <summary>Adimlar: hedef saglam ve yakinken savasi birakan (sakin duruma gecen) var mi; kacan geri donuyor mu.</summary>
        public static string CombatFocusStep(int steps)
        {
            var pl = Player;
            for (int i = 0; i < steps; i++)
            {
                EditorApplication.Step();
                Heal(pl);
                cfSteps++;
                foreach (var a in cfAnimals)
                {
                    if (a == null || a.IsDead) continue;
                    string s = a.StateName;
                    string prev; cfLast.TryGetValue(a, out prev);
                    bool near = pl != null && Vector3.Distance(a.transform.position, pl.transform.position) < 25f;
                    bool healthy = a.Health01 > 0.6f;
                    // "unutma": saglam, oyuncu yakin ve ayakta iken savastan sakin bir duruma (Graze/Walk/Alert/Rest...) gecis
                    if (prev != null && IsCombat(prev) && !IsCombat(s) && s != "Flee" && near && healthy && pl != null && !pl.IsDown)
                    { cfForgot++; cfLog += a.SpeciesId + " " + prev + "->" + s + " @" + Time.time.ToString("0.0") + "; "; }
                    if (a == cfWounded)
                    {
                        if (s == "Flee") cfFleeSteps++;
                        else if (Time.time - cfWoundedAt < 6f) { cfFleeBroken++; cfLog += "yarali kacmayi birakti: " + s + "; "; }
                    }
                    cfLast[a] = s;
                }
            }
            return CombatFocusReport();
        }

        static bool IsCombat(string s)
        {
            return s == "Threat" || s == "Charge" || s == "Attack" || s == "Stalk" || s == "Circle" || s == "Pounce" || s == "Retreat" || s == "Recover";
        }

        /// <summary>Bir hayvani kacis esiginin altina indirir (oyuncu mizragi gibi): kacmali ve geri donmemeli.</summary>
        public static string CombatFocusWound()
        {
            var pl = Player;
            foreach (var a in cfAnimals)
            {
                if (a == null || a.IsDead) continue;
                float dmg = a.Health - a.MaxHealth * 0.12f;
                a.TakeHit(new HitInfo { Damage = dmg, Point = a.transform.position + Vector3.up, Direction = a.transform.forward, Impulse = 3f, Attacker = pl != null ? pl.transform : null });
                cfWounded = a; cfWoundedAt = Time.time;
                return a.SpeciesId + " yaralandi: can " + a.Health01.ToString("0.00") + " durum=" + a.StateName;
            }
            return "-";
        }

        /// <summary>Oyuncuyu 300 m oteye isinlar: hayvanlar LoseTime sonra savasi birakmali ("?" gostermeden).</summary>
        public static string CombatFocusVanish()
        {
            var pl = Player;
            if (pl == null) return "-";
            Vector3 p = pl.transform.position + new Vector3(300f, 0f, 0f);
            PrimalEcologyTests.PlacePlayerNear(p, 0f);
            return "oyuncu uzakta";
        }

        public static string CombatFocusReport()
        {
            var sb = new StringBuilder();
            sb.Append("adim=").Append(cfSteps).Append(" unutma=").Append(cfForgot).Append(" kacis-bozulmasi=").Append(cfFleeBroken)
              .Append(" yarali-kacis-adimi=").Append(cfFleeSteps).Append(" ?-hatasi=").Append(PrimalPrey.CountQuestionInCombat - cfQuestion0).Append('\n');
            foreach (var a in cfAnimals)
                if (a != null) sb.Append("  ").Append(a.SpeciesId).Append(a.IsJuvenile ? "(y)" : "").Append(' ').Append(a.IsDead ? "OLU" : a.StateName)
                  .Append(" can=").Append(a.Health01.ToString("0.00")).Append(" hedef=").Append(a.DebugTarget != null ? "oyuncu" : "-").Append('\n');
            if (cfLog.Length > 0) sb.Append("  log: ").Append(cfLog.Length > 600 ? cfLog.Substring(0, 600) : cfLog).Append('\n');
            sb.Append("  oyuncuya: vurus=").Append(PrimalAiStats.Sum("human.hit.")).Append(" iska=").Append(PrimalAiStats.Sum("human.miss."));
            return sb.ToString();
        }

        // ================================================================ insan testi + les testi

        /// <summary>mode 0: dokunma (kacinmali), 1: oyuncu vurur, 2: caresiz. Oyuncu suruye 22 m, saat 12:00.</summary>
        public static string HumanBegin(string predId, int mode)
        {
            var h = HerdOnLand(predId, 1);
            var pl = Player;
            if (h == null || pl == null) return "suru / oyuncu yok";
            PrimalEcology.SetHour(12f);
            PrimalAiStats.Reset();
            Vector3 c = h.Centroid;
            PrimalEcologyTests.PlacePlayerNear(c, 22f);
            Heal(pl);
            int n = 0;
            foreach (var m in h.Members)
            {
                if (m == null || m.IsDead) continue;
                m.DebugSetNeeds(mode == 2 ? 0.95f : 0.3f, -1f, -1f);
                if (mode == 2) { m.DebugFailHunt(); m.DebugHuntNow(); }
                if (mode == 1 && n == 0)
                    m.TakeHit(new HitInfo { Damage = 25f, Point = m.transform.position + Vector3.up, Direction = (m.transform.position - pl.transform.position).normalized, Impulse = 2f, Attacker = pl.transform });
                n++;
            }
            return predId + " x" + n + " mod=" + mode + " oyuncu " + Vector3.Distance(pl.transform.position, c).ToString("0") + " m";
        }

        public static string HumanStep(int steps)
        {
            var pl = Player;
            float minD = 999f;
            for (int i = 0; i < steps; i++)
            {
                EditorApplication.Step();
                Heal(pl);
                if (pl == null) continue;
                foreach (var p in PrimalPrey.All)
                    if (p != null && !p.IsDead && p.IsPredator && p.DebugTarget == pl)
                        minD = Mathf.Min(minD, Vector3.Distance(p.transform.position, pl.transform.position));
            }
            return "saldiri=" + PrimalAiStats.Sum("human.attack.") + " kacinma=" + PrimalAiStats.Sum("human.avoid.") + " darbe=" + PrimalAiStats.Sum("human.strike.")
                + " vurus=" + PrimalAiStats.Sum("human.hit.") + " iska=" + PrimalAiStats.Sum("human.miss.") + " min-mesafe=" + minD.ToString("0.0") + "\n" + Detail("human.");
        }

        static string Detail(string prefix)
        {
            var sb = new StringBuilder();
            foreach (var kv in PrimalAiStats.Counts) if (kv.Key.StartsWith(prefix)) sb.Append("  ").Append(kv.Key).Append('=').Append(kv.Value).Append('\n');
            return sb.ToString();
        }

        static PrimalCarcass scCarcass;
        static float scKg0;
        static readonly Dictionary<PrimalPrey, float> scHunger0 = new Dictionary<PrimalPrey, float>();

        /// <summary>Bir av hayvanini oldurur (les), predId surusunu 45 m ruzgar altina koyar, ac yapar (0.75). Oyuncu 150 m uzakta.</summary>
        public static string ScavengeBegin(string predId, string preyId)
        {
            scHunger0.Clear();
            var ph = HerdOnLand(predId, 1);
            var vh = HerdOnLand(preyId, 1);
            if (ph == null || vh == null) return "suru yok";
            PrimalPrey v = null;
            foreach (var m in vh.Members) if (m != null && !m.IsDead) { v = m; break; }
            if (v == null) return "av yok";
            v.TakeHit(new HitInfo { Damage = 9999f, Point = v.transform.position + Vector3.up, Direction = Vector3.down, Impulse = 0.5f });
            scCarcass = v.GetComponent<PrimalCarcass>();
            if (scCarcass == null) return "les olusmadi";
            scKg0 = scCarcass.RemainingKg;
            PrimalAiStats.Reset();
            Vector3 c = v.transform.position;
            Vector3 at = c + PrimalEcology.Wind * 25f;
            int k = 0;
            foreach (var m in ph.Members)
            {
                if (m == null || m.IsDead) continue;
                Vector3 p = at + new Vector3(k * 3f, 300f, 0f);
                float h; Vector3 n;
                if (PrimalWorld.GroundHeight(p, out h, out n)) p.y = h; else p.y = c.y;
                m.transform.position = p;
                m.DebugCalm(); m.DebugSetNeeds(0.6f, -1f, -1f);
                m.DebugHuntNow();
                scHunger0[m] = m.Hunger;
                k++;
            }
            ph.Home = at; ph.Now = PrimalHerd.Phase.Home; ph.PhaseUntil = Time.time + 120f;
            PrimalEcologyTests.PlacePlayerNear(c, 150f);
            return predId + " x" + k + " -> les " + preyId + " " + scKg0.ToString("0") + " kg";
        }

        public static string ScavengeStep(int steps)
        {
            for (int i = 0; i < steps; i++) EditorApplication.Step();
            var sb = new StringBuilder();
            float eaten = scCarcass != null ? scKg0 - scCarcass.RemainingKg : -1f;
            sb.Append("les yenen=").Append(eaten.ToString("0.0")).Append(" kg (kalan ").Append(scCarcass != null ? scCarcass.RemainingKg.ToString("0") : "-").Append(")")
              .Append(" bulma=").Append(PrimalAiStats.Sum("scavenge.")).Append(" isirik-kg=").Append(PrimalAiStats.Sum("eat.kg.")).Append('\n');
            foreach (var kv in scHunger0)
                if (kv.Key != null)
                    sb.Append("  ").Append(kv.Key.SpeciesId).Append(' ').Append(kv.Key.ActivityName).Append(" aclik ").Append(kv.Value.ToString("0.00")).Append("->").Append(kv.Key.Hunger.ToString("0.00"))
                      .Append(" les-mesafe ").Append(scCarcass != null ? Vector3.Distance(kv.Key.transform.position, scCarcass.Center).ToString("0") : "-").Append('\n');
            return sb.ToString();
        }

        /// <summary>Les basindaki yiyiciyi ceker.</summary>
        public static string ShotCarcass(string file)
        {
            if (scCarcass == null) return "-";
            Vector3 c = scCarcass.Center;
            Vector3 side = Vector3.Cross(Vector3.up, PrimalEcology.Wind);
            Vector3 cp = c + side * 9f + PrimalEcology.Wind * 3f;
            cp.y = 300f;
            float gh; Vector3 n;
            cp.y = PrimalWorld.GroundHeight(cp, out gh, out n) ? Mathf.Max(gh, c.y) + 2.5f : c.y + 2.5f;
            PrimalEcologyTests.Capture(cp, c + Vector3.up * 0.5f, Dir + file, 50f);
            return file;
        }

        // ================================================================ yara testi (round 13)

        /// <summary>Kan kaybi suresi (derin yara, kosarak / dinlenerek), yuzeysel yara, goz carpani; cevrimdisi Advance ile.</summary>
        public static string InjuryBleed(string id)
        {
            var h = HerdOnLand(id, 1);
            if (h == null) return "suru yok";
            PrimalPrey a = null;
            foreach (var m in h.Members) if (m != null && !m.IsDead && m.Injury != null) { a = m; break; }
            if (a == null) return "hayvan yok";
            var sb = new StringBuilder();
            float[] sevs = { 0.25f, 0.6f, 0.6f, 0.8f };
            bool[] run = { false, false, true, true };
            for (int c = 0; c < sevs.Length; c++)
            {
                var tmp = a.gameObject.AddComponent<PrimalInjury>();
                tmp.enabled = false;
                tmp.AddWound(sevs[c], false, a.transform.position, 0);
                tmp.Exerting = run[c];
                float t = 0f, minB = 1f;
                for (int i = 0; i < 300 && !tmp.Dead; i++) { tmp.Advance(0.01f); t += 0.01f; minB = Mathf.Min(minB, tmp.Blood01); }
                sb.Append("yara ").Append(sevs[c]).Append(run[c] ? " kosu" : " dinlen").Append(": ")
                  .Append(tmp.Dead ? "OLDU " + (t * 60f).ToString("0") + " oyun-dk" : "yasadi, en dusuk kan " + minB.ToString("0.00")).Append('\n');
                UnityEngine.Object.Destroy(tmp);
            }
            var inj = a.Injury;
            inj.LeftEyeLost = true;
            sb.Append("sol goz kayip: sol taraf gorus x").Append(inj.EyeFactor(-a.transform.right).ToString("0.00")).Append(", sag x").Append(inj.EyeFactor(a.transform.right).ToString("0.00"));
            inj.LeftEyeLost = false;
            return sb.ToString();
        }

        /// <summary>Ture bakmaksizin karadaki n hayvana gercek mizrak darbesi (dmg), 0.15 saat kosu + 72 saat; olen / yasayan / enfeksiyon.</summary>
        public static string InjurySurvival(float dmg, int n)
        {
            int hit = 0, killedNow = 0, bleed = 0, infDead = 0, infRecov = 0, infAlive = 0, survived = 0;
            var list = new List<PrimalPrey>();
            foreach (var p in PrimalPrey.All) if (p != null && !p.IsDead && p.Injury != null && !p.IsPredator) list.Add(p);
            var vals = new List<string>();
            for (int i = 0; i < list.Count && hit < n; i++)
            {
                var p = list[i];
                hit++;
                p.TakeHit(new HitInfo { Damage = dmg, Point = p.transform.position + Vector3.up, Direction = p.transform.forward, Impulse = 1f });
                if (p.IsDead) { killedNow++; continue; }
                var inj = p.Injury;
                inj.Exerting = true; inj.Advance(0.15f);
                inj.Exerting = false; bool everInf = false;
                for (int k = 0; k < 72 * 4 && !inj.Dead; k++) { inj.Advance(0.25f); if (inj.Infected) everInf = true; }
                if (inj.DeathCause == "bleed") bleed++;
                else if (inj.DeathCause == "infection") { infDead++; vals.Add(p.SpeciesId + " enf-olum deger x" + inj.CarcassValueFactor().ToString("0.00")); }
                else { survived++; if (everInf) { if (inj.Infected) infAlive++; else infRecov++; } }
            }
            return "darbe " + dmg + ": vurulan=" + hit + " aninda-olen=" + killedNow + " kan-kaybi=" + bleed + " enfeksiyon-olum=" + infDead
                 + " yasayan=" + survived + " (enf. iyilesen " + infRecov + ", suren " + infAlive + ")\n  " + string.Join("; ", vals.ToArray());
        }

        static PrimalPrey limpA, limpB; static Vector3 limpA0, limpB0;
        /// <summary>Ayni turden iki hayvan: B'nin bacagi kirik; ikisi de kacar. LimpStep olculen hiz oranini verir.</summary>
        public static string LimpBegin(string id)
        {
            var h = HerdOnLand(id, 2);
            if (h == null) return "suru yok";
            limpA = null; limpB = null;
            foreach (var m in h.Members) if (m != null && !m.IsDead && !m.IsJuvenile) { if (limpA == null) limpA = m; else if (limpB == null) limpB = m; }
            if (limpB == null) return "2 yetiskin yok";
            limpB.Injury.BrokenLegMask = 4;
            var pl = Player;
            PrimalEcologyTests.PlacePlayerNear(h.Centroid, 12f);
            foreach (var m in new[] { limpA, limpB })
                m.TakeHit(new HitInfo { Damage = 0.5f, Point = m.transform.position + Vector3.up, Direction = m.transform.forward, Impulse = 0f, Attacker = pl != null ? pl.transform : null });
            for (int i = 0; i < 25; i++) EditorApplication.Step();
            limpA0 = limpA.transform.position; limpB0 = limpB.transform.position;
            return id + ": saglam " + limpA.StateName + ", kirik " + limpB.StateName;
        }

        public static string LimpStep(int steps)
        {
            float va = 0f, vb = 0f;
            Vector3 pa = limpA.transform.position, pb = limpB.transform.position; float t0 = Time.time;
            for (int i = 1; i <= steps; i++)
            {
                EditorApplication.Step();
                if (i % 10 != 0) continue;
                float dt = Mathf.Max(0.01f, Time.time - t0);
                va = Mathf.Max(va, Vector3.Distance(limpA.transform.position, pa) / dt);
                vb = Mathf.Max(vb, Vector3.Distance(limpB.transform.position, pb) / dt);
                pa = limpA.transform.position; pb = limpB.transform.position; t0 = Time.time;
            }
            return "tepe hiz saglam=" + va.ToString("0.0") + " kirik=" + vb.ToString("0.0") + " oran=" + (vb / Mathf.Max(0.01f, va)).ToString("0.00")
                 + " (SpeedMul " + limpB.Injury.SpeedMul.ToString("0.00") + ") durum " + limpA.StateName + "/" + limpB.StateName;
        }

        /// <summary>n hayvana derin isirik + zorla enfeksiyon; 96 saat; olum saatleri, iyilesen, deger carpani.</summary>
        public static string InjuryInfection(int n)
        {
            int dead = 0, rec = 0, other = 0; var hrs = new List<string>(); float vsum = 0f;
            int k = 0;
            foreach (var p in new List<PrimalPrey>(PrimalPrey.All))
            {
                if (k >= n) break;
                if (p == null || p.IsDead || p.Injury == null || p.IsPredator) continue;
                k++;
                var inj = p.Injury;
                inj.AddWound(0.3f, true, p.transform.position, 1);
                inj.BeginInfection();
                float t = 0f;
                while (t < 96f && !inj.Dead) { inj.Advance(0.25f); t += 0.25f; }
                if (inj.DeathCause == "infection") { dead++; hrs.Add(t.ToString("0")); vsum += inj.CarcassValueFactor(); }
                else if (!inj.Infected) rec++; else other++;
            }
            return "enfeksiyon n=" + k + ": olen=" + dead + " (saat: " + string.Join(",", hrs.ToArray()) + ") iyilesen=" + rec + " suren=" + other
                 + " olu deger x" + (dead > 0 ? (vsum / dead).ToString("0.00") : "-");
        }

        // ================================================================ sahneli kavga + fotograf

        /// <summary>Avci surusunu av surusunun ruzgar altina (dist m) tasir, acikmis yapar. Yurdu da oraya kayar.</summary>
        public static string StageFight(string predId, string preyId, float dist, bool desperate)
        {
            var ph = HerdOnLand(predId, 1);
            var vh = HerdOnLand(preyId, 1);
            if (ph == null || vh == null) return "suru yok: " + predId + "/" + preyId;
            Vector3 c = vh.Centroid;
            Vector3 w = PrimalEcology.Wind;
            Vector3 at = c + w * dist;
            int k = 0;
            foreach (var m in ph.Members)
            {
                if (m == null || m.IsDead) continue;
                Vector3 p = at + new Vector3((k % 3) * 3f, 0f, (k / 3) * 3f);
                p.y = 300f;
                float h; Vector3 n;
                if (PrimalWorld.GroundHeight(p, out h, out n)) p.y = h;
                m.transform.position = p;
                m.DebugSetNeeds(desperate ? 0.9f : 0.7f, -1f, -1f);
                if (desperate) m.DebugFailHunt();
                m.DebugHuntNow();
                k++;
            }
            ph.Home = at;
            PrimalEcologyTests.PlacePlayerNear(c, 70f);
            return predId + " x" + k + " -> " + preyId + " x" + vh.AliveCount + " (" + dist + " m)";
        }

        /// <summary>StageFight + hedefi zorla: avci surusu avin (varsa yavrusunun) uzerine hemen atilir.</summary>
        public static string StageForced(string predId, string preyId, float dist, bool desperate)
        {
            string s = StageFight(predId, preyId, dist, desperate);
            var ph = HerdOnLand(predId, 1);
            var vh = HerdOnLand(preyId, 1);
            if (ph == null || vh == null) return s;
            PrimalPrey t = null;
            foreach (var m in vh.Members) if (m != null && !m.IsDead && (t == null || (m.IsJuvenile && !t.IsJuvenile))) t = m;
            foreach (var m in ph.Members) if (m != null && !m.IsDead) { m.DebugHunt(t); break; }
            return s + " hedef=" + (t != null ? t.SpeciesId + (t.IsJuvenile ? "(yavru)" : "") : "-");
        }

        /// <summary>Les kapismasi: predId turunden yiyen (Feed) bir yirticinin 35 m yanina rakip surusunu getirir, acikmis.</summary>
        public static string StageContest(string rivalId)
        {
            PrimalPrey feeder = null;
            foreach (var p in PrimalPrey.All) if (p != null && !p.IsDead && p.IsFeeding && p.IsPredator && p.SpeciesId != rivalId) { feeder = p; break; }
            var rh = HerdOnLand(rivalId, 1);
            if (feeder == null || rh == null) return "yiyen yirtici / rakip yok";
            Vector3 at = feeder.transform.position + PrimalEcology.Wind * 35f;
            int k = 0;
            foreach (var m in rh.Members)
            {
                if (m == null || m.IsDead) continue;
                Vector3 p = at + new Vector3(k * 3f, 300f, 0f);
                float h; Vector3 n;
                if (PrimalWorld.GroundHeight(p, out h, out n)) p.y = h; else p.y = at.y;
                m.transform.position = p;
                m.DebugSetNeeds(0.85f, -1f, -1f);
                m.DebugHuntNow();
                k++;
            }
            rh.Home = at;
            return rivalId + " x" + k + " -> lesteki " + feeder.SpeciesId;
        }

        /// <summary>Suren en iri kavgayi (karsilikli ya da av) yandan ceker. Yoksa "-".</summary>
        public static string ShotFight(string file)
        {
            PrimalPrey a = null; float best = 0f;
            foreach (var p in PrimalPrey.All)
            {
                if (p == null || p.IsDead || p.Foe == null || p.Foe.IsDead) continue;
                float d = Vector3.Distance(p.transform.position, p.Foe.transform.position);
                if (d > 25f + p.BodyRadius + p.Foe.BodyRadius) continue;
                float s = p.WeightKg + p.Foe.WeightKg + (p.Foe.Foe == p ? 5000f : 0f);
                if (s > best) { best = s; a = p; }
            }
            if (a == null) return "-";
            var b = a.Foe;
            Vector3 c = (a.transform.position + b.transform.position) * 0.5f;
            Vector3 ab = b.transform.position - a.transform.position; ab.y = 0f;
            Vector3 side = ab.sqrMagnitude > 0.01f ? Vector3.Cross(Vector3.up, ab.normalized) : Vector3.right;
            float r = Mathf.Max(9f, ab.magnitude * 0.9f + (a.BodyRadius + b.BodyRadius) * 2.2f);
            Vector3 cp = c + side * r;
            cp.y = 300f;
            float gh; Vector3 n;
            float lift = 1.5f + (a.BodyRadius + b.BodyRadius) * 0.35f;
            cp.y = PrimalWorld.GroundHeight(cp, out gh, out n) ? Mathf.Max(gh, c.y) + lift : c.y + lift;
            PrimalEcologyTests.Capture(cp, c + Vector3.up * (0.5f + a.BodyRadius * 0.3f), Dir + file, 50f);
            return file + ": " + a.SpeciesId + "(" + a.StateName + ") vs " + b.SpeciesId + "(" + b.StateName + ") can " + a.Health01.ToString("0.00") + "/" + b.Health01.ToString("0.00");
        }
    }
}
