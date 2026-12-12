using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Gecici prosedurel sesler (gercek ses dosyalari gelene kadar).
    /// Tum klipler ilk kullanimda sentezlenir; 3B ses kaynaklari havuzdan dagitilir.
    /// </summary>
    public static class PrimalSfx
    {
        public enum Id { Whoosh, ThunkGround, ThunkWood, Flesh, Bleat, Kill, Step, Splash, Draw, Roar, Clink, Drag, Coin, Hurt, Thud,
            FootHeavy, BodyFall, Rumble, SpearGrab }

        const int Rate = 44100;
        static readonly Dictionary<Id, AudioClip> clips = new Dictionary<Id, AudioClip>();
        static readonly List<AudioSource> pool = new List<AudioSource>();
        static Transform poolRoot;
        static int next;

        public static void Play(Id id, Vector3 pos, float volume = 1f, float pitch = 1f, bool spatial = true)
        {
            PlayAt(id, pos, volume, pitch, spatial ? 1f : 0f, 70f, 0f);
        }

        /// <summary>Genis kapsamli 3B ses: agir govde sesleri uzaga gider (maxDistance) ve
        /// uzaktaysa ses hizi kadar gecikir (delay sn). spatial 0..1 (alcak gumbur icin yari-2B iyi).</summary>
        public static void PlayAt(Id id, Vector3 pos, float volume, float pitch, float spatial, float maxDistance, float delay)
        {
            var src = GetSource();
            src.transform.position = pos;
            src.spatialBlend = spatial;
            src.pitch = pitch * Random.Range(0.94f, 1.06f);
            src.volume = volume;
            src.maxDistance = Mathf.Max(8f, maxDistance);
            src.clip = Get(id);
            if (delay > 0.005f) src.PlayDelayed(delay); else src.Play();
        }

        /// <summary>Surekli dongu icin ayri kaynak (havuzdan degil). Sahibi sesi/yeri kendisi yonetir.</summary>
        public static AudioSource CreateLoop(Id id, string name)
        {
            var s = new GameObject(name).AddComponent<AudioSource>();
            Object.DontDestroyOnLoad(s.gameObject);
            s.playOnAwake = false;
            s.loop = true;
            s.clip = Get(id);
            s.volume = 0f;
            s.rolloffMode = AudioRolloffMode.Linear;
            s.minDistance = 10f;
            s.maxDistance = 160f;
            s.dopplerLevel = 0f;
            return s;
        }

        public static void Play2D(Id id, float volume = 1f, float pitch = 1f)
        {
            Play(id, Vector3.zero, volume, pitch, false);
        }

        static AudioSource GetSource()
        {
            if (poolRoot == null)
            {
                pool.Clear();
                poolRoot = new GameObject("PrimalSfx").transform;
                Object.DontDestroyOnLoad(poolRoot.gameObject);
                for (int i = 0; i < 24; i++)
                {
                    var s = new GameObject("src" + i).AddComponent<AudioSource>();
                    s.transform.SetParent(poolRoot);
                    s.playOnAwake = false;
                    s.rolloffMode = AudioRolloffMode.Linear;
                    s.minDistance = 4f;
                    s.maxDistance = 70f;
                    s.dopplerLevel = 0f;
                    pool.Add(s);
                }
            }
            // once bos kaynak, yoksa en eskisi
            for (int i = 0; i < pool.Count; i++)
            {
                var s = pool[(next + i) % pool.Count];
                if (!s.isPlaying) { next = (next + i + 1) % pool.Count; return s; }
            }
            var r = pool[next];
            next = (next + 1) % pool.Count;
            return r;
        }

        public static AudioClip Get(Id id)
        {
            AudioClip c;
            if (clips.TryGetValue(id, out c) && c != null) return c;
            c = Build(id);
            clips[id] = c;
            return c;
        }

        // ------------------------------------------------------------ sentez

        static AudioClip Build(Id id)
        {
            switch (id)
            {
                case Id.Whoosh: return Synth("whoosh", 0.38f, WhooshFn);
                case Id.ThunkGround: return Synth("thunk_ground", 0.3f, (t, s) => Thunk(t, s, 95f, 0.55f));
                case Id.ThunkWood: return Synth("thunk_wood", 0.3f, (t, s) => Thunk(t, s, 180f, 0.35f));
                case Id.Flesh: return Synth("flesh", 0.32f, FleshFn);
                case Id.Bleat: return Synth("bleat", 0.55f, BleatFn);
                case Id.Kill: return Synth("kill", 1.1f, KillFn);
                case Id.Step: return Synth("step", 0.14f, StepFn);
                case Id.Splash: return Synth("splash", 0.6f, SplashFn);
                case Id.Roar: return Synth("roar", 1.3f, RoarFn);
                case Id.Clink: return Synth("clink", 0.35f, ClinkFn);
                case Id.Drag: return Synth("drag", 0.5f, DragFn);
                case Id.Coin: return Synth("coin", 0.7f, CoinFn);
                case Id.Hurt: return Synth("hurt", 0.35f, HurtFn);
                case Id.Thud: return Synth("thud", 0.5f, (t, s) => Thunk(t, s, 55f, 0.9f));
                case Id.FootHeavy: return Synth("foot_heavy", 0.42f, FootHeavyFn);
                case Id.BodyFall: return Synth("body_fall", 1.9f, BodyFallFn);
                case Id.Rumble: return SynthLoop("rumble", 3f, RumbleFn);
                case Id.SpearGrab: return Synth("spear_grab", 0.16f, SpearGrabFn);
                default: return Synth("draw", 0.3f, DrawFn);
            }
        }

        class St
        {
            public System.Random R = new System.Random(7);
            public float A, B, C, D, E, F, G, Phase, Phase2;
            public float Noise() { return (float)(R.NextDouble() * 2.0 - 1.0); }
        }

        delegate float Fn(float t, St s);

        static AudioClip Synth(string name, float dur, Fn fn)
        {
            int n = Mathf.CeilToInt(dur * Rate);
            var data = new float[n];
            var st = new St();
            float peak = 0.0001f;
            for (int i = 0; i < n; i++)
            {
                float v = fn(i / (float)Rate, st);
                data[i] = v;
                peak = Mathf.Max(peak, Mathf.Abs(v));
            }
            // normalize + kisa giris/cikis (tik sesi olmasin)
            float g = 0.85f / peak;
            int fade = Mathf.Min(n / 4, 220);
            for (int i = 0; i < n; i++)
            {
                float e = 1f;
                if (i < 24) e = i / 24f;
                if (i > n - fade) e = (n - i) / (float)fade;
                data[i] *= g * e;
            }
            var clip = AudioClip.Create("sfx_" + name, n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>Dikissiz dongu: sonu basina capraz karistirilir, tik/bosluk olmaz.</summary>
        static AudioClip SynthLoop(string name, float dur, Fn fn)
        {
            int n = Mathf.CeilToInt(dur * Rate);
            int m = Rate / 4;
            var raw = new float[n + m];
            var st = new St();
            for (int i = 0; i < raw.Length; i++) raw[i] = fn(i / (float)Rate, st);
            var data = new float[n];
            float peak = 0.0001f;
            for (int i = 0; i < n; i++)
            {
                float v = raw[i];
                if (i < m) { float k = i / (float)m; v = raw[i] * k + raw[n + i] * (1f - k); }
                data[i] = v;
                peak = Mathf.Max(peak, Mathf.Abs(v));
            }
            float g = 0.8f / peak;
            for (int i = 0; i < n; i++) data[i] *= g;
            var clip = AudioClip.Create("sfx_" + name, n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static float Lp(ref float state, float x, float a) { state += a * (x - state); return state; }

        // ---- agirlik sesleri: kulaktan cok gogus kafesinde hissedilen alcak frekanslar

        static float FootHeavyFn(float t, St s)
        {
            // agir ayak: 70 Hz'den 38 Hz'e inen gogus "gum"u + yumusak toprak darbesi + hafif ezilme
            float f = 38f + 32f * Mathf.Exp(-t * 22f);
            s.Phase += f / Rate;
            float att = Mathf.Clamp01(t / 0.006f);
            float boom = Mathf.Sin(s.Phase * Mathf.PI * 2f) * Mathf.Exp(-t * 9f) * att;
            float thud = Lp(ref s.A, Lp(ref s.B, s.Noise(), 0.03f), 0.05f) * Mathf.Exp(-t * 26f) * 7f;
            float crunch = (Lp(ref s.C, s.Noise(), 0.25f) - Lp(ref s.D, s.Noise(), 0.04f)) * Mathf.Exp(-t * 45f) * 0.22f;
            return boom * 0.9f + thud + crunch;
        }

        static float BodyFallFn(float t, St s)
        {
            // buyuk govde yere yigilir: ilk agir carpma, toprak/cakil sacilmasi, 0.24 sn sonra ikinci
            // (govde oturur) daha yumusak carpma, sonra uzun, alcak bir toprak gurultusu.
            float boom = 0f;
            float f = 30f + 28f * Mathf.Exp(-t * 10f);
            s.Phase += f / Rate;
            boom += Mathf.Sin(s.Phase * Mathf.PI * 2f) * Mathf.Exp(-t * 3.6f) * Mathf.Clamp01(t / 0.008f);
            float t2 = t - 0.24f;
            if (t2 > 0f)
            {
                float f2 = 34f + 20f * Mathf.Exp(-t2 * 12f);
                s.Phase2 += f2 / Rate;
                boom += Mathf.Sin(s.Phase2 * Mathf.PI * 2f) * Mathf.Exp(-t2 * 6f) * Mathf.Clamp01(t2 / 0.01f) * 0.55f;
            }
            float n = s.Noise();
            float lo = Lp(ref s.A, Lp(ref s.B, n, 0.025f), 0.04f);
            float hit = lo * (Mathf.Exp(-t * 14f) + (t2 > 0f ? Mathf.Exp(-t2 * 18f) * 0.6f : 0f)) * 9f;
            // toprak/cakil: seyrek tanecikler, zamanla azalir
            if (s.R.NextDouble() < 0.004 * Mathf.Exp(-t * 3f)) s.G = 0.5f + (float)s.R.NextDouble() * 0.5f;
            s.G *= 0.993f;
            float grains = (Lp(ref s.C, n, 0.35f) - Lp(ref s.D, n, 0.05f)) * s.G * 0.45f;
            float dirt = (Lp(ref s.E, n, 0.2f) - Lp(ref s.F, n, 0.03f)) * Mathf.Exp(-t * 7f) * 0.3f;
            float tail = lo * Mathf.Exp(-t * 2.2f) * 2.5f;
            return boom * 1.1f + hit + grains + dirt + tail;
        }

        static float RumbleFn(float t, St s)
        {
            // uzaktan kosan agir suru: kahverengi gurultu + yavas dalgalanan 30-45 Hz
            float n = s.Noise();
            float brown = Lp(ref s.A, Lp(ref s.B, n, 0.012f), 0.02f) * 14f;
            float sw = 0.6f + 0.4f * Mathf.Sin(t * 2f * Mathf.PI * 0.7f) * Mathf.Sin(t * 2f * Mathf.PI * 1.9f + 1f);
            s.Phase += (33f + 6f * Mathf.Sin(t * 2.3f)) / Rate;
            float sub = Mathf.Sin(s.Phase * Mathf.PI * 2f) * 0.35f;
            float grit = (Lp(ref s.C, n, 0.08f) - Lp(ref s.D, n, 0.02f)) * 0.25f;
            return (brown + sub + grit) * sw;
        }

        static float SpearGrabFn(float t, St s)
        {
            // yeni mizrak avuca oturur: deri-agac "tap" (kisa, yumusak, orta-alcak)
            float f = 210f * (0.7f + 0.3f * Mathf.Exp(-t * 40f));
            s.Phase += f / Rate;
            float knock = Mathf.Sin(s.Phase * Mathf.PI * 2f) * Mathf.Exp(-t * 38f);
            float slap = Lp(ref s.A, s.Noise(), 0.3f) * Mathf.Exp(-t * 90f) * 1.4f;
            float rub = (Lp(ref s.B, s.Noise(), 0.15f) - Lp(ref s.C, s.Noise(), 0.03f)) * Mathf.Exp(-t * 25f) * 0.5f;
            return knock * 0.8f + slap + rub;
        }

        static float WhooshFn(float t, St s)
        {
            float d = 0.38f;
            float env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / d));
            env = env * env * (1f - t / d * 0.3f);
            float cut = Mathf.Lerp(0.03f, 0.22f, env);
            float x = s.Noise();
            float lo = Lp(ref s.A, x, cut);
            float lo2 = Lp(ref s.B, lo, cut * 0.35f);
            return (lo - lo2) * env;
        }

        static float Thunk(float t, St s, float f0, float noiseAmt)
        {
            float f = f0 * (0.55f + 0.45f * Mathf.Exp(-t * 18f));
            s.Phase += f / Rate;
            float body = Mathf.Sin(s.Phase * Mathf.PI * 2f) * Mathf.Exp(-t * 20f);
            float click = Lp(ref s.A, s.Noise(), 0.35f) * Mathf.Exp(-t * 70f) * noiseAmt;
            float rattle = Lp(ref s.B, s.Noise(), 0.08f) * Mathf.Exp(-t * 14f) * noiseAmt * 0.8f;
            return body + click + rattle;
        }

        static float FleshFn(float t, St s)
        {
            float f = 60f + 120f * Mathf.Exp(-t * 16f);
            s.Phase += f / Rate;
            float thump = Mathf.Sin(s.Phase * Mathf.PI * 2f) * Mathf.Exp(-t * 13f);
            float squish = Lp(ref s.A, s.Noise(), 0.12f) * Mathf.Exp(-t * 22f) * 1.3f;
            float wet = (Lp(ref s.B, s.Noise(), 0.4f) - Lp(ref s.C, s.Noise(), 0.1f)) * Mathf.Exp(-t * 30f) * 0.5f;
            return thump + squish + wet;
        }

        static float BleatFn(float t, St s)
        {
            // yumusak "mee": titresimli testere dalga + iki bicimlendirici
            float f = 230f * (1f - 0.25f * t) * (1f + 0.035f * Mathf.Sin(t * 2f * Mathf.PI * 9f));
            s.Phase += f / Rate;
            float saw = (s.Phase % 1f) * 2f - 1f;
            float env = Mathf.Clamp01(t / 0.04f) * Mathf.Exp(-t * 4.5f);
            float f1 = Lp(ref s.A, saw, 0.09f);
            float f2 = Lp(ref s.B, f1, 0.18f);
            return (f1 * 0.7f + (f1 - f2) * 1.6f) * env;
        }

        static float KillFn(float t, St s)
        {
            // iki notali tahta marimba: tatmin edici "av tamam" sesi
            float a = Marimba(t, 392f);
            float b = t > 0.12f ? Marimba(t - 0.12f, 587.3f) : 0f;
            float c = t > 0.24f ? Marimba(t - 0.24f, 784f) * 0.9f : 0f;
            return a * 0.8f + b * 0.9f + c;
        }

        static float Marimba(float t, float f)
        {
            float w = 2f * Mathf.PI * f * t;
            return (Mathf.Sin(w) + 0.3f * Mathf.Sin(w * 3.98f) * Mathf.Exp(-t * 25f) + 0.15f * Mathf.Sin(w * 9.9f) * Mathf.Exp(-t * 60f)) * Mathf.Exp(-t * 4.2f);
        }

        static float StepFn(float t, St s)
        {
            float grass = (Lp(ref s.A, s.Noise(), 0.5f) - Lp(ref s.B, s.Noise(), 0.05f)) * Mathf.Exp(-t * 35f);
            float thud = Lp(ref s.C, s.Noise(), 0.03f) * Mathf.Exp(-t * 40f) * 3f;
            return grass * 0.6f + thud;
        }

        static float SplashFn(float t, St s)
        {
            float env = Mathf.Clamp01(t / 0.01f) * Mathf.Exp(-t * 7f);
            float n = Lp(ref s.A, s.Noise(), 0.5f) - Lp(ref s.B, s.Noise(), 0.03f);
            float bub = Mathf.Sin(2f * Mathf.PI * (300f + 600f * t) * t) * Mathf.Exp(-t * 12f) * 0.3f;
            return n * env + bub;
        }

        static float RoarFn(float t, St s)
        {
            // alcak, puruzlu kukreme: testere dalga + gurultu modulasyonu
            float env = Mathf.Clamp01(t / 0.12f) * Mathf.Clamp01((1.3f - t) / 0.5f);
            float f = 70f + 30f * Mathf.Sin(t * 3.1f) - 18f * t;
            s.Phase += f / Rate;
            float saw = (s.Phase % 1f) * 2f - 1f;
            float rough = 0.6f + 0.4f * Lp(ref s.A, s.Noise(), 0.02f) * 6f;
            float breath = (Lp(ref s.B, s.Noise(), 0.25f) - Lp(ref s.C, s.Noise(), 0.02f)) * 0.7f;
            return (Lp(ref s.D, saw * rough, 0.12f) * 1.4f + breath) * env;
        }

        static float ClinkFn(float t, St s)
        {
            float a = Mathf.Sin(2f * Mathf.PI * 1250f * t) + 0.6f * Mathf.Sin(2f * Mathf.PI * 2730f * t) + 0.3f * Mathf.Sin(2f * Mathf.PI * 4100f * t);
            return a * Mathf.Exp(-t * 14f) * 0.6f + Lp(ref s.A, s.Noise(), 0.4f) * Mathf.Exp(-t * 90f);
        }

        static float DragFn(float t, St s)
        {
            float env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 0.5f));
            float n = Lp(ref s.A, s.Noise(), 0.15f) - Lp(ref s.B, s.Noise(), 0.01f);
            return n * env * (0.7f + 0.3f * Mathf.Sin(t * 70f));
        }

        static float CoinFn(float t, St s)
        {
            float a = Mathf.Sin(2f * Mathf.PI * 880f * t) * Mathf.Exp(-t * 6f);
            float b = t > 0.09f ? Mathf.Sin(2f * Mathf.PI * 1320f * (t - 0.09f)) * Mathf.Exp(-(t - 0.09f) * 5f) : 0f;
            float c = t > 0.18f ? Mathf.Sin(2f * Mathf.PI * 1760f * (t - 0.18f)) * Mathf.Exp(-(t - 0.18f) * 4f) : 0f;
            return (a + b + c) * 0.5f;
        }

        static float HurtFn(float t, St s)
        {
            float f = 180f - 120f * t;
            s.Phase += f / Rate;
            float v = Mathf.Sin(2f * Mathf.PI * s.Phase) + 0.4f * Mathf.Sin(4f * Mathf.PI * s.Phase);
            return v * Mathf.Exp(-t * 7f) + Lp(ref s.A, s.Noise(), 0.05f) * Mathf.Exp(-t * 30f) * 2f;
        }

        static float DrawFn(float t, St s)
        {
            // gerilme: yukselen hafif hisirti
            float env = Mathf.Clamp01(t / 0.25f) * (1f - Mathf.Clamp01((t - 0.25f) / 0.05f));
            float x = Lp(ref s.A, s.Noise(), 0.05f + 0.2f * t);
            return (x - Lp(ref s.B, x, 0.02f)) * env;
        }
    }
}
