src=open('Captures/agents/blood/out/tune1.py').read(); exec(src[:src.index("S='Assets")])
ed('Assets/_Game/Scripts/Runtime/Gameplay/PrimalLiquid.cs',[
 ('public float Prog, Stroke, Last, Knife, Seed, DripAt;' if False else 'public Vector3 A, B, N; public float Prog, Stroke, Last, Knife, Seed, DripAt;',
  '''public Vector3 A, B, N; public float Prog, Stroke, Last, Knife, Seed, DripAt, Len;
            public int PN; public readonly Vector3[] PP = new Vector3[PathN], PNm = new Vector3[PathN]; public readonly float[] PS = new float[PathN];     // bicagin gectigi yol (yerel), normal, birikmis boy'''),
 ('        const int CN = 18, CM = 7;','        const int CN = 18, CM = 7, PathN = 28;'),
 ('c.Stroke = 0f; c.DripAt = Now + 0.4f;','c.Stroke = 0f; c.DripAt = Now + 0.4f; c.PN = 0; c.Len = 0f;'),
 ('                    c.W[i] = c.L[i] = 0f;\n                    c.K[i] = 0.4f + 1.1f * Mathf.PerlinNoise(c.Seed, i * 0.55f) + 0.2f * Random.value;      // parmak parmak iner\n','                    c.W[i] = c.L[i] = 0f;\n'),
 ('            c.Prog = progress; c.Stroke','''            // yol: cizgi egri deride buyur; duz kirise cekilmesin diye bicagin gectigi noktalar saklanir
            float sc = follow != null ? Mathf.Max(1e-4f, follow.lossyScale.x) : 1f;
            if (c.PN == 0) { c.PP[0] = c.A; c.PNm[0] = c.N; c.PS[0] = 0f; c.PN = 1; }
            if (c.PN == 1) { c.PP[1] = c.B; c.PNm[1] = c.N; c.PS[1] = (c.B - c.A).magnitude; c.PN = 2; }
            else
            {
                int e = c.PN - 1; float prevSeg = (c.PP[e] - c.PP[e - 1]).magnitude * sc;
                if (prevSeg > 0.035f && (c.B - c.PP[e]).magnitude * sc > 0.002f && c.PN < PathN) { c.PN++; e++; }
                c.PP[e] = c.B; c.PNm[e] = c.N; c.PS[e] = c.PS[e - 1] + (c.PP[e] - c.PP[e - 1]).magnitude;
            }
            float nl = c.PS[c.PN - 1] * sc;
            if (c.Len > 1e-4f && nl > c.Len * 1.0005f)
            {
                float q = nl / c.Len;                                     // cizgi uzadi: birikmis kan yerinde kalir, yeni kisim bos baslar
                for (int i = 0; i < CN; i++)
                {
                    float f = i * q; int k = (int)f; float w = f - k;
                    c.T[i] = k >= CN - 1 ? 0f : Mathf.Lerp(c.W[k], c.W[k + 1], w); c.U[i] = k >= CN - 1 ? 0f : Mathf.Lerp(c.L[k], c.L[k + 1], w);
                }
                for (int i = 0; i < CN; i++) { c.W[i] = c.T[i]; c.L[i] = c.U[i]; }
            }
            c.Len = nl;
            for (int i = 0; i < CN; i++) c.K[i] = 0.4f + 1.25f * Mathf.PerlinNoise(c.Seed, i / (float)(CN - 1) * nl * 16f);      // parmak parmak iner (yere bagli)
            c.Prog = progress; c.Stroke'''),
 ('K = new float[CN], T = new float[CN];','K = new float[CN], T = new float[CN], U = new float[CN];'),
 ('        void TickCuts(float now, float dt)','''        /// <summary>Kesik yolunda x (0..1): dunya noktasi ve normali.</summary>
        static void CutAt(Cut c, float x, out Vector3 p, out Vector3 n)
        {
            float s = x * c.PS[c.PN - 1]; int k = 0; while (k < c.PN - 2 && c.PS[k + 1] < s) k++;
            float f = Mathf.Clamp01((s - c.PS[k]) / Mathf.Max(1e-6f, c.PS[k + 1] - c.PS[k]));
            p = CR(c.PP[Mathf.Max(0, k - 1)], c.PP[k], c.PP[k + 1], c.PP[Mathf.Min(c.PN - 1, k + 2)], f); n = Vector3.Lerp(c.PNm[k], c.PNm[k + 1], f);
            if (c.Follow != null) { p = c.Follow.TransformPoint(p); n = c.Follow.TransformDirection(n); }
            n.Normalize();
        }

        void TickCuts(float now, float dt)'''),
 ('Vector3 ab = B - A; float len = ab.magnitude; if (len < 1e-4f) continue;','Vector3 ab = B - A; float len = c.Len; if (len < 1e-3f || c.PN < 2) continue;'),
 ('Vector3 ax = ab / len, g','Vector3 ax = ab.normalized, g'),
 ('sp[i] = A + ab * x + N * unit * 0.1f; sn[i] = N;','Vector3 cp, cn; CutAt(c, x, out cp, out cn); sp[i] = cp + cn * unit * 0.1f; sn[i] = cn;'),
 ('if (bi >= 0) AddDrip(A + ab * (bi / (float)(CN - 1)) + g','Vector3 dp = A, dn; if (bi >= 0) CutAt(c, bi / (float)(CN - 1), out dp, out dn);\n                    if (bi >= 0) AddDrip(dp + g'),
 ('Lw = Mathf.Max(L, 1e-4f);\n','Lw = Mathf.Max(L, 1e-4f);\n                Vector3 cp, cn; CutAt(c, x, out cp, out cn); Vector3 gg = g - cn * Vector3.Dot(g, cn); gg = gg.sqrMagnitude > 0.02f ? gg.normalized : g;\n'),
 ('vp[nv] = A + ab * x + g * y + N * (h','vp[nv] = cp + gg * y + cn * (h'),
])
# test: cizgi bicakla buyusun
ed('Assets/_Game/Scripts/Editor/PrimalBloodShots.cs',[('PrimalFx.CutFlow(a, c, nm, q,','PrimalFx.CutFlow(a, SkinAt(smr, sp.position + nm * 3f, sp.position + Vector3.up * e * Mathf.Lerp(0.02f, -0.36f, Mathf.Max(0.03f, q))), nm, q,')])
