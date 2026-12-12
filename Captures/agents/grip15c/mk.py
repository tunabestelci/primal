# mk.py <dir> <variants-file> <specs>  -> prints code
import sys
d,vf,specs=sys.argv[1],sys.argv[2],sys.argv[3]
src=open('D:/unity oyun/primal/Captures/agents/grip15c/render.cs').read()
rows=[l.strip() for l in open(vf) if l.strip() and not l.startswith('#')]
V=','.join('new float[]{'+','.join(x+'f' for x in r.split())+'}' for r in rows)
S=','.join('"'+s+'"' for s in specs.split(','))
print(src.replace('%DIR%',d).replace('%V%',V).replace('%S%',S))
