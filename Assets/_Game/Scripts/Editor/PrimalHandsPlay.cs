using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Primal.Gameplay;
using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>Oynatma modunda el / kesme testleri (gercek oyuncu kamerasindan kare seritleri). Duraklatilmis oyunda Step ile surulur.</summary>
    public static class PrimalHandsPlay
    {
        public static string Dir = "D:/unity oyun/primal/Captures/agents/cut15/play/";
        /// <summary>Doluysa Cut() her karede bu dis kameradan da cekim yapar (ad + "x"): kesim yerinin yakin plani.</summary>
        public static Vector3? ExtPos; public static Vector3 ExtTarget; public static float ExtFov = 38f;
        public static PrimalPlayer P { get { return Object.FindFirstObjectByType<PrimalPlayer>(); } }
        public static PrimalCarry Carry { get { return P.GetComponent<PrimalCarry>(); } }
        public static PrimalSpearThrower Thr { get { return P.GetComponent<PrimalSpearThrower>(); } }
        public static PrimalCarcass C;
        public static string Log = "";

        public static void Step(int n) { Time.captureDeltaTime = 1f / 60f; for (int i = 0; i < n; i++) EditorApplication.Step(); }

        static void Set(object o, string f, object v) { o.GetType().GetField(f, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(o, v); }
        public static object Get(object o, string f) { return o.GetType().GetField(f, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(o); }

        public static void Look(Vector3 t)
        {
            var p = P; Vector3 d = t - (p.transform.position + Vector3.up * p.EyeHeight);
            Set(p, "yaw", Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg);
            Set(p, "pitch", -Mathf.Asin(d.normalized.y) * Mathf.Rad2Deg);
        }

        public static string Shot(string name, int w = 960, int h = 540)
        {
            Directory.CreateDirectory(Dir);
            var cam = P.Cam;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var old = cam.targetTexture; cam.targetTexture = rt; cam.Render(); cam.targetTexture = old;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply(); RenderTexture.active = null;
            File.WriteAllBytes(Dir + name + ".png", tex.EncodeToPNG());
            Object.DestroyImmediate(tex); Object.DestroyImmediate(rt);
            return Dir + name + ".png";
        }

        /// <summary>Bolgeyi gercekten nisan alan bir bakis bulur (bolge koselerine sirayla bakar, PrimalButcher.Aim ayni bolgeyi
        /// donene dek). Sonra dis kamerayi o noktaya kurar.</summary>
        public static int RegionPick = 0;
        public static string AimRegion(string kind, float extDist = 1.0f)
        {
            var bu = PrimalButcher.Get(C); if (bu == null) return "butcher yok";
            PrimalButcher.Region reg = null; int seen = 0;
            foreach (var r in bu.Regions) if (!r.Cut && r.Kind.ToString() == kind && (string.IsNullOrEmpty(RegionName) || r.Name.Contains(RegionName))) { reg = r; if (seen++ >= RegionPick) break; }
            if (reg == null) return "bolge yok";
            var wp = (Vector3[])Get(bu, "wpos"); var vr = (int[])Get(bu, "vReg");
            // c15b: Stand ile ayni bolge (ayni adli bolgelerden merkezi en yuksekte olan: ustteki bacak)
            if (RegionPick == 0)
            {
                float by = -1e9f;
                foreach (var r in bu.Regions)
                {
                    if (r.Cut || r.Kind.ToString() != kind || (!string.IsNullOrEmpty(RegionName) && !r.Name.Contains(RegionName))) continue;
                    float sy = 0f; int sn = 0; for (int i = 0; i < wp.Length; i++) if (vr[i] == r.Id) { sy += wp[i].y; sn++; }
                    if (sn > 0 && sy / sn > by) { by = sy / sn; reg = r; }
                }
            }
            var cand = new List<int>();
            for (int i = 0; i < wp.Length; i++) if (vr[i] == reg.Id) cand.Add(i);
            if (cand.Count == 0) return "kose yok";
            Vector3 eye = P.Cam.transform.position;
            // goze yakin olanlar once
            cand.Sort((a, b) => (wp[a] - eye).sqrMagnitude.CompareTo((wp[b] - eye).sqrMagnitude));
            int step = Mathf.Max(1, cand.Count / 60);
            for (int k = 0; k < cand.Count; k += step)
            {
                Vector3 v = wp[cand[k]];
                Look(v); Step(1);
                var cam = P.Cam; RaycastHit h;
                if (!Physics.SphereCast(new Ray(cam.transform.position, cam.transform.forward), 0.2f, out h, 4.4f, PrimalLayers.PreyMask, QueryTriggerInteraction.Ignore)) continue;
                if (h.collider.GetComponentInParent<PrimalCarcass>() != C) continue;
                if (bu.Aim(h.point) != reg) continue;
                Vector3 back = cam.transform.position - h.point; back.y = 0f; back.Normalize();
                Vector3 right = Vector3.Cross(Vector3.up, back);
                ExtTarget = h.point; ExtPos = h.point + (back + right * 0.35f + Vector3.up * 0.75f).normalized * extDist;
                Ext("x_pre", ExtPos.Value, ExtTarget, ExtFov);
                return "nisan " + reg.Name + " " + h.point + " deneme " + k / step;
            }
            return "nisan bulunamadi";
        }

        /// <summary>Tek cagri: hayvani oldur, bolgeyi nisan al, dis kamerayi kur, kesimi kaydet, parcanin kesitini cek.</summary>
        public static string RunCut(string species, string kind, string tag, int n, int stepsPer, float extDist = 1.0f)
        {
            ExtPos = null;
            string r = PrepHere(species, kind);
            r += " | " + AimRegion(kind, extDist);
            Shot(tag + "_pre");
            var old = new HashSet<PrimalMeatPiece>(Object.FindObjectsByType<PrimalMeatPiece>(FindObjectsInactive.Exclude));
            r += " | " + Cut(tag, n, stepsPer, 0);
            Step(40);
            int k = 0;
            foreach (var mp in Object.FindObjectsByType<PrimalMeatPiece>(FindObjectsInactive.Exclude))
            {
                if (old.Contains(mp)) continue;
                var b = mp.GetComponent<Renderer>().bounds; float e = Mathf.Max(0.3f, b.extents.magnitude);
                Vector3 cn = Vector3.up; var cut = mp.transform.Find("Cut");
                if (cut != null) { var m = cut.GetComponent<MeshFilter>().sharedMesh; Vector3 sN = Vector3.zero; foreach (var nn in m.normals) sN += nn; cn = cut.TransformDirection(sN.normalized); }
                Vector3 sd = Vector3.Cross(cn, Vector3.up); if (sd.sqrMagnitude < 0.01f) sd = Vector3.right; sd.Normalize();
                Ext(tag + "_piece" + k + "_cap", b.center + (cn + Vector3.up * 0.4f + sd * 0.3f).normalized * e * 1.6f, b.center);
                Ext(tag + "_piece" + k + "_side", b.center + (sd + Vector3.up * 0.4f).normalized * e * 1.6f, b.center);
                r += " | parca " + mp.name + " " + PrimalWorld14.OpenEdgesOf(mp.gameObject, mp.GetComponent<MeshFilter>().sharedMesh.subMeshCount - 1);
                k++;
            }
            if (ExtPos.HasValue) Ext(tag + "_after", ExtPos.Value, ExtTarget, ExtFov);
            return r;
        }

        static Vector3? home; static int prepN;
        /// <summary>Lesin tum govde parcalari durgun mu.</summary>
        public static bool Settled(PrimalCarcass c)
        {
            if (c == null) return true;
            foreach (var rb in c.GetComponentsInChildren<Rigidbody>()) if (!rb.isKinematic && rb.linearVelocity.sqrMagnitude > 0.04f) return false;
            return true;
        }
        /// <summary>Doluysa Stand bu ad parcasini iceren bolgeyi secer (orn. "arka" = arka bacak).</summary>
        public static string RegionName;
        /// <summary>Turden canli bir hayvani oyuncunun baslangic yerinin yanina (duz cayir) getirip oldurur; oyuncu bolgeye bakar.</summary>
        public static string PrepHere(string species, string kind)
        {
            PrimalPrey prey = null;
            foreach (var p in PrimalPrey.All) if (p != null && p.Species != null && p.Species.name.Contains(species) && p.isActiveAndEnabled && !p.IsDead) { prey = p; break; }
            if (prey == null) return "yok: " + species;
            if (!home.HasValue) home = P.transform.position;
            Vector3 at = home.Value + new Vector3(4f, 0f, 3f + 9f * (prepN++ % 4));
            float gh; Vector3 gn; if (PrimalWorld.GroundHeight(at, out gh, out gn)) at.y = gh;
            var prb = prey.GetComponent<Rigidbody>();
            prey.transform.position = at + Vector3.up * 0.3f; if (prb != null) { prb.position = prey.transform.position; prb.linearVelocity = Vector3.zero; }
            P.Teleport(at + new Vector3(-6f, 1f, -2f), 0f);
            Physics.SyncTransforms();
            Step(2);
            prey.TakeHit(new HitInfo { Damage = 99999f, Point = prey.transform.position + Vector3.up, Direction = Vector3.forward, Impulse = 0f });
            for (int i = 0; i < 8 && (i < 3 || Time.timeScale < 0.9f); i++) Step(60);
            C = prey.GetComponentInChildren<PrimalCarcass>();
            if (C == null) C = prey.GetComponent<PrimalCarcass>();
            if (C == null) { float bd = 1e9f; foreach (var c in Object.FindObjectsByType<PrimalCarcass>(FindObjectsInactive.Exclude)) { float d = (c.Center - at).sqrMagnitude; if (d < bd) { bd = d; C = c; } } }
            if (!Thr.KnifeWanted) Thr.ToggleKnife();
            // buyuk hayvanda les / kasap hazir olana dek bekle (mamut "butcher yok" donuyordu)
            for (int i = 0; i < 10 && (C == null || PrimalButcher.Get(C) == null || !PrimalButcher.Get(C).Ready); i++) Step(30);
            if (C == null) return "les yok";
            // c15b: les yere yatip durulana dek bekle (ayakta donmus lese kesim baslatiliyordu)
            for (int i = 0; i < 14 && !Settled(C); i++) Step(30);
            return "les " + C.DisplayName + " " + C.WeightKg.ToString("F0") + " " + Stand(kind, 1.8f);
        }

        /// <summary>Gecici dis kamera (oyuncu katmani / eller haric) ile cekim.</summary>
        public static string Ext(string name, Vector3 pos, Vector3 target, float fov = 38f, int w = 960, int h = 540)
        {
            Directory.CreateDirectory(Dir);
            var go = new GameObject("_cut15shot");
            var cam = go.AddComponent<Camera>();
            if (P != null && P.Cam != null) cam.CopyFrom(P.Cam);
            cam.cullingMask &= ~(1 << PrimalLayers.Player);
            cam.fieldOfView = fov; cam.nearClipPlane = 0.03f; cam.farClipPlane = 2000f;
            go.transform.position = pos; go.transform.LookAt(target);
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply(); RenderTexture.active = null;
            File.WriteAllBytes(Dir + name + ".png", tex.EncodeToPNG());
            cam.targetTexture = null;
            Object.DestroyImmediate(tex); Object.DestroyImmediate(rt); Object.DestroyImmediate(go);
            return Dir + name + ".png";
        }

        /// <summary>Kesilecek yerin dis kamerasi: oyuncunun baktigi noktaya, oyuncu tarafindan ve biraz yukaridan, d metre.</summary>
        public static string AimExt(float d, float side = 0.35f, float up = 0.55f)
        {
            var cam = P.Cam; RaycastHit h;
            if (!Physics.SphereCast(cam.transform.position, 0.2f, cam.transform.forward, out h, 6f, PrimalLayers.PreyMask, QueryTriggerInteraction.Ignore)) return "isabet yok";
            Vector3 back = -cam.transform.forward; back.y = 0f; back.Normalize();
            Vector3 dir = (back + cam.transform.right * side + Vector3.up * up).normalized;
            ExtTarget = h.point; ExtPos = h.point + dir * d;
            return "ext " + ExtPos.Value + " -> " + h.point;
        }

        /// <summary>Turun basini aninda keser (animasyonsuz Cut) ve parcayi / govdeyi denetler: delik (acik kenar, kesit disi), parca ve
        /// govde kesiti cekimleri. Parca gokyuzune kaldirilip duz arka planla cekilir.</summary>
        public static string HeadAudit(string species, string kind = "Head")
        {
            PrimalPrey prey = null;
            foreach (var p in PrimalPrey.All) if (p != null && p.Species != null && p.Species.name.Contains(species) && p.isActiveAndEnabled && !p.IsDead) { prey = p; break; }
            if (prey == null) return species + ": yok";
            P.Teleport(prey.transform.position + new Vector3(8f, 1f, 0f), 0f);
            Step(2);
            prey.TakeHit(new HitInfo { Damage = 99999f, Point = prey.transform.position + Vector3.up, Direction = Vector3.forward, Impulse = 0f });
            for (int i = 0; i < 10 && (i < 2 || Time.timeScale < 0.9f); i++) Step(60);
            PrimalCarcass c = prey.GetComponentInChildren<PrimalCarcass>();
            if (c == null) { float bd = 1e9f; foreach (var cc in Object.FindObjectsByType<PrimalCarcass>(FindObjectsInactive.Exclude)) { float d = (cc.Center - prey.transform.position).sqrMagnitude; if (d < bd) { bd = d; c = cc; } } }
            var bu = PrimalButcher.Get(c);
            if (bu == null) return species + ": butcher yok";
            PrimalButcher.Region reg = null;
            foreach (var r in bu.Regions) if (!r.Cut && r.Kind.ToString() == kind) { reg = r; break; }
            if (reg == null) return species + ": bolge yok";
            var wp = (Vector3[])Get(bu, "wpos"); var vr = (int[])Get(bu, "vReg");
            Vector3 t = Vector3.zero; int n = 0;
            for (int i = 0; i < wp.Length; i++) if (vr[i] == reg.Id) { t += wp[i]; n++; }
            if (n == 0) return species + ": kose yok"; t /= n;
            var made = bu.Cut(reg, t);
            Step(5);
            string res = species + " " + kind + ": parca " + made.Count;
            int k = 0;
            foreach (var m in made)
            {
                var g = m.gameObject; var rb = g.GetComponent<Rigidbody>(); if (rb != null) rb.isKinematic = true;
                var mf = g.GetComponent<MeshFilter>(); int sub = mf.sharedMesh.subMeshCount - 1;
                res += " | parca " + PrimalWorld14.OpenEdgesOf(g, sub) + " ext " + g.GetComponent<Renderer>().bounds.extents.magnitude.ToString("F2");
                g.transform.position += Vector3.up * 40f;
                Physics.SyncTransforms();
                var b = g.GetComponent<Renderer>().bounds; float e = Mathf.Max(0.25f, b.extents.magnitude);
                var cut = g.transform.Find("Cut"); Vector3 cn = Vector3.up;
                if (cut != null) { var cm = cut.GetComponent<MeshFilter>().sharedMesh; Vector3 sN = Vector3.zero; foreach (var nn in cm.normals) sN += nn; cn = cut.TransformDirection(sN.normalized); }
                Vector3 sd = Vector3.Cross(cn, Vector3.up); if (sd.sqrMagnitude < 0.01f) sd = Vector3.right; sd.Normalize();
                Ext(species + "_" + kind + k + "_cap", b.center + (cn * 0.9f + Vector3.up * 0.25f + sd * 0.3f).normalized * e * 2.1f, b.center);
                Ext(species + "_" + kind + k + "_side", b.center + (sd + Vector3.up * 0.3f - cn * 0.2f).normalized * e * 2.1f, b.center);
                Ext(species + "_" + kind + k + "_back", b.center + (-sd + Vector3.up * 0.5f + cn * 0.4f).normalized * e * 2.1f, b.center);
                k++;
            }
            // govdedeki kesit
            var bodyCut = c != null ? c.GetComponentInChildren<PrimalButcher>() : null;
            if (c != null)
            {
                var ct = FindCut(c.transform);
                if (ct != null)
                {
                    var cm = ct.GetComponent<MeshFilter>().sharedMesh; Vector3 sN = Vector3.zero, sP = Vector3.zero; var vv = cm.vertices; var nn = cm.normals;
                    for (int i = 0; i < vv.Length; i++) { sN += nn[i]; sP += vv[i]; }
                    Vector3 cp = ct.TransformPoint(sP / Mathf.Max(1, vv.Length)), cn = ct.TransformDirection(sN.normalized);
                    Ext(species + "_" + kind + "_body", cp + (cn + Vector3.up * 0.4f).normalized * 1.3f, cp);
                    res += " | govde kesit " + vv.Length + " v";
                }
            }
            foreach (var m in made) if (m != null) Object.Destroy(m.gameObject);
            return res;
        }

        static Transform FindCut(Transform t)
        {
            if (t.name == "Cut" && t.GetComponent<MeshFilter>() != null) return t;
            for (int i = 0; i < t.childCount; i++) { var r = FindCut(t.GetChild(i)); if (r != null) return r; }
            return null;
        }

        /// <summary>Turden bir hayvani oldurur, oyuncuyu bolgenin yanina koyar, bicagi ceker. kind: Leg/Head/Tail/Torso.</summary>
        public static string Prep(string species, string kind, float dist = 2.2f)
        {
            PrimalPrey prey = null;
            foreach (var p in PrimalPrey.All) if (p != null && p.Species != null && p.Species.name.Contains(species) && p.isActiveAndEnabled && !p.IsDead) { prey = p; break; }
            if (prey == null) return "yok: " + species;
            P.Teleport(prey.transform.position + new Vector3(6f, 1f, 0f), 0f);
            Step(2);
            prey.TakeHit(new HitInfo { Damage = 99999f, Point = prey.transform.position + Vector3.up, Direction = Vector3.forward, Impulse = 0f });
            for (int i = 0; i < 12 && (i < 3 || Time.timeScale < 0.9f); i++) Step(60);
            Step(60);
            C = prey.GetComponentInChildren<PrimalCarcass>();
            if (C == null) C = prey.GetComponent<PrimalCarcass>();
            if (C == null) { float bd = 1e9f; foreach (var c in Object.FindObjectsByType<PrimalCarcass>(FindObjectsInactive.Exclude)) { float d = (c.Center - prey.transform.position).sqrMagnitude; if (d < bd) { bd = d; C = c; } } }
            if (!Thr.KnifeWanted) Thr.ToggleKnife();
            return "les " + C.DisplayName + " " + C.WeightKg + " " + Stand(kind, dist);
        }

        /// <summary>Bolgeye bakacak yere gec.</summary>
        public static string Stand(string kind, float dist)
        {
            var bu = PrimalButcher.Get(C);
            if (bu == null) return "butcher yok";
            PrimalButcher.Region reg = null;
            foreach (var r in bu.Regions) if (!r.Cut && r.Kind.ToString() == kind) { if (reg == null || r.Root != null && reg.Root != null && r.Root.position.y > reg.Root.position.y) reg = r; }
            if (reg == null) return "bolge yok " + kind;
            bu.Aim(C.Center);
            var wp = (Vector3[])Get(bu, "wpos"); var vr = (int[])Get(bu, "vReg");
            Vector3 t = Vector3.zero; int cn = 0; float by = -1e9f;
            foreach (var r in bu.Regions)
            {
                if (r.Cut || r.Kind.ToString() != kind) continue;
                if (!string.IsNullOrEmpty(RegionName) && !r.Name.Contains(RegionName)) continue;
                Vector3 c = Vector3.zero; int n = 0;
                for (int i = 0; i < wp.Length; i++) if (vr[i] == r.Id) { c += wp[i]; n++; }
                if (n == 0) continue; c /= n;
                if (c.y > by) { by = c.y; reg = r; t = c; cn = n; }
            }
            Vector3 best = Vector3.zero; float bs = -1e9f; string res = "";
            for (int a = 0; a < 24; a++)
                for (int di = 0; di < 3; di++)
                {
                    Vector3 q = t + Quaternion.Euler(0f, a * 15f, 0f) * Vector3.forward * (dist + di * 0.6f);
                    float gh; Vector3 gn; if (!PrimalWorld.GroundHeight(q, out gh, out gn)) continue;
                    Vector3 eye = new Vector3(q.x, gh + 1.62f, q.z);
                    RaycastHit h;
                    if (!Physics.SphereCast(eye, 0.2f, (t - eye).normalized, out h, 5f, PrimalLayers.PreyMask, QueryTriggerInteraction.Ignore)) continue;
                    if (h.collider.GetComponentInParent<PrimalCarcass>() != C) continue;
                    var rg = bu.Aim(h.point);
                    float sc = (rg == reg ? 3f : 0f) - Vector3.Distance(h.point, t) - di * 0.1f - (Physics.CheckSphere(eye, 0.3f, ~(1 << PrimalLayers.Player), QueryTriggerInteraction.Ignore) ? 5f : 0f);
                    if (sc > bs) { bs = sc; best = new Vector3(q.x, gh + 0.05f, q.z); res = (rg != null ? rg.Name : "-"); }
                }
            P.Teleport(best, 0f); Look(t); Step(3); Look(t); Step(60); if (bs < 0f) return "aci yok " + bs;
            return reg.Name + " nisan=" + res + " skor " + bs + " mass " + reg.Mass;
        }

        /// <summary>Gerilme -> atis seridi; firlayan mizragin hizini ve nisandan sapmasini raporlar.</summary>
        public static string Throw(string tag, int holdSteps, int every)
        {
            var th = Thr; string o = ""; int n = 0;
            if (th.KnifeWanted) { th.ToggleKnife(); Step(60); }
            th.DebugRmb = true;
            for (int i = 0; i < holdSteps; i++) { if (i % every == 0) Shot(tag + (n++).ToString("00")); Step(1); }
            th.DebugRmb = false;
            var ray = P.Cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            for (int i = 0; i < 54; i++)
            {
                if (i < 12 ? i % 3 == 0 : i % every == 0) Shot(tag + (n++).ToString("00"));
                Step(1);
                if (i == 0)
                    foreach (var sp in Object.FindObjectsByType<PrimalSpear>(FindObjectsInactive.Exclude))
                    {
                        if (!sp.name.Contains("thrown")) continue;
                        foreach (var f in typeof(PrimalSpear).GetFields(BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public))
                            if (f.FieldType == typeof(Vector3)) { var v = (Vector3)f.GetValue(sp); if (f.Name.ToLower().Contains("vel")) o += f.Name + " hiz " + v.magnitude.ToString("F1") + " nisan acisi " + Vector3.Angle(v, ray.direction).ToString("F2") + " ; "; }
                    }
            }
            return o + n;
        }

        /// <summary>Kesimi basili tutarak surer; n kare kaydeder.</summary>
        public static string Cut(string tag, int n, int stepsPer, int skip = 0)
        {
            var files = ""; var ca = Carry.CutAnim;
            for (int i = 0; i < n; i++)
            {
                Carry.DebugLmbHeld = ca.State != PrimalCutAnim.Phase.Pull && !(i > 2 && ca.State == PrimalCutAnim.Phase.None);
                for (int k = 0; k < stepsPer; k++) { Step(1); if (ca.State == PrimalCutAnim.Phase.Pull) Carry.DebugLmbHeld = false; }
                if (i >= skip) { Shot(tag + i.ToString("00")); if (ExtPos.HasValue) Ext(tag + i.ToString("00") + "x", ExtPos.Value, ExtTarget, ExtFov); }
                if (i == 3) files += "plan " + Get(ca, "planOk") + " " + ca.PlanInfo + " | ";
                files += i + ":" + ca.State + " " + ca.Progress.ToString("F2") + " kw" + ca.KnifeW.ToString("F1") + " lw" + ca.LeftW.ToString("F1") + " | ";
            }
            Carry.DebugLmbHeld = false;
            return files;
        }
    }
}
