using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    public enum DungKind : byte { Pellets = 0, Pile = 1, Scat = 2, Bird = 3 }

    /// <summary>
    /// Diski meshleri (proseduerel, yumusak low-poly). Birim olcek: 1 = diskinin toplam boyu (cap / uzunluk).
    /// Vertex rengi: rgb = taze renk, a = "diski orani" (1 = diski govdesi -> islanir, kurur, catlar; 0 = kemik / kil / lif
    /// gibi icindekiler -> az yaslanir). Sinek ve buhar meshlerinde uv.x = parca sirasi.
    /// </summary>
    public static class PrimalDungMeshes
    {
        public const int Variants = 2;

        sealed class B
        {
            public readonly List<Vector3> V = new List<Vector3>();
            public readonly List<Color> C = new List<Color>();
            public readonly List<Vector2> U = new List<Vector2>();
            public readonly List<int> T = new List<int>();

            /// <summary>Gurultuyle bozulmus elipsoit (kapali, dikissiz -> yumusak normal).</summary>
            public void Blob(Vector3 c, Vector3 r, Quaternion q, Color col, float lump, int rings, int segs, int seed, float flatBottom = -1f)
            {
                int b = V.Count;
                var rnd = new System.Random(seed);
                float ph1 = (float)rnd.NextDouble() * 6.28f, ph2 = (float)rnd.NextDouble() * 6.28f, ph3 = (float)rnd.NextDouble() * 6.28f;
                // kutuplar + halkalar
                for (int i = 0; i <= rings; i++)
                {
                    float th = Mathf.PI * i / rings;
                    int n = (i == 0 || i == rings) ? 1 : segs;
                    for (int j = 0; j < n; j++)
                    {
                        float ph = 2f * Mathf.PI * j / segs + (i % 2) * Mathf.PI / segs;
                        Vector3 d = new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph));
                        float k = 1f + lump * (Mathf.Sin(d.x * 3.1f + ph1) * Mathf.Sin(d.y * 2.7f + ph2) * Mathf.Sin(d.z * 3.3f + ph3)
                                               + 0.4f * Mathf.Sin(d.x * 7f + d.z * 5f + ph2));
                        Vector3 p = Vector3.Scale(d * k, r);
                        if (flatBottom > -1f && p.y < -r.y * flatBottom) p.y = -r.y * flatBottom + (p.y + r.y * flatBottom) * 0.15f;
                        V.Add(c + q * p); C.Add(col); U.Add(Vector2.zero);
                    }
                }
                // ust kapak
                for (int j = 0; j < segs; j++) { T.Add(b); T.Add(b + 1 + (j + 1) % segs); T.Add(b + 1 + j); }
                for (int i = 1; i < rings - 1; i++)
                {
                    int r0 = b + 1 + (i - 1) * segs, r1 = r0 + segs;
                    for (int j = 0; j < segs; j++)
                    {
                        int j1 = (j + 1) % segs;
                        // tek / cift halka kaymasi icin capraz yonu degistir
                        if (i % 2 == 1)
                        {
                            T.Add(r0 + j); T.Add(r0 + j1); T.Add(r1 + j);
                            T.Add(r0 + j1); T.Add(r1 + j1); T.Add(r1 + j);
                        }
                        else
                        {
                            T.Add(r0 + j); T.Add(r1 + j1); T.Add(r1 + j);
                            T.Add(r0 + j); T.Add(r0 + j1); T.Add(r1 + j1);
                        }
                    }
                }
                int last = V.Count - 1, lr = b + 1 + (rings - 2) * segs;
                for (int j = 0; j < segs; j++) { T.Add(last); T.Add(lr + j); T.Add(lr + (j + 1) % segs); }
            }

            /// <summary>Duz, kenari dalgali leke (kus diskisi). Merkez hafif kabarik.</summary>
            public void Splat(Vector3 c, float r, float h, Color col, int segs, int seed, float stretch)
            {
                var rnd = new System.Random(seed);
                int b = V.Count;
                V.Add(c + Vector3.up * (h + 0.02f)); C.Add(col); U.Add(Vector2.zero);
                float[] rr = new float[segs];
                for (int j = 0; j < segs; j++)
                {
                    float spike = rnd.NextDouble() < 0.3 ? 1.35f + (float)rnd.NextDouble() * 0.4f : 0.8f + (float)rnd.NextDouble() * 0.3f;
                    rr[j] = r * spike;
                }
                for (int j = 0; j < segs; j++)
                {
                    float a = 2f * Mathf.PI * j / segs;
                    Vector3 d = new Vector3(Mathf.Cos(a) * stretch, 0f, Mathf.Sin(a));
                    V.Add(c + d * rr[j] * 0.55f + Vector3.up * (h * 0.8f + 0.02f)); C.Add(col); U.Add(Vector2.zero);
                }
                for (int j = 0; j < segs; j++)
                {
                    float a = 2f * Mathf.PI * j / segs;
                    Vector3 d = new Vector3(Mathf.Cos(a) * stretch, 0f, Mathf.Sin(a));
                    V.Add(c + d * rr[j] + Vector3.up * (h * 0.1f + 0.012f)); C.Add(col); U.Add(Vector2.zero);
                }
                for (int j = 0; j < segs; j++)
                {
                    int j1 = (j + 1) % segs;
                    T.Add(b); T.Add(b + 1 + j1); T.Add(b + 1 + j);
                    int i0 = b + 1 + j, i1 = b + 1 + j1, o0 = b + 1 + segs + j, o1 = b + 1 + segs + j1;
                    T.Add(i0); T.Add(i1); T.Add(o0);
                    T.Add(i1); T.Add(o1); T.Add(o0);
                }
            }

            public Mesh Build(string name)
            {
                var m = new Mesh { name = name };
                m.SetVertices(V); m.SetColors(C); m.SetUVs(0, U); m.SetTriangles(T, 0);
                m.RecalculateNormals();
                m.RecalculateBounds();
                m.UploadMeshData(true);
                return m;
            }
        }

        static Vector3 Rnd3(System.Random r, float a) { return new Vector3(((float)r.NextDouble() - 0.5f) * a, ((float)r.NextDouble() - 0.5f) * a, ((float)r.NextDouble() - 0.5f) * a); }
        static float Rf(System.Random r, float a, float b) { return a + (float)r.NextDouble() * (b - a); }
        static Quaternion RYaw(System.Random r) { return Quaternion.Euler(0f, Rf(r, 0f, 360f), 0f); }

        static readonly Color PelletCol = new Color(0.12f, 0.08f, 0.05f, 1f);
        static readonly Color PileCol = new Color(0.17f, 0.13f, 0.065f, 1f);
        static readonly Color FiberCol = new Color(0.62f, 0.55f, 0.3f, 0f);
        static readonly Color ScatCol = new Color(0.13f, 0.1f, 0.075f, 1f);
        static readonly Color BoneCol = new Color(0.9f, 0.86f, 0.76f, 0f);
        static readonly Color FurCol = new Color(0.5f, 0.42f, 0.33f, 0f);
        static readonly Color UrateCol = new Color(0.93f, 0.92f, 0.86f, 0.3f);
        static readonly Color BirdDark = new Color(0.16f, 0.15f, 0.09f, 1f);

        public static Mesh Make(DungKind kind, int variant)
        {
            var b = new B();
            var r = new System.Random(1000 + (int)kind * 37 + variant * 11);
            switch (kind)
            {
                case DungKind.Pellets:
                {
                    // geyik / at / kucuk otcul: oval topak yigini (ortada hafif tepe)
                    int n = variant == 0 ? 18 : 13;
                    float spread = variant == 0 ? 0.36f : 0.44f;
                    for (int i = 0; i < n; i++)
                    {
                        float a = Rf(r, 0f, 6.28f), d = Mathf.Sqrt((float)r.NextDouble()) * spread;
                        float rad = (variant == 0 ? 0.075f : 0.085f) * Rf(r, 0.82f, 1.15f);
                        float hump = 0.14f * (1f - d / spread);
                        var c = new Vector3(Mathf.Cos(a) * d, rad * 0.75f + hump * (variant == 0 ? 1f : 0.4f) + Rf(r, 0f, 0.03f), Mathf.Sin(a) * d);
                        var q = Quaternion.Euler(Rf(r, -25f, 25f), Rf(r, 0f, 360f), Rf(r, -15f, 15f));
                        var col = Tone(PelletCol, Rf(r, 0.85f, 1.15f));
                        b.Blob(c, new Vector3(rad * 0.85f, rad * 0.8f, rad * 1.25f), q, col, 0.06f, 4, 6, r.Next());
                    }
                    break;
                }
                case DungKind.Pile:
                {
                    if (variant == 0)
                    {
                        // yumusak, kat kat yigin (mamut / gergedan / dev otcul): komik ama sevimli
                        float[] ry = { 0.15f, 0.13f, 0.11f, 0.08f };
                        float[] rx = { 0.5f, 0.37f, 0.25f, 0.12f };
                        float y = 0.08f; Vector3 off = Vector3.zero;
                        for (int i = 0; i < 4; i++)
                        {
                            off += new Vector3(Rf(r, -0.04f, 0.04f), 0f, Rf(r, -0.04f, 0.04f));
                            b.Blob(new Vector3(off.x, y, off.z), new Vector3(rx[i], ry[i], rx[i] * Rf(r, 0.88f, 1f)), RYaw(r), PileCol, 0.1f, 6, 12, r.Next(), i == 0 ? 0.5f : -1f);
                            y += ry[i] * 1.25f;
                        }
                    }
                    else
                    {
                        // iri yuvarlak topaklar (at / mamut tipi), ikisi ustte
                        for (int i = 0; i < 9; i++)
                        {
                            float a = i * 2.4f + Rf(r, -0.3f, 0.3f), d = i < 6 ? Rf(r, 0.17f, 0.3f) : Rf(r, 0f, 0.12f);
                            float rad = Rf(r, 0.13f, 0.17f);
                            float yy = i < 6 ? rad * 0.8f : rad * 1.9f;
                            b.Blob(new Vector3(Mathf.Cos(a) * d, yy, Mathf.Sin(a) * d), new Vector3(rad, rad * 0.85f, rad * 1.05f), RYaw(r), Tone(PileCol, Rf(r, 0.9f, 1.1f)), 0.09f, 5, 9, r.Next());
                        }
                    }
                    // sindirilmemis ot lifleri
                    for (int i = 0; i < 14; i++)
                    {
                        float a = Rf(r, 0f, 6.28f), d = Rf(r, 0.05f, variant == 0 ? 0.42f : 0.38f);
                        float yy = variant == 0 ? Mathf.Lerp(0.42f, 0.08f, d / 0.45f) : Rf(r, 0.1f, 0.35f);
                        var q = Quaternion.Euler(Rf(r, -60f, 60f), Rf(r, 0f, 360f), Rf(r, -30f, 30f));
                        b.Blob(new Vector3(Mathf.Cos(a) * d, yy, Mathf.Sin(a) * d), new Vector3(0.008f, 0.008f, Rf(r, 0.04f, 0.07f)), q, FiberCol, 0f, 3, 4, r.Next());
                    }
                    break;
                }
                case DungKind.Scat:
                {
                    // yirtici: bogumlu, bukulmus parcalar; icinde kil ve kemik kirintisi
                    int pieces = variant == 0 ? 2 : 3;
                    var centers = new List<Vector3>();
                    for (int p = 0; p < pieces; p++)
                    {
                        Vector3 start = variant == 0 ? new Vector3(-0.42f + p * 0.22f, 0f, -0.05f + p * 0.18f) : new Vector3(Rf(r, -0.35f, 0.25f), 0f, Rf(r, -0.3f, 0.3f));
                        float heading = Rf(r, 0f, 6.28f), curl = Rf(r, -0.9f, 0.9f);
                        int segs = variant == 0 ? (p == 0 ? 7 : 4) : Rf(r, 0f, 1f) < 0.5f ? 3 : 4;
                        float rad0 = 0.085f * (variant == 0 ? 1f : 0.9f);
                        Vector3 pos = start;
                        for (int s = 0; s < segs; s++)
                        {
                            float t = segs > 1 ? (float)s / (segs - 1) : 0.5f;
                            float taper = Mathf.Lerp(0.6f, 1f, Mathf.Sin(t * Mathf.PI));
                            float rad = rad0 * taper * Rf(r, 0.92f, 1.08f);
                            var dir = new Vector3(Mathf.Cos(heading), 0f, Mathf.Sin(heading));
                            var q = Quaternion.LookRotation(dir, Vector3.up);
                            var c = pos + Vector3.up * rad * 0.8f;
                            b.Blob(c, new Vector3(rad, rad * 0.9f, rad * 1.35f), q, Tone(ScatCol, Rf(r, 0.9f, 1.1f)), 0.08f, 5, 8, r.Next());
                            centers.Add(c);
                            pos += dir * rad * 1.55f;
                            heading += curl * 0.5f;
                        }
                    }
                    // kemik kirintilari
                    for (int i = 0; i < 4; i++)
                    {
                        var c = centers[r.Next(centers.Count)] + Rnd3(r, 0.1f) + Vector3.up * 0.04f;
                        var q = Quaternion.Euler(Rf(r, 0f, 360f), Rf(r, 0f, 360f), Rf(r, 0f, 360f));
                        b.Blob(c, new Vector3(Rf(r, 0.018f, 0.03f), 0.012f, Rf(r, 0.03f, 0.05f)), q, BoneCol, 0.15f, 3, 5, r.Next());
                    }
                    // kil tutamlari
                    for (int i = 0; i < 6; i++)
                    {
                        var c = centers[r.Next(centers.Count)] + Rnd3(r, 0.08f) + Vector3.up * 0.06f;
                        var q = Quaternion.Euler(Rf(r, -70f, 70f), Rf(r, 0f, 360f), Rf(r, -40f, 40f));
                        b.Blob(c, new Vector3(0.006f, 0.006f, Rf(r, 0.04f, 0.07f)), q, FurCol, 0f, 3, 4, r.Next());
                    }
                    break;
                }
                default:
                {
                    // kus (Gastornis): beyaz tebesir leke + koyu orta + etrafa sicramis damlalar
                    float st = variant == 0 ? 1f : 1.5f;
                    b.Splat(Vector3.zero, 0.32f, 0.03f, UrateCol, 14, r.Next(), st);
                    for (int i = 0; i < 6; i++)
                    {
                        float a = Rf(r, 0f, 6.28f), d = Rf(r, 0.36f, 0.5f);
                        b.Splat(new Vector3(Mathf.Cos(a) * d * st * 0.9f, 0f, Mathf.Sin(a) * d * 0.9f), Rf(r, 0.025f, 0.05f), 0.012f, UrateCol, 7, r.Next(), 1f);
                    }
                    b.Blob(new Vector3(0.02f, 0.07f, 0.01f), new Vector3(0.15f, 0.06f, 0.16f), RYaw(r), BirdDark, 0.15f, 4, 9, r.Next(), 0.4f);
                    b.Blob(new Vector3(-0.08f, 0.06f, 0.09f), new Vector3(0.06f, 0.04f, 0.07f), RYaw(r), BirdDark, 0.15f, 4, 7, r.Next(), 0.4f);
                    break;
                }
            }
            return b.Build("Dung_" + kind + "_" + variant);
        }

        static Color Tone(Color c, float k) { return new Color(c.r * k, c.g * k, c.b * k, c.a); }

        /// <summary>Sinek surusu: 6 sinek (govde + iki kanat). uv.x = sinek sirasi. Konumu shader verir.</summary>
        public static Mesh Flies()
        {
            var b = new B();
            var body = new Color(0.05f, 0.05f, 0.06f, 1f);
            var wing = new Color(0.75f, 0.8f, 0.85f, 0.5f);
            for (int i = 0; i < 6; i++)
            {
                int s = b.V.Count;
                b.Blob(Vector3.zero, new Vector3(0.0065f, 0.0055f, 0.011f), Quaternion.identity, body, 0f, 3, 4, i);
                int w = b.V.Count;
                // kanatlar (iki ucgen)
                b.V.Add(new Vector3(0f, 0.004f, 0.002f)); b.V.Add(new Vector3(0.016f, 0.007f, -0.006f)); b.V.Add(new Vector3(0.006f, 0.006f, -0.012f));
                b.V.Add(new Vector3(0f, 0.004f, 0.002f)); b.V.Add(new Vector3(-0.006f, 0.006f, -0.012f)); b.V.Add(new Vector3(-0.016f, 0.007f, -0.006f));
                for (int k = 0; k < 6; k++) { b.C.Add(wing); b.U.Add(Vector2.zero); }
                b.T.Add(w); b.T.Add(w + 1); b.T.Add(w + 2); b.T.Add(w); b.T.Add(w + 2); b.T.Add(w + 1);
                b.T.Add(w + 3); b.T.Add(w + 4); b.T.Add(w + 5); b.T.Add(w + 3); b.T.Add(w + 5); b.T.Add(w + 4);
                for (int k = s; k < b.V.Count; k++) b.U[k] = new Vector2(i, 0f);
            }
            return b.Build("DungFlies");
        }

        /// <summary>Buhar: 3 kare (uv 0..1, uv2.x = sira). Kameraya donuk konumu shader verir.</summary>
        public static Mesh Steam()
        {
            var m = new Mesh { name = "DungSteam" };
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var uv2 = new List<Vector2>(); var t = new List<int>();
            for (int i = 0; i < 3; i++)
            {
                int s = v.Count;
                v.Add(Vector3.zero); v.Add(Vector3.zero); v.Add(Vector3.zero); v.Add(Vector3.zero);
                uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(1, 0)); uv.Add(new Vector2(1, 1)); uv.Add(new Vector2(0, 1));
                for (int k = 0; k < 4; k++) uv2.Add(new Vector2(i, 0));
                t.Add(s); t.Add(s + 2); t.Add(s + 1); t.Add(s); t.Add(s + 3); t.Add(s + 2);
            }
            m.SetVertices(v); m.SetUVs(0, uv); m.SetUVs(1, uv2); m.SetTriangles(t, 0);
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 2f);
            return m;
        }
    }
}
