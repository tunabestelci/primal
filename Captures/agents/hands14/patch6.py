import io
G='Assets/_Game/Scripts/Runtime/Gameplay/'
def patch(f,reps):
    s=io.open(f,encoding='utf-8',newline='').read(); crlf='\r\n' in s; s=s.replace('\r\n','\n')
    for a,b in reps:
        assert s.count(a)==1,(f,s.count(a),a[:90]); s=s.replace(a,b)
    if crlf: s=s.replace('\n','\r\n')
    io.open(f,'w',encoding='utf-8',newline='').write(s)

patch(G+'PrimalPlayer.cs',[
("        public float FovOffset;\n","        public float FovOffset;\n        /// <summary>Govde egilmesi (atici / kasaplik yazar): kamera yerel konum ve aci eki.</summary>\n        [System.NonSerialized] public Vector3 LeanPos, LeanEuler;\n"),
("+ new Vector3(0, landDip * 0.12f, 0) + gPos;","+ new Vector3(0, landDip * 0.12f, 0) + gPos + LeanPos;"),
("+ gRot.z);\n","+ gRot.z) * Quaternion.Euler(LeanEuler);\n"),
])

patch('Assets/_Game/Art/Shaders/PrimalViewmodel.shader',[
("            float _PrimalVMFovScale;   // global (malzeme disi)\n","            float _PrimalVMFovScale;   // global (malzeme disi)\n            float4 _PrimalShaftA, _PrimalShaftAxis, _PrimalShaftBend;   // sap esnemesi: tutus noktasi (w = miktar), eksen, yon\n            float4 _PrimalVMWorld;     // x: bicak, y: el -> 1 = gercek derinlik (kasaplikta bicak ete girer)\n"),
("                cs.z = cs.w - (cs.w - cs.z) * _VMDepth;","                cs.z = cs.w - (cs.w - cs.z) * VMDepthK();"),
("                cs.z = -cs.w + (cs.z + cs.w) * _VMDepth;","                cs.z = -cs.w + (cs.z + cs.w) * VMDepthK();"),
("            float4 SquashDepth(float4 cs)\n","            float VMDepthK() { return lerp(_VMDepth, 1.0, _UseTex < 0.5 ? _PrimalVMWorld.x : _PrimalVMWorld.y); }\n\n            float4 SquashDepth(float4 cs)\n"),
("                float4 cs = TransformWorldToHClip(o.positionWS);\n","                if (_UseTex < 0.5 && abs(_PrimalShaftA.w) > 1e-5)\n                {\n                    float st = dot(o.positionWS - _PrimalShaftA.xyz, _PrimalShaftAxis.xyz);\n                    o.positionWS += _PrimalShaftBend.xyz * (_PrimalShaftA.w * st * st);\n                }\n                float4 cs = TransformWorldToHClip(o.positionWS);\n"),
])

