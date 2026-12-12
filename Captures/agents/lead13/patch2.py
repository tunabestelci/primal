def rd(p):
    raw=open(p,'rb').read(); b=raw.startswith(b'\xef\xbb\xbf'); s=raw.decode('utf-8-sig'); c='\r\n' in s
    return s.replace('\r\n','\n'),b,c
def wr(p,s,b,c):
    if c: s=s.replace('\n','\r\n')
    open(p,'wb').write((b'\xef\xbb\xbf' if b else b'')+s.encode('utf-8'))
def rep(s,o,n):
    assert s.count(o)==1,(s.count(o),o); return s.replace(o,n)
p='Assets/_Game/Art/Shaders/PrimalBlood.shader'; s,b,c=rd(p)
s=rep(s,'= (0.3, 0.0, 0.035, 1)','= (0.32, 0.0, 0.055, 1)')
s=rep(s,'''                    float ang = atan2(p.y, p.x);
                    float r = length(p);
                    float lobes = vn(float2(ang * 1.6 + seed * 7.0, seed * 3.0)) * 0.42 + vn(float2(ang * 4.5 + seed * 11.0, seed)) * 0.18;
                    float edge = (0.42 + lobes * 0.55) * saturate(_Params.w);
''','''                    float r = length(p);
                    float2 dir = p / max(r, 1e-4);      // aci yerine yon: atan2 dikisindeki duz kesik olmaz
                    float lobes = vn(dir * 1.3 + seed * 7.0) * 0.42 + vn(dir * 3.4 + seed * 11.0) * 0.2;
                    // solma saydamlikla degil kuculerek: yari saydam kirmizi cimen ustunde camur kahvesine donuyordu
                    float edge = (0.42 + lobes * 0.55) * saturate(_Params.w) * lerp(0.35, 1.0, _Params.x);
''')
s=rep(s,'* (half)_Params.x;\n                    clip(a - 0.02h);','* (half)smoothstep(0.0, 0.2, _Params.x);\n                    clip(a - 0.02h);')
s=rep(s,'vn(p * 6.0 + seed + 5.0) - 0.5) * 0.25);','vn(p * 6.0 + seed + 5.0) - 0.5) * 0.13);')
s=rep(s,'half3(0.11, 0.0, 0.02)','half3(0.12, 0.0, 0.03)')
s=rep(s,'* gl * 1.7h * sh;','* gl * (_Mode > 0.5 && _Mode < 1.5 ? 0.9h : 1.7h) * sh;')
wr(p,s,b,c)
p='Assets/_Game/Scripts/Runtime/Gameplay/PrimalFx.cs'; s,b,c=rd(p)
s=rep(s,'        class Decal { public Transform T;','        class Decal { public Mesh M; public float Fit; public Transform T;')
s=rep(s,'go.AddComponent<MeshFilter>().sharedMesh = decalMesh;','var dm = Instantiate(decalMesh);\n                go.AddComponent<MeshFilter>().sharedMesh = dm;')
s=rep(s,'d = new Decal { T = go.transform, R = mr };','d = new Decal { T = go.transform, R = mr, M = dm };')
s=rep(s,'o.Size = Mathf.Min(o.Size * 1.12f + size * 0.2f, 1.2f); return; }','o.Size = Mathf.Min(o.Size * 1.12f + size * 0.2f, 1.2f); if (o.Size > o.Fit * 1.08f) Conform(o); return; }')
s=rep(s,'''            d.T.localScale = Vector3.one * 0.001f;
            d.R.enabled = false;
            d.T.gameObject.SetActive(true);
        }
''','''            d.T.localScale = Vector3.one * 0.001f;
            Conform(d);
            d.R.enabled = false;
            d.T.gameObject.SetActive(true);
        }

        const int DecalGrid = 6;
        static readonly Vector3[] dv = new Vector3[(DecalGrid + 1) * (DecalGrid + 1)], dn = new Vector3[(DecalGrid + 1) * (DecalGrid + 1)];

        /// <summary>Lekeyi zemine giydirir: duz kare engebeli zemine batip duz bir cizgiyle kesiliyordu.</summary>
        static void Conform(Decal d)
        {
            d.Fit = d.Size;
            float s = Mathf.Max(0.01f, d.Size * 2f);
            Quaternion q = d.T.rotation, iq = Quaternion.Inverse(q);
            Vector3 up = q * Vector3.up, c = d.T.position;
            for (int z = 0, k = 0; z <= DecalGrid; z++)
                for (int x = 0; x <= DecalGrid; x++, k++)
                {
                    float lx = (float)x / DecalGrid - 0.5f, lz = (float)z / DecalGrid - 0.5f, h = 0f;
                    Vector3 w = c + q * new Vector3(lx * s, 0f, lz * s), n = up;
                    RaycastHit hit;
                    if (Physics.Raycast(w + up * 0.6f, -up, out hit, 1.4f, PrimalLayers.GroundMask, QueryTriggerInteraction.Ignore))
                    { h = Vector3.Dot(hit.point - w, up) + 0.015f; n = hit.normal; }
                    Vector3 ln = iq * n;
                    dv[k] = new Vector3(lx, h, lz);
                    dn[k] = new Vector3(ln.x * s, ln.y, ln.z * s).normalized;      // olcek (s,1,s): ters-devrik normal donusumu
                }
            d.M.vertices = dv; d.M.normals = dn;
            d.M.RecalculateBounds();
        }
''')
s=rep(s,'new Vector4(fade * 0.95f, dry,','new Vector4(fade, dry,')
i=s.index('            var m = new Mesh { name = "FxBloodDecal" };'); j=s.index('            m.RecalculateBounds();\n            return m;',i)
s=s[:i]+'''            var m = new Mesh { name = "FxBloodDecal" };
            int g = DecalGrid, n = g + 1;
            var v = new Vector3[n * n]; var uv = new Vector2[n * n]; var nr = new Vector3[n * n]; var col = new Color32[n * n];
            for (int z = 0, k = 0; z < n; z++)
                for (int x = 0; x < n; x++, k++)
                {
                    uv[k] = new Vector2((float)x / g, (float)z / g);
                    v[k] = new Vector3(uv[k].x - 0.5f, 0f, uv[k].y - 0.5f);
                    nr[k] = Vector3.up; col[k] = new Color32(255, 255, 255, 255);
                }
            var t = new int[g * g * 6];
            for (int z = 0, k = 0; z < g; z++)
                for (int x = 0; x < g; x++)
                {
                    int a = z * n + x;
                    t[k++] = a; t[k++] = a + n; t[k++] = a + 1;
                    t[k++] = a + 1; t[k++] = a + n; t[k++] = a + n + 1;
                }
            m.vertices = v; m.uv = uv; m.normals = nr; m.colors32 = col; m.triangles = t;
'''+s[j:]
wr(p,s,b,c)
