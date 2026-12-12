using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>(blood c15) Parca koptuktan sonra KALAN govdenin kesit yuzu ve cevresi.
    /// - Yuz: kan kesit yuzunde siziar, yercekimiyle yuzun alt kismina iner, alt dudakta kalin bir boncuk olarak toplanir
    ///   (ust kenari duzensiz, ince; asagi dogru kalinlasir). Kopan parcanin yerine / yariga hic bir sey cizilmez.
    /// - Dudak: alttaki dudaktan damlar ve akis yuksekse ince kesik kesik akar (PrimalBleeder.TickLeaks; gercek hacim).
    /// - Dereler: dudagin yan taraflarindan tasan kan kalan uzvun derisi (kesite dik silindir yaklasimi) uzerinde yercekimine gore
    ///   asagi, kesitten uzaklasarak akar; govdenin alt cizgisine varinca oradan damlar. Dar, duzensiz, yasla koyulasir.
    /// Akis siddeti PrimalBleeder kesit sizintisiyla ayni zaman olcegi (tau ~50 sn + uzun kuyruk).</summary>
    public partial class PrimalLiquid
    {
        const int RivN = 3, RivNodes = 16;
        class Stump
        {
            public bool Live, Fixed; public Transform Body; public Vector3 LC, LN; public float R, T0, Seed, Lift; public string Info;
            public readonly float[] Th0 = new float[RivN], Ts = new float[RivN], Len = new float[RivN], DripAt = new float[RivN];
        }
        readonly Stump[] stumps = new Stump[6];
        static readonly Vector3[] rvP = new Vector3[RivNodes], rvN = new Vector3[RivNodes];

        /// <summary>Test: canli kesit sayisi.</summary>
        public int StumpCount { get { int n = 0; foreach (var s in stumps) if (s != null && s.Live) n++; return n; } }

        void AddStump(Vector3 c, Vector3 n, float r, Transform body)
        {
            int k = 0; float old = float.MaxValue;
            for (int i = 0; i < stumps.Length; i++)
            {
                if (stumps[i] == null) stumps[i] = new Stump();
                if (!stumps[i].Live) { k = i; break; }
                if (stumps[i].T0 < old) { old = stumps[i].T0; k = i; }
            }
            var s = stumps[k];
            s.Live = true; s.Fixed = false; s.Info = ""; s.Body = body; s.T0 = Now; s.Seed = Random.value * 50f; s.R = r;
            s.LC = body != null ? body.InverseTransformPoint(c) : c; s.LN = body != null ? body.InverseTransformDirection(n) : n;
            float fur = 0f; var rr = body != null ? body.GetComponentInChildren<SkinnedMeshRenderer>() : null; if (rr != null) fur = PrimalWounds.FurLen(rr);
            s.Lift = Mathf.Min(fur * 0.45f, 0.02f) + 0.0015f;
            float side = Random.value < 0.5f ? -1f : 1f;
            for (int i = 0; i < RivN; i++)
            {
                side = -side;
                s.Th0[i] = side * Random.Range(0.6f, 1.4f);
                s.Ts[i] = 1.0f + i * Random.Range(1.6f, 3.6f);
                s.Len[i] = r * Random.Range(0.9f, 1.7f);
                s.DripAt[i] = 0f;
            }
        }

        void TickStumps(float now)
        {
            for (int si = 0; si < stumps.Length; si++)
            {
                var s = stumps[si]; if (s == null || !s.Live) continue;
                if (s.Body == null || !s.Body.gameObject.activeInHierarchy) { s.Live = false; continue; }
                float t = now - s.T0; if (t > 1500f) { s.Live = false; continue; }
                if (!s.Fixed && t < 4f) FitCap(s);
                Vector3 C = s.Body.TransformPoint(s.LC), N = s.Body.TransformDirection(s.LN).normalized;
                if (!Near(C)) continue;
                Vector3 gp = Vector3.down - N * Vector3.Dot(Vector3.down, N); float gm = gp.magnitude;
                Vector3 gd = gm > 0.05f ? gp / gm : Vector3.Cross(N, Vector3.right).normalized;
                Vector3 sd = Vector3.Cross(N, gd).normalized;
                float flow = 0.82f * Mathf.Exp(-t / 50f) + 0.18f * Mathf.Exp(-t / 300f);
                tubeAge = AgeOf(t, 160f);
                if (gm > 0.35f) Face(s, C, N, gd, sd, s.R, t, flow);
                Rivulets(s, C, N, gd, sd, gm, s.R, t, now, flow);
                tubeAge = 0;
            }
        }

        /// <summary>(c15r2) Gercek kesimde kesit yuzu (govdenin "Cut" alt mesh'i) on izleme halkasinin duzleminde degil: film yuzun
        /// arkasinda kalip hic gorunmuyordu. Kesit mesh'inin bu kesite ait koselerinden gercek duzlem (merkez, normal, yaricap) bulunur.</summary>
        void FitCap(Stump s)
        {
            var cap = s.Body.Find("Cut"); if (cap == null) { s.Info = "no cap"; return; }
            var mf = cap.GetComponent<MeshFilter>(); var m = mf != null ? mf.sharedMesh : null;
            if (m == null || !m.isReadable) { s.Info = "cap unreadable"; return; }
            var mr = cap.GetComponent<Renderer>(); if (mr != null && !mr.enabled) { s.Info = "cap off"; return; }
            Vector3 C = s.Body.TransformPoint(s.LC), N = s.Body.TransformDirection(s.LN).normalized;
            var vs = m.vertices; var ns = m.normals; var M = cap.localToWorldMatrix;
            Vector3 sp0 = Vector3.zero, sn0 = Vector3.zero; int c = 0; float R = s.R;
            for (int i = 0; i < vs.Length; i++)
            {
                Vector3 w = M.MultiplyPoint3x4(vs[i]), d = w - C; float a = Vector3.Dot(d, N);
                if (Mathf.Abs(a) > R * 0.6f + 0.03f || (d - N * a).sqrMagnitude > R * R * 1.8f) continue;
                Vector3 wn = i < ns.Length ? M.MultiplyVector(ns[i]).normalized : N;
                if (Mathf.Abs(Vector3.Dot(wn, N)) < 0.6f) continue;
                sp0 += w; sn0 += Vector3.Dot(wn, N) > 0f ? wn : -wn; c++;
            }
            if (c < 6) { s.Info = "cap verts " + c; return; }
            Vector3 cc = sp0 / c, nn = sn0.normalized;
            // yuzun normali parcaya (disari) bakar: eski N ile ayni yon
            float rr = 0f; int k = 0;
            for (int i = 0; i < vs.Length; i++)
            {
                Vector3 w = M.MultiplyPoint3x4(vs[i]), d = w - cc; float a = Vector3.Dot(d, nn);
                if (Mathf.Abs(a) > 0.02f + R * 0.1f) continue; float pr = (d - nn * a).magnitude; if (pr > R * 1.35f) continue;
                rr = Mathf.Max(rr, pr); k++;
            }
            s.Info = "fit verts " + c + " shift " + Vector3.Dot(cc - C, N).ToString("F3") + " ang " + Vector3.Angle(nn, N).ToString("F0") + " R " + s.R.ToString("F3") + "->" + rr.ToString("F3");
            s.LC = s.Body.InverseTransformPoint(cc); s.LN = s.Body.InverseTransformDirection(nn);
            if (k > 6 && rr > s.R * 0.6f) s.R = rr;
            s.Fixed = true;
        }

        /// <summary>Test: en yeni canli kesitin konumu, normali, yaricapi.</summary>
        public bool StumpPose(out Vector3 c, out Vector3 n, out float r)
        {
            c = n = Vector3.zero; r = 0f; Stump b = null;
            foreach (var s in stumps) if (s != null && s.Live && s.Body != null && (b == null || s.T0 > b.T0)) b = s;
            if (b == null) return false;
            c = b.Body.TransformPoint(b.LC); n = b.Body.TransformDirection(b.LN).normalized; r = b.R; return true;
        }

        /// <summary>Test: kesitlerin durumu.</summary>
        public string StumpInfo() { string r = ""; foreach (var s in stumps) if (s != null && s.Live) r += "[" + s.Info + " R " + s.R.ToString("F3") + "]"; return r; }

        /// <summary>Kesit yuzunun alt kismindaki kan: ust kenar ince ve dalgali, alt dudakta kalin boncuk, dudagi asar.</summary>
        void Face(Stump s, Vector3 C, Vector3 N, Vector3 gd, Vector3 sd, float R, float t, float flow)
        {
            const int FX = 17, FY = 8, rows = FY + 1;
            if (nv + FX * rows > MaxV) return;
            float well = S01(t / 2.2f);
            float dep = R * (0.22f + 0.4f * Mathf.Sqrt(flow)) * well;
            if (dep < R * 0.03f) return;
            float yw0 = R - dep, xm = Mathf.Sqrt(Mathf.Max(0f, R * R - yw0 * yw0)) * 0.985f;
            float hmax = Mathf.Clamp(R * 0.035f, 0.0022f, 0.006f) * (0.5f + 0.5f * Mathf.Sqrt(flow)) * well;
            float lift = 0.0025f + R * 0.006f;
            int st = nv; byte ag = tubeAge;
            for (int i = 0; i < FX; i++)
            {
                float x = (i / (float)(FX - 1)) * 2f - 1f, X = x * xm;
                float yb = Mathf.Sqrt(Mathf.Max(0f, R * R - X * X)) * 0.985f;
                // ust kenar: dalgali, yer yer asagi uzanan kisa diller (yuzeyden suzulen kan)
                float wav = (Mathf.PerlinNoise(s.Seed, x * 2.3f + t * 0.04f) - 0.5f) * 0.7f + (Mathf.PerlinNoise(s.Seed + 7f, x * 6.1f) - 0.5f) * 0.35f;
                float yt = Mathf.Min(yb - 0.002f, yw0 + dep * wav);
                float ex = Mathf.Sqrt(Mathf.Max(0f, 1f - x * x));
                for (int m = 0; m < rows; m++)
                {
                    Vector3 p; float h;
                    if (m < FY)
                    {
                        float v = m / (float)(FY - 1), Y = yt + (yb - yt) * (1f - (1f - v) * (1f - v));
                        h = hmax * (0.18f + 0.82f * v * v * v) * S01(v / 0.3f) * Mathf.Sqrt(ex);
                        p = C + sd * X + gd * Y + N * (lift + h);
                    }
                    else
                    {
                        h = hmax * 0.8f * Mathf.Sqrt(ex);                  // dudagi asan boncuk: kesit kenarindan derinin ustune
                        p = C + sd * X + gd * (yb + h * 0.9f + 0.0015f) - N * (h * 0.6f);
                    }
                    vp[nv] = p; vc[nv] = new Color32(ThinOf(h * 1.8f), ag, 0, 255); nv++;
                }
            }
            for (int i = 0; i < FX; i++)
                for (int m = 0; m < rows; m++)
                {
                    int q = st + i * rows + m;
                    Vector3 du = vp[st + Mathf.Min(FX - 1, i + 1) * rows + m] - vp[st + Mathf.Max(0, i - 1) * rows + m];
                    Vector3 dv = vp[st + i * rows + Mathf.Min(rows - 1, m + 1)] - vp[st + i * rows + Mathf.Max(0, m - 1)];
                    Vector3 n = Vector3.Cross(du, dv); if (Vector3.Dot(n, N + gd * (m == FY ? 1.5f : 0f)) < 0f) n = -n;
                    float nl = n.magnitude; vn[q] = nl > 1e-9f ? n / nl : N;
                    if (i + 1 < FX && m + 1 < rows) { ti[ni++] = q; ti[ni++] = q + 1; ti[ni++] = q + rows; ti[ni++] = q + rows; ti[ni++] = q + 1; ti[ni++] = q + rows + 1; }
                }
        }

        /// <summary>Dudaktan tasan kanin kalan uzvun derisi uzerindeki dereleri (kesite dik silindir uzerinde yercekimi yolu).</summary>
        void Rivulets(Stump s, Vector3 C, Vector3 N, Vector3 gd, Vector3 sd, float gm, float R, float t, float now, float flow)
        {
            float ga = N.y;                            // -N (govdeye dogru) yonunde yercekimi bileseni
            float rr = R + s.Lift;
            int per, sides = Mathf.Max(6, SidesFor(C, out per) - 2);
            for (int k = 0; k < RivN; k++)
            {
                float tk = t - s.Ts[k]; if (tk <= 0f) continue;
                float th = s.Th0[k], z = 0.02f + R * 0.12f, ds = s.Len[k] / (RivNodes - 1); int n = 1; bool down = false;
                rvN[0] = gd * Mathf.Cos(th) + sd * Mathf.Sin(th); rvP[0] = C - N * z + rvN[0] * rr;
                for (int i = 1; i < RivNodes; i++)
                {
                    float gt = -gm * Mathf.Sin(th), gz = ga + 0.45f;
                    float mg = Mathf.Sqrt(gt * gt + gz * gz); if (mg < 0.08f) break;
                    th += (gt / mg + 0.22f * Mathf.Sin(i * 1.3f + s.Seed + k * 2.1f)) * ds / rr;
                    z = Mathf.Max(0.02f, z + gz / mg * ds);
                    rvN[i] = gd * Mathf.Cos(th) + sd * Mathf.Sin(th); rvP[i] = C - N * z + rvN[i] * rr; n++;
                    if (Mathf.Abs(th) < 0.12f && gm > 0.5f) { down = true; break; }
                }
                if (n < 3) continue;
                float Lt = 0f; for (int i = 1; i < n; i++) Lt += (rvP[i] - rvP[i - 1]).magnitude;
                if (Lt < 0.01f) continue;
                float f = RunX(tk, 0.25f, 2.4f, s.Seed + k), head = f * Lt;
                float w0 = Mathf.Clamp(R * 0.045f, 0.0025f, 0.008f) * Mathf.Lerp(0.55f, 1f, Mathf.Sqrt(flow)), hw = w0 * 1.15f;
                const int NS = 22; float span = head + hw * 1.6f;
                for (int q = 0; q <= NS; q++)
                {
                    float u = q / (float)NS, sx = u * span;
                    float fi = Mathf.Clamp01(sx / Lt) * (n - 1); int i0 = Mathf.Min((int)fi, n - 2); float ff = fi - i0;
                    Vector3 p = CR(rvP[Mathf.Max(0, i0 - 1)], rvP[i0], rvP[i0 + 1], rvP[Mathf.Min(n - 1, i0 + 2)], ff);
                    Vector3 nm = Vector3.Lerp(rvN[i0], rvN[i0 + 1], ff).normalized;
                    float w = w0 * Mathf.Lerp(1.3f, 0.55f, Mathf.Sqrt(Mathf.Clamp01(sx / Lt))) * (0.7f + 0.6f * Mathf.PerlinNoise(sx / (w0 * 7f), s.Seed + k * 3.3f));
                    float dh = (head - sx) / hw, bead = dh < 0f ? Mathf.Sqrt(Mathf.Max(0f, 1f - dh * dh)) : Mathf.Exp(-dh * dh * 0.2f);
                    float bw = hw * bead * Mathf.Lerp(0.55f, 1f, flow);
                    if (dh < 0f) w = bw; else w = Mathf.Max(w, bw);
                    float start = S01(sx / (w0 * 1.5f));
                    sp[q] = p; sn[q] = nm; sr[q] = Mathf.Max(1e-5f, w * Mathf.Lerp(0.35f, 1f, start)); sh[q] = Mathf.Max(1e-5f, w * 0.32f * Mathf.Lerp(0.5f, 1f, flow));
                }
                Tube(NS + 1, sides, true);
                if (down && f > 0.93f && flow > 0.06f && now >= s.DripAt[k])
                {
                    if (s.DripAt[k] > 0f) AddDrip(rvP[n - 1] + Vector3.down * w0 * 0.5f, Mathf.Clamp(w0 * 0.9f, 0.0025f, 0.0045f), s.Body, Random.Range(0.6f, 1.0f));
                    s.DripAt[k] = now + Random.Range(1.0f, 2.2f) / Mathf.Max(flow, 0.15f);
                }
            }
        }
    }
}
