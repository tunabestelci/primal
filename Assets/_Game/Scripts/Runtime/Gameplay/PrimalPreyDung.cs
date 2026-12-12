using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Hayvanin duzenli diski birakmasi (PrimalPrey'in parcasi; RoutineTick'ten ~3 Hz cagrilir).
    ///  Bagirsak dolulugu ekoloji saatiyle (oyun saati) dolar: otcullar gunde ~4, yirticilar ~1.5 kez.
    ///  Etkinlige gore hiz: otlarken / su icerken / yururken (patikalar) daha sik, uyurken neredeyse hic; korkup kacinca birakir;
    ///  yattigi yerden (yatak / dinlenme) kalkarken sik sik birakir. Yirtici yedikten sonra sindirince birakir.
    /// </summary>
    public partial class PrimalPrey
    {
        float dungGut = -1f, dungDigest;
        bool dungWasLying;

        void DungTick(float dt)
        {
            if (IsDead || Species == null || dt <= 0f) return;
            if (dungGut < 0f) dungGut = Random.value * 0.9f;   // ilk cagri: herkes farkli dolulukta baslar
            float hours = dt / Mathf.Max(60f, PrimalEcology.DayLength) * 24f;
            bool hunter = Species.Hunts;
            float k;
            switch (state)
            {
                case State.Graze: k = 1.5f; break;
                case State.Drink: k = 2.2f; break;          // su basinda
                case State.Walk: case State.Travel: k = 1.25f; break;   // yollarda / patikalarda
                case State.Rest: k = 0.45f; break;
                case State.Sleep: k = 0.08f; break;
                case State.Feed: k = 0.2f; dungDigest = Mathf.Min(1.2f, dungDigest + hours * 0.9f); break;   // yerken bagirsak sonra dolar
                case State.Flee: k = 2f; break;
                default: k = 0.8f; break;
            }
            // yirtici: yedigini sindirdikce
            if (dungDigest > 0f && state != State.Feed)
            {
                float d = Mathf.Min(dungDigest, hours * 0.35f);
                dungDigest -= d; dungGut += d;
            }
            dungGut += hours * PrimalDung.DropsPerDay(Species) / 24f * k;

            bool lyingNow = state == State.Rest || state == State.Sleep;
            bool rose = dungWasLying && !lyingNow && state != State.Flee;
            dungWasLying = lyingNow;
            // yatak yerinden kalkinca (sabah) cogu hayvan hemen birakir
            if ((rose && dungGut > 0.45f) || dungGut >= 1f)
            {
                dungGut = Random.Range(-0.15f, 0.12f);
                if (dungGut < 0f) dungGut = 0.001f;
                Vector3 back = transform.position - transform.forward * bodyR * 0.85f;
                PrimalDung.Drop(Species, scale, back, transform.eulerAngles.y);
            }
        }
    }
}
