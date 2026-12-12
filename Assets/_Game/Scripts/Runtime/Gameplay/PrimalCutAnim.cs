using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Kasaplik sahnesi (PrimalCarry surer, PrimalSpearThrower elleri buna gore koyar): egilip yaklasma, bicagi kesim cizgisine
    /// sokma ve cizgi boyunca cekme, sol elle parcayi kavrayip cekme, kopma (kisa asilma), parcayi disari alma.
    /// Sol tik birakilirsa yarik kapanir gibi daralir ve bekler; ayni yere tekrar basinca kaldigi yerden surer.
    /// </summary>
    public class PrimalCutAnim
    {
        public enum Phase { None, Cut, Paused, Pull }
        public Phase State { get; private set; }
        public float Progress { get; private set; }
        public PrimalButcher Target { get { return bu; } }
        public int RegionId { get { return reg != null ? reg.Id : -1; } }
        public PrimalButcher.Region Region { get { return reg; } }
        public Vector3 HitWorld { get { return space != null ? space.TransformPoint(hitL) : Vector3.zero; } }
        public bool Busy { get { return State == Phase.Cut || State == Phase.Pull; } }
        public bool Done { get { return State == Phase.Cut && Progress >= 1f; } }
        /// <summary>Iki nokta arasi yakin dovus vb. beklesin: eller hala kesimde.</summary>
        public bool HandsIn { get { return Busy || KnifeW > 0.05f || LeftW > 0.05f; } }

        // ellere hedefler (dunya)
        public float KnifeW, LeftW, Strain;
        public Vector3 KnifeGrip, KnifeAim, KnifeFlat, LeftPoint, LeftNormal;
        public float Squeeze;
        /// <summary>Sol elin parmaklari derinin/kurkun icine kapanma derecesi (0 acik uzanir, 1 sikica kavradi).</summary>
        public float Grab;
        /// <summary>Bicak etin icinde (kan akisi / ses).</summary>
        public bool InMeat { get; private set; }
        /// <summary>Parca kesigin saginda (0..1): kollar ekranin altindan yan yana gelir, birbirini ve yarigi ortmez.</summary>
        public float Cross;
        // kamera egilmesi (Head uzayi)
        public Vector3 LeanPos, LeanEuler; public float LeanW;

        PrimalButcher bu; PrimalButcher.Region reg; PrimalButcher.CutPreview pv;
        Transform space; Vector3 hitL, hitNL;
        float total, time, pausedAt, hold, startT, strokeLen, pieceKg, pullT;
        PrimalMeatPiece piece; Vector3 pieceGripL, pieceNormL;
        int lastStroke; float tug, tugTime = -10f;
        Vector3 focus; float bigK;
        // testere vuruslari: her biri farkli sure / boy / baski; bazilarinda deri-zar takilmasi (snag)
        float[] sDur, sAmp, sAdv, sPres, sSnag, sSnagLen; int sN; float sSum;
        float sawS, sawV, press, snagK, rollN, lastSnagRel = -1f; int snagStroke = -1;
        Vector3 eyeDir0;

        public bool CanResume(PrimalButcher b, PrimalButcher.Region r)
        {
            return State == Phase.Paused && b == bu && reg != null && r != null && r.Id == reg.Id && pv != null && pv.Alive && pv.CutNo == b.CutNumber;
        }

        public void Begin(PrimalButcher b, PrimalButcher.Region r, RaycastHit hit, int strokes, float strokeTime, Camera cam)
        {
            if (CanResume(b, r)) { State = Phase.Cut; startT = Time.time; return; }
            Clear();
            bu = b; reg = r; strokeLen = strokeTime; total = strokes * strokeTime; time = 0f; Progress = 0f; lastStroke = 0; hold = 1f;
            pieceKg = b.AimMass; bigK = Mathf.Clamp01((pieceKg - 150f) / 500f);
            b.ClearAim();
            pv = b.BuildPreview(r, hit.point, hit.normal, cam.transform);
            if (pv == null) { Clear(); return; }
            space = b.MeshSpace; hitL = space.InverseTransformPoint(hit.point); hitNL = space.InverseTransformDirection(hit.normal);
            Vector3 p, o, t; pv.Front(0f, out p, out o, out t); focus = p; viewO = o; eyeOff = Vector3.zero; gripSet = false; Cross = 0f; Grab = 0f;
            GenStrokes(strokes, strokeTime, r.Id * 7919 + b.CutNumber * 104729 + Mathf.RoundToInt(Time.time * 10f));
            Vector3 pm, om, tm; pv.Front(0.4f, out pm, out om, out tm);
            Vector3 back = -cam.transform.forward; back.y = 0f; back = back.sqrMagnitude > 1e-4f ? back.normalized : Vector3.back;
            Vector3 omf = om; if (omf.y < -0.2f) omf = Vector3.ProjectOnPlane(omf, Vector3.up);
            eyeDir0 = (back * 0.45f + omf * 0.35f + Vector3.up * 1.6f).normalized;   // yedek (kesit duzlemi yataysa)
            planOk = PlanEye(cam.transform);
            if (planOk)
            {
                // yay, baslangic ucu ve sol elin tutacagi yer planlanan gozden secilir (oyuncunun ilk bakisindan degil)
                Vector3 r0 = Vector3.Cross(Vector3.up, planF).normalized, u0 = Vector3.Cross(planF, r0);
                pv.Reaim(planEye, r0, u0);
                pv.Front(0f, out p, out o, out t); focus = p; viewO = o;
            }
            State = Phase.Cut; startT = Time.time;
            PrimalSfx.Play(PrimalSfx.Id.Flesh, hit.point, 0.35f, 0.75f);
        }

        /// <summary>Basili tutarken hedeften cok donulmedi mi (kilitli nisan).</summary>
        public bool Aimed(Transform head, Vector3 feet, float reach)
        {
            if (space == null || bu == null || pv == null || !pv.Alive || bu.CutNumber != pv.CutNo) return false;
            Vector3 d = HitWorld - head.position;
            Vector3 f = focus - head.position;
            return (Vector3.Angle(head.forward, d) < 24f || Vector3.Angle(head.forward, f) < 24f) && Vector3.Distance(HitWorld, feet) < reach + 1.4f;
        }

        public void Pause()
        {
            if (State != Phase.Cut) return;
            State = Phase.Paused; pausedAt = Time.time;
        }

        /// <summary>Her kare (PrimalCarry.Update). Cut asamasinda ilerletir, gorseli ve el hedeflerini kurar.</summary>
        public void Tick(Transform head, Transform camT, float dt)
        {
            // kesim disinda eller son hallerinde kameraya bagli kalir (goz geri cekilirken kol savrulmasin)
            if (State != Phase.Cut && (KnifeW > 0f || LeftW > 0f))
            {
                KnifeGrip = camT.TransformPoint(kgL); KnifeAim = camT.TransformDirection(kaL); KnifeFlat = camT.TransformDirection(kfL);
                if (State == Phase.None) { LeftPoint = camT.TransformPoint(lpL); LeftNormal = camT.TransformDirection(lnL); }
            }
            TickInner(head, camT, dt);
            if (State == Phase.Cut) { kgL = camT.InverseTransformPoint(KnifeGrip); kaL = camT.InverseTransformDirection(KnifeAim); kfL = camT.InverseTransformDirection(KnifeFlat); }
            if (State != Phase.None) { lpL = camT.InverseTransformPoint(LeftPoint); lnL = camT.InverseTransformDirection(LeftNormal); }
        }
        Vector3 kgL, kaL, kfL, lpL, lnL; bool gripSet;

        void TickInner(Transform head, Transform camT, float dt)
        {
            if (State == Phase.None)
            {
                KnifeW = Mathf.MoveTowards(KnifeW, 0f, dt / 0.28f); LeftW = Mathf.MoveTowards(LeftW, 0f, dt / 0.3f); LeanW = Mathf.MoveTowards(LeanW, 0f, dt / 0.35f); Strain = 0f;
                Grab = Mathf.MoveTowards(Grab, 0f, dt / 0.3f); InMeat = false;
                return;
            }
            if (State == Phase.Pull) { TickPull(head, camT, dt); return; }
            if (bu == null || pv == null || !pv.Alive || bu.CutNumber != pv.CutNo || reg == null || reg.Cut) { Clear(); return; }

            bool on = State == Phase.Cut;
            KnifeW = Mathf.MoveTowards(KnifeW, on ? 1f : 0f, dt / (on ? 0.3f : 0.25f));
            // sol el, goz yerine oturunca o bakisa gore tutacak yer secer
            if (on && !gripSet && LeanW > 0.95f) { pv.PickGrip(camT.position, camT.right); gripSet = true; }
            // tutulacak yer kol boyunu asiyorsa sol el hic uzanmaz (havada asili el / ekranda kutuk gibi on kol olmasin)
            Vector3 lpc = camT.InverseTransformPoint(LeftPoint);
            bool lReach = lpc.z > 0.22f && lpc.magnitude < 0.82f;
            LeftW = Mathf.MoveTowards(LeftW, on && gripSet && lReach ? 1f : 0f, dt / (on ? 0.36f : 0.28f));
            LeanW = Mathf.MoveTowards(LeanW, on ? 1f : 0f, dt / (on ? 0.4f : 0.45f));
            hold = Mathf.MoveTowards(hold, on ? 1f : 0.35f, dt / (on ? 0.25f : 0.5f));
            if (!on && Time.time - pausedAt > 25f) { hold = Mathf.MoveTowards(hold, 0f, dt); if (hold <= 0.02f) { Clear(); return; } }

            float ph = 0f, stroke = 0f;
            InMeat = false;
            if (on && KnifeW > 0.85f)
            {
                time = Mathf.Min(total, time + dt);
                StrokeAt(time, dt, out ph, out stroke);
                PrimalButcher.StrokePhase = ph;
            }
            else { PrimalButcher.StrokePhase = -1f; press = Mathf.MoveTowards(press, 0.2f, dt * 2f); sawV = 0f; }

            // sol el: uzanir (acik), deriye/kurke kapanir, sonra her cekiste karsi yone asilir
            Grab = Mathf.MoveTowards(Grab, on && gripSet && LeftW > 0.85f ? 1f : (on ? 0f : Mathf.Min(Grab, 0.6f)), dt / 0.32f);
            pv.Apply(Progress, hold, tug, Grab * hold, Grab * hold * (0.2f + 0.8f * Progress) * (0.8f + 0.35f * tug));

            // ---- bicak: yassi yuzu kesit duzleminde (normal = duzlem normali), uc ete dogru (iceri) ve geriye (kesilmis yariga) egik,
            // agiz kesilmemis tarafa (ilerleme yonu) bakar. Testere: bicak kendi ekseni boyunca ice-disa kayar (vurus boyu/hizi degisir),
            // derinde baski artar, geri cekiste gevser. El kesigin onunde-disinda kalir, yarigi ortmez.
            Vector3 p, o, tan;
            pv.Front(Progress, out p, out o, out tan);
            Vector3 nW = space.TransformDirection(pv.N).normalized;
            float rW = pv.R * pv.Scale;
            // c15b: bicak etin icine daha az dalar (16 derece): sirti, yassi yuzu ve ucu acilan yarikta gorunur, yalniz agzi ette
            float tilt = (16f + 6f * press - 4f * (sawS / 0.075f) + 3f * Mathf.Sin(time * 1.3f + rollN)) * Mathf.Deg2Rad;
            // bicak kesik cizgisi boyunca yatar (kesit duzleminde): uc acilan yariga ve ete dogru ~30 derece dalar, sap kesilmemis tarafta.
            // Boylece bicak ekran duzlemine yakin durur: sirti ve yassi yuzu gorunur, testere gidip gelmesi cizgi boyunca okunur
            // (eskiden bicak dik asagi ete giriyordu: yukaridan yalniz yumruk ve topuz gorunuyordu).
            Vector3 aim = -tan * Mathf.Cos(tilt) - o * Mathf.Sin(tilt) + camT.up * 0.12f;
            aim -= nW * Vector3.Dot(aim, nW);
            aim.Normalize();
            // sap goze dogru kalkmaz (el goz ile kesik arasina girmez)
            float tow = Vector3.Dot(aim, camT.forward); if (tow > 0.35f) aim -= camT.forward * (tow - 0.35f);
            // sap kesigin saginda / altinda kalir (sag el ekranin sag-altindan gelir)
            float rt = Vector3.Dot(aim, camT.right); if (rt > 0.15f) aim -= camT.right * (rt - 0.15f);
            float dn = Vector3.Dot(aim, camT.up); if (dn < -0.1f) aim += camT.up * (-0.1f - dn);
            aim -= nW * Vector3.Dot(aim, nW) * 0.7f;
            aim.Normalize();
            // bilek: bicak kesigin acilan yuzunu izleyerek yatar (parcaya dogru), vurusla hafif sallanir; takilmada titrer
            float roll = 5f + 9f * Progress * hold + 3.5f * Mathf.Sin(ph * 2f * Mathf.PI + 0.6f) + 2.5f * rollN
                         + snagK * 2.2f * Mathf.Sin(Time.time * 2f * Mathf.PI * 21f);
            Vector3 flat = Quaternion.AngleAxis(roll, aim) * nW;
            float enter = Mathf.SmoothStep(0f, 1f, (KnifeW - 0.6f) / 0.4f);
            float jit = snagK * 0.0014f * Mathf.Sin(Time.time * 2f * Mathf.PI * 24f);
            // tutamak merkezinden derinin kesildigi noktaya: ince uzuvda bicak daha az girer
            float lc0 = Mathf.Lerp(0.165f, 0.14f, Mathf.Clamp01(rW / 0.25f)) - 0.012f * press;
            float lc = Mathf.Lerp(0.24f, lc0 + sawS + jit, enter);
            Vector3 gap = nW * 0.006f * Progress * hold + tan * (0.006f * press + 0.003f * snagK);   // agiz kesilmemis yere bastirir
            Cross = Mathf.MoveTowards(Cross, Mathf.Clamp01(Vector3.Dot(nW, camT.right) * 2f), dt * 3f);
            if (on)
            {
                KnifeAim = aim;
                KnifeGrip = p + gap - aim * lc;
                KnifeFlat = flat;
            }
            Squeeze = 4f + 7f * press + 4f * snagK;
            Strain = on ? Mathf.Lerp(0.06f, 0.4f, bigK) * (0.3f + 0.7f * Mathf.Max(press * 0.8f, Mathf.Max(tug, snagK))) : 0f;

            // ---- sol el
            pv.Grip(out LeftPoint, out LeftNormal);

            // ---- kan (blood): bicak etin icindeyken her kare
            if (on && enter > 0.9f && KnifeW > 0.85f)
            {
                InMeat = true;
                Vector3 a, oa, ta;
                pv.Front(0f, out a, out oa, out ta);
                PrimalFx.CutFlow(a, p, ((o + oa) * 0.5f).normalized, Progress, Mathf.Clamp(sawV / 0.25f, -1f, 1f), space, nW);
            }

            // ---- govde egilmesi: goz kesige yaklasir ve ona doner
            // goz kesige egilir (kol boyu kadar, ~0.6-0.9 m), yukaridan bakar: eller kol uzatmadan yetisir (on kol sismez),
            // kollar ekranin alt koselerinden gelir, kesik ekran ortasinin biraz ustunde acik kalir.
            // Bakis yonu kesim boyunca neredeyse sabit (kesik boynun etrafinda donerken kamera savrulmaz).
            // c15b: planli bakista goz bicagi izlemez (bicak ekranda yerinde sayiyordu): bakis yayin ortasinda durur, bicak ve el yarik
            // boyunca ekranda yol alir. Uzun yay (buyuk hayvan) ekrandan tasmasin diye bakis ucu biraz izler.
            Vector3 fT = p + o * 0.02f;
            if (planOk)
            {
                Vector3 a0, a1, am, ox, tx; pv.Front(0f, out a0, out ox, out tx); pv.Front(1f, out a1, out ox, out tx); pv.Front(0.5f, out am, out ox, out tx);
                float follow = Mathf.Lerp(0.22f, 0.8f, Mathf.Clamp01(((a1 - a0).magnitude - 0.25f) / 0.6f));
                fT = Vector3.Lerp(am + o * 0.02f, fT, follow);
            }
            focus = Vector3.Lerp(focus, fT, 1f - Mathf.Exp(-(planOk ? 1.6f : 4f) * dt));
            Vector3 eye;
            if (planOk)
            {
                // planlanan bakis (Begin: parca ekranin solunda / altinda, kollar alt koselerden, goz lese / kayaya / zemine girmez)
                // kesim boyunca sabit kalir; goz yalniz kesigin ucunu yavasca izler. Yol tikanirsa goz yukari kalkar.
                eye = focus - planF * planD;
                if (Time.frameCount % 4 == 0)
                {
                    float lift = 0f;
                    for (int i = 0; i < 6; i++) { if (!EyeBlocked(eye + Vector3.up * lift, focus, planRelaxed)) break; lift += 0.1f; }
                    eyeLift = lift;
                }
                eyeLiftS = Mathf.Lerp(eyeLiftS, eyeLift, 1f - Mathf.Exp(-5f * dt));
                eye += Vector3.up * eyeLiftS;
                Vector3 mv = Vector3.ClampMagnitude(eye - head.position, 3.2f);
                eyeOff = Vector3.Lerp(eyeOff, mv, 1f - Mathf.Exp(-6f * dt));
                // gecis yolunda lesin ustunden kavisle gecer (icinden degil)
                float far = (mv - eyeOff).magnitude;
                eye = head.position + eyeOff + Vector3.up * Mathf.Min(0.45f, far * 0.55f);
                Vector3 r0 = Vector3.Cross(Vector3.up, planF).normalized, u0 = Vector3.Cross(planF, r0);
                // kesigin ucu ekran ortasinin biraz ustunde ve solunda: alttan gelen kollar onu ortmez
                Vector3 lookPt = focus - u0 * (0.075f * planD / 0.6f) + r0 * 0.025f;
                LeanLook(head, eye, lookPt, 0.02f * tug * (1f + bigK), 0.35f * sawV - 1.2f * tug * bigK);
                return;
            }
            Vector3 d = focus - head.position; float dist = d.magnitude;
            float want = Mathf.Clamp(0.5f + 0.6f * rW, 0.6f, 0.9f);
            viewO = Vector3.Slerp(viewO.sqrMagnitude > 0.1f ? viewO : o, o, 1f - Mathf.Exp(-1.2f * dt));
            Vector3 vo = viewO; if (vo.y < -0.2f) vo = Vector3.ProjectOnPlane(vo, Vector3.up);
            Vector3 dir = (eyeDir0 + vo * 0.3f).normalized;
            if (dir.y < 0.7f) { dir.y = 0.7f; dir.Normalize(); }
            eye = focus + dir * want + camT.right * 0.07f;
            float gh; Vector3 gn;
            if (PrimalWorld.GroundHeight(eye, out gh, out gn)) eye.y = Mathf.Max(eye.y, gh + 0.45f);
            RaycastHit hb0;
            for (int i = 0; i < 4; i++)
            {
                Vector3 m0 = eye - head.position; float l0 = m0.magnitude;
                if (l0 < 0.01f || !Physics.SphereCast(head.position, EyeR, m0 / l0, out hb0, l0, PrimalLayers.PreyMask, QueryTriggerInteraction.Ignore)) break;
                eye += Vector3.up * 0.16f;
            }
            Vector3 mv2 = Vector3.ClampMagnitude(eye - head.position, 2.8f); float ml = mv2.magnitude; RaycastHit hb;
            if (ml > 0.01f && Physics.SphereCast(head.position, EyeR, mv2 / ml, out hb, ml, PrimalLayers.PreyMask, QueryTriggerInteraction.Ignore)) mv2 *= Mathf.Max(0f, hb.distance - 0.02f) / ml;
            eyeOff = Vector3.Lerp(eyeOff, mv2, 1f - Mathf.Exp(-8f * dt));
            eye = head.position + eyeOff;
            LeanTo(head, eye, focus, 0.02f * tug * (1f + bigK), 0.35f * sawV - 1.2f * tug * bigK);
        }

        // ------------------------------------------------------------------ kesim bakisi (goz plani)

        Vector3 planF, planEye; float planD, eyeLift, eyeLiftS; bool planOk, planRelaxed;
        /// <summary>Gozun carpabilecegi dunya (oyuncu, hayvan, Ignore Raycast haric: zemin, kaya, agac).</summary>
        const int WorldMask = ~((1 << PrimalLayers.Player) | (1 << PrimalLayers.Prey) | (1 << 2));
        static readonly float[] Phis = { 50f, 68f, 32f, 85f, 12f, -12f };
        static readonly float[] Pitches = { 55f, 66f, 77f };

        /// <summary>Goz burada olamaz: kaya / agac / zemin icinde ya da cok yakin, lesin derisine 0.2 m'den yakin, ya da kesik
        /// bu gozden lesin / kayanin arkasinda kaliyor.</summary>
        bool EyeBlocked(Vector3 e, Vector3 tgt, bool relaxed = false)
        {
            if (relaxed) tgt = e + (tgt - e).normalized * 0.111f;   // gevsek: yalniz goz cevresi (kesige bakis acik sayilir)
            if (Physics.CheckSphere(e, 0.16f, WorldMask, QueryTriggerInteraction.Ignore)) { blk[0]++; return true; }
            float gh; Vector3 gn;
            if (PrimalWorld.GroundHeight(e, out gh, out gn) && e.y < gh + 0.32f) { blk[1]++; return true; }
            if (Physics.Linecast(e, tgt, WorldMask, QueryTriggerInteraction.Ignore)) { blk[2]++; return true; }
            if (bu != null && !bu.EyeClear(e, tgt, relaxed ? 0.13f : 0.2f)) { blk[3]++; return true; }
            return false;
        }
        readonly int[] blk = new int[4];
        /// <summary>Test: son plan (bloke sebepleri: kure, zemin, cizgi, les).</summary>
        public string PlanInfo;

        /// <summary>Kesim bakisini secer: kesit duzlemi ekranda dik ya da yatik bir cizgi olur, kopacak parca ekranin solunda
        /// (ya da altinda) kalir. Sol el solda parcayi, sag el sagda bicagi tutar; ikisi de alt koselerden gelir, kesigin uzerinden
        /// gecmez. Goz ~55-77 derece yukaridan, kesige 0.55-0.86 m (kol boyu); kaya, zemin ve les icine girmeyen ilk aday secilir.
        /// Oyuncunun bakisindan cok donmek (> 75 derece) ve dik bakis cezali.</summary>
        bool PlanEye(Transform camT)
        {
            if (pv == null || !pv.HasRim || space == null) return false;
            Vector3 nW = space.TransformDirection(pv.N).normalized, cW = space.TransformPoint(pv.C);
            float rW = pv.R * pv.Scale;
            Vector3 nh = Vector3.ProjectOnPlane(nW, Vector3.up);
            for (int i = 0; i < 4; i++) blk[i] = 0;
            PlanInfo = "nh " + nh.magnitude.ToString("F2");
            if (nh.sqrMagnitude < 0.09f) return false;
            nh.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, nh);
            Vector3 look = camT.forward; look.y = 0f; look = look.sqrMagnitude > 1e-4f ? look.normalized : -nh;
            float D = Mathf.Clamp(0.5f + 0.3f * rW, 0.55f, 0.72f);
            float best = 1e9f; bool any = false;
            for (int pass = 0; pass < 2 && !any; pass++)
            for (int a = 0; a < Phis.Length; a++)
                for (int b = 0; b < Pitches.Length; b++)
                    for (int c = 0; c < 2; c++)
                    {
                        float phi = Phis[a] * Mathf.Deg2Rad, pit = Pitches[b] * Mathf.Deg2Rad, dd = D + c * 0.14f;
                        Vector3 fh = (-nh * Mathf.Cos(phi) + side * Mathf.Sin(phi)).normalized;
                        Vector3 f = fh * Mathf.Cos(pit) - Vector3.up * Mathf.Sin(pit);
                        Vector3 tq = Vector3.ProjectOnPlane(-f, nW); tq = tq.sqrMagnitude > 1e-4f ? tq.normalized : Vector3.up;
                        Vector3 tgt = cW + tq * rW * 0.8f;
                        Vector3 e = tgt - f * dd;
                        float yaw = Vector3.Angle(look, fh);
                        float sc = Mathf.Abs(Phis[a] - 50f) / 45f + Mathf.Max(0f, yaw - 75f) / 45f + b * 0.3f + c * 0.25f + 0.1f * Vector3.Distance(e, camT.position);
                        if (sc >= best || EyeBlocked(e, tgt, pass == 1)) continue;
                        best = sc; planF = f; planD = dd; planEye = e; any = true; planRelaxed = pass == 1;
                        PlanInfo = "pass " + pass + " nh " + nh.magnitude.ToString("F2") + " phi " + Phis[a] + " pit " + Pitches[b] + " D " + dd.ToString("F2") + " yaw " + yaw.ToString("F0");
                    }
            PlanInfo += " blk " + blk[0] + "/" + blk[1] + "/" + blk[2] + "/" + blk[3];
            eyeLift = eyeLiftS = 0f;
            return any;
        }

        /// <summary>Goz konumu + bakis (dunya) -> Head uzayinda egilme. Donus tam (kesim bakisi oyuncunun bakisindan 180 dereceye
        /// kadar donebilir); Euler acilari onceki kareye gore surekli tutulur (yumusatma ters yoldan donmesin).</summary>
        Vector3 lookH;
        void LeanLook(Transform head, Vector3 eye, Vector3 look, float back, float roll)
        {
            Vector3 f = (look - eye).normalized;
            // c15b: dik asagi / yukari bakista LookRotation'in yonu belirsizlesir (kamera kendi etrafinda donuyordu): yatay bilesen en az 0.3
            Vector3 fh = new Vector3(f.x, 0f, f.z);
            if (fh.sqrMagnitude > 1e-4f && fh.magnitude > 0.3f) lookH = fh.normalized;
            else
            {
                Vector3 dh = lookH.sqrMagnitude > 0.5f ? lookH : (fh.sqrMagnitude > 1e-6f ? fh.normalized : Vector3.forward);
                f = (dh * 0.3f + Vector3.up * (f.y < 0f ? -0.954f : 0.954f)).normalized;
            }
            Quaternion q = Quaternion.Inverse(head.rotation) * Quaternion.LookRotation(f, Vector3.up) * Quaternion.Euler(0f, 0f, roll);
            Vector3 e = q.eulerAngles;
            LeanEuler = new Vector3(LeanEuler.x + Mathf.DeltaAngle(LeanEuler.x, e.x), LeanEuler.y + Mathf.DeltaAngle(LeanEuler.y, e.y), LeanEuler.z + Mathf.DeltaAngle(LeanEuler.z, e.z));
            Vector3 l = head.InverseTransformDirection(f);
            LeanPos = head.InverseTransformVector(eye - head.position) - l * back;
        }

        const float BladeLen = 0.205f, EyeR = 0.16f;
        Vector3 eyeOff;
        Vector3 viewO;

        void LeanTo(Transform head, Vector3 eye, Vector3 look, float back, float roll)
        {
            Vector3 l = head.InverseTransformDirection((look - eye).normalized);
            // kesik ekran ortasinin biraz ustunde ve solunda: alttan gelen kollar ve sagdaki bicak eli onu ortmez
            float yaw = Mathf.Atan2(l.x, l.z) * Mathf.Rad2Deg + 3f, pit = -Mathf.Asin(Mathf.Clamp(l.y, -1f, 1f)) * Mathf.Rad2Deg + 2f;
            LeanEuler = new Vector3(Mathf.Clamp(pit, -45f, 55f), Mathf.Clamp(yaw, -105f, 105f), roll);
            LeanPos = head.InverseTransformVector(eye - head.position) - l * back;
        }

        void Lean(Transform head, Vector3 d, float go, float back, float roll)
        {
            Vector3 l = head.InverseTransformDirection(d.normalized);
            // kesik ekranin ortasindan biraz asagida kalsin
            float yaw = Mathf.Atan2(l.x, l.z) * Mathf.Rad2Deg, pit = -Mathf.Asin(Mathf.Clamp(l.y, -1f, 1f)) * Mathf.Rad2Deg - 3f;
            LeanEuler = new Vector3(Mathf.Clamp(pit, -30f, 30f), Mathf.Clamp(yaw, -35f, 35f), roll);
            LeanPos = l * Mathf.Max(0f, go - back);
        }

        void OnStroke(int i)
        {
            Vector3 p, o, t; pv.Front(Progress, out p, out o, out t);
            PrimalSfx.Play(PrimalSfx.Id.Flesh, p, 0.45f, Random.Range(0.72f, 1.05f));
            if ((i & 1) == 1) PrimalSfx.Play(PrimalSfx.Id.Draw, p, 0.18f, Random.Range(0.6f, 0.75f));
            PrimalFeel.Shake(0.006f + 0.012f * bigK);
            tugTime = Time.time + 0.05f;
        }

        // ------------------------------------------------------------------ testere vuruslari

        void GenStrokes(int strokes, float strokeTime, int seed)
        {
            var rnd = new System.Random(seed);
            System.Func<float, float, float> R = (a, b) => a + (b - a) * (float)rnd.NextDouble();
            sN = Mathf.Max(5, strokes + 2);
            sDur = new float[sN]; sAmp = new float[sN]; sAdv = new float[sN]; sPres = new float[sN]; sSnag = new float[sN]; sSnagLen = new float[sN];
            float dsum = 0f, asum = 0f;
            for (int i = 0; i < sN; i++)
            {
                bool first = i == 0, last = i == sN - 1;
                sDur[i] = first ? 1.25f : R(0.78f, 1.22f);
                sAmp[i] = first ? 0.45f : (last ? R(0.8f, 1f) : R(0.62f, 1.12f));
                sPres[i] = first ? 0.75f : R(0.62f, 1f);
                // deri ilk vurusta direnir; arada zar / sinir takilir
                sSnag[i] = (first || rnd.NextDouble() < 0.38) ? R(0.28f, 0.62f) : -1f;
                sSnagLen[i] = R(0.1f, 0.2f) * (first ? 1.3f : 1f);
                sAdv[i] = sAmp[i] * sPres[i] * (first ? 0.55f : 1f) * (sSnag[i] >= 0f ? 0.85f : 1f);
                dsum += sDur[i]; asum += sAdv[i];
            }
            float tot = strokes * strokeTime * 1.2f;
            for (int i = 0; i < sN; i++) { sDur[i] *= tot / dsum; sAdv[i] /= asum; sAmp[i] *= 0.065f; }   // c15b: gercek testere boyu (~10-15 cm gidip gelme)
            total = tot; sSum = 0f; sawS = sAmp[0]; sawV = 0f; press = 0.3f; snagK = 0f; snagStroke = -1;
            rollN = R(-1f, 1f);
        }

        static float EaseOut3(float x) { x = Mathf.Clamp01(x); float y = 1f - x; return 1f - y * y * y; }
        static float Sm01(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

        /// <summary>t anindaki vurus: testere konumu (sawS, + = kesene dogru cekilmis), baski, ilerleme. Cekis kesmenin asil yonu
        /// (yavas, baskili, ilerler), itis hafif ve hizli (baski duser). Takilmada bicak durur, titrer, baski artar; sonra birden kurtulur.</summary>
        void StrokeAt(float t, float dt, out float ph, out float stroke)
        {
            int i = 0; float t0 = 0f, adv0 = 0f;
            while (i < sN - 1 && t >= t0 + sDur[i]) { t0 += sDur[i]; adv0 += sAdv[i]; i++; }
            float st = Mathf.Clamp(t - t0, 0f, sDur[i]), dur = sDur[i], amp = sAmp[i];
            const float pf = 0.62f;
            float pos, prs, snag = 0f;
            if (st < dur * pf)
            {
                float u = st / (dur * pf);
                float us = sSnag[i];
                if (us < 0f) pos = 0.5f - 0.5f * Mathf.Cos(Mathf.PI * u);
                else
                {
                    float h = Mathf.Clamp(sSnagLen[i] / (dur * pf), 0.1f, 0.35f), ps = us * 0.85f;
                    if (u < us) pos = ps * (1f - (1f - u / us) * (1f - u / us));
                    else if (u < us + h) { float k = (u - us) / h; pos = ps + 0.035f * k; snag = Mathf.Sin(Mathf.Min(1f, k * 1.4f) * Mathf.PI * 0.5f); }
                    else
                    {
                        float k = (u - us - h) / Mathf.Max(1e-3f, 1f - us - h);
                        pos = ps + 0.035f + (1f - ps - 0.035f) * EaseOut3(k);
                        snag = Mathf.Max(0f, 1f - k * 6f) * 0.6f;
                        if (snagStroke != i && k > 0f) { snagStroke = i; OnSnagRelease(); }
                    }
                }
                prs = sPres[i] * (0.32f + 0.68f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(u * 1.12f))) + 0.35f * snag;
                Progress = Mathf.Clamp01(adv0 + sAdv[i] * pos);
                ph = 0.5f * u;
                if (lastStroke != i || t <= dt * 1.5f) { lastStroke = i; OnStroke(i); }
                float tu = Mathf.Sin(Mathf.PI * u);
                tug = tu * (0.35f + 0.65f * Progress) * (0.6f + 0.4f * sPres[i]);
            }
            else
            {
                float v = (st - dur * pf) / (dur * (1f - pf));
                pos = 1f - Sm01(v);
                prs = 0.15f + 0.12f * Mathf.Sin(Mathf.PI * v);                 // geri itiste baski duser
                Progress = Mathf.Clamp01(adv0 + sAdv[i]);
                ph = 0.5f + 0.5f * v;
                tug = Mathf.MoveTowards(tug, 0f, dt * 2.5f);
            }
            if (t >= total - 1e-4f) Progress = 1f;
            float s = -amp + 2f * amp * pos;
            float v0 = dt > 1e-5f ? (s - sawS) / dt : 0f;
            sawV = Mathf.Lerp(sawV, v0, 1f - Mathf.Exp(-25f * dt));
            sawS = s;
            press = Mathf.Lerp(press, prs, 1f - Mathf.Exp(-18f * dt));
            snagK = Mathf.Lerp(snagK, snag, 1f - Mathf.Exp(-30f * dt));
            stroke = Mathf.Clamp(sawV / 0.25f, -1f, 1f);
        }

        void OnSnagRelease()
        {
            if (pv == null) return;
            Vector3 p, o, t; pv.Front(Progress, out p, out o, out t);
            PrimalSfx.Play(PrimalSfx.Id.Flesh, p, 0.22f, Random.Range(0.55f, 0.68f));
            PrimalFeel.Shake(0.008f + 0.01f * bigK);
        }

        // ------------------------------------------------------------------ kopma ve disari alma

        /// <summary>Cut'tan hemen once: onizlemeyi kaldirir, asil parca ayni pozdan baslasin diye bilgiyi hazirlar.</summary>
        public void Prepare(Vector3 feet)
        {
            var pull = new PrimalMeatPiece.PullOut { Kg = pieceKg, Body = space, Cutter = feet };
            pull.Normal = space.TransformDirection(pv.N).normalized;
            pull.Center = space.TransformPoint(pv.C);
            pull.Radius = pv.R * pv.Scale;
            var pr = pv;
            pull.Pose = (ref Vector3 pos, ref Quaternion rot) => pr.PieceTransform(ref pos, ref rot);
            PrimalMeatPiece.Next = pull;
            Vector3 gp, gn; pv.Grip(out gp, out gn); LeftPoint = gp; LeftNormal = gn;
            pv.Dispose();
        }

        public void Released(PrimalCarcass made)
        {
            PrimalMeatPiece.Next = null;
            PrimalButcher.StrokePhase = -1f;
            piece = made != null ? made.GetComponent<PrimalMeatPiece>() : null;
            pv = null; Progress = 0f; reg = null;
            if (piece == null || !piece.Pulling) { piece = null; State = Phase.None; return; }
            pieceGripL = piece.transform.InverseTransformPoint(LeftPoint); pieceNormL = piece.transform.InverseTransformDirection(LeftNormal);
            State = Phase.Pull; pullT = 0f;
        }

        void TickPull(Transform head, Transform camT, float dt)
        {
            pullT += dt;
            bool on = piece != null && piece.Pulling;
            KnifeW = Mathf.MoveTowards(KnifeW, 0f, dt / 0.35f);
            if (on)
            {
                LeftPoint = piece.transform.TransformPoint(pieceGripL); LeftNormal = piece.transform.TransformDirection(pieceNormL);
                // kolun yetismedigi yere uzanmasin
                Vector3 lc = camT.InverseTransformPoint(LeftPoint);
                // kol boyunu asarsa (dirsek ucu ekranda kutuk gibi kalirdi) el parcayi birakir
                bool reach = lc.z > 0.3f && lc.magnitude < 0.74f && Mathf.Abs(lc.x) < lc.z * 1.2f && lc.y < lc.z * 0.3f;
                LeftW = Mathf.MoveTowards(LeftW, piece.PullK > 0.8f || !reach ? 0f : 1f, dt / (reach ? 0.2f : 0.12f));
                Grab = Mathf.MoveTowards(Grab, piece.PullK > 0.85f ? 0.2f : 1f, dt / 0.15f);
                // c15b: planli bakista goz parcayi kovalamaz (kamera parcanin pesinden donup ufku yatiriyordu): kesige bakarak dogrulur
                if (!planOk) focus = Vector3.Lerp(focus, LeftPoint, 1f - Mathf.Exp(-6f * dt));
                Strain = Mathf.Lerp(0.1f, 0.7f, bigK);
            }
            else { LeftW = Mathf.MoveTowards(LeftW, 0f, dt / 0.25f); Strain = 0f; }
            // geri yaslanip ceker; parca gelirken goz ayaga kalkar
            LeanW = Mathf.MoveTowards(LeanW, on ? (piece.PullK < 0.12f ? 1f : 0.35f) : 0f, dt / Mathf.Lerp(0.6f, 0.9f, bigK));
            Vector3 d = focus - head.position;
            float jerk = on ? piece.Jerk : 0f;
            if (planOk)
            {
                // kesim gozunden geri cekilir (dogrulur) ve parcayi izler; bakis oyuncunun yonune LeanW ile doner
                float k = on ? Sm01(piece.PullK) : 1f;
                eyeOff = Vector3.Lerp(eyeOff, eyeOff * (1f - 0.6f * k), 1f - Mathf.Exp(-3f * dt));
                LeanLook(head, head.position + eyeOff, focus, 0.12f + 0.1f * jerk * (1f + bigK), -2.5f * jerk * (0.4f + bigK));
            }
            else Lean(head, d, Mathf.Clamp(d.magnitude - 0.75f, 0f, 2.2f), 0.12f + 0.1f * jerk * (1f + bigK), -2.5f * jerk * (0.4f + bigK));
            if (!on && LeftW <= 0f && LeanW <= 0f) { State = Phase.None; piece = null; }
        }

        public void Clear()
        {
            if (pv != null) pv.Dispose();
            pv = null; bu = null; reg = null; space = null; piece = null; Progress = 0f;
            State = Phase.None; PrimalButcher.StrokePhase = -1f;
        }
    }
}
