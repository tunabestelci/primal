using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Vurus hissi: hitstop (an donmasi), agir cekim ve kamera sarsintisi (travma).
    /// Zaman olcegini tek yerden yonetir; boylece efektler birbirini bozmaz.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class PrimalFeel : MonoBehaviour
    {
        static PrimalFeel inst;

        public static PrimalFeel I
        {
            get
            {
                if (inst == null)
                {
                    inst = FindAnyObjectByType<PrimalFeel>();
                    if (inst == null) inst = new GameObject("PrimalFeel").AddComponent<PrimalFeel>();
                }
                return inst;
            }
        }

        [Range(0, 1)] public float Trauma;
        public float TraumaDecay = 1.5f;

        float hitstopUntil, hitstopScale = 0.03f;
        float slowStart, slowUntil, slowScale = 1f;
        /// <summary>Test/gozlemci kamerasi zaman carpani (1 = normal, 0 = duraklat).</summary>
        public static float DebugTimeScale = 1f;
        float baseFixedDelta = 0.02f;

        void Awake()
        {
            if (inst != null && inst != this) { Destroy(gameObject); return; }
            inst = this;
            baseFixedDelta = Time.fixedDeltaTime;
        }

        void OnDisable()
        {
            if (inst != this) return;
            Time.timeScale = 1f;
            Time.fixedDeltaTime = baseFixedDelta;
        }

        /// <summary>Kisa an donmasi. Vurusun "agirligini" verir.</summary>
        public static void Hitstop(float duration, float scale = 0.03f)
        {
            var f = I;
            float until = Time.unscaledTime + duration;
            if (until > f.hitstopUntil) f.hitstopUntil = until;
            f.hitstopScale = scale;
        }

        /// <summary>Agir cekim; sonunda yumusakca normale doner.</summary>
        public static void SlowMo(float duration, float scale)
        {
            var f = I;
            f.slowStart = Time.unscaledTime;
            f.slowUntil = Time.unscaledTime + duration;
            f.slowScale = scale;
        }

        public static void Shake(float amount)
        {
            var f = I;
            f.Trauma = Mathf.Clamp01(f.Trauma + amount);
        }

        /// <summary>Uzakliga gore azalan sarsinti.</summary>
        public static void ShakeAt(Vector3 pos, float amount, float radius)
        {
            var cam = Camera.main;
            if (cam == null) return;
            float d = Vector3.Distance(cam.transform.position, pos);
            float k = 1f - Mathf.Clamp01(d / radius);
            if (k > 0) Shake(amount * k * k);
        }

        // ---- Agirlik hissi: yer titremesi ----------------------------------------------------------
        // Travma sarsintisindan ayri, cok daha kucuk ve "yerden gelen" bir kanal:
        //  * ziplama yayi (Bump): her agir adim/carpma kamerayi milimetrelerce asagi iter, yay geri getirir
        //  * titresim (Tremor): kosan agir suru yakindayken surekli, ince, yuksek frekansli titreme
        // PrimalPlayer bunu yalniz ayaklar yerdeyken kameraya ekler (havadayken yer sallanmaz).

        [Header("Yer titremesi")]
        [Tooltip("Agir adim/carpma yay frekansi (Hz)")] public float BumpHz = 9f;
        [Range(0, 1)] public float Tremor;
        public float TremorDecay = 2.2f;
        /// <summary>Kameraya eklenecek yer kaynakli konum (m, dunya yukari ekseninde) ve aci (derece).</summary>
        public Vector3 GroundShakePos { get; private set; }
        public Vector3 GroundShakeEuler { get; private set; }

        float bump, bumpVel;
        float lastFootSound = -10f, lastFootMass;
        float rumble;            // kosan suru enerjisi (dongu sesinin sesi)
        Vector3 rumblePos;
        AudioSource rumbleSrc;

        const float SpeedOfSound = 343f;
        public const float FootfallMinKg = 250f;     // bunun altindaki hayvanlar yalniz kendi adim sesini cikarir
        public const float TremorMinKg = 1200f;      // bunun ustu yeri hissedilir sallar

        static Vector3 ListenerPos()
        {
            var cam = Camera.main;
            if (cam != null) return cam.transform.position;
            var l = FindAnyObjectByType<AudioListener>();
            return l != null ? l.transform.position : Vector3.zero;
        }

        /// <summary>Agirlik olcegi 0..1 (log tabanli: 250 kg -> 0, ~8 ton -> 1).</summary>
        static float MassK(float massKg, float fromKg)
        {
            if (massKg <= fromKg) return 0f;
            return Mathf.Clamp01(Mathf.Log(massKg / fromKg) / Mathf.Log(8000f / fromKg));
        }

        /// <summary>Bir hayvanin ayagi yere bastiginda (iz/iskelet sistemi her ayak temasinda cagirir).
        /// Agir hayvanlarda: derin "gum" sesi (uzaklikla gecikir), yakinsa hafif yer titremesi.
        /// Kosan suru icin seyreltilir: ayri sesler saniyede ~12 ile sinirli, fazlasi alcak bir gurultu
        /// dongusune (rumble) aktarilir. Abartisiz: 6 ton mamut 10 m'de kosarken kamera ~3 mm oynar.</summary>
        public static void Footfall(Vector3 pos, float massKg, bool running)
        {
            if (massKg < FootfallMinKg) return;
            var f = I;
            float now = Time.time;
            float d = Vector3.Distance(ListenerPos(), pos);
            float m = MassK(massKg, FootfallMinKg);            // 0..1
            float gait = running ? 1f : 0.55f;

            // ses: duyulma menzili kutleyle buyur
            float hearR = 25f + 95f * m;
            float kh = 1f - Mathf.Clamp01(d / hearR);
            if (kh > 0f)
            {
                f.rumble = Mathf.Min(1.5f, f.rumble + 0.09f * m * gait * kh);
                f.rumblePos = Vector3.Lerp(f.rumblePos, pos, f.rumble > 0.05f ? 0.25f : 1f);
                // ayri adim sesi: sinirli (agir olan oncelikli)
                float since = now - f.lastFootSound;
                bool free = since > 0.085f || (massKg > f.lastFootMass * 1.5f && since > 0.03f);
                if (free)
                {
                    f.lastFootSound = now;
                    f.lastFootMass = massKg;
                    float vol = (0.12f + 0.5f * m) * gait;
                    float pitch = Mathf.Lerp(1.25f, 0.72f, m) * Random.Range(0.93f, 1.07f);
                    PrimalSfx.PlayAt(PrimalSfx.Id.FootHeavy, pos, vol, pitch, 0.85f, hearR, d / SpeedOfSound);
                }
            }

            // titreme: yalniz cok agir hayvanlar, yakinda
            float tm = MassK(massKg, TremorMinKg);
            if (tm <= 0f) return;
            float feelR = 10f + 35f * tm;
            float k = 1f - Mathf.Clamp01(d / feelR);
            if (k <= 0f) return;
            k *= k;
            // yay itkisi: tepe genligi ~ v / w  (w = 2*pi*9 ~ 57)  -> 6 ton kosu 0 m: ~4 mm
            f.bumpVel -= (0.06f + 0.17f * tm) * gait * k;
            f.Tremor = Mathf.Min(0.6f, f.Tremor + 0.12f * tm * gait * k);
        }

        /// <summary>Buyuk bir govde yere yigildiginda / devrildiginde bir kez (les ragdoll'u ilk yere carptiginda).
        /// Alcak gumbur + toprak sacilmasi sesi (uzaklikla gecikir), toz bulutu ve toprak parcalari,
        /// kutle ve uzaklikla olceklenen yer sarsintisi; cok yakindaysa kucuk bir kamera sarsintisi.</summary>
        public static void HeavyImpact(Vector3 pos, float massKg)
        {
            if (massKg < 30f) return;
            var f = I;
            float d = Vector3.Distance(ListenerPos(), pos);
            float m = Mathf.Clamp01(Mathf.Log(massKg / 30f) / Mathf.Log(8000f / 30f));   // 30 kg -> 0, 8 ton -> 1

            // ses
            float hearR = 30f + 140f * m;
            float vol = Mathf.Lerp(0.25f, 1f, m);
            float pitch = Mathf.Lerp(1.6f, 0.72f, m);
            PrimalSfx.PlayAt(PrimalSfx.Id.BodyFall, pos, vol, pitch, 0.8f, hearR, d / SpeedOfSound);
            if (m > 0.35f) PrimalSfx.PlayAt(PrimalSfx.Id.FootHeavy, pos, vol * 0.8f, pitch * 0.8f, 0.6f, hearR, d / SpeedOfSound);

            // toz + toprak (govde boyu ~ kutlenin kup koku)
            float size = Mathf.Pow(massKg, 1f / 3f) * 0.12f;    // 600 kg ~1 m, 6 t ~2.2 m
            Vector3 g = pos + Vector3.up * 0.15f;
            PrimalFx.Burst(g, Vector3.up, PrimalFx.Dust, Mathf.RoundToInt(6 + 18 * m), 0.25f + 0.55f * size, 0.8f + 1.6f * m, 1.3f, 1.1f + 1.4f * m);
            PrimalFx.Chunks(g, Vector3.up, PrimalFx.Dust * 0.75f, Mathf.RoundToInt(3 + 12 * m), 0.04f + 0.05f * m, 2f + 3f * m, 0.9f, 1.0f);

            // yer sarsintisi
            float tm = MassK(massKg, 150f);
            float feelR = 8f + 55f * tm;
            float k = 1f - Mathf.Clamp01(d / feelR);
            if (k > 0f)
            {
                k *= k;
                f.bumpVel -= (0.1f + 0.38f * tm) * k;
                f.Tremor = Mathf.Min(1f, f.Tremor + 0.55f * tm * k);
            }
            // cok yakin: govde dibine dustu -> kisa travma (hafif, abartisiz)
            float nearR = 4f + 10f * tm;
            float kn = 1f - Mathf.Clamp01(d / nearR);
            if (kn > 0f) Shake(0.3f * tm * kn * kn);
        }

        void UpdateGround(float udt, float dt)
        {
            // yay: oyun zamaninda (hitstop/agir cekimde yer de yavaslar)
            float w = BumpHz * 2f * Mathf.PI;
            if (dt > 0f)
            {
                int steps = Mathf.CeilToInt(dt / 0.004f);
                float h = dt / steps;
                for (int i = 0; i < steps; i++)
                {
                    bumpVel += (-w * w * bump - 2f * 0.35f * w * bumpVel) * h;
                    bump += bumpVel * h;
                }
            }
            bump = Mathf.Clamp(bump, -0.03f, 0.03f);
            Tremor = Mathf.Max(0f, Tremor - TremorDecay * Tremor * dt - 0.02f * dt);

            float tr = Tremor;
            float t = Time.time * 31f;
            float jx = (Mathf.PerlinNoise(t, 3.1f) - 0.5f) * 2f;
            float jy = (Mathf.PerlinNoise(7.7f, t) - 0.5f) * 2f;
            float jz = (Mathf.PerlinNoise(t * 0.8f, 12.3f) - 0.5f) * 2f;
            GroundShakePos = new Vector3(jx * 0.0008f * tr, bump + jy * 0.0016f * tr, 0f);
            GroundShakeEuler = new Vector3(-bump * 45f + jz * 0.16f * tr, 0f, jx * 0.12f * tr);

            // kosan suru gurultusu (dongu)
            rumble = Mathf.Max(0f, rumble - 0.9f * dt);
            if (rumble > 0.01f && rumbleSrc == null)
            {
                rumbleSrc = PrimalSfx.CreateLoop(PrimalSfx.Id.Rumble, "PrimalRumble");
                rumbleSrc.spatialBlend = 0.6f;
            }
            if (rumbleSrc != null)
            {
                float target = Mathf.Clamp01(rumble) * 0.55f;
                rumbleSrc.volume = Mathf.MoveTowards(rumbleSrc.volume, target, udt * 0.8f);
                rumbleSrc.transform.position = rumblePos;
                if (rumbleSrc.volume > 0.001f) { if (!rumbleSrc.isPlaying) rumbleSrc.Play(); }
                else if (rumbleSrc.isPlaying) rumbleSrc.Stop();
            }
        }

        void Update()
        {
            float now = Time.unscaledTime;
            float ts = 1f;
            if (now < slowUntil)
            {
                float dur = Mathf.Max(0.01f, slowUntil - slowStart);
                float t = (now - slowStart) / dur;
                // ilk %60 sabit yavas, son %40'ta yumusak donus
                float back = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.6f, 1f, t));
                ts = Mathf.Lerp(slowScale, 1f, back);
            }
            if (now < hitstopUntil) ts = Mathf.Min(ts, hitstopScale);

            Time.timeScale = ts * Mathf.Max(0f, DebugTimeScale);
            Time.fixedDeltaTime = baseFixedDelta * Mathf.Max(ts, 0.05f); // fixedDelta debug carpanindan etkilenmez
            Trauma = Mathf.Max(0f, Trauma - TraumaDecay * Time.unscaledDeltaTime);
            UpdateGround(Time.unscaledDeltaTime, Time.deltaTime);
        }
    }
}
