import re,sys,glob,os
import xml.etree.ElementTree as ET
for name in ('Assembly-CSharp','Assembly-CSharp-Editor'):
    t=ET.parse(name+'.csproj').getroot(); ns=t.tag.split('}')[0]+'}' if '}' in t.tag else ''
    refs=[e.text for e in t.iter(ns+'HintPath')]
    defs=[e.text for e in t.iter(ns+'DefineConstants')][0]
    prj=[e.attrib['Include'] for e in t.iter(ns+'ProjectReference')]
    ed=name.endswith('Editor')
    src=[f for f in glob.glob('Assets/**/*.cs',recursive=True) if (('/Editor/' in f.replace('\\','/'))==ed)]
    asm=[f for f in glob.glob('Assets/**/*.asmdef',recursive=True)]
    out='Captures/agents/hands14/cc/'+name+'.rsp'
    r=['-target:library','-nostdlib+','-nologo','-langversion:9.0','-nowarn:0169,0649,0618,0414,1701,1702,0219,0108','-unsafe','-out:"Captures/agents/hands14/cc/'+name+'.dll"','-define:'+defs]
    seen=set()
    for x in refs: 
        if os.path.exists(x) and os.path.basename(x) not in seen: seen.add(os.path.basename(x)); r.append('-r:"%s"'%x)
    for x in prj:
        d=os.path.splitext(os.path.basename(x))[0]
        if d=='Assembly-CSharp': r.append('-r:"Captures/agents/hands14/cc/Assembly-CSharp.dll"')
        else: 
            q='Library/ScriptAssemblies/'+d+'.dll'
            if os.path.exists(q) and d+'.dll' not in seen: seen.add(d+'.dll'); r.append('-r:"%s"'%q)
    r+=['"%s"'%f for f in src]
    open(out,'w',encoding='utf-8').write('\n'.join(r)); print(name,len(refs),len(prj),len(src),'asmdef',len(asm))
