src=open('Captures/agents/blood/out/tune1.py').read(); exec(src[:src.index("S='Assets")])
S='Assets/_Game/Art/Shaders/'
p='Captures/agents/blood/out/patchh.py'
s=open(p,encoding='utf-8').read()
import re
i=s.index('            half3 scar = '); j=s.index('\n',i)
s=s[:i]+'''            half sl = dot(albedo, half3(0.35, 0.5, 0.15));
            half3 scar = lerp(albedo, sl * half3(1.45, 0.86, 0.62), 0.45h) * (half)(1.35 + 0.35 * nz) + half3(0.050, 0.024, 0.016);      // derinin kendi renginden acik, sicak iz'''+s[j:]
s=s.replace('hgt += mpr * r * 0.7 * (lip','hgt += mpr * r * 0.7 * smoothstep(2.0, 8.0, r * 0.05 / max(pxR, 1e-6)) * (lip',1)
open(p,'w',encoding='utf-8').write(s)
ed(S+'PrimalCreature.shader',[('saturate(dot(n, normalize(bl.direction + bv)));','saturate(dot(normalize(n + nG), normalize(bl.direction + bv)));')])
ed(S+'PrimalBlood.shader',[('lerp(el.xxx, env, 0.35h)','lerp(el.xxx, env, 0.08h)'),('gl * half3(1.0, 0.8, 0.78);','gl * half3(1.0, 0.62, 0.58);'),('_Dry.rgb * lerp(0.8h, 1.15h, thin)','_Dry.rgb * lerp(1.1h, 1.5h, thin)')])
ed('Assets/_Game/Scripts/Editor/PrimalBloodShots.cs',[
 ('Vector3 a = Flank(g, e * 0.3f, 0.1f), c = Flank(g, -e * 0.15f, 0.1f); Vector3 nm = -g.transform.right;',
  '''Transform sp = Find(g.transform, "Spine") ?? g.transform; Vector3 nm = -g.transform.right;
                Vector3 a = SkinAt(smr, sp.position + nm * 3f, sp.position + Vector3.up * e * 0.02f), c = SkinAt(smr, sp.position + nm * 3f, sp.position - Vector3.up * e * 0.36f);'''),
 ('        static Vector3 Flank(','''        /// <summary>Derideki nokta: from tarafindan at yuksekligine en yakin kose (collider degil gercek mesh).</summary>
        static Vector3 SkinAt(SkinnedMeshRenderer smr, Vector3 from, Vector3 at)
        {
            var bk = new Mesh(); smr.BakeMesh(bk, true); var v = bk.vertices; var m = smr.transform.localToWorldMatrix; Vector3 dir = (from - at); dir.y = 0f; dir.Normalize();
            float best = -1e9f; Vector3 r = at;
            for (int i = 0; i < v.Length; i++) { Vector3 p = m.MultiplyPoint3x4(v[i]), q = p - at; float al = Vector3.Dot(q, dir), off = (q - dir * al).magnitude; float s = al - off * 8f; if (s > best) { best = s; r = p; } }
            Object.DestroyImmediate(bk); return r;
        }

        static Vector3 Flank('''),
])
