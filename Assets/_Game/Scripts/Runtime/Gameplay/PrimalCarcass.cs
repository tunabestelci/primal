using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Avlanan hayvanin lesi. Paraya donusmesi icin sunaga tasinmasi gerekir.
    /// Her tutan Neandertal 500 kg cekebilir; guclerin toplami agirligi gecmiyorsa les yerinden oynamaz.
    /// Hafif lesler havaya kalkar (tasinir), agirlar yerde surunur.
    /// </summary>
    public class PrimalCarcass : MonoBehaviour
    {
        public static readonly List<PrimalCarcass> All = new List<PrimalCarcass>();

        public PreySpecies Species;
        public float WeightKg = 100f;
        public int Value = 10;
        public bool Sold { get; private set; }
        [Tooltip("Kasapliktan cikan et paketi (tekrar parcalanamaz)")]
        public bool IsChunk;
        public string NameOverride;

        /// <summary>Curume eki olmadan ad (parca adlari bundan turer).</summary>
        public string BaseName { get { return !string.IsNullOrEmpty(NameOverride) ? NameOverride : (Species != null ? Species.DisplayName : name); } }
        /// <summary>HUD adi: curume asamasi eki ile ("· bayat", "· çürük", "· iskelet").</summary>
        public string DisplayName { get { return BaseName + PrimalDecay.StageSuffix(Rot01); } }

        readonly List<PrimalCarry> holders = new List<PrimalCarry>();
        Rigidbody[] bodies;
        float totalMass;
        float lastHeld;
        float dragSfxAt;
        float born;

        public IReadOnlyList<PrimalCarry> Holders { get { return holders; } }

        public float Capacity
        {
            get
            {
                float c = 0f;
                foreach (var h in holders) c += h.Strength;
                return c;
            }
        }

        /// <summary>Guc / agirlik. 1'in altinda: kaldiramiyorlar.</summary>
        public float Ratio { get { return Capacity / Mathf.Max(1f, WeightKg); } }

        public Vector3 Center
        {
            get
            {
                if (bodies == null || bodies.Length == 0 || bodies[0] == null) return transform.position;
                return bodies[0].worldCenterOfMass;
            }
        }

        void OnEnable() { All.Add(this); born = Time.time; }
        void OnDisable() { All.Remove(this); }

        void Start()
        {
            // olumde eklemsiz kalmis ragdoll govdesi (bas) varsa bagla; dinlenme uv3 + curume/yara bilesenleri
            if (!IsChunk) PrimalBodyFall.FixLooseBodies(gameObject);
            var smr0 = GetComponentInChildren<SkinnedMeshRenderer>();
            if (smr0 != null && !IsChunk) PrimalRestUV.Ensure(smr0);
            var w0 = PrimalWounds.Get(gameObject);
            if (w0 != null) w0.Freeze();
            if (GetComponent<PrimalDecay>() == null) gameObject.AddComponent<PrimalDecay>();
            RefreshBodies();
            lastHeld = Time.time;
            // kasaplik tablolarini olumun hitstop'u icinde kur (ilk bakista takilma olmasin)
            if (!IsChunk && WeightKg >= PrimalButcher.MinCutKg) Invoke("WarmButcher", 0.25f);
        }

        void WarmButcher() { if (!Sold) PrimalButcher.Warm(this); }

        public void RefreshBodies()
        {
            bodies = GetComponentsInChildren<Rigidbody>();
            totalMass = 0f;
            foreach (var b in bodies) if (b != null) totalMass += b.mass;
        }

        public void AddHolder(PrimalCarry c) { if (!holders.Contains(c)) holders.Add(c); }
        public void RemoveHolder(PrimalCarry c) { holders.Remove(c); lastHeld = Time.time; }

        void Update()
        {
            if (Sold) return;
            if (holders.Count > 0) lastHeld = Time.time;
            // terk edilen les artik bir anda silinmez: PrimalDecay oyun saatiyle curutur, iskelete cevirir, en sonda kaldirir
        }

        void FixedUpdate()
        {
            // guvenlik agi: olumden sonraki ilk saniyelerde ragdoll'un firlamasini engelle (yukari hiz / toplam hiz siniri)
            if (!IsChunk && bodies != null && Time.time - born < 3f)
            {
                foreach (var b in bodies)
                {
                    if (b == null || b.isKinematic) continue;
                    Vector3 v = b.linearVelocity;
                    if (v.y > 2.4f) v.y = 2.4f;
                    if (v.sqrMagnitude > 49f) v = v.normalized * 7f;
                    b.linearVelocity = v;
                    if (b.angularVelocity.sqrMagnitude > 36f) b.angularVelocity = b.angularVelocity.normalized * 6f;
                }
            }
            if (Sold || holders.Count == 0 || bodies == null) return;
            float dt = Time.fixedDeltaTime;
            float ratio = Ratio;
            bool canMove = ratio >= 1f;

            // tutanlarin ortalama hedefi ve hizi
            Vector3 target = Vector3.zero, pv = Vector3.zero;
            foreach (var h in holders) { target += h.HoldTarget; pv += h.PlayerVelocity; }
            target /= holders.Count;
            pv /= holders.Count;

            // hafiflik: agirlik kapasitenin %35'inden azsa tamamen kaldirilir
            float lightK = Mathf.Clamp01(Mathf.InverseLerp(0.6f, 0.2f, WeightKg / Mathf.Max(1f, Capacity)));

            foreach (var h in holders)
            {
                var rb = h.GrabBody;
                if (rb == null) continue;
                Vector3 grabW = rb.transform.TransformPoint(h.GrabLocal);
                Vector3 to = h.HoldTarget - grabW;
                if (!canMove) { to *= 0.05f; to.y = Mathf.Max(to.y, 0f) * 0.5f; }
                Vector3 vDes = Vector3.ClampMagnitude(to * 9f, 10f);
                Vector3 acc = (vDes - rb.linearVelocity) * 14f;
                rb.AddForceAtPosition(acc * rb.mass, grabW, ForceMode.Force);
            }

            if (canMove)
            {
                // tum govde yere surunerek gelir: yatay hiz tutanlarinkine yaklasir
                Vector3 c = Center;
                Vector3 toT = target - c; toT.y = 0f;
                float slack = Mathf.Lerp(1.6f, 0.6f, lightK);
                Vector3 want = pv; want.y = 0;
                if (toT.magnitude > slack) want += toT.normalized * (toT.magnitude - slack) * 3f;
                want = Vector3.ClampMagnitude(want, 9f);
                foreach (var b in bodies)
                {
                    if (b == null) continue;
                    Vector3 v = b.linearVelocity;
                    Vector3 dv = want - new Vector3(v.x, 0, v.z);
                    float up = lightK * Mathf.Clamp((target.y - 0.5f - b.position.y) * 6f - v.y, -4f, 6f);
                    b.AddForce(new Vector3(dv.x * 6f, up * 6f, dv.z * 6f) * b.mass, ForceMode.Force);
                }
                if (pv.magnitude > 1f && Time.time > dragSfxAt && lightK < 0.5f)
                {
                    dragSfxAt = Time.time + 0.45f;
                    PrimalSfx.Play(PrimalSfx.Id.Drag, c, 0.35f, Random.Range(0.8f, 1.1f));
                }
            }
        }

        // ===================== LESCILIK (scavenging) API =====================
        // Agent "ai" bu API ile les yiyen hayvanlari kurar. Imzalar sabit kalmali.

        /// <summary>Les yiyicilerin kopardigi toplam et (kg). WeightKg zaten bu kadar azalmistir (kalan fiziksel kutle).</summary>
        [System.NonSerialized] public float EatenKg;
        /// <summary>Olumden beri gecen oyun saati (PrimalDecay ilerletir; parcalar kaynaktan devralir).</summary>
        [System.NonSerialized] public float AgeHours;

        /// <summary>Kalan yenebilir kutle (kg) = guncel agirlik.</summary>
        public float RemainingKg { get { return Mathf.Max(0f, WeightKg); } }

        /// <summary>Butun hayvana gore yenmis oran (0..1). Satis degeri bununla duser.</summary>
        public float EatenFrac { get { float t = WeightKg + EatenKg; return t > 0.01f ? Mathf.Clamp01(EatenKg / t) : 0f; } }

        /// <summary>0 taze .. 1 tamamen curuk (iskelet).</summary>
        public float Rot01 { get { return PrimalDecay.RotFromHours(AgeHours); } }

        /// <summary>Yenebilir mi (satilmamis, kalan et var, iskelete donmemis).</summary>
        public bool Edible { get { return !Sold && isActiveAndEnabled && RemainingKg > 0.5f && Rot01 < PrimalDecay.BonesAt; } }

        /// <summary>pos etrafinda radius icindeki en yakin yenebilir les (yoksa null).</summary>
        public static PrimalCarcass FindNearestEdible(Vector3 pos, float radius)
        {
            PrimalCarcass best = null;
            float bd = radius * radius;
            for (int i = 0; i < All.Count; i++)
            {
                var c = All[i];
                if (c == null || !c.Edible) continue;
                float d = (c.Center - pos).sqrMagnitude;
                if (d < bd) { bd = d; best = c; }
            }
            return best;
        }

        /// <summary>'from' tarafindan yaklasan bir yiyicinin isirabilecegi govde yuzeyi noktasi (dunya).</summary>
        public Vector3 FeedPoint(Vector3 from)
        {
            Vector3 c = Center;
            Bounds b;
            if (TryGetBodyBounds(out b))
            {
                // govde kutusunun 'from'a bakan yuzeyine yakin, biraz ust kisim (sirt/yan)
                Vector3 dir = from - b.center; dir.y = 0f;
                if (dir.sqrMagnitude < 1e-4f) dir = Vector3.forward;
                dir.Normalize();
                Vector3 ext = b.extents;
                float r = Mathf.Min(Mathf.Abs(dir.x) > 1e-3f ? ext.x / Mathf.Abs(dir.x) : 1e9f, Mathf.Abs(dir.z) > 1e-3f ? ext.z / Mathf.Abs(dir.z) : 1e9f);
                Vector3 p = b.center + dir * r * 0.8f;
                p.y = b.center.y + ext.y * 0.25f;
                var col = ClosestCollider(p);
                if (col != null) p = col.ClosestPoint(p + dir * 0.5f);
                return p;
            }
            return c;
        }

        /// <summary>'at' noktasindan kg kadar ısırır; gercekte yenen kg'yi dondurur. Gorunur isirik yarasi birakir.</summary>
        public float Bite(Vector3 at, float kg, Component biter)
        {
            if (!Edible || kg <= 0f) return 0f;
            // curuk et daha az doyurur ama yine de yenir (les yiyiciler icin sorun degil)
            // les en fazla %85'ine kadar yenir (deri, kemik, kafa kalir); sonrasi iskelete doner
            float edibleLeft = Mathf.Max(0f, WeightKg - 0.15f * (WeightKg + EatenKg));
            float eaten = Mathf.Min(kg, edibleLeft);
            if (eaten <= 0f) { PrimalDecay.ForceBones(this); return 0f; }
            EatenKg += eaten;
            WeightKg = Mathf.Max(1f, WeightKg - eaten);
            // statik les / parca tek govdedir: kutlesi kalan ete iner (ragdoll kemik kutleleri oldugu gibi kalir)
            if (bodies != null && bodies.Length == 1 && bodies[0] != null) bodies[0].mass = Mathf.Max(5f, WeightKg);
            PrimalDecay.OnBite(this, at, eaten, biter);
            if (WeightKg - 0.15f * (WeightKg + EatenKg) <= 0.5f) PrimalDecay.ForceBones(this);
            return eaten;
        }

        bool TryGetBodyBounds(out Bounds b)
        {
            b = new Bounds(Center, Vector3.zero);
            bool any = false;
            foreach (var r in GetComponentsInChildren<Renderer>())
            {
                if (r == null || !r.enabled || r is ParticleSystemRenderer) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            return any;
        }

        Collider ClosestCollider(Vector3 p)
        {
            Collider best = null; float bd = float.MaxValue;
            foreach (var col in GetComponentsInChildren<Collider>())
            {
                if (col == null || !col.enabled || col.isTrigger) continue;
                if (col is MeshCollider && !((MeshCollider)col).convex) continue;
                float d = (col.bounds.center - p).sqrMagnitude;
                if (d < bd) { bd = d; best = col; }
            }
            return best;
        }

        /// <summary>Satis degeri: eksik kutle (isirik/kasap disi) ve curume degeri dusurur; tamamen curuk = 0.</summary>
        /// <summary>Yara / kan kaybi / enfeksiyon deger carpani: kesilen parcalara gecer (PrimalInjury parcada yok).</summary>
        public float InjuryFactor = 1f;
        public float EffectiveInjuryFactor { get { var inj = GetComponent<PrimalInjury>(); return inj != null ? inj.CarcassValueFactor() : InjuryFactor; } }

        public int SaleValue
        {
            get
            {
                float massK = 1f - EatenFrac;
                massK *= EffectiveInjuryFactor;   // ai: yara / kan kaybi / enfeksiyon (parcalarda kalitimla gelen carpan)
                return Mathf.Max(0, Mathf.RoundToInt(Value * massK * PrimalDecay.ValueFactor(Rot01)));
            }
        }

        /// <summary>Sunakta satis: para, efekt, les eriyip kaybolur.</summary>
        public void Sell(Vector3 fxPoint)
        {
            if (Sold) return;
            int v = SaleValue;
            Sold = true;
            foreach (var h in holders.ToArray()) h.Release(false);
            holders.Clear();
            PrimalHud.Sold(DisplayName, v);
            if (v <= 0) PrimalHud.Label(Center + Vector3.up * 2.0f, "Çürümüş — değersiz", new Color(0.7f, 0.8f, 0.5f), 1.1f);
            PrimalSfx.Play2D(PrimalSfx.Id.Coin, 0.7f);
            PrimalFx.Burst(Center + Vector3.up * 0.5f, Vector3.up, new Color(1f, 0.82f, 0.3f), 26, 0.22f, 5f, 0.9f, 0.9f);
            PrimalFx.Burst(fxPoint + Vector3.up * 1.5f, Vector3.up, new Color(1f, 0.95f, 0.7f), 14, 0.3f, 3f, 0.6f, 1.1f);
            PrimalHud.Label(Center + Vector3.up * 1.4f, "+" + v, new Color(1f, 0.85f, 0.35f), 1.6f);
            PrimalFeel.Shake(0.15f);
            StartCoroutine(Vanish());
        }

        System.Collections.IEnumerator Vanish()
        {
            foreach (var b in GetComponentsInChildren<Rigidbody>()) { b.isKinematic = true; b.detectCollisions = false; }
            foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
            // en ustteki kemik (Hips) toprak/sunak icine gomulur; cocuk kemikler onu izler
            Transform top = bodies != null && bodies.Length > 0 && bodies[0] != null ? bodies[0].transform : transform;
            float sink = 1.2f + WeightKg / 4000f;
            float t = 0f;
            while (t < 0.9f)
            {
                float dt = Time.deltaTime;
                t += dt;
                top.position += Vector3.down * sink / 0.9f * dt;
                yield return null;
            }
            Destroy(gameObject);
        }
    }
}
