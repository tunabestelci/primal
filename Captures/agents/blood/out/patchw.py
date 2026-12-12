import re
p='Assets/_Game/Scripts/Runtime/Gameplay/PrimalWounds.cs'
s=open('Captures/agents/blood/backup/PrimalWounds.cs',encoding='utf-8-sig').read()
def cut(a,b,new):
    global s
    i=s.index(a); j=s.index(b,i+1); s=s[:i]+new+s[j:]
def rep(a,b,n=1):
    global s
    assert a in s, a[:60]
    s=s.replace(a,b,n)

rep('''            public float Elong, Born, Depth, Seed, Kg;
            public WoundKind Kind;''','''            public float Elong, Born, Depth, Seed, Kg;
            public WoundKind Kind;        // Gash: saldiriya uyan desen (Mark), digerleri sabit bicim
            public PrimalWoundMarks.Mark Mark;
            public float Sev;             // 0..1: hafif vurusta yalniz en derin elemanlar deriyi acar
            public Vector3 Nrm, Down;     // dinlenme: deri normali ve acildigi andaki yercekimi yonu
            public float T0;              // acilis ani (sn, PrimalLiquid.Now): akinti buradan buyur
            public Vector4 RunA, RunB;    // akinti cikislari (yan, asagi)x3, iz yaricapi, boy (dinlenme birimi)''')
rep('public class PrimalWounds : MonoBehaviour','public partial class PrimalWounds : MonoBehaviour')
rep('static readonly Vector4[] tP = new Vector4[Max], tD = new Vector4[Max], tA = new Vector4[Max];','''static readonly Vector4[] tP = new Vector4[Max], tD = new Vector4[Max], tA = new Vector4[Max], tN = new Vector4[Max], tF = new Vector4[Max], tR = new Vector4[Max], tQ = new Vector4[Max];
        static readonly int NrmId = Shader.PropertyToID("_WoundNrm"), FlowId = Shader.PropertyToID("_WoundFlow"), RunAId = Shader.PropertyToID("_WoundRunA"), RunBId = Shader.PropertyToID("_WoundRunB");''')
# kancalar
cut('        /// <summary>Oyuncu (mizrak) darbesi','        /// <summary>Kurbanin govde colliderlari','')
cut('        public void AddGash(','        /// <summary>Les yiyici isirigi: krater','')
# goz: cukur buyuklugu + kan goz yasi
rep('c = ev; r = ev.w * 2.4f;      // cukur, goz kuresini ve isik noktalarini tamamen kaplar','c = ev; r = ev.w * 2.6f;      // shader cukuru ~0.66r = 1.7 goz yaricapi: goz kuresi (shader atar) ve kapaklar tamamen bosalir')
rep('''Add(new Wound { Pos = c, Dir = Vector3.forward, Radius = r, Elong = 1f, Born = Now, Depth = r * MetersPerRest * 0.5f, Seed = Random.value * 10f, Kg = tag, Kind = WoundKind.Eye });''','''var w = new Wound { Pos = c, Dir = Vector3.forward, Radius = r, Elong = 1f, Born = Now, Depth = r * MetersPerRest * 0.55f, Seed = Random.value * 10f, Kg = tag, Kind = WoundKind.Eye, T0 = PrimalLiquid.Now, Sev = 0.5f };
            EyeRuns(ref w, left);
            Add(w);''')
# damla: en alt nokta
rep('PrimalFx.Drip(p + Vector3.down * 0.03f, 0.8f + Bleed01 * 0.6f);','PrimalFx.Drip(p, 0.7f + Bleed01 * 0.5f, ww.Anchor);')
rep('dripAt = Time.time + Mathf.Lerp(1.4f, 0.18f, Bleed01)','dripAt = Time.time + Mathf.Lerp(2.2f, 0.55f, Bleed01)')
rep('''        /// <summary>Yaraya kemik capasi (damlama konumu). Yalniz canli iken.</summary>''','''        /// <summary>Eski yol (akintisi olmayan yara): yaranin kendisi damlar.</summary>''')
# yukleme
rep('tD[k] = new Vector4(w.Dir.x, w.Dir.y, w.Dir.z, w.Elong);','''tD[k] = new Vector4(w.Dir.x, w.Dir.y, w.Dir.z, w.Kind == WoundKind.Gash ? w.Sev : w.Elong);
                    tN[k] = new Vector4(w.Nrm.x, w.Nrm.y, w.Nrm.z, (float)w.Mark); tF[k] = new Vector4(w.Down.x, w.Down.y, w.Down.z, w.T0); tR[k] = w.RunA; tQ[k] = w.RunB;''')
rep('else tP[k] = tD[k] = tA[k] = Vector4.zero;','else tP[k] = tD[k] = tA[k] = tN[k] = tF[k] = tR[k] = tQ[k] = Vector4.zero;')
rep('mpb.SetVectorArray(DataId, tA);','mpb.SetVectorArray(DataId, tA); mpb.SetVectorArray(NrmId, tN); mpb.SetVectorArray(FlowId, tF); mpb.SetVectorArray(RunAId, tR); mpb.SetVectorArray(RunBId, tQ);')
rep('''            bool healing = !IsDead && Wounds.Count > 0;
            SyncInjury();''','''            bool healing = !IsDead && Wounds.Count > 0;
            PrimalLiquid.PushClock(); EnsureMarks();
            SyncInjury();''')
rep('''            var prev = rend;
            rend = null;
            FindRenderer();''','''            EnsureMarks();
            var prev = rend;
            rend = null;
            FindRenderer();''')
# kil kilidi / ince kart yara almaz + cop azalt
rep('''                var cl = m.colors;
                mapHard = cl.Length == m.vertexCount ? new bool[cl.Length] : null;
                if (mapHard != null) for (int k = 0; k < cl.Length; k++) mapHard[k] = cl[k].a > 0.05f;''','''                var cl = m.colors; var full = PrimalRestUV.ReadFull(m);
                mapHard = new bool[m.vertexCount];
                for (int k = 0; k < mapHard.Length; k++) mapHard[k] = (cl.Length == mapHard.Length && cl[k].a > 0.05f) || (full != null && full[k].w <= 0.001f);''')
rep('mapLocal = bake.vertices; mapNrm = bake.normals;','''if (mapLocal == null || mapLocal.Length != bake.vertexCount) { mapLocal = new Vector3[bake.vertexCount]; mapNrm = new Vector3[bake.vertexCount]; }
                bake.GetVertices(tmpV); bake.GetNormals(tmpN);
                for (int k = 0; k < tmpV.Count && k < mapLocal.Length; k++) { mapLocal[k] = tmpV[k]; if (k < tmpN.Count) mapNrm[k] = tmpN[k]; }''')
rep('        bool Locate(Vector3 p,','        static readonly List<Vector3> tmpV = new List<Vector3>(), tmpN = new List<Vector3>();\n\n        bool Locate(Vector3 p,') if False else None
s=s.replace('        /// <summary>Dunya noktasina en yakin kose (i)','        static readonly List<Vector3> tmpV = new List<Vector3>(), tmpN = new List<Vector3>();\n\n        /// <summary>Dunya noktasina en yakin kose (i)',1)
open(p,'w',encoding='utf-8').write(s)
