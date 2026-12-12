using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Yakin dovus (sol tik). Mizrak: kisa geri cekme, kol + mizrak one saplar, toparlanma; ~2.2 m.
    /// Bicak: daha kisa ve zayif darbe (~1.3 m). Hasar firlatilan mizrakla ayni yoldan gider
    /// (PrimalHitZone -> PrimalPrey.TakeHit); zirh sektirir, hayati bolge (bolge carpani) daha cok vurur.
    /// </summary>
    public partial class PrimalSpearThrower
    {
        [Header("Yakin dovus (sol tik)")]
        [Tooltip("Mizrak saplama menzili (m, kameradan)")] public float MeleeRange = 2.2f;
        [Tooltip("Firlatma hasarinin bu orani (PrimalSpear.DefaultDamage x bolge carpani)")] [Range(0.1f, 1f)] public float MeleeDamageFrac = 0.4f;
        [Tooltip("Bicak darbesi menzili (m)")] public float KnifeRange = 1.3f;
        [Range(0.05f, 1f)] public float KnifeDamageFrac = 0.18f;
        [Tooltip("Hayati bolgeye (bolge carpani > 1) ek carpan")] public float VitalBonus = 1.15f;

        // round 15 tutusu: sag el omuz onunde alttan iter, sol el onde yol verir (sap sol elde kayar, LeftSlideK)
        [Tooltip("Saplama hazirligi: sag el omuza dogru geri cekilir, uc nisangahta kalir")]
        [System.NonSerialized] public HandKey ThrustBack = K(new Vector3(0.178f, -0.31f, 0.04f), new Vector3(-0.004f, 0.113f, 0.994f), new Vector3(-0.3f, 1f, 0f), new Vector3(0.4f, -0.8f, -0.45f), 1f, 45f);
        [Tooltip("Saplama: sag kol one iter, uc nisangaha girer")]
        [System.NonSerialized] public HandKey ThrustOut = K(new Vector3(0.09f, -0.235f, 0.47f), new Vector3(-0.03f, 0.058f, 1f), new Vector3(-0.3f, 1f, 0f), new Vector3(0.25f, -0.6f, -0.75f), 1f, 45f);
        [Tooltip("Saplamada sol el sag elin yolunun bu kadarini izler; gerisi sapin sol elde kaymasi")]
        [System.NonSerialized] public float LeftSlideK = 0.5f;
        float melee2H;   // iki elli saplama suruyor
        // bicak: dik yumruk one itilir, agiz ileri-yukari (bilek notr kalir; agzi tam ileri cevirmek bilegi kirar)
        [System.NonSerialized] public HandKey KnifeStabBack = K(new Vector3(0.23f, -0.27f, 0.33f), new Vector3(-0.2f, 0.8f, 0.56f), new Vector3(-0.97f, 0.05f, -0.2f), new Vector3(0.24f, -0.34f, -0.9f), 1f, 26f);
        [System.NonSerialized] public HandKey KnifeStabOut = K(new Vector3(0.13f, -0.19f, 0.62f), new Vector3(-0.22f, 0.7f, 0.68f), new Vector3(-0.97f, 0.05f, -0.2f), new Vector3(0.2f, -0.3f, -0.93f), 1f, 26f);

        // zaman cizelgesi (sn): hazirlik, saplama, bekleme, toparlanma
        const float MWind = 0.12f, MLunge = 0.08f, MHold = 0.07f, MRecover = 0.26f;
        const float KWind = 0.07f, KLunge = 0.07f, KHold = 0.05f, KRecover = 0.2f;

        float meleeStart = -10f;
        bool meleeKnife, meleeHitDone;
        static readonly RaycastHit[] meleeHits = new RaycastHit[16];

        static float MeleeTotal(bool knife) { return knife ? KWind + KLunge + KHold + KRecover : MWind + MLunge + MHold + MRecover; }
        /// <summary>Darbe suruyor (yeni nisan / darbe bekler; son toparlanmada yeni darbe kabul edilir).</summary>
        bool MeleeBusy { get { float t = clock - meleeStart; return t >= 0f && t < MeleeTotal(meleeKnife) - 0.08f; } }
        public bool IsMeleeing { get { return MeleeBusy; } }

        /// <summary>0 hazirlik .. 1 tam uzanmis .. 0 toparlanmis (sikma, sol el icin).</summary>
        static float MeleeLunge(float t, bool knife)
        {
            float w = knife ? KWind : MWind, l = knife ? KLunge : MLunge, h = knife ? KHold : MHold, r = knife ? KRecover : MRecover;
            if (t < w) return 0f;
            if (t < w + l) return Mathf.Clamp01((t - w) / l);
            if (t < w + l + h) return 1f;
            return 1f - Mathf.Clamp01((t - w - l - h) / r);
        }

        /// <summary>Darbe pozu: rest -> back (hazirlik) -> out (saplama, hizli) -> rest (toparlanma).</summary>
        HandKey MeleeKey(HandKey rest, HandKey back, HandKey outK, float t, bool knife)
        {
            float w = knife ? KWind : MWind, l = knife ? KLunge : MLunge, h = knife ? KHold : MHold, r = knife ? KRecover : MRecover;
            if (t < w) return HandKey.L(rest, back, Smooth(t / w));
            if (t < w + l)
            {
                float k = Mathf.Clamp01((t - w) / l);
                return HandKey.L(back, outK, 1f - (1f - k) * (1f - k) * (1f - k));
            }
            if (t < w + l + h)
            {
                // ete giris: hafif ileri itme
                var o = outK; o.Pos += outK.Aim.normalized * 0.015f * Mathf.Sin((t - w - l) / h * Mathf.PI);
                return o;
            }
            return HandKey.L(outK, rest, Smooth((t - w - l - h) / r));
        }

        /// <summary>Sol tik darbesi (girdi ya da test cagirir).</summary>
        public void TryMelee()
        {
            if (aiming || IsCutting || MeleeBusy || carryK > 0.05f) return;
            bool knife = KnifeOut;
            if (!knife && (knifeK > 0f || knifeTarget > 0f)) return;   // cekme / geri koyma suruyor
            if (!knife && clock < readyAt) return;                       // atistan sonra yeni mizrak gelmeden
            meleeKnife = knife;
            meleeStart = clock;
            meleeHitDone = false;
        }

        void UpdateMelee()
        {
            float t = clock - meleeStart;
            if (t < 0f || meleeHitDone) return;
            float w = meleeKnife ? KWind : MWind, l = meleeKnife ? KLunge : MLunge;
            if (t >= w && t - Time.deltaTime < w)
                PrimalSfx.Play2D(PrimalSfx.Id.Whoosh, meleeKnife ? 0.18f : 0.3f, meleeKnife ? 1.7f : 1.25f);
            if (t >= w + l * 0.7f)
            {
                meleeHitDone = true;
                MeleeHit(meleeKnife);
            }
        }

        void MeleeHit(bool knife)
        {
            if (cam == null) return;
            float range = knife ? KnifeRange : MeleeRange;
            Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            Vector3 dir = ray.direction;

            // engel (agac, kaya, zemin): hayvandan once ise darbe oraya gelir
            RaycastHit wall;
            int obstacleMask = PrimalLayers.SpearMask & ~PrimalLayers.PreyMask;
            bool hasWall = Physics.Raycast(ray, out wall, range, obstacleMask, QueryTriggerInteraction.Ignore);
            float maxD = hasWall ? wall.distance : range;

            // hayvan: affedici kalin isin, en yakin bolge
            PrimalHitZone best = null; RaycastHit bestHit = default(RaycastHit); float bestD = float.MaxValue;
            float radius = knife ? 0.16f : 0.22f;
            int n = Physics.SphereCastNonAlloc(ray.origin, radius, dir, meleeHits, maxD, PrimalLayers.PreyMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var h = meleeHits[i];
                if (h.collider == null || h.collider.transform.IsChildOf(transform)) continue;
                var z = h.collider.GetComponent<PrimalHitZone>();
                if (z == null || z.Owner == null) continue;
                float d = h.distance;
                if (d <= 0f)
                {
                    // isin baslangicta icinde: en yakin noktayi kullan
                    h.point = h.collider.ClosestPoint(ray.origin + dir * 0.3f);
                    h.normal = -dir;
                    d = Vector3.Distance(ray.origin, h.point);
                }
                // hayati bolge esitlikte onde
                d -= z.Multiplier > 1.01f ? 0.05f : 0f;
                if (d < bestD) { bestD = d; best = z; bestHit = h; }
            }

            if (best != null)
            {
                Vector3 p = bestHit.point;
                if (best.Armored && !best.Owner.IsDead && best.Deflects(dir, bestHit.normal))
                {
                    PrimalFx.Burst(p, bestHit.normal, new Color(1f, 0.9f, 0.55f), 6, 0.05f, 4f, 0.8f, 0.22f);
                    PrimalFx.Chunks(p, bestHit.normal, PrimalFx.Stone, 4, 0.04f, 3f, 0.7f, 0.5f);
                    PrimalSfx.Play(PrimalSfx.Id.Clink, p, 0.85f, Random.Range(1.0f, 1.2f));
                    PrimalHud.Label(p + Vector3.up * 0.35f, "ZIRH!", new Color(0.8f, 0.85f, 0.95f), 0.55f);
                    PrimalFeel.Shake(0.1f);
                    best.Owner.ArmorHit(transform);
                    return;
                }
                float frac = knife ? KnifeDamageFrac : MeleeDamageFrac;
                float dmg = PrimalSpear.DefaultDamage * frac * best.Multiplier * (best.Multiplier > 1.01f ? VitalBonus : 1f);
                var info = new HitInfo
                {
                    Damage = dmg, Point = p, Direction = dir, Impulse = knife ? 1.5f : 4f,
                    Zone = best, Attacker = transform
                };
                best.Owner.TakeHit(info);
                // saplama: kisa kan fiskirmasi + ete giris sesi (TakeHit kendi kan / sesini de calar)
                Vector3 back = -dir + Vector3.up * 0.25f;
                PrimalFx.Burst(p, back, PrimalFx.Blood, knife ? 5 : 8, knife ? 0.06f : 0.08f, 2.6f, 0.45f, 0.35f);
                PrimalFx.Chunks(p, back + Random.insideUnitSphere * 0.3f, PrimalFx.Blood, knife ? 5 : 9, 0.045f, 3.2f, 0.55f, 0.8f);
                PrimalSfx.Play(PrimalSfx.Id.Flesh, p, 0.75f, knife ? 1.35f : 0.8f);
                PrimalFeel.Shake(knife ? 0.06f : 0.12f);
                return;
            }
            if (hasWall)
            {
                bool ground = wall.collider.gameObject.layer == PrimalLayers.Ground;
                bool wood = !ground && wall.collider is CapsuleCollider;
                Color c = ground ? PrimalFx.Dust : (wood ? PrimalFx.Wood : PrimalFx.Stone);
                PrimalFx.Burst(wall.point + wall.normal * 0.04f, wall.normal - dir * 0.4f, c, 5, 0.12f, 1.8f, 0.7f, 0.45f);
                PrimalFx.Chunks(wall.point + wall.normal * 0.04f, Vector3.Reflect(dir, wall.normal) + wall.normal, c * 0.8f, 4, 0.05f, 2.5f, 0.6f, 0.7f);
                PrimalSfx.Play(wood ? PrimalSfx.Id.ThunkWood : (ground ? PrimalSfx.Id.ThunkGround : PrimalSfx.Id.Clink), wall.point, 0.5f, knife ? 1.4f : 1.1f);
                PrimalFeel.Shake(0.05f);
                PrimalPrey.Noise(wall.point, 8f, transform);
            }
        }
    }
}