M=G+'PrimalSpearThrower.cs'
patch(M,[
# poses
("K(new Vector3(0.23f, -0.27f, 0.47f), new Vector3(-0.162f, 0.743f, 0.649f), new Vector3(-0.98f, 0f, -0.17f), new Vector3(0.22f, -0.32f, -0.92f), 1f, 26f);",
 "K(new Vector3(0.14f, -0.215f, 0.43f), new Vector3(-0.015f, 0.285f, 1.44f), new Vector3(-0.35f, 1f, 0f), new Vector3(0.42f, -0.72f, -0.55f), 1f, 40f);"),
("        // Tasima: dik, gevsek; uc ileri-yukari. Avuc ice, on kol el ile ayni hizada arkaya-asagi (bilek ~duz, en fazla 26 derece).\n",
 "        // Bekleme: iki elle sapin alt kismindan (yumruklar ust uste, basparmaklar kapali); sap bakistan uzaga, hafif yukari-sola,\n        // tas uc gorus ortasina yakin. Sag el arkada, sol el hemen onunde; on kollar alt kenardan cikar.\n"),
("K(new Vector3(0.25f, -0.02f, 0.12f), new Vector3(-0.05f, 0.08f, 1f), new Vector3(-0.85f, 0.35f, 0.2f), new Vector3(0.35f, -0.7f, -0.6f), 0f);",
 "K(new Vector3(0.3f, -0.045f, -0.3f), new Vector3(-0.17f, -0.01f, 1.08f), new Vector3(-0.85f, 0.35f, 0.2f), new Vector3(0.35f, -0.7f, -0.6f), 0f);"),
("const int PoseVersion = 3;","const int PoseVersion = 4;"),
("        [Header(\"Firlat-yakala (tasimadan cirit tutusuna)\")]\n",
"""        // ---- iki elli bekleme: sap elde one kaydirilir (alttan tutulur), sol el sag elin hemen onunde
        [System.NonSerialized] public float HoldSlide = 0.4f;
        [System.NonSerialized] public float LeftAhead = 0.098f;
        [System.NonSerialized] public Vector3 LeftHoldPalm = new Vector3(0.35f, 1f, 0f);
        [System.NonSerialized] public Vector3 LeftHoldElbow = new Vector3(-0.5f, -0.7f, -0.45f);
        [System.NonSerialized] public float LeftHoldBend = 40f;

        [Header("Firlat-yakala (tasimadan cirit tutusuna)")]
"""),
("        float clock;           // animasyon zamani","        float leftHold = 1f;   // sol el sapta (1) / serbest (0)\n        float drawK;           // gerilme animasyonu 0..1 (guc egrisinden bagimsiz: sona dogru agirlasir)\n        float releaseDraw;\n        float flexK, flexVel;  // sap esnemesi (yay)\n        float clock;           // animasyon zamani"),
("        static float Ease(float x) { return 1f - (1f - x) * (1f - x); }\n",
"""        static float Ease(float x) { return 1f - (1f - x) * (1f - x); }
        /// <summary>Gerilme yolu: yumusak kalkis, uzun cekis, sona dogru agirlasir.</summary>
        static float DrawCurve(float x) { return 1f - Mathf.Pow(1f - Mathf.Pow(Mathf.Clamp01(x), 1.3f), 2.5f); }
        static float FullTension(float x) { float k = Mathf.Clamp01((x - 0.7f) / 0.3f); return k * k; }

        Vector3 leanP, leanE, leanPV, leanEV;

        /// <summary>Gerilirken govde / kamera geriye ve saga yatar (yuvarlanma + konum: nisangah yonu degismez), birakinca one savrulur.</summary>
        void UpdateLean(float dt)
        {
            if (player == null || dt <= 0f) return;
            Vector3 p = Vector3.zero, e = Vector3.zero;
            float st = 0.12f;
            float tS = clock - thrownAt;
            if (charging)
            {
                float d = DrawCurve(charge);
                p = new Vector3(0.03f, -0.015f, -0.085f) * d;
                e = new Vector3(0f, 0f, -2.6f) * d;
            }
            else if (tS >= 0f && tS < 0.16f) { p = new Vector3(-0.015f, -0.03f, 0.1f) * releaseDraw; e = new Vector3(1.1f, 0f, 2.1f) * releaseDraw; st = 0.045f; }
            else st = 0.16f;
            CutLean(ref p, ref e, ref st);
            leanP = Vector3.SmoothDamp(leanP, p, ref leanPV, st, 100f, dt);
            leanE = Vector3.SmoothDamp(leanE, e, ref leanEV, st, 1000f, dt);
            player.LeanPos = leanP; player.LeanEuler = leanE;
        }
"""),
("            UpdateArc(c);\n        }\n","            UpdateArc(c);\n            UpdateLean(dt);\n        }\n"),
("            float squeeze = 4f + 7f * c;   // kavrama sikiligi (derece)\n",
"""            float squeeze = 4f + 7f * c;   // kavrama sikiligi (derece)
            drawK = charging ? DrawCurve(charge) : 0f;
            float tension = charging ? FullTension(charge) : 0f;
            float slide = HoldSlide;       // sapin elde one kaymasi (bekleme: alttan tutulur; cirit: 0)
            float lCap = 1f;               // sol elin sapta kalabilecegi en buyuk oran
            HandKey lAnchor = CarryGrip; bool lOwnAnchor = false;   // ucusta sol el mizragi degil birakis noktasini izler
"""),
("                HandKey rel = HandKey.L(RaisedGrip, DrawnGrip, releaseCharge);\n","                HandKey rel = HandKey.L(RaisedGrip, DrawnGrip, releaseDraw);\n                lCap = 0f;\n"),
("                    open = (1f - close) * 0.4f;\n","                    open = (1f - close) * 0.4f;\n                    lCap = Smooth((rise - 0.35f) / 0.65f);\n"),
("                hk = HandKey.L(RaisedGrip, DrawnGrip, c);\n",
"""                slide = 0f; lCap = 0f;
                hk = HandKey.L(RaisedGrip, DrawnGrip, drawK);
                // tam gerilmede: agir nefes gibi yavas yaylanma
                hk.Pos += new Vector3(0f, Mathf.Sin(clock * 5.2f) * 0.004f, -0.012f * Mathf.Abs(Mathf.Sin(clock * 2.6f))) * tension;
"""),
("                HandKey C = CarryGrip, R = RaisedGrip;\n","                HandKey C = CarryGrip, R = RaisedGrip;\n                lCap = 1f - Smooth((u - 0.06f) / 0.5f);\n"),
("                    float s = (u - rel) / (1f - rel);\n","                    float s = (u - rel) / (1f - rel);\n                    slide = HoldSlide * (1f - Smooth(s));\n                    lAnchor = C.Moved(flick, flickAim); lOwnAnchor = true;\n"),
("            AnimateKnifeAndMelee(ref hk,","            lCap *= 1f - Smooth(knifeK / 0.32f);\n            AnimateKnifeAndMelee(ref hk,"),
("            // ---------------- kesme (kasaplik): bicak","            if (melee2H > 0f) slide = HoldSlide;\n\n            // ---------------- kesme (kasaplik): bicak"),
("            if (carryK > 0f || previewCarry)\n            {\n                float ck = previewCarry ? 1f : Smooth(carryK);\n","            if (carryK > 0f || previewCarry)\n            {\n                float ck = previewCarry ? 1f : Smooth(carryK);\n                lCap *= 1f - Smooth(carryK * 2.5f);\n"),
("            float amp = bw * (1f + 0.9f * sprintK) * (1f - 0.6f * Mathf.Max(c, flipK * 0.5f));","            lCap *= 1f - cutEnv;\n            if (previewMode) leftHold = lCap;\n            else leftHold = Mathf.MoveTowards(leftHold, lCap, dt / (lCap < leftHold ? 0.07f : 0.2f));\n            float amp = bw * (1f + 0.9f * sprintK) * (1f - 0.6f * Mathf.Max(c, flipK * 0.5f));"),
("            if (c > 0.98f && charging) tremble = 1f;\n","            if (charging) tremble = tension;\n"),
("            // mizrak: elde ise sapin avuctaki merkezine","            lAnchor = lOwnAnchor ? lAnchor : hk;\n\n            // mizrak: elde ise sapin avuctaki merkezine"),
("GripOffset + 0.05f * spearSlide - CutChokeUp * cutEnv + meleeSpearSlide);\n            }\n","GripOffset + 0.05f * spearSlide + slide * (1f - cutEnv) - CutChokeUp * cutEnv);\n            }\n            UpdateFlex(tension, tS, dt, spearVisible);\n"),
("                PrimalHandRig.Pose.Lerp(rigL.LooseFistPose, rigL.ReachPose, lReach, poseL);   // nisanda sol el acik, hedefi gosterir\n",
"""                PrimalHandRig.Pose.Lerp(rigL.LooseFistPose, rigL.ReachPose, lReach, poseL);   // nisanda sol el acik, hedefi gosterir
                if (leftHold > 0f)
                {
                    // sol el sapta: sag elin hemen onunde, avuc alttan-iceri; birakirken / gelirken acilip avuc yonunde uzaklasir
                    Vector3 la = lAnchor.Aim.normalized;
                    Vector3 lpW = vm.TransformPoint(lAnchor.Pos + la * LeftAhead);
                    Vector3 lpalm = vm.TransformDirection(LeftHoldPalm.normalized);
                    Quaternion sr = rigL.GripRotation(vm.TransformDirection(la), lpalm, true);
                    Vector3 sw = rigL.WristFor(lpW, sr);
                    float lh = Smooth(leftHold);
                    float away = Mathf.Sin(Mathf.Clamp01(lh) * Mathf.PI);
                    sw -= lpalm * 0.035f * (1f - lh);
                    Vector3 w2 = Vector3.Lerp(lw, sw, lh);
                    Quaternion r2 = Quaternion.Slerp(lr, sr, lh);
                    rigL.PlaceHand(w2, r2);
                    rigL.BendWrist(vm.TransformDirection(Vector3.Slerp(gL.Elbow.normalized, LeftHoldElbow.normalized, lh)), Mathf.Lerp(MaxWristBend, LeftHoldBend, lh));
                    PrimalHandRig.Pose.Lerp(poseL, rigL.OpenPose, away * 0.75f, tmpB);
                    PrimalHandRig.Pose.Lerp(tmpB, rigL.GripPose, Smooth((lh - 0.55f) / 0.45f), poseL);
                    float lsq = squeeze * Smooth((lh - 0.7f) / 0.3f);
                    for (int i = 0; i < 15; i++)
                    {
                        int j = i % 3;
                        poseL.Curl[i] += lsq * (i < 3 ? (j == 0 ? 0.35f : 0.15f) : (j == 0 ? 1f : (j == 1 ? 0.45f : 0.12f)));
                    }
                }
"""),
("        float carryBlend, sprintK;\n",
"""        static readonly int ShaftAId = Shader.PropertyToID("_PrimalShaftA"), ShaftAxisId = Shader.PropertyToID("_PrimalShaftAxis"), ShaftBendId = Shader.PropertyToID("_PrimalShaftBend");

        /// <summary>Sap esnemesi (yalniz gorsel, PrimalViewmodel.shader): tam gerilmede uc hafif asagi sarkar + titrer; saplamada yaylanir.</summary>
        void UpdateFlex(float tension, float sinceThrow, float dt, bool visible)
        {
            float target = -0.05f * tension + 0.012f * tension * Mathf.Sin(clock * 41f);
            float mt = clock - meleeStart - MWind;
            if (!meleeKnife && mt > 0f && mt < 0.45f) target += 0.05f * Mathf.Exp(-mt * 9f) * Mathf.Sin(mt * 55f);
            if (previewMode || dt <= 0f) { flexK = target; flexVel = 0f; }
            else flexK = Mathf.SmoothDamp(flexK, target, ref flexVel, 0.02f, 100f, dt);
            Shader.SetGlobalVector(ShaftAxisId, grip.forward);
            Shader.SetGlobalVector(ShaftBendId, grip.up);
            Vector3 g = grip.position;
            Shader.SetGlobalVector(ShaftAId, new Vector4(g.x, g.y, g.z, visible ? flexK : 0f));
        }

        float carryBlend, sprintK;
"""),
("            return heldSpear != null && heldSpear.gameObject.activeSelf ? heldSpear.position : grip.position;\n",
"""            // cikis noktasi gorsel cekisten bagimsiz (eski omuz noktasi): atis yolu, hizi ve menzili degismesin
            if (aiming || charging)
            {
                Vector3 p = Vector3.Lerp(RaisedGrip.Pos, new Vector3(0.25f, -0.02f, 0.12f), Ease(charge));
                Vector3 a = Vector3.Slerp(RaisedGrip.Aim.normalized, new Vector3(-0.05f, 0.08f, 1f).normalized, Ease(charge));
                return vm.TransformPoint(p + a * GripOffset);
            }
            return heldSpear != null && heldSpear.gameObject.activeSelf ? heldSpear.position : grip.position;
"""),
("            float speed = Mathf.Lerp(MinSpeed, MaxSpeed, c);\n\n            Vector3 from = SafeSpawn();\n            Vector3 dir = AimDirection(from, speed);\n","            float speed = Mathf.Lerp(MinSpeed, MaxSpeed, c);\n\n            Vector3 dir = AimDirection(from, speed);\n"),
("            float c = Ease(charge);\n            charging = false;\n            aiming = false;\n","            float c = Ease(charge);\n            Vector3 from = SafeSpawn();\n            releaseDraw = DrawCurve(charge);\n            charging = false;\n            aiming = false;\n"),
("            charging = false; aiming = false; charge = 0f; thrownAt = -100f; releaseCharge = 0f;\n","            charging = false; aiming = false; charge = 0f; thrownAt = -100f; releaseCharge = 0f; releaseDraw = 1f;\n"),
('case "charge": aiming = true; flipK = 1f; charging = true; charge = Mathf.Lerp(0.25f, 0.6f, t); c = Ease(charge); break;','case "charge": aiming = true; flipK = 1f; charging = true; charge = t; c = Ease(charge); break;'),
(" * Tasima: sag el mizragi gevsek dik tutar (uc basparmak tarafindan cikar, avuc ice bakar); on kol,\n    ///    bilek ve el ayni hizada (bilek kirik durmaz), mizrak ucu ileri ve yukari (~48 derece).",
 " * Bekleme: iki el sapin alt kisminda, yumruklar ust uste (HoldSlide, LeftAhead); sap ileri, tas uc\n    ///    gorus ortasina yakin. Nisan baslarken sol el birakir, yeni mizrak gelince sapa doner (leftHold)."),
])

