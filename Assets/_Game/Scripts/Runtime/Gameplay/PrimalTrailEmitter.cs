using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Bir hayvanin iz birakicisi (PrimalCreatureRig.Awake ekler; elle eklemek gerekmez).
    ///  Canli adim : iskelet etkinken her ayak basisinda (PrimalCreatureRig.OnFootContact) o ayagin GERCEK taban noktasina,
    ///               turun o ayaga ait izi (sag on -> sag on izi, sol arka -> aynali arka izi ...), ayagin yonunde birakilir.
    ///               Ayni anda PrimalFeel.Footfall ile agir hayvanlar yeri titretir.
    ///  Uzak adim  : iskelet kapaliyken (uzak LOD) ayni yuruyus duzeni (bacak evre kaymalari, adim boyu, dinlenme pozundaki
    ///               ayak yerleri) govde hareketinden taklit edilir: oyuncu sonradan gelse de iz yolu kesintisizdir.
    ///  Hazir iz   : dogunca (oyun basi ve yeniden dogma) hayvanin GELDIGI yol uretilir ve hayvanda biter: su / dik yamac /
    ///               engel / ada kenarindan kacinan, kivrilan, yurt cevresinde kalan, yakindaki hayvan patikasina yapisan bir rota.
    ///               Ayni surunun uyeleri ortak rotayi yan yana yurur. Eski uc daha soluk (yaslanmis), hayvana yakin uc taze.
    ///  Kan        : yaraliyken hareket ettikce gidis cizgisi boyunca damla / leke; yara agirlastikca sik ve iri.
    ///               Dururken altina damlar, olunce kan golu. Kan da asla silinmez.
    /// </summary>
    [DisallowMultipleComponent]
    public class PrimalTrailEmitter : MonoBehaviour
    {
        PrimalCreatureRig rig;
        PrimalPrey prey;
        PreySpecies sp;
        PrimalPrint shape = PrimalPrint.Hipparion;
        float scale = 1f;
        bool hooked, resolved;

        Vector3 lastPos;
        float lastMoveTime;
        float vPhase;
        Vector3 spawnPos, spawnFwd;
        float spawnTime;

        float bloodAcc, bloodGap = 1f, stillTime, nextStillDrop, side;
        bool stillPool, deathDone;
        float deathAt = -1f;

        /// <summary>Surulerin ortak hazir rotasi (eski uctan onderin dogdugu yere).</summary>
        static readonly Dictionary<PrimalHerd, List<Vector3>> herdRoutes = new Dictionary<PrimalHerd, List<Vector3>>();

        public PrimalPrint Shape { get { return shape; } }

        void Awake()
        {
            rig = GetComponent<PrimalCreatureRig>();
            prey = GetComponent<PrimalPrey>();
        }

        void OnEnable()
        {
            if (rig != null && !hooked) { rig.OnFootContact += OnContact; hooked = true; }
        }

        void OnDisable()
        {
            if (rig != null && hooked) { rig.OnFootContact -= OnContact; hooked = false; }
        }

        void Start()
        {
            Resolve();
            lastPos = transform.position;
            lastMoveTime = Time.time;
            vPhase = Random.value * Mathf.PI * 2f;
            spawnPos = transform.position;
            spawnFwd = Flat(transform.forward);
            spawnTime = Time.time;
            if (prey == null || !prey.IsDead) PrimalTracks.QueuePretrail(this);
        }

        void Resolve()
        {
            sp = prey != null ? prey.Species : null;
            shape = PrimalPrintShapes.FromName(sp != null ? sp.name : name);
            scale = Mathf.Max(0.05f, transform.localScale.y);
            resolved = true;
        }

        float Mass { get { return prey != null ? prey.WeightKg : 100f; } }
        float BodyR { get { return prey != null ? prey.BodyRadius : 0.8f; } }
        float WalkSpeed { get { return sp != null ? sp.WalkSpeed : 1.4f; } }
        float RunSpeed { get { return sp != null ? sp.RunSpeed : 10f; } }
        float WalkStride { get { return sp != null ? sp.WalkStride : 1.1f; } }
        float RunStride { get { return sp != null ? sp.RunStride : 3.2f; } }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 1e-8f ? v.normalized : Vector3.forward; }

        // ================================================================ canli adim

        void OnContact(PrimalCreatureRig.FootContact c)
        {
            if (prey != null && prey.IsDead) return;
            if (!resolved) Resolve();
            EmitAtTip(c.Tip, c.Forward, c.Front, c.Left, Time.time, c.Running ? 1f : 0.92f, c.Running);
            PrimalFeel.Footfall(c.Tip, Mass, c.Running);
        }

        /// <summary>
        /// Taban ucundan (parmak ucu) izi birak: iz ayagin yonunde (tur icin disa donuklukle), arka kenari geride kalacak
        /// sekilde ucun hemen arkasina ortalanir; zemine dusurulur (raycast). Su altina iz birakilmaz.
        /// </summary>
        bool EmitAtTip(Vector3 tip, Vector3 fwd, bool front, bool left, float birth, float strength, bool running)
        {
            float L = PrimalPrintShapes.DefaultLength(shape, front) * scale;
            float toe = PrimalPrintShapes.ToeOut(shape, front);
            Vector3 f = Quaternion.AngleAxis(left ? -toe : toe, Vector3.up) * Flat(fwd);
            Vector3 center = tip - f * (L * 0.5f);
            float h; Vector3 n;
            if (!PrimalWorld.GroundHeight(center, out h, out n)) return false;
            if (h < PrimalWorld.WaterLevel + 0.05f) return false;
            center.y = h;
            PrimalTracks.AddPrint(center, n, f, L, shape, front, left, birth, strength, sp, running);
            return true;
        }

        // ================================================================ taklit adim (iskelet kapali / hazir iz)

        /// <summary>
        /// Gövde a'dan b'ye giderken yuruyus evresini ilerletir ve bu arada yere basan her ayagin izini birakir.
        /// Rig ile ayni kural: bacak evresi (phase + kayma) 3pi/2'den gectigi an ayak en ondedir ve yere basar.
        /// </summary>
        void VirtualSteps(Vector3 a, Vector3 b, Vector3 fwdA, Vector3 fwdB, float speed, float birthA, float birthB, ref float phase, float strength)
        {
            if (rig == null || rig.LegCount == 0) return;
            Vector3 d = b - a; d.y = 0f;
            float len = d.magnitude;
            if (len < 1e-4f) return;
            float runK = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(WalkSpeed * 1.3f * scale, RunSpeed * 0.6f * scale, speed));
            float stride = Mathf.Max(0.2f, Mathf.Lerp(WalkStride, RunStride, runK) * scale);
            float dPhase = len / stride * Mathf.PI * 2f;
            float reach = 0f;
            const float TwoPi = Mathf.PI * 2f, Touch = 0f;   // dayanma ortasi (rig: cos tepe noktasi) = iz ani
            for (int i = 0; i < rig.LegCount; i++)
            {
                if (!rig.LegOk(i)) continue;
                float s0 = phase + rig.LegPhaseOffset(i, runK), s1 = s0 + dPhase;
                float target = Touch + TwoPi * Mathf.Ceil((s0 - Touch) / TwoPi);
                if (target <= s0) target += TwoPi;
                for (int guard = 0; target <= s1 && guard < 64; target += TwoPi, guard++)
                {
                    float t = (target - s0) / dPhase;
                    Vector3 root = Vector3.Lerp(a, b, t);
                    Vector3 fw = Flat(Vector3.Slerp(fwdA, fwdB, t));
                    Quaternion rot = Quaternion.LookRotation(fw, Vector3.up);
                    Vector3 rest = rig.LegRestTip(i);
                    Vector3 tip = root + rot * new Vector3(rest.x * scale, 0f, rest.z * scale) + fw * reach;
                    EmitAtTip(tip, fw, rig.LegFront(i), rig.LegLeft(i), Mathf.Lerp(birthA, birthB, t), strength, runK > 0.5f);
                }
            }
            phase = Mathf.Repeat(phase + dPhase, TwoPi);
        }

        void Update()
        {
            if (rig == null) return;
            if (!resolved) Resolve();
            if ((prey != null && prey.IsDead) || rig.IsRagdoll) { DeathBlood(); return; }

            Vector3 p = transform.position;
            Vector3 d = p - lastPos; d.y = 0f;
            float m = d.magnitude;
            if (m > 40f) { lastPos = p; lastMoveTime = Time.time; return; }   // isinlanma
            if (m < 0.002f)
            {
                StillBlood(Time.deltaTime);
                return;
            }
            float dtMove = Mathf.Max(Time.time - lastMoveTime, 1e-3f);
            float speed = m / dtMove;
            if (!rig.isActiveAndEnabled)
            {
                Vector3 fw = Flat(transform.forward);
                VirtualSteps(lastPos, p, fw, fw, speed, Time.time - dtMove, Time.time, ref vPhase, 0.92f);
            }
            Bleed(lastPos, p, m, speed);
            stillTime = 0f; stillPool = false;
            lastPos = p;
            lastMoveTime = Time.time;
        }

        // ================================================================ kan

        float Hurt
        {
            get
            {
                if (prey == null || sp == null) return 0f;
                return 1f - Mathf.Clamp01(prey.Health / Mathf.Max(1f, sp.MaxHealth));
            }
        }

        /// <summary>Yakinda fiziksel kanama (PrimalBleeder) bu hayvanin kanini zaten akitip yere birakiyor: damga basma (cift kan olmasin).</summary>
        bool PhysicalNear
        {
            get
            {
                if (GetComponent<PrimalBleeder>() == null) return false;
                var c = Camera.main; return c != null && (c.transform.position - transform.position).sqrMagnitude < 44f * 44f;
            }
        }

        void Bleed(Vector3 a, Vector3 b, float m, float speed)
        {
            if (PhysicalNear) { bloodAcc = 0f; return; }
            float hurt = Hurt;
            if (hurt < 0.02f) { bloodAcc = 0f; return; }
            Vector3 dir = Flat(b - a);
            float gap = Mathf.Lerp(3.4f, 0.3f, Mathf.Pow(hurt, 0.7f)) * Mathf.Clamp(Mathf.Sqrt(BodyR), 0.6f, 1.6f);
            bloodAcc += m;
            int guard = 0;
            while (bloodAcc >= bloodGap && guard++ < 32)
            {
                bloodAcc -= bloodGap;
                Vector3 at = Vector3.Lerp(b, a, Mathf.Clamp01(bloodAcc / Mathf.Max(1e-4f, m)));
                Drop(at, dir, speed, hurt, Time.time);
                bloodGap = gap * PrimalBleeder.GapK();           // kumeli: art arda damlalar, arada bosluklar (duz noktali cizgi degil)
            }
        }

        void Drop(Vector3 at, Vector3 dir, float speed, float hurt, float birth)
        {
            float br = Mathf.Min(BodyR, 3f);
            Vector3 right = Vector3.Cross(Vector3.up, dir);
            // yan sapma: yavas govde salinimi + damla basina sapma; boy: damlalar birbirine yakin, nadiren iri
            side = Mathf.Lerp(side, (Random.value + Random.value + Random.value - 1.5f) * 1.2f, 0.35f);
            Vector3 p = at + right * ((side + (Random.value - 0.5f) * 0.7f) * br * 0.22f) - dir * (Random.Range(-0.1f, 0.45f) * br);
            float size = Mathf.Clamp(0.09f + 0.07f * Mathf.Sqrt(br), 0.08f, 0.45f) * PrimalBleeder.DropK() * (0.75f + hurt * 0.8f);
            bool fast = speed > WalkSpeed * scale * 2.2f;
            float r = Random.value;
            int v;
            if (fast)
                v = r < 0.45f ? PrimalPrintShapes.BloodTear : r < 0.7f ? PrimalPrintShapes.BloodDrips : r < 0.88f ? PrimalPrintShapes.BloodDrop
                  : (hurt > 0.5f ? PrimalPrintShapes.BloodSpray : PrimalPrintShapes.BloodTear);
            else
                v = r < 0.45f ? PrimalPrintShapes.BloodDrop : r < 0.7f ? PrimalPrintShapes.BloodCluster : r < 0.85f ? PrimalPrintShapes.BloodDrips
                  : (hurt > 0.5f ? PrimalPrintShapes.BloodSplat : PrimalPrintShapes.BloodDrop);
            bool along = v == PrimalPrintShapes.BloodTear || v == PrimalPrintShapes.BloodDrips || v == PrimalPrintShapes.BloodSpray;
            Vector3 fw = along ? Quaternion.AngleAxis(Random.Range(-12f, 12f), Vector3.up) * dir
                               : Quaternion.AngleAxis(Random.Range(0f, 360f), Vector3.up) * Vector3.forward;
            if (along) size *= 1.3f;
            PutBlood(p, fw, size, v, birth, Mathf.Lerp(0.8f, 1f, hurt));
            if (hurt > 0.55f && Random.value < 0.15f)
                PutBlood(p + right * Random.Range(-0.3f, 0.3f) * br + dir * Random.Range(0.2f, 0.6f),
                         Quaternion.AngleAxis(Random.Range(0f, 360f), Vector3.up) * Vector3.forward, size * 0.6f, PrimalPrintShapes.BloodDrop, birth, 0.9f);
        }

        void PutBlood(Vector3 p, Vector3 fw, float size, int variant, float birth, float strength)
        {
            float h; Vector3 n;
            if (!PrimalWorld.GroundHeight(p, out h, out n)) return;
            if (h < PrimalWorld.WaterLevel + 0.05f) return;
            p.y = h;
            PrimalTracks.AddBlood(p, n, fw, size, variant, birth, strength, sp);
        }

        void StillBlood(float dt)
        {
            if (PhysicalNear) return;
            float hurt = Hurt;
            if (hurt < 0.05f) return;
            stillTime += dt;
            if (Time.time >= nextStillDrop)
            {
                nextStillDrop = Time.time + Mathf.Lerp(6f, 1.2f, hurt) * Random.Range(0.7f, 1.3f);
                Vector3 fw = Flat(transform.forward);
                Drop(transform.position - fw * Random.Range(-0.2f, 0.3f) * Mathf.Min(BodyR, 3f), fw, 0f, hurt, Time.time);
            }
            if (!stillPool && stillTime > 5f && hurt > 0.25f)
            {
                stillPool = true;
                PutBlood(transform.position, Flat(transform.forward), Mathf.Clamp(BodyR * 0.45f, 0.3f, 1.4f) * (0.6f + hurt * 0.6f), PrimalPrintShapes.BloodPool, Time.time, 0.9f);
            }
        }

        void DeathBlood()
        {
            if (deathDone) return;
            if (deathAt < 0f) { deathAt = Time.time + 1.8f; return; }   // ragdoll otursun
            if (Time.time < deathAt) return;
            deathDone = true;
            var cm = Camera.main;                    // yakinda: kan golunu PrimalBleeder hacimle, yavas yavas buyuterek birakir (hazir damga yok)
            if (GetComponent<PrimalBleeder>() != null && cm != null && (cm.transform.position - transform.position).sqrMagnitude < 70f * 70f) return;
            Vector3 c = rig.HipsBone != null ? rig.HipsBone.position : transform.position;
            float br = Mathf.Min(BodyR, 4f);
            PutBlood(c, Flat(transform.forward), Mathf.Clamp(br * 0.8f, 0.4f, 2.6f), PrimalPrintShapes.BloodPool, Time.time, 1f);
            for (int i = 0; i < 4; i++)
                PutBlood(c + Random.insideUnitSphere * br * 0.6f, Random.onUnitSphere, Mathf.Clamp(br * 0.3f, 0.15f, 1f), PrimalPrintShapes.BloodSplat, Time.time, 0.9f);
        }

        // ================================================================ hazir iz yolu

        /// <summary>
        /// Hayvanin dogmadan once yurudugu yolu uretir ve iz birakir (PrimalTracks butceli olarak parca parca calistirir).
        /// Rota hayvanin dogdugu noktada biter; en eski uc ~10-35 dk once, son uc birkac dakika / saniye once basilmis sayilir.
        /// </summary>
        public IEnumerator<int> BuildPretrail()
        {
            if (!resolved) Resolve();
            if (rig == null || rig.LegCount == 0) yield break;
            float br = BodyR;
            var herd = prey != null ? prey.Herd : null;

            List<Vector3> route = null;
            List<Vector3> shared;
            if (herd != null && herdRoutes.TryGetValue(herd, out shared) && shared.Count > 4)
                route = FollowShared(shared, br);
            if (route == null)
            {
                route = new List<Vector3>();
                var it = RandomRoute(route, br, herd);
                while (it.MoveNext()) yield return 0;
                if (herd != null && !herdRoutes.ContainsKey(herd) && route.Count > 4)
                {
                    // dagilmis surulerin rotalarini birak
                    var dead = new List<PrimalHerd>();
                    foreach (var k in herdRoutes.Keys) if (!PrimalHerd.All.Contains(k)) dead.Add(k);
                    foreach (var k in dead) herdRoutes.Remove(k);
                    herdRoutes[herd] = new List<Vector3>(route);
                }
            }
            if (route.Count < 2) yield break;
            Smooth(route);

            // yuruyus: cogunlukla yurume, ara sira tirisa / kosuya gecis (urkek turler daha sik)
            float total = 0f;
            for (int i = 1; i < route.Count; i++) total += Vector3.Distance(route[i - 1], route[i]);
            float ageEnd = Random.Range(15f, 150f);
            float avg = Mathf.Max(0.1f, WalkSpeed * scale * Random.Range(0.12f, 0.3f));   // otlama, duraklama dahil ortalama ilerleme
            float runChance = sp != null && (sp.Temper == PreyTemper.Skittish || sp.Temper == PreyTemper.Wary) ? 0.14f : 0.06f;
            float phase = Random.value * Mathf.PI * 2f;
            float s = 0f, nextMode = 0f;
            bool run = false;
            float now = spawnTime;
            for (int i = 0; i + 1 < route.Count; i++)
            {
                Vector3 a = route[i], b = route[i + 1];
                float seg = Vector3.Distance(a, b);
                if (s >= nextMode)
                {
                    run = Random.value < runChance;
                    nextMode = s + (run ? Random.Range(10f, 30f) : Random.Range(20f, 60f));
                }
                float speed = run ? RunSpeed * scale * Random.Range(0.55f, 0.85f) : WalkSpeed * scale * Random.Range(0.85f, 1.1f);
                Vector3 fa = Flat(b - a), fb = i + 2 < route.Count ? Flat(route[i + 2] - b) : Flat(b - a);
                float birthA = now - (ageEnd + (total - s) / avg);
                float birthB = now - (ageEnd + (total - s - seg) / avg);
                VirtualSteps(a, b, fa, Vector3.Slerp(fa, fb, 0.5f), speed, birthA, birthB, ref phase, 0.95f);
                PrimalDung.PretrailSegment(sp, scale, a, b, birthA, birthB);   // yol uzerinde eski diski
                s += seg;
                if ((i & 3) == 3) yield return 0;
            }
        }

        static readonly float[] tryAngles = { 0f, 18f, -18f, 38f, -38f, 60f, -60f, 85f, -85f, 115f, -115f, 150f, -150f };

        /// <summary>Hayvandan GERIYE dogru yuruyerek rota kurar; sonunda ters cevirir (eski uc basta, hayvan sonda).</summary>
        IEnumerator<int> RandomRoute(List<Vector3> pts, float br, PrimalHerd herd)
        {
            Vector3 end = spawnPos;
            float lenTarget = Random.Range(110f, 220f) * Mathf.Clamp(0.85f + br * 0.08f, 0.85f, 1.5f);
            float step = Mathf.Clamp(br * 0.9f, 1.6f, 4f);
            float heading = Yaw(-spawnFwd) + Random.Range(-35f, 35f);
            float seed = Random.value * 500f;
            float turn = Random.Range(14f, 26f);
            Vector3 home = herd != null ? herd.Home : end;
            float homeR = herd != null ? herd.HomeRadius : 90f;
            Vector3 p = end;
            pts.Add(p);
            float travelled = 0f;
            PrimalWorldMap.GamePath path = null; int pathIdx = -1, pathDir = 1;
            for (int guard = 0; travelled < lenTarget && guard < 600; guard++)
            {
                // kivrilma: yumusak gurultu
                float wander = (Mathf.PerlinNoise(seed, travelled * 0.02f) - 0.5f) * 2f;
                heading += wander * turn * (step / 2.5f);
                // yurdun cok disina cikmasin
                Vector3 toHome = home - p; toHome.y = 0f;
                if (toHome.magnitude > homeR * 1.15f) heading = Mathf.MoveTowardsAngle(heading, Yaw(toHome), 22f);
                // yakindaki hayvan patikasina yapis (patikalar iz yogun yerlerdir)
                if (guard % 8 == 0 && path == null)
                {
                    int idx;
                    var gp = PrimalWorldMap.NearestPath(p, out idx, 30f);
                    if (gp != null && gp.Points != null && gp.Points.Length > 2 && Random.value < 0.6f)
                    {
                        path = gp; pathIdx = idx;
                        Vector3 along = gp.Points[Mathf.Min(idx + 1, gp.Points.Length - 1)] - gp.Points[Mathf.Max(idx - 1, 0)];
                        pathDir = Vector3.Dot(Flat(along), Dir(heading)) >= 0f ? 1 : -1;
                    }
                }
                if (path != null)
                {
                    int ni = pathIdx + pathDir * 2;
                    if (ni < 0 || ni >= path.Points.Length || Random.value < 0.01f) path = null;
                    else
                    {
                        Vector3 tgt = path.Points[ni]; tgt.y = 0f;
                        Vector3 to = tgt - new Vector3(p.x, 0f, p.z);
                        if (to.magnitude < step * 1.5f) pathIdx = ni;
                        heading = Mathf.MoveTowardsAngle(heading, Yaw(to), 30f);
                    }
                }

                bool ok = false;
                foreach (float da in tryAngles)
                {
                    float hd = heading + da;
                    Vector3 q;
                    if (!Valid(p, p + Dir(hd) * step, step, br, out q)) continue;
                    heading = hd; p = q; ok = true;
                    break;
                }
                if (!ok) break;
                pts.Add(p);
                travelled += step;
                if (guard % 12 == 11) yield return 0;
            }
            pts.Reverse();
        }

        /// <summary>Suru uyesi: onderin rotasini yan yana (kaymali) yurur, sonda kendi dogdugu yere sapar.</summary>
        List<Vector3> FollowShared(List<Vector3> shared, float br)
        {
            var pts = new List<Vector3>(shared.Count + 16);
            float side = Random.Range(-1f, 1f) * Mathf.Clamp(br * 1.6f, 1.2f, 7f);
            int start = Mathf.FloorToInt(shared.Count * Random.Range(0f, 0.2f));
            float seed = Random.value * 100f;
            Vector3 prev = shared[start];
            for (int i = start; i < shared.Count; i++)
            {
                Vector3 a = shared[Mathf.Max(0, i - 1)], b = shared[Mathf.Min(shared.Count - 1, i + 1)];
                Vector3 f = Flat(b - a);
                Vector3 r = new Vector3(f.z, 0f, -f.x);
                float off = side + (Mathf.PerlinNoise(seed, i * 0.15f) - 0.5f) * Mathf.Clamp(br, 0.6f, 3f);
                Vector3 q;
                if (Valid(prev, shared[i] + r * off, 99f, br, out q)) pts.Add(q);
                else pts.Add(shared[i]);
                prev = pts[pts.Count - 1];
            }
            // onderin dogdugu yerden kendi yerine
            Vector3 last = pts[pts.Count - 1], end = spawnPos;
            float dist = Vector3.Distance(Flat2(last), Flat2(end));
            int n = Mathf.CeilToInt(dist / 2.5f);
            for (int k = 1; k <= n; k++)
            {
                Vector3 q = Vector3.Lerp(last, end, k / (float)n);
                float h; Vector3 nn;
                if (PrimalWorld.GroundHeight(q, out h, out nn)) q.y = h;
                pts.Add(q);
            }
            pts[pts.Count - 1] = end;
            return pts;
        }

        static Vector3 Flat2(Vector3 v) { v.y = 0f; return v; }

        static void Smooth(List<Vector3> pts)
        {
            if (pts.Count < 4) return;
            var tmp = pts.ToArray();
            for (int i = 1; i < pts.Count - 1; i++)
            {
                Vector3 q = (tmp[i - 1] + tmp[i] * 2f + tmp[i + 1]) * 0.25f;
                pts[i] = new Vector3(q.x, tmp[i].y, q.z);
            }
        }

        static float Yaw(Vector3 v) { return Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg; }
        static Vector3 Dir(float yaw) { float a = yaw * Mathf.Deg2Rad; return new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)); }

        /// <summary>Rota adimi gecerli mi: kara, su ve nehirden uzak, cok dik degil, ada icinde, engelsiz.</summary>
        static bool Valid(Vector3 from, Vector3 to, float step, float br, out Vector3 q)
        {
            q = to;
            float h; Vector3 n;
            to.y = from.y;
            if (!PrimalWorld.GroundHeight(to, out h, out n)) return false;
            if (h < PrimalWorld.WaterLevel + 0.6f) return false;
            if (n.y < 0.74f) return false;
            if (Mathf.Abs(h - from.y) > step * 0.75f) return false;
            if (new Vector2(to.x, to.z).magnitude > PrimalWorld.IslandRadius - 30f) return false;
            if (PrimalWorldMap.Ready && PrimalWorldMap.BiomeAt(to) == PrimalBiome.Water) return false;
            if (InRiver(to)) return false;
            float r = Mathf.Clamp(br * 0.3f, 0.25f, 1.2f);
            if (br < 4f && Physics.CheckSphere(new Vector3(to.x, h + r + 0.35f, to.z), r, PrimalLayers.ObstacleMask, QueryTriggerInteraction.Ignore)) return false;
            q = new Vector3(to.x, h, to.z);
            return true;
        }

        static bool InRiver(Vector3 p)
        {
            var m = PrimalWorldMap.I;
            if (m == null || m.RiverLine == null || m.RiverLine.Length < 2) return false;
            var line = m.RiverLine; var hw = m.RiverHalfWidth;
            Vector2 q = new Vector2(p.x, p.z);
            for (int i = 0; i + 1 < line.Length; i++)
            {
                Vector2 a = new Vector2(line[i].x, line[i].z), b = new Vector2(line[i + 1].x, line[i + 1].z);
                float w = (hw != null && i < hw.Length ? hw[i] : 6f) + 1.5f;
                Vector2 ab = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(q - a, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
                if ((a + ab * t - q).sqrMagnitude < w * w) return true;
            }
            return false;
        }

        // ================================================================ testler (editor)

        /// <summary>Editor testleri: emitter'i sahnedeki bir rig olmadan kurar.</summary>
        public void EditorSetup(PrimalCreatureRig r, PreySpecies species, float sc)
        {
            rig = r; prey = null; sp = species; scale = sc;
            shape = PrimalPrintShapes.FromName(species != null ? species.name : name);
            resolved = true;
            if (rig != null && !hooked) { rig.OnFootContact += OnContact; hooked = true; }
        }

        /// <summary>Editor testleri: verilen noktada biten hazir iz yolunu hemen uretir. Rota noktalarini dondurur.</summary>
        public int EditorPretrail(Vector3 end, Vector3 fwd, float now)
        {
            spawnPos = end; spawnFwd = Flat(fwd); spawnTime = now;
            var it = BuildPretrail();
            int n = 0;
            while (it.MoveNext() && n < 100000) n++;
            return n;
        }

        /// <summary>Editor testleri: verilen rota boyunca taklit adimlarla iz birak.</summary>
        public void EditorWalk(IList<Vector3> route, bool run, float birthStart, float birthEnd)
        {
            float total = 0f;
            for (int i = 1; i < route.Count; i++) total += Vector3.Distance(route[i - 1], route[i]);
            float s = 0f, phase = 0f;
            float speed = run ? RunSpeed * scale * 0.8f : WalkSpeed * scale;
            for (int i = 0; i + 1 < route.Count; i++)
            {
                Vector3 a = route[i], b = route[i + 1];
                float seg = Vector3.Distance(a, b);
                Vector3 fa = Flat(b - a), fb = i + 2 < route.Count ? Flat(route[i + 2] - b) : fa;
                VirtualSteps(a, b, fa, Vector3.Slerp(fa, fb, 0.5f), speed,
                             Mathf.Lerp(birthStart, birthEnd, s / total), Mathf.Lerp(birthStart, birthEnd, (s + seg) / total), ref phase, 1f);
                s += seg;
            }
        }

        /// <summary>Editor testleri: kan damlat.</summary>
        public void EditorBleed(Vector3 a, Vector3 b, float hurt, float speed)
        {
            Vector3 dir = Flat(b - a);
            float len = Vector3.Distance(a, b);
            float gap = Mathf.Lerp(3.4f, 0.3f, Mathf.Pow(hurt, 0.7f)) * Mathf.Clamp(Mathf.Sqrt(BodyR), 0.6f, 1.6f);
            for (float s = 0f; s < len; s += gap * PrimalBleeder.GapK())
                Drop(Vector3.Lerp(a, b, s / len), dir, speed, hurt, Time.realtimeSinceStartup);
        }
    }
}
