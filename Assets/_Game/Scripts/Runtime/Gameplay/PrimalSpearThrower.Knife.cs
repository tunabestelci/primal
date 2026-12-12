using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Cakmaktasi bicak (kemerde). F: sag el mizragi asagi-arkaya (sirta) atar, kalcadaki bicagi kavrar ve
    /// one kaldirir; F tekrar (ya da sag tik = mizrak) bicagi geri koyar, mizrak ayni yoldan gelir.
    /// Kasaplik yalniz bicakla (PrimalCarry.LooksAtCut / KnifeOut). Bicakla kesme: testere gibi ileri-geri,
    /// sol el lesi bastirir. Bicak ayni zamanda zayif yakin dovus silahi (sol tik, cok kisa menzil).
    /// Model: Art/Models/Actors/Knife.fbx (Tools/Blender/primal_knife.py), PrimalHandsKit.KnifeModel.
    /// </summary>
    public partial class PrimalSpearThrower
    {
        [Header("Bicak")]
        [Tooltip("Bos ise PrimalHandsKit.KnifeModel")]
        public GameObject KnifeModel;
        [Tooltip("Kemerden cekme suresi (sn)")] public float KnifeDrawTime = 0.62f;
        [Tooltip("Geri koyma suresi (sn)")] public float KnifeSheathTime = 0.5f;

        [Tooltip("Bicak tutusu: dik yumruk, agiz ileri-yukari, bilek duz")]
        [System.NonSerialized] public HandKey KnifeGrip = K(new Vector3(0.2f, -0.24f, 0.42f), new Vector3(-0.2f, 0.78f, 0.6f), new Vector3(-0.97f, 0.05f, -0.2f), new Vector3(0.24f, -0.34f, -0.9f), 1f, 26f);
        [Tooltip("Kalca (kemer): el goruntunun altinda")]
        [System.NonSerialized] public HandKey KnifeHip = K(new Vector3(0.3f, -0.8f, 0.1f), new Vector3(0.05f, -0.35f, 1f), new Vector3(-1f, 0f, 0f), new Vector3(0.25f, 0.2f, -0.95f), 1f, 30f);
        [Tooltip("Mizrak sirta / asagi atilirken (cekmenin ilk yarisi)")]
        [System.NonSerialized] public HandKey SpearStow = K(new Vector3(0.36f, -0.72f, 0.12f), new Vector3(0.15f, 0.55f, 1f), new Vector3(-0.95f, 0f, -0.2f), new Vector3(0.25f, -0.3f, -0.92f), 1f, 30f);
        [Tooltip("Bicakla kesme: avuc asagi, agiz sola-asagi (govde boyunca), testere ekseni agiz boyunca; bilek duz")]
        [System.NonSerialized] public HandKey KnifeCutGrip = K(new Vector3(0.14f, -0.15f, 0.6f), new Vector3(-0.93f, -0.26f, 0.26f), new Vector3(0.47f, -0.72f, 0.51f), new Vector3(0.1f, -0.45f, -0.89f), 1f, 16f);
        [Tooltip("Testere vurusu genligi (m)")] public float KnifeSawReach = 0.06f;

        Transform heldKnife;
        float knifeK;          // 0 mizrak elde, 1 bicak elde (cekme animasyonu ilerlemesi)
        float knifeTarget;     // 0 / 1
        int knifeDir;
        PrimalHandRig.Pose knifePose;

        /// <summary>Bicak tamamen cekilmis ve elde (kasaplik bunu ister).</summary>
        public bool KnifeOut { get { return knifeTarget > 0f && knifeK >= 1f; } }
        /// <summary>Bicak cekiliyor ya da elde.</summary>
        public bool KnifeWanted { get { return knifeTarget > 0f; } }

        void BuildKnife()
        {
            var model = KnifeModel != null ? KnifeModel : (kit != null ? kit.KnifeModel : null);
            if (model == null || grip == null) return;
            heldKnife = Instantiate(model, grip).transform;
            heldKnife.name = "HeldKnife";
            heldKnife.localPosition = Vector3.zero;     // pivot = sapin ortasi = avuctaki sap merkezi
            heldKnife.localRotation = Quaternion.identity;
            SetupViewRenderer(heldKnife.gameObject, kit != null ? kit.SpearMaterial : null);
            heldKnife.gameObject.SetActive(false);
        }

        /// <summary>F: bicagi cek / geri koy.</summary>
        public void ToggleKnife()
        {
            knifeTarget = knifeTarget > 0f ? 0f : 1f;
            if (Application.isPlaying) PrimalSfx.Play2D(PrimalSfx.Id.Whoosh, 0.12f, knifeTarget > 0f ? 1.25f : 1.6f);
        }

        void UpdateKnifeDraw(float dt)
        {
            float prev = knifeK;
            float dur = knifeTarget > 0f ? KnifeDrawTime : KnifeSheathTime;
            knifeK = Mathf.MoveTowards(knifeK, knifeTarget, dt / Mathf.Max(0.05f, dur));
            knifeDir = knifeK > prev ? 1 : (knifeK < prev ? -1 : 0);
            if (!Application.isPlaying) return;
            // kalcada el degistirme ani: deri kin / kayis sesi
            if ((prev - 0.45f) * (knifeK - 0.45f) <= 0f && prev != knifeK)
                PrimalSfx.Play2D(PrimalSfx.Id.SpearGrab, 0.3f, knifeDir > 0 ? 1.45f : 1.3f);
            if (knifeDir > 0 && prev < 1f && knifeK >= 1f)
                PrimalSfx.Play2D(PrimalSfx.Id.Clink, 0.06f, 1.9f);
            if (knifeDir < 0 && prev > 0f && knifeK <= 0f)
                PrimalSfx.Play2D(PrimalSfx.Id.SpearGrab, 0.35f, Random.Range(0.92f, 1.05f));
        }

        /// <summary>Cekme / tutus / yakin dovus: sag el anahtar pozunu ve gorunurlukleri degistirir.</summary>
        void AnimateKnifeAndMelee(ref HandKey hk, ref PalmT gL, ref float lReach, ref float squeeze, ref float open,
                                  ref float relax, ref bool spearVisible, ref bool spearFree, out bool knifeVisible)
        {
            knifeVisible = false;
            melee2H = 0f;
            float mt = clock - meleeStart;
            bool melee = mt >= 0f && mt < MeleeTotal(meleeKnife);

            // mizrakla saplama (bicak yokken)
            if (melee && !meleeKnife && knifeK <= 0f)
            {
                hk = MeleeKey(hk, ThrustBack, ThrustOut, mt, false);
                squeeze += 6f + 10f * MeleeLunge(mt, false);
                melee2H = 1f;   // sol el de sapta kalir (leftHold), iki elle iter
            }

            if (knifeK <= 0f) return;
            float k = knifeK;
            HandKey ready = KnifeGrip;
            if (melee && meleeKnife) { ready = MeleeKey(KnifeGrip, KnifeStabBack, KnifeStabOut, mt, true); squeeze += 8f * MeleeLunge(mt, true); }
            HandKey dk;
            if (k < 0.4f) dk = HandKey.L(hk, SpearStow, Smooth(k / 0.4f));
            else if (k < 0.5f) dk = HandKey.L(SpearStow, KnifeHip, Smooth((k - 0.4f) / 0.1f));
            else dk = HandKey.L(KnifeHip, ready, knifeDir >= 0 ? EaseOutBack((k - 0.5f) / 0.5f) : Smooth((k - 0.5f) / 0.5f));
            hk = dk;
            spearFree = false;
            spearVisible &= k < 0.45f;
            knifeVisible = k >= 0.45f;
            // kalcada kavrama: el acilip kapanir
            float grab = Mathf.Clamp01(1f - Mathf.Abs(k - 0.45f) / 0.1f);
            open = Mathf.Max(open, grab * 0.7f);
            relax *= 1f - Smooth(k * 2f);
            squeeze += 3f * Smooth((k - 0.5f) * 2f);
        }

        /// <summary>Bicakla kesme: lese dogru egilmis testere hareketi; sol el lesi bastirir.</summary>
        void AnimateKnifeCut(float env, ref HandKey hk, ref PalmT gL, ref float lReach, ref float squeeze, ref float open, ref float relax)
        {
            float t = clock - cutStart;
            float ph = Mathf.Max(0f, t - 0.06f) / cutStrokeTime;
            float p = ph - Mathf.Floor(ph);
            if (ph >= cutStrokes) p = 0f;
            // geri (0) -> ileri baski (0.55, PrimalCarry darbesi) -> geri
            float saw = -Mathf.Cos(p * Mathf.PI * 2f);
            float press = Mathf.Sin(p * Mathf.PI);
            HandKey ck = KnifeCutGrip;
            Vector3 an = ck.Aim.normalized;
            Vector3 sawAxis = new Vector3(an.x, an.y * 0.3f, an.z * 0.6f).normalized;
            ck.Pos += sawAxis * (KnifeSawReach * saw) + Vector3.down * (0.018f * press);
            ck.Aim = an + new Vector3(0f, -0.08f * press, 0.06f * saw);
            hk = HandKey.L(hk, ck, env);
            squeeze += (4f + 5f * press) * env;
            open *= 1f - env;
            relax *= 1f - env;
            PalmT lc = P(LeftCutPos + new Vector3(0f, -0.01f, 0.005f) * press, LeftCutFingers, LeftCutPalm, LeftCutElbow);
            gL = PalmT.L(gL, lc, env);
            lReach *= 1f - env;
        }

        static readonly int VMWorldId = Shader.PropertyToID("_PrimalVMWorld");

        PrimalCutAnim CutA { get { return carry != null ? carry.CutAnim : null; } }

        void CutLean(ref Vector3 p, ref Vector3 e, ref float st)
        {
            var a = CutA;
            if (a == null || a.LeanW <= 0f) return;
            float k = Smooth(a.LeanW);
            p = Vector3.Lerp(p, a.LeanPos, k);
            // c15b: donus kuaterniyonla karisir (Euler acilarini dogrusal karistirmak geri donuste ufku 45-90 derece yatiriyordu)
            Vector3 qe = Quaternion.Slerp(Quaternion.Euler(e), Quaternion.Euler(a.LeanEuler), k).eulerAngles;
            e = new Vector3(leanE.x + Mathf.DeltaAngle(leanE.x, qe.x), leanE.y + Mathf.DeltaAngle(leanE.y, qe.y), leanE.z + Mathf.DeltaAngle(leanE.z, qe.z));
            st = 0.07f;
        }

        /// <summary>Viewmodel FOV olcegi (PrimalViewmodel.shader _PrimalVMFovScale). Kesimde 1'e iner: eller ve on kollar gercek
        /// boyutta, dunya FOV'uyla cizilir (sabit dar viewmodel FOV'u onlari ~1.3 kat buyutup ekrani dolduruyordu).</summary>
        float VmFovK()
        {
            float vmFov = kit != null ? kit.ViewmodelFov : cam.fieldOfView;
            float k = rigR != null ? Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Tan(vmFov * 0.5f * Mathf.Deg2Rad) : 1f;
            var a = CutA;
            float w = a != null && !previewMode ? Smooth(Mathf.Max(a.KnifeW, a.LeftW)) : 0f;
            return Mathf.Lerp(k, 1f, w);
        }

        /// <summary>Dunya noktasi -> vm yereli; sabit viewmodel FOV'u geri alinir ki ekranda tam o noktaya dussun.</summary>
        Vector3 WorldToVm(Vector3 w)
        {
            Vector3 c = cam.transform.InverseTransformPoint(w);
            float k = VmFovK(); c.x /= k; c.y /= k;
            return vm.InverseTransformPoint(cam.transform.TransformPoint(c));
        }

        /// <summary>Kesimde dirsek ucu: ekranin alt koselerinin disinda, kameraya yakin (0.15 m, yakin duzlemin onunde): on kol
        /// kameraya dogru kisalarak alt koseden girer, ekranda yalniz el ve bilek kalir.
        /// On kollar alt koselerden capraz gelir; goz ile kesik arasina, ekranin ortasina girmez. Kollar caprazlanmaz.</summary>
        Vector3 ShoulderR0 { get { return new Vector3(0.25f, -0.24f, 0.24f); } }
        Vector3 ShoulderL0 { get { return new Vector3(Mathf.Lerp(-0.25f, -0.13f, CutA != null ? CutA.Cross : 0f), -0.24f, 0.24f); } }
        /// <summary>c15b: dirsek dayanagi goruntunun alt kosesinin disindaki ayni bakis isini uzerinde kayar: el uzaktaysa dirsek de
        /// one gelir (kol uzanir), boylece el kesige yetisir, on kolun ucu yine ekran disinda kalir. Yakinda (z 0.24) on kol
        /// kameranin dibinde kocaman gorunuyordu; uzakta daha ince gorunur.</summary>
        float anchorTR = 1f, anchorTL = 1f;
        static float AnchorT(Vector3 a0, Vector3 p)
        {
            for (float t = 1f; t <= 2.4f; t += 0.05f) if ((p - a0 * t).magnitude <= ArmMax - 0.08f) return t;   // ArmFade'in basladigi yerin icinde
            return Mathf.Clamp(Vector3.Dot(p, a0) / a0.sqrMagnitude, 1f, 2.4f);
        }
        Vector3 ShoulderR { get { return ShoulderR0 * anchorTR; } }
        Vector3 ShoulderL { get { return ShoulderL0 * anchorTL; } }
        /// <summary>On kol olcegi (kalinligi da buyutur): yalniz dirsek ucunu goruntu disina tasiyacak kadar; kol "kutuk" gibi sismez.</summary>
        float ArmFor(Vector3 p, Vector3 shoulder)
        {
            // dirsek ucu goruntu disina cikacak kadar (gercek ekran kesiti: kamera FOV'u / vm olcegi); gereksiz uzamaz, kol kalinlasmaz
            float tv = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(0.2f, VmFovK()), th = tv * Mathf.Max(1f, cam.aspect);
            Vector3 d = shoulder - p; float L = d.magnitude; if (L < 1e-4f) return 1f; d /= L;
            for (float s = 1f; s < 1.42f; s += 0.04f)
            {
                Vector3 e = p + d * (0.42f * s);
                if (e.z < 0.02f || Mathf.Abs(e.y) > 1.06f * tv * e.z || Mathf.Abs(e.x) > 1.06f * th * e.z) return Mathf.Min(1.42f, s + 0.06f);
            }
            return 1.42f;
        }
        /// <summary>Kol en cok bu kadar uzar; goz yaklasana dek el hedefe dogru uzanmis kalir (kol koku gorunmez).</summary>
        /// c15b: on kolun (olcekli en cok 0.42*1.35 m) dirsek ucu her zaman goruntu disindaki dayanaga yetisir: el bundan uzaga gidemez
        /// (eskiden 0.9 m'ye kadar uzaniyor, on kolun ucu ekranin ortasinda yuvarlak bir kutuk gibi kaliyordu).
        const float ArmMax = 0.57f;
        static Vector3 ArmReach(Vector3 p, Vector3 shoulder) { return shoulder + Vector3.ClampMagnitude(p - shoulder, ArmMax); }
        /// <summary>Hedef dayanaktan kol boyunu asiyorsa el birakir (0..1 agirlik carpani).</summary>
        static float ArmFade(Vector3 p, Vector3 shoulder) { return 1f - Smooth(((p - shoulder).magnitude - (ArmMax - 0.05f)) / 0.09f); }
        Vector3 cutPalmS; bool cutPalmSet; float LeftWPrev;

        /// <summary>Kesimde sag el: bicak ucu yariktaki noktaya, agiz kesit duzleminde. Agirlik dondurur.</summary>
        float CutHands(ref HandKey hk, ref float squeeze, ref float open, ref float relax, out Vector3 flat)
        {
            flat = vm.up;
            var a = CutA;
            float w = a != null && !previewMode ? Smooth(a.KnifeW) : 0f;
            if (rigR != null) rigR.ArmScale = 1f;
            Shader.SetGlobalVector(VMWorldId, w > 0f ? new Vector4(Mathf.Clamp01(w * 3f - 1.6f), 0f, 0f, 0f) : Vector4.zero);
            if (w <= 0f) { cutPalmSet = false; return 0f; }
            Vector3 gp = WorldToVm(a.KnifeGrip), tip = WorldToVm(a.KnifeGrip + a.KnifeAim * 0.2f);
            // goz kesige inene dek / kol boyunu asan yerde el uzanmaz (on kolun dirsek ucu ekranda kutuk gibi gorunmesin)
            float atR = AnchorT(ShoulderR0, gp);
            anchorTR = w < 0.05f ? atR : Mathf.Lerp(anchorTR, atR, 1f - Mathf.Exp(-6f * Time.deltaTime));
            w *= ArmFade(gp, ShoulderR);
            if (w <= 0f) { cutPalmSet = false; return 0f; }
            Vector3 far = gp; gp = ArmReach(gp, ShoulderR); tip += gp - far;
            flat = a.KnifeFlat; if (Vector3.Dot(flat, vm.up + vm.right * 0.3f) < 0f) flat = -flat;
            // c15b: el bicak (sap) ekseni etrafinda, dogal on kol yonu ekranin sag-alt kosesindeki dayanaga en yakin gelecek sekilde
            // doner (on kol yariktan degil kesilmemis taraftan / alttan gelir, bilek kirilmaz). Avucun kameraya bakmasi (bilegin ici)
            // cezali; bicagin yassi yuzu avuca yakin kalir (bicak yumrukta burulmus durmaz).
            Vector3 aimW = vm.TransformDirection((tip - gp).normalized), gpW = vm.TransformPoint(gp);
            Vector3 toSh = (vm.TransformPoint(ShoulderR) - gpW).normalized, camF = cam.transform.forward;
            Vector3 b0 = Vector3.Cross(aimW, camF); if (b0.sqrMagnitude < 1e-4f) b0 = Vector3.Cross(aimW, vm.up);
            b0.Normalize(); Vector3 b1 = Vector3.Cross(aimW, b0);
            Vector3 best = -flat; float bs = -1e9f;
            for (int i = 0; i < 24; i++)
            {
                float ang = i * (Mathf.PI / 12f);
                Vector3 pc = b0 * Mathf.Cos(ang) + b1 * Mathf.Sin(ang);
                Vector3 fd = rigR != null ? rigR.GripRotation(aimW, pc, true) * rigR.ElbowH : -camF;
                float sc = Vector3.Dot(fd, toSh) - 0.7f * Mathf.Max(0f, -Vector3.Dot(pc, camF) - 0.1f) + 0.55f * Mathf.Abs(Vector3.Dot(pc, flat));
                if (sc > bs) { bs = sc; best = pc; }
            }
            if (!cutPalmSet || Vector3.Dot(cutPalmS, best) < -0.5f && w < 0.3f) { cutPalmS = best; cutPalmSet = true; }
            cutPalmS = Vector3.Slerp(cutPalmS, best, 1f - Mathf.Exp(-7f * Time.deltaTime)).normalized;
            // bicagin yassi yuzu avuca yarim yaklasir (yumrukta burulmus gorunmesin); agiz yine kesit duzlemine yakin
            Vector3 pf = Vector3.Dot(cutPalmS, flat) >= 0f ? cutPalmS : -cutPalmS;
            Vector3 fl2 = Vector3.ProjectOnPlane(Vector3.Slerp(flat, pf, 0.45f), aimW);
            if (fl2.sqrMagnitude > 1e-4f) flat = fl2.normalized;
            Vector3 palmVm = vm.InverseTransformDirection(cutPalmS);
            var ck = new HandKey
            {
                Pos = gp, Aim = (tip - gp).normalized, Palm = palmVm, Elbow = (ShoulderR - gp).normalized, Thumb = 1f, Bend = 55f
            };
            hk = HandKey.L(hk, ck, w);
            squeeze = Mathf.Lerp(squeeze, a.Squeeze, w);
            float flip = Mathf.Sin(Mathf.Clamp01(w) * Mathf.PI);
            open = Mathf.Max(open * (1f - w), flip * 0.35f); relax *= 1f - w;   // el icinde cevirirken parmaklar gevser
            if (rigR != null) rigR.ArmScale = Mathf.Lerp(1f, ArmFor(hk.Pos, ShoulderR), w);
            return w;
        }

        /// <summary>Kesimde sol el: parcayi kavrar ve ceker (parcayla birlikte hareket eder).</summary>
        void CutLeftHand(Vector3 trem)
        {
            var a = CutA;
            rigL.ArmScale = 1f;
            float w = a != null && !previewMode ? Smooth(a.LeftW) : 0f;
            if (w <= 0f) { LeftWPrev = 0f; return; }
            Vector3 n = a.LeftNormal.normalized;
            float atL = AnchorT(ShoulderL0, WorldToVm(a.LeftPoint));
            anchorTL = LeftWPrev < 0.05f ? atL : Mathf.Lerp(anchorTL, atL, 1f - Mathf.Exp(-6f * Time.deltaTime));
            LeftWPrev = w;
            // parmaklar omuzdan uzaga bakar: bilek kirilmaz, kol ekranin altindan gelir
            Vector3 sh = vm.TransformPoint(ShoulderL);
            Vector3 f = Vector3.ProjectOnPlane((a.LeftPoint - sh).normalized + cam.transform.up * 0.1f, n);
            if (f.sqrMagnitude < 0.02f) f = Vector3.ProjectOnPlane(cam.transform.up, n);
            f.Normalize();
            float sink = 0.028f - 0.03f * Smooth(a.Grab);      // kavrayinca avuc kurke gomulur (deriye degmeden havada durmaz)
            Vector3 wr0 = WorldToVm(a.LeftPoint + n * sink - f * 0.085f);
            w *= ArmFade(wr0, ShoulderL);
            if (w <= 0f) return;
            Vector3 wr = ArmReach(wr0, ShoulderL) + trem * 0.6f;
            // avuc kurke (kameradan uzaga): elin sirti gorunur, bilegin ici degil
            Quaternion cr = rigL.PalmToHand(f, (-n + f * 0.15f + Vector3.ProjectOnPlane(cam.transform.forward, f) * 0.35f).normalized);
            Vector3 w0 = rigL.Hand.position; Quaternion q0 = rigL.Hand.rotation;
            Vector3 wp = Vector3.Lerp(w0, vm.TransformPoint(wr), w);
            wp += cam.transform.up * 0.05f * Mathf.Sin(w * Mathf.PI);
            rigL.ArmScale = Mathf.Lerp(1f, ArmFor(wr, ShoulderL), w);
            rigL.PlaceHand(wp, Quaternion.Slerp(q0, cr, w));
            rigL.BendWrist((sh - wp).normalized, Mathf.Lerp(MaxWristBend, 85f, w));
            // uzanirken acik, deriye degince parmaklar kurkun ve etin icine kapanir; asilinca daha da sikar
            float g = Smooth(a.Grab);
            PrimalHandRig.Pose.Lerp(rigL.OpenPose, rigL.ReachPose, Smooth(w), tmpA);
            PrimalHandRig.Pose.Lerp(tmpA, rigL.CurledPose, g * (0.72f + 0.28f * a.Strain), tmpB);
            PrimalHandRig.Pose.Lerp(poseL, tmpB, w, poseL);
        }

        /// <summary>Onizleme durumlari: knife | draw (t = cekme ilerlemesi) | knifecut | knifestab | melee.</summary>
        void PreviewKnifeState(string state, float t)
        {
            switch (state)
            {
                case "knife": knifeTarget = 1f; knifeK = 1f; knifeDir = 0; break;
                case "draw": knifeTarget = 1f; knifeK = Mathf.Clamp01(t); knifeDir = 1; break;
                case "knifecut":
                    knifeTarget = 1f; knifeK = 1f; cutStrokes = 1; cutStrokeTime = 0.55f; cutStart = clock - (0.06f + t * 0.55f);
                    break;
                case "knifestab": knifeTarget = 1f; knifeK = 1f; meleeKnife = true; meleeStart = clock - t * MeleeTotal(true); break;
                case "melee": meleeKnife = false; meleeStart = clock - t * MeleeTotal(false); break;
            }
        }
    }
}