patch(G+'PrimalSpearThrower.Melee.cs',[
('[Tooltip("Saplama hazirligi: el omuz hizasinda, mizrak yatay, uc nisangaha (dik yumruk, bilek duz)")]\n        [System.NonSerialized] public HandKey ThrustBack = K(new Vector3(0.22f, -0.04f, 0.3f), new Vector3(-0.08f, -0.04f, 1f), new Vector3(-1f, 0.05f, -0.1f), new Vector3(0.3f, 0.7f, -0.65f), 1f, 25f);',
 '[Tooltip("Saplama hazirligi: iki el birlikte geri cekilir, uc nisangahta kalir")]\n        [System.NonSerialized] public HandKey ThrustBack = K(new Vector3(0.18f, -0.2f, 0.27f), new Vector3(-0.17f, 0.17f, 1.44f), new Vector3(-0.35f, 1f, 0f), new Vector3(0.45f, -0.7f, -0.55f), 1f, 40f);'),
('[Tooltip("Saplama: kol one uzanir, mizrak yatay nisangaha saplar")]\n        [System.NonSerialized] public HandKey ThrustOut = K(new Vector3(0.14f, -0.11f, 0.62f), new Vector3(-0.074f, 0.053f, 1f), new Vector3(-1f, 0.05f, -0.1f), new Vector3(0.25f, 0.6f, -0.76f), 1f, 25f);',
 '[Tooltip("Saplama: iki kol one iter, uc nisangaha girer")]\n        [System.NonSerialized] public HandKey ThrustOut = K(new Vector3(0.09f, -0.15f, 0.72f), new Vector3(-0.085f, 0.145f, 1.44f), new Vector3(-0.35f, 1f, 0f), new Vector3(0.4f, -0.6f, -0.7f), 1f, 40f);'),
('        [Tooltip("Saplamada mizrak elde one kayar: sapin ~1/3\'unden tutulur (m)")] public float ThrustChoke = 0.42f;\n        float meleeSpearSlide;\n','        float melee2H;   // iki elli saplama suruyor\n'),
])
patch(G+'PrimalSpearThrower.Knife.cs',[
("            meleeSpearSlide = 0f;\n","            melee2H = 0f;\n"),
("""                float tot = MeleeTotal(false);
                meleeSpearSlide = ThrustChoke * Smooth(Mathf.Min(mt / MWind, (tot - mt) / MRecover));
                // sol el: denge icin geriye-asagi cekilir
                float lw = MeleeLunge(mt, false) * 0.6f;
                PalmT lb = gL; lb.Pos += new Vector3(-0.04f, -0.08f, -0.08f);
                gL = PalmT.L(gL, lb, lw);
""","                melee2H = 1f;   // sol el de sapta kalir (leftHold), iki elle iter\n"),
])
s=io.open(G+'PrimalSpearThrower.Knife.cs',encoding='utf-8',newline='').read()
s=s.replace("        /// <summary>Onizleme durumlari","        // TODO item4\n        void CutLean(ref Vector3 p, ref Vector3 e, ref float st) { }\n\n        /// <summary>Onizleme durumlari",1)
io.open(G+'PrimalSpearThrower.Knife.cs','w',encoding='utf-8',newline='').write(s)
