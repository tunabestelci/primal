using System.Collections.Generic;
using System.IO;
using System.Text;
using Primal.Gameplay;
using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>
    /// Olum fizigi + kasaplik testi. Menu: Primal/Kasaplik/Test. Play modunda durum makinesi calisir,
    /// sonuc Captures/agents/carcass2/test.log ve PNG'ler. Domain reload'a dayanir (SessionState).
    /// </summary>
    public static class PrimalCarcassTest
    {
        const string Dir = "D:/unity oyun/primal/Captures/agents/carcass2/";
        static readonly string[] Species = { "Mammoth", "Megaloceros", "Compsognathus" };
        static int step;
        static double t0, tStep;
        static readonly List<PrimalPrey> preys = new List<PrimalPrey>();
        static readonly List<Vector3> startPos = new List<Vector3>();
        static float[] maxUp, maxSpeed;
        static StringBuilder log = new StringBuilder();
        static bool hooked;
        static PrimalCarcass mammothCarcass;
        static int cutIndex;

        [MenuItem("Primal/Kasaplik/Test")]
        public static void Begin()
        {
            SessionState.SetInt("carcassTest", 1);
            Directory.CreateDirectory(Dir);
            File.WriteAllText(Dir + "test.log", "basladi\n");
            if (!EditorApplication.isPlaying) EditorApplication.isPlaying = true;
            else Hook();
        }

        [InitializeOnLoadMethod]
        static void OnLoad()
        {
            if (SessionState.GetInt("carcassTest", 0) == 1) EditorApplication.delayCall += Hook;
            else if (File.Exists(Dir + "RUN") && !EditorApplication.isPlayingOrWillChangePlaymode)
            {
                File.Delete(Dir + "RUN");
                EditorApplication.delayCall += Begin;
            }
        }

        static void Hook()
        {
            if (hooked) return;
            hooked = true; step = 0; t0 = EditorApplication.timeSinceStartup; tStep = t0;
            EditorApplication.update += Tick;
        }

        static void Save() { File.WriteAllText(Dir + "test.log", log.ToString()); }
        static void L(string s) { log.AppendLine(s); Save(); }

        static void Done()
        {
            SessionState.SetInt("carcassTest", 0);
            EditorApplication.update -= Tick;
            hooked = false;
            L("BITTI");
            foreach (var g in GameObject.FindObjectsOfType<GameObject>()) if (g.name.StartsWith("TEST_")) Object.Destroy(g);
            EditorApplication.isPlaying = false;
        }

        static void Shot(string name, Vector3 focus, Vector3 dir, float dist)
        {
            var go = new GameObject("TESTCAM");
            var cam = go.AddComponent<Camera>();
            cam.fieldOfView = 45f; cam.nearClipPlane = 0.2f; cam.farClipPlane = 600f;
            cam.transform.position = focus + dir.normalized * dist + Vector3.up * dist * 0.25f;
            cam.transform.LookAt(focus);
            var rt = new RenderTexture(960, 540, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(960, 540, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 960, 540), 0, 0);
            tex.Apply();
            File.WriteAllBytes(Dir + name + ".png", tex.EncodeToPNG());
            RenderTexture.active = null;
            Object.Destroy(tex); Object.Destroy(rt); Object.Destroy(go);
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying) return;
            double now = EditorApplication.timeSinceStartup;
            try
            {
                switch (step)
                {
                    case 0:
                        if (PrimalPlayer.All.Count == 0 || now - t0 < 3) return;
                        var pl = PrimalPlayer.All[0];
                        PrimalPrey big = null, mid = null, small = null;
                        foreach (var q in PrimalPrey.All)
                        {
                            if (q == null || q.IsDead || q.Species == null) continue;
                            float w = q.Species.WeightKg;
                            if (big == null || w > big.Species.WeightKg) big = q;
                            if (mid == null || Mathf.Abs(w - 250f) < Mathf.Abs(mid.Species.WeightKg - 250f)) mid = q;
                            if (small == null || Mathf.Abs(w - 25f) < Mathf.Abs(small.Species.WeightKg - 25f)) small = q;
                        }
                        foreach (var q in new[] { big, mid, small })
                        {
                            if (q == null) continue;
                            preys.Add(q); startPos.Add(q.transform.position);
                            L("pick " + q.Species.name + " w=" + q.Species.WeightKg + " at " + q.transform.position);
                        }
                        maxUp = new float[preys.Count]; maxSpeed = new float[preys.Count];
                        L("spawned " + preys.Count + " player=" + pl.transform.position);
                        step = 1; tStep = now;
                        break;
                    case 1:
                        if (now - tStep < 1.0) return;
                        for (int i = 0; i < preys.Count; i++)
                        {
                            var pr = preys[i];
                            var hit = new HitInfo
                            {
                                Damage = 99999f, Point = pr.transform.position + Vector3.up * 1.5f,
                                Direction = (pr.transform.position - PrimalPlayer.All[0].transform.position).normalized,
                                Impulse = 14f, Attacker = PrimalPlayer.All[0].transform
                            };
                            pr.TakeHit(hit);
                        }
                        L("killed");
                        step = 2; tStep = now;
                        break;
                    case 2:
                        {
                            double t = now - tStep;
                            for (int i = 0; i < preys.Count; i++)
                            {
                                var rb = preys[i].GetComponentInChildren<Rigidbody>();
                                if (rb == null) continue;
                                maxUp[i] = Mathf.Max(maxUp[i], rb.position.y - startPos[i].y);
                                maxSpeed[i] = Mathf.Max(maxSpeed[i], rb.linearVelocity.magnitude);
                            }
                            int shot = (int)(t * 1.0);
                            if (t > 1.5 && step == 2 && !shotA) { shotA = true; for (int i = 0; i < preys.Count; i++) Shot("fall_" + preys[i].Species.name + "_1", preys[i].transform.position, new Vector3(1, 0, 1), 12 + (i == 0 ? 8 : 0)); }
                            if (t > 7.0)
                            {
                                for (int i = 0; i < preys.Count; i++)
                                {
                                    var rb = preys[i].GetComponentInChildren<Rigidbody>();
                                    L(preys[i].Species.name + ": maxUp=" + maxUp[i].ToString("F2") + " maxSpeed=" + maxSpeed[i].ToString("F2") + " finalSpeed=" + (rb != null ? rb.linearVelocity.magnitude : -1).ToString("F3") + " sleeping=" + (rb != null && rb.IsSleeping()));
                                    Shot("fall_" + preys[i].Species.name + "_2", preys[i].transform.position, new Vector3(1, 0, 1), 12 + (i == 0 ? 8 : 0));
                                }
                                mammothCarcass = preys[0].GetComponent<PrimalCarcass>();
                                step = 3; tStep = now; cutIndex = 0;
                            }
                        }
                        break;
                    case 3:
                        {
                            if (now - tStep < 0.8) return;
                            tStep = now;
                            var cs = mammothCarcass;
                            if (cs == null) { L("mammoth carcass yok"); step = 9; return; }
                            var bu = PrimalButcher.Get(cs);
                            if (bu == null) { L("butcher null"); step = 9; return; }
                            if (cutIndex == 0)
                            {
                                var sb = new StringBuilder("regions: ");
                                foreach (var r in bu.Regions) sb.Append(r.Kind + "/" + r.Name + "=" + r.Mass.ToString("F0") + "kg(" + r.Tris + ") ");
                                L(sb.ToString() + " total=" + cs.WeightKg.ToString("F0"));
                            }
                            // hedef: sirayla bolgeler, sonra govde dilimleri
                            PrimalButcher.Region target = null;
                            foreach (var r in bu.Regions) if (!r.Cut && r.Kind != PrimalButcher.Kind.Torso) { target = r; break; }
                            if (target == null) foreach (var r in bu.Regions) if (!r.Cut) { target = r; break; }
                            if (target == null || cutIndex > 12) { step = 4; tStep = now; return; }
                            // nisan noktasi: bolgenin koku ya da govde merkezi
                            Vector3 aim = target.Root != null ? target.Root.position : cs.Center;
                            if (target.Root != null)
                            {
                                float fd = -1f;
                                foreach (var tt in target.Root.GetComponentsInChildren<Transform>())
                                { float dd = (tt.position - cs.Center).sqrMagnitude; if (dd > fd) { fd = dd; aim = tt.position; } }
                            }
                            // en yakin canli kose yakininda dene
                            bu.Aim(aim);
                            var got = bu.AimRegion;
                            L("cut#" + cutIndex + " aim=" + (got != null ? got.Kind + "/" + got.Name : "null") + " wanted=" + target.Name + " kg=" + bu.AimMass.ToString("F0"));
                            if (got == null) { step = 9; return; }
                            var sw = System.Diagnostics.Stopwatch.StartNew();
                            var made = bu.Cut(got, aim);
                            sw.Stop();
                            var sb2 = new StringBuilder("  -> " + made.Count + " parca (" + sw.ElapsedMilliseconds + " ms): ");
                            foreach (var m in made)
                            {
                                var rb = m.GetComponent<Rigidbody>();
                                sb2.Append(m.DisplayName + " " + m.WeightKg.ToString("F0") + "kg v=" + m.Value + " rb=" + (rb != null ? rb.mass.ToString("F0") : "-") + "; ");
                            }
                            L(sb2.ToString() + " kalan=" + (cs != null ? cs.WeightKg.ToString("F0") : "yok"));
                            Shot("cut_" + cutIndex, cs != null ? cs.Center : aim, new Vector3(1, 0, 1), 14);
                            cutIndex++;
                        }
                        break;
                    case 4:
                        if (now - tStep < 2.5) return;
                        foreach (var c in PrimalCarcass.All)
                        {
                            var rb = c.GetComponent<Rigidbody>();
                            if (c.IsChunk) L("parca " + c.DisplayName + " " + c.WeightKg.ToString("F0") + "kg y=" + c.transform.position.y.ToString("F2") + " sleeping=" + (rb != null && rb.IsSleeping()));
                        }
                        step = 9;
                        break;
                    default:
                        Done();
                        break;
                }
            }
            catch (System.Exception e) { L("HATA " + e); Done(); }
        }
        static bool shotA;
    }
}
