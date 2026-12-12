using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Agir yaralar (ai): kan kaybi, pihtilasma, enfeksiyon, kaybedilen goz, kirik bacak, olum nedeni.
    /// Her PrimalPrey'de bulunur (PrimalPrey.Start ekler). Zaman oyun saatiyle (PrimalEcology.DayLength) isler.
    /// Gorseller (carcass ajani) yalnizca public alanlari ve Injured olayini okur.
    /// </summary>
    public class PrimalInjury : MonoBehaviour
    {
        // ---------------------------------------------------------------- sozlesme
        /// <summary>1 = tam kan hacmi, 0 = kan kaybindan olum.</summary>
        public float Blood01 = 1f;
        /// <summary>Su anki kayip (Blood01 / oyun saati). Round 15: govde kutlesiyle olceklenir (iri hayvanda ayni yara
        /// kan hacminin daha kucuk bir payi), pihtilasma ve kosu dahil.</summary>
        public float BleedPerHour;
        /// <summary>Gorsel kanama 0..1 (PrimalWounds.Bleed01 buradan okur): yaralarin kendi "iyi govde darbesi" olcegine
        /// gore ne kadar kanadigi; turun boyundan bagimsiz. Taze iyi darbe ~1, pihtilastikca duser.</summary>
        public float BleedVisual01;
        /// <summary>Su anki akis (litre / oyun saati): kan hacmi ~ %7 govde kutlesi.</summary>
        public float BleedLitersPerHour;
        /// <summary>0..1; 1 = enfeksiyondan olum.</summary>
        public float Infection01;
        public bool LeftEyeLost, RightEyeLost;
        /// <summary>bit0 on-sol, bit1 on-sag, bit2 arka-sol, bit3 arka-sag.</summary>
        public int BrokenLegMask;
        /// <summary>"", "bleed", "infection", "kill".</summary>
        public string DeathCause = "";
        /// <summary>kind: 0 kesik, 1 isirik, 2 goz, 3 kirik bacak.</summary>
        public static event System.Action<PrimalInjury, int, Vector3> Injured;

        // ---------------------------------------------------------------- ayar
        /// <summary>Test: oyun saati hizlandirici (yalnizca yaralar icin).</summary>
        public static float DebugHourScale = 1f;
        /// <summary>Test: tum hayvanlar kosuyormus gibi kanar.</summary>
        public static bool DebugForceExert;
        // Kanama modeli (round 15, damage). Bir oyun saati 50 sn.
        //  akis0 = BleedK * kutle(120/kg)^0.5 * bolge * yogunluk^1.5      (Blood01 / saat, dinlenirken)
        //  pihtilasma: akis ~ exp(-t / tau), tau = 0.3 + 2.6 * derinlik^2 saat (derin damar yarasi gec pihtilasir)
        //  kosu: akis x1.45, tau x1.5 (sinirli). Dusuk kan basinci akisi azaltir: x(0.45 + 0.55 * Blood01).
        //  Sonuc (iyi atis, kosarken): Hipparion govde ~75 sn, kurt ~50 sn, Megaloceros ~4 dk; devler tek darbeden olmez,
        //  3-4 iyi govde darbesiyle 2.5-6 dk. Tablo: Captures/agents/damage15/bleed_table.txt
        public const float BleedK = 0.75f, MassExp = 0.5f, RefKg = 120f;
        const float ClotTau0 = 0.3f, ClotTauDeep = 2.6f;
        /// <summary>Kosarken kanama / pihtilasma suresi carpani.</summary>
        const float RunBleedMul = 1.45f, RunClotMul = 1.5f;
        /// <summary>Round 15b (creature): tek yaranin azami akisi (Blood01 / saat, kosu dahil, basinctan once). Tek darbe
        /// 20 sn'de kanin ucte birini bosaltamaz (~%28 en fazla); iki-uc yara birlikte daha hizli oldurur.
        /// Iyi govde atisi, kacan geyik (600 kg): ~2 dk; guclu atis / boyun ~1.6-1.7 dk; hafif yara pihtilasir.</summary>
        public const float WoundFlowCap = 0.78f;

        class Wound
        {
            public float Rate;       // Blood01 / saat (dinlenirken; pihtilasarak azalir)
            public float Rate0;      // acilistaki akis (gorsel olcek)
            public float Tau;        // pihtilasma zaman sabiti (saat, dinlenirken)
            public float Severity;   // 0..1 (goz / bacak / enfeksiyon)
            public bool Bite;
            public float Age;        // oyun saati
            public bool InfectRolled;
        }

        float massKg = -1f;
        /// <summary>Govde kutlesi (kg, olcekle): PrimalPrey.WeightKg.</summary>
        public float MassKg
        {
            get
            {
                if (massKg <= 0f) { var pr = GetComponent<PrimalPrey>(); massKg = pr != null ? Mathf.Max(1f, pr.WeightKg) : RefKg; }
                return massKg;
            }
            set { massKg = Mathf.Max(1f, value); }
        }
        /// <summary>Kutle olcegi: ayni yara kucuk hayvanda kan hacminin daha buyuk payi (120 kg = 1).</summary>
        public float MassK { get { return Mathf.Clamp(Mathf.Pow(RefKg / MassKg, MassExp) * MidBump(MassKg), 0.04f, 5f); } }

        /// <summary>Orta boy (200-1500 kg, tepe ~550 kg) hayvanlarda pihtilasma esigi tek iyi govde atisini 3-4 dk'ya uzatiyordu:
        /// log-kutle cani ile akis x1.5'e kadar artar (Megaloceros kosarken ~2.2 dk). Kucuk ve dev turler neredeyse degismez.</summary>
        static float MidBump(float kg) { float x = Mathf.Log(kg / 550f) / 0.75f; return 1f + 0.8f * Mathf.Exp(-0.5f * x * x); }   // creature c15: 0.5 -> 0.8 (gercek AI ile geyik 2.8 dk yasiyordu; hedef ~2 dk)

        /// <summary>Bolgenin kanama carpani (yara yerindeki damarlar). Kafa/kemik az, boyun cok.</summary>
        public static float ZoneBleed(string bone, bool head)
        {
            if (head) return 0.35f;
            if (string.IsNullOrEmpty(bone)) return 1f;
            if (bone.StartsWith("Neck")) return 1.4f;
            if (bone == "Spine" || bone.StartsWith("Chest")) return 1f;          // gogus / bogur: akciger, karaciger
            if (bone == "Hips") return 0.8f;                                    // sagri
            if (bone.StartsWith("Thigh") || bone.StartsWith("UpperArm")) return 0.7f;
            if (bone.StartsWith("Trunk")) return 0.6f;
            if (bone == "Tail1") return 0.45f;
            if (bone.StartsWith("Tail")) return 0.3f;
            if (bone.StartsWith("Shin") || bone.StartsWith("Forearm") || bone.StartsWith("Cannon") || bone.StartsWith("Hoof")) return 0.35f;
            if (bone == "Head" || bone == "Jaw") return 0.35f;
            return 0.8f;
        }

        /// <summary>Zone int (0 govde, 1 bas, 2 bacak) icin varsayilan bolge carpani (hayvan isirigi).</summary>
        static float ZoneBleed(int zone) { return zone == 1 ? 0.35f : (zone == 2 ? 0.6f : 1f); }

        /// <summary>Son olum nedeninin ayrintisi (log / test).</summary>
        public string DeathDetail = "";

        readonly List<Wound> wounds = new List<Wound>();
        /// <summary>Iyilesmis derin yara sayisi (eski yara izi: kucuk deger kaybi).</summary>
        public int OldWounds;
        /// <summary>Hayvan kosuyor / zorlaniyor (PrimalPrey her kare yazar): pihtilasma yavaslar, kanama artar.</summary>
        [System.NonSerialized] public bool Exerting;
        /// <summary>creature c15: stres (adrenalin, nabiz) 0..1. Yaralaninca ve kosarken 1; durunca ~2.5 dk'da (3 oyun saati)
        /// yavasca soner. Kosu carpanlari buna gore islenir: kacip sonra suruyle yuruyen yarali hayvan da kosuyormus gibi
        /// kanar (eskiden kacis ~30 sn surup yuruyunce iyi govde atisli geyik 3.1 dk yasiyordu; hedef 1.5-2.5 dk).</summary>
        public float Stress01;
        const float StressTauH = 3f;
        /// <summary>Enfeksiyon seyri: true = olumcul, false = iyilesir (enfekte olurken belirlenir).</summary>
        bool infFatal; float infRate, infPeak, infValue = 0.5f; bool infected;
        /// <summary>Olunce (kan / enfeksiyon) PrimalPrey cagirir.</summary>
        public System.Action<string> OnWoundDeath;
        public bool Dead { get; private set; }
        /// <summary>Test sayaclari.</summary>
        public float LastBleedStartHour = -1f;

        public bool Infected { get { return infected; } }
        public int WoundCount { get { return wounds.Count; } }

        // ---------------------------------------------------------------- etkiler (PrimalPrey okur)
        /// <summary>Hiz carpani: kirik bacak 0.4-0.6, dusuk kan (&lt; 0.35) ve ates yavaslatir.</summary>
        public float SpeedMul
        {
            get
            {
                float k = 1f;
                if (BrokenLegMask != 0) k *= LegMul;
                if (Blood01 < 0.35f) k *= Mathf.Lerp(0.45f, 1f, Blood01 / 0.35f);
                k *= 1f - 0.4f * Infection01;
                return k;
            }
        }
        float LegMul { get { int n = Bits(BrokenLegMask); return n >= 2 ? 0.4f : legMul; } }
        float legMul = 0.5f;
        /// <summary>Saldiri gucu carpani.</summary>
        public float AttackMul
        {
            get
            {
                float k = 1f;
                if (BrokenLegMask != 0) k *= 0.6f;
                if (Blood01 < 0.35f) k *= Mathf.Lerp(0.5f, 1f, Blood01 / 0.35f);
                k *= 1f - 0.45f * Infection01;
                return k;
            }
        }
        /// <summary>Kacis esigine eklenir (0..0.35).</summary>
        public float FleeBonus { get { return (BrokenLegMask != 0 ? 0.25f : 0f) + (Blood01 < 0.5f ? 0.1f : 0f) + 0.1f * Infection01; } }
        /// <summary>Can yenilenme carpani (ates dusurur).</summary>
        public float RegenMul { get { return Mathf.Clamp01(1f - 1.2f * Infection01) * (Blood01 < 0.35f ? 0.5f : 1f); } }
        /// <summary>Zayif: dusuk kan ya da agir ates.</summary>
        public bool Weak { get { return Blood01 < 0.35f || Infection01 > 0.6f; } }

        /// <summary>Hedef yonu icin goz carpani (kaybedilen gozun tarafi ~0.25, iki goz 0.1).</summary>
        public float EyeFactor(Vector3 worldDir)
        {
            if (!LeftEyeLost && !RightEyeLost) return 1f;
            if (LeftEyeLost && RightEyeLost) return 0.1f;
            float side = Vector3.Dot(transform.right, worldDir);
            bool lostSide = LeftEyeLost ? side < 0.15f : side > -0.15f;
            return lostSide ? 0.25f : 0.9f;
        }

        static int Bits(int m) { int n = 0; while (m != 0) { n += m & 1; m >>= 1; } return n; }

        // ---------------------------------------------------------------- yara alma

        /// <summary>
        /// Agir darbe sonucu: kanayan yara (+ belki goz / bacak). share = hasar / azami can. zone: 0 govde, 1 bas, 2 bacak.
        /// legBit: bacak bolgesinde hangi bacak (-1 bilinmiyor). bite: hayvan isirigi / pencesi. Verilen yara turu doner (-1 yok).
        /// </summary>
        public int TakeHeavyHit(float share, float rawDamage, int zone, int legBit, bool bite, Vector3 worldPos) { return TakeHeavyHit(share, rawDamage, zone, legBit, bite, worldPos, -1f, -1f); }

        /// <summary>intensity: yaranin derinligi (iyi mizrak atisi ~1, bolge carpani ve kafa carpani haric; kalin deri dusulmus).
        /// zoneBleed: ZoneBleed(kemik). -1 = hasardan / zone'dan tahmin.</summary>
        public int TakeHeavyHit(float share, float rawDamage, int zone, int legBit, bool bite, Vector3 worldPos, float intensity, float zoneBleed)
        {
            if (Dead) return -1;
            float sev = Mathf.Clamp01(share * 1.3f + rawDamage / 400f);
            if (intensity < 0f) intensity = Mathf.Clamp(rawDamage / 45f, 0f, 1.5f);
            if (zoneBleed < 0f) zoneBleed = ZoneBleed(zone);
            if (sev < 0.08f && intensity < 0.2f) return -1;
            int kind = bite ? 1 : 0;
            AddBleed(intensity, zoneBleed, sev, bite, worldPos, kind);
            // goz: bas / yuz darbesi; olasilik hasar payiyla artar
            if (zone == 1 && !(LeftEyeLost && RightEyeLost))
            {
                float pe = Mathf.Clamp01((sev - 0.25f) * (bite ? 0.9f : 0.6f));
                if (Random.value < pe)
                {
                    bool left = Vector3.Dot(worldPos - transform.position, transform.right) < 0f;
                    if (left && LeftEyeLost) left = false; else if (!left && RightEyeLost) left = true;
                    if (left) LeftEyeLost = true; else RightEyeLost = true;
                    Fire(2, worldPos);
                    kind = 2;
                }
            }
            // bacak: bacak bolgesine sert darbe kirar
            if (zone == 2)
            {
                float pl = Mathf.Clamp01((sev - 0.3f) * (bite ? 1.1f : 0.8f));
                if (Random.value < pl)
                {
                    int bit = legBit >= 0 ? legBit : Random.Range(0, 4);
                    if ((BrokenLegMask & (1 << bit)) == 0)
                    {
                        if (BrokenLegMask == 0) legMul = Random.Range(0.4f, 0.6f);
                        BrokenLegMask |= 1 << bit;
                        Fire(3, worldPos);
                        kind = 3;
                    }
                }
            }
            return kind;
        }

        /// <summary>Eski imza (testler): sev 0..1 -> yogunluk sev*1.5, govde bolgesi.</summary>
        public void AddWound(float sev, bool bite, Vector3 worldPos, int kind)
        {
            sev = Mathf.Clamp01(sev);
            AddBleed(sev * 1.5f, 1f, sev, bite, worldPos, kind);
        }

        /// <summary>Kanayan yara: intensity 0..1.5 (1 = iyi mizrak atisi), zoneBleed bolge carpani (ZoneBleed).</summary>
        public void AddBleed(float intensity, float zoneBleed, float sev, bool bite, Vector3 worldPos, int kind)
        {
            if (Dead) return;
            intensity = Mathf.Clamp(intensity, 0f, 1.5f);
            float rate = BleedK * MassK * zoneBleed * Mathf.Pow(intensity, 1.5f);
            float deep = Mathf.Clamp01(intensity * zoneBleed);
            Stress01 = 1f;
            wounds.Add(new Wound { Severity = Mathf.Clamp01(sev), Bite = bite, Rate = rate, Rate0 = rate, Tau = ClotTau0 + ClotTauDeep * deep * deep });
            if (wounds.Count > 8) wounds.RemoveAt(0);
            if (LastBleedStartHour < 0f) LastBleedStartHour = HoursNow;
            if (LogWounds) Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, null, "{0}", "[PrimalInjury] " + name + " yara: yogunluk " + intensity.ToString("0.00") + " bolge " + zoneBleed.ToString("0.00") + " kg " + MassKg.ToString("0") +
                " -> akis " + rate.ToString("0.000") + "/sa, tau " + wounds[wounds.Count - 1].Tau.ToString("0.00") + " sa, kan " + Blood01.ToString("0.00"));
            Fire(kind, worldPos);
        }

        /// <summary>Her yara ve olum nedeni konsola yazilir.</summary>
        public static bool LogWounds = true;

        void Fire(int kind, Vector3 pos) { var e = Injured; if (e != null) e(this, kind, pos); }

        static float HoursNow { get { return Time.time * 24f / Mathf.Max(1f, PrimalEcology.DayLength); } }

        // ---------------------------------------------------------------- zaman

        void Update()
        {
            if (Dead) return;
            float h = Time.deltaTime * 24f / Mathf.Max(1f, PrimalEcology.DayLength) * Mathf.Max(0f, DebugHourScale);
            if (h > 0f) Advance(h);
        }

        /// <summary>Oyun saati kadar ilerletir (test icin dogrudan da cagrilabilir; buyuk adimlari boler).</summary>
        public void Advance(float hours)
        {
            while (hours > 0f && !Dead)
            {
                float h = Mathf.Min(hours, 0.02f);
                hours -= h;
                Step(h);
            }
        }

        void Step(float h)
        {
            bool ex = Exerting || DebugForceExert;
            if (ex) Stress01 = 1f; else Stress01 *= Mathf.Exp(-h / StressTauH);
            float run = Mathf.Lerp(1f, RunBleedMul, Stress01), clot = Mathf.Lerp(1f, RunClotMul, Stress01);
            float pressure = 0.45f + 0.55f * Mathf.Clamp01(Blood01);      // kan azaldikca basinc ve akis duser
            float total = 0f, vis = 0f, refRate = Mathf.Max(1e-4f, BleedK * MassK);
            for (int i = wounds.Count - 1; i >= 0; i--)
            {
                var w = wounds[i];
                w.Age += h;
                total += Mathf.Min(w.Rate * run, WoundFlowCap) * pressure;
                vis += w.Rate * run / refRate;
                w.Rate *= Mathf.Exp(-h / (w.Tau * clot));
                // enfeksiyon: derin, temizlenmemis yara; ilk 24 saatte saatlik kucuk olasilik (isirik daha kirli)
                if (!infected && w.Severity >= 0.35f && w.Age < 24f)
                {
                    float pH = w.Severity * (w.Bite ? 0.025f : 0.012f);
                    if (Random.value < pH * h) BeginInfection();
                }
                // iyilesti (kabuk): listeden duser, iz kalir
                if (w.Age > 30f) { if (w.Severity >= 0.35f) OldWounds++; wounds.RemoveAt(i); }
            }
            BleedPerHour = total;
            BleedVisual01 = Mathf.Clamp01(vis);
            BleedLitersPerHour = total * 0.07f * MassKg;
            Blood01 -= total * h;
            if (total < 0.05f) Blood01 = Mathf.Min(1f, Blood01 + 0.04f * h * (1f - Infection01));
            if (infected)
            {
                if (infFatal) Infection01 += infRate * h;
                else
                {
                    if (infRate > 0f) { Infection01 += infRate * h; if (Infection01 >= infPeak) infRate = -0.02f; }
                    else { Infection01 += infRate * h; if (Infection01 <= 0f) { Infection01 = 0f; infected = false; } }
                }
            }
            if (Blood01 <= 0f) { Blood01 = 0f; DeathDetail = "kan kaybi: " + wounds.Count + " yara, ilk kanamadan " + ((HoursNow - LastBleedStartHour) * Mathf.Max(1f, PrimalEcology.DayLength) / 24f).ToString("0") + " sn, kg " + MassKg.ToString("0"); Die("bleed"); }
            else if (Infection01 >= 1f) { Infection01 = 1f; Die("infection"); }
        }

        /// <summary>Enfeksiyon baslar: %55 olumcul (1-3 oyun gununde), %45 bir zirveden sonra iyilesir.</summary>
        public void BeginInfection()
        {
            if (infected || Dead) return;
            infected = true;
            infFatal = Random.value < 0.55f;
            infRate = infFatal ? 1f / Random.Range(24f, 72f) : 1f / Random.Range(20f, 40f);
            infPeak = Random.Range(0.3f, 0.7f);
            infValue = Random.Range(0.4f, 0.6f);
            Infection01 = Mathf.Max(Infection01, 0.02f);
        }

        void Die(string cause)
        {
            if (Dead) return;
            Dead = true;
            DeathCause = cause;
            if (LogWounds) Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, null, "{0}", "[PrimalInjury] " + name + " OLDU (" + cause + ") " + DeathDetail);
            var cb = OnWoundDeath;
            if (cb != null) cb(cause);
        }

        /// <summary>Baska nedenle (av / saldiri) oldu.</summary>
        public void MarkKilled()
        {
            if (Dead) return;
            Dead = true;
            if (string.IsNullOrEmpty(DeathCause)) DeathCause = "kill";
        }

        // ---------------------------------------------------------------- satis

        /// <summary>
        /// Lesin satis carpani: temiz av 1, kan kaybi ~0.85, enfeksiyondan olum ~0.4-0.6, enfekte av 1 - 0.5*enf,
        /// eski yara / kirik / goz kucuk ceza. 0.3..1.
        /// </summary>
        public float CarcassValueFactor()
        {
            float k = 1f;
            if (DeathCause == "infection") k = infValue;
            else
            {
                if (DeathCause == "bleed") k = 0.85f;
                k *= 1f - 0.5f * Infection01;
            }
            k -= Mathf.Min(0.1f, OldWounds * 0.03f + (wounds.Count > 0 && DeathCause != "bleed" ? 0.02f * Mathf.Min(3, wounds.Count) : 0f));
            if (BrokenLegMask != 0) k -= 0.04f;
            if (LeftEyeLost || RightEyeLost) k -= 0.02f;
            return Mathf.Clamp(k, 0.3f, 1f);
        }
    }
}
