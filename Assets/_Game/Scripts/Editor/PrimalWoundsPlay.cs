using System.Collections.Generic;
using System.IO;
using System.Text;
using Primal.Gameplay;
using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>
    /// Round 15 (damage) denetimleri, execute_code'dan:
    ///  Throw: gercek mizrak atisi (PrimalSpear) -> sapin deriye girdigi nokta ile yara merkezinin uzakligi + yakin plan PNG.
    ///  Recheck: hayvan oynadiktan sonra ayni olcum (yara deride kaliyor mu).
    ///  BleedTable: kan kaybi tablosu (eski / yeni model), edit modunda calisir.
    /// </summary>
    public static class PrimalWoundsPlay
    {
        public static string Dir = "D:/unity oyun/primal/Captures/agents/damage15/";
        static readonly System.Reflection.FieldInfo fPen = typeof(PrimalSpear).GetField("pen", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance),
            fEmb = typeof(PrimalSpear).GetField("embedLocal", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

        public class Shot { public PrimalPrey Prey; public PrimalSpear Spear; public int Wound; public string Tag; }
        public static readonly List<Shot> Shots = new List<Shot>();

        public static PrimalPrey Find(string sp, bool healthy = true)
        {
            Vector3 c = Camera.main != null ? Camera.main.transform.position : Vector3.zero;
            PrimalPrey b = null; float bd = float.MaxValue;
            foreach (var p in PrimalPrey.All)
            {
                if (p == null || p.IsDead || p.Species == null || p.Species.name != "Species_" + sp || !p.isActiveAndEnabled) continue;
                if (healthy && p.Health < p.MaxHealth * 0.6f) continue;
                float d = (p.transform.position - c).sqrMagnitude;
                if (d < bd) { bd = d; b = p; }
            }
            return b;
        }

        static Transform Bone(PrimalPrey p, string name)
        {
            foreach (var t in p.GetComponentsInChildren<Transform>()) if (t.name == name && t.GetComponent<Collider>() != null) return t;
            foreach (var t in p.GetComponentsInChildren<Transform>()) if (t.name == name) return t;
            return null;
        }

        /// <summary>Mizragi yaw (hayvanin ileri yonune gore, 90 = sag yan) ve pitch (yukaridan) yonunden, kemigin kapsul merkezine atar.
        /// Hayvan hareket ediyorsa hedef onune alinir. Isabetten sonra olcer; shot = yakin plan.</summary>
        public static string Throw(string sp, string bone, float yaw, float pitch, float speed, bool shot, string tag)
        {
            string r = "";
            for (int a = 0; a < 3; a++) { r = Throw1(sp, bone, yaw, pitch, speed, shot, tag); if (!r.EndsWith("iska")) break; Steps(5); }
            return r;
        }

        static string Throw1(string sp, string bone, float yaw, float pitch, float speed, bool shot, string tag)
        {
            var thr = Object.FindAnyObjectByType<PrimalSpearThrower>();
            if (thr == null || thr.SpearModel == null) return "atici yok";
            var v = Find(sp); if (v == null) return sp + ": yok";
            var b = Bone(v, bone); if (b == null) return sp + "." + bone + ": kemik yok";
            var cc = b.GetComponent<CapsuleCollider>();
            Vector3 tgt = cc != null ? b.TransformPoint(cc.center) : b.position;
            float far = 2.5f + (cc != null ? cc.radius * b.lossyScale.x * 2f : 1f);
            Vector3 from3 = Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.AngleAxis(-pitch, Vector3.right) * Vector3.forward;   // hayvan uzayinda
            Vector3 from = tgt + v.transform.TransformDirection(from3) * far;
            from.y = Mathf.Max(from.y, tgt.y - far * 0.2f);
            Vector3 d = tgt - from; float T = d.magnitude / speed;
            tgt += v.Velocity * T; d = tgt - from;
            Vector3 vel = d / T + Vector3.up * 0.5f * PrimalSpear.Gravity * T;
            var go = (GameObject)Object.Instantiate(thr.SpearModel);
            go.name = "Spear (test " + tag + ")";
            var spear = go.AddComponent<PrimalSpear>(); spear.MaxSpeed = thr.MaxSpeed;
            spear.Launch(from, vel, thr.transform, null);
            var w = PrimalWounds.Get(v.gameObject); int n0 = w.Wounds.Count;
            int s = 0;
            while (spear != null && spear.IsFlying && s < 60) { EditorApplication.Step(); s++; }
            if (spear == null || spear.IsFlying) return sp + "." + bone + ": iska";
            var hitPrey = spear.transform.parent != null ? spear.transform.parent.GetComponentInParent<PrimalPrey>() : null;
            if (hitPrey == null) return sp + "." + bone + ": iska (yere)";
            if (hitPrey != v) { v = hitPrey; w = PrimalWounds.Get(v.gameObject); n0 = -1; }          // surudeki baska bir hayvana girdi
            int wi = -1;
            for (int k = 0; k < w.Wounds.Count; k++) if (w.Wounds[k].Kind == PrimalWounds.WoundKind.Gash && w.Wounds[k].Mark == PrimalWoundMarks.Mark.Spear && w.Wounds[k].T0 >= 0f) wi = k;
            if (w.Wounds.Count == n0 && wi < 0) return sp + "." + bone + ": yara yok (parent " + (spear.transform.parent ? spear.transform.parent.name : "-") + ")";
            var sh = new Shot { Prey = v, Spear = spear, Wound = w.Wounds.Count - 1, Tag = tag };
            Shots.Add(sh);
            string r = Measure(sh);
            if (shot) r += " " + Close(sh, tag);
            return r;
        }

        /// <summary>Sapin deriye girdigi nokta (simdiki poz) ve yara merkezinin simdiki dunya konumu arasi (cm).</summary>
        public static string Measure(Shot sh)
        {
            if (sh.Prey == null || sh.Spear == null) return sh.Tag + ": gitti";
            var w = PrimalWounds.Get(sh.Prey.gameObject);
            if (sh.Wound >= w.Wounds.Count) return sh.Tag + ": yara silindi";
            Vector3 E, n; Transform tb;
            Vector3 fw = sh.Spear.transform.forward, tip = sh.Spear.transform.position + fw * PrimalSpear.TipOffset;
            float pen = (float)fPen.GetValue(sh.Spear);
            bool ex = PrimalWounds.ExactSkin; PrimalWounds.ExactSkin = true;
            bool ok = PrimalWounds.SkinEntry(sh.Prey.gameObject, tip - fw * (pen + 0.6f), fw, pen + 0.8f, out E, out n, out tb);
            Vector3 emb = sh.Spear.transform.parent != null ? sh.Spear.transform.parent.TransformPoint((Vector3)fEmb.GetValue(sh.Spear)) : sh.Spear.transform.position;
            PrimalWounds.ExactSkin = ex;
            Vector3 W = WoundWorld(w, w.Wounds[sh.Wound]);
            var ww = w.Wounds[sh.Wound];
            float ang = Vector3.Angle(fw, -n);
            // yarigin uzun ekseni (dinlenme) -> dunya, sapin deriye izdusumuyle aci
            string axis = "";
            Vector3 vRest = Vector3.Cross(ww.Nrm, ww.Dir);
            Vector3 vW = RestDirWorld(w, ww, vRest), tg = Vector3.ProjectOnPlane(fw, n);
            if (tg.magnitude > 0.25f) axis = " slit-vs-shaft " + Vector3.Angle(vW, tg).ToString("0") + "deg";
            return sh.Prey.DisplayName + "/" + sh.Tag + (ok ? "" : " (sap deriyi kesmiyor)") + ": yara-giris " + ((W - E).magnitude * 100f).ToString("0.0") + " cm, yara-saplanma " + ((W - emb).magnitude * 100f).ToString("0.0") + " cm, egim " + ang.ToString("0") + "deg" + axis +
                " kemik " + (sh.Spear.transform.parent ? sh.Spear.transform.parent.name : "-");
        }

        static int NearestRest(PrimalWounds w, Vector3 rest, out SkinnedMeshRenderer smr)
        {
            smr = w.GetComponentInChildren<SkinnedMeshRenderer>();
            var R = PrimalRestUV.Read(smr.sharedMesh); int bk = 0; float bd = float.MaxValue;
            for (int k = 0; k < R.Length; k++) { float d = (R[k] - rest).sqrMagnitude; if (d < bd) { bd = d; bk = k; } }
            return bk;
        }

        public static Vector3 WoundWorld(PrimalWounds w, PrimalWounds.Wound ww)
        {
            SkinnedMeshRenderer smr; int k = NearestRest(w, ww.Pos, out smr);
            var bw = smr.sharedMesh.boneWeights[k];
            return PrimalLiquid.Skin(smr.bones, smr.sharedMesh.bindposes, ref bw).MultiplyPoint3x4(ww.Pos);
        }

        static Vector3 RestDirWorld(PrimalWounds w, PrimalWounds.Wound ww, Vector3 d)
        {
            SkinnedMeshRenderer smr; int k = NearestRest(w, ww.Pos, out smr);
            var bw = smr.sharedMesh.boneWeights[k];
            return PrimalLiquid.Skin(smr.bones, smr.sharedMesh.bindposes, ref bw).MultiplyVector(d).normalized;
        }

        /// <summary>Tum atislari yeniden olcer (hayvan kostuktan / oynadiktan sonra).</summary>
        public static string Recheck()
        {
            var sb = new StringBuilder();
            foreach (var s in Shots) sb.AppendLine(Measure(s));
            return sb.ToString();
        }

        /// <summary>Giris noktasina, sapa dik ve deri normaline egik bir yonden yakin plan (960x540).</summary>
        public static string Close(Shot sh, string file, float dist = -1f, float side = 1f)
        {
            if (sh.Prey == null || sh.Spear == null) return "";
            var w = PrimalWounds.Get(sh.Prey.gameObject);
            Vector3 E = WoundWorld(w, w.Wounds[sh.Wound]);
            Vector3 fw = sh.Spear.transform.forward;
            Vector3 nW = RestDirWorld(w, w.Wounds[sh.Wound], w.Wounds[sh.Wound].Nrm);
            Vector3 perp = Vector3.Cross(fw, Vector3.up); if (perp.sqrMagnitude < 0.01f) perp = Vector3.Cross(fw, Vector3.right); perp.Normalize();
            if (Vector3.Dot(perp, nW) < 0f) perp = -perp;
            Vector3 view = (nW * 1.0f + perp * 0.45f * side - fw * 0.25f + Vector3.up * 0.2f).normalized;
            if (dist <= 0f) dist = Mathf.Clamp(w.BodySize * 0.3f, 0.8f, 2.4f);
            return Render(file + ".png", E, E + view * dist);
        }

        public static string Render(string file, Vector3 target, Vector3 camPos, float fov = 40f)
        {
            var go = new GameObject("DamageShotCam");
            var cam = go.AddComponent<Camera>();
            if (Camera.main != null) cam.CopyFrom(Camera.main);
            cam.fieldOfView = fov; cam.nearClipPlane = 0.03f; cam.farClipPlane = 800f;
            go.transform.position = camPos; go.transform.LookAt(target);
            int wpx = 960, hpx = 540;
            var rt = new RenderTexture(wpx, hpx, 24, RenderTextureFormat.ARGB32); rt.antiAliasing = 4;
            cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(wpx, hpx, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, wpx, hpx), 0, 0); tex.Apply();
            RenderTexture.active = null; cam.targetTexture = null;
            Directory.CreateDirectory(Dir);
            File.WriteAllBytes(Dir + file, tex.EncodeToPNG());
            Object.DestroyImmediate(tex); Object.DestroyImmediate(rt); Object.DestroyImmediate(go);
            return Dir + file;
        }

        /// <summary>Tum atislarin yakin plani (hayvan oynadiktan sonra): dosya = etiket + son ek.</summary>
        public static string CloseAll(string suffix)
        {
            var sb = new StringBuilder();
            foreach (var s in Shots) { string f = Close(s, s.Tag + suffix); if (f != "") sb.AppendLine(f); }
            return sb.ToString();
        }

        /// <summary>Mizrak duser (yok edilir): yara deride kalmali. Sonra yakin plan.</summary>
        public static string DropSpear(int i, string file)
        {
            if (i < 0 || i >= Shots.Count) return "yok";
            var s = Shots[i]; if (s.Spear == null) return "mizrak yok";
            var w = PrimalWounds.Get(s.Prey.gameObject);
            Vector3 W0 = WoundWorld(w, w.Wounds[s.Wound]);
            Vector3 fw = s.Spear.transform.forward;
            Object.DestroyImmediate(s.Spear.gameObject);
            Steps(120);
            Vector3 W1 = WoundWorld(w, w.Wounds[s.Wound]);
            var keep = s.Spear; 
            Vector3 nW = RestDirWorld(w, w.Wounds[s.Wound], w.Wounds[s.Wound].Nrm);
            string f = Render(file + ".png", W1, W1 + (nW + Vector3.up * 0.2f).normalized * Mathf.Clamp(w.BodySize * 0.3f, 0.8f, 2.4f));
            return s.Tag + ": mizrak cikti, yara hala " + w.Wounds.Count + " yaradan biri, hayvan " + ((W1 - W0).magnitude).ToString("0.0") + " m yer degistirdi " + f;
        }

        public static void Steps(int n) { for (int i = 0; i < n; i++) EditorApplication.Step(); }

        // ================================================================ E: Stegosaurus tekrari

        /// <summary>Kullanicinin durumu: Stegosaurus basina 70 hasarlik mizrak, oyuncuya hucum. Yara saati hizlandirilir (hourScale),
        /// steps kare boyunca kan, kosu ve olum izlenir.</summary>
        public static string StegoRepro(float effDamage, float hourScale, int steps)
        {
            PrimalPrey v = null; Vector3 c = Camera.main != null ? Camera.main.transform.position : Vector3.zero; float bd = float.MaxValue;
            foreach (var q in PrimalPrey.All)
            {
                if (q == null || q.IsDead || q.Species == null || q.Species.name != "Species_Stegosaurus" || q.Health < q.MaxHealth - 0.5f || q.Injury == null || q.Injury.WoundCount > 0) continue;
                float d = (q.transform.position - c).sqrMagnitude; if (d < bd) { bd = d; v = q; }
            }
            if (v == null) return "taze stego yok";
            var pl = Object.FindAnyObjectByType<PrimalPlayer>();
            PrimalHitZone hz = null;
            foreach (var z in v.GetComponentsInChildren<PrimalHitZone>()) if (z.IsHead) hz = z;
            if (hz == null) return "bas yok";
            var col = hz.GetComponent<Collider>();
            Vector3 from = pl != null ? pl.transform.position + Vector3.up * 1.5f : v.transform.position + v.transform.forward * 10f;
            Vector3 p = col.ClosestPoint(from), dir = (p - from).normalized;
            float raw = (effDamage + v.Species.Hide) * hz.Multiplier / v.Species.HeadMultiplier;
            float h0 = v.Health;
            v.TakeHit(new HitInfo { Damage = raw, Point = p, Direction = dir, Impulse = 8f, Zone = hz, Attacker = pl != null ? pl.transform : null });
            var inj = v.Injury;
            var sb = new StringBuilder();
            sb.Append("Stegosaurus kg ").Append(v.WeightKg.ToString("0")).Append(" HP ").Append(h0.ToString("0")).Append(" -> ").Append(v.Health.ToString("0"))
              .Append(" (hasar ").Append((h0 - v.Health).ToString("0")).Append("); yara sayisi ").Append(inj.WoundCount).Append('\n');
            float hs = PrimalInjury.DebugHourScale; PrimalInjury.DebugHourScale = hourScale; PrimalInjury.DebugForceExert = true;      // hucum ediyor: hep kosuyor say
            float minB = 1f, run = 0f, t0 = Time.time; int n = 0;
            for (int i = 0; i < steps && !v.IsDead; i++)
            {
                EditorApplication.Step(); n++;
                if (inj.Exerting) run += 1f;
                minB = Mathf.Min(minB, inj.Blood01);
                if (i % 100 == 0) sb.Append("  t=").Append(((Time.time - t0) * hourScale).ToString("0")).Append("s kan ").Append(inj.Blood01.ToString("0.00")).Append(" akis ").Append(inj.BleedPerHour.ToString("0.000"))
                    .Append("/sa gorsel ").Append(inj.BleedVisual01.ToString("0.00")).Append(" kosu(AI) ").Append(inj.Exerting ? "E" : "h").Append(" durum ").Append(v.StateName).Append('\n');
            }
            PrimalInjury.DebugHourScale = hs; PrimalInjury.DebugForceExert = false;
            sb.Append("SONUC: ").Append(v.IsDead ? "OLDU (" + inj.DeathCause + ") " + inj.DeathDetail : "YASIYOR").Append(", en dusuk kan ").Append(minB.ToString("0.00"))
              .Append(", esdeger yara suresi ").Append(((Time.time - t0) * hourScale).ToString("0")).Append(" s, kosu orani ").Append((run / Mathf.Max(1, n)).ToString("0.00"));
            return sb.ToString();
        }

        // ================================================================ kan kaybi tablosu (E)

        static float Eff(PreySpecies s, float raw, float zm, bool head)
        {
            float d = raw * zm;
            if (head) d *= s.HeadMultiplier / zm;
            d = Mathf.Max(d * 0.25f, d - s.Hide);
            if (s.MaxHitFrac > 0f) d = Mathf.Min(d, s.MaxHealth * s.MaxHitFrac);
            return d;
        }

        /// <summary>Eski model (round 14): sev = pay*1.3 + hasar/400, akis 11 sev^2, pihtilasma 0.35 sa (kosu), kosu x1.6. Saniye; -1 olmez.</summary>
        static float OldTime(PreySpecies s, int n, bool head, bool run)
        {
            float d = Eff(s, RawGood, head ? s.HeadMultiplier : 1.25f, head);
            if (d * n >= s.MaxHealth) return -2f;
            float sev = Mathf.Clamp01(d / s.MaxHealth * 1.3f + d / 400f), b = 1f, rate = 11f * sev * sev * n, t = 0f, h = 0.002f;
            while (t < 30f) { b -= rate * (run ? 1.6f : 1f) * h; rate *= Mathf.Exp(-h / (run ? 0.35f : 0.2f)); t += h; if (b <= 0f) return t * 50f; }
            return -1f;
        }

        /// <summary>Yeni model: GERCEK PrimalInjury bileseni (gecici obje), WoundFromSpear ile ayni yogunluk / bolge.</summary>
        static float NewTime(PreySpecies s, int n, string zoneBone, bool run, out float lph)
        {
            bool head = zoneBone == "Head";
            float zm = head ? s.HeadMultiplier : (zoneBone == "Neck1" ? 1.4f : (zoneBone == "Hips" ? 1f : 1.25f));
            float d = Eff(s, RawGood, zm, head);
            lph = 0f;
            if (d * n >= s.MaxHealth) return -2f;
            var go = new GameObject("BleedTest") { hideFlags = HideFlags.HideAndDontSave };
            var inj = go.AddComponent<PrimalInjury>(); inj.enabled = false; inj.MassKg = s.WeightKg;
            bool log = PrimalInjury.LogWounds; PrimalInjury.LogWounds = false;
            float raw = RawGood * zm;
            float intensity = Mathf.Clamp((raw / zm - s.Hide * 0.5f) / 45f, 0.05f, 1.3f);
            float zb = PrimalInjury.ZoneBleed(zoneBone, head);
            for (int i = 0; i < n; i++) inj.AddBleed(intensity, zb, Mathf.Clamp01(d / s.MaxHealth * 1.3f + d / 400f), false, Vector3.zero, 0);
            inj.Exerting = run;
            float t = 0f;
            inj.Advance(0.01f); lph = inj.BleedLitersPerHour;
            while (t < 30f && !inj.Dead) { inj.Advance(0.02f); t += 0.02f; }
            PrimalInjury.LogWounds = log;
            Object.DestroyImmediate(go);
            return inj.Dead ? (t + 0.01f) * 50f : -1f;
        }

        /// <summary>Iyi atis: hiz %80 -> 42 * lerp(0.55, 1.25, 0.8) = 46.6 (bolge carpani oncesi).</summary>
        public const float RawGood = 42f * 1.11f;

        static string F(float t) { return t == -2f ? "HP-kill" : (t < 0f ? "never" : (t < 120f ? t.ToString("0") + "s" : (t / 60f).ToString("0.0") + "min")); }

        public static string BleedTable(string file)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Bleed-out time (real time; 1 game hour = 50 s). Good spear throw (speed 80%), wounds at t=0, animal RUNNING unless noted.");
            sb.AppendLine("HP-kill = the hits already take all HP (no bleeding needed); never = survives (clots).");
            sb.AppendLine("body = flank/chest (Spine zone), head = Head zone, neck = Neck1. Before = round 14 model, After = round 15.");
            sb.AppendLine();
            sb.AppendLine(string.Format("{0,-16}{1,7}{2,5} | {3,-26}| {4,-26}|| {5,-34}| {6,-26}| {7,-9}| {8,-17}| {9}", "species", "kg", "HP", "BEFORE body 1/2/3", "BEFORE head 1/2/3", "AFTER body 1/2/3/4", "AFTER head 1/2/3", "neck 1", "rest body 1/2", "L/h(1 body,run)"));
            var all = new List<PreySpecies>();
            foreach (var g in AssetDatabase.FindAssets("t:PreySpecies")) { var s = AssetDatabase.LoadAssetAtPath<PreySpecies>(AssetDatabase.GUIDToAssetPath(g)); if (s != null && s.name.StartsWith("Species_")) all.Add(s); }
            all.Sort((a, b) => a.WeightKg.CompareTo(b.WeightKg));
            foreach (var s in all)
            {
                float l;
                string ob = F(OldTime(s, 1, false, true)) + " / " + F(OldTime(s, 2, false, true)) + " / " + F(OldTime(s, 3, false, true));
                string oh = F(OldTime(s, 1, true, true)) + " / " + F(OldTime(s, 2, true, true)) + " / " + F(OldTime(s, 3, true, true));
                float lph; float t1 = NewTime(s, 1, "Spine", true, out lph);
                string nb = F(t1) + " / " + F(NewTime(s, 2, "Spine", true, out l)) + " / " + F(NewTime(s, 3, "Spine", true, out l)) + " / " + F(NewTime(s, 4, "Spine", true, out l));
                string nh = F(NewTime(s, 1, "Head", true, out l)) + " / " + F(NewTime(s, 2, "Head", true, out l)) + " / " + F(NewTime(s, 3, "Head", true, out l));
                string nn = F(NewTime(s, 1, "Neck1", true, out l));
                string rb = F(NewTime(s, 1, "Spine", false, out l)) + " / " + F(NewTime(s, 2, "Spine", false, out l));
                sb.AppendLine(string.Format("{0,-16}{1,7:0}{2,5:0} | {3,-26}| {4,-26}|| {5,-34}| {6,-26}| {7,-9}| {8,-17}| {9:0.0}", s.name.Replace("Species_", ""), s.WeightKg, s.MaxHealth, ob, oh, nb, nh, nn, rb, lph));
            }
            Directory.CreateDirectory(Dir);
            File.WriteAllText(Dir + file, sb.ToString());
            return sb.ToString();
        }
    }
}
