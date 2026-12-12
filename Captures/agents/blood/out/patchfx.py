import re,shutil
shutil.copy('Captures/agents/blood/out/PrimalBlood.shader.txt','Assets/_Game/Art/Shaders/PrimalBlood.shader')
p='Assets/_Game/Scripts/Runtime/Gameplay/PrimalFx.cs'
s=open(p,encoding='utf-8-sig').read()
def cut(a,b,new,inc=False):
    global s
    i=s.index(a); j=s.index(b,i); s=s[:i]+new+s[j:]
# ozet
cut('    /// Parcacik efektleri.','    /// </summary>','''    /// Parcacik efektleri. - Toz / tas / tahta: yere yakin, yassi kiymik serpintisi (yuvarlak bulut yok).
    /// - Kan: parcacik degil, bagli sivi (PrimalLiquid). Buradaki kan fonksiyonlari yalnizca oraya yonlendirir.
    /// - Su: damla serpintisi.   Eski Burst/Chunks imzalari ayni: renge gore kan / su / toz yoluna gider.
''')
s=s.replace('ParticleSystem flakes, drops, mist;\n        Material bloodMat, decalMat;\n        Mesh flakeMesh, decalMesh;','ParticleSystem flakes, drops, mist;\n        Material waterMat;\n        Mesh flakeMesh;')
s=s.replace('if (inst == null) inst = new GameObject("PrimalFx").AddComponent<PrimalFx>();','''if (inst == null)
                    {
                        var go = new GameObject("PrimalFx");
                        if (!Application.isPlaying) go.hideFlags = HideFlags.HideAndDontSave;      // edit modundaki testler sahneye yazilmasin
                        inst = go.AddComponent<PrimalFx>();
                    }''')
cut('            decalMesh = BuildQuad();','            flakes = CreateMesh','''            var res = Resources.Load<Material>("PrimalBlood");
            var sh = Shader.Find("Primal/Blood");
            waterMat = res != null ? new Material(res) : (sh != null ? new Material(sh) : null);
            if (waterMat != null) { waterMat.SetFloat("_Mode", 2f); waterMat.SetFloat("_ZWrite", 0f); waterMat.SetColor("_Color", Color.white); }

''')
s=s.replace('CreateDrops("BloodDrops", 1.15f)','CreateDrops("WaterDrops", 1.15f)').replace('CreateDrops("BloodMist", 0.35f)','CreateDrops("WaterMist", 0.35f)')
s=s.replace('r.sharedMaterial = bloodMat != null ? bloodMat : Material;','r.sharedMaterial = waterMat != null ? waterMat : Material;').replace('r.velocityScale = 0.045f; r.lengthScale = 1.6f;','r.velocityScale = 0.02f; r.lengthScale = 1.1f;')
s=s.replace('if (IsBlood(color)) { f.BloodSpray(pos, dir, color, count, size, speed, spread, false); return; }','if (IsBlood(color)) { BloodGuess(pos, dir, count, speed); return; }')
cut('            if (IsBlood(color))\n            {\n                f.BloodSpray','            if (IsWater(color)) { f.Droplets(f.drops','            if (IsBlood(color)) { BloodGuess(pos, dir, count, speed); return; }\n')
s=s.replace(', life, false); return; }',', life); return; }')
cut('        // ------------------------------------------------------------------ yeni kan API','        /// <summary>Bicak etin icindeyken','''        // ------------------------------------------------------------------ kan (PrimalLiquid)

        /// <summary>Eski cagrilar siddet vermez: parca sayisi ve hizdan tahmin. Ayni karede BloodHit gelirse o gecerli olur.</summary>
        static void BloodGuess(Vector3 pos, Vector3 dir, int count, float speed)
        {
            float sev = Mathf.Clamp01(count / 26f * Mathf.Clamp(speed / 4f, 0.4f, 1.2f));
            PrimalLiquid.I.Hit(pos, dir, Mathf.Min(sev, 0.58f), 1f, null, false, count <= 6);
        }

        /// <summary>Vurus kani. severity 0..1 (0.6 ustu nabizla atan fiskirma); size: hayvan buyuklugu carpani (~1).</summary>
        public static void BloodHit(Vector3 pos, Vector3 dir, float severity, Transform follow = null, float size = 1f)
        {
            PrimalLiquid.I.Hit(pos, dir, severity, size, follow, true);
        }

        /// <summary>Atardamar: nabizla atan surekli akinti.</summary>
        public static void Spurt(Vector3 pos, Vector3 dir, float strength, Transform follow = null) { BloodHit(pos, dir, Mathf.Max(0.65f, strength), follow); }

        /// <summary>Asili damla: dolar, uzar, kopar, duser.</summary>
        public static void Drip(Vector3 pos, float size = 1f, Transform follow = null) { PrimalLiquid.I.AddDrip(pos, 0.011f * Mathf.Clamp(size, 0.5f, 2f), follow, 0.6f); }

''')
s=s.replace('float stroke, Transform follow)\n        {\n        }','float stroke, Transform follow)\n        {\n            PrimalLiquid.I.CutFlow(a, b, normal, progress, stroke, follow);\n        }')
s=s.replace('Transform piece, Transform body)\n        {\n        }','Transform piece, Transform body)\n        {\n            PrimalLiquid.I.CutRelease(center, normal, radius, piece, body);\n        }')
cut('        void BloodSpray(','        void Droplets(','')
s=s.replace('float spread, float life, bool decals)','float spread, float life)').replace('            int decalLeft = decals ? Mathf.Clamp(count / 5, 1, 4) : 0;\n','')
cut('                if (decalLeft > 0','            }\n        }\n\n        void Debris','')
cut('        static Vector3 Ballistic(','        /// <summary>Test/render: ageHours','')
cut('        /// <summary>Test/render: ageHours','        // ------------------------------------------------------------------ meshler','''        /// <summary>Test/render: ageHours once dokulmus gibi yer golu.</summary>
        public static void DebugDecal(Vector3 p, float size, float ageHours) { PrimalLiquid.I.Puddle(p, size, ageHours); }

''')
cut('        static Mesh BuildQuad()','    }\n}','')
s=s.rstrip()
open(p,'w',encoding='utf-8').write(s+'\n')
