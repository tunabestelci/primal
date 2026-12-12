p='Assets/_Game/Art/Shaders/PrimalCreatureCommon.hlsl'
raw=open(p,'rb').read(); b=raw.startswith(b'\xef\xbb\xbf'); s=raw.decode('utf-8-sig'); c='\r\n' in s; s=s.replace('\r\n','\n')
def rep(s,o,n):
    assert s.count(o)==1,(s.count(o),o); return s.replace(o,n)
s=rep(s,'''    float ac = abs(dot(wpos, sd)) > r * 1.5 ? dot(D, fw) : dot(D, sd);   // yan yuzde govde boyunca, gogus/kicta yana yayilir
''','''    bool flank = abs(dot(wpos, sd)) > r * 1.5;
    float ac = flank ? dot(D, fw) : dot(D, sd);   // yan yuzde govde boyunca, gogus/kicta yana yayilir
    // derinlik siniri: cizgi govdenin icinden gecip karsi yana / uzak bacaga cikmasin (asagi indikce egrilik payi)
    float pc = abs(flank ? dot(D, sd) : dot(D, fw));
    float lim = r * 1.4 + max(dy, 0.0) * 0.6;
    if (pc > lim) return 0;
    half near = (half)smoothstep(lim, lim * 0.75, pc);
''')
s=rep(s,'        m = max(m, max(body, drop));\n    }\n    return m;','        m = max(m, max(body, drop));\n    }\n    return m * near;')
s=s.replace('half near = (half)','half nearK = (half)').replace('return m * near;','return m * nearK;')   # near bazi derleyicilerde ayrilmis ad
if c: s=s.replace('\n','\r\n')
open(p,'wb').write((b'\xef\xbb\xbf' if b else b'')+s.encode('utf-8'))
