using System.Collections.Generic;
using Primal.Gameplay;
using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>Round 12 carcass testleri (execute_code'dan): kesim sirasi, isirik, canli yara -> iz, olum gerilmesi.
    /// Render/kare yardimcilari PrimalButcherShots'tan. Dosyalar Captures/agents/carcass/.</summary>
    public static class PrimalCarcassShots
    {
        public const string Dir = "D:/unity oyun/primal/Captures/agents/carcass/";

        static void UseDir() { PrimalButcherShots.Dir = Dir; }

        static string Count(List<PrimalCarcass> made)
        {
            string s = made.Count + "pc";
            foreach (var m in made) if (m != null) s += "[" + m.BaseName + " " + Mathf.RoundToInt(m.WeightKg) + "kg]";
            return s;
        }

        static void SceneShot(string file, PrimalCarcass c, float yaw, float pitch)
        {
            var all = new List<GameObject>();
            if (c != null) all.Add(c.gameObject);
            foreach (var p in PrimalButcherShots.Pieces) if (p != null) all.Add(p.gameObject);
            if (all.Count == 0) return;
            var b = PrimalButcherShots.BoundsOf(all[0]);
            // firlayan parcalardan yalnizca lese yakin olanlar kadraja (uzaktakiler kareyi bosaltiyordu)
            Vector3 c0 = b.center; float lim = Mathf.Max(4f, b.extents.magnitude * 2.2f);
            foreach (var g in all) { var gb = PrimalButcherShots.BoundsOf(g); if ((gb.center - c0).magnitude < lim) b.Encapsulate(gb); }
            PrimalButcherShots.Shot(file, b.center, b.extents.magnitude * 0.6f, yaw, pitch);
        }

        /// <summary>Play modunda: oldur, once govdeyi dene (engelli olmali), bacaklar/bas/kuyruk tek tek, sonra govde dilimleri.
        /// Her kesimin parca sayisi raporlanir (1'den fazla = hata).</summary>
        public static string ButcherOrder(string species, string tag)
        {
            UseDir();
            string r = PrimalButcherShots.Kill(species);
            if (PrimalButcherShots.Prey == null) return r;
            PrimalButcherShots.Step(600);
            var c = PrimalButcherShots.FindCarcass();
            if (c == null) return r + " les yok";
            var bu = PrimalButcher.Get(c);
            if (bu == null) return r + " kasap yok";
            var sb = new System.Text.StringBuilder(species + " " + Mathf.RoundToInt(c.WeightKg) + "kg | ");
            PrimalButcher.CutterPosition = PrimalButcherShots.Cutter;
            PrimalButcher.Region torso = null;
            foreach (var g in bu.Regions) if (g.Kind == PrimalButcher.Kind.Torso) torso = g;
            sb.Append("torsoFirst canCut=" + bu.CanCutNow(torso) + " cut=" + Count(bu.Cut(torso, c.Center)) + " | ");
            SceneShot(tag + "_0_whole.png", c, 35, 35);
            int bad = 0;
            var regs = new List<PrimalButcher.Region>(bu.Regions);
            int k = 0;
            foreach (var g in regs)
            {
                if (g.Cut || g.Kind == PrimalButcher.Kind.Torso) continue;
                if (g.Kind == PrimalButcher.Kind.Tail) continue;     // kuyruk istege bagli: govdeyle gitsin
                var made = bu.Cut(g, g.Root != null ? g.Root.position : c.Center);
                if (made.Count != 1) bad++;
                PrimalButcherShots.Pieces.AddRange(made);
                sb.Append(g.Name + ":" + Count(made) + " ");
                PrimalButcherShots.Step(30);
                k++;
            }
            PrimalButcherShots.Step(120);
            SceneShot(tag + "_1_limbs_head.png", c, 35, 35);
            sb.Append("| blocked=" + bu.TorsoBlocked + " | ");
            int slabs = 0;
            for (int it = 0; it < 14 && c != null && bu != null && bu.Ready; it++)
            {
                torso = null;
                foreach (var g in bu.Regions) if (g.Kind == PrimalButcher.Kind.Torso && !g.Cut) torso = g;
                if (torso == null || !bu.CanCutNow(torso)) break;
                Vector3 hp = c.Center + c.transform.forward * 3f;
                var made = bu.Cut(torso, hp);
                if (made.Count != 1) bad++;
                PrimalButcherShots.Pieces.AddRange(made);
                sb.Append("slab" + slabs + ":" + Count(made) + " ");
                slabs++;
                PrimalButcherShots.Step(40);
                if (slabs == 1) { PrimalButcherShots.Step(80); SceneShot(tag + "_2_first_slab.png", c, 35, 35); }
                if (c == null || !c) break;
            }
            PrimalButcherShots.Step(120);
            SceneShot(tag + "_3_done.png", null, 35, 40);
            // dagilma olcumu: parca ile kesen/les merkezi arasi en buyuk mesafe ve hala hareket eden parca
            float far = 0f, fast = 0f; Vector3 ctr = PrimalButcherShots.Cutter;
            foreach (var p in PrimalButcherShots.Pieces)
            {
                if (p == null) continue;
                Vector3 q = p.transform.position - ctr; q.y = 0f; far = Mathf.Max(far, q.magnitude);
                var rb = p.GetComponent<Rigidbody>(); if (rb != null) fast = Mathf.Max(fast, rb.linearVelocity.magnitude);
            }
            sb.Append("| maxDistFromCutter=" + far.ToString("F1") + "m maxSpeed=" + fast.ToString("F2"));
            sb.Append(" | bad=" + bad);
            return sb.ToString();
        }

        /// <summary>Play: oldur, iki yerden isir (her biri n x kg), yakin plan; deger/kutle raporu.</summary>
        public static string Bites(string species, string tag, int n, float kg)
        {
            UseDir();
            string r = PrimalButcherShots.Kill(species);
            if (PrimalButcherShots.Prey == null) return r;
            PrimalButcherShots.Step(600);
            var c = PrimalButcherShots.FindCarcass();
            if (c == null) return r + " les yok";
            float w0 = c.WeightKg; int v0 = c.SaleValue;
            var b = PrimalButcherShots.BoundsOf(c.gameObject);
            Vector3 fromA = b.center + Vector3.right * 10f, fromB = b.center + Vector3.forward * 10f + Vector3.left * 3f;
            Vector3 pa = c.FeedPoint(fromA), pb = c.FeedPoint(fromB);
            float eaten = 0f;
            for (int i = 0; i < n; i++) { eaten += c.Bite(pa, kg, null); eaten += c.Bite(pb, kg * 0.6f, null); PrimalButcherShots.Step(2); }
            PrimalButcherShots.Step(30);
            var w = c.GetComponent<PrimalWounds>();
            if (w != null) w.Push();
            PrimalButcherShots.ShotDir(tag + "_biteA.png", pa, 0.9f, (fromA - pa).normalized + Vector3.up * 0.8f);
            PrimalButcherShots.ShotDir(tag + "_biteB.png", pb, 0.9f, (fromB - pb).normalized + Vector3.up * 0.8f);
            PrimalButcherShots.ShotOf(tag + "_bite_whole.png", c.gameObject, 60, 35, 0.7f);
            return species + " eaten=" + eaten.ToString("F0") + "kg weight " + w0.ToString("F0") + "->" + c.WeightKg.ToString("F0") + " value " + v0 + "->" + c.SaleValue +
                   " wounds=" + (w != null ? w.Wounds.Count : -1) + " edible=" + c.Edible + " rot=" + c.Rot01.ToString("F2");
        }

        /// <summary>Edit modu: ayni hayvan 4 kopya, yan karinda ayni kesik, farkli yaslarda (taze kan, kabuk, iz).</summary>
        public static string LiveWounds(string species, string tag, Vector3 at)
        {
            UseDir();
            var pf = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Creatures/" + species + ".prefab");
            if (pf == null) return "yok " + species;
            float[] ages = { 0f, 0.25f, 0.55f, 1f };
            string[] nm = { "fresh", "scab", "healing", "scar" };
            var files = new List<string>();
            string log = "";
            for (int i = 0; i < ages.Length; i++)
            {
                Vector3 p = at + new Vector3(i * 7f, 0f, 0f);
                RaycastHit hit;
                if (Physics.Raycast(p + Vector3.up * 200f, Vector3.down, out hit, 400f, PrimalLayers.GroundMask)) p.y = hit.point.y;
                var g = (GameObject)Object.Instantiate(pf, p, Quaternion.Euler(0f, 90f, 0f));
                g.hideFlags = HideFlags.DontSave;
                var smr = g.GetComponentInChildren<SkinnedMeshRenderer>();
                var lod = g.GetComponent<PrimalFurLod>();
                if (lod != null && lod.Near != null && lod.Near.Length > 0) smr.sharedMaterials = PrimalFurLod.Fit(lod.Near, smr.sharedMesh.subMeshCount);
                smr.updateWhenOffscreen = true; smr.forceMatrixRecalculationPerRender = true;
                PrimalRestUV.Ensure(smr);
                var w = g.AddComponent<PrimalWounds>();
                var b = PrimalButcherShots.BoundsOf(g);
                // yan karin + omuz (kameraya bakan taraf): kemikten biraz disari, en yakin deri kosesine oturur
                Vector3 side = -g.transform.right;
                Transform spine = Find(g.transform, "Spine"), arm = Find(g.transform, "UpperArm_R") ?? Find(g.transform, "UpperArm_L") ?? spine;
                Vector3 flank = spine.position + side * 0.5f - Vector3.up * 0.15f;
                Vector3 shoulder = arm.position + side * 0.5f + Vector3.up * 0.1f;
                w.AddGash(flank, g.transform.forward + Vector3.down * 0.3f, 40f, true);
                w.AddGash(shoulder, g.transform.forward * 0.3f + Vector3.up, 25f, true);
                for (int k = 0; k < w.Wounds.Count; k++) { var o = w.Wounds[k]; o.Born = w.Now - ages[i] * PrimalWounds.HealHours; w.Wounds[k] = o; }
                w.Push();
                string f = tag + "_" + i + "_" + nm[i] + ".png";
                Vector3 view = side + Vector3.up * 0.25f;
                PrimalButcherShots.ShotDir(f, (flank + shoulder) * 0.5f, 0.75f + b.extents.magnitude * 0.08f, view);
                files.Add(f);
                log += nm[i] + " wounds=" + w.Wounds.Count + "; ";
                Object.DestroyImmediate(g);
            }
            PrimalButcherShots.Sheet(tag + "_sheet.png", files.ToArray(), 4, 480, 270);
            return log;
        }

        /// <summary>Play: oldur, 600 kare bekle; bas kemigi ile Spine arasi mesafe / dinlenme mesafesi (1 = gerilme yok).</summary>
        public static string DeathStretch(string species, string tag)
        {
            UseDir();
            var pf = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Creatures/" + species + ".prefab");
            float rest = -1f;
            if (pf != null)
            {
                var h0 = Find(pf.transform, "Head"); var s0 = Find(pf.transform, "Spine");
                if (h0 != null && s0 != null) rest = (h0.position - s0.position).magnitude;
            }
            string r = PrimalButcherShots.Kill(species);
            if (PrimalButcherShots.Prey == null) return r;
            var prey = PrimalButcherShots.Prey;
            PrimalButcherShots.Step(600);
            var h = Find(prey.transform, "Head"); var s = Find(prey.transform, "Spine");
            float now = h != null && s != null ? (h.position - s.position).magnitude / Mathf.Max(0.01f, prey.transform.lossyScale.x) : -1f;
            var hj = h != null ? h.GetComponent<Joint>() : null;
            if (tag != null) PrimalButcherShots.ShotOf(tag + ".png", prey.gameObject, 40, 35, 0.75f);
            return species + " stretch=" + (rest > 0 ? (now / rest).ToString("F2") : "?") + " headJoint=" + (hj != null ? (hj.connectedBody != null ? hj.connectedBody.name : "null") : "NONE");
        }

        // ================================================================ round 13 (play modunda)

        static PrimalPrey FindLive(string species)
        {
            PrimalPrey best = null; float bd = float.MaxValue;
            foreach (var p in PrimalPrey.All)
            {
                if (p == null || p.Species == null || p.Species.name != species || !p.isActiveAndEnabled || p.Health <= 0f) continue;
                float d = p.transform.position.sqrMagnitude;
                if (d < bd) { bd = d; best = p; }
            }
            return best;
        }

        /// <summary>Fiskirma, yer lekesi (taze + kurumus), kan cizgileri, enfeksiyon, goz cukuru.</summary>
        public static string R13Fx(string species)
        {
            UseDir();
            PrimalFx.IgnoreCamDistance = true;
            var p = FindLive(species);
            if (p == null) return "yok " + species;
            var spine = Find(p.transform, "Spine"); var head = Find(p.transform, "Head");
            Vector3 side = -p.transform.right, fw = p.transform.forward;
            Vector3 flank = spine.position + side * 1.2f;
            var w = PrimalWounds.Get(p.gameObject);
            w.AddGash(flank, fw + Vector3.down * 0.2f, 45f, true);
            w.AddGash(flank + fw * 0.45f + Vector3.up * 0.15f, fw + Vector3.up * 0.4f, 30f, true);
            var ws = w.Wounds;
            for (int k = 0; k < ws.Count; k++) { var o = ws[k]; if (k == 1) o.Born = w.Now - 5f; ws[k] = o; }
            Vector3 skin = spine.position + side * 0.35f * p.transform.lossyScale.x;
            PrimalFx.BloodHit(skin, side + Vector3.up * 0.2f, 1f, spine);
            PrimalButcherShots.Step(14);
            w.Bleed01 = 1f; w.Infection = 0f; w.Push();
            PrimalButcherShots.ShotDir("r13_spurt.png", skin + side * 0.8f, 2.4f, side + fw * 0.9f + Vector3.up * 0.25f);
            PrimalButcherShots.Step(80);
            RaycastHit hit; Vector3 g = skin + side * 1.2f;
            if (Physics.Raycast(g + Vector3.up * 3f, Vector3.down, out hit, 10f, PrimalLayers.GroundMask)) g = hit.point;
            PrimalFx.DebugDecal(g + fw * 0.9f, 0.32f, 1.6f);
            PrimalFx.DebugDecal(g + fw * 1.5f + side * 0.3f, 0.25f, 3.6f);
            PrimalButcherShots.ShotDir("r13_decal.png", g + fw * 0.6f, 2.0f, Vector3.up + side * 0.5f);
            w.Bleed01 = 1f; w.Infection = 0f; w.Push();
            PrimalButcherShots.ShotDir("r13_streaks.png", flank - side * 0.6f, 1.6f, side + Vector3.up * 0.1f);
            for (int k = 0; k < ws.Count; k++) { var o = ws[k]; if (k == 0) o.Born = w.Now - 5f; ws[k] = o; }
            w.Infection = 0.9f; w.Push();
            PrimalButcherShots.ShotDir("r13_infection.png", flank - side * 0.6f, 1.3f, side + Vector3.up * 0.1f);
            w.AddEye(true); w.AddEye(false); w.Push();
            Vector3 eyeC; float eyeR;
            var esmr = p.GetComponentInChildren<SkinnedMeshRenderer>();
            Vector3 eyeW = head.position;
            if (w.EyeRest(true, out eyeC, out eyeR))
            {
                int hb = System.Array.IndexOf(esmr.bones, head);
                if (hb >= 0) eyeW = head.TransformPoint(esmr.sharedMesh.bindposes[hb].MultiplyPoint3x4(eyeC));
            }
            PrimalButcherShots.ShotDir("r13_eye.png", eyeW, 0.32f * p.transform.lossyScale.x, side + fw * 0.2f + Vector3.up * 0.1f);
            return "ok wounds=" + ws.Count;
        }

        /// <summary>Cene isirigi dizisi: 1. isirik, cekme anindaki deri seridi, 5. isirik.</summary>
        public static string R13Bites(string carcassSpecies, string biterSpecies)
        {
            UseDir();
            PrimalFx.IgnoreCamDistance = true;
            string r = PrimalButcherShots.Kill(carcassSpecies);
            if (PrimalButcherShots.Prey == null) return r;
            PrimalButcherShots.Step(220);
            var c = PrimalButcherShots.FindCarcass();
            var biter = FindLive(biterSpecies);
            if (c == null || biter == null) return "les/isiran yok";
            var b = PrimalButcherShots.BoundsOf(c.gameObject);
            Vector3 from = b.center + Vector3.right * 6f;
            Vector3 fp = c.FeedPoint(from);
            Vector3 outw = from - fp; outw.y = 0f; outw.Normalize();
            biter.transform.position = fp + outw * 1.1f + Vector3.up * 0.1f;
            biter.transform.rotation = Quaternion.LookRotation(-outw);
            var w = PrimalWounds.Get(c.gameObject);
            Vector3 view = -outw * 0.4f + Vector3.up * 1.2f + Vector3.Cross(outw, Vector3.up) * 0.8f;   // isiranin karsi/yan tarafindan
            c.Bite(fp, 2.5f, biter); w.Push();
            PrimalButcherShots.Step(2);
            PrimalButcherShots.ShotDir("r13_bite_1.png", fp, 1.3f, view);
            PrimalButcherShots.Step(22);
            var fa = biter.GetComponent<PrimalFeedAnim>();
            PrimalButcherShots.ShotDir("r13_tear.png", (fp + biter.transform.position) * 0.5f + Vector3.up * 0.2f, 1.1f, Vector3.Cross(outw, Vector3.up) + Vector3.up * 0.3f);
            for (int i = 0; i < 5; i++) { PrimalButcherShots.Step(62); biter.transform.position = fp + outw * 1.1f; c.Bite(fp, 4f, biter); }
            w.Push();
            PrimalButcherShots.ShotDir("r13_bite_6.png", fp, 1.3f, view);
            string s = "anim=" + (fa != null) + " wounds=" + w.Wounds.Count;
            foreach (var o in w.Wounds) s += " [" + o.Kind + " r=" + o.Radius.ToString("F2") + " kg=" + o.Kg.ToString("F0") + "]";
            return s;
        }

        static Transform Find(Transform t, string n)
        {
            if (t.name == n) return t;
            for (int i = 0; i < t.childCount; i++) { var r = Find(t.GetChild(i), n); if (r != null) return r; }
            return null;
        }
    }
}
