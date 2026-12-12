using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Firlatilmis mizrak: kendi balistigiyle ucar (fizik motoruna birakmiyoruz, hep ayni hissetsin),
    /// her karede ucundan isin atarak carpar, saplanir ve "boing" diye titrer.
    /// Hayvana saplanirsa o parcaya baglanir: hayvan kacarken ve ragdoll olunca mizrak uzerinde kalir.
    /// </summary>
    [DefaultExecutionOrder(200)]      // LateUpdate: iskelet (PrimalCreatureRig, 100) pozladiktan sonra deriye oturur
    public class PrimalSpear : MonoBehaviour
    {
        public const float Gravity = 13f;
        public const float Drag = 0.015f;
        public const float TipOffset = 0.95f;      // merkezden uca
        public const float PreyRadius = 0.16f;     // hayvanlara karsi affedici kalinlik
        public const int MaxStuck = 16;

        static readonly List<PrimalSpear> stuck = new List<PrimalSpear>();
        static readonly RaycastHit[] hits = new RaycastHit[16];

        [Header("Hasar")]
        /// <summary>Firlatma taban hasari (yakin dovus bunun bir oranini kullanir).</summary>
        public const float DefaultDamage = 42f;
        public float BaseDamage = DefaultDamage;
        public float MaxSpeed = 46f;

        Vector3 vel;
        static int nextSpearId;
        int spearId;
        Transform owner;
        bool flying;
        float flyTime;
        bool inWater;
        TrailRenderer trail;
        float spin;

        // saplanma / titreme (ebeveyn uzayinda)

        Vector3 embedLocal, axisLocal;
        Quaternion baseRotLocal;
        float pen, wobbleT, wobbleAmp;
        float stuckTime;

        // deriye baglanti (hayvana saplaninca): giris ucgeninin uc kosesi, agirliklar, dinlenme yonleri
        Transform[] skBones; Matrix4x4[] skBind; BoneWeight[] skBw; Vector3[] skRest; Vector3 skBary, skFwd, skUp, skAxis;
        bool skinned;

        public bool IsFlying { get { return flying; } }

        public void Launch(Vector3 position, Vector3 velocity, Transform thrower, Material trailMat)
        {
            transform.position = position;
            transform.rotation = Quaternion.LookRotation(velocity);
            vel = velocity;
            spearId = ++nextSpearId;
            owner = thrower;
            flying = true;
            flyTime = 0f;
            spin = Random.Range(-1f, 1f) * 200f;

            if (trailMat != null)
            {
                trail = gameObject.AddComponent<TrailRenderer>();
                trail.sharedMaterial = trailMat;
                trail.time = 0.16f;
                trail.minVertexDistance = 0.15f;
                trail.widthCurve = new AnimationCurve(new Keyframe(0, 0.05f), new Keyframe(1, 0f));
                trail.colorGradient = Fade(new Color(1f, 1f, 1f, 0.45f));
                trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                trail.numCapVertices = 2;
            }
        }

        static Gradient Fade(Color c)
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(c, 0), new GradientColorKey(c, 1) },
                      new[] { new GradientAlphaKey(c.a, 0), new GradientAlphaKey(0, 1) });
            return g;
        }

        void Update()
        {
            if (flying) Fly(Time.deltaTime);
            else if (!skinned) Wobble(Time.deltaTime);
            else { stuckTime += Time.deltaTime; wobbleT += Time.deltaTime; if (stuckTime > 90f) Destroy(gameObject); }
        }

        void LateUpdate()
        {
            if (!flying && skinned) SkinFollow();
        }

        Matrix4x4 SkinAt(int k)
        {
            var b = skBw[k];
            return PrimalLiquid.Skin(skBones, skBind, ref b);
        }

        /// <summary>Giris noktasi derinin uzerinde kalir (GPU ile ayni: ucgenin uc kosesi deri ile oynar, nokta aralarinda);
        /// sapin yonu ve titreme ekseni ayni harmanlanmis deri donusumuyle doner.</summary>
        void SkinFollow()
        {
            for (int k = 0; k < skBw.Length; k++)
            {
                var b = skBw[k];
                if ((b.weight0 > 0f && skBones[b.boneIndex0] == null) || (b.weight1 > 0f && skBones[b.boneIndex1] == null)) { skinned = false; return; }   // kemik koptu (kasaplik): eski yol
            }
            Matrix4x4 m0 = SkinAt(0), m1 = SkinAt(1), m2 = SkinAt(2);
            Vector3 p = m0.MultiplyPoint3x4(skRest[0]) * skBary.x + m1.MultiplyPoint3x4(skRest[1]) * skBary.y + m2.MultiplyPoint3x4(skRest[2]) * skBary.z;
            Vector3 f = (m0.MultiplyVector(skFwd) * skBary.x + m1.MultiplyVector(skFwd) * skBary.y + m2.MultiplyVector(skFwd) * skBary.z);
            Vector3 u = (m0.MultiplyVector(skUp) * skBary.x + m1.MultiplyVector(skUp) * skBary.y + m2.MultiplyVector(skUp) * skBary.z);
            Vector3 ax = (m0.MultiplyVector(skAxis) * skBary.x + m1.MultiplyVector(skAxis) * skBary.y + m2.MultiplyVector(skAxis) * skBary.z);
            if (f.sqrMagnitude < 1e-10f || u.sqrMagnitude < 1e-10f) return;
            float a = wobbleAmp * Mathf.Exp(-wobbleT * 4.5f) * Mathf.Sin(wobbleT * 30f);
            Quaternion r = Quaternion.LookRotation(f, u);
            if (ax.sqrMagnitude > 1e-10f && Mathf.Abs(a) > 0.001f) r = Quaternion.AngleAxis(a, ax.normalized) * r;
            transform.SetPositionAndRotation(p - r * Vector3.forward * (TipOffset - pen), r);
        }

        void Fly(float dt)
        {
            if (dt <= 0f) return;
            flyTime += dt;
            if (flyTime > 10f) { Destroy(gameObject); return; }

            Vector3 v2 = vel + Vector3.down * Gravity * dt;
            v2 *= 1f - Drag * dt;
            Vector3 delta = (vel + v2) * 0.5f * dt;
            Vector3 tip = transform.position + transform.forward * TipOffset;
            float dist = delta.magnitude;
            Vector3 dir = delta / Mathf.Max(dist, 1e-5f);

            RaycastHit best;
            bool found = Nearest(tip, dir, dist + 0.02f, out best);

            if (found)
            {
                OnHit(best, dir, tip);
                return;
            }

            transform.position += delta;
            vel = v2;
            // iskalasa bile yakindan gecen mizrak hayvani urkutur; gorenler kacinmaya calisir
            if (!inWater)
            {
                PrimalPrey.SpearPass(tip, tip + delta, owner);
                PrimalPrey.SpearIncoming(spearId, tip, vel, owner);
            }
            // burnu hiz yonune cevir + hafif donme
            transform.rotation = Quaternion.LookRotation(vel) * Quaternion.Euler(0, 0, spin * flyTime);

            // suya giris
            if (!inWater && tip.y > PrimalWorld.WaterLevel && tip.y + delta.y <= PrimalWorld.WaterLevel)
            {
                inWater = true;
                Vector3 p = new Vector3(tip.x, PrimalWorld.WaterLevel, tip.z);
                PrimalFx.Burst(p, Vector3.up, PrimalFx.Water, 10, 0.32f, 4f, 0.5f, 0.5f);
                PrimalFx.Chunks(p, Vector3.up, PrimalFx.Water, 8, 0.12f, 5f, 0.5f, 0.6f);
                PrimalSfx.Play(PrimalSfx.Id.Splash, p, 0.8f);
                vel *= 0.18f;
                if (trail) trail.emitting = false;
            }
        }

        static int syncFrame = -1;

        bool Nearest(Vector3 origin, Vector3 dir, float dist, out RaycastHit best)
        {
            best = default(RaycastHit);
            // hayvan kemikleri (kinematik govdeler) fizige ancak sonraki adimda gecer: kosan hayvanin kapsulleri 1-2 kare
            // geride kalir ve isabet gorunen derinin gerisine duser. Ucan mizrak varken karede bir kez esitlenir.
            if (syncFrame != Time.frameCount) { syncFrame = Time.frameCount; Physics.SyncTransforms(); }
            float bestD = float.MaxValue;
            bool found = false;

            int n = Physics.RaycastNonAlloc(origin, dir, hits, dist, PrimalLayers.SpearMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                if (IsOwner(hits[i].collider)) continue;
                if (hits[i].distance < bestD) { bestD = hits[i].distance; best = hits[i]; found = true; }
            }
            // hayvanlara biraz daha kalin isin: yakin isabetler de sayilsin
            n = Physics.SphereCastNonAlloc(origin - dir * PreyRadius, PreyRadius, dir, hits, dist + PreyRadius, PrimalLayers.PreyMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var h = hits[i];
                if (h.distance <= 0f) continue; // baslangicta icindeyse (nadiren) atla
                float d = h.distance - PreyRadius;
                if (d < bestD) { bestD = d; best = h; found = true; }
            }
            return found;
        }

        bool IsOwner(Collider c)
        {
            return owner != null && c.transform.IsChildOf(owner);
        }

        /// <summary>false: eski yol (carpisma kapsulu noktasi). Karsilastirma testi icin.</summary>
        public static bool UseSkinEntry = true;

        void OnHit(RaycastHit hit, Vector3 dir, Vector3 tip)
        {
            // zirh: sekme (kabuk/plaka). Mizrak saplanmaz, kivilcim ve cinlama; hayvan yine de fark eder.
            var az = hit.collider.GetComponent<PrimalHitZone>();
            if (az != null && az.Owner != null && !az.Owner.IsDead && az.Deflects(vel, hit.normal))
            {
                Vector3 r = Vector3.Reflect(vel, hit.normal) * 0.32f + Random.insideUnitSphere * 2f;
                transform.position = hit.point + hit.normal * 0.12f - transform.forward * TipOffset;
                vel = r;
                spin = Random.Range(-900f, 900f);
                PrimalFx.Burst(hit.point, hit.normal, new Color(1f, 0.9f, 0.55f), 8, 0.06f, 5f, 0.8f, 0.25f);
                PrimalFx.Chunks(hit.point, hit.normal, PrimalFx.Stone, 5, 0.05f, 4f, 0.7f, 0.6f);
                PrimalSfx.Play(PrimalSfx.Id.Clink, hit.point, 0.9f, Random.Range(0.9f, 1.15f));
                PrimalHud.Label(hit.point + Vector3.up * 0.4f, "ZIRH!", new Color(0.8f, 0.85f, 0.95f), 0.6f);
                az.Owner.ArmorHit(owner);
                return;
            }
            flying = false;
            if (trail) trail.emitting = false;
            Vector3 blade = transform.right;          // yaprak ucun yassi ekseni (ucustaki donusle)
            float speed = vel.magnitude;
            float speedK = Mathf.Clamp01(speed / MaxSpeed);

            var zone = hit.collider.GetComponent<PrimalHitZone>();
            bool isPrey = zone != null && zone.Owner != null;

            // ne kadar gomulsun
            pen = isPrey ? Mathf.Lerp(0.22f, 0.45f, speedK) : Mathf.Lerp(0.12f, 0.32f, speedK);
            if (inWater) pen *= 0.5f;

            Transform parent = isPrey ? (zone.Part != null ? zone.Part : hit.collider.transform) : null;
            Vector3 entry = hit.point;
            skinned = false;
            if (isPrey && UseSkinEntry)
            {
                // kaba kapsul derinin icinde ya da disinda kalabilir: sapin dogrusu derinin kendisine atilir, mizrak ve yara
                // sapin deriye girdigi noktaya konur. Once gercek sap dogrusu; affedici kure isabetinde (sap yanindan gecti)
                // temas noktasindan gecen paralel dogru.
                Vector3 q, n; Transform sb; GameObject vic = zone.Owner.gameObject;
                // geri pay: kapsul derinin cok icinde kalabilir (mamut basi, kalin kurk hacmi); bu karenin adimi + 1.2 m geriden
                float along = Mathf.Max(0f, Vector3.Dot(hit.point - tip, dir)), back = 1.2f + along;
                if (PrimalWounds.SkinEntry(vic, tip - dir * back, dir, back + along + 0.9f, out q, out n, out sb)
                    || PrimalWounds.SkinEntry(vic, hit.point - dir * back, dir, back + 0.9f, out q, out n, out sb))
                {
                    entry = q;
                    if (sb != null) parent = sb;          // deriyi tasiyan kemik (hiyerarsi / temizlik)
                    var pw = PrimalWounds.Get(vic, false);
                    if (pw != null && pw.SkinAttach(out skBones, out skBind, out skBw, out skRest, out skBary)) skinned = true;
                }
            }
            Stick(parent, entry, Quaternion.LookRotation(dir));
            if (skinned)
            {
                // dinlenme uzayindaki yonler: harmanlanmis deri donusumunun tersiyle
                Matrix4x4 m = Blend(SkinAt(0), SkinAt(1), SkinAt(2), skBary).inverse;
                Quaternion rw = Quaternion.LookRotation(dir);
                skFwd = m.MultiplyVector(rw * Vector3.forward); skUp = m.MultiplyVector(rw * Vector3.up);
                skAxis = m.MultiplyVector(transform.parent != null ? transform.parent.TransformDirection(axisLocal) : axisLocal);
                SkinFollow();
            }

            if (isPrey)
            {
                float dmg = BaseDamage * Mathf.Lerp(0.55f, 1.25f, speedK) * zone.Multiplier;
                var info = new HitInfo
                {
                    Damage = dmg, Point = entry, Direction = dir, Impulse = Mathf.Lerp(4f, 14f, speedK),
                    Zone = zone, Attacker = owner
                };
                PrimalWounds.SetBlade(blade);
                zone.Owner.TakeHit(info);
                wobbleAmp = 6f;
            }
            else
            {
                bool ground = hit.collider.gameObject.layer == PrimalLayers.Ground;
                bool wood = !ground && hit.collider is CapsuleCollider; // agac govdeleri kapsul
                Color c = ground ? PrimalFx.Dust : (wood ? PrimalFx.Wood : PrimalFx.Stone);
                Vector3 n = hit.normal;
                PrimalFx.Burst(hit.point + n * 0.05f, n - dir * 0.5f, c, 7, 0.22f + 0.12f * speedK, 2.2f, 0.7f, 0.55f);
                PrimalFx.Chunks(hit.point + n * 0.05f, Vector3.Reflect(dir, n) + n, c * 0.8f, 6, 0.07f, 3.5f + 3f * speedK, 0.6f, 0.9f);
                PrimalSfx.Play(wood ? PrimalSfx.Id.ThunkWood : PrimalSfx.Id.ThunkGround, hit.point, 0.6f + 0.4f * speedK);
                PrimalFeel.ShakeAt(hit.point, 0.12f * speedK, 10f);
                wobbleAmp = Mathf.Lerp(5f, 13f, speedK);
                // yakindaki hayvanlar urker
                PrimalPrey.Noise(hit.point, 16f, owner);
            }

            stuck.Add(this);
            while (stuck.Count > MaxStuck)
            {
                var old = stuck[0];
                stuck.RemoveAt(0);
                if (old != null) Destroy(old.gameObject);
            }
        }

        static Matrix4x4 Blend(Matrix4x4 a, Matrix4x4 b, Matrix4x4 c, Vector3 w)
        {
            Matrix4x4 m = new Matrix4x4();
            for (int i = 0; i < 16; i++) m[i] = a[i] * w.x + b[i] * w.y + c[i] * w.z;
            return m;
        }

        void Stick(Transform parent, Vector3 embedWorld, Quaternion rotWorld)
        {
            if (parent != null) transform.SetParent(parent, true);
            embedLocal = parent ? parent.InverseTransformPoint(embedWorld) : embedWorld;
            baseRotLocal = parent ? Quaternion.Inverse(parent.rotation) * rotWorld : rotWorld;
            Vector3 axisW = Vector3.Cross(rotWorld * Vector3.forward, Vector3.up);
            if (axisW.sqrMagnitude < 0.01f) axisW = rotWorld * Vector3.right;
            axisW = Quaternion.AngleAxis(Random.Range(-40f, 40f), rotWorld * Vector3.forward) * axisW.normalized;
            axisLocal = parent ? parent.InverseTransformDirection(axisW) : axisW;
            wobbleT = 0f;
            stuckTime = 0f;
            Wobble(0f);
        }

        void Wobble(float dt)
        {
            stuckTime += dt;
            if (stuckTime > 90f) { Destroy(gameObject); return; }

            wobbleT += dt;
            float a = wobbleAmp * Mathf.Exp(-wobbleT * 4.5f) * Mathf.Sin(wobbleT * 30f);
            if (wobbleT > 2f && Mathf.Abs(a) < 0.01f && dt > 0f) return;
            Quaternion r = Quaternion.AngleAxis(a, axisLocal) * baseRotLocal;
            Vector3 center = embedLocal - r * Vector3.forward * (TipOffset - pen);
            transform.localPosition = center;
            transform.localRotation = r;
        }

        void OnDestroy()
        {
            stuck.Remove(this);
        }
    }
}
