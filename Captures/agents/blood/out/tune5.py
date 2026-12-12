src=open('Captures/agents/blood/out/tune1.py').read(); exec(src[:src.index("S='Assets")])
G='Assets/_Game/Scripts/Runtime/Gameplay/'; S='Assets/_Game/Art/Shaders/'
ed(G+'PrimalWoundMarks.cs',[('            switch (id)\n            {\n                case "TRex"','            if (id.StartsWith("Species_")) id = id.Substring(8);              // asset adi: Species_TRex\n            switch (id)\n            {\n                case "TRex"')])
ed(G+'PrimalLiquid.cs',[
 ('sr[k] = Mathf.Max(r * (1f - (1f - neck) * Mathf.Exp(-dn * dn)), 0.0002f);','float ec = Mathf.Clamp01(e / (foot * 0.7f)); sr[k] = Mathf.Max(r * (1f - (1f - neck) * Mathf.Exp(-dn * dn)) * Mathf.Sqrt(ec * (2f - ec)), 0.0001f);      // kok kapali yarim kure (ici gorunmez)'),
 ('sr[k] = Mathf.Max(k == n ? 0.0001f : r * gone, 0.0001f);','float ec = Mathf.Clamp01(q * L / (R * 1.05f)); sr[k] = Mathf.Max(k == n ? 0.0001f : r * gone * Mathf.Sqrt(ec * (2f - ec)), 0.0001f);'),
 ('&& c.PN < PathN) { c.PN++; e++; }','&& c.PN < PathN)\n                {\n                    if (e >= 2) { c.PP[e - 1] = (c.PP[e - 2] + c.PP[e - 1] * 2f + c.PP[e]) * 0.25f; c.PNm[e - 1] = c.PNm[e - 2] + c.PNm[e - 1] * 2f + c.PNm[e]; c.PNm[e - 1].Normalize(); c.PS[e - 1] = c.PS[e - 2] + (c.PP[e - 1] - c.PP[e - 2]).magnitude; }     // elin/rim\'in titremesi yumusar\n                    c.PN++; e++;\n                }'),
])
p='Captures/agents/blood/out/patchh.py'
ed(p,[
 ('half3 bc = lerp(albedo * half3(0.62, 0.36, 0.38) + half3(0.015, 0.0, 0.002)','half3 bc = lerp(albedo * half3(0.52, 0.24, 0.27) + half3(0.018, 0.0, 0.003)'),
 ('half3(1.45, 0.86, 0.62), 0.45h)','half3(1.5, 0.84, 0.55), 0.25h)'),
])
ed(S+'PrimalCreatureFur.shader',[
 ('albedo = lerp(albedo, albedo * 0.35h + half3(0.2, 0.0, 0.0), wMatt * 0.85h);','albedo = lerp(albedo, albedo * 0.22h + dummyC * 0.95h, wMatt * 0.88h);      // yara rengi (taze kirmizi -> kuru kahve, ezik koyu) kila da gecer'),
 ('half wCut = 0, wMatt = 0, wWet = 0;','half wCut = 0, wMatt = 0, wWet = 0; half3 dummyC = 0;'),
 ('                    half3 dummy = 0;\n',''),('PrimalWoundShade(input.rp, dummy, wWet','PrimalWoundShade(input.rp, dummyC, wWet'),
])
ed('Assets/_Game/Scripts/Editor/PrimalBloodPlay.cs',[('p.Species.name != sp','p.Species.name != "Species_" + sp')])
ed('Assets/_Game/Scripts/Editor/PrimalBloodShots.cs',[
 ('float t = 100f; const int N = 12;','Vector3 cm = SkinAt(smr, sp.position + nm * 3f, sp.position - Vector3.up * e * 0.17f), cb = cm * 2f - (a + c) * 0.5f;       // puruzsuz egri (el yolu)\n                float t = 100f; const int N = 12;'),
 ('SkinAt(smr, sp.position + nm * 3f, sp.position + Vector3.up * e * Mathf.Lerp(0.02f, -0.36f, Mathf.Max(0.03f, q)))','Vector3.Lerp(Vector3.Lerp(a, cb, q), Vector3.Lerp(cb, c, q), q)'),
])
