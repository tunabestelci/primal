using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Suru: ayni turden birlikte yasayan hayvanlar, ortak yurt (biyomundaki dogum noktasi) ve gunluk duzen.
    ///  Yurt   : yurdun cevresinde otlar / dinlenir (PrimalPrey yumusak tasma ile yurtta tutar).
    ///  Suya   : vakti gelince onder hayvan patikadan (PrimalWorldMap.Paths) ya da dogrudan guvenli bir rotadan
    ///           nehre iner; digerleri tek sira (buyukler) ya da gevsek grup (kucukler) halinde arkasindan gelir.
    ///  Icme   : kiyida yan yana dizilir, suya bakip basini egip icer.
    ///  Donus  : ayni yoldan yurda doner. Biri urker/savasirsa gezi iptal olur.
    ///  Gunluk duzen: suru susuzlugu (uyelerin ortalamasi) esigi asinca suya iner (gece uyuyan suru inmez);
    ///           otlak tukenince (aclik + sure) onder suruyu yurdun icinde yeni bir otlaga tasir (tek sira);
    ///           suru uyurken / dinlenirken 1-2 nobetci uyanik kalir, nobet ~1 dk'da bir devredilir;
    ///           kiyida yer azsa ikinci sirada beklenir, icen yerini siradakine birakir.
    /// Saf C# nesnesi: PrimalHuntGame dogurur ve TickAll ile surer.
    /// </summary>
    public class PrimalHerd
    {
        public static readonly List<PrimalHerd> All = new List<PrimalHerd>();

        public enum Phase { Home, ToWater, Drinking, Return, Move }

        public PreySpecies Species;
        public readonly List<PrimalPrey> Members = new List<PrimalPrey>();
        public Vector3 Home;
        public float HomeRadius = 80f;
        /// <summary>Yurt biyom haritasindan secildi: dolasirken biyomun disina pek cikmaz.</summary>
        public bool UseBiome;

        public Phase Now = Phase.Home;
        public float NextTripAt;
        public float PhaseUntil;
        public readonly List<Vector3> Route = new List<Vector3>();
        public int RouteIdx;
        public bool OnPath;
        public Vector3 Water, WaterFacing = Vector3.forward;

        bool shoreDone, hasShore;
        Vector3 shore, shoreFacing;

        // ---- gunluk duzen
        /// <summary>Su anki otlak (yurdun icinde; suru zamanla yer degistirir).</summary>
        public Vector3 Pasture;
        public float PastureUntil;
        /// <summary>Suru ihtiyaclarinin baslangic tohumu (suruler farkli zamanlarda susasin).</summary>
        public float NeedSeed;
        /// <summary>Her su gezisinde artar (kim icti takibi).</summary>
        public int TripId;
        public float FracSleep, FracRest, FracGraze, FracWatch, AvgThirst, MaxThirst, AvgHunger, AvgFatigue;
        float statsAt = -1f, maxBodyR = 1f;
        Vector3 centroid;
        readonly List<PrimalPrey> drinkQueue = new List<PrimalPrey>();
        readonly Dictionary<PrimalPrey, KeyValuePair<int, Vector3>> spotCache = new Dictionary<PrimalPrey, KeyValuePair<int, Vector3>>();
        readonly List<PrimalPrey> sentinels = new List<PrimalPrey>();
        readonly Dictionary<PrimalPrey, int> spotShift = new Dictionary<PrimalPrey, int>();
        float drinkStart, drinkExtUntil;

        /// <summary>creature c15: bu icme yerinde burun suya yetismiyor: yanda baska bir yer dener (en fazla 4); sonra false.</summary>
        public bool ShiftSpot(PrimalPrey me)
        {
            int sh; spotShift.TryGetValue(me, out sh);
            if (sh >= 4) return false;
            spotShift[me] = sh + 1;
            return true;
        }

        /// <summary>Birisi gercekten iciyor (burun suda): icme evresi uzar (en fazla ~75 sn), yarim kanmis donulmez.</summary>
        public void StillDrinking(float now)
        {
            if (Now != Phase.Drinking) return;
            if (drinkExtUntil < 0f) drinkExtUntil = PhaseUntil + 75f;
            PhaseUntil = Mathf.Min(Mathf.Max(PhaseUntil, now + 6f), drinkExtUntil);
        }

        /// <summary>Otlamanin merkezi: otculde otlak, yirticida yurt (bolge).</summary>
        public Vector3 Center { get { return Species != null && Species.Hunts ? Home : Pasture; } }
        public float CenterRadius { get { return Species != null && Species.Hunts ? HomeRadius : PastureRadius; } }
        public float PastureRadius { get { Stats(); return Mathf.Clamp(HomeRadius * 0.45f, 14f, 38f) + maxBodyR * 3f; } }
        /// <summary>Uyelerin agirlik merkezi (seyrek hesaplanir).</summary>
        public Vector3 Centroid { get { Stats(); return centroid; } }
        /// <summary>Bundan uzaktaki uye suruden kopmus sayilir.</summary>
        public float CohesionRadius { get { Stats(); return 16f + maxBodyR * 4f + Mathf.Sqrt(Members.Count) * maxBodyR * 2f; } }

        /// <summary>Suya en fazla bu kadar uzaktaki suruler gider (m).</summary>
        public const float MaxTrip = 1100f;

        public static PrimalHerd Create(PreySpecies sp, Vector3 home, float radius, bool useBiome)
        {
            var h = new PrimalHerd { Species = sp, Home = home, HomeRadius = radius, UseBiome = useBiome };
            // ilk gezi: suruler farkli zamanlarda insin (nehir hep canli olsun) - susuzluk tohumu + kisa bekleme
            h.NextTripAt = Time.time + Random.Range(8f, 30f);
            h.NeedSeed = Random.value;
            h.Pasture = home;
            h.PastureUntil = Time.time + Random.Range(60f, 240f);
            All.Add(h);
            return h;
        }

        public PrimalPrey Leader
        {
            get
            {
                // creature c15: kan kaybindan halsiz uye (yatip olecek) suruyu yonetmez; yoksa suru onun yaninda donar
                for (int i = 0; i < Members.Count; i++) { var m = Members[i]; if (m != null && !m.IsDead && !m.IsFaint) return m; }
                for (int i = 0; i < Members.Count; i++) { var m = Members[i]; if (m != null && !m.IsDead) return m; }
                return null;
            }
        }

        /// <summary>Tek sirada bu hayvanin onundeki (yoksa onder).</summary>
        public PrimalPrey Predecessor(PrimalPrey me)
        {
            PrimalPrey prev = null;
            for (int i = 0; i < Members.Count; i++)
            {
                var m = Members[i];
                if (m == null || m.IsDead) continue;
                if (m == me) return prev;
                if (m.IsTravelling) prev = m;
            }
            return prev;
        }

        public int IndexOf(PrimalPrey me)
        {
            int k = 0;
            for (int i = 0; i < Members.Count; i++)
            {
                var m = Members[i];
                if (m == null || m.IsDead) continue;
                if (m == me) return k;
                k++;
            }
            return 0;
        }

        public int AliveCount
        {
            get { int n = 0; for (int i = 0; i < Members.Count; i++) if (Members[i] != null && !Members[i].IsDead) n++; return n; }
        }

        // ================================================================ dongu

        static float nextTick;

        /// <summary>Tum surulerin gunluk duzeni (seyrek: 4 Hz yeter).</summary>
        public static void TickAll()
        {
            PrimalPackHunt.TickAll();
            // (alan yeniden yuklemesiz Play'de onceki oturumdan kalan buyuk deger takilmasin)
            if (Time.time < nextTick && nextTick - Time.time < 1f) return;
            nextTick = Time.time + 0.25f;
            for (int i = All.Count - 1; i >= 0; i--)
            {
                var h = All[i];
                for (int k = h.Members.Count - 1; k >= 0; k--)
                    if (h.Members[k] == null || h.Members[k].IsDead) h.Members.RemoveAt(k);
                if (h.Members.Count == 0) { All.RemoveAt(i); continue; }
                h.Tick(Time.time);
            }
        }

        /// <summary>Uye istatistikleri (agirlik merkezi, etkinlik oranlari, ortalama ihtiyaclar); karede bir kez.</summary>
        void Stats()
        {
            if (Time.time == statsAt) return;
            statsAt = Time.time;
            int n = 0, sl = 0, rs = 0, gr = 0, wa = 0;
            float th = 0f, mth = 0f, hu = 0f, fa = 0f, mb = 0.5f;
            Vector3 c = Vector3.zero;
            for (int i = 0; i < Members.Count; i++)
            {
                var m = Members[i];
                if (m == null || m.IsDead) continue;
                n++;
                c += m.transform.position;
                if (m.IsAsleep) sl++; else if (m.IsResting) rs++; else if (m.IsGrazing) gr++;
                if (m.IsSentinel) wa++;
                th += m.Thirst; mth = Mathf.Max(mth, m.Thirst); hu += m.Hunger; fa += m.Fatigue;
                mb = Mathf.Max(mb, m.BodyRadius);
            }
            maxBodyR = mb;
            if (n == 0) return;
            centroid = c / n;
            FracSleep = sl / (float)n; FracRest = rs / (float)n; FracGraze = gr / (float)n; FracWatch = wa / (float)n;
            AvgThirst = th / n; MaxThirst = mth; AvgHunger = hu / n; AvgFatigue = fa / n;
        }

        void Tick(float now)
        {
            Stats();
            bool upset = false;
            for (int i = 0; i < Members.Count; i++) if (Members[i].IsUpset) { upset = true; break; }
            if (upset && Now != Phase.Home) { Abort(now); return; }
            UpdateSentinels(now, upset);
            if ((Now == Phase.ToWater || Now == Phase.Return || Now == Phase.Move) && Watchdog(now)) return;

            switch (Now)
            {
                case Phase.Home:
                    if (now < NextTripAt || upset || PrimalPackHunt.Of(this) != null) break;
                    // suya: suru susadiysa (en susuz uye cok susadiysa da); uyuyan suru (gece) yalniz cok susayinca kalkar
                    bool sleepy = FracSleep + FracRest * 0.5f > 0.4f;
                    if ((AvgThirst > 0.6f || MaxThirst > 0.92f) && (!sleepy || MaxThirst > 0.98f))
                    {
                        if (!PlanTrip(now)) NextTripAt = now + Random.Range(60f, 120f);
                        break;
                    }
                    // yeni otlak: otculer, suru uyanik ve ackenken, otlakta yeterince kaldiysa
                    if (now > PastureUntil && Species != null && !Species.Hunts && !sleepy && AvgHunger > 0.3f && AliveCount > 0)
                    {
                        if (!PlanMove(now)) PastureUntil = now + Random.Range(40f, 80f);
                    }
                    break;
                case Phase.ToWater:
                    if (now > PhaseUntil) Abort(now);
                    break;
                case Phase.Move:
                    if (now > PhaseUntil) { var l = Leader; if (l != null) Pasture = l.transform.position; ArriveMove(now); }
                    break;
                case Phase.Drinking:
                    // herkes kandi (en az birkac saniye) ya da sure doldu: donus
                    if (now > PhaseUntil || (now > drinkStart + 5f && AllDrank())) BeginReturn(now);
                    break;
                case Phase.Return:
                    {
                        var l = Leader;
                        if (now > PhaseUntil || (l != null && Flat(Home - l.transform.position).magnitude < HomeRadius * 0.45f)) ArriveHome(now);
                    }
                    break;
            }
        }

        void Abort(float now)
        {
            Now = Phase.Home;
            Route.Clear();
            Vector2 iv = Species != null ? Species.DrinkInterval : new Vector2(240f, 420f);
            NextTripAt = now + Random.Range(iv.x, iv.y) * 0.4f;
        }

        // creature 15b: ulasilamayan su noktasi (lider yolda takildi): bir sure oraya gidilmez
        Vector3 badWater;
        float badWaterUntil = -1f;
        const float BadWaterR = 30f;

        /// <summary>Lider suya ulasamadi (ucurum / kaya / sig olmayan kiyi): bu su noktasi ~15 dk elenir, suru kisa bir
        /// beklemeden sonra baska bir suya gider (eskiden takildigi yerde bos "icme" yapip susuz donuyordu).</summary>
        public void WaterUnreachable(float now)
        {
            if (Now != Phase.ToWater) return;
            badWater = Water;
            badWaterUntil = now + 900f;
            Now = Phase.Home;
            Route.Clear();
            RouteIdx = 0;
            NextTripAt = now + Random.Range(4f, 10f);
        }

        // ================================================================ yol bekcisi (creature c15)
        // Onder bir ara noktada takilirsa (karli sirt, mesa cikintisi, kaya) eskiden yalniz son noktada vazgeciliyordu;
        // aradaki takilmada rota indeksi bosuna ilerliyor, suru yerinde sayip susuz kaliyordu. Simdi: onder ~35 sn
        // gercekten ilerlemezse (ya da rotadan 30 m+ saparsa) bulundugu yerden yerel bir zemin izgarasinda (A*) egimi
        // yurunur bir yol bulunur ve rotaya eklenir; ucuncu denemede su noktasi elenir (WaterUnreachable), baska suya gidilir.
        float watchAt, progAt, progBest, offSince = -1f;
        Vector3 progPos, legFrom;
        int stalls;
        Vector3 lastStallPos;
        /// <summary>Yerel (A*) yol bacagi suruyor: yol egimi zaten denetlendi, yolcular uçurum kacinmasini atlar.</summary>
        public float LocalLegUntil = -1f;
        public bool LocalLeg { get { return Time.time < LocalLegUntil; } }
        /// <summary>Test / log: yeniden planlama ve vazgecme sayaclari.</summary>
        public static int ReplanCount, ReplanFail, GiveUpCount;
        public int Stalls { get { return stalls; } }

        void ResetWatch(float now, Vector3 from, bool newTrip)
        {
            progAt = now; progPos = from; progBest = RouteLength(from); offSince = -1f; watchAt = now + 1f;
            legFrom = from;
            if (newTrip) { stalls = 0; LocalLegUntil = -1f; }
        }

        /// <summary>Onderin ilerleyisi: gercek yer degistirme + kalan rota kisaliyor mu. Takildiysa yeniden planlar (true).</summary>
        bool Watchdog(float now)
        {
            if (now < watchAt) return false;
            watchAt = now + 1f;
            var l = Leader;
            if (l == null) return false;
            Vector3 lp = l.transform.position;
            float rem = RouteLength(lp);
            // ilerleme: kalan yol kisaldi VE hayvan gercekten yer degistirdi (ara nokta atlamak ilerleme sayilmaz)
            if (rem < progBest - 3f && Flat(lp - progPos).magnitude > 4f) { progBest = rem; progAt = now; progPos = lp; }
            else if (rem < progBest) progBest = Mathf.Max(rem, progBest - 0.5f);
            float off = OffRoute(lp);
            if (off > 30f + maxBodyR * 2f) { if (offSince < 0f) offSince = now; }
            else offSince = -1f;
            float lim = 32f + maxBodyR * 3f;
            if (now - progAt > lim || (offSince >= 0f && now - offSince > 12f))
            {
                LeaderStuck(now);
                return true;
            }
            return false;
        }

        /// <summary>Onderin su anki rota bacagina (onceki nokta -> siradaki nokta) yatay uzakligi.</summary>
        float OffRoute(Vector3 p)
        {
            if (RouteIdx >= Route.Count || Route.Count == 0) return 0f;
            Vector3 a = RouteIdx > 0 ? Route[RouteIdx - 1] : legFrom, b = Route[RouteIdx];
            Vector3 ab = Flat(b - a), ap = Flat(p - a);
            float t = ab.sqrMagnitude > 0.01f ? Mathf.Clamp01(Vector3.Dot(ap, ab) / ab.sqrMagnitude) : 0f;
            return Flat(p - (a + ab * t)).magnitude;
        }

        static readonly List<Vector3> legTmp = new List<Vector3>();

        /// <summary>Onder takildi (Unstick ya da bekci): yerel A* ile rotaya yeniden baglan; 3 denemeden sonra vazgec.</summary>
        public void LeaderStuck(float now)
        {
            var l = Leader;
            if (l == null || (Now != Phase.ToWater && Now != Phase.Return && Now != Phase.Move)) return;
            stalls++;
            Vector3 from = l.transform.position;
            if (stalls > 3 || Route.Count == 0) { GiveUp(now, l); return; }
            // c15 r2: onceki takilmayla ayni yerde (yeni yol onu yerinden kipirdatmadi): bir daha denemek ~40 sn bosa; hemen vazgec
            bool sameSpot = stalls >= 2 && Flat(from - lastStallPos).magnitude < 5f + l.BodyRadius;
            lastStallPos = from;
            if (sameSpot) { GiveUp(now, l); return; }
            // c15 r2: suru A*'si sig dere / golet gecitlerini de kullanir (en kucuk uyenin gecebilecegi derinlige kadar)
            float ford = 9f;
            for (int i = 0; i < Members.Count; i++) { var m = Members[i]; if (m != null && !m.IsDead) ford = Mathf.Min(ford, m.FordDepth); }
            // en yakin kalan rota noktasi (ilerideki esitlikte ileri olan)
            int best = Mathf.Min(RouteIdx, Route.Count - 1); float bd = float.MaxValue;
            for (int j = Mathf.Max(0, RouteIdx); j < Route.Count; j++)
            {
                float d = Flat(Route[j] - from).magnitude;
                if (d <= bd + 2f) { bd = d; best = j; }
            }
            // hemen yanindaki noktaya takildiysa: bir sonrakine
            if (bd < 6f + l.BodyRadius && best < Route.Count - 1) best++;
            bool waterGoal = Now == Phase.ToWater && best == Route.Count - 1;
            bool reached;
            ReplanCount++;
            if (!LocalPath(from, Route[best], l.BodyRadius, waterGoal, PrimalEcology.CaveDweller(Species), legTmp, out reached, ford) || legTmp.Count == 0)
            {
                ReplanFail++;
                if (stalls >= 2) { GiveUp(now, l); return; }
                ResetWatch(now, from, false);
                if (best > RouteIdx) RouteIdx = best;
                return;
            }
            if (best > RouteIdx) Route.RemoveRange(RouteIdx, best - RouteIdx);
            Route.InsertRange(RouteIdx, legTmp);
            float legLen = 0f; Vector3 a = from;
            for (int i = 0; i < legTmp.Count; i++) { legLen += Flat(legTmp[i] - a).magnitude; a = legTmp[i]; }
            float spd = Mathf.Max(0.6f, TravelSpeedOf(l) * 0.6f);
            LocalLegUntil = now + legLen / spd * 1.5f + 15f;
            ResetWatch(now, from, false);
            PhaseUntil = Mathf.Max(PhaseUntil, now + RouteLength(from) / spd * 2f + 60f);
            if (PrimalInjury.LogWounds && DebugLog)
                Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, null, "{0}", "[PrimalHerd] " + (Species != null ? Species.name : "?") + " " + Now + " takildi #" + stalls + " at " + from.ToString("F0")
                    + " -> yerel yol " + legTmp.Count + " nokta " + legLen.ToString("F0") + " m" + (reached ? "" : " (kismi)"));
        }

        /// <summary>Konsola yeniden planlama satiri (test).</summary>
        public static bool DebugLog = true;

        void GiveUp(float now, PrimalPrey l)
        {
            GiveUpCount++;
            if (Now == Phase.ToWater) { WaterUnreachable(now); return; }
            if (Now == Phase.Move) { Pasture = l.transform.position; ArriveMove(now); return; }
            // donus: yurt onderin bulundugu yere kayar (karada ise)
            if (PrimalEcology.OnLand(l.transform.position, 30f)) { Home = Vector3.Lerp(Home, l.transform.position, 0.6f); Pasture = l.transform.position; }
            ArriveHome(now);
        }

        // ---------------------------------------------------------------- yerel zemin izgarasi (A*)
        const float LpCell = 4f;
        const int LpR = 30;                     // 61 x 61 hucre: +-120 m
        const int LpN = LpR * 2 + 1;
        static float[] lpH, lpG, lpF;
        static byte[] lpS;                      // 0 bilinmiyor, 1 gecilir, 2 kapali, 3 gecilir (sig su: pahali)
        static float lpFord;
        static int[] lpFrom;
        static bool[] lpClosed;
        static readonly List<int> lpHeap = new List<int>();
        static float lpOx, lpOz, lpStartR;
        static Vector3 lpStart;

        static Vector3 LpPos(int i) { return new Vector3(lpOx + (i % LpN) * LpCell, 0f, lpOz + (i / LpN) * LpCell); }

        static bool LpPass(int i, Vector3 goal, float goalR, float margin, bool cave)
        {
            if (lpS[i] != 0) return lpS[i] == 1 || lpS[i] == 3;
            Vector3 p = LpPos(i);
            bool nearGoal = (goalR > 0f && Flat(p - goal).magnitude < goalR) || Flat(p - lpStart).magnitude < lpStartR;   // kiyidan ayrilis / suya varis
            byte r = 2;
            bool wet = false;
            float h; Vector3 n;
            Vector3 q = p; q.y = 300f;   // GroundHeight +60 m ustten 400 m asagi isin atar
            if (PrimalWorld.GroundHeight(q, out h, out n))
            {
                lpH[i] = h; p.y = h;
                bool ok = n.y >= 0.62f && Flat(p).magnitude < PrimalWorld.IslandRadius - 25f;
                if (ok && !nearGoal)
                {
                    if (h < PrimalWorld.WaterLevel + 0.6f) ok = false;
                    else if (PrimalEcology.InRiver(p, 1f)) ok = false;
                    else if (PrimalEcology.NearWater(p, h, 1f) && PrimalEcology.WaterDepth(p) > -0.3f)
                    {
                        // c15 r2: sig dere / golet kenari: hucrenin en derin yeri gecit derinliginden sigsa gecilir (pahali)
                        float dp = -9f;
                        if (lpFord > 0.05f)
                            for (int k = 0; k < 5; k++)
                            {
                                Vector3 o = k == 0 ? Vector3.zero : new Vector3(k == 1 ? 1.6f : k == 2 ? -1.6f : 0f, 0f, k == 3 ? 1.6f : k == 4 ? -1.6f : 0f);
                                dp = Mathf.Max(dp, PrimalEcology.WaterDepth(p + o, false));
                            }
                        if (lpFord > 0.05f && dp <= lpFord) wet = true; else ok = false;
                    }
                }
                if (ok && !cave && PrimalEcology.InCave(p, 4f)) ok = false;
                if (ok && PrimalObstacleSteer.Inside(p, margin)) ok = false;
                if (ok) r = (byte)(wet ? 3 : 1);
            }
            lpS[i] = r;
            return r != 2;
        }

        static void LpPush(int i)
        {
            lpHeap.Add(i);
            int c = lpHeap.Count - 1;
            while (c > 0) { int pr = (c - 1) >> 1; if (lpF[lpHeap[pr]] <= lpF[lpHeap[c]]) break; int t = lpHeap[pr]; lpHeap[pr] = lpHeap[c]; lpHeap[c] = t; c = pr; }
        }

        static int LpPop()
        {
            int top = lpHeap[0], last = lpHeap.Count - 1;
            lpHeap[0] = lpHeap[last]; lpHeap.RemoveAt(last);
            int c = 0, n = lpHeap.Count;
            while (true)
            {
                int a = c * 2 + 1, b = a + 1, m = c;
                if (a < n && lpF[lpHeap[a]] < lpF[lpHeap[m]]) m = a;
                if (b < n && lpF[lpHeap[b]] < lpF[lpHeap[m]]) m = b;
                if (m == c) break;
                int t = lpHeap[m]; lpHeap[m] = lpHeap[c]; lpHeap[c] = t; c = m;
            }
            return top;
        }

        /// <summary>
        /// Yerel yol: from'un cevresindeki 240 m'lik zemin izgarasinda (4 m hucre) goal'e A*. Hucre gecilir: egim &lt; ~52 derece,
        /// deniz / nehir / golet kiyisi / kaya / magara degil. Komsu hucre arasi egim &lt; ~36 derece (baslangicta cikintidan inmek
        /// icin ~50). Hedef izgaranin disindaysa ya da ulasilamiyorsa hedefe en yakin varilabilen hucreye kadar (reached = false).
        /// Noktalar ~8-12 m aralikli, donuslerde korunur. Statik: editor testi de kullanir.
        /// </summary>
        public static bool LocalPath(Vector3 from, Vector3 goal, float bodyR, bool waterGoal, bool cave, List<Vector3> pts, out bool reached, float ford = 0f)
        {
            reached = false;
            lpFord = ford;
            pts.Clear();
            int NN = LpN * LpN;
            if (lpH == null) { lpH = new float[NN]; lpG = new float[NN]; lpF = new float[NN]; lpS = new byte[NN]; lpFrom = new int[NN]; lpClosed = new bool[NN]; }
            System.Array.Clear(lpS, 0, NN); System.Array.Clear(lpClosed, 0, NN);
            for (int i = 0; i < NN; i++) { lpG[i] = float.MaxValue; lpFrom[i] = -1; }
            lpHeap.Clear();
            lpOx = from.x - LpR * LpCell; lpOz = from.z - LpR * LpCell;
            lpStart = from; lpStartR = 7f + bodyR;
            float margin = Mathf.Clamp(bodyR * 0.6f, 0.4f, 3f);
            float goalR = waterGoal ? 8f + bodyR * 2f : 0f;
            int start = LpR * LpN + LpR;
            float h0; Vector3 n0; Vector3 q0 = from; q0.y = 300f;
            lpH[start] = PrimalWorld.GroundHeight(q0, out h0, out n0) ? h0 : from.y;
            lpS[start] = 1;
            lpG[start] = 0f;
            lpF[start] = Flat(goal - from).magnitude;
            LpPush(start);
            int bestIdx = start; float bestH = lpF[start];
            float doneR = Mathf.Max(LpCell * 0.8f, waterGoal ? 3f + bodyR : 0f);
            int exp = 0;
            while (lpHeap.Count > 0 && exp < 3800)
            {
                int cur = LpPop();
                if (lpClosed[cur]) continue;
                lpClosed[cur] = true; exp++;
                Vector3 cp = LpPos(cur);
                float hd = Flat(goal - cp).magnitude;
                if (hd < bestH) { bestH = hd; bestIdx = cur; }
                if (hd <= doneR) { reached = true; bestIdx = cur; break; }
                int cx = cur % LpN, cz = cur / LpN;
                bool nearStart = Mathf.Abs(cx - LpR) <= 1 && Mathf.Abs(cz - LpR) <= 1;
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dz == 0) continue;
                        int nx = cx + dx, nz = cz + dz;
                        if (nx < 0 || nz < 0 || nx >= LpN || nz >= LpN) continue;
                        int nb = nz * LpN + nx;
                        if (lpClosed[nb] || !LpPass(nb, goal, goalR, margin, cave)) continue;
                        // c15 r2: capraz adimda iki yan hucre de gecilir olmali (iki kaya / buz sivrisi arasindan kose kesme yok)
                        if (dx != 0 && dz != 0 && (!LpPass(cz * LpN + nx, goal, goalR, margin, cave) || !LpPass(nz * LpN + cx, goal, goalR, margin, cave))) continue;
                        float d = (dx != 0 && dz != 0) ? LpCell * 1.4142f : LpCell;
                        float dh = Mathf.Abs(lpH[nb] - lpH[cur]);
                        if (dh > d * (nearStart ? 1.2f : 0.72f)) continue;
                        float ng = lpG[cur] + d * (1f + 1.5f * dh / d) * (lpS[nb] == 3 ? 2.5f : 1f);
                        if (ng >= lpG[nb]) continue;
                        lpG[nb] = ng; lpFrom[nb] = cur;
                        lpF[nb] = ng + Flat(goal - LpPos(nb)).magnitude;
                        LpPush(nb);
                    }
            }
            if (bestIdx == start) return false;
            // zincir (hedeften baslangica), ters cevir; seyrelt: donuslerde ve ~10 m'de bir nokta
            var chain = new List<int>();
            for (int c = bestIdx; c >= 0 && c != start; c = lpFrom[c]) chain.Add(c);
            chain.Reverse();
            Vector3 last = from; Vector3 lastDir = Vector3.zero;
            for (int i = 0; i < chain.Count; i++)
            {
                Vector3 p = LpPos(chain[i]); p.y = lpH[chain[i]];
                bool end = i == chain.Count - 1;
                Vector3 nd = end ? Vector3.zero : Flat(LpPos(chain[i + 1]) - LpPos(chain[i])).normalized;
                bool turn = !end && lastDir.sqrMagnitude > 0f && Vector3.Dot(nd, lastDir) < 0.9f;
                if (end || turn || Flat(p - last).magnitude >= 10f) { pts.Add(p); last = p; }
                if (!end) lastDir = nd;
            }
            // hedefe varildiysa son nokta rotanin hedef noktasiyla ortusur (rota zaten o noktayla devam eder)
            if (reached && pts.Count > 1 && Flat(pts[pts.Count - 1] - goal).magnitude < LpCell * 1.5f) pts.RemoveAt(pts.Count - 1);
            return pts.Count > 0;
        }

        void ArriveHome(float now)
        {
            Now = Phase.Home;
            Route.Clear();
            // susuzluk tekrar birikene kadar zaten inmez; bu yalnizca kisa bir bekleme
            NextTripAt = now + Random.Range(30f, 60f);
            PastureUntil = Mathf.Max(PastureUntil, now + Random.Range(60f, 120f));
        }

        void ArriveMove(float now)
        {
            Now = Phase.Home;
            Route.Clear();
            PastureUntil = now + Random.Range(150f, 320f);
        }

        /// <summary>Yurdun icinde yeni bir otlak secer, onder suruyu tek sira oraya goturur.</summary>
        bool PlanMove(float now)
        {
            var l = Leader;
            if (l == null) return false;
            Vector3 from = l.transform.position;
            float pr = PastureRadius;
            for (int t = 0; t < 10; t++)
            {
                Vector2 r = Random.insideUnitCircle * HomeRadius * 0.75f;
                Vector3 p = Home + new Vector3(r.x, 0f, r.y);
                float d = Flat(p - from).magnitude;
                if (d < pr * 1.3f || d > HomeRadius * 1.6f) continue;
                if (PrimalEcology.InRiver(p, 4f) || PrimalEcology.CrossesRiver(from, p)) continue;
                if (!PrimalEcology.CaveDweller(Species) && PrimalEcology.InCave(p, 15f)) continue;   // otlak magarada olmaz
                if (!PrimalEcology.OnLand(p, 30f)) continue;   // otlak denizde / ada disinda olmaz
                if (UseBiome && Species != null && Species.HomeBiomes != null && Species.HomeBiomes.Length > 0 && PrimalEcology.MapReady
                    && System.Array.IndexOf(Species.HomeBiomes, PrimalWorldMap.BiomeAt(p)) < 0) continue;
                Vector3 q = p; q.y = 250f;
                float h; Vector3 n;
                if (PrimalWorld.GroundHeight(q, out h, out n))
                {
                    if (h < PrimalWorld.WaterLevel + 0.8f || n.y < 0.7f || (PrimalEcology.NearWater(p, h, 4f) && PrimalEcology.WaterDepth(p) > -0.5f)) continue;
                    p.y = h;
                }
                if (t < 8 && !PrimalObstacleSteer.TargetOk(from, p, l.BodyRadius)) continue;   // bugs: ulasilamaz otlak (ucurum, mesa, kaya) secme
                DirectRoute(from, p, Route);
                RouteIdx = 0;
                Pasture = p;
                Now = Phase.Move;
                PhaseUntil = now + RouteLength(from) / Mathf.Max(0.6f, TravelSpeedOf(l) * 0.55f) * 2f + 40f;
                ResetWatch(now, from, true);
                return true;
            }
            return false;
        }

        /// <summary>Onder rotanin sonuna vardi.</summary>
        public void LeaderArrived(float now)
        {
            if (Now == Phase.Move) { ArriveMove(now); return; }
            if (Now == Phase.ToWater)
            {
                Now = Phase.Drinking;
                drinkStart = now;
                Vector2 dt = Species != null ? Species.DrinkTime : new Vector2(10f, 18f);
                // arkadakiler de gelip icsin diye pay
                PhaseUntil = now + Random.Range(dt.x, dt.y) + 6f + AliveCount * 2.5f;
            }
            else if (Now == Phase.Return) ArriveHome(now);
        }

        void BeginReturn(float now)
        {
            // gelinen yoldan geri: rota ters cevrilir, sonuna yurt eklenir
            var back = new List<Vector3>(Route);
            back.Reverse();
            if (back.Count > 0) back.RemoveAt(0);   // su noktasi
            Route.Clear();
            Route.AddRange(back);
            Route.Add(Home);
            RouteIdx = 0;
            Now = Phase.Return;
            var l = Leader;
            float dist = l != null ? RouteLength(l.transform.position) : 300f;
            PhaseUntil = now + dist / Mathf.Max(0.6f, TravelSpeedOf(l)) * 2.5f + 60f;
            if (l != null) ResetWatch(now, l.transform.position, true);
        }

        /// <summary>Kiyida yan yana kac hayvan sigar (gerisi ikinci sirada bekler).</summary>
        int BankSlots { get { Stats(); return Mathf.Clamp(Mathf.RoundToInt(16f / (maxBodyR * 1.25f + 0.8f)), 2, 7); } }

        int QueueIndex(PrimalPrey me)
        {
            for (int i = drinkQueue.Count - 1; i >= 0; i--) if (drinkQueue[i] == null || drinkQueue[i].IsDead) drinkQueue.RemoveAt(i);
            int k = drinkQueue.IndexOf(me);
            if (k < 0) { drinkQueue.Add(me); k = drinkQueue.Count - 1; }
            return k;
        }

        /// <summary>Kiyida icen sirada mi (on sira).</summary>
        public bool FrontRow(PrimalPrey me) { return QueueIndex(me) < BankSlots; }

        /// <summary>Uye kandi: siranin sonuna (arka sira, nobet) gecer, bekleyen one gelir.</summary>
        public void DoneDrinking(PrimalPrey me)
        {
            int k = drinkQueue.IndexOf(me);
            if (k >= 0) { drinkQueue.RemoveAt(k); drinkQueue.Add(me); }
        }

        bool AllDrank()
        {
            for (int i = 0; i < Members.Count; i++)
            {
                var m = Members[i];
                if (m == null || m.IsDead) continue;
                if (m.Thirst > 0.06f) return false;
            }
            return true;
        }

        /// <summary>Suyun kiyisinda bu uyenin icecegi yer: on sira yan yana, kalanlar arkada bekler.</summary>
        public Vector3 DrinkSpot(PrimalPrey me)
        {
            int n = Mathf.Max(1, AliveCount), k = QueueIndex(me), slots = BankSlots;
            Stats();
            float maxR = maxBodyR;
            Vector3 f = Flat(WaterFacing).normalized;
            if (f.sqrMagnitude < 0.01f) f = Vector3.forward;
            Vector3 r = Vector3.Cross(Vector3.up, f);
            float spacing = maxR * 1.25f + 0.8f;
            int row = k / slots, col = k % slots;
            int inRow = Mathf.Min(slots, n - row * slots);
            float lat = (col - (inRow - 1) * 0.5f) * spacing + (row > 0 ? spacing * 0.5f : 0f);
            // creature c15: burnu suya yetismeyen (yuksek kiyi / derin dip) yana kayar: +1, -1, +2, -2 aralik
            int sh; spotShift.TryGetValue(me, out sh);
            if (row == 0 && sh != 0) lat += ((sh + 1) / 2) * (sh % 2 == 1 ? 1f : -1f) * spacing * 0.8f;
            int key = TripId * 64 + k + sh * 4096;
            KeyValuePair<int, Vector3> c;
            if (spotCache.TryGetValue(me, out c) && c.Key == key) return c.Value;
            // her yer kendi onundeki kiyiya yanasir (egri kiyi); arka sira ondekinin arkasinda bekler
            // geri payi: govde merkezinden on toynaga + kucuk pay -> on ayaklar tam su sinirinda, govde kuruda
            float back = me.FrontReach + 0.12f;
            Vector3 front = SnapToShore(Water + r * lat, f, back, Water - f * (back + 0.5f) + r * lat * 0.3f);
            if (row == 0) front += f * PrimalObstacleSteer.DrinkWade(me, front, f);   // bugs: uzun bacakli turler on ayaklarla sig suya girer
            Vector3 spot = front - f * (row * (maxR * 2f + 1.5f));
            spotCache[me] = new KeyValuePair<int, Vector3>(key, spot);
            return spot;
        }

        // ================================================================ nobetciler

        public int SentinelIndex(PrimalPrey me) { return sentinels.IndexOf(me); }

        public void DropSentinel(PrimalPrey me)
        {
            if (sentinels.Remove(me)) me.EndWatch();
        }

        /// <summary>Suru uyurken / dinlenirken 1-2 uye nobet tutar; nobet suresi dolunca en dinc uye devralir.</summary>
        void UpdateSentinels(float now, bool upset)
        {
            int alive = AliveCount;
            bool restful = FracSleep + FracRest * 0.6f >= 0.4f;
            int want = alive >= 3 && restful && Now == Phase.Home && !upset ? (alive >= 7 ? 2 : 1) : 0;
            for (int i = sentinels.Count - 1; i >= 0; i--)
            {
                var s = sentinels[i];
                bool gone = s == null || s.IsDead || !s.IsSentinel || s.IsUpset || (!s.IsCalm && !s.IsAlerted);
                if (gone || sentinels.Count > want)
                {
                    sentinels.RemoveAt(i);
                    if (s != null && !s.IsDead) s.EndWatch();
                }
            }
            if (sentinels.Count >= want) return;
            // en dinc (yorgunlugu en az) olan; az once nobet tutan haric; uyanik olan tercih
            PrimalPrey best = null; float bs = float.MaxValue;
            for (int i = 0; i < Members.Count; i++)
            {
                var m = Members[i];
                if (m == null || m.IsDead || !m.IsCalm || sentinels.Contains(m) || m.IsJuvenile) continue;
                if (now - m.LastWatchEnd < 90f) continue;
                float s = m.Fatigue + (m.IsAsleep ? 0.2f : 0f);
                if (s < bs) { bs = s; best = m; }
            }
            if (best == null) return;
            sentinels.Add(best);
            best.MakeSentinel(now + Random.Range(45f, 80f));
        }

        // ================================================================ rota

        static float TravelSpeedOf(PrimalPrey p) { return p != null ? p.TravelSpeed : 2f; }

        float RouteLength(Vector3 from)
        {
            float d = 0f; Vector3 a = from;
            for (int i = RouteIdx; i < Route.Count; i++) { d += Flat(Route[i] - a).magnitude; a = Route[i]; }
            return d;
        }

        bool PlanTrip(float now)
        {
            var l = Leader;
            if (l == null) return false;
            Vector3 from = l.transform.position;
            Route.Clear();
            RouteIdx = 0;
            OnPath = false;

            Vector3 w, f;
            var map = PrimalEcology.Map;
            bool haveMap = map != null && map.WaterPoints != null && map.WaterPoints.Length > 0;
            if (haveMap)
            {
                bool avoid = now < badWaterUntil;
                if (!PlanRoute(map, from, Route, out w, out f, out OnPath, badWater, avoid ? BadWaterR : 0f)
                    && !(avoid && PlanRoute(map, from, Route, out w, out f, out OnPath))) return false;
            }
            else
            {
                // harita yok (ada henuz yeniden kurulmadi): en yakin kiyi (lagun / deniz)
                if (!shoreDone) { shoreDone = true; hasShore = FindShore(Home, out shore, out shoreFacing); }
                if (!hasShore) { NextTripAt = now + 9999f; return false; }
                w = shore; f = shoreFacing;
                DirectRoute(from, w, Route);
            }

            if (Flat(w - from).magnitude > MaxTrip) { Route.Clear(); return false; }
            TripId++;
            drinkQueue.Clear();
            Water = w;
            WaterFacing = Flat(f).normalized;
            if (WaterFacing.sqrMagnitude < 0.01f) WaterFacing = Flat(w - from).normalized;
            Water = SnapToShore(Water, WaterFacing, 1.2f);
            if (Route.Count > 0) Route[Route.Count - 1] = Water;
            spotCache.Clear();
            spotShift.Clear();
            drinkExtUntil = -1f;
            Now = Phase.ToWater;
            PhaseUntil = now + RouteLength(from) / Mathf.Max(0.6f, TravelSpeedOf(l)) * 2.5f + 60f;
            ResetWatch(now, from, true);
            return true;
        }

        /// <summary>
        /// Su gezisi rotasi (haritayla). Once yakindaki hayvan patikalari (patika suya iner, gecitlerden gecer),
        /// sonra ayni kiyidaki en yakin su noktalarina dogrudan rota. Nehri yuzerek kesen secenekler elenir.
        /// Statik: editor testleri de ayni yolu kullanir.
        /// </summary>
        public static bool PlanRoute(PrimalWorldMap map, Vector3 from, List<Vector3> route, out Vector3 w, out Vector3 f, out bool onPath)
        {
            return PlanRoute(map, from, route, out w, out f, out onPath, Vector3.zero, 0f);
        }

        /// <summary>avoidR &gt; 0: avoid noktasina bu kadar yakin su noktalari (ulasilamadigi gorulmus) elenir.</summary>
        public static bool PlanRoute(PrimalWorldMap map, Vector3 from, List<Vector3> route, out Vector3 w, out Vector3 f, out bool onPath, Vector3 avoid, float avoidR)
        {
            w = from; f = Vector3.forward; onPath = false;
            route.Clear();
            if (map == null || map.WaterPoints == null || map.WaterPoints.Length == 0) return false;

            // 1) yakindaki patikalar (en yakin noktasina gore sirali, en fazla 4)
            if (map.Paths != null)
            {
                var cands = new List<KeyValuePair<float, int>>();
                for (int pi = 0; pi < map.Paths.Count; pi++)
                {
                    var gp = map.Paths[pi];
                    if (gp == null || gp.Points == null || gp.Points.Length < 2) continue;
                    if (avoidR > 0f && gp.WaterPoint >= 0 && gp.WaterPoint < map.WaterPoints.Length && Flat(map.WaterPoints[gp.WaterPoint] - avoid).magnitude < avoidR) continue;
                    float bd = float.MaxValue;
                    for (int i = 0; i < gp.Points.Length; i++) bd = Mathf.Min(bd, Flat(gp.Points[i] - from).sqrMagnitude);
                    if (bd < PathReach * PathReach) cands.Add(new KeyValuePair<float, int>(bd, pi));
                }
                cands.Sort((a, b) => a.Key.CompareTo(b.Key));
                // en yakin patika cogunlukla; arada ikinci yakin (suruler hep ayni yere inmesin)
                if (cands.Count > 1 && Random.value < 0.25f) { var t = cands[0]; cands[0] = cands[1]; cands[1] = t; }
                for (int c = 0; c < cands.Count && c < 4; c++)
                    if (PathRoute(map, map.Paths[cands[c].Value], from, route, out w, out f)) { onPath = true; return true; }
            }

            // 2) ayni kiyidaki su noktalari (yakindan uzaga)
            var order = new List<KeyValuePair<float, int>>();
            for (int i = 0; i < map.WaterPoints.Length; i++)
            {
                Vector3 wp = map.WaterPoints[i];
                Vector3 fc = map.WaterFacing != null && i < map.WaterFacing.Length ? Flat(map.WaterFacing[i]) : Vector3.zero;
                float d = Flat(wp - from).magnitude;
                if (d > MaxTrip) continue;
                if (avoidR > 0f && Flat(wp - avoid).magnitude < avoidR) continue;
                // su noktasinin "suya bakan" yonu bizden uzaga bakmiyorsa karsi kiyidadir: cezali
                float side = fc.sqrMagnitude > 0.01f && d > 1f ? Vector3.Dot(fc.normalized, Flat(wp - from) / d) : 1f;
                order.Add(new KeyValuePair<float, int>(d * (side > -0.15f ? 1f : 4f), i));
            }
            order.Sort((a, b) => a.Key.CompareTo(b.Key));
            // en yakin uc noktadan biri (nehir boyunca dagilsinlar), olmazsa siradakiler
            if (order.Count > 1)
            {
                float r = Random.value;
                int k = r < 0.6f ? 0 : (r < 0.85f || order.Count < 3 ? 1 : 2);
                if (k > 0) { var t = order[0]; order[0] = order[k]; order[k] = t; }
            }
            for (int c = 0; c < order.Count && c < 6; c++)
            {
                int i = order[c].Value;
                w = map.WaterPoints[i];
                f = map.WaterFacing != null && i < map.WaterFacing.Length ? map.WaterFacing[i] : Flat(w - from);
                DirectRoute(from, w, route);
                if (!RouteCrossesRiver(from, route, 0)) return true;
            }
            route.Clear();
            return false;
        }

        /// <summary>Patikadan gelen aday (en fazla bu uzaklikta bir patika noktasi olmali, m).</summary>
        public const float PathReach = 280f;

        static bool PathRoute(PrimalWorldMap map, PrimalWorldMap.GamePath gp, Vector3 from, List<Vector3> route, out Vector3 w, out Vector3 f)
        {
            route.Clear();
            int wi = gp.WaterPoint;
            Vector3 end = gp.Points[gp.Points.Length - 1], start = gp.Points[0];
            w = wi >= 0 && wi < map.WaterPoints.Length ? map.WaterPoints[wi] : end;
            bool forward = (end - w).sqrMagnitude <= (start - w).sqrMagnitude;
            // patikaya en yakin nokta; ama sudan uzak yonde geri gitmesin diye biraz ilerisi
            int idx = 0; float bd = float.MaxValue;
            for (int i = 0; i < gp.Points.Length; i++)
            {
                float d = Flat(gp.Points[i] - from).sqrMagnitude;
                if (d < bd) { bd = d; idx = i; }
            }
            // patikaya giris karsi kiyidaysa (nehri kesiyorsa) bu patika olmaz
            if (PrimalEcology.CrossesRiver(from, gp.Points[idx])) { f = Vector3.forward; return false; }
            if (forward) for (int i = idx; i < gp.Points.Length; i++) route.Add(gp.Points[i]);
            else for (int i = idx; i >= 0; i--) route.Add(gp.Points[i]);
            // yogun patika noktalarini seyrelt (her ~6 m bir nokta yeter)
            Thin(route, 6f);
            f = (wi >= 0 && map.WaterFacing != null && wi < map.WaterFacing.Length) ? map.WaterFacing[wi] : Flat(w - route[route.Count - 1]);
            if (f.sqrMagnitude < 0.01f) f = Flat(w - from);
            if ((route[route.Count - 1] - w).sqrMagnitude > 4f) route.Add(w);
            return Flat(w - from).magnitude <= MaxTrip;
        }

        static void Thin(List<Vector3> pts, float minStep)
        {
            if (pts.Count < 3) return;
            var o = new List<Vector3> { pts[0] };
            for (int i = 1; i < pts.Count - 1; i++)
                if (Flat(pts[i] - o[o.Count - 1]).sqrMagnitude >= minStep * minStep) o.Add(pts[i]);
            o.Add(pts[pts.Count - 1]);
            pts.Clear();
            pts.AddRange(o);
        }

        /// <summary>Rota (from'dan baslayarak) nehri yuzerek kesiyor mu? Son nokta (su basi) haric.</summary>
        public static bool RouteCrossesRiver(Vector3 from, List<Vector3> route, int startIdx)
        {
            Vector3 a = from;
            for (int i = startIdx; i < route.Count; i++)
            {
                Vector3 b = route[i];
                if (i < route.Count - 1 && PrimalEcology.CrossesRiver(a, b)) return true;
                if (i == route.Count - 1)
                {
                    // son ayak: su basina ~6 m kalana kadar kontrol (kiyinin kendisi nehre degiyor)
                    Vector3 d = Flat(b - a);
                    float len = d.magnitude;
                    if (len > 8f && PrimalEcology.CrossesRiver(a, a + d * ((len - 6f) / len))) return true;
                }
                a = b;
            }
            return false;
        }

        /// <summary>Dogrudan rota: her ~40 m bir ara nokta; su/ucurum gelen noktalar yana kaydirilir.</summary>
        static void DirectRoute(Vector3 from, Vector3 to, List<Vector3> route)
        {
            route.Clear();
            Vector3 d = Flat(to - from);
            float len = d.magnitude;
            int n = Mathf.Max(1, Mathf.CeilToInt(len / 40f));
            Vector3 side = len > 0.01f ? Vector3.Cross(Vector3.up, d / len) : Vector3.right;
            for (int i = 1; i < n; i++)
            {
                Vector3 p = from + d * (i / (float)n);
                route.Add(SafePoint(p, side));
            }
            route.Add(to);
        }

        static readonly float[] safeOffs = { 0f, 20f, -20f, 40f, -40f, 65f, -65f };

        static Vector3 SafePoint(Vector3 p, Vector3 side)
        {
            foreach (float o in safeOffs)
            {
                Vector3 q = p + side * o;
                if (PrimalEcology.InRiver(q, 3f)) continue;
                q.y = 250f;
                float h; Vector3 n;
                if (!PrimalWorld.GroundHeight(q, out h, out n))
                {
                    // zemin carpistiricisi yok (editor testi / ada kurulmamis): yalniz nehirden kacinilir
                    q.y = p.y;
                    return q;
                }
                if (h < PrimalWorld.WaterLevel + 0.8f || n.y < 0.65f || (PrimalEcology.NearWater(q, h, 3f) && PrimalEcology.WaterDepth(q) > -0.4f)) continue;
                q.y = h;
                return q;
            }
            return p;
        }

        /// <summary>Haritasiz yedek: yurttan 16 yone yuruyup ilk suya degen yer.</summary>
        static bool FindShore(Vector3 from, out Vector3 p, out Vector3 facing)
        {
            p = from; facing = Vector3.forward;
            float best = float.MaxValue;
            bool found = false;
            for (int k = 0; k < 16; k++)
            {
                float a = k * Mathf.PI * 2f / 16f;
                Vector3 dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                for (float d = 12f; d <= 480f && d < best; d += 12f)
                {
                    Vector3 q = from + dir * d; q.y = 250f;
                    float h; Vector3 n;
                    if (!PrimalWorld.GroundHeight(q, out h, out n)) break;
                    if (h < PrimalWorld.WaterLevel + 0.15f)
                    {
                        Vector3 s = from + dir * Mathf.Max(0f, d - 6f); s.y = 250f;
                        float hs; Vector3 ns;
                        if (PrimalWorld.GroundHeight(s, out hs, out ns)) s.y = hs; else s.y = h;
                        best = d; p = s; facing = dir; found = true;
                        break;
                    }
                }
            }
            return found;
        }

        /// <summary>
        /// Kiyi: noktadan suya bakan yonde ilerleyip ilk islak yerin hemen onu (geri payi kadar). Su noktasi kiyidan geride
        /// olabilir, kiyi egri olabilir: her icme yeri ayri ayri suya yanastirilir. Su bulunamazsa nokta degismez.
        /// </summary>
        static Vector3 SnapToShore(Vector3 w, Vector3 facing, float back = 1.2f)
        {
            return SnapToShore(w, facing, back, w);
        }

        static Vector3 SnapToShore(Vector3 w, Vector3 facing, float back, Vector3 fallback)
        {
            if (facing.sqrMagnitude < 0.01f) return w;
            facing = Flat(facing).normalized;
            if (Wet(w))
            {
                // zaten suda (egri kiyida yan sira gole tasti): geri cekil (kiyi siniri inceltilir)
                for (float d = 0.75f; d <= 24f; d += 0.75f)
                {
                    Vector3 q = w - facing * d;
                    if (Wet(q)) continue;
                    float edge = Edge(w, facing, -d, -d + 0.75f);   // kiyi siniri (negatif: w'nin gerisinde)
                    return Ground(w + facing * (edge - back));
                }
                return fallback;
            }
            for (float d = 0.75f; d <= 14f; d += 0.75f)
            {
                Vector3 q = w + facing * d;
                if (!Wet(q)) continue;
                float edge = Edge(w, facing, d - 0.75f, d);
                return Ground(w + facing * (edge - back));
            }
            return w;
        }

        static bool Wet(Vector3 q) { return PrimalEcology.IsWet(q) || PrimalEcology.OnIce(q); }

        /// <summary>Kuru (t = a) ile islak (t = b) arasinda kiyi siniri (w + facing * t), ~3 cm hassas.</summary>
        static float Edge(Vector3 w, Vector3 facing, float a, float b)
        {
            for (int i = 0; i < 5; i++)
            {
                float m = (a + b) * 0.5f;
                if (Wet(w + facing * m)) b = m; else a = m;
            }
            return a;
        }

        static Vector3 Ground(Vector3 p)
        {
            Vector3 q = p; q.y = 300f;
            float h; Vector3 n;
            if (PrimalWorld.GroundHeight(q, out h, out n)) p.y = h;
            return p;
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
    }
}
