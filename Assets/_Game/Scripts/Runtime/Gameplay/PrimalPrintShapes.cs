using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Primal.Gameplay
{
    /// <summary>Ayak izi bicimi (tur basina). Auto = tur adindan bulunur.</summary>
    public enum PrimalPrint : byte
    {
        Auto = 0, Hipparion, Megaloceros, Entelodon, Mammoth, WoollyRhino, CaveBear, DireWolf, Smilodon, Megatherium,
        Glyptodon, TRex, Velociraptor, Compsognathus, Gastornis, Parasaurolophus, Triceratops, Protoceratops, Ankylosaurus, Stegosaurus
    }

    /// <summary>
    /// Ayak izi atlasi: her tur icin on + arka ayak izi ve 8 kan lekesi, mesafe alani (SDF) ilkelleriyle
    /// prosedurel olarak uretilir. Saf C# (UnityEngine yok): oyunda calisma aninda, disarida onizleme icin derlenebilir.
    /// Hucre koordinati [-1,1]: +y = ayak ucu (ileri), +x = SAG ayagin dis yani. Sol ayak gosterilirken aynalanir.
    /// Kanallar (iz): R,G = normal xy (0.5 taban), B = yukseklik (0.5 zemin, alti cukur, ustu kabarik kenar), A = etki maskesi.
    /// Kanallar (kan): R,G = normal xy, B = kalinlik, A = kaplama.
    /// </summary>
    public static class PrimalPrintShapes
    {
        public const int Cols = 8, Rows = 6;
        public const int SpeciesCount = 19;
        public const int BloodCell0 = 38, BloodVariants = 8;
        /// <summary>Iz seklinin hucre icindeki yari boyu: quad kenari = iz boyu / Extent.</summary>
        public const float Extent = 0.8f;
        public const int BloodDrop = 0, BloodCluster = 1, BloodTear = 2, BloodSplat = 3, BloodSmear = 4, BloodPool = 5, BloodDrips = 6, BloodSpray = 7;

        public static int Cell(PrimalPrint p, bool front)
        {
            int i = (int)p - 1;
            if (i < 0 || i >= SpeciesCount) i = 0;
            return i * 2 + (front ? 0 : 1);
        }

        public static int BloodCell(int variant) { return BloodCell0 + Math.Max(0, Math.Min(BloodVariants - 1, variant)); }

        public static PrimalPrint FromName(string name)
        {
            if (string.IsNullOrEmpty(name)) return PrimalPrint.Hipparion;
            string n = name.Replace("Species_", "");
            for (int i = 1; i <= SpeciesCount; i++)
            {
                var p = (PrimalPrint)i;
                if (n.IndexOf(p.ToString(), StringComparison.OrdinalIgnoreCase) >= 0) return p;
            }
            return PrimalPrint.Hipparion;
        }

        /// <summary>Olcek 1'deki iz boyu (m, ileri eksende).</summary>
        public static float DefaultLength(PrimalPrint p, bool front)
        {
            switch (p)
            {
                case PrimalPrint.Hipparion: return front ? 0.13f : 0.12f;
                case PrimalPrint.Megaloceros: return front ? 0.15f : 0.14f;
                case PrimalPrint.Entelodon: return front ? 0.16f : 0.15f;
                case PrimalPrint.Mammoth: return front ? 0.58f : 0.56f;
                case PrimalPrint.WoollyRhino: return front ? 0.33f : 0.31f;
                case PrimalPrint.CaveBear: return front ? 0.27f : 0.36f;
                case PrimalPrint.DireWolf: return front ? 0.15f : 0.135f;
                case PrimalPrint.Smilodon: return front ? 0.19f : 0.17f;
                case PrimalPrint.Megatherium: return front ? 0.48f : 0.70f;
                case PrimalPrint.Glyptodon: return front ? 0.30f : 0.34f;
                case PrimalPrint.TRex: return 0.86f;
                case PrimalPrint.Velociraptor: return 0.16f;
                case PrimalPrint.Compsognathus: return 0.085f;
                case PrimalPrint.Gastornis: return 0.30f;
                case PrimalPrint.Parasaurolophus: return front ? 0.26f : 0.62f;
                case PrimalPrint.Triceratops: return front ? 0.50f : 0.66f;
                case PrimalPrint.Protoceratops: return front ? 0.12f : 0.16f;
                case PrimalPrint.Ankylosaurus: return front ? 0.40f : 0.50f;
                case PrimalPrint.Stegosaurus: return front ? 0.38f : 0.60f;
            }
            return 0.2f;
        }

        /// <summary>Ayak ucunun disa donuklugu (derece).</summary>
        public static float ToeOut(PrimalPrint p, bool front)
        {
            switch (p)
            {
                case PrimalPrint.CaveBear: return front ? 14f : 6f;
                case PrimalPrint.Megatherium: return front ? 25f : 12f;
                case PrimalPrint.Mammoth: return 4f;
                case PrimalPrint.Triceratops: case PrimalPrint.Protoceratops: return front ? 22f : 6f;
                case PrimalPrint.Ankylosaurus: case PrimalPrint.Stegosaurus: case PrimalPrint.Glyptodon: return front ? 16f : 6f;
                case PrimalPrint.Parasaurolophus: return front ? 10f : 4f;
                case PrimalPrint.TRex: case PrimalPrint.Gastornis: case PrimalPrint.Velociraptor: case PrimalPrint.Compsognathus: return -6f;  // teropod: hafif ice
            }
            return 3f;
        }

        // ================================================================ ilkeller

        struct Prim
        {
            public byte T;          // 0 uneven capsule, 1 elips
            public float Ax, Ay, Bx, By, Ra, Rb, Cs, Sn;
            public float D, Soft;
            public bool Sub;
        }

        sealed class Shape
        {
            public readonly List<Prim> P = new List<Prim>();
            public float Rim = 0.32f, RimW = 0.05f, Cracks, CrackScale = 5f, Edge = 0.022f, Floor = 0.25f, Blend = 0.045f;
            public bool Blood;

            public Shape Toe(float ax, float ay, float bx, float by, float ra, float rb, float d = 1f, float soft = 0.07f)
            {
                P.Add(new Prim { T = 0, Ax = ax, Ay = ay, Bx = bx, By = by, Ra = ra, Rb = rb, D = d, Soft = soft });
                return this;
            }
            public Shape Dot(float x, float y, float r, float d = 1f, float soft = 0.06f) { return Toe(x, y, x, y, r, r, d, soft); }
            public Shape Ell(float x, float y, float rx, float ry, float ang = 0f, float d = 1f, float soft = 0.08f)
            {
                double a = ang * Math.PI / 180.0;
                P.Add(new Prim { T = 1, Ax = x, Ay = y, Ra = rx, Rb = ry, Cs = (float)Math.Cos(a), Sn = (float)Math.Sin(a), D = d, Soft = soft });
                return this;
            }
            public Shape SubEll(float x, float y, float rx, float ry, float amount, float ang = 0f, float soft = 0.08f)
            {
                Ell(x, y, rx, ry, ang, amount, soft);
                var p = P[P.Count - 1]; p.Sub = true; P[P.Count - 1] = p;
                return this;
            }
            public Shape SubToe(float ax, float ay, float bx, float by, float ra, float rb, float amount, float soft = 0.07f)
            {
                Toe(ax, ay, bx, by, ra, rb, amount, soft);
                var p = P[P.Count - 1]; p.Sub = true; P[P.Count - 1] = p;
                return this;
            }
            /// <summary>Tirnak: (x,y)'den ang yonune (0 = ileri, + = dis yan) len boyunca incelen derin cizik.</summary>
            public Shape Claw(float x, float y, float ang, float len, float w, float d = 1.25f)
            {
                double a = ang * Math.PI / 180.0;
                return Toe(x, y, x + (float)Math.Sin(a) * len, y + (float)Math.Cos(a) * len, w, w * 0.25f, d, 0.035f);
            }
            /// <summary>Merkez (cx,cy) etrafinda yay uzerine dizilmis parmaklar (aci 0 = ileri).</summary>
            public Shape ToeArc(float cx, float cy, float r0, float r1, float[] angs, float ra, float rb, float d = 1f, float clawLen = 0f, float clawW = 0f)
            {
                foreach (float ang in angs)
                {
                    double a = ang * Math.PI / 180.0;
                    float sx = (float)Math.Sin(a), cy2 = (float)Math.Cos(a);
                    Toe(cx + sx * r0, cy + cy2 * r0, cx + sx * r1, cy + cy2 * r1, ra, rb, d);
                    if (clawLen > 0f) Claw(cx + sx * (r1 + rb * 0.6f), cy + cy2 * (r1 + rb * 0.6f), ang, clawLen, clawW);
                }
                return this;
            }
        }

        // ================================================================ tasarimlar (SAG ayak, +y ileri, +x dis)

        static Shape Design(int cell)
        {
            if (cell >= BloodCell0) return BloodDesign(cell - BloodCell0);
            var p = (PrimalPrint)(cell / 2 + 1);
            bool f = cell % 2 == 0;
            var s = new Shape();
            switch (p)
            {
                case PrimalPrint.Hipparion:
                {
                    // tek toynak: derin duvar halkasi, sig taban, V bicimli ok (frog), arkada iki topuk; yanlarda kucuk yan parmak izleri
                    float rx = f ? 0.6f : 0.52f, ry = f ? 0.66f : 0.7f;
                    s.Ell(0f, 0.08f, rx, ry, 0f, 1.05f, 0.06f);
                    s.SubEll(0f, 0.02f, rx - 0.13f, ry - 0.15f, 0.38f);
                    s.SubToe(0f, -0.62f, 0f, 0.12f, 0.2f, 0.035f, 0.55f, 0.06f);
                    s.SubEll(0f, -0.62f, 0.12f, 0.1f, 1f, 0f, 0.05f);
                    s.Dot(-0.5f, -0.72f, 0.075f, 0.55f).Dot(0.5f, -0.72f, 0.075f, 0.55f);
                    s.Rim = 0.36f;
                    break;
                }
                case PrimalPrint.Megaloceros:
                {
                    // catal geyik toynagi: uclari sivri iki yarim, aralarinda ince bosluk; arkada mahmuz (dewclaw) izleri
                    float tip = f ? 0.12f : 0.085f;
                    s.Toe(-0.22f, -0.38f, -tip, 0.72f, 0.24f, 0.055f, 1f, 0.06f);
                    s.Toe(0.23f, -0.38f, tip + 0.01f, 0.72f, 0.25f, 0.055f, 1f, 0.06f);
                    s.SubEll(-0.2f, -0.3f, 0.11f, 0.18f, 0.3f).SubEll(0.21f, -0.3f, 0.11f, 0.18f, 0.3f);
                    s.SubToe(0f, -0.55f, 0f, 0.7f, 0.03f, 0.03f, 1f, 0.04f);
                    float dw = f ? 0.7f : 0.45f;
                    s.Toe(-0.3f, -0.76f, -0.34f, -0.84f, 0.07f, 0.055f, dw).Toe(0.31f, -0.76f, 0.35f, -0.84f, 0.07f, 0.055f, dw);
                    s.Blend = 0.02f;
                    break;
                }
                case PrimalPrint.Entelodon:
                {
                    // domuz toynagi: kut, yuvarlak ve disa acilan iki yarim + belirgin arka mahmuzlar
                    // (geyikten farki: uclar sivri degil kut ve yuvarlak, one dogru V bicimli acilir, iki yarim arasi genis)
                    float spread = f ? 0.42f : 0.37f;
                    s.Toe(-0.17f, -0.3f, -spread, 0.38f, 0.22f, 0.18f, 1f, 0.06f);
                    s.Toe(0.17f, -0.3f, spread, 0.38f, 0.23f, 0.185f, 1f, 0.06f);
                    s.SubToe(0f, -0.42f, 0f, 0.75f, 0.03f, 0.2f, 1f, 0.05f);
                    s.Dot(-0.44f, -0.68f, 0.11f, 0.8f).Dot(0.46f, -0.68f, 0.11f, 0.8f);
                    s.Blend = 0.02f;
                    break;
                }
                case PrimalPrint.Mammoth:
                {
                    // fil ayagi: yuvarlak (on) / oval (arka) sig cukur, egimli yumusak duvar, tabanda iri ve seyrek
                    // deri catlagi agi (zeminde ince kabarik cizgiler), on kenarda hilal bicimli tirnak izleri (on 5, arka 4)
                    float rx = f ? 0.64f : 0.52f, ry = f ? 0.62f : 0.7f, cy = f ? -0.04f : -0.06f;
                    s.Ell(0f, cy, rx, ry, 0f, 0.86f, 0.17f);
                    // agirlik topukta: arka yari biraz daha derin; ortada hafif kabarik taban
                    s.Ell(0f, cy - ry * 0.3f, rx * 0.72f, ry * 0.5f, 0f, 0.98f, 0.3f);
                    s.SubEll(0f, cy + ry * 0.05f, rx * 0.5f, ry * 0.45f, 0.14f, 0f, 0.35f);
                    float[] na = f ? new[] { -62f, -31f, 0f, 31f, 62f } : new[] { -44f, -15f, 15f, 44f };
                    foreach (float a in na)
                    {
                        double r = a * Math.PI / 180.0;
                        float sx = (float)Math.Sin(r), cs = (float)Math.Cos(r);
                        float nx = sx * rx * 0.93f, ny = cy + cs * ry * 0.93f;
                        float w = (f ? 0.14f : 0.125f) * (1f - Math.Abs(a) / 260f);
                        // tirnak: dis kenara tasan derin hilal (kenari tirtikli gosterir)
                        s.Ell(nx, ny, w, w * 0.72f, a, 0.92f, 0.1f);
                    }
                    s.Cracks = 1f; s.CrackScale = f ? 4.4f : 4.8f;
                    s.Rim = 0.3f; s.RimW = 0.085f; s.Floor = 0.14f; s.Blend = 0.06f;
                    break;
                }
                case PrimalPrint.WoollyRhino:
                {
                    // gergedan: kalp bicimli genis taban + onde uc kalin parmak (ortasi buyuk)
                    float k = f ? 1.06f : 1f;
                    s.Ell(0f, -0.28f * k, 0.52f * k, 0.42f * k, 0f, 0.92f);
                    s.SubEll(0f, -0.74f * k, 0.13f, 0.13f, 0.9f, 0f, 0.07f);
                    s.Ell(0f, 0.48f * k, 0.27f * k, 0.25f * k, 0f, 1.05f);
                    s.Ell(-0.5f * k, 0.16f * k, 0.2f * k, 0.25f * k, -28f, 1.02f);
                    s.Ell(0.5f * k, 0.16f * k, 0.21f * k, 0.25f * k, 28f, 1.02f);
                    s.Blend = 0.03f;
                    break;
                }
                case PrimalPrint.CaveBear:
                {
                    if (!f)
                    {
                        // arka: insan ayagina benzer uzun taban (tabanbasar), bes parmak, kisa tirnaklar; ic parmak en kucuk
                        s.Toe(0.04f, -0.6f, 0.03f, 0.08f, 0.2f, 0.34f, 0.95f);
                        float[] xs = { -0.33f, -0.15f, 0.04f, 0.22f, 0.38f };
                        float[] ys = { 0.42f, 0.55f, 0.6f, 0.56f, 0.44f };
                        float[] rs = { 0.08f, 0.095f, 0.105f, 0.105f, 0.1f };
                        for (int i = 0; i < 5; i++)
                        {
                            s.Ell(xs[i], ys[i], rs[i], rs[i] * 1.15f, xs[i] * 30f, 1f);
                            s.Claw(xs[i] + xs[i] * 0.1f, ys[i] + rs[i] * 1.2f, xs[i] * 40f, 0.11f, 0.035f);
                        }
                    }
                    else
                    {
                        // on: genis enine fasulye taban, arkada kucuk bilek yastigi, uzun tirnaklar
                        s.Toe(-0.36f, -0.02f, 0.38f, 0.04f, 0.2f, 0.22f, 0.95f);
                        s.SubEll(0f, -0.3f, 0.3f, 0.12f, 0.6f);
                        s.Dot(0.3f, -0.48f, 0.09f, 0.65f);
                        float[] xs = { -0.4f, -0.2f, 0.02f, 0.24f, 0.44f };
                        float[] ys = { 0.3f, 0.4f, 0.44f, 0.41f, 0.3f };
                        float[] rs = { 0.08f, 0.09f, 0.1f, 0.1f, 0.095f };
                        for (int i = 0; i < 5; i++)
                        {
                            s.Ell(xs[i], ys[i], rs[i], rs[i] * 1.1f, xs[i] * 30f, 1f);
                            s.Claw(xs[i] * 1.05f, ys[i] + rs[i] * 1.1f, xs[i] * 45f, 0.24f, 0.04f);
                        }
                    }
                    s.Blend = 0.03f;
                    break;
                }
                case PrimalPrint.DireWolf:
                {
                    // kopek pencesi: ucgen (uc loblu) ana yastik, dort oval parmak, onde tirnak noktalari
                    float k = f ? 1.08f : 0.94f;
                    s.Ell(0f, -0.3f, 0.32f * k, 0.24f, 0f, 1f);
                    s.Dot(-0.19f * k, -0.42f, 0.14f).Dot(0.19f * k, -0.42f, 0.14f).Dot(0f, -0.48f, 0.13f);
                    s.SubEll(0f, -0.05f, 0.1f, 0.08f, 0.5f);
                    s.Ell(-0.15f * k, 0.32f, 0.125f, 0.17f, -6f, 1f).Ell(0.15f * k, 0.32f, 0.125f, 0.17f, 6f, 1f);
                    s.Ell(-0.4f * k, 0.04f, 0.115f, 0.155f, -24f, 1f).Ell(0.4f * k, 0.04f, 0.115f, 0.155f, 24f, 1f);
                    s.Claw(-0.17f * k, 0.52f, -4f, 0.14f, 0.04f).Claw(0.17f * k, 0.52f, 4f, 0.14f, 0.04f);
                    s.Claw(-0.47f * k, 0.22f, -24f, 0.12f, 0.037f).Claw(0.47f * k, 0.22f, 24f, 0.12f, 0.037f);
                    s.Blend = 0.02f;
                    break;
                }
                case PrimalPrint.Smilodon:
                {
                    // kedi pencesi: genis, arkasi uc loblu ana yastik; asimetrik dort yuvarlak parmak; tirnak yok
                    float k = f ? 1.08f : 0.95f;
                    s.Ell(0f, -0.26f, 0.42f * k, 0.27f, 0f, 1f);
                    s.Dot(-0.25f * k, -0.44f, 0.16f).Dot(0f, -0.5f, 0.17f).Dot(0.25f * k, -0.44f, 0.16f);
                    s.SubEll(0f, -0.02f, 0.1f, 0.07f, 0.5f);
                    s.Ell(-0.44f * k, 0.14f, 0.13f, 0.16f, -20f, 1f);
                    s.Ell(-0.15f * k, 0.48f, 0.145f, 0.175f, -5f, 1f);
                    s.Ell(0.16f * k, 0.43f, 0.145f, 0.17f, 6f, 1f);
                    s.Ell(0.45f * k, 0.12f, 0.13f, 0.16f, 22f, 1f);
                    s.Blend = 0.02f;
                    break;
                }
                case PrimalPrint.Megatherium:
                {
                    if (!f)
                    {
                        // dev tembel hayvan arka: ayagin dis yani uzerinde yurur -> dis kenarda uzun muz bicimli iz, icte sig taban, onde kivrik pence suruntusu
                        s.Toe(0.36f, -0.74f, 0.44f, -0.1f, 0.16f, 0.2f, 1f);
                        s.Toe(0.44f, -0.1f, 0.28f, 0.42f, 0.2f, 0.15f, 1f);
                        s.Ell(0.05f, -0.15f, 0.3f, 0.5f, 6f, 0.3f, 0.12f);
                        s.Toe(0.12f, 0.42f, -0.1f, 0.78f, 0.065f, 0.02f, 1.2f, 0.035f);
                        s.Toe(-0.05f, 0.28f, -0.32f, 0.58f, 0.055f, 0.018f, 1.15f, 0.035f);
                    }
                    else
                    {
                        // on: parmak eklemleri (bogum) uzerinde yurur; icte geriye dogru suruklenen uzun pence izleri
                        s.Ell(0.2f, 0.12f, 0.36f, 0.27f, -28f, 0.95f);
                        s.Toe(-0.12f, 0.36f, -0.36f, -0.74f, 0.06f, 0.02f, 1.15f, 0.035f);
                        s.Toe(-0.08f, 0.12f, -0.2f, -0.78f, 0.07f, 0.02f, 1.2f, 0.035f);
                        s.Toe(0.0f, -0.1f, -0.03f, -0.72f, 0.055f, 0.018f, 1.1f, 0.035f);
                    }
                    s.Blend = 0.03f;
                    break;
                }
                case PrimalPrint.Glyptodon:
                {
                    if (!f)
                    {
                        // arka: yuvarlak taban + toynak benzeri bes kut tirnak
                        s.Ell(0f, -0.2f, 0.5f, 0.5f, 0f, 0.92f);
                        s.ToeArc(0f, -0.15f, 0.45f, 0.58f, new[] { -72f, -36f, 0f, 36f, 72f }, 0.15f, 0.13f, 1.08f);
                    }
                    else
                    {
                        // on: daha dar taban, dort uzun pence
                        s.Ell(0f, -0.28f, 0.4f, 0.42f, 0f, 0.92f);
                        s.ToeArc(0f, -0.25f, 0.4f, 0.66f, new[] { -40f, -13f, 13f, 40f }, 0.11f, 0.06f, 1.1f, 0.1f, 0.04f);
                    }
                    s.Blend = 0.04f;
                    break;
                }
                case PrimalPrint.TRex:
                {
                    // dev teropod: kalin uc parmak (ortasi en uzun), parmak yastiklari, sivri pence uclari, iri topuk
                    s.Ell(0.02f, -0.42f, 0.26f, 0.3f, 0f, 0.95f);
                    s.Toe(0f, -0.25f, 0.02f, 0.6f, 0.2f, 0.115f, 1f);
                    s.Toe(-0.08f, -0.28f, -0.46f, 0.34f, 0.17f, 0.1f, 1f);
                    s.Toe(0.08f, -0.3f, 0.5f, 0.3f, 0.17f, 0.1f, 1f);
                    s.Dot(0.01f, 0.08f, 0.15f, 1.12f).Dot(0.02f, 0.36f, 0.13f, 1.12f);
                    s.Dot(-0.27f, 0.04f, 0.13f, 1.1f).Dot(0.29f, 0.0f, 0.13f, 1.1f);
                    s.Claw(0.02f, 0.66f, 2f, 0.15f, 0.09f, 1.25f);
                    s.Claw(-0.5f, 0.4f, -34f, 0.13f, 0.08f, 1.25f);
                    s.Claw(0.54f, 0.36f, 38f, 0.13f, 0.08f, 1.25f);
                    s.Rim = 0.4f; s.RimW = 0.065f;
                    break;
                }
                case PrimalPrint.Velociraptor:
                {
                    // iki parmakli iz: orak pencesi (II. parmak) havada, yalnizca kucuk bir yastigi gorunur
                    s.Ell(0.06f, -0.45f, 0.17f, 0.22f, 0f, 0.95f);
                    s.Toe(0.0f, -0.32f, -0.04f, 0.58f, 0.14f, 0.08f, 1f);
                    s.Toe(0.1f, -0.34f, 0.34f, 0.44f, 0.13f, 0.075f, 1f);
                    s.Dot(-0.02f, 0.12f, 0.11f, 1.1f).Dot(0.23f, 0.08f, 0.1f, 1.1f);
                    s.Dot(-0.2f, -0.18f, 0.09f, 0.6f);
                    s.Claw(-0.04f, 0.63f, -3f, 0.12f, 0.06f).Claw(0.37f, 0.48f, 20f, 0.11f, 0.055f);
                    break;
                }
                case PrimalPrint.Compsognathus:
                {
                    // kucuk, ince, genis acili uc parmak; ince sivri tirnaklar
                    s.Dot(0f, -0.48f, 0.1f, 0.85f);
                    s.Toe(0f, -0.42f, 0f, 0.58f, 0.075f, 0.045f, 1f, 0.05f);
                    s.Toe(-0.03f, -0.44f, -0.44f, 0.3f, 0.065f, 0.04f, 1f, 0.05f);
                    s.Toe(0.03f, -0.44f, 0.46f, 0.26f, 0.065f, 0.04f, 1f, 0.05f);
                    s.Claw(0f, 0.6f, 0f, 0.14f, 0.04f).Claw(-0.46f, 0.33f, -32f, 0.12f, 0.035f).Claw(0.48f, 0.29f, 34f, 0.12f, 0.035f);
                    s.Rim = 0.26f;
                    break;
                }
                case PrimalPrint.Gastornis:
                {
                    // dev kus: etli kalin parmaklar (bogumlu), genis aci, kisa kut tirnaklar, arkada kucuk arka parmak
                    s.Ell(0f, -0.36f, 0.2f, 0.2f, 0f, 0.95f);
                    s.Toe(0f, -0.3f, 0f, 0.5f, 0.16f, 0.12f, 1f);
                    s.Toe(-0.05f, -0.32f, -0.52f, 0.24f, 0.15f, 0.11f, 1f);
                    s.Toe(0.05f, -0.32f, 0.54f, 0.2f, 0.15f, 0.11f, 1f);
                    s.Dot(0f, 0.02f, 0.14f, 1.12f).Dot(0f, 0.3f, 0.13f, 1.12f);
                    s.Dot(-0.27f, -0.05f, 0.13f, 1.1f).Dot(-0.43f, 0.12f, 0.12f, 1.1f);
                    s.Dot(0.29f, -0.07f, 0.13f, 1.1f).Dot(0.45f, 0.09f, 0.12f, 1.1f);
                    s.Claw(0f, 0.6f, 0f, 0.1f, 0.08f).Claw(-0.6f, 0.31f, -48f, 0.09f, 0.075f).Claw(0.62f, 0.27f, 50f, 0.09f, 0.075f);
                    s.Toe(-0.06f, -0.52f, -0.16f, -0.78f, 0.065f, 0.04f, 0.6f, 0.05f);
                    break;
                }
                case PrimalPrint.Parasaurolophus:
                {
                    if (!f)
                    {
                        // arka: genis, kisa, kut (toynak benzeri) uc parmak, yuvarlak topuk
                        s.Ell(0f, -0.32f, 0.4f, 0.36f, 0f, 0.92f);
                        s.Toe(0f, -0.12f, 0f, 0.52f, 0.22f, 0.21f, 1f);
                        s.Toe(-0.1f, -0.16f, -0.5f, 0.26f, 0.2f, 0.18f, 1f);
                        s.Toe(0.1f, -0.16f, 0.52f, 0.24f, 0.2f, 0.18f, 1f);
                        s.Rim = 0.38f;
                    }
                    else
                    {
                        // on (el): kucuk hilal, onde uc minik cikinti
                        s.Ell(0f, 0.08f, 0.62f, 0.3f, 0f, 1f, 0.07f);
                        s.SubEll(0f, -0.2f, 0.44f, 0.26f, 1f, 0f, 0.07f);
                        s.Dot(-0.32f, 0.36f, 0.11f, 1.05f).Dot(0f, 0.42f, 0.11f, 1.05f).Dot(0.32f, 0.36f, 0.11f, 1.05f);
                    }
                    s.Blend = 0.05f;
                    break;
                }
                case PrimalPrint.Triceratops:
                {
                    if (!f)
                    {
                        // arka: dort kisa kut (toynak benzeri) parmak, ic parmak kucuk
                        s.Ell(0f, -0.26f, 0.46f, 0.44f, 0f, 0.92f);
                        s.Toe(-0.24f, 0.0f, -0.44f, 0.36f, 0.12f, 0.11f, 1.05f);
                        s.Toe(-0.08f, 0.05f, -0.15f, 0.58f, 0.15f, 0.14f, 1.05f);
                        s.Toe(0.1f, 0.05f, 0.17f, 0.58f, 0.15f, 0.14f, 1.05f);
                        s.Toe(0.26f, 0.0f, 0.48f, 0.34f, 0.14f, 0.13f, 1.05f);
                    }
                    else
                    {
                        // on (el): genis at nali bicimi, onde bes kut cikinti
                        s.Ell(0f, 0f, 0.72f, 0.52f, 0f, 1f, 0.07f);
                        s.SubEll(0f, -0.3f, 0.46f, 0.36f, 0.85f);
                        s.ToeArc(0f, -0.04f, 0.56f, 0.6f, new[] { -70f, -35f, 0f, 35f, 70f }, 0.12f, 0.11f, 1.08f);
                    }
                    break;
                }
                case PrimalPrint.Protoceratops:
                {
                    if (!f)
                    {
                        // arka: dort uzunca parmak, tirnak benzeri uclar
                        s.Ell(0f, -0.36f, 0.32f, 0.33f, 0f, 0.92f);
                        s.ToeArc(0f, -0.22f, 0.28f, 0.62f, new[] { -42f, -14f, 14f, 42f }, 0.11f, 0.06f, 1.05f, 0.11f, 0.04f);
                    }
                    else
                    {
                        // on: kucuk yuvarlak el, bes kisa parmak
                        s.Ell(0f, -0.15f, 0.42f, 0.34f, 0f, 0.95f);
                        s.ToeArc(0f, -0.1f, 0.36f, 0.56f, new[] { -64f, -32f, 0f, 32f, 64f }, 0.1f, 0.07f, 1.05f, 0.07f, 0.03f);
                    }
                    break;
                }
                case PrimalPrint.Ankylosaurus:
                {
                    if (!f)
                    {
                        // arka: genis yuvarlak taban + uc kisa kalin parmak
                        s.Ell(0f, -0.22f, 0.55f, 0.46f, 0f, 0.92f);
                        s.ToeArc(0f, -0.12f, 0.42f, 0.58f, new[] { -40f, 0f, 40f }, 0.18f, 0.16f, 1.06f);
                    }
                    else
                    {
                        // on: genis hilal taban + bes kisa cikinti
                        s.Ell(0f, -0.08f, 0.62f, 0.4f, 0f, 0.95f);
                        s.SubEll(0f, -0.42f, 0.36f, 0.2f, 0.7f);
                        s.ToeArc(0f, -0.1f, 0.48f, 0.56f, new[] { -66f, -33f, 0f, 33f, 66f }, 0.12f, 0.11f, 1.06f);
                    }
                    break;
                }
                case PrimalPrint.Stegosaurus:
                {
                    if (!f)
                    {
                        // arka: dar topuktan genis one ucgen taban + uc kisa kut parmak
                        s.Toe(0f, -0.6f, 0f, 0.05f, 0.2f, 0.42f, 0.92f);
                        s.ToeArc(0f, 0.0f, 0.44f, 0.6f, new[] { -34f, 0f, 34f }, 0.16f, 0.15f, 1.06f);
                    }
                    else
                    {
                        // on: sutun bicimli at nali (sauropod benzeri), bes minik cikinti
                        s.Ell(0f, 0f, 0.62f, 0.52f, 0f, 1f, 0.07f);
                        s.SubEll(0f, -0.34f, 0.36f, 0.28f, 0.9f);
                        s.ToeArc(0f, 0f, 0.5f, 0.55f, new[] { -64f, -32f, 0f, 32f, 64f }, 0.1f, 0.09f, 1.08f);
                    }
                    break;
                }
            }
            return s;
        }

        static void Nail(Shape s, float cx, float cy, float r, float ang, float w, float h)
        {
            double a = ang * Math.PI / 180.0;
            float x = cx + (float)Math.Sin(a) * r, y = cy + (float)Math.Cos(a) * r;
            s.Ell(x, y, w, h, ang, 1.22f, 0.04f);
        }

        static Shape BloodDesign(int v)
        {
            var s = new Shape { Blood = true, Blend = 0.03f, Edge = 0.02f };
            var rng = new Random(1000 + v * 77);
            Func<float, float, float> R = (a, b) => a + (float)rng.NextDouble() * (b - a);
            switch (v)
            {
                case BloodDrop:
                    s.Dot(0f, 0f, 0.26f, 1f, 0.12f);
                    for (int i = 0; i < 11; i++)
                    {
                        float a = i / 11f * 6.283f + R(-0.2f, 0.2f);
                        float r0 = 0.22f, r1 = R(0.32f, 0.46f);
                        s.Toe((float)Math.Sin(a) * r0, (float)Math.Cos(a) * r0, (float)Math.Sin(a) * r1, (float)Math.Cos(a) * r1, 0.05f, 0.018f, 0.6f, 0.04f);
                    }
                    for (int i = 0; i < 4; i++) { float a = R(0f, 6.283f), r = R(0.5f, 0.72f); s.Dot((float)Math.Sin(a) * r, (float)Math.Cos(a) * r, R(0.025f, 0.05f), 0.6f, 0.03f); }
                    break;
                case BloodCluster:
                    for (int i = 0; i < 6; i++) { float a = R(0f, 6.283f), r = R(0f, 0.5f); s.Dot((float)Math.Sin(a) * r, (float)Math.Cos(a) * r, R(0.07f, 0.17f), R(0.7f, 1f), 0.08f); }
                    for (int i = 0; i < 10; i++) { float a = R(0f, 6.283f), r = R(0.3f, 0.78f); s.Dot((float)Math.Sin(a) * r, (float)Math.Cos(a) * r, R(0.02f, 0.045f), 0.6f, 0.03f); }
                    break;
                case BloodTear:
                    // hareket halindeki damla: kuyruk gidis yonunde (+y)
                    s.Toe(0f, -0.4f, 0f, 0.3f, 0.24f, 0.04f, 1f, 0.1f);
                    s.Toe(0f, 0.3f, 0.02f, 0.62f, 0.035f, 0.012f, 0.6f, 0.03f);
                    for (int i = 0; i < 5; i++) s.Dot(R(-0.12f, 0.12f), R(0.5f, 0.8f), R(0.02f, 0.045f), 0.6f, 0.03f);
                    break;
                case BloodSplat:
                    s.Dot(0f, 0f, 0.36f, 1f, 0.15f);
                    for (int i = 0; i < 7; i++) { float a = R(0f, 6.283f), r = R(0.18f, 0.3f); s.Dot((float)Math.Sin(a) * r, (float)Math.Cos(a) * r, R(0.12f, 0.2f), R(0.6f, 0.9f), 0.1f); }
                    for (int i = 0; i < 16; i++)
                    {
                        float a = R(0f, 6.283f), r0 = 0.34f, r1 = R(0.45f, 0.7f);
                        s.Toe((float)Math.Sin(a) * r0, (float)Math.Cos(a) * r0, (float)Math.Sin(a) * r1, (float)Math.Cos(a) * r1, 0.05f, 0.015f, 0.5f, 0.04f);
                    }
                    for (int i = 0; i < 14; i++) { float a = R(0f, 6.283f), r = R(0.55f, 0.85f); s.Dot((float)Math.Sin(a) * r, (float)Math.Cos(a) * r, R(0.015f, 0.05f), 0.55f, 0.03f); }
                    break;
                case BloodSmear:
                    // kayma / ani durus: gidis yonunde uzun suruntu, cizgili
                    s.Toe(0f, -0.78f, 0.04f, 0.66f, 0.12f, 0.24f, 0.75f, 0.14f);
                    for (int i = 0; i < 5; i++) { float x = R(-0.18f, 0.18f); s.Toe(x, R(-0.7f, -0.3f), x * 1.2f, R(0.4f, 0.7f), 0.03f, 0.04f, 0.5f, 0.05f); }
                    s.Dot(0.04f, 0.66f, 0.26f, 1f, 0.12f);
                    break;
                case BloodPool:
                    for (int i = 0; i < 9; i++) { float a = R(0f, 6.283f), r = R(0f, 0.32f); s.Dot((float)Math.Sin(a) * r, (float)Math.Cos(a) * r, R(0.22f, 0.36f), 1f, 0.2f); }
                    s.Blend = 0.12f;
                    break;
                case BloodDrips:
                    for (int i = 0; i < 7; i++) s.Dot(R(-0.1f, 0.1f), -0.72f + i * 0.24f + R(-0.05f, 0.05f), R(0.05f, 0.11f), R(0.7f, 1f), 0.06f);
                    break;
                case BloodSpray:
                    for (int i = 0; i < 46; i++)
                    {
                        float a = R(-0.6f, 0.6f), r = R(-0.6f, 0.85f);
                        s.Dot((float)Math.Sin(a) * Math.Abs(r) * 0.8f, r, R(0.012f, 0.05f) * (1.2f - Math.Abs(r) * 0.4f), R(0.5f, 0.9f), 0.025f);
                    }
                    break;
            }
            return s;
        }

        // ================================================================ uretim

        /// <summary>Atlas uretir (RGBA32, satir 0 = alt). cellPx: hucre basina piksel.</summary>
        public static byte[] Build(int cellPx, out int width, out int height)
        {
            int w = Cols * cellPx, h = Rows * cellPx;
            width = w; height = h;
            var data = new byte[w * h * 4];
            int cells = BloodCell0 + BloodVariants;
            Parallel.For(0, cells, c => BuildCell(c, cellPx, data, w));
            return data;
        }

        static void BuildCell(int c, int px, byte[] data, int stride)
        {
            var s = Design(c);
            int seed = c * 31 + 7;
            int n = px + 2;
            var H = new float[n * n];
            var A = new float[n * n];
            float inv = 2f / px;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x - 1 + 0.5f) * inv - 1f, v = (y - 1 + 0.5f) * inv - 1f;
                    float hh, cov;
                    if (s.Blood) EvalBlood(s, u, v, seed, out hh, out cov);
                    else Eval(s, u, v, seed, out hh, out cov);
                    // hucre kenarinda sifira in (mip tasmasina karsi)
                    float edge = S01((1f - Math.Max(Math.Abs(u), Math.Abs(v))) / 0.1f);
                    H[y * n + x] = hh * edge;
                    A[y * n + x] = cov * edge;
                }
            int col = c % Cols, row = c / Cols;
            float ns = s.Blood ? 0.035f : 0.075f;    // egim gucu
            float g = 1f / (2f * inv);
            for (int y = 0; y < px; y++)
                for (int x = 0; x < px; x++)
                {
                    int i = (y + 1) * n + (x + 1);
                    float dx = (H[i + 1] - H[i - 1]) * g * ns;
                    float dy = (H[i + n] - H[i - n]) * g * ns;
                    float nx = -dx, ny = -dy, nz = 1f;
                    float l = (float)Math.Sqrt(nx * nx + ny * ny + nz * nz);
                    nx /= l; ny /= l;
                    float b = s.Blood ? H[i] * 0.85f : 0.5f + H[i] * 0.38f;
                    int o = (((row * px + y) * stride) + col * px + x) * 4;
                    data[o] = B(nx * 0.5f + 0.5f);
                    data[o + 1] = B(ny * 0.5f + 0.5f);
                    data[o + 2] = B(b);
                    data[o + 3] = B(A[i]);
                }
        }

        static void Eval(Shape s, float x, float y, int seed, out float h, out float cov)
        {
            float en = (Fbm(x * 9f, y * 9f, seed) - 0.5f) * s.Edge * 2f;
            float su = 10f, dep = 0f;
            for (int k = 0; k < s.P.Count; k++)
            {
                var p = s.P[k];
                if (p.Sub) continue;
                float d = Sd(ref p, x, y) + en;
                su = Smin(su, d, s.Blend);
                float w = p.D * S01(-d / p.Soft);
                if (w > dep) dep = w;
            }
            for (int k = 0; k < s.P.Count; k++)
            {
                var p = s.P[k];
                if (!p.Sub) continue;
                float d = Sd(ref p, x, y) + en * 0.5f;
                dep *= 1f - p.D * S01(-d / p.Soft);
            }
            // taban dokusu: topraktaki ufak engebeler
            float fl = Fbm(x * 13f + 3.1f, y * 13f + 7.7f, seed + 1);
            dep *= 1f - s.Floor * 0.5f + s.Floor * fl;
            if (s.Cracks > 0f)
            {
                // fil tabanindaki deri catlaklari zeminde ince kabarik ag olarak cikar: iri seyrek ana ag + daha ince ikincil ag,
                // ikisi de duvara yaklasinca soner (yalnizca duz tabanda okunur)
                float k = s.CrackScale;
                float wx = (Fbm(x * 3f + 1.7f, y * 3f + 8.1f, seed + 6) - 0.5f) * 0.5f, wy = (Fbm(x * 3f + 4.2f, y * 3f + 2.3f, seed + 7) - 0.5f) * 0.5f;
                float e = VoronoiEdge((x + wx * 0.25f) * k + 11f, (y + wy * 0.25f) * k + 5f, seed + 2);
                float e2 = VoronoiEdge(x * k * 2.2f + 3f, y * k * 2.2f + 9f, seed + 5);
                float l1 = e / 0.075f, l2 = e2 / 0.085f;
                float ridge = (float)Math.Exp(-l1 * l1) + 0.3f * (float)Math.Exp(-l2 * l2) * (0.5f + Fbm(x * 5f, y * 5f, seed + 8));
                dep -= ridge * s.Cracks * 0.15f * S01((-su - 0.05f) / 0.22f);
            }
            float rn = Fbm(x * 10f + 5f, y * 10f + 1f, seed + 3);
            float rr = (su - s.RimW * 1.1f) / s.RimW;
            float rim = s.Rim * (float)Math.Exp(-rr * rr) * (0.4f + 1.2f * rn);
            // etrafa sacilmis toprak kirintilari
            float cr = Fbm(x * 26f, y * 26f, seed + 4);
            if (su > 0f) rim += Math.Max(0f, cr - 0.6f) * 0.6f * S01((0.3f - su) / 0.22f);
            h = -dep + rim;
            cov = S01((0.32f - su) / 0.3f);
        }

        static void EvalBlood(Shape s, float x, float y, int seed, out float h, out float cov)
        {
            float en = (Fbm(x * 12f, y * 12f, seed) - 0.5f) * s.Edge * 2f;
            float su = 10f, th = 0f;
            for (int k = 0; k < s.P.Count; k++)
            {
                var p = s.P[k];
                float d = Sd(ref p, x, y) + en;
                su = Smin(su, d, s.Blend);
                float w = p.D * S01(-d / p.Soft);
                if (w > th) th = w;
            }
            float fl = Fbm(x * 18f + 2f, y * 18f + 4f, seed + 1);
            th *= 0.8f + 0.35f * fl;
            h = Math.Min(1f, th);
            cov = S01(-su / 0.012f + 0.5f);
        }

        static float Sd(ref Prim p, float x, float y)
        {
            if (p.T == 1)
            {
                float dx = x - p.Ax, dy = y - p.Ay;
                float lx = dx * p.Cs - dy * p.Sn, ly = dx * p.Sn + dy * p.Cs;
                float k = (float)Math.Sqrt((lx / p.Ra) * (lx / p.Ra) + (ly / p.Rb) * (ly / p.Rb));
                return (k - 1f) * Math.Min(p.Ra, p.Rb);
            }
            return SdUCap(x, y, p.Ax, p.Ay, p.Bx, p.By, p.Ra, p.Rb);
        }

        /// <summary>Esit olmayan kapsul (iki farkli yaricapli damla bicimi), I. Quilez.</summary>
        static float SdUCap(float px, float py, float ax, float ay, float bx, float by, float ra, float rb)
        {
            px -= ax; py -= ay; bx -= ax; by -= ay;
            float h = bx * bx + by * by;
            if (h < 1e-6f) return (float)Math.Sqrt(px * px + py * py) - Math.Max(ra, rb);
            float qx = (px * by - py * bx) / h;
            float qy = (px * bx + py * by) / h;
            qx = Math.Abs(qx);
            float b = ra - rb;
            float cx = (float)Math.Sqrt(Math.Max(1e-6f, h - b * b)), cy = b;
            float k = cx * qy - cy * qx;
            float m = cx * qx + cy * qy;
            float n = qx * qx + qy * qy;
            if (k < 0f) return (float)Math.Sqrt(h * n) - ra;
            if (k > cx) return (float)Math.Sqrt(Math.Max(0f, h * (n + 1f - 2f * qy))) - rb;
            return m - ra;
        }

        static float Smin(float a, float b, float k)
        {
            float h = Math.Max(k - Math.Abs(a - b), 0f) / k;
            return Math.Min(a, b) - h * h * k * 0.25f;
        }

        static float S01(float t)
        {
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;
            return t * t * (3f - 2f * t);
        }

        static byte B(float v)
        {
            int i = (int)(v * 255f + 0.5f);
            return (byte)(i < 0 ? 0 : i > 255 ? 255 : i);
        }

        static float Hash(int x, int y, int s)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + s * 982451653);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777215f;
            }
        }

        static float Noise(float x, float y, int s)
        {
            int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y);
            float fx = x - ix, fy = y - iy;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            float a = Hash(ix, iy, s), b = Hash(ix + 1, iy, s), c = Hash(ix, iy + 1, s), d = Hash(ix + 1, iy + 1, s);
            return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy;
        }

        static float Fbm(float x, float y, int s)
        {
            return (Noise(x, y, s) * 0.5f + Noise(x * 2.03f, y * 2.03f, s + 17) * 0.3f + Noise(x * 4.1f, y * 4.1f, s + 31) * 0.2f);
        }

        /// <summary>Voronoi hucre sinirina uzaklik (F2 - F1 yaklasimi).</summary>
        static float VoronoiEdge(float x, float y, int s)
        {
            int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y);
            float f1 = 9f, f2 = 9f;
            for (int j = -1; j <= 1; j++)
                for (int i = -1; i <= 1; i++)
                {
                    float px = ix + i + Hash(ix + i, iy + j, s), py = iy + j + Hash(ix + i, iy + j, s + 99);
                    float d = (float)Math.Sqrt((px - x) * (px - x) + (py - y) * (py - y));
                    if (d < f1) { f2 = f1; f1 = d; }
                    else if (d < f2) f2 = d;
                }
            return (f2 - f1) * 0.5f;
        }
    }
}
