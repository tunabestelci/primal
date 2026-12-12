src=open('Captures/agents/blood/out/tune1.py').read(); exec(src[:src.index("S='Assets")])
G='Assets/_Game/Scripts/Runtime/Gameplay/'
ed(G+'PrimalWounds.Marks.cs',[
 ('''            if (markSet && markTex != null) return;
            markTex = Resources.Load<Texture2DArray>("PrimalWoundMarks"); markSet = true;
            if (markTex != null) Shader.SetGlobalTexture("_WoundMarks", markTex);''','''            if (markTex == null)
            {
                markTex = Resources.Load<Texture2DArray>("PrimalWoundMarks");
                if (markTex == null && markNone == null)                  // atlas yoksa shader gri varsayilani okuyup kare leke cizmesin: bos desen
                {
                    int n = (int)PrimalWoundMarks.Mark.Count; markNone = new Texture2DArray(1, 1, n, TextureFormat.RGBA32, false, true) { hideFlags = HideFlags.DontSave };
                    for (int i = 0; i < n; i++) markNone.SetPixels32(new Color32[] { new Color32(0, 0, 0, 0) }, i); markNone.Apply();
                    Debug.LogWarning("PrimalWoundMarks.asset yok: Primal/Yara desenlerini pisir");
                }
            }
            Shader.SetGlobalTexture(MarksId, markTex != null ? markTex : markNone);      // her yuklemede: yeniden pisirme / ekran karti sifirlanmasi bagi koparabilir'''),
 ('static Texture2DArray markTex; static bool markSet;','static Texture2DArray markTex, markNone; static readonly int MarksId = Shader.PropertyToID("_WoundMarks");'),
 ('        static float FurLen(Renderer r)','        public static float FurLen(Renderer r)'),
])
ed(G+'PrimalLiquid.cs',[
 ('Knife, Seed, DripAt, Len;','Knife, Seed, DripAt, Len, Lift;'),
 ('c.PN = 0; c.Len = 0f;','c.PN = 0; c.Len = 0f; c.Lift = 0.001f;\n                var fr = follow != null ? follow.GetComponentInParent<Renderer>() : null; if (fr == null && follow != null) fr = follow.root.GetComponentInChildren<SkinnedMeshRenderer>();\n                if (fr != null) c.Lift += Mathf.Min(PrimalWounds.FurLen(fr) * 0.55f, 0.03f);          // kan kurkun icinde kaybolmasin'),
 ('            n.Normalize();\n        }\n\n        void TickCuts','            n.Normalize(); p += n * c.Lift;\n        }\n\n        void TickCuts'),
 ('(0.4f + 0.6f * c.Prog) * dt * 1.15f;','(0.55f + 0.45f * c.Prog) * dt * 2.1f;'),
 ('Mathf.Clamp(len * 0.045f, 0.006f, 0.02f)','Mathf.Clamp(len * 0.05f, 0.007f, 0.022f)'),
])
ed('Assets/_Game/Scripts/Editor/PrimalBloodShots.cs',[
 ('piece.transform.localScale = Vector3.one * e * 0.28f;','piece.transform.localScale = Vector3.one * e * 0.16f; piece.GetComponent<Renderer>().sharedMaterial = smr.sharedMaterials[0];'),
])
