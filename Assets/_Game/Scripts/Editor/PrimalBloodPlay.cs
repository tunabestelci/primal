using Primal.Gameplay;
using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>Play modunda kan/yara denetimi (execute_code'dan). Kare yardimcilari PrimalButcherShots'tan.</summary>
    public static class PrimalBloodPlay
    {
        static PrimalPrey Find(string sp, Vector3 near, PrimalPrey not = null)
        {
            PrimalPrey b = null; float bd = float.MaxValue;
            foreach (var p in PrimalPrey.All) { if (p == null || p == not || p.Species == null || p.Species.name != "Species_" + sp || !p.isActiveAndEnabled || p.Health <= 0f) continue; float d = (p.transform.position - near).sqrMagnitude; if (d < bd) { bd = d; b = p; } }
            return b;
        }

        /// <summary>n kare ilerlet; en kotu/ortalama PrimalLiquid suresi ve ayrilan bellek.</summary>
        static string Step(int n, int fps, float scale)
        {
            float w = 0f, s = 0f; int v = 0; float ts = Time.timeScale; int cf = Time.captureFramerate; Time.captureFramerate = fps; Time.timeScale = scale;
            for (int i = 0; i < n; i++) { EditorApplication.Step(); w = Mathf.Max(w, PrimalLiquid.LastMs); s += PrimalLiquid.LastMs; v = Mathf.Max(v, PrimalLiquid.LastVerts); }
            Time.timeScale = ts; Time.captureFramerate = cf;
            return "ms avg " + (s / n).ToString("F2") + " max " + w.ToString("F2") + " verts " + v;
        }

        /// <summary>Gercek vurus yolu: PrimalPrey.TakeAnimalHit(saldiran, hasar) ve oyuncu TakeHit. Yara deseni, yeri, siddeti raporlanir.</summary>
        public static string Hits(string victim, string[] attackers, string tag)
        {
            PrimalButcherShots.Dir = PrimalBloodShots.Dir + "out/"; PrimalFx.IgnoreCamDistance = true; string r = "";
            var v = Find(victim, Vector3.zero); if (v == null) return "yok " + victim;
            Vector3 home = v.transform.position;
            foreach (var id in attackers)
            {
                var a = Find(id, home, v); if (a == null) { r += id + ": yok; "; continue; }
                var b = PrimalButcherShots.BoundsOf(v.gameObject); var ab = PrimalButcherShots.BoundsOf(a.gameObject);
                Vector3 side = v.transform.right; float off = b.extents.x + ab.extents.z; a.transform.position = v.transform.position + side * Mathf.Min(off, 4f); a.transform.rotation = Quaternion.LookRotation(-side);
                Physics.SyncTransforms();
                var w = PrimalWounds.Get(v.gameObject); int n0 = w.Wounds.Count;
                float dmg = a.Species.AttackDamage * 1.6f; v.TakeAnimalHit(a, dmg, -side, 0f);
                string st = Step(12, 30, 1f);
                r += id + " dmg " + dmg.ToString("F0") + " -> ";
                if (w.Wounds.Count > n0) { var o = w.Wounds[w.Wounds.Count - 1]; r += o.Mark + " sev " + o.Sev.ToString("F2") + " r " + (o.Radius * w.MetersPerRest).ToString("F2") + "m"; } else r += "iz yok";
                r += " hp " + v.Health.ToString("F0") + " [" + st + "]; ";
                if (v.Health <= 0f) { r += "(oldu) "; break; }
                a.transform.position = home + Vector3.forward * 60f;
            }
            PrimalButcherShots.ShotOf(tag + ".png", v.gameObject, 60, 10, 0.75f);
            return r;
        }

        /// <summary>Oyuncu: mizrak ve bicak; sonra ayni akisin 30 fps ve yavas cekimde maliyeti.</summary>
        public static string Player(string victim, string tag)
        {
            PrimalButcherShots.Dir = PrimalBloodShots.Dir + "out/"; PrimalFx.IgnoreCamDistance = true; string r = "";
            var v = Find(victim, Vector3.zero); if (v == null) return "yok " + victim;
            var w = PrimalWounds.Get(v.gameObject); Vector3 side = v.transform.right, c = PrimalButcherShots.BoundsOf(v.gameObject).center;
            float[] dm = { 2f, 14f, 40f }; float[] im = { 1.5f, 1.5f, 9f };
            for (int i = 0; i < 3; i++)
            {
                int n0 = w.Wounds.Count; Vector3 p = PrimalWounds.SurfacePoint(v.gameObject, c + side * 4f + v.transform.forward * (i - 1) * 0.35f + Vector3.up * 0.15f);
                v.TakeHit(new HitInfo { Damage = dm[i], Point = p, Direction = -side, Impulse = im[i] });
                r += "dmg " + dm[i] + " imp " + im[i] + " -> " + (w.Wounds.Count > n0 ? w.Wounds[w.Wounds.Count - 1].Mark + " sev " + w.Wounds[w.Wounds.Count - 1].Sev.ToString("F2") : "iz yok");
                r += " [30fps " + Step(20, 30, 1f) + "]; ";
                if (v.Health <= 0f) { r += "oldu "; break; }
            }
            r += "slowmo " + Step(40, 60, 0.25f);
            PrimalButcherShots.ShotOf(tag + ".png", v.gameObject, 60, 10, 0.7f);
            return r;
        }

        /// <summary>Yarali hayvan olur, les olur, bir bacagi ve bir govde dilimi kesilir: desenler leste ve parcada kalmali.</summary>
        public static string Carcass(string victim, string tag)
        {
            PrimalButcherShots.Dir = PrimalBloodShots.Dir + "out/"; PrimalFx.IgnoreCamDistance = true;
            var v = Find(victim, Vector3.zero); if (v == null) return "yok " + victim;
            var a = Find("CaveBear", v.transform.position, v); var t = Find("TRex", v.transform.position, v); var w = PrimalWounds.Get(v.gameObject);
            Vector3 c = PrimalButcherShots.BoundsOf(v.gameObject).center, sd = v.transform.right;
            foreach (int s in new int[] { -1, 1 })
            {
                float sc = a != null ? a.transform.lossyScale.x : 1f;
                w.AddMark(PrimalWounds.SurfacePoint(v.gameObject, c + sd * s * 4f + v.transform.forward * 0.5f), PrimalWoundMarks.Mark.ClawBear, Vector3.up, 0.8f, sc);
                w.AddMark(PrimalWounds.SurfacePoint(v.gameObject, c + sd * s * 4f - v.transform.forward * 0.5f), PrimalWoundMarks.Mark.BiteSmilodon, Vector3.up, 0.8f, 1.2f);
                foreach (var b in v.GetComponentInChildren<SkinnedMeshRenderer>().bones) if (b != null && b.name.StartsWith("UpperLeg")) w.AddMark(PrimalWounds.SurfacePoint(v.gameObject, b.position + sd * s), PrimalWoundMarks.Mark.Spear, Vector3.up, 0.8f, 1.2f);
            }
            int n = w.Wounds.Count; PrimalButcherShots.Prey = v;
            v.TakeHit(new HitInfo { Damage = 99999f, Point = v.transform.position + Vector3.up, Direction = Vector3.forward, Impulse = 0f });
            string st = Step(150, 30, 1f); var car = PrimalButcherShots.FindCarcass(); if (car == null) return "les yok";
            var cw = car.GetComponent<PrimalWounds>(); if (cw != null) cw.Push();
            PrimalButcherShots.ShotOf(tag + "_0.png", car.gameObject, 35, 45, 0.7f);
            string r = victim + " wounds " + n + " -> les " + (cw != null ? cw.Wounds.Count : -1) + " [" + st + "]"; var bu = PrimalButcher.Get(car); if (bu == null) return r + " kasap yok";
            PrimalButcher.CutterPosition = car.Center + Vector3.right * 2f; int k = 0;
            foreach (var g in new System.Collections.Generic.List<PrimalButcher.Region>(bu.Regions))
            {
                if (g.Cut || g.Kind == PrimalButcher.Kind.Torso || g.Kind == PrimalButcher.Kind.Tail || k > 5) continue;
                foreach (var m in bu.Cut(g, g.Root != null ? g.Root.position : car.Center)) { var pw = m != null ? m.GetComponent<PrimalWounds>() : null; Step(6, 30, 1f); if (pw != null) pw.Push(); r += " " + m.BaseName + ":" + (pw != null ? pw.Wounds.Count : -1); if (k < 2) PrimalButcherShots.ShotOf(tag + "_p" + k + ".png", m.gameObject, 35, 35, 0.8f); k++; }
            }
            return r;
        }

        // ------------------------------------------------------------------ round 15: fiziksel kanama sahneleri (play modu)

        static Camera pc; static RenderTexture prt;
        static void POpen(int w, int h)
        {
            var g = new GameObject("BloodPlayCam"); g.hideFlags = HideFlags.HideAndDontSave;
            pc = g.AddComponent<Camera>(); pc.enabled = false; pc.fieldOfView = 40f; pc.nearClipPlane = 0.03f; pc.farClipPlane = 900f;
            var m = Camera.main;
            if (m != null) { var a = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(m); var b = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(pc); b.renderPostProcessing = a.renderPostProcessing; b.antialiasing = a.antialiasing; pc.clearFlags = m.clearFlags; pc.backgroundColor = m.backgroundColor; }
            prt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 }; pc.targetTexture = prt;
        }
        static void PClose() { if (pc != null) Object.DestroyImmediate(pc.gameObject); RenderTexture.active = null; if (prt != null) Object.DestroyImmediate(prt); }
        static Texture2D PSnap(Vector3 at, Vector3 from, float dist)
        {
            pc.transform.position = at + from.normalized * dist; pc.transform.LookAt(at); pc.Render(); RenderTexture.active = prt;
            var t = new Texture2D(prt.width, prt.height, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, prt.width, prt.height), 0, 0); t.Apply(); RenderTexture.active = null; return t;
        }
        static void PSheet(string file, System.Collections.Generic.List<Texture2D> l, int cols)
        {
            int w = l[0].width, h = l[0].height, rows = (l.Count + cols - 1) / cols;
            var o = new Texture2D(w * cols + (cols - 1) * 4, h * rows + (rows - 1) * 4, TextureFormat.RGB24, false);
            var fill = new Color32[o.width * o.height]; for (int i = 0; i < fill.Length; i++) fill[i] = new Color32(230, 230, 230, 255); o.SetPixels32(fill);
            for (int i = 0; i < l.Count; i++) { o.SetPixels32((i % cols) * (w + 4), (rows - 1 - i / cols) * (h + 4), w, h, l[i].GetPixels32()); Object.DestroyImmediate(l[i]); }
            o.Apply(); System.IO.File.WriteAllBytes(PrimalBloodShots.Dir15 + file, o.EncodeToPNG()); Object.DestroyImmediate(o); l.Clear();
        }

        /// <summary>Adim hizi olcumu: n adim (fps) duvar suresi.</summary>
        public static string StepSpeed(int n, int fps)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew(); string s = Step(n, fps, 1f); sw.Stop();
            return n + " steps " + sw.ElapsedMilliseconds + " ms; " + s + " bleeders " + PrimalBleeder.All.Count + " bleedMs " + PrimalBleeder.LastMs.ToString("F3");
        }

        static PrimalPrey stage; static Vector3 stageAim, stageSide; static float stageT0; static System.Collections.Generic.List<Texture2D> stageA = new System.Collections.Generic.List<Texture2D>(), stageB = new System.Collections.Generic.List<Texture2D>();

        /// <summary>Sahne kur: turden bir hayvani 'at' noktasina tasi, yapay zekasini durdur, yanina mizrak yarasi (TakeHit, gercek yol).
        /// dmgFrac: azami canin payi. kill: hemen oldur (les sizintisi).</summary>
        public static string Stage(string sp, Vector3 at, float yaw, float dmgFrac, bool kill)
        {
            PrimalFx.IgnoreCamDistance = true; PrimalBleeder.FedLitres = 0f; PrimalLiquid.I.ClearAll();
            var v = Find(sp, at); if (v == null) return "yok " + sp;
            RaycastHit h; Vector3 g = at; if (Physics.Raycast(at + Vector3.up * 50f, Vector3.down, out h, 200f, PrimalLayers.GroundMask)) g = h.point;
            v.transform.SetPositionAndRotation(g, Quaternion.Euler(0f, yaw, 0f)); Physics.SyncTransforms();
            if (!kill) v.enabled = false;
            var b = PrimalButcherShots.BoundsOf(v.gameObject); Vector3 side = v.transform.right, c = b.center;
            Vector3 p = PrimalWounds.SurfacePoint(v.gameObject, c + side * 6f + Vector3.up * b.extents.y * 0.12f);
            float dmg = v.MaxHealth * dmgFrac;
            v.TakeHit(new HitInfo { Damage = dmg, Point = p, Direction = -side, Impulse = 0f });
            if (kill && !v.IsDead) v.TakeHit(new HitInfo { Damage = 99999f, Point = p, Direction = -side, Impulse = 0f });
            stage = v; stageSide = side; stageAim = g + side * (b.extents.x + 0.35f); stageT0 = Time.time; stageA.Clear(); stageB.Clear();
            var bl = v.GetComponent<PrimalBleeder>();
            return sp + " hp " + v.Health.ToString("F0") + "/" + v.MaxHealth.ToString("F0") + " dead " + v.IsDead + " wounds " + PrimalWounds.Get(v.gameObject).Wounds.Count + " " + (bl != null ? bl.Report() : "no bleeder");
        }

        /// <summary>Sahneyi t sn'ye kadar ilerlet (fps adim), iki gorunus kaydet. dist: kamera uzakligi.</summary>
        public static string StageTo(float t, int fps, float dist)
        {
            if (stage == null) return "sahne yok";
            int guard = 0; float ts = Time.timeScale; int cf = Time.captureFramerate; Time.captureFramerate = fps; float w = 0f; int n = 0;
            while (Time.time - stageT0 < t && guard++ < 4000) { EditorApplication.Step(); w = Mathf.Max(w, PrimalLiquid.LastMs + PrimalBleeder.LastMs); n++; }
            Time.captureFramerate = cf;
            var car = stage.GetComponent<PrimalCarcass>(); Vector3 aim = stageAim;
            if (car != null) { aim = car.Center; aim.y = stageAim.y; aim += stageSide * 0.6f; }
            POpen(420, 320);
            try { stageA.Add(PSnap(aim + Vector3.up * 0.1f, stageSide + stage.transform.forward * 0.5f + Vector3.up * 0.7f, dist)); stageB.Add(PSnap(aim, stageSide * 0.2f + Vector3.up + stage.transform.forward * 0.05f, dist * 1.3f)); }
            finally { PClose(); }
            var bl = stage.GetComponent<PrimalBleeder>();
            return "t " + (Time.time - stageT0).ToString("F1") + " steps " + n + " worst ms " + w.ToString("F2") + " fed " + PrimalBleeder.FedLitres.ToString("F2") + " L; " + PrimalLiquid.I.PoolStats() + "; " + (bl != null ? bl.Report() : "");
        }

        public static string StageSave(string file)
        {
            int n = stageA.Count; if (n == 0) return "bos";
            var l = new System.Collections.Generic.List<Texture2D>(stageA); l.AddRange(stageB); stageA.Clear(); stageB.Clear(); PSheet(file, l, n); return "saved " + file;
        }

        /// <summary>Ayni anda 6 agir fiskirma: en kotu kare maliyeti ve cop uretimi.</summary>
        public static string Stress()
        {
            PrimalFx.IgnoreCamDistance = true; var cam = Camera.main; Vector3 p = cam.transform.position + cam.transform.forward * 5f;
            for (int i = 0; i < 6; i++) PrimalFx.BloodHit(p + cam.transform.right * (i - 2.5f) * 2f, Vector3.up * 0.3f + cam.transform.right, 1f);
            string a = Step(30, 60, 1f);
            long m0 = System.GC.GetAllocatedBytesForCurrentThread(); for (int i = 0; i < 20; i++) PrimalLiquid.I.Tick(); long m1 = System.GC.GetAllocatedBytesForCurrentThread();
            return a + " alloc/tick " + (m1 - m0) / 20 + " B; animals " + PrimalPrey.All.Count;
        }

        // ---- round 15 play check: gercek mizrak atisi, hayvan durur, kan akar, yara + gol gorunusu
        static float pcT0;
        public static string PlaySpear(string sp)
        {
            PrimalFx.IgnoreCamDistance = true; PrimalWoundsPlay.Dir = PrimalBloodShots.Dir15;
            var v = PrimalWoundsPlay.Find(sp); if (v == null) return "yok " + sp;
            string bone = null; float best = 0f;
            foreach (var cc in v.GetComponentsInChildren<CapsuleCollider>())
            {
                float r = cc.radius * cc.transform.lossyScale.x * (cc.name.Contains("Spine") || cc.name.Contains("Chest") ? 2f : 1f);
                if (r > best) { best = r; bone = cc.name; }
            }
            if (bone == null) return "kemik yok";
            string res = PrimalWoundsPlay.Throw(sp, bone, 90f, 18f, 22f, true, "p_hit");
            if (PrimalWoundsPlay.Shots.Count > 0) { var sh = PrimalWoundsPlay.Shots[PrimalWoundsPlay.Shots.Count - 1]; if (sh.Prey != null) sh.Prey.enabled = false; }
            pcT0 = Time.time;
            return bone + ": " + res;
        }

        public static string PlayWatch(float secs, int fps, string tag)
        {
            if (PrimalWoundsPlay.Shots.Count == 0) return "atis yok";
            var sh = PrimalWoundsPlay.Shots[PrimalWoundsPlay.Shots.Count - 1]; if (sh.Prey == null) return "hayvan yok";
            int cf = Time.captureFramerate; Time.captureFramerate = fps; float end = Time.time + secs; int n = 0;
            while (Time.time < end && n < 3000) { EditorApplication.Step(); n++; }
            Time.captureFramerate = cf;
            string a = PrimalWoundsPlay.Close(sh, tag + "_wound");
            Vector3 side = sh.Prey.transform.right, c = sh.Prey.transform.position;
            if (sh.Spear != null && Vector3.Dot(sh.Spear.transform.position - c, side) < 0f) side = -side;
            RaycastHit h; Vector3 g = c + side * 0.8f; if (Physics.Raycast(g + Vector3.up * 20f, Vector3.down, out h, 60f, PrimalLayers.GroundMask)) g = h.point;
            string b = PrimalWoundsPlay.Render(tag + "_pool.png", g, g + side * 2.2f + Vector3.up * 2.4f - sh.Prey.transform.forward * 0.6f, 45f);
            var bl = sh.Prey.GetComponent<PrimalBleeder>();
            return "t " + (Time.time - pcT0).ToString("F1") + " steps " + n + "; " + PrimalLiquid.I.PoolStats() + "; " + (bl != null ? bl.Report() : "no bleeder") + " | " + a + " | " + b;
        }
            // ---- round 15b: kacan hayvanin kan izi (yapay zeka acik), sonra durdurulur
        public static string PlayFlee(string sp, float secs, int fps, string tag)
        {
            PrimalFx.IgnoreCamDistance = true; PrimalWoundsPlay.Dir = PrimalBloodShots.Dir15;
            var v = PrimalWoundsPlay.Find(sp); if (v == null) return "yok " + sp;
            string bone = null; float best = 0f;
            foreach (var cc in v.GetComponentsInChildren<CapsuleCollider>())
            {
                float r = cc.radius * cc.transform.lossyScale.x * (cc.name.Contains("Spine") || cc.name.Contains("Chest") ? 2f : 1f);
                if (r > best) { best = r; bone = cc.name; }
            }
            if (bone == null) return "kemik yok";
            string res = PrimalWoundsPlay.Throw(sp, bone, 90f, 18f, 22f, false, tag + "_hit");
            if (PrimalWoundsPlay.Shots.Count == 0) return "atis yok: " + res;
            var sh = PrimalWoundsPlay.Shots[PrimalWoundsPlay.Shots.Count - 1]; if (sh.Prey == null) return "hayvan yok: " + res;
            var pr = sh.Prey; Vector3 start = pr.transform.position; pcT0 = Time.time;
            var path = new System.Collections.Generic.List<Vector3>(); path.Add(start);
            int cf = Time.captureFramerate; Time.captureFramerate = fps; float end = Time.time + secs; int n = 0;
            while (Time.time < end && n < 3000) { EditorApplication.Step(); n++; if (pr == null) break; if (n % 4 == 0) path.Add(pr.transform.position); }
            Time.captureFramerate = cf;
            if (pr == null) return "hayvan gitti";
            float L = 0f; int mi = 0; for (int i = 1; i < path.Count; i++) { L += Vector3.Distance(path[i - 1], path[i]); if (L < 9f) mi = i; }
            Vector3 m = path[mi], d = path[Mathf.Min(path.Count - 1, mi + 1)] - path[Mathf.Max(0, mi - 1)]; d.y = 0f; d = d.sqrMagnitude > 1e-4f ? d.normalized : Vector3.forward;
            Vector3 sd = Vector3.Cross(Vector3.up, d);
            RaycastHit h; if (Physics.Raycast(m + Vector3.up * 20f, Vector3.down, out h, 60f, PrimalLayers.GroundMask)) m = h.point;
            string a = PrimalWoundsPlay.Render(tag + "_trail_top.png", m, m + Vector3.up * 9f + sd * 2.5f - d * 1.5f, 55f);
            string b = PrimalWoundsPlay.Render(tag + "_trail_low.png", m + d * 2f, m - d * 3.5f + sd * 0.8f + Vector3.up * 1.7f, 50f);
            var bl = pr.GetComponent<PrimalBleeder>();
            return res + " | moved " + L.ToString("F1") + " m in " + n + " steps; " + (bl != null ? bl.Report() : "no bleeder") + " | " + a + " | " + b;
        }

        /// <summary>Son vurulan hayvani durdur (yapay zeka kapali): yaradan yere akis + gol icin PlayWatch.</summary>
        public static string PlayStop()
        {
            if (PrimalWoundsPlay.Shots.Count == 0) return "atis yok";
            var sh = PrimalWoundsPlay.Shots[PrimalWoundsPlay.Shots.Count - 1]; if (sh.Prey == null) return "hayvan yok";
            sh.Prey.enabled = false; pcT0 = Time.time; return "durdu " + sh.Prey.name + " at " + sh.Prey.transform.position;
        }
    }
}
