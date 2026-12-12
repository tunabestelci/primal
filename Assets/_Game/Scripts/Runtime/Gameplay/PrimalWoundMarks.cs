using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Saldiriya uyan yara desenleri. Her desen metre cinsinden elemanlardan kurulur (dis deligi, pence yarigi, boynuz deligi,
    /// topuz ezigi...); olculer hayvan modellerinden olculdu (dis/pence/boynuz adalari, round 14). Editor bunlari bir kez
    /// Resources/PrimalWoundMarks.asset doku dizisine pisirir (PrimalWoundMarksBake); shader yalnizca o dokuyu okur.
    /// Desen eksenleri: +v = saldirinin "yukarisi" (tirmik/cekme -v yonune iner), u = yana.
    /// Kanallar: R deri kesigi isaretli uzakligi (0.5 = kenar), G derinlik (hafif vurusta yalniz derin elemanlar deriyi acar),
    /// B ezik/morluk, A siyrik (yuzeysel surtme).
    /// </summary>
    public static class PrimalWoundMarks
    {
        public enum Mark
        {
            Spear, Knife, BiteTRex, BiteRaptor, BiteWolf, BiteSmilodon, BiteEntelodon, BiteCompy, BeakGastornis, BeakProto,
            ClawBear, ClawMegatherium, ClawRaptor, HornTriceratops, HornRhino, HornMammoth, HornSingle, SpikesStego, ClubAnkylo, ClubGlypto,
            Hoof, HoofCloven, Foot3, Count
        }

        /// <summary>R kanali bu kadar (desen yarisi biriminde) uzakligi kapsar. HLSL MARK_RANGE ile ayni.</summary>
        public const float Range = 0.16f;

        public enum Sh { Hole, Slash, Wedge, Dent, Scrape }
        public struct El { public Sh S; public Vector2 A, B; public float W, Bend, Depth; }
        public class Def
        {
            public float Half; public bool Blunt; public float MinSkin, MaxW;        // MinSkin: deriyi acmak icin gereken siddet
            public readonly List<El> E = new List<El>(); public readonly List<Vector4> Bruise = new List<Vector4>();      // x, y, r, siddet
            /// <summary>Kanin aktigi en derin 3 elemanin alt ucu (desen birimi) ve derinligi.</summary>
            public readonly List<Vector3> Src = new List<Vector3>();
        }

        static Def[] defs;
        public static Def Get(Mark m) { if (defs == null) BuildAll(); return defs[(int)m]; }

        /// <summary>Saldiran tur + oynatilan saldiri -> desen. style: PreySpecies.AttackStyle (0 bas, 1 isirik, 2 kuyruk, 3 on ayakla inis);
        /// pounce: atilma (Velociraptor: orak pence; kedi ve kurt agziyla yakalar).</summary>
        public static Mark For(string id, int style, bool pounce)
        {
            if (id.StartsWith("Species_")) id = id.Substring(8);              // asset adi: Species_TRex
            switch (id)
            {
                case "TRex": return Mark.BiteTRex;
                case "Velociraptor": return pounce ? Mark.ClawRaptor : Mark.BiteRaptor;
                case "DireWolf": return Mark.BiteWolf;
                case "Smilodon": return Mark.BiteSmilodon;
                case "Entelodon": return Mark.BiteEntelodon;
                case "Compsognathus": return Mark.BiteCompy;
                case "Gastornis": return Mark.BeakGastornis;
                case "Protoceratops": return Mark.BeakProto;
                case "CaveBear": return Mark.ClawBear;
                case "Megatherium": return Mark.ClawMegatherium;
                case "Triceratops": return Mark.HornTriceratops;
                case "WoollyRhino": return Mark.HornRhino;
                case "Mammoth": return Mark.HornMammoth;
                case "Stegosaurus": return Mark.SpikesStego;
                case "Ankylosaurus": return Mark.ClubAnkylo;
                case "Glyptodon": return Mark.ClubGlypto;
                case "Hipparion": return Mark.Hoof;
                case "Megaloceros": return Mark.HoofCloven;
                case "Parasaurolophus": return Mark.Foot3;
            }
            return style == 0 ? Mark.HornSingle : (style == 1 ? Mark.BiteWolf : (style == 2 ? Mark.ClubAnkylo : Mark.Foot3));
        }

        /// <summary>Saldirinin degdigi kemik adi oneki (konum icin).</summary>
        public static string ContactBone(Mark m)
        {
            switch (m)
            {
                case Mark.ClawBear: case Mark.ClawMegatherium: case Mark.Foot3: case Mark.Hoof: case Mark.HoofCloven: return "HoofF";
                case Mark.ClawRaptor: return "HoofB";
                case Mark.SpikesStego: case Mark.ClubAnkylo: case Mark.ClubGlypto: return "Tail";
            }
            return "Head";
        }

        // ---------------------------------------------------------------- tanimlar (metre, yetiskin hayvan)

        static void Add(Def d, Sh s, float ax, float ay, float bx, float by, float w, float depth, float bend = 0f)
        { d.E.Add(new El { S = s, A = new Vector2(ax, ay), B = new Vector2(bx, by), W = w, Depth = depth, Bend = bend }); }

        static float R(int i) { float x = Mathf.Sin(i * 12.9898f + 4.1f) * 43758.547f; return x - Mathf.Floor(x); }

        /// <summary>Karsilikli iki dis yayi. a: cene yari genisligi, b: yay derinligi, gap: yaylar arasi yari aciklik; canine: kopek disi carpani.</summary>
        static void Jaws(Def d, float a, float b, float gap, int nU, int nL, float tooth, float canine, Vector2 drag, float depth)
        {
            for (int j = 0; j < 2; j++)
            {
                int n = j == 0 ? nU : nL; float sg = j == 0 ? 1f : -1f, aa = j == 0 ? a : a * 0.88f;
                for (int i = 0; i < n; i++)
                {
                    float q = (i + 0.5f) / n, th = Mathf.Lerp(8f, 172f, q) * Mathf.Deg2Rad, r1 = R(i + j * 31 + nU * 7);
                    Vector2 p = new Vector2(Mathf.Cos(th) * aa, sg * (gap + Mathf.Sin(th) * b));
                    p += new Vector2(r1 - 0.5f, R(i * 3 + j) - 0.5f) * tooth * 0.5f;
                    float front = Mathf.Abs(q - 0.5f);                                  // 0 on dis, 0.5 arka
                    bool can = canine > 1.01f && Mathf.Abs(front - 0.2f) < 0.55f / n;
                    float w = tooth * (can ? canine : Mathf.Lerp(1f, 0.72f, front * 2f)) * Mathf.Lerp(0.85f, 1.12f, r1);
                    Vector2 inw = (new Vector2(0f, sg * gap * 0.4f) - p).normalized;
                    float dp = depth * (can ? 1f : Mathf.Lerp(0.82f, 0.5f, front * 2f)) * (j == 0 ? 1f : 0.9f);
                    Add(d, Sh.Hole, p.x, p.y, p.x + inw.x * w * 1.1f, p.y + inw.y * w * 1.1f, w, dp);
                    if (drag.sqrMagnitude > 0f) { float k = 0.55f + 0.6f * R(i * 5 + j); Add(d, Sh.Scrape, p.x, p.y, p.x + drag.x * k, p.y + drag.y * k, w * 0.75f, 0f, (r1 - 0.5f) * 0.01f); }
                }
                d.Bruise.Add(new Vector4(0f, sg * (gap + b * 0.5f), a * 1.0f, 0.45f));
            }
        }

        static void Crack(Def d, float x, float y, float ang, float len, float w, float depth, float bend)
        { float c = Mathf.Cos(ang * Mathf.Deg2Rad), s = Mathf.Sin(ang * Mathf.Deg2Rad); Add(d, Sh.Slash, x, y, x + c * len, y + s * len, w, depth, bend); }

        static void BuildAll()
        {
            var a = new Def[(int)Mark.Count];
            for (int i = 0; i < a.Length; i++) a[i] = new Def { MinSkin = 0.05f };
            Def d;
            // mizrak: tek yaprak bicimli delik (tas uc ~5 cm), uclarda kisa yirtik
            d = a[(int)Mark.Spear]; d.Half = 0.085f; Add(d, Sh.Slash, 0.004f, 0.052f, -0.003f, -0.052f, 0.019f, 1f, 0.004f); Add(d, Sh.Slash, -0.002f, -0.044f, 0.010f, -0.066f, 0.004f, 0.6f, 0f); d.Bruise.Add(new Vector4(0, 0, 0.06f, 0.5f));
            // bicak: kisa, dar yarik
            d = a[(int)Mark.Knife]; d.Half = 0.055f; Add(d, Sh.Slash, 0f, 0.034f, 0.003f, -0.034f, 0.0062f, 1f, 0.003f); d.Bruise.Add(new Vector4(0, 0, 0.03f, 0.25f));

            // T-Rex: modelde ust 8 + alt 7 dis (yan basina), aralik 17 cm, dis 8 cm, cene yarisi 47 cm -> az, iri, seyrek, derin
            d = a[(int)Mark.BiteTRex]; d.Half = 0.62f; Jaws(d, 0.45f, 0.30f, 0.15f, 7, 6, 0.046f, 1f, new Vector2(0.01f, -0.09f), 1f);
            // Velociraptor: 4 dis / yan, aralik 2.7 cm, cene yarisi 3 cm (okunsun diye x1.6); cekip yirtar
            d = a[(int)Mark.BiteRaptor]; d.Half = 0.115f; Jaws(d, 0.056f, 0.052f, 0.012f, 9, 8, 0.0058f, 1f, new Vector2(0.022f, -0.058f), 0.95f);
            // DireWolf: kopek disleri +-2 cm (x1.6), sik kucuk kesiciler, surukleme
            d = a[(int)Mark.BiteWolf]; d.Half = 0.12f; Jaws(d, 0.056f, 0.044f, 0.020f, 8, 6, 0.0058f, 2.0f, new Vector2(-0.026f, -0.060f), 0.95f);
            // Smilodon: iki kilic dis (+-6 cm arayla, kesit 3 x 6 cm), altta kucuk kopekler
            d = a[(int)Mark.BiteSmilodon]; d.Half = 0.155f;
            for (int s = -1; s <= 1; s += 2)
            {
                Add(d, Sh.Hole, s * 0.062f, 0.062f, s * 0.060f, 0.026f, 0.0185f, 1f);
                Add(d, Sh.Scrape, s * 0.060f, 0.03f, s * 0.054f, -0.055f, 0.012f, 0f);
                Add(d, Sh.Hole, s * 0.033f, -0.062f, s * 0.033f, -0.053f, 0.0085f, 0.62f);
                for (int i = 0; i < 3; i++) Add(d, Sh.Hole, s * (0.008f + 0.013f * i), 0.079f - 0.004f * i, s * (0.008f + 0.013f * i), 0.074f - 0.004f * i, 0.0045f, 0.42f);
                for (int i = 0; i < 2; i++) Add(d, Sh.Hole, s * (0.007f + 0.011f * i), -0.074f, s * (0.007f + 0.011f * i), -0.070f, 0.0042f, 0.36f);
            }
            d.Bruise.Add(new Vector4(0f, 0.05f, 0.085f, 0.45f)); d.Bruise.Add(new Vector4(0f, -0.06f, 0.05f, 0.4f));
            // Entelodon: 4 kalin tus (ust +-6, alt +-5 cm), genis on kesiciler, yanlarda ezen az disleri
            d = a[(int)Mark.BiteEntelodon]; d.Half = 0.15f;
            for (int s = -1; s <= 1; s += 2)
            {
                Add(d, Sh.Hole, s * 0.066f, 0.060f, s * 0.062f, 0.046f, 0.0155f, 1f); Add(d, Sh.Hole, s * 0.052f, -0.060f, s * 0.050f, -0.048f, 0.0140f, 0.92f);
                Add(d, Sh.Hole, s * 0.014f, 0.083f, s * 0.014f, 0.077f, 0.0085f, 0.62f); Add(d, Sh.Hole, s * 0.037f, 0.077f, s * 0.036f, 0.071f, 0.0080f, 0.55f);
                Add(d, Sh.Hole, s * 0.013f, -0.078f, s * 0.013f, -0.073f, 0.0075f, 0.5f);
                Add(d, Sh.Scrape, s * 0.064f, 0.05f, s * 0.05f, -0.02f, 0.010f, 0f);
                Add(d, Sh.Dent, s * 0.085f, 0.028f, s * 0.090f, -0.030f, 0.016f, 0f);
                d.Bruise.Add(new Vector4(s * 0.07f, 0f, 0.06f, 0.6f));
            }
            // Compsognathus: igne gibi minik dis yaylari
            d = a[(int)Mark.BiteCompy]; d.Half = 0.052f; Jaws(d, 0.025f, 0.022f, 0.006f, 8, 7, 0.0027f, 1f, new Vector2(0.004f, -0.016f), 0.95f);
            // Gastornis: disi yok; agir gaga kama gibi ezer ve koparir
            d = a[(int)Mark.BeakGastornis]; d.Half = 0.165f;
            Add(d, Sh.Wedge, 0f, 0.085f, 0.006f, -0.040f, 0.034f, 1f, 0.006f); Add(d, Sh.Slash, -0.052f, -0.072f, 0.052f, -0.072f, 0.0095f, 0.66f, 0.022f);
            Add(d, Sh.Slash, 0.050f, 0.088f, 0.026f, -0.010f, 0.0065f, 0.5f, 0.012f); Add(d, Sh.Slash, -0.050f, 0.088f, -0.026f, -0.010f, 0.0065f, 0.5f, -0.012f);
            d.Bruise.Add(new Vector4(0f, 0.02f, 0.115f, 0.85f)); d.Bruise.Add(new Vector4(0f, -0.07f, 0.06f, 0.6f));
            // Protoceratops: papagan gagasi: karsilikli iki hilal, ezik
            d = a[(int)Mark.BeakProto]; d.Half = 0.085f;
            Add(d, Sh.Slash, -0.034f, 0.020f, 0.034f, 0.020f, 0.0075f, 0.95f, 0.020f); Add(d, Sh.Slash, 0.028f, -0.022f, -0.028f, -0.022f, 0.0065f, 0.75f, 0.015f);
            d.Bruise.Add(new Vector4(0f, 0f, 0.055f, 0.8f));

            // CaveBear: 5 pence, pati acilinca aralik ~5 cm; genis, kavisli kosut tirmik
            d = a[(int)Mark.ClawBear]; d.Half = 0.235f;
            for (int i = 0; i < 5; i++)
            {
                float x = (i - 2) * 0.052f, l = 0.175f - 0.028f * Mathf.Abs(i - 1.7f), m = 1f - 0.1f * Mathf.Abs(i - 1.7f);
                Add(d, Sh.Slash, x * 0.85f, 0.15f + l * 0.3f - Mathf.Abs(i - 2) * 0.02f, x * 1.08f + 0.02f, -l - 0.01f * R(i), 0.0115f * m, 1f - 0.17f * Mathf.Abs(i - 1.7f), 0.028f);
            }
            d.Bruise.Add(new Vector4(0f, 0.04f, 0.17f, 0.35f));
            // Megatherium: 3 dev pence (20 cm), aralik ~11 cm, cok genis ve derin
            d = a[(int)Mark.ClawMegatherium]; d.Half = 0.36f;
            for (int i = 0; i < 3; i++) Add(d, Sh.Slash, (i - 1) * 0.105f, 0.27f - 0.03f * Mathf.Abs(i - 1), (i - 1) * 0.128f + 0.03f, -0.27f + 0.05f * Mathf.Abs(i - 1), 0.027f - 0.004f * Mathf.Abs(i - 1), 1f - 0.14f * Mathf.Abs(i - 1), 0.045f);
            d.Bruise.Add(new Vector4(0f, 0f, 0.25f, 0.4f));
            // Velociraptor atilmasi: bir derin orak yarigi + iki hafif parmak izi
            d = a[(int)Mark.ClawRaptor]; d.Half = 0.165f;
            Add(d, Sh.Slash, 0.018f, 0.130f, -0.004f, -0.128f, 0.0150f, 1f, 0.046f); Add(d, Sh.Slash, -0.036f, 0.085f, -0.050f, -0.070f, 0.0046f, 0.5f, 0.022f); Add(d, Sh.Slash, -0.066f, 0.060f, -0.078f, -0.050f, 0.0040f, 0.42f, 0.016f);
            d.Bruise.Add(new Vector4(0f, 0f, 0.07f, 0.25f));

            // Triceratops: iki kas boynuzu (66 cm arayla, kok 18 cm cap), altta burun boynuzu; yukari kancalar
            d = a[(int)Mark.HornTriceratops]; d.Half = 0.50f;
            for (int s = -1; s <= 1; s += 2) { Add(d, Sh.Hole, s * 0.31f, 0.02f, s * 0.31f, 0.055f, 0.058f, 1f); Add(d, Sh.Slash, s * 0.31f, 0.05f, s * 0.335f, 0.26f, 0.024f, 0.8f, s * 0.015f); d.Bruise.Add(new Vector4(s * 0.31f, 0.04f, 0.15f, 0.7f)); }
            Add(d, Sh.Hole, 0f, -0.27f, 0f, -0.25f, 0.045f, 0.66f); d.Bruise.Add(new Vector4(0f, -0.26f, 0.13f, 0.7f));
            // WoollyRhino: tek iri on boynuz deligi + yirtik, arkadaki kisa boynuzun ezigi
            d = a[(int)Mark.HornRhino]; d.Half = 0.36f;
            Add(d, Sh.Hole, 0f, 0.02f, 0.004f, 0.07f, 0.060f, 1f); Add(d, Sh.Slash, 0.004f, 0.07f, 0.03f, 0.29f, 0.026f, 0.82f, 0.02f); Add(d, Sh.Slash, -0.01f, -0.02f, -0.05f, -0.11f, 0.010f, 0.5f, 0.01f);
            Add(d, Sh.Dent, 0f, -0.22f, 0f, -0.20f, 0.05f, 0f); d.Bruise.Add(new Vector4(0f, 0.05f, 0.17f, 0.75f)); d.Bruise.Add(new Vector4(0f, -0.21f, 0.10f, 0.8f));
            // Mammoth: iki dis ucu, genis aralik, disa dogru yirtik
            d = a[(int)Mark.HornMammoth]; d.Half = 0.60f;
            for (int s = -1; s <= 1; s += 2) { Add(d, Sh.Hole, s * 0.38f, -0.03f, s * 0.385f, 0.01f, 0.062f, 1f); Add(d, Sh.Slash, s * 0.385f, 0.01f, s * 0.46f, 0.23f, 0.026f, 0.8f, s * -0.03f); d.Bruise.Add(new Vector4(s * 0.38f, 0f, 0.17f, 0.75f)); }
            d = a[(int)Mark.HornSingle]; d.Half = 0.24f;
            Add(d, Sh.Hole, 0f, -0.04f, 0f, -0.005f, 0.048f, 1f); Add(d, Sh.Slash, 0f, 0f, 0.025f, 0.18f, 0.020f, 0.8f, 0.014f); d.Bruise.Add(new Vector4(0f, 0f, 0.14f, 0.7f));
            // Stegosaurus: kuyruk dikenleri 56 cm arayla; yana savrulan yirtik
            d = a[(int)Mark.SpikesStego]; d.Half = 0.50f;
            for (int s = -1; s <= 1; s += 2)
            {
                Add(d, Sh.Hole, -0.05f, s * 0.26f, -0.02f, s * 0.26f, 0.046f, 1f); Add(d, Sh.Slash, -0.02f, s * 0.26f, 0.20f, s * 0.25f, 0.020f, 0.76f, 0.012f);
                Add(d, Sh.Hole, -0.27f, s * 0.22f, -0.25f, s * 0.22f, 0.030f, 0.55f); d.Bruise.Add(new Vector4(-0.04f, s * 0.26f, 0.12f, 0.5f));
            }
            // Ankylosaurus topuzu: genis ezik; agir vurusta deri yildiz gibi catlar (kesik yok)
            d = a[(int)Mark.ClubAnkylo]; d.Half = 0.38f; d.Blunt = true; d.MinSkin = 0.4f;
            d.Bruise.Add(new Vector4(-0.10f, 0.02f, 0.23f, 1f)); d.Bruise.Add(new Vector4(0.12f, -0.01f, 0.21f, 1f));
            Crack(d, -0.07f, 0.01f, 12f, 0.17f, 0.0125f, 0.95f, 0.02f); Crack(d, -0.06f, 0.01f, 78f, 0.10f, 0.009f, 0.75f, -0.012f); Crack(d, -0.06f, 0.0f, 205f, 0.12f, 0.010f, 0.8f, 0.016f); Crack(d, 0.05f, 0.03f, -62f, 0.12f, 0.009f, 0.7f, 0.012f); Crack(d, 0.07f, 0.035f, 48f, 0.08f, 0.007f, 0.58f, 0.01f);
            // Glyptodon: 20 cm yaricapli halkada 8 kut diken: cember dizili ezik noktalar
            d = a[(int)Mark.ClubGlypto]; d.Half = 0.34f; d.Blunt = true; d.MinSkin = 0.4f;
            for (int i = 0; i < 8; i++) { float t = (i * 45f + 10f) * Mathf.Deg2Rad, x = Mathf.Cos(t) * 0.20f, y = Mathf.Sin(t) * 0.20f; Add(d, Sh.Dent, x, y, x * 1.05f, y * 1.05f, 0.030f, 0f); d.Bruise.Add(new Vector4(x, y, 0.065f, 1f)); if (i % 2 == 0) Crack(d, x - 0.025f, y, 20f + i * 37f, 0.05f, 0.0085f, 0.62f + 0.06f * i, 0.006f); }
            d.Bruise.Add(new Vector4(0f, 0f, 0.24f, 0.45f));
            // toynak: at (U), catal, uc parmak -> yalniz ezik
            d = a[(int)Mark.Hoof]; d.Half = 0.115f; d.Blunt = true; d.MinSkin = 0.7f;
            for (int i = 0; i < 9; i++) { float t = (-35f + i * 250f / 8f) * Mathf.Deg2Rad; float x = Mathf.Cos(t) * 0.052f, y = Mathf.Sin(t) * 0.058f; Add(d, Sh.Dent, x, y, x, y, 0.0125f, 0f); d.Bruise.Add(new Vector4(x, y, 0.024f, 0.95f)); }
            Crack(d, -0.035f, 0.052f, -8f, 0.07f, 0.0045f, 0.7f, 0.012f); d.Bruise.Add(new Vector4(0f, 0f, 0.085f, 0.4f));
            d = a[(int)Mark.HoofCloven]; d.Half = 0.115f; d.Blunt = true; d.MinSkin = 0.7f;
            for (int s = -1; s <= 1; s += 2) { Add(d, Sh.Dent, s * 0.030f, -0.045f, s * 0.020f, 0.045f, 0.019f, 0f); d.Bruise.Add(new Vector4(s * 0.028f, -0.02f, 0.034f, 1f)); d.Bruise.Add(new Vector4(s * 0.022f, 0.03f, 0.028f, 1f)); }
            Crack(d, -0.03f, 0.062f, 5f, 0.06f, 0.0045f, 0.7f, 0.01f);
            d = a[(int)Mark.Foot3]; d.Half = 0.34f; d.Blunt = true; d.MinSkin = 0.75f;
            for (int i = -1; i <= 1; i++) { Add(d, Sh.Dent, i * 0.09f, 0.02f, i * 0.15f, 0.20f - 0.05f * Mathf.Abs(i), 0.045f, 0f); d.Bruise.Add(new Vector4(i * 0.13f, 0.12f - 0.03f * Mathf.Abs(i), 0.085f, 1f)); }
            d.Bruise.Add(new Vector4(0f, -0.09f, 0.14f, 1f));

            foreach (var f in a) Sources(f);
            defs = a;
        }

        static void Sources(Def d)
        {
            var used = new bool[d.E.Count]; foreach (var e in d.E) if (e.S != Sh.Dent && e.S != Sh.Scrape) d.MaxW = Mathf.Max(d.MaxW, e.W);
            for (int n = 0; n < 3; n++)
            {
                int b = -1; float bs = 0f;
                for (int i = 0; i < d.E.Count; i++)
                {
                    var e = d.E[i]; if (used[i] || e.S == Sh.Dent || e.S == Sh.Scrape) continue;
                    Vector2 lo = e.A.y < e.B.y ? e.A : e.B; bool near = false;
                    foreach (var o in d.Src) if (Mathf.Abs(o.x - lo.x / d.Half) < 0.14f) near = true;      // ayni sutundan iki akinti cikmasin
                    float s = e.Depth * e.W / d.Half * (near ? 0.2f : 1f);
                    if (s > bs) { bs = s; b = i; }
                }
                if (b < 0) return;
                used[b] = true; var q = d.E[b]; Vector2 l = q.A.y < q.B.y ? q.A : q.B;
                if (q.S == Sh.Hole) l.y -= q.W * 0.5f;
                d.Src.Add(new Vector3(l.x / d.Half, l.y / d.Half, q.Depth));
            }
        }

        // ---------------------------------------------------------------- pisirme

        static float VN(float x, float y) { return Mathf.PerlinNoise(x + 100f, y + 100f) - 0.5f; }

        /// <summary>Deseni N x N piksele cizer (editor pisirmesi).</summary>
        public static void Raster(Mark mk, Color32[] px, int N)
        {
            var d = Get(mk); float H = d.Half, rng = Range * H;
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    var p = new Vector2(((x + 0.5f) / N * 2f - 1f) * H, ((y + 0.5f) / N * 2f - 1f) * H);
                    float sd = -1e3f, dep = 0f, best = -1e3f, br = 0f, sc = 0f;
                    for (int i = 0; i < d.E.Count; i++)
                    {
                        var e = d.E[i];
                        Vector2 ab = e.B - e.A; float L = Mathf.Max(1e-5f, ab.magnitude); Vector2 u = L > 1e-4f ? ab / L : Vector2.up, v = new Vector2(-u.y, u.x);
                        Vector2 q = p - e.A; float al = Vector2.Dot(q, u), t = Mathf.Clamp01(al / L), pe = Vector2.Dot(q, v) - e.Bend * 4f * t * (1f - t);
                        // yirtik kenar: elemana gore olcekli puruz
                        float nz = VN(p.x / e.W * 0.9f + i * 7f, p.y / e.W * 0.9f) * 0.55f + VN(p.x / e.W * 2.3f, p.y / e.W * 2.3f + i * 3f) * 0.25f;
                        float w, over = Mathf.Max(0f, Mathf.Max(-al, al - L)), s;
                        switch (e.S)
                        {
                            case Sh.Slash: w = e.W * Mathf.Pow(Mathf.Max(0f, Mathf.Sin(Mathf.PI * Mathf.Pow(t, 0.8f))), 0.75f); s = over > 0f ? -Mathf.Sqrt(over * over + pe * pe) : w - Mathf.Abs(pe); s += nz * e.W * 0.35f * Mathf.Min(1f, w / e.W + 0.1f); break;
                            case Sh.Wedge: w = e.W * Mathf.Pow(1f - t, 0.8f); s = over > 0f ? (al < 0f ? Mathf.Min(al + e.W * 0.15f, w - Mathf.Abs(pe)) : -Mathf.Sqrt(over * over + pe * pe)) : w - Mathf.Abs(pe); s += nz * e.W * 0.3f; break;
                            default: s = e.W - Mathf.Sqrt(over * over + pe * pe) + nz * e.W * 0.3f; break;
                        }
                        if (e.S == Sh.Scrape)
                        {
                            float k = Mathf.Clamp01(s / e.W + 0.15f) * Mathf.Clamp01((1f - t) * 1.6f) * (over > 0f && al > L ? 0f : 1f);
                            k *= 0.55f + 0.9f * Mathf.Clamp01(0.5f + VN(pe / e.W * 5f, i * 5f + t * 1.5f) * 2f);                 // ince cizgi cizgi surtme
                            sc = Mathf.Max(sc, Mathf.Clamp01(k)); continue;
                        }
                        if (e.S == Sh.Dent) { br = Mathf.Max(br, Mathf.Clamp01(0.6f + 0.4f * s / e.W) * (s > -e.W ? 1f : 0f) * Mathf.Clamp01(1f + s / e.W)); continue; }
                        if (s > sd) sd = s;
                        float g = s / e.W; if (g > best) { best = g; dep = e.Depth; }
                        br = Mathf.Max(br, 0.55f * e.Depth * Mathf.Exp(Mathf.Min(0f, s) / (e.W * 1.4f)));
                    }
                    foreach (var b in d.Bruise)
                    {
                        float r = (new Vector2(p.x - b.x, p.y - b.y).magnitude + VN(p.x / b.z * 1.3f, p.y / b.z * 1.3f) * b.z * 0.5f) / b.z;
                        float k = Mathf.Clamp01((1f - r) * 1.7f); k = k * k * (3f - 2f * k); br = Mathf.Max(br, k * b.w * (0.8f + 0.4f * VN(p.x / b.z * 4f, p.y / b.z * 4f)));
                    }
                    float edge = Mathf.Clamp01((1f - Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.y)) / H) * 12f);           // doku kenarinda sifira iner
                    px[y * N + x] = new Color32((byte)(255f * Mathf.Clamp01(0.5f + 0.5f * Mathf.Min(sd, rng) / rng) * (sd > -rng ? 1f : 0f)), (byte)(255f * Mathf.Clamp01(dep)), (byte)(255f * Mathf.Clamp01(br) * edge), (byte)(255f * sc * edge));
                }
        }
    }
}
