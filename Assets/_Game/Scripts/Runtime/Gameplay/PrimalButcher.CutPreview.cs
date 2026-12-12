using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Kesim onizlemesi (yalniz gorsel): asil kesim (Cut) en sonda aynen yapilir. Burada ayni secim ve ayni kesit duzlemiyle
    /// les iki kabuga (kalan govde + parca) ve iki et kapagina ayrilir; asil cizici gizlenir. Bicak kenar boyunca ilerledikce
    /// yarik o kadar acilir: kesilen yerde deri kenarlari ayrilir, parca kesilmemis taraftaki mentese etrafinda yatar,
    /// kesilmemis taraf bagli kalir ve esner. Vazgecilirse (Dispose) hicbir sey degismemis olur.
    /// </summary>
    public partial class PrimalButcher
    {
        public class CutPreview
        {
            const int B = 72;                    // kenar acisal dilimi
            public Transform T;                  // meshT (statik les uzayi)
            public bool HasRim;
            public Region Reg;
            /// <summary>Kesit merkezi, parcaya bakan normal (yerel) ve yaricap (yerel).</summary>
            public Vector3 C, N; public float R, Scale = 1f, Length;
            public int CutNo;
            Vector3 u, w;
            readonly Vector3[] rp = new Vector3[B], ro = new Vector3[B];
            readonly float[] rr = new float[B], rs = new float[B], op = new float[B];
            /// <summary>c15b: bicagin izledigi kenar (cikinti -sirt plakasi, boynuz, yele- kesilmeden govde yuzeyinden gecer) ve medyan yaricap.</summary>
            readonly Vector3[] rk = new Vector3[B]; float medR;
            int arc0, arcN; bool arcRev; float arcEnd = 0.8f;
            Vector3 H, axis; float thetaMax = 0.2f, gapMax;
            // son durum
            public float Open { get; private set; }
            float theta, pull;

            class Part
            {
                public GameObject Go; public Mesh M; public Vector3[] V, O; public float[] Bin, D, Rho; public bool Cap, Piece; public int[] Act;
                public MeshRenderer Mr;
                /// <summary>Org: kesimden onceki (duzlestirilmemis) konum; Hd: kapagin gizli (govde icinde) konumu.</summary>
                public Vector3[] Org, Hd;
                /// <summary>Kesit kenari koseleri: bicak gecince kurk kesilir (alfa), oncesinde deri dokunulmamis gorunur.</summary>
                public int[] Rim; public Color[] Col0, ColW; public bool[] RimCut;
                /// <summary>Kesim kenari kosesi (govdedeki esiyle ayni yerde durmali: bicak gelmeden parca tarafi donup catlak acmasin).</summary>
                public bool[] IsRim;
            }
            readonly List<Part> parts = new List<Part>();
            readonly List<Renderer> hidden = new List<Renderer>();
            Renderer src; MaterialPropertyBlock mpb;
            Part pieceSkin; int gripV = -1; Vector3 gripN;
            // sol elin kavradigi deri: avuc altindaki koseler (toplanir, kalkar), cevresi (elle birlikte gerilir)
            int[] gI; float[] gW, gW2; Vector3 gC, gT;
            // yedek (kenarsiz) kesim cizgisi
            Vector3 fbP, fbDir, fbOut;
            public bool Alive { get { return T != null; } }

            public void Fallback(Transform t, Vector3 hit, Vector3 normal, Vector3 right)
            {
                T = t; Scale = Mathf.Max(1e-4f, t.lossyScale.x);
                fbP = t.InverseTransformPoint(hit); fbOut = t.InverseTransformDirection(normal).normalized;
                fbDir = t.InverseTransformDirection(Vector3.ProjectOnPlane(right, normal)).normalized;
                C = fbP; N = Vector3.Cross(fbDir, fbOut).normalized; R = 0.25f / Scale; Length = R * 2f;
            }

            public bool SetRim(Transform t, List<Vector3> poly, Vector3 pieceCenter, Vector3 camW, Vector3 rightW, Vector3 upW, float length)
            {
                int n = poly.Count;
                T = t; Scale = Mathf.Max(1e-4f, t.lossyScale.x); Length = length;
                C = Vector3.zero; foreach (var p in poly) C += p; C /= n;
                N = Vector3.zero;
                for (int i = 0; i < n; i++) N += Vector3.Cross(poly[i] - C, poly[(i + 1) % n] - C);
                if (N.sqrMagnitude < 1e-14f) return false;
                N.Normalize();
                if (Vector3.Dot(pieceCenter - C, N) < 0f) N = -N;
                u = Vector3.Cross(N, Mathf.Abs(N.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                w = Vector3.Cross(N, u);
                // acisal dilimlere en dis kenar noktasi
                for (int b = 0; b < B; b++) rr[b] = 0f;
                for (int i = 0; i < n; i++)
                    for (int k = 0; k < 8; k++)
                    {
                        Vector3 p = Vector3.Lerp(poly[i], poly[(i + 1) % n], k / 8f);
                        Vector3 q = p - C; q -= N * Vector3.Dot(q, N);
                        int b = Mathf.Clamp((int)(BinOf(q)), 0, B - 1);
                        float r = q.magnitude;
                        if (r > rr[b]) { rr[b] = r; rp[b] = p; }
                    }
                int got = 0; for (int b = 0; b < B; b++) if (rr[b] > 0f) got++;
                if (got < 6) return false;
                for (int b = 0; b < B; b++)
                {
                    if (rr[b] > 0f) continue;
                    int a = b, c = b; int da = 0, dc = 0;
                    while (rr[a] <= 0f || a > b && da < 0) { a = (a + B - 1) % B; da++; if (da > B) return false; }
                    while (rr[c] <= 0f) { c = (c + 1) % B; dc++; if (dc > B) return false; }
                    float k = da / (float)(da + dc);
                    ro[b] = Vector3.Lerp(rp[a], rp[c], k);   // gecici
                    rs[b] = -1f;
                }
                for (int b = 0; b < B; b++) if (rs[b] < 0f) { rp[b] = ro[b]; Vector3 q = rp[b] - C; q -= N * Vector3.Dot(q, N); rr[b] = Mathf.Max(1e-4f, q.magnitude); rs[b] = 0f; }
                R = 0f;
                for (int b = 0; b < B; b++) { Vector3 q = rp[b] - C; q -= N * Vector3.Dot(q, N); ro[b] = q.normalized; R += rr[b]; }
                R /= B;
                var srt = (float[])rr.Clone(); System.Array.Sort(srt); medR = Mathf.Max(1e-4f, srt[B / 2]);
                for (int b = 0; b < B; b++)
                {
                    Vector3 q = rp[b] - C; float dn = Vector3.Dot(q, N); q -= N * dn;
                    float lim = 1.3f * medR, m = q.magnitude;
                    rk[b] = m > lim ? C + N * dn + q * (lim / m) : rp[b];
                }
                Arc(camW, rightW, upW);
                return true;
            }
            float spanL;

            /// <summary>Bicagin izleyecegi (gorunen) yay, baslangic ucu, mentese. Goz (kesim bakisi) belli olunca yeniden kurulur:
            /// yay o gozden gorunen taraf olur, baslangic ekranin sol-ust ucu.</summary>
            public void Arc(Vector3 camW, Vector3 rightW, Vector3 upW)
            {
                var t = T; float length = Length;
                Vector3 cam = t.InverseTransformPoint(camW);
                var vis = new float[B];
                int bestB = 0;
                for (int b = 0; b < B; b++)
                {
                    Vector3 pw = t.TransformPoint(rp[b]);
                    float gh; Vector3 gn;
                    bool under = PrimalWorld.GroundHeight(pw, out gh, out gn) && pw.y < gh + 0.06f;
                    vis[b] = under ? -1f : Vector3.Dot(ro[b], (cam - rp[b]).normalized);
                    if (vis[b] > vis[bestB]) bestB = b;
                }
                float maxLen = 1.3f / Scale;
                int lo = bestB, hi = bestB; float len = 0f;
                for (int it = 0; it < B / 2 + 6; it++)
                {
                    int nl = (lo + B - 1) % B, nh = (hi + 1) % B;
                    bool okL = vis[nl] > 0.08f, okH = vis[nh] > 0.08f;
                    if (!okL && !okH && it > 8) break;
                    if (len > maxLen) break;
                    if (okL && (!okH || vis[nl] >= vis[nh]) || (!okL && !okH && vis[nl] > vis[nh])) { len += (rp[nl] - rp[lo]).magnitude; lo = nl; }
                    else { len += (rp[nh] - rp[hi]).magnitude; hi = nh; }
                }
                arc0 = lo; arcN = Mathf.Max(6, (hi - lo + B) % B);
                float per = 0f; for (int b = 0; b < B; b++) per += (rp[(b + 1) % B] - rp[b]).magnitude;
                arcEnd = Mathf.Lerp(0.6f, 0.82f, Mathf.Clamp01(len / Mathf.Max(1e-4f, per) * 2.2f));
                // baslangic: ekranda sol-ust uc (sag el kendine dogru ceker)
                Vector3 pa = t.TransformPoint(rp[arc0]) - camW, pb = t.TransformPoint(rp[(arc0 + arcN) % B]) - camW;
                arcRev = Vector3.Dot(pa, rightW) - Vector3.Dot(pa, upW) > Vector3.Dot(pb, rightW) - Vector3.Dot(pb, upW);
                for (int b = 0; b < B; b++)
                {
                    int k = (b - arc0 + B) % B;
                    if (k <= arcN) { float s = k / (float)arcN; rs[b] = (arcRev ? 1f - s : s) * arcEnd; }
                    else
                    {
                        float h = (k - arcN) / (float)(B - arcN);          // gizli yay 0..1
                        float e = 1f - Mathf.Abs(h * 2f - 1f);              // uclar 0, orta 1
                        // baslangic ucundan devam eden taraf da ancak sonda acilir
                        rs[b] = Mathf.Lerp(arcEnd, 1f, 0.15f + 0.85f * e);
                    }
                }
                // c15b: govdeden cok disari tasan dilimler (sirt plakasi, boynuz) en sonda ayrilir: bicak onlara varmadan plakada kara bir
                // catlak aciliyordu
                if (medR > 0f)
                    for (int b = 0; b < B; b++)
                    {
                        float ex = rr[b] / medR;
                        if (ex > 1.35f) rs[b] = Mathf.Lerp(rs[b], Mathf.Max(rs[b], 0.97f), Sm((ex - 1.35f) / 0.5f));
                    }
                // yumusat (komsu dilimler arasi sicrama olmasin)
                for (int it = 0; it < 3; it++)
                {
                    float prev = rs[B - 1], first = rs[0];
                    for (int b = 0; b < B; b++) { float cur = rs[b]; rs[b] = 0.25f * prev + 0.5f * cur + 0.25f * (b + 1 < B ? rs[b + 1] : first); prev = cur; }
                }
                // mentese: yayin ortasinin karsisi
                int mid = (arc0 + arcN / 2) % B, opp = (mid + B / 2) % B;
                H = rp[opp];
                Vector3 d = rp[mid] - H; d -= N * Vector3.Dot(d, N);
                float span = Mathf.Max(1e-4f, d.magnitude); d /= span;
                axis = Vector3.Cross(d, N).normalized;
                gapMax = Mathf.Clamp(0.34f * R * Scale, 0.05f, 0.24f) / Scale;
                thetaMax = Mathf.Min(0.75f * gapMax / span, 0.3f);
                // parcanin uzak ucu yere girmesin
                Vector3 farW = t.TransformPoint(C + N * length);
                Vector3 dn = t.TransformDirection(Vector3.Cross(axis, N));       // donunce uzak ucun gidecegi yon
                float g2; Vector3 gn2;
                if (dn.y < -0.05f)
                {
                    float clear = PrimalWorld.GroundHeight(farW, out g2, out gn2) ? Mathf.Max(0f, farW.y - g2 - R * Scale * 0.5f) + 0.05f : 1f;
                    thetaMax = Mathf.Min(thetaMax, clear / Mathf.Max(0.05f, length * Scale * -dn.y));
                }
                theta = pull = 0f; spanL = span;
                HasRim = true;
            }

            float BinOf(Vector3 q)
            {
                float a = Mathf.Atan2(Vector3.Dot(q, w), Vector3.Dot(q, u)) / (2f * Mathf.PI);
                if (a < 0f) a += 1f;
                return a * B;
            }

            float Samp(float[] a, float bin) { int i = (int)bin; float f = bin - i; i %= B; return a[i] + (a[(i + 1) % B] - a[i]) * f; }

            public void AddPart(Transform parent, Mesh m, Material[] mats, bool cap, bool piece, int layer, Renderer source, Vector3[] orig = null, bool[] rimV = null)
            {
                var p = new Part { M = m, Cap = cap, Piece = piece, V = m.vertices };
                p.O = (Vector3[])p.V.Clone();
                p.Org = orig != null && orig.Length == p.V.Length ? orig : p.V;
                p.Go = new GameObject(piece ? (cap ? "CutPieceFlesh" : "CutPiece") : (cap ? "CutBodyFlesh" : "CutBody"));
                p.Go.layer = layer;
                p.Go.transform.SetParent(parent, false);
                p.Go.AddComponent<MeshFilter>().sharedMesh = m;
                p.Mr = p.Go.AddComponent<MeshRenderer>();
                p.Mr.sharedMaterials = mats;
                if (source != null) { p.Mr.shadowCastingMode = source.shadowCastingMode; p.Mr.receiveShadows = source.receiveShadows; src = source; }
                int n = p.V.Length;
                p.Bin = new float[n]; p.D = new float[n]; p.Rho = new float[n];
                var act = new List<int>();
                for (int i = 0; i < n; i++)
                {
                    Vector3 q = p.V[i] - C; float d = Vector3.Dot(q, N); q -= N * d;
                    p.D[i] = d; p.Bin[i] = BinOf(q);
                    p.Rho[i] = q.magnitude / Mathf.Max(1e-5f, Samp(rr, p.Bin[i]));
                    if (piece || (Mathf.Abs(d) < 0.16f * R && p.Rho[i] < 1.35f) || (p.Org[i] - p.V[i]).sqrMagnitude > 1e-12f) act.Add(i);
                }
                p.Act = act.ToArray();
                if (cap)
                {
                    // kesilmemis yerde kapak gorunmesin: kendi tarafinin icine (deri altina) cekilip biraz kuculur. Eskiden kapak
                    // kenari deri yuzeyinde durdugu icin kesilecek yer bicak gelmeden ince bir et cizgisi olarak gorunuyordu.
                    float sgn = piece ? 1f : -1f, depth = Mathf.Max(0.06f * R, Mathf.Min(0.012f / Scale, 0.15f * R));   // c15b: ince kuyrukta kapak derin kalip deri disina sivri ucgen tasiyordu
                    p.Hd = new Vector3[n];
                    for (int i = 0; i < n; i++) { Vector3 q = p.V[i] - C; q -= N * Vector3.Dot(q, N); p.Hd[i] = p.V[i] - q * 0.16f + N * (sgn * depth); }
                }
                if (rimV != null && rimV.Length == n) p.IsRim = rimV;
                if (rimV != null && rimV.Length == n)
                {
                    var rl = new List<int>(); for (int i = 0; i < n; i++) if (rimV[i]) rl.Add(i);
                    p.Rim = rl.ToArray();
                    p.Col0 = m.colors; if (p.Col0 == null || p.Col0.Length != n) { p.Col0 = null; p.Rim = null; }
                    else { p.ColW = (Color[])p.Col0.Clone(); p.RimCut = new bool[p.Rim.Length]; }
                }
                m.MarkDynamic();
                var bd = m.bounds; bd.Expand(gapMax * 4f); m.bounds = bd;
                if (piece && !cap) pieceSkin = p;
                parts.Add(p);
            }

            /// <summary>Kesim bakisi (planlanan goz) belli olunca: gorunen yay, baslangic ucu ve sol elin tutacagi yer o gozden yeniden secilir.</summary>
            public void Reaim(Vector3 camW, Vector3 rightW, Vector3 upW)
            {
                if (!HasRim) return;
                Arc(camW, rightW, upW);
                gripV = -1; PickGrip(camW, rightW);
                Apply(0f, 1f, 0f);
            }

            public void Hide(Renderer r) { if (r == null) return; r.forceRenderingOff = true; hidden.Add(r); }

            /// <summary>Sol elin kavrayacagi nokta: parcada, kesige yakin, kameraya bakan sol-ust taraf.</summary>
            public void PickGrip(Vector3 camW, Vector3 rightW)
            {
                if (pieceSkin == null) return;
                // parca sagdaysa alttan kavrar: sol kol yarigin onunden gecmesin
                float cr = Mathf.Clamp01(Vector3.Dot(T.TransformDirection(N).normalized, rightW) * 2f), upK = Mathf.Lerp(0.5f, 0f, cr);
                Vector3 cam = T.InverseTransformPoint(camW), rt = T.InverseTransformDirection(rightW), up = T.InverseTransformDirection(Vector3.up);
                var nm = pieceSkin.M.normals; float best = -1e9f;
                float want = Mathf.Min(0.75f * R, 0.3f / Scale) + 0.04f / Scale;
                want = Mathf.Lerp(want, Mathf.Max(want, Mathf.Min(0.34f / Scale, 0.6f * Length)), cr);   // iki el arasinda yer kalsin
                for (int i = 0; i < pieceSkin.V.Length; i += 2)
                {
                    Vector3 v = pieceSkin.V[i]; float d = pieceSkin.D[i];
                    if (d < 0.2f * want) continue;
                    Vector3 tc = (cam - v).normalized;
                    float f = Vector3.Dot(nm[i], tc);
                    if (f < 0.25f) continue;
                    float sc = f + upK * Vector3.Dot(nm[i], up) - 1.4f * Mathf.Abs(d - want) * Scale / 0.3f - 0.5f * Vector3.Dot(v - C, rt) / Mathf.Max(R, 1e-4f) - 0.35f * Vector3.Distance(v, rp[(arc0 + arcN / 2) % B]) * Scale
                               - 3f * Mathf.Max(0f, Vector3.Distance(v, cam) * Scale - 0.6f);   // kol boyunda (bos havaya uzanmasin)
                    if (sc > best) { best = sc; gripV = i; gripN = nm[i]; }
                }
                if (gripV < 0) return;
                // avuc alti (r1) ve gerilen cevre (r2)
                gC = pieceSkin.V[gripV]; gripN = gripN.normalized;
                gT = Vector3.ProjectOnPlane(C - gC, gripN); gT = gT.sqrMagnitude > 1e-10f ? gT.normalized : Vector3.Cross(gripN, N).normalized;
                float r1 = 0.06f / Scale, r2 = Mathf.Max(0.22f / Scale, 0.9f * R);
                var li = new List<int>(); var lw = new List<float>(); var lw2 = new List<float>();
                for (int i = 0; i < pieceSkin.V.Length; i++)
                {
                    Vector3 dv = pieceSkin.V[i] - gC; float dd = dv.magnitude;
                    if (dd > r2) continue;
                    // ayni yuzdeki koseler (karsi taraftaki deri cekilmesin)
                    if (Vector3.Dot(nm[i], gripN) < -0.2f && dd > r1 * 0.5f) continue;
                    float a = dd / r1, b = dd / r2;
                    li.Add(i); lw.Add(Mathf.Exp(-a * a * 1.6f)); lw2.Add((1f - b) * (1f - b));
                }
                gI = li.ToArray(); gW = lw.ToArray(); gW2 = lw2.ToArray();
            }

            public bool Grip(out Vector3 p, out Vector3 n)
            {
                if (pieceSkin == null || gripV < 0) { p = T.TransformPoint(fbP) - T.TransformDirection(fbDir) * 0.24f; n = T.TransformDirection(fbOut); return !HasRim; }
                p = T.TransformPoint(pieceSkin.O[gripV]); n = T.TransformDirection(gripN).normalized; return true;
            }

            static float Sm(float x) { x = x < 0f ? 0f : (x > 1f ? 1f : x); return x * x * (3f - 2f * x); }

            /// <summary>Kesigin su anki ucu (0..1 ilerleme): dunya konumu, yuzey disi, ilerleme yonu.</summary>
            public void Front(float prog, out Vector3 p, out Vector3 outW, out Vector3 tan)
            {
                if (!HasRim)
                {
                    p = T.TransformPoint(fbP + fbDir * ((Mathf.Clamp01(prog) - 0.5f) * 0.3f / Scale));
                    outW = T.TransformDirection(fbOut).normalized; tan = T.TransformDirection(fbDir).normalized; return;
                }
                float s = Mathf.Clamp01(prog / arcEnd);
                if (arcRev) s = 1f - s;
                float f = arc0 + s * arcN; int i = (int)f; f -= i;
                Vector3 a = rk[i % B], b = rk[(i + 1) % B];
                p = T.TransformPoint(Vector3.Lerp(a, b, f));
                outW = T.TransformDirection(Vector3.Lerp(ro[i % B], ro[(i + 1) % B], f)).normalized;
                tan = T.TransformDirection((rk[(i + 2) % B] - rk[(i + B - 2) % B]) * (arcRev ? -1f : 1f)).normalized;
            }

            /// <summary>Yarik ve parca pozu. prog: kesim 0..1, hold: acik tutma 0..1 (birakinca kapanir), tug: cekme nabzi.</summary>
            public void Apply(float prog, float hold, float tug, float grab = 0f, float stretch = 0f)
            {
                Open = prog * hold;
                if (!HasRim) return;
                if (src != null)
                {
                    if (mpb == null) mpb = new MaterialPropertyBlock();
                    src.GetPropertyBlock(mpb);
                }
                for (int b = 0; b < B; b++) op[b] = Sm((prog * 1.14f - rs[b]) / 0.14f);
                float f = (0.3f * Sm(prog / 0.18f) + 0.7f * prog) * hold * (1f + 0.22f * tug);
                theta = thetaMax * f;
                pull = Mathf.Max(0f, gapMax * f - thetaMax * f * spanL);
                float oc = Sm((prog - 0.35f) / 0.6f);
                Quaternion q = Quaternion.AngleAxis(theta * Mathf.Rad2Deg, axis);
                float lip = Mathf.Min(0.07f * R, 0.028f / Scale) * hold, back = Mathf.Min(0.07f * R, 0.03f / Scale) * hold * Sm(prog / 0.1f) * (1f - Sm((prog - 0.93f) / 0.07f));
                lip *= 1f - Sm((prog - 0.93f) / 0.07f);
                float lw = 1f / Mathf.Max(1e-5f, 0.15f * R), cw = 1f / Mathf.Max(1e-5f, 0.85f * R);
                float sep = 0.004f / Scale;
                foreach (var p in parts)
                {
                    var V = p.V; var O = p.O; var Bn = p.Bin; var D = p.D; var Og = p.Org;
                    foreach (int i in p.Act)
                    {
                        float o = Samp(op, Bn[i]);
                        Vector3 v = Og == V ? V[i] : Vector3.Lerp(Og[i], V[i], Sm(o * 1.8f));
                        float d = D[i], ad = d < 0f ? -d : d;
                        float edge = p.Cap ? Sm((p.Rho[i] - 0.8f) * 5f) : Sm(1f - ad * lw);
                        if (p.Cap) o = Mathf.Lerp(oc * (0.3f + 0.7f * o), o, Sm(p.Rho[i]));
                        Vector3 r = v;
                        if (p.Piece)
                        {
                            float k = p.Cap ? o : Mathf.Lerp(Sm(ad * cw), 1f, o);
                            // kenar koseleri (orn. sirt plakasini kesen sinir duzlemden uzakta olabilir) bicak gelene dek govdedeki
                            // esleriyle ayni yerde kalir: eskiden plakada bicagin onunde kara bir catlak aciliyordu
                            if (p.IsRim != null && p.IsRim[i]) k = Mathf.Min(k, o);
                            r += ((H + q * (v - H) + N * pull) - v) * k;
                        }
                        else r -= N * (back * o * edge);
                        if (edge > 0f)
                        {
                            int bi = ((int)(Bn[i] + 0.5f)) % B;
                            // c15b: kapak kenari yalniz yarik tam acilinca disa kivrilir; yari acik dilimde disari itilen kapak kenari kapali
                            // derinin ustune sivri, soluk (yag rengi) ucgenler olarak tasiyordu
                            r += ro[bi] * (lip * (p.Cap ? Sm((o - 0.55f) / 0.45f) : o) * edge);
                        }
                        if (p.Cap)
                        {
                            // acilmamis yerde kapak deri altinda; acildikca yerine gelir ve iki kapak birbirinden ayrilir (z-kavgasi yok)
                            float hv = 1f - Sm(o * 5f);   // c15b: kapak, yarik acilmadan yerine gelir (yari gizli kapakla deri arasindan zemin gorunuyordu)
                            r += (p.Hd[i] - V[i]) * hv + N * ((p.Piece ? sep : -sep) * Sm(o * 3f));
                        }
                        O[i] = r;
                    }
                    // sol elin kavradigi deri (yalniz parcanin derisi): avuc altinda toplanip kalkar, cevresi ele dogru gerilir
                    if (p == pieceSkin && gI != null && (grab > 0f || stretch > 0f))
                    {
                        float lift = 0.016f / Scale * grab, pinch = 0.38f * grab, pul = 0.034f / Scale * stretch;
                        Vector3 pd = (N * 0.8f + gripN * 0.45f).normalized;
                        for (int k = 0; k < gI.Length; k++)
                        {
                            int i = gI[k];
                            Vector3 dv = V[i] - gC; dv -= gripN * Vector3.Dot(dv, gripN);
                            O[i] += q * (gripN * (lift * gW[k]) - dv * (pinch * gW[k]) + pd * (pul * (0.35f * gW2[k] + 0.65f * gW[k])));
                        }
                    }
                    if (p.Rim != null)
                    {
                        bool ch = false;
                        for (int k = 0; k < p.Rim.Length; k++)
                        {
                            int i = p.Rim[k];
                            bool cut = Samp(op, Bn[i]) > 0.22f;
                            if (cut == p.RimCut[k]) continue;
                            p.RimCut[k] = cut; ch = true;
                            var c0 = p.Col0[i]; if (cut) c0.a = Mathf.Max(c0.a, RimAlpha);
                            p.ColW[i] = c0;
                        }
                        if (ch) p.M.SetColors(p.ColW);
                    }
                    p.M.SetVertices(O);
                    if (!p.Cap && mpb != null) p.Mr.SetPropertyBlock(mpb);
                }
            }

            /// <summary>Parcanin su anki kati donusumu (dunya): asil parca ayni pozdan baslasin.</summary>
            public void PieceTransform(ref Vector3 pos, ref Quaternion rot)
            {
                if (!HasRim) return;
                Quaternion q = Quaternion.AngleAxis(theta * Mathf.Rad2Deg, axis);
                Vector3 l = T.InverseTransformPoint(pos);
                pos = T.TransformPoint(H + q * (l - H) + N * pull);
                rot = T.rotation * q * Quaternion.Inverse(T.rotation) * rot;
            }

            public void Dispose()
            {
                foreach (var r in hidden) if (r != null) r.forceRenderingOff = false;
                hidden.Clear();
                foreach (var p in parts) { if (p.Go != null) Object.Destroy(p.Go); if (p.M != null) Object.Destroy(p.M); }
                parts.Clear(); pieceSkin = null;
            }
        }

        Rigidbody frozenRb;
        /// <summary>Kesim basladiginda les yerinde durur: statige cevrilen lesin dis bukey kabugu yerde yuvarlanip kesilen yeri
        /// bicagin altindan kaciriyordu. Tasimak icin tutulunca (PrimalCarry.Grab) cozulur.</summary>
        void Freeze()
        {
            var rb = GetComponent<Rigidbody>();
            if (rb == null || rb.isKinematic) return;
            rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
            rb.isKinematic = true; frozenRb = rb;
        }

        public void Unfreeze()
        {
            if (frozenRb != null) { frozenRb.isKinematic = false; frozenRb.WakeUp(); }
            frozenRb = null;
        }

        void OrigOf(List<int> map, Vector3[] restKeep, HashSet<int> rim, out Vector3[] org, out bool[] isRim)
        {
            org = new Vector3[map.Count]; isRim = new bool[map.Count];
            for (int i = 0; i < map.Count; i++) { int v = map[i]; org[i] = restKeep[v]; isRim[i] = rim != null && rim.Contains(wid[v]); }
        }

        public int CutNumber { get { return cutNo; } }
        public Transform MeshSpace { get { return meshT != null ? meshT : transform; } }

        /// <summary>Kesimin gorsel onizlemesini kurar (secim Cut ile ayni). Les tablolari degismeden birakilir; yalniz skinli les
        /// statige cevrilir (Cut zaten ilk is bunu yapardi).</summary>
        public CutPreview BuildPreview(Region r, Vector3 hitPoint, Vector3 hitNormal, Transform cam)
        {
            if (!Ready || r == null || r.Cut || (r.Kind == Kind.Torso && TorsoBlocked)) return null;
            if (skinned) ConvertToStatic();
            Freeze();
            Bake(true);
            var pv = new CutPreview { Reg = r, CutNo = cutNo };
            int av = NearestAlive(hitPoint, r);
            var restKeep = (Vector3[])rest.Clone(); var wposKeep = (Vector3[])wpos.Clone();
            var furKeep = new List<int>(noFur);
            try
            {
                if (av < 0) { pv.Fallback(MeshSpace, hitPoint, hitNormal, cam.right); return pv; }
                AimVertex = av;
                var absorbed = new List<Region>(); List<int> sel; float own;
                if (r.Kind == Kind.Torso) sel = TorsoSel(r, av, TorsoTarget(r), absorbed, out own);
                else sel = RegionTris(r);
                if (sel.Count > 0) SmoothSel(sel, r);
                if (sel.Count > 0) AbsorbIslands(sel);
                if (sel.Count == 0) { pv.Fallback(MeshSpace, hitPoint, hitNormal, cam.right); return pv; }
                var parts = PartsFor(r, sel, absorbed);
                var loops = Boundary(sel, !converted);
                CleanNearRim(sel, FlattenRim(loops), loops, parts);
                // bu kesimin ana kenari
                List<int> main = null; float bestLen = 0f;
                var subs = new List<List<int>>();
                foreach (var l in loops)
                {
                    if (!l.Age.Contains(int.MaxValue)) continue;      // yalniz eski agiz
                    foreach (var ch in Chains(l))
                    {
                        subs.Clear(); var poly = new List<int>();
                        SplitChain(l, ch, subs, poly);
                        float pl = 0f;
                        for (int i = 0; i < poly.Count; i++) pl += (rest[poly[i]] - rest[poly[(i + 1) % poly.Count]]).magnitude;
                        if (poly.Count >= 5 && pl > bestLen) { bestLen = pl; main = poly; }
                    }
                }
                var selSet = new bool[dead.Length];
                Vector3 pc = Vector3.zero; foreach (int t in sel) { selSet[t] = true; pc += rest[tris[3 * t]]; } pc /= sel.Count;
                var bodyT = new List<int>(); Vector3 bc = Vector3.zero;
                for (int t = 0; t < dead.Length; t++) if (!dead[t] && !selSet[t]) { bodyT.Add(t); bc += rest[tris[3 * t]]; }
                if (main == null || bodyT.Count < 8) { pv.Fallback(MeshSpace, hitPoint, hitNormal, cam.right); return pv; }
                bc /= bodyT.Count;
                var pts = new List<Vector3>(); foreach (int v in main) pts.Add(rest[v]);
                Vector3 mc = Vector3.zero; foreach (var p in pts) mc += p; mc /= pts.Count;
                float ext = 0f; Vector3 pd = (pc - mc).normalized;
                foreach (int t in sel) ext = Mathf.Max(ext, Vector3.Dot(rest[tris[3 * t]] - mc, pd));
                if (!pv.SetRim(MeshSpace, pts, pc, cam.position, cam.right, cam.up, ext)) { pv.Fallback(MeshSpace, hitPoint, hitNormal, cam.right); return pv; }

                var rim = RimWids(loops);
                var bodyParts = AliveParts();
                if (bodyParts != null && parts != null)
                    for (int s = 0; s < bodyParts.Length; s++)
                        if (bodyParts[s] != null && s < parts.Length && parts[s] != null) { var h = new HashSet<int>(parts[s]); bodyParts[s].RemoveAll(x => h.Contains(x)); }
                var mats = rend.sharedMaterials; int layer = rend.gameObject.layer;
                // kesim cizgisi bicak gelmeden gorunmesin: mesh'ler duzlestirilmis kenarla kurulur ama her kose kesimden onceki
                // yerini (Org) ve kenar kurk alfasini ayrica bilir; Apply ikisini bicak gecince degistirir.
                var map = new List<int>();
                var mB = Compose(bodyT, bodyParts, false, Vector3.zero, "CutBody", null, map);
                Vector3[] oB; bool[] rB; OrigOf(map, restKeep, rim, out oB, out rB);
                pv.AddPart(MeshSpace, mB, mats, false, false, layer, rend, oB, rB);
                var mP = Compose(sel, parts, false, Vector3.zero, "CutPiece", null, map);
                Vector3[] oP; bool[] rP; OrigOf(map, restKeep, rim, out oP, out rP);
                pv.AddPart(MeshSpace, mP, mats, false, true, layer, rend, oP, rP);
                var cbP = new CapBuf(); BuildCap(loops, rest, Vector3.zero, cbP, pc, Matrix4x4.identity);
                var cbB = new CapBuf(); BuildCap(Boundary(bodyT, !converted), rest, Vector3.zero, cbB, bc, Matrix4x4.identity);
                var cm = new[] { capMat };
                if (cbP.V.Count > 0) pv.AddPart(MeshSpace, MakeCapMesh(cbP, "CutPieceFlesh"), cm, true, true, layer, null);
                if (cbB.V.Count > 0) pv.AddPart(MeshSpace, MakeCapMesh(cbB, "CutBodyFlesh"), cm, true, false, layer, null);
                pv.Hide(rend);
                var oldCap = MeshSpace.Find("Cut"); if (oldCap != null) pv.Hide(oldCap.GetComponent<Renderer>());
                pv.PickGrip(cam.position, cam.right);
                pv.Apply(0f, 1f, 0f);
                return pv;
            }
            finally
            {
                System.Array.Copy(restKeep, rest, rest.Length); System.Array.Copy(wposKeep, wpos, wpos.Length);
                noFur.Clear(); foreach (int f in furKeep) noFur.Add(f);
            }
        }
    }
}
