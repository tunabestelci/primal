p='Assets/_Game/Scripts/Runtime/Gameplay/PrimalWounds.cs'
raw=open(p,'rb').read(); bom=raw.startswith(b'\xef\xbb\xbf'); s=raw.decode('utf-8-sig'); crlf='\r\n' in s; s=s.replace('\r\n','\n')
a=s.index('        /// <summary>Goz koselerini bul:')
b=s.index('        // ------------------------------------------------------------------ damlama')
new='''        /// <summary>
        /// Goz kureleri: Blender eye_part her gozu ayri, kusursuz bir kure adasi (162 kose) olarak kurar; isik noktalari daha kucuk kurelerdir.
        /// Bas kemigine bagli ada ada gezilir, her yanda en buyuk kusursuz kure gozdur (renkten bagimsiz: sari gozlu turler de bulunur).
        /// </summary>
        public bool EyeRest(bool left, out Vector3 c, out float r)
        {
            c = Vector3.zero; r = 0f;
            FindRenderer();
            var smr = rend as SkinnedMeshRenderer;
            if (smr == null || smr.sharedMesh == null) return false;
            var m = smr.sharedMesh;
            Vector4[] e;
            if (!eyeCache.TryGetValue(m, out e))
            {
                e = FindEyeSpheres(m, smr.bones, smr.transform.InverseTransformDirection(transform.right));
                eyeCache[m] = e;
            }
            var ev = e[left ? 0 : 1];
            if (ev.w <= 0f) return false;
            c = ev; r = ev.w * 2.4f;      // cukur, goz kuresini ve isik noktalarini tamamen kaplar
            return true;
        }

        static int Root(int[] par, int a) { while (par[a] != a) { par[a] = par[par[a]]; a = par[a]; } return a; }

        /// <summary>[0] sol, [1] sag: xyz merkez, w yaricap (mesh uzayi); bulunamazsa w = 0.</summary>
        static Vector4[] FindEyeSpheres(Mesh m, Transform[] bones, Vector3 side)
        {
            var e = new Vector4[2];
            var v = m.vertices; var bw = m.boneWeights;
            int hi = -1;
            for (int k = 0; k < bones.Length; k++) if (bones[k] != null && bones[k].name == "Head") { hi = k; break; }
            if (hi < 0 || bw.Length != v.Length) return e;
            // ayni konumdaki koseler (normal/uv dikisleri) tek kose sayilir
            var weld = new int[v.Length]; var pts = new List<Vector3>(); var key = new Dictionary<Vector3, int>();
            for (int k = 0; k < v.Length; k++)
            {
                weld[k] = -1;
                if (bw[k].boneIndex0 != hi || bw[k].weight0 < 0.6f) continue;
                int id;
                if (!key.TryGetValue(v[k], out id)) { id = pts.Count; key[v[k]] = id; pts.Add(v[k]); }
                weld[k] = id;
            }
            var par = new int[pts.Count];
            for (int k = 0; k < par.Length; k++) par[k] = k;
            var tri = m.triangles;
            for (int k = 0; k + 2 < tri.Length; k += 3)
            {
                int a = weld[tri[k]], b = weld[tri[k + 1]], d = weld[tri[k + 2]];
                if (a >= 0 && b >= 0) par[Root(par, a)] = Root(par, b);
                if (b >= 0 && d >= 0) par[Root(par, b)] = Root(par, d);
            }
            var isl = new Dictionary<int, List<int>>();
            for (int k = 0; k < par.Length; k++)
            {
                int q = Root(par, k); List<int> l;
                if (!isl.TryGetValue(q, out l)) { l = new List<int>(); isl[q] = l; }
                l.Add(k);
            }
            foreach (var l in isl.Values)
            {
                if (l.Count < 100 || l.Count > 400) continue;
                Vector3 ce = Vector3.zero;
                foreach (int k in l) ce += pts[k];
                ce /= l.Count;
                float mn = float.MaxValue, mx = 0f;
                foreach (int k in l) { float q = (pts[k] - ce).magnitude; mn = Mathf.Min(mn, q); mx = Mathf.Max(mx, q); }
                if (mx <= 0f || (mx - mn) > mx * 0.1f) continue;      // kure degil
                int s = Vector3.Dot(ce, side) < 0f ? 0 : 1;
                if (mx > e[s].w) e[s] = new Vector4(ce.x, ce.y, ce.z, mx);
            }
            return e;
        }

'''
s=s[:a]+new+s[b:]
if crlf: s=s.replace('\n','\r\n')
open(p,'wb').write((b'\xef\xbb\xbf' if bom else b'')+s.encode('utf-8'))
p='Assets/_Game/Scripts/Editor/PrimalCarcassShots.cs'
raw=open(p,'rb').read(); bom=raw.startswith(b'\xef\xbb\xbf'); s=raw.decode('utf-8-sig'); crlf='\r\n' in s; s=s.replace('\r\n','\n')
old='            PrimalButcherShots.ShotDir("r13_eye.png", head.position + side * 0.05f, 0.5f * p.transform.lossyScale.x, side + fw * 0.25f + Vector3.up * 0.1f);\n'
assert s.count(old)==1
new2='''            Vector3 eyeC; float eyeR;
            var esmr = p.GetComponentInChildren<SkinnedMeshRenderer>();
            Vector3 eyeW = head.position;
            if (w.EyeRest(true, out eyeC, out eyeR))
            {
                int hb = System.Array.IndexOf(esmr.bones, head);
                if (hb >= 0) eyeW = head.TransformPoint(esmr.sharedMesh.bindposes[hb].MultiplyPoint3x4(eyeC));
            }
            PrimalButcherShots.ShotDir("r13_eye.png", eyeW, 0.32f * p.transform.lossyScale.x, side + fw * 0.2f + Vector3.up * 0.1f);
'''
s=s.replace(old,new2)
if crlf: s=s.replace('\n','\r\n')
open(p,'wb').write((b'\xef\xbb\xbf' if bom else b'')+s.encode('utf-8'))
