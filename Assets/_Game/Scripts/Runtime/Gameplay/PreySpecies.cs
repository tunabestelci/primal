using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>Gunluk etkinlik duzeni.</summary>
    public enum PrimalDiel { Auto, Diurnal, Nocturnal, Crepuscular, Cathemeral }

    public enum PreyTemper
    {
        Skittish,   // her seyden urker, hemen kacar (Hipparion)
        Wary,       // once dikkat kesilir, sonra kacar (Megaloceros)
        Defensive,  // vurulunca saldirir, sonra kacar (Entelodon, Triceratops)
        Aggressive  // gorunce saldirir (Smilodon, Dev Kurt, T-Rex)
    }

    /// <summary>
    /// Bir av turunun tum ayarlari. Kademe arttikca: daha nadir, daha dayanikli, daha zeki, daha pahali.
    /// </summary>
    [CreateAssetMenu(menuName = "Primal/Av Turu", fileName = "Species_")]
    public class PreySpecies : ScriptableObject
    {
        [Header("Kimlik")]
        public string DisplayName = "Hipparion";
        [TextArea] public string Description;
        [Range(1, 5)] public int Tier = 1;
        [Tooltip("Sunakta satilinca kazanilan para (kabuk)")]
        public int Value = 15;
        [Tooltip("Les agirligi (kg). Bir Neandertal 500 kg surukleyebilir; agir avlara birden cok oyuncu gerekir.")]
        public float WeightKg = 120f;
        public GameObject Prefab;

        [Header("Dunya")]
        [Tooltip("Dogma agirligi: yuksek = yaygin, dusuk = nadir")]
        public float Rarity = 1f;
        public Vector2Int HerdSize = new Vector2Int(4, 7);
        [Tooltip("Adada hep yasayan suru sayisi (yalnizlar icin birey sayisi). 0 = Rarity'ye gore pay.")]
        public int Herds = 0;
        public Vector2 ScaleRange = new Vector2(0.92f, 1.08f);
        [Tooltip("Turun yasadigi biyomlar; buradan pek cikmaz. Bos = her yer.")]
        public PrimalBiome[] HomeBiomes;
        [Tooltip("Surunun yurdu (dogdugu nokta) etrafinda dolastigi yaricap (m). 0 = govde boyuna gore otomatik.")]
        public float HomeRadius = 0f;

        [Header("Gunluk duzen")]
        [Tooltip("Su icmeye gitme araligi (sn): surunun nehre iki gidisi arasi")]
        public Vector2 DrinkInterval = new Vector2(240f, 420f);
        [Tooltip("Kiyida su icme suresi (sn)")]
        public Vector2 DrinkTime = new Vector2(10f, 18f);
        [Tooltip("Yolculukta tek sira (buyukler) ya da gevsek grup (kucukler)")]
        public bool SingleFile = true;
        [Tooltip("Gunluk duzen: gunduzcu / gececi / alacakaranlikci / her saat (Auto: PrimalEcology tablosu)")]
        public PrimalDiel Diel = PrimalDiel.Auto;
        [Tooltip("Dinlenirken / uyurken yere yatma olasiligi (-1: govde boyuna gore otomatik)")]
        public float LieDownChance = -1f;

        [Header("Ekoloji: av ve kavga")]
        [Tooltip("Etcil: baska turleri avlar")]
        public bool Hunts;
        [Tooltip("Avlayabilecegi hayvan agirligi araligi (kg)")]
        public Vector2 PreyWeight = new Vector2(2f, 600f);
        [Tooltip("Iki av arasi (sn): karni acikinca yeniden avlanir")]
        public Vector2 HuntInterval = new Vector2(80f, 170f);
        [Tooltip("Rakip (buyuk/savasan) hayvanlarla bolge kavgasina girme egilimi 0..1")]
        [Range(0, 1)] public float Territorial = 0f;

        [Header("Dayaniklilik")]
        public float MaxHealth = 60f;
        [Tooltip("Kafa vurusunda carpani (oyunda bu deger gecerli; prefab bolgesindeki eski carpan yerine)")]
        public float HeadMultiplier = 2.2f;
        [Tooltip("Kalin deri / kurk: her mizrak darbesinden dusulen sabit hasar (tas uclu mizrak)")]
        public float Hide = 0f;
        [Tooltip("Tek darbenin alabilecegi en fazla can orani (0 = sinir yok). Devler tek mizrakla olmez.")]
        [Range(0, 1)] public float MaxHitFrac = 0f;

        [Header("Hareket")]
        public float WalkSpeed = 1.4f;
        public float RunSpeed = 11f;
        public float WalkStride = 1.1f;
        public float RunStride = 3.2f;
        public float TurnSpeedRun = 260f;

        [Header("Algi")]
        public PreyTemper Temper = PreyTemper.Skittish;
        [Tooltip("Gorus mesafesi (m)")]
        public float SightRange = 34f;
        [Tooltip("Gorus acisi (derece, toplam). Otcullar yanlara bakar: genis.")]
        public float SightAngle = 250f;
        [Tooltip("Normal yurume sesini duyma mesafesi; kosarken 2 kat, comelince 0.35 kat")]
        public float HearingRange = 16f;
        [Tooltip("Koku alma mesafesi (m, tam ruzgar altinda; ruzgar ustunde ~%12). 0 = otomatik (yirtici 55, otcul 35)")]
        public float SmellRange = 0f;
        [Tooltip("Farkindalik bu degere ulasinca kacar")]
        public float AwarenessToFlee = 1f;
        [Tooltip("Farkindalik dolma hizi carpani (zeki turler yuksek)")]
        public float Alertness = 1f;
        [Tooltip("Kacisin suresi (sn)")]
        public Vector2 FleeTime = new Vector2(7f, 11f);

        [Header("Savas (Defensive / Aggressive)")]
        [Tooltip("Oyuncuya vurdugu hasar (oyuncu cani 100)")]
        public float AttackDamage = 0f;
        [Tooltip("Saldiri menzili (m, olcekten bagimsiz govde onunden)")]
        public float AttackRange = 1.6f;
        public float AttackCooldown = 1.6f;
        [Tooltip("Vurustan once hazirlik (sn): oyuncu gorup kacabilsin. 0 = govdeye gore otomatik")]
        public float AttackWindup = 0f;
        [Tooltip("Vurusun oyuncuyu firlatma gucu")]
        public float Knockback = 6f;
        [Tooltip("Hucum hizi carpani (kosu hizina gore)")]
        public float ChargeSpeedMul = 0.9f;
        [Tooltip("Hucum suresi (sn): sonra vazgecer")]
        public Vector2 ChargeTime = new Vector2(6f, 10f);
        [Tooltip("Saldirgan turler bu mesafede oyuncuya yonelir")]
        public float AggroRange = 30f;
        [Tooltip("Cani bu oranin altina dusunce kacar (0 = asla)")]
        [Range(0, 1)] public float FleeHealth = 0.3f;
        [Tooltip("Saldiri bicimi: 0 kafa/boynuz darbesi, 1 isirik, 2 kuyruk savurma, 3 ezme")]
        public int AttackStyle = 0;
        [Tooltip("Sesin perdesi (buyuk hayvan = kalin)")]
        public float VoicePitch = 1f;
        public bool Roars;

        [Header("Iz")]
        [Tooltip("Ayak izi bicimi: 0 toynak, 1 pence, 2 uc parmak, 3 yuvarlak dev ayak")]
        public int TrackKind = 0;
        [Tooltip("Ayak izi boyu carpani (govde boyuna gore)")]
        public float TrackSize = 1f;
    }
}
