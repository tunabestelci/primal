using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Birinci sahis el iskeleti (Tools/Blender/primal_hands.py: Forearm > Hand > Thumb/Index/Middle/Ring/Pinky 1-3 + Tip).
    /// Animasyon klibi yok: parmaklar "kivrilma acisi" ile, el ve on kol hedef pozla kodla kurulur.
    ///  * Kivrilma eksenleri dinlenme pozundan geometriyle bulunur (avuc normali, kemik yonu); eksen
    ///    kurallarina / aynalamaya bagli degil.
    ///  * Kavrama cozucu: mizrak sapini avuca capraz yerlestirir, her parmak eklemini sapa degene kadar
    ///    kivirir (icine girmez, havada da kalmaz). Ayni cozucu ince bir "post/deri" icin yumruk pozunu verir.
    ///  * Bilek: el hedefte sabit kalirken on kol dirsek yonune dogru (sinirli) bukulur; burkulmanin bir
    ///    kismi on kola dagitilir (bilekte "seker kagidi" burulmasi olmasin).
    /// </summary>
    public class PrimalHandRig : MonoBehaviour
    {
        public const int Thumb = 0, Index = 1, Middle = 2, Ring = 3, Pinky = 4;
        static readonly string[] Names = { "Thumb", "Index", "Middle", "Ring", "Pinky" };

        /// <summary>Parmak pozu: her parmak icin 3 eklem acisi (derece, + = avuca dogru) ve yana acilma.
        /// Basparmakta 0. eklem "karsi koyma" (avucun onune gelme).</summary>
        public struct Pose
        {
            public float[] Curl;   // 15
            public float[] Spread; // 5

            public static Pose Make()
            {
                return new Pose { Curl = new float[15], Spread = new float[5] };
            }

            public Pose Clone()
            {
                var p = Make();
                System.Array.Copy(Curl, p.Curl, 15);
                System.Array.Copy(Spread, p.Spread, 5);
                return p;
            }

            /// <summary>a -> b karisimi, sonucu 'into' icine yazar (cop uretmez).</summary>
            public static void Lerp(Pose a, Pose b, float t, Pose into)
            {
                for (int i = 0; i < 15; i++) into.Curl[i] = a.Curl[i] + (b.Curl[i] - a.Curl[i]) * t;
                for (int i = 0; i < 5; i++) into.Spread[i] = a.Spread[i] + (b.Spread[i] - a.Spread[i]) * t;
            }

            public static Pose FromRows(float[] thumb, float[] index, float[] middle, float[] ring, float[] pinky, float[] spread)
            {
                var p = Make();
                var rows = new[] { thumb, index, middle, ring, pinky };
                for (int f = 0; f < 5; f++) for (int j = 0; j < 3; j++) p.Curl[f * 3 + j] = rows[f][j];
                if (spread != null) System.Array.Copy(spread, p.Spread, 5);
                return p;
            }
        }

        [Tooltip("Sol el mi (aynalanmis kopya)")] public bool IsLeft;
        [Tooltip("Avuc normalini ters cevir (otomatik tespit yanlis cikarsa)")] public bool FlipPalm;
        [Tooltip("Mizrak sapi capraz acisi: isaret tarafi parmak ucuna dogru (0 = avuca dik)")] public float GripDiagonal = 0.32f;
        [Tooltip("Avuc yari kalinligi (m) — sap bu kadar disarida durur")] public float PalmHalfThickness = 0.019f;
        [Tooltip("Parmak yaricapi (m) — temas icin")] public float FingerRadius = 0.0115f;
        [Tooltip("Sap, avuc boyunca MCP hizasindan geriye (m)")] public float GripBack = 0.016f;

        public Transform Forearm { get; private set; }
        public Transform Hand { get; private set; }
        /// <summary>(cut hook) El uzayinda bilekten dirsege yon: el donusu r ise dogal on kol yonu r * ElbowH.</summary>
        public Vector3 ElbowH { get { return elbowH; } }
        public bool Ready { get; private set; }
        /// <summary>On kol buyutme (uzaga uzanirken kol ekran disina kadar yetsin); el ayni boyda kalir.</summary>
        [System.NonSerialized] public float ArmScale = 1f;
        /// <summary>El boyu carpani (yalniz el; on kol ayni). Sap ayni kalinlikta kalir: kavrama ScaledGrip ile
        /// bu olcege gore yeniden cozulur, WristFor sap merkezini olcekli avuca gore verir.</summary>
        [System.NonSerialized] public float HandScale = 1f;
        float shaftR = 0.024f;
        Vector3 shaftBaseH;
        Pose scaledGrip; float scaledGripS = -1f;

        Transform[,] bones = new Transform[5, 3];
        Transform[] tips = new Transform[5];
        Quaternion[,] rest = new Quaternion[5, 3];
        Vector3[,] curlAxis = new Vector3[5, 3];   // kemik yerel uzayi
        Vector3[] spreadAxis = new Vector3[5];     // 1. kemik yerel uzayi
        Quaternion forearmRest, handRest;
        Vector3 forearmRestPos;
        Quaternion handRelRot;  // kok uzayinda el kemigi
        Vector3 handRelPos;

        // el kemigi yerel uzayinda referans eksenler
        Vector3 alongH, acrossH, palmH, elbowH;
        Vector3 shaftDirH, shaftPointH;
        float handLen = 0.21f;

        public Vector3 ShaftDirLocal { get { return shaftDirH; } }
        public Vector3 ShaftPointLocal { get { return shaftPointH; } }

        [System.NonSerialized] public Pose GripPose, FistPose, RelaxedPose, OpenPose, ReachPose, LooseFistPose, CurledPose;

        static Transform Find(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }

        /// <summary>Kemikleri bulur, dinlenme pozunu kaydeder, eksenleri ve kavrama pozlarini cozer. Bir kez.</summary>
        public bool Init(float shaftRadius)
        {
            Forearm = Find(transform, "Forearm");
            Hand = Find(transform, "Hand");
            if (Forearm == null || Hand == null) return false;
            for (int f = 0; f < 5; f++)
            {
                for (int j = 0; j < 3; j++)
                {
                    bones[f, j] = Find(Hand, Names[f] + (j + 1));
                    if (bones[f, j] == null) return false;
                    rest[f, j] = bones[f, j].localRotation;
                }
                tips[f] = Find(Hand, Names[f] + "Tip");
                if (tips[f] == null) return false;
            }
            forearmRest = Forearm.localRotation;
            forearmRestPos = Forearm.localPosition;
            handRest = Hand.localRotation;
            handRelRot = Quaternion.Inverse(transform.rotation) * Hand.rotation;
            handRelPos = Quaternion.Inverse(transform.rotation) * (Hand.position - transform.position);

            // ---- referans eksenler (dunya, dinlenme pozu)
            Vector3 w = Hand.position;
            Vector3 along = (bones[Middle, 0].position - w).normalized;
            Vector3 across = bones[Index, 0].position - bones[Pinky, 0].position;
            across = Vector3.ProjectOnPlane(across, along).normalized;      // basparmak/isaret tarafina
            Vector3 n = Vector3.Cross(along, across).normalized;
            // avuc tarafi: parmak uclari ve basparmak hafifce avuca dogru kivrik durur
            Vector3 probe = Vector3.zero;
            for (int f = 1; f < 5; f++) probe += tips[f].position - bones[f, 0].position;
            probe += (tips[Thumb].position - w) * 2f;
            if (Vector3.Dot(n, probe) < 0f) n = -n;
            if (FlipPalm) n = -n;
            handLen = Vector3.Distance(w, tips[Middle].position);

            alongH = Hand.InverseTransformDirection(along);
            acrossH = Hand.InverseTransformDirection(across);
            palmH = Hand.InverseTransformDirection(n);
            elbowH = Hand.InverseTransformDirection((Forearm.position - w).normalized);

            // ---- kivrilma eksenleri
            Vector3 thumbFlexTarget = (n * 0.55f - across).normalized;   // basparmak avucun ustunden serceye dogru
            for (int f = 0; f < 5; f++)
            {
                for (int j = 0; j < 3; j++)
                {
                    Vector3 a = bones[f, j].position;
                    Vector3 b = j < 2 ? bones[f, j + 1].position : tips[f].position;
                    Vector3 d = (b - a).normalized;
                    Vector3 target = n;
                    if (f == Thumb && j > 0) target = thumbFlexTarget;
                    Vector3 ax = Vector3.Cross(d, target);
                    if (ax.sqrMagnitude < 1e-6f) ax = Vector3.Cross(d, along);
                    ax.Normalize();
                    if (Vector3.Dot(Quaternion.AngleAxis(10f, ax) * d, target) < Vector3.Dot(d, target)) ax = -ax;
                    curlAxis[f, j] = bones[f, j].InverseTransformDirection(ax);
                }
                // yana acilma: avuc normali etrafinda, isaretten uzaga (+)
                Vector3 d0 = (bones[f, 1].position - bones[f, 0].position).normalized;
                Vector3 away = f == Thumb ? across : (f <= Middle ? across : -across);
                Vector3 sa = n;
                if (Vector3.Dot(Quaternion.AngleAxis(10f, sa) * d0, away) < Vector3.Dot(d0, away)) sa = -sa;
                spreadAxis[f] = bones[f, 0].InverseTransformDirection(sa);
            }

            // ---- mizrak sapi (el kemigi uzayinda)
            Vector3 mcp = Vector3.zero;
            for (int f = 1; f < 5; f++) mcp += bones[f, 0].position;
            mcp /= 4f;
            Vector3 sd = (across + along * GripDiagonal).normalized;
            Vector3 sp = mcp - along * GripBack + n * (PalmHalfThickness + shaftRadius);
            shaftDirH = Hand.InverseTransformDirection(sd);
            shaftPointH = Hand.InverseTransformPoint(sp);
            shaftBaseH = Hand.InverseTransformPoint(sp - n * shaftRadius);
            shaftR = shaftRadius;

            BuildPoses(shaftRadius);
            ResetBones();
            Ready = true;
            return true;
        }

        // ------------------------------------------------------------------ pozlar

        void BuildPoses(float shaftRadius)
        {
            RelaxedPose = Pose.FromRows(
                new[] { 12f, 10f, 12f }, new[] { 14f, 20f, 12f }, new[] { 20f, 26f, 14f },
                new[] { 26f, 30f, 16f }, new[] { 32f, 34f, 18f }, new[] { 0f, 2f, 0f, 2f, 5f });
            OpenPose = Pose.FromRows(
                new[] { 4f, 0f, -4f }, new[] { 2f, 4f, 2f }, new[] { 3f, 5f, 3f },
                new[] { 5f, 6f, 3f }, new[] { 8f, 8f, 4f }, new[] { 6f, 6f, 1f, 6f, 12f });
            ReachPose = Pose.FromRows(
                new[] { 8f, 6f, 4f }, new[] { 6f, 10f, 6f }, new[] { 10f, 14f, 8f },
                new[] { 14f, 18f, 10f }, new[] { 18f, 22f, 12f }, new[] { 2f, 3f, 0f, 3f, 7f });
            GripPose = SolveGrip(shaftRadius, 0f);
            FistPose = SolveGrip(Mathf.Max(0.008f, shaftRadius * 0.45f), 0f);
            // bos el: gevsek yumruk (dinlenme) ve hafif kivrik (uzanma) — duz / pence gibi acik parmak yok
            LooseFistPose = Pose.Make(); Pose.Lerp(RelaxedPose, FistPose, 0.62f, LooseFistPose);
            CurledPose = Pose.Make(); Pose.Lerp(RelaxedPose, FistPose, 0.38f, CurledPose);
            for (int f = 1; f < 5; f++) { LooseFistPose.Spread[f] *= 0.4f; CurledPose.Spread[f] *= 0.6f; }
        }

        /// <summary>Verilen yaricapta bir sapi avuca yerlestirip parmaklari temasa kadar kivirir.</summary>
        public Pose SolveGrip(float radius, float squeeze, float thumbOpp = 34f, float thumbSpread = 0f)
        {
            Vector3 fs0 = Forearm.localScale, hs0 = Hand.localScale;
            Forearm.localScale = Vector3.one; Hand.localScale = Vector3.one;
            ResetBones();
            var p = Pose.Make();
            Vector3 sd = Hand.TransformDirection(shaftDirH);
            Vector3 n = Hand.TransformDirection(palmH);
            Vector3 mcp = Vector3.zero;
            for (int f = 1; f < 5; f++) mcp += bones[f, 0].position;
            mcp /= 4f;
            Vector3 along = Hand.TransformDirection(alongH);
            Vector3 sp = mcp - along * GripBack + n * (PalmHalfThickness + radius);
            float s = handLen / 0.216f;
            float[] fr = { 0.0125f * s, FingerRadius * s, (FingerRadius + 0.0005f) * s, FingerRadius * s, (FingerRadius - 0.0012f) * s };
            float[] maxA = { 95f, 110f, 85f };

            for (int f = 1; f < 5; f++)
            {
                for (int j = 0; j < 3; j++)
                {
                    float a = SweepJoint(f, j, sp, sd, radius + fr[f], 0f, maxA[j], 1.5f);
                    p.Curl[f * 3 + j] = a;
                    SetJoint(f, j, a, 0f);
                }
            }
            // basparmak: once avucun onune gelir (karsi koyma), sonra sapin ustune kivrilir
            float opp = thumbOpp;
            p.Curl[0] = opp;
            p.Spread[0] = thumbSpread;
            SetJoint(Thumb, 0, opp, thumbSpread);
            for (int j = 1; j < 3; j++)
            {
                float a = SweepJoint(Thumb, j, sp, sd, radius + fr[0], 0f, j == 1 ? 60f : 70f, 1.5f);
                p.Curl[j] = a;
                SetJoint(Thumb, j, a, 0f);
            }
            for (int i = 0; i < 15; i++) p.Curl[i] += squeeze;
            ResetBones();
            Forearm.localScale = fs0; Hand.localScale = hs0;
            return p;
        }

        float SweepJoint(int f, int j, Vector3 sp, Vector3 sd, float contact, float from, float to, float step)
        {
            float a = from;
            for (; a <= to; a += step)
            {
                SetJoint(f, j, a, 0f);
                if (ChainDistance(f, j, sp, sd) <= contact) return Mathf.Max(from, a - step * 0.5f);
            }
            return to;
        }

        /// <summary>j ekleminden uca kadar parmak segmentlerinin sap eksenine en yakin uzakligi.</summary>
        float ChainDistance(int f, int j, Vector3 sp, Vector3 sd)
        {
            float best = float.MaxValue;
            for (int k = j; k < 3; k++)
            {
                Vector3 a = bones[f, k].position;
                Vector3 b = k < 2 ? bones[f, k + 1].position : tips[f].position;
                for (int i = 1; i <= 4; i++)
                {
                    Vector3 q = Vector3.Lerp(a, b, i / 4f);
                    Vector3 v = q - sp;
                    float d = (v - sd * Vector3.Dot(v, sd)).magnitude;
                    if (d < best) best = d;
                }
            }
            return best;
        }

        void SetJoint(int f, int j, float curl, float spread)
        {
            // once yana acilma (avuc normali etrafinda), sonra kivrilma
            Quaternion q = rest[f, j];
            if (j == 0 && spread != 0f) q = q * Quaternion.AngleAxis(spread, spreadAxis[f]);
            bones[f, j].localRotation = q * Quaternion.AngleAxis(curl, curlAxis[f, j]);
        }

        public void ResetBones()
        {
            Forearm.localRotation = forearmRest;
            Forearm.localPosition = forearmRestPos;
            Hand.localRotation = handRest;
            for (int f = 0; f < 5; f++) for (int j = 0; j < 3; j++) bones[f, j].localRotation = rest[f, j];
        }

        /// <summary>Parmak pozunu uygular (titreme: tam gerilmede kucuk kas titremesi, derece).</summary>
        public void ApplyFingers(Pose p, float tremble = 0f, float seed = 0f)
        {
            for (int f = 0; f < 5; f++)
            {
                for (int j = 0; j < 3; j++)
                {
                    float c = p.Curl[f * 3 + j];
                    if (tremble > 0f) c += (Mathf.PerlinNoise(Time.time * 23f + f * 3.1f + seed, j * 1.7f) - 0.5f) * tremble;
                    SetJoint(f, j, c, j == 0 ? p.Spread[f] : 0f);
                }
            }
        }

        // ------------------------------------------------------------------ yerlestirme

        /// <summary>El kemigini (bilek noktasi) verilen dunya konum/donusune oturtur; kok buna gore tasinir.</summary>
        public void PlaceHand(Vector3 wrist, Quaternion handRot)
        {
            Forearm.localRotation = forearmRest;
            Forearm.localPosition = forearmRestPos;
            Hand.localRotation = handRest;
            Quaternion rootRot = handRot * Quaternion.Inverse(handRelRot);
            transform.rotation = rootRot;
            Forearm.localScale = Vector3.one * ArmScale;
            Hand.localScale = Vector3.one * (HandScale / Mathf.Max(0.01f, ArmScale));
            transform.position = wrist - rootRot * handRelPos;
            transform.position += wrist - Hand.position;
        }

        static Quaternion Frame(Vector3 fwd, Vector3 up)
        {
            return Quaternion.LookRotation(fwd, up);
        }

        /// <summary>Kavrama: sap ekseni gripRot*ileri, sap merkezi gripPos. El sap etrafinda, on kol dirsek
        /// yonune en yakin gelecek sekilde doner (rollBias derece ek). Bilek noktasi ve el donusunu verir.</summary>
        public void ShaftToHand(Vector3 gripPos, Quaternion gripRot, Vector3 elbowDir, float rollBias, out Vector3 wrist, out Quaternion rot)
        {
            Vector3 fwd = gripRot * Vector3.forward;
            Vector3 up = gripRot * Vector3.up;
            Quaternion r0 = Frame(fwd, up) * Quaternion.Inverse(Frame(shaftDirH, palmH));
            Vector3 fw0 = r0 * elbowH;
            Vector3 a = Vector3.ProjectOnPlane(fw0, fwd);
            Vector3 b = Vector3.ProjectOnPlane(elbowDir, fwd);
            float phi = (a.sqrMagnitude > 1e-6f && b.sqrMagnitude > 1e-6f) ? Vector3.SignedAngle(a, b, fwd) : 0f;
            rot = Quaternion.AngleAxis(phi + rollBias, fwd) * r0;
            wrist = gripPos - rot * shaftPointH;
        }

        /// <summary>Kavrama (avuc yonuyle): sap merkezi gripPos, mizrak ucu tipDir yonunde; el sap etrafinda avucu
        /// palmDir'e en yakin bakacak sekilde doner. tipOnThumb: uc basparmak tarafindan cikar (kilic / kova tutusu,
        /// tasima); false: uc serce parmak tarafindan cikar (cirit tutusu, omuz ustunde atis).</summary>
        public Quaternion GripRotation(Vector3 tipDir, Vector3 palmDir, bool tipOnThumb)
        {
            Vector3 sH = tipOnThumb ? shaftDirH : -shaftDirH;
            Vector3 pH = Vector3.ProjectOnPlane(palmH, sH);
            Vector3 pW = Vector3.ProjectOnPlane(palmDir, tipDir);
            if (pW.sqrMagnitude < 1e-6f) pW = Vector3.ProjectOnPlane(Vector3.up, tipDir);
            return Frame(tipDir, pW) * Quaternion.Inverse(Frame(sH, pH));
        }

        /// <summary>El donusu verildiginde, sap merkezini gripPos'a getiren bilek noktasi.</summary>
        public Vector3 WristFor(Vector3 gripPos, Quaternion handRot)
        {
            float s = HandScale;
            if (Mathf.Abs(s - 1f) < 1e-4f) return gripPos - handRot * shaftPointH;
            return gripPos - handRot * ((shaftBaseH + palmH * (shaftR / s)) * s);
        }

        /// <summary>HandScale olcekli elin ayni sapi (shaftRadius) kavrama pozu (onbellekli; bir kez cozulur).</summary>
        public Pose ScaledGrip(float s, float thumbOpp = 34f, float thumbSpread = 0f)
        {
            if (Mathf.Abs(s - 1f) < 1e-4f && thumbOpp == 34f && thumbSpread == 0f) return GripPose;
            if (Mathf.Abs(s - scaledGripS) > 1e-4f || thumbOpp != scaledOpp || thumbSpread != scaledTs)
            {
                scaledGrip = SolveGrip(shaftR / s, 0f, thumbOpp, thumbSpread);
                scaledGripS = s; scaledOpp = thumbOpp; scaledTs = thumbSpread;
            }
            return scaledGrip;
        }
        float scaledOpp, scaledTs;

        /// <summary>Kesme / saplama hareketi (kasaplik). Sahnedeki etkin oyuncunun viewmodel'ine iletilir.
        /// strokes: darbe sayisi, strokeTime: bir darbenin suresi (sn).</summary>
        public static void PlayCut(int strokes = 1, float strokeTime = 0.42f)
        {
            var t = PrimalSpearThrower.Active;
            if (t != null) t.PlayCut(strokes, strokeTime);
        }

        /// <summary>Serbest el: parmaklarin baktigi yon ve avucun baktigi yondan el donusu.</summary>
        public Quaternion PalmToHand(Vector3 fingersDir, Vector3 palmDir)
        {
            return Frame(fingersDir, palmDir) * Quaternion.Inverse(Frame(alongH, palmH));
        }

        /// <summary>El sabit kalir; on kol bilek etrafinda dirsek yonune dogru (en fazla maxDeg) doner,
        /// el-on kol burulmasinin %65'i on kola dagitilir.</summary>
        public void BendWrist(Vector3 elbowDir, float maxDeg)
        {
            Vector3 w = Hand.position;
            Quaternion hr = Hand.rotation;
            Vector3 cur = (Forearm.position - w).normalized;
            Vector3 want = Vector3.RotateTowards(cur, elbowDir.normalized, maxDeg * Mathf.Deg2Rad, 0f);
            Quaternion q = Quaternion.FromToRotation(cur, want);
            Forearm.rotation = q * Forearm.rotation;
            Forearm.position = w + q * (Forearm.position - w);
            Hand.rotation = hr;

            // burulma dagitimi: el yerel donusunun on kol ekseni etrafindaki bileseni
            Quaternion d = Hand.localRotation * Quaternion.Inverse(handRest);
            Vector3 ax = Hand.localPosition.normalized;               // on kol uzayinda dirsek->bilek
            Vector3 v = new Vector3(d.x, d.y, d.z);
            Vector3 pr = ax * Vector3.Dot(v, ax);
            Quaternion twist = new Quaternion(pr.x, pr.y, pr.z, d.w);
            float m = Mathf.Sqrt(twist.x * twist.x + twist.y * twist.y + twist.z * twist.z + twist.w * twist.w);
            if (m > 1e-5f)
            {
                twist = new Quaternion(twist.x / m, twist.y / m, twist.z / m, twist.w / m);
                Quaternion part = Quaternion.Slerp(Quaternion.identity, twist, 0.65f);
                // on kolu kendi ekseni etrafinda (dirsek-bilek dogrusu) dondur: bilek yerinde kalir
                float ang; Vector3 pax;
                part.ToAngleAxis(out ang, out pax);
                Quaternion wq = Quaternion.AngleAxis(ang, Forearm.TransformDirection(pax));
                Forearm.rotation = wq * Forearm.rotation;
                Forearm.position = w + wq * (Forearm.position - w);
                Hand.rotation = hr;
            }
        }
    }
}
