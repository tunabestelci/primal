using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Primal.Art
{
    /// <summary>
    /// Duz golgeli (her ucgenin kendi koseleri olan) low-poly mesh ureticisi.
    /// Vertex rengi = yuzey rengi, vertex alfa = ruzgar maskesi.
    /// </summary>
    public class FlatMeshBuilder
    {
        readonly List<Vector3> _verts = new List<Vector3>();
        readonly List<Vector3> _normals = new List<Vector3>();
        readonly List<Color> _colors = new List<Color>();
        readonly List<int> _tris = new List<int>();

        public int VertexCount => _verts.Count;

        /// <summary>Saat yonunde (disaridan bakinca) ucgen ekler.</summary>
        public void AddTri(Vector3 a, Vector3 b, Vector3 c, Color color, float windA = 0f, float windB = 0f, float windC = 0f)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-12f) return;
            n.Normalize();
            AddTri(a, b, c, color, n, windA, windB, windC);
        }

        /// <summary>Ozel normal ile ucgen (cimen gibi yukari bakan normaller icin).</summary>
        public void AddTri(Vector3 a, Vector3 b, Vector3 c, Color color, Vector3 normal, float windA, float windB, float windC)
        {
            int i = _verts.Count;
            _verts.Add(a); _verts.Add(b); _verts.Add(c);
            _normals.Add(normal); _normals.Add(normal); _normals.Add(normal);
            color.a = windA; _colors.Add(color);
            color.a = windB; _colors.Add(color);
            color.a = windC; _colors.Add(color);
            _tris.Add(i); _tris.Add(i + 1); _tris.Add(i + 2);
        }

        /// <summary>Uclari farkli renkli ucgen (cimen yapragi gradyani icin).</summary>
        public void AddTriColors(Vector3 a, Vector3 b, Vector3 c, Color ca, Color cb, Color cc, Vector3 normal, float windA, float windB, float windC)
        {
            int i = _verts.Count;
            _verts.Add(a); _verts.Add(b); _verts.Add(c);
            _normals.Add(normal); _normals.Add(normal); _normals.Add(normal);
            ca.a = windA; cb.a = windB; cc.a = windC;
            _colors.Add(ca); _colors.Add(cb); _colors.Add(cc);
            _tris.Add(i); _tris.Add(i + 1); _tris.Add(i + 2);
        }

        public void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color, float wa = 0, float wb = 0, float wc = 0, float wd = 0)
        {
            AddTri(a, b, c, color, wa, wb, wc);
            AddTri(a, c, d, color, wa, wc, wd);
        }

        /// <summary>Baska bir builder'in icerigini donusumle ekler.</summary>
        public void Append(FlatMeshBuilder other, Matrix4x4 m)
        {
            int baseIndex = _verts.Count;
            for (int i = 0; i < other._verts.Count; i++)
            {
                _verts.Add(m.MultiplyPoint3x4(other._verts[i]));
                _normals.Add(m.MultiplyVector(other._normals[i]).normalized);
                _colors.Add(other._colors[i]);
            }
            for (int i = 0; i < other._tris.Count; i++) _tris.Add(baseIndex + other._tris[i]);
        }

        public Mesh ToMesh(string name)
        {
            var mesh = new Mesh { name = name };
            if (_verts.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(_verts);
            mesh.SetNormals(_normals);
            mesh.SetColors(_colors);
            mesh.SetTriangles(_tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        // ------------------------------------------------------------------
        // Hazir sekiller

        /// <summary>Kesik koni / prizma (govde, kutuk). Tabani y0, tepesi y1.</summary>
        public void AddFrustum(Vector3 basePos, float r0, float r1, float height, int sides, Color color, System.Random rng,
            float jitter = 0f, float wind0 = 0f, float wind1 = 0f, bool capTop = true, bool capBottom = false, Vector3 lean = default)
        {
            var bottom = new Vector3[sides];
            var top = new Vector3[sides];
            float offset = (float)rng.NextDouble() * Mathf.PI * 2f;
            for (int i = 0; i < sides; i++)
            {
                float a = offset + i * Mathf.PI * 2f / sides;
                var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                float j0 = 1f + ((float)rng.NextDouble() - 0.5f) * jitter;
                float j1 = 1f + ((float)rng.NextDouble() - 0.5f) * jitter;
                bottom[i] = basePos + dir * r0 * j0;
                top[i] = basePos + dir * r1 * j1 + Vector3.up * height + lean;
            }
            for (int i = 0; i < sides; i++)
            {
                int n = (i + 1) % sides;
                var c = PrimalPalette.Vary(color, 0.05f, rng);
                AddTri(bottom[i], top[i], top[n], c, wind0, wind1, wind1);
                AddTri(bottom[i], top[n], bottom[n], c, wind0, wind1, wind0);
            }
            if (capTop && r1 > 0.001f)
            {
                var center = basePos + Vector3.up * height + lean;
                for (int i = 0; i < sides; i++)
                    AddTri(center, top[(i + 1) % sides], top[i], color, wind1, wind1, wind1);
            }
            if (capBottom)
            {
                for (int i = 0; i < sides; i++)
                    AddTri(basePos, bottom[i], bottom[(i + 1) % sides], color, wind0, wind0, wind0);
            }
        }

        /// <summary>Koni (cam agaci katmani). Etek kenari hafif asagi sarkik.</summary>
        public void AddCone(Vector3 basePos, float radius, float height, int sides, Color color, System.Random rng,
            float jitter, float windBase, float windTip, float droop = 0.15f)
        {
            var rim = new Vector3[sides];
            float offset = (float)rng.NextDouble() * Mathf.PI * 2f;
            for (int i = 0; i < sides; i++)
            {
                float a = offset + i * Mathf.PI * 2f / sides;
                float r = radius * (1f + ((float)rng.NextDouble() - 0.5f) * jitter);
                float dy = -droop * radius * (float)rng.NextDouble();
                rim[i] = basePos + new Vector3(Mathf.Cos(a) * r, dy, Mathf.Sin(a) * r);
            }
            var tip = basePos + Vector3.up * height + new Vector3(((float)rng.NextDouble() - 0.5f) * 0.15f, 0, ((float)rng.NextDouble() - 0.5f) * 0.15f);
            var underCenter = basePos + Vector3.up * (height * 0.18f);
            for (int i = 0; i < sides; i++)
            {
                int n = (i + 1) % sides;
                var c = PrimalPalette.Vary(color, 0.06f, rng);
                AddTri(rim[i], tip, rim[n], c, windBase, windTip, windBase);
                // alt yuz (yukaridan bakinca gorunmez, alttan golgeli gorunur)
                AddTri(rim[i], rim[n], underCenter, c * 0.8f, windBase, windBase, windBase);
            }
        }

        /// <summary>Puruzlu ikosfer (kaya, cali, yaprak obegi).</summary>
        public void AddBlob(Vector3 center, Vector3 scale, int subdivisions, float noise, System.Func<Vector3, Color> colorFn,
            System.Random rng, System.Func<Vector3, float> windFn = null)
        {
            Icosphere.Build(subdivisions, out var verts, out var tris);
            // Her kose icin kalici rastgele itme (ayni kose paylasan yuzeyler kopmasin diye)
            var disp = new Vector3[verts.Count];
            for (int i = 0; i < verts.Count; i++)
            {
                float k = 1f + ((float)rng.NextDouble() * 2f - 1f) * noise;
                var p = verts[i] * k;
                disp[i] = center + Vector3.Scale(p, scale);
            }
            for (int t = 0; t < tris.Count; t += 3)
            {
                var a = disp[tris[t]]; var b = disp[tris[t + 1]]; var c = disp[tris[t + 2]];
                var n = Vector3.Cross(b - a, c - a).normalized;
                var col = colorFn(n);
                float wa = windFn != null ? windFn(a) : 0f;
                float wb = windFn != null ? windFn(b) : 0f;
                float wc = windFn != null ? windFn(c) : 0f;
                AddTri(a, b, c, col, wa, wb, wc);
            }
        }
    }

    /// <summary>Basit ikosfer ureteci (birim yaricap).</summary>
    public static class Icosphere
    {
        public static void Build(int subdivisions, out List<Vector3> verts, out List<int> tris)
        {
            float t = (1f + Mathf.Sqrt(5f)) / 2f;
            verts = new List<Vector3>
            {
                new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
                new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
                new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1)
            };
            for (int i = 0; i < verts.Count; i++) verts[i] = verts[i].normalized;
            tris = new List<int>
            {
                0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11,
                1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9,
                4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1
            };
            var cache = new Dictionary<long, int>();
            for (int s = 0; s < subdivisions; s++)
            {
                var newTris = new List<int>();
                for (int i = 0; i < tris.Count; i += 3)
                {
                    int a = tris[i], b = tris[i + 1], c = tris[i + 2];
                    int ab = Mid(a, b, verts, cache), bc = Mid(b, c, verts, cache), ca = Mid(c, a, verts, cache);
                    newTris.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }
                tris = newTris;
            }
            // Not: bu siralamada Cross(b-a, c-a) disari bakar; FlatMeshBuilder kurali ile ayni.
        }

        static int Mid(int a, int b, List<Vector3> verts, Dictionary<long, int> cache)
        {
            long key = a < b ? ((long)a << 32) + b : ((long)b << 32) + a;
            if (cache.TryGetValue(key, out int idx)) return idx;
            verts.Add(((verts[a] + verts[b]) * 0.5f).normalized);
            idx = verts.Count - 1;
            cache[key] = idx;
            return idx;
        }
    }
}
