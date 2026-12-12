using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Av sahnesinin yoneticisi: efekt/arayuz servislerini hazirlar, adayi tum turlerle doldurur ve nufusu korur.
    ///  Kota: turun suru sayisi * ortalama suru boyu (PreySpecies.Herds, PrimalEcology tablosu: ~140 hayvan);
    ///        Herds=0 olan turlerde TargetPopulation * Rarity / toplam. En az bir suru (HerdSize.x * MinHerdsPerSpecies)
    ///        hep yasar - boylece 19 turun hepsi adada hep bulunur. Toplam MaxPopulation'i asmaz (performans).
    ///  Yer : tur kendi biyomunda (PreySpecies.HomeBiomes, PrimalWorldMap) dogar; harita yoksa dogma alanlari,
    ///        o da yoksa adanin herhangi bir kuru, duz yeri. Ayni turun surulari birbirinden uzak yurtlar secer.
    ///  Her suru bir PrimalHerd: ortak yurt + gunluk duzen (otla, nehre in, ic, don).
    ///  Avlanan / olen hayvanlarin yerine oyunculardan uzakta yeni suru gelir.
    /// </summary>
    public class PrimalHuntGame : MonoBehaviour
    {
        [System.Serializable]
        public class SpawnArea
        {
            public Vector2 Center;
            public float Radius = 14f;
            [Tooltip("Bos ise tum turler; doluysa yalniz bunlar")]
            public List<PreySpecies> Only = new List<PreySpecies>();
        }

        public Material FxMaterial;
        public List<PreySpecies> Species = new List<PreySpecies>();
        [Tooltip("Yedek: biyom haritasi yokken turlerin dogdugu alanlar")]
        public List<SpawnArea> Areas = new List<SpawnArea>();
        [Tooltip("Adadaki hedef hayvan sayisi (turlere nadirlige gore paylasilir)")]
        public int TargetPopulation = 200;
        [Tooltip("Hayvanlarin dolasabilecegi ada yaricapi (m)")]
        public float IslandRadius = 750f;
        public Material TrackMaterial;
        public float RespawnDelay = 12f;
        [Tooltip("Yeni suru oyunculara bundan yakin dogmaz (m)")]
        public float RespawnMinDistance = 220f;
        [Tooltip("Her turden en az bu kadar suru (HerdSize.x * carpan) hep yasar")]
        public float MinHerdsPerSpecies = 1f;
        [Tooltip("Ayni turun iki surusunun yurtlari arasi en az (m)")]
        public float HerdSpacing = 140f;
        [Tooltip("Adadaki hayvan sayisinin ust siniri (performans)")]
        public int MaxPopulation = 220;
        [Tooltip("Oyun basinda saldirgan yirticilar oyunculara bundan yakin dogmaz (m)")]
        public float PredatorStartDistance = 200f;

        float nextRespawn;
        int populationCap;
        System.Random rng;
        readonly Dictionary<PreySpecies, int> alive = new Dictionary<PreySpecies, int>();
        readonly Dictionary<PreySpecies, int> quota = new Dictionary<PreySpecies, int>();

        void Awake()
        {
            var fx = PrimalFx.I;
            if (fx.Material == null) fx.Material = FxMaterial;
            PrimalFeel.I.enabled = true;
            PrimalHud.I.enabled = true;
            PrimalWorld.IslandRadius = IslandRadius;
            if (TrackMaterial != null) PrimalTracks.I.Material = TrackMaterial;
            PrimalHerd.All.Clear();
            PrimalEcology.ResetCache();
            rng = new System.Random(System.Environment.TickCount);
            // kurulum (PrimalEcologySetup) yapilmamis turlere ekoloji tablosunun degerleri
            foreach (var sp in Species) PrimalEcology.Fill(sp, false);
        }

        void Start()
        {
            ComputeQuotas();
            CountAlive();
            // her tur kotasi kadar (once nadirler: iyi yerleri yaygin turler kapmasin)
            var order = new List<PreySpecies>(Species);
            order.RemoveAll(s => s == null || s.Prefab == null);
            order.Sort((a, b) => Quota(a).CompareTo(Quota(b)));
            foreach (var sp in order)
            {
                // saldirgan yirticilar oyuncunun dibinde baslamasin
                bool far = sp.Temper == PreyTemper.Aggressive;
                for (int guard = 0; guard < 24 && Count(sp) < Quota(sp); guard++)
                    if (!SpawnHerdOf(sp, far, far ? PredatorStartDistance : 0f)) break;
            }
            nextRespawn = Time.time + RespawnDelay;
            var sb = new System.Text.StringBuilder();
            foreach (var sp in order) sb.Append(sp.DisplayName).Append('=').Append(Count(sp)).Append('/').Append(Quota(sp)).Append(' ');
            Debug.Log("[Primal] ada nufusu: " + PrimalPrey.All.Count + " hayvan, " + PrimalHerd.All.Count + " suru, harita=" + PrimalEcology.MapReady + "\n" + sb);
        }

        void Update()
        {
            PrimalHerd.TickAll();
            if (Time.time < nextRespawn) return;
            nextRespawn = Time.time + RespawnDelay;
            CountAlive();
            int total = PrimalPrey.All.Count;
            // en az bulunan (kotasina gore) turu tamamla; esigin altindakiler once.
            // Bir suru ancak bir surulik acik olunca gelir (tek hayvan avlandi diye yeni suru dogmasin).
            for (int k = 0; k < 2; k++)
            {
                PreySpecies low = null; float worst = 1f;
                foreach (var sp in Species)
                {
                    if (sp == null || sp.Prefab == null) continue;
                    int q = Quota(sp), c = Count(sp);
                    float r = c / (float)q;
                    bool belowFloor = c < MinAlive(sp);
                    bool herdMissing = q - c >= Mathf.Max(1, sp.HerdSize.x);
                    if (!belowFloor && (!herdMissing || total >= populationCap)) continue;
                    if (belowFloor) r -= 1f;
                    if (r < worst) { worst = r; low = sp; }
                }
                if (low == null || !SpawnHerdOf(low, true, RespawnMinDistance)) break;
                total = PrimalPrey.All.Count;
            }
        }

        // ================================================================ kota

        void ComputeQuotas()
        {
            quota.Clear();
            float sum = 0f;
            int herdTotal = 0;
            foreach (var s in Species)
            {
                if (s == null || s.Prefab == null) continue;
                if (s.Herds > 0) herdTotal += HerdQuota(s);
                else sum += Mathf.Max(0.01f, s.Rarity);
            }
            // Herds'i olmayan turler: kalan pay nadirlige gore
            int rest = Mathf.Max(0, TargetPopulation - herdTotal);
            int total = 0;
            foreach (var s in Species)
            {
                if (s == null || s.Prefab == null) continue;
                int q = s.Herds > 0 ? HerdQuota(s)
                      : Mathf.RoundToInt(rest * Mathf.Max(0.01f, s.Rarity) / Mathf.Max(0.01f, sum));
                quota[s] = Mathf.Max(MinAlive(s), q);
                total += quota[s];
            }
            populationCap = Mathf.Min(total, Mathf.Max(20, Mathf.RoundToInt(MaxPopulation * Mathf.Clamp(PrimalEcology.AreaScale, 0.5f, 1f))));
        }

        /// <summary>Suru sayisi * ortalama suru boyu.</summary>
        public static int HerdQuota(PreySpecies s)
        {
            float avg = (s.HerdSize.x + s.HerdSize.y) * 0.5f;
            return Mathf.Max(1, Mathf.RoundToInt(Mathf.Max(1f, s.Herds * PrimalEcology.AreaScale) * Mathf.Max(1f, avg)));
        }

        void CountAlive()
        {
            alive.Clear();
            foreach (var p in PrimalPrey.All)
            {
                if (p == null || p.Species == null) continue;
                int n; alive.TryGetValue(p.Species, out n); alive[p.Species] = n + 1;
            }
        }

        int Count(PreySpecies sp) { int n; return alive.TryGetValue(sp, out n) ? n : 0; }
        int MinAlive(PreySpecies sp) { return Mathf.Max(1, Mathf.RoundToInt(sp.HerdSize.x * MinHerdsPerSpecies)); }
        int Quota(PreySpecies sp) { int q; return quota.TryGetValue(sp, out q) ? q : MinAlive(sp); }

        /// <summary>Turun suru yurdu yaricapi (m).</summary>
        public static float HomeRadiusOf(PreySpecies sp)
        {
            if (sp.HomeRadius > 0f) return sp.HomeRadius;
            return 70f + Mathf.Pow(Mathf.Max(1f, sp.WeightKg), 1f / 3f) * 3f;
        }

        // ================================================================ dogma

        bool SpawnHerdOf(PreySpecies sp, bool farFromPlayers, float minPlayerDist)
        {
            Vector3 home; float homeR; bool useBiome;
            if (!FindHome(sp, farFromPlayers, minPlayerDist, out home, out homeR, out useBiome)) return false;
            int deficit = Quota(sp) - Count(sp);
            int n = Mathf.Clamp(Random.Range(sp.HerdSize.x, sp.HerdSize.y + 1), 1, Mathf.Max(sp.HerdSize.x, deficit));
            var herd = PrimalHerd.Create(sp, home, homeR, useBiome);
            float spread = 4f + Mathf.Pow(Mathf.Max(1f, sp.WeightKg), 1f / 3f) * 0.6f * Mathf.Sqrt(n);
            int made = 0;
            for (int i = 0; i < n; i++) if (SpawnOne(sp, home, spread, herd)) made++;
            if (made == 0) { PrimalHerd.All.Remove(herd); return false; }
            alive[sp] = Count(sp) + made;
            return true;
        }

        bool FindHome(PreySpecies sp, bool far, float minPlayerDist, out Vector3 home, out float homeR, out bool useBiome)
        {
            home = Vector3.zero; homeR = HomeRadiusOf(sp); useBiome = false;
            Vector3 p; float y;
            float minD = minPlayerDist > 0f ? minPlayerDist : RespawnMinDistance;

            // 1) kendi biyomu
            if (PrimalEcology.MapReady && sp.HomeBiomes != null && sp.HomeBiomes.Length > 0)
            {
                for (int t = 0; t < 60; t++)
                {
                    if (!PrimalWorldMap.RandomPointIn(sp.HomeBiomes, rng, out p)) break;
                    if (!DryFlat(p, out y)) continue;
                    if (!PrimalEcology.OnLand(p, 60f) || (!PrimalEcology.CaveDweller(sp) && PrimalEcology.InCave(p, 25f))) continue;   // ai: yurt karada, magara disinda
                    p.y = y;
                    if (far && NearPlayer(p, minD)) continue;
                    // yurdun cevresi de cogunlukla kendi biyomu olsun (biyom kenarina kurulmasin)
                    if (t < 30 && !MostlyHome(sp, p, Mathf.Min(40f, HomeRadiusOf(sp) * 0.4f))) continue;
                    if (t < 40 && NearSameSpecies(sp, p, HerdSpacing)) continue;
                    home = p; useBiome = true;
                    return true;
                }
            }

            // 2) dogma alanlari (ada haritasi yokken)
            if (Areas.Count > 0)
            {
                int start = Random.Range(0, Areas.Count);
                for (int pass = 0; pass < 2; pass++)
                    for (int k = 0; k < Areas.Count; k++)
                    {
                        var a = Areas[(start + k) % Areas.Count];
                        if (a.Only.Count > 0 && !a.Only.Contains(sp)) continue;
                        for (int t = 0; t < 8; t++)
                        {
                            Vector2 r = Random.insideUnitCircle * a.Radius * (pass == 0 ? 0.8f : 1.3f);
                            p = new Vector3(a.Center.x + r.x, 0f, a.Center.y + r.y);
                            if (!DryFlat(p, out y)) continue;
                            p.y = y;
                            if (far && NearPlayer(p, minD)) continue;
                            if (pass == 0 && NearSameSpecies(sp, p, Mathf.Min(HerdSpacing, a.Radius * 0.8f))) continue;
                            home = p; homeR = Mathf.Max(a.Radius, homeR * 0.7f);
                            return true;
                        }
                    }
            }

            // 3) adanin herhangi bir kuru, duz yeri
            for (int t = 0; t < 60; t++)
            {
                Vector2 r = Random.insideUnitCircle * PrimalWorld.IslandRadius * 0.85f;
                p = new Vector3(r.x, 0f, r.y);
                if (!DryFlat(p, out y)) continue;
                p.y = y;
                if (far && NearPlayer(p, minD)) continue;
                home = p;
                return true;
            }
            return false;
        }

        static bool DryFlat(Vector3 p, out float y)
        {
            p.y = 300f;   // yuksek tepeler icin ustten
            Vector3 n;
            if (!PrimalWorld.GroundHeight(p, out y, out n)) return false;
            if (PrimalEcology.InRiver(p, 6f)) return false;
            return y > PrimalWorld.WaterLevel + 1.2f && n.y > 0.8f;
        }

        /// <summary>Noktanin cevresindeki 8 yonun cogu turun biyomunda mi?</summary>
        public static bool MostlyHome(PreySpecies sp, Vector3 p, float r)
        {
            int ok = 0;
            for (int k = 0; k < 8; k++)
            {
                float a = k * Mathf.PI * 0.25f;
                if (PrimalEcology.IsHome(sp, PrimalWorldMap.BiomeAt(p + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * r))) ok++;
            }
            return ok >= 6;
        }

        static bool NearPlayer(Vector3 p, float dist)
        {
            foreach (var pl in PrimalPlayer.All)
            {
                Vector3 d = pl.transform.position - p; d.y = 0f;
                if (d.sqrMagnitude < dist * dist) return true;
            }
            return false;
        }

        static bool NearSameSpecies(PreySpecies sp, Vector3 p, float dist)
        {
            foreach (var h in PrimalHerd.All)
            {
                if (h.Species != sp) continue;
                Vector3 d = h.Home - p; d.y = 0f;
                if (d.sqrMagnitude < dist * dist) return true;
            }
            return false;
        }

        bool SpawnOne(PreySpecies sp, Vector3 center, float radius, PrimalHerd herd)
        {
            for (int tries = 0; tries < 12; tries++)
            {
                Vector2 r = Random.insideUnitCircle * radius;
                Vector3 p = new Vector3(center.x + r.x, 0f, center.z + r.y);
                float y;
                if (!DryFlat(p, out y)) continue;
                p.y = y;
                if (Physics.CheckSphere(p + Vector3.up * 1.2f, 1.0f, PrimalLayers.ObstacleMask | PrimalLayers.PreyMask, QueryTriggerInteraction.Ignore)) continue;
                if (PrimalObstacleSteer.Inside(p, 1.5f + Mathf.Pow(Mathf.Max(1f, sp.WeightKg), 1f / 3f) * 0.08f)) continue;   // bugs: kaya icinde dogma (ic bos mesh CheckSphere'e gorunmez)
                var go = Instantiate(sp.Prefab, p, Quaternion.Euler(0, Random.Range(0f, 360f), 0));
                go.name = sp.DisplayName;
                go.transform.localScale = Vector3.one * Random.Range(sp.ScaleRange.x, sp.ScaleRange.y);
                var prey = go.GetComponent<PrimalPrey>();
                if (prey != null)
                {
                    prey.Herd = herd;
                    herd.Members.Add(prey);
                }
                return true;
            }
            return false;
        }
    }
}
