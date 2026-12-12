using System.Collections.Generic;
using System.Text;
using Primal.Gameplay;
using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>Test / measurement helpers for agent "bugs" (round12). Called from execute_code; no menu, no side effects.</summary>
    public static class PrimalBugsProbe
    {
        static Transform AdaChild(string n)
        {
            var ada = GameObject.Find("== ADA (uretilmis) ==");
            return ada != null ? ada.transform.Find(n) : null;
        }

        static string Group(Collider c)
        {
            var t = c.transform;
            while (t != null && t.parent != null && t.parent.name != "== ADA (uretilmis) ==") t = t.parent;
            return t != null ? t.name : "?";
        }

        /// <summary>
        /// Animals whose body overlaps a rock / ice / landmark collider (physics, independent of the steering grid).
        /// Body = 3 spheres along the heading at mid body height.
        /// </summary>
        public static string Penetration(out int rocks, out int ice, out int trees, out int alive)
        {
            rocks = ice = trees = alive = 0;
            var sb = new StringBuilder();
            var hits = new Collider[16];
            foreach (var p in PrimalPrey.All)
            {
                if (p == null || p.IsDead) continue;
                alive++;
                var smr = p.GetComponentInChildren<SkinnedMeshRenderer>();
                if (smr == null) continue;
                var b = smr.bounds;
                Vector3 f = p.transform.forward; f.y = 0f; f.Normalize();
                Vector3 r = Vector3.Cross(Vector3.up, f);
                float ex = Mathf.Abs(Vector3.Dot(b.extents, new Vector3(Mathf.Abs(f.x), 0, Mathf.Abs(f.z))));
                float wid = Mathf.Abs(b.extents.x * Mathf.Abs(r.x)) + Mathf.Abs(b.extents.z * Mathf.Abs(r.z));
                float rad = Mathf.Max(0.12f, Mathf.Min(wid, ex) * 0.45f);
                Vector3 c = new Vector3(b.center.x, p.transform.position.y + Mathf.Max(rad + 0.15f, b.extents.y * 0.8f), b.center.z);
                bool hr = false, hi = false, ht = false;
                for (int k = -1; k <= 1; k++)
                {
                    Vector3 q = c + f * (k * Mathf.Max(0f, ex - rad) * 0.8f);
                    int n = Physics.OverlapSphereNonAlloc(q, rad, hits, PrimalLayers.ObstacleMask, QueryTriggerInteraction.Ignore);
                    for (int i = 0; i < n; i++)
                    {
                        if (hits[i].attachedRigidbody != null) continue;
                        string g = Group(hits[i]);
                        if (g == "Kayalar" || g == "Simgeler" || g == "Magara") hr = true;
                        else if (g == "Buz") hi = true;
                        else if (g == "Agaclar") ht = true;
                    }
                }
                if (hr) { rocks++; if (rocks <= 6) sb.Append(p.name + "@" + p.transform.position.ToString("F0") + " " + p.StateName + "; "); }
                if (hi) ice++;
                if (ht) trees++;
            }
            return sb.ToString();
        }

        public static void Render(string file, Vector3 camPos, Vector3 look, int w, int h, float fov)
        {
            var rt = new RenderTexture(w, h, 24) { antiAliasing = 4 };
            var go = new GameObject("__bugs_cam");
            var cam = go.AddComponent<Camera>();
            cam.targetTexture = rt; cam.fieldOfView = fov; cam.nearClipPlane = 0.05f; cam.farClipPlane = 1500f;
            cam.transform.position = camPos; cam.transform.LookAt(look);
            cam.Render();
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply(); RenderTexture.active = null;
            System.IO.File.WriteAllBytes("D:/unity oyun/primal/Captures/agents/bugs/" + file + ".png", tex.EncodeToPNG());
            Object.DestroyImmediate(go); rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(tex);
        }

        public static float Ground(float x, float z)
        {
            RaycastHit hit;
            return Physics.Raycast(new Vector3(x, 500f, z), Vector3.down, out hit, 1000f, PrimalLayers.GroundMask) ? hit.point.y : 0f;
        }

        public static readonly string[] Ids = { "Ankylosaurus", "CaveBear", "Compsognathus", "DireWolf", "Entelodon", "Gastornis", "Glyptodon", "Hipparion", "Mammoth", "Megaloceros", "Megatherium", "Parasaurolophus", "Protoceratops", "Smilodon", "Stegosaurus", "TRex", "Triceratops", "Velociraptor", "WoollyRhino" };

        static GameObject Studio()
        {
            var root = GameObject.Find("__bugs_studio");
            if (root != null) Object.DestroyImmediate(root);
            root = new GameObject("__bugs_studio");
            root.transform.position = new Vector3(0, -500, 0);
            var pl = GameObject.CreatePrimitive(PrimitiveType.Plane);
            pl.transform.SetParent(root.transform, false);
            pl.transform.localScale = Vector3.one * 25f;
            pl.layer = PrimalLayers.Ground;
            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(0.55f, 0.52f, 0.45f) };
            pl.GetComponent<Renderer>().sharedMaterial = mat;
            return root;
        }

        public static void ClearStudio() { var r = GameObject.Find("__bugs_studio"); if (r != null) Object.DestroyImmediate(r); }

        /// <summary>
        /// Death test on a ground plane (edit mode, script physics): each species grazes (head low), dies, 5 s of physics.
        /// Reports joint-less bodies, max distance change Head<->Spine / Head<->Neck1 (stretch) and max joint anchor gap.
        /// </summary>
        public static string DeathTest(bool render)
        {
            var root = Studio();
            var sb = new StringBuilder();
            var old = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
            try
            {
                for (int s = 0; s < Ids.Length; s++)
                {
                    var pf = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Creatures/" + Ids[s] + ".prefab");
                    var go = (GameObject)Object.Instantiate(pf, root.transform);
                    go.name = "__dead_" + Ids[s];
                    go.transform.localPosition = new Vector3((s % 5) * 14f - 28f, 0f, (s / 5) * 14f - 20f);
                    var rig = go.GetComponent<PrimalCreatureRig>();
                    int loose0 = 0;
                    foreach (var rb in go.GetComponentsInChildren<Rigidbody>())
                        if (rb.GetComponent<Joint>() == null && rb.name != "Hips") loose0++;
                    rig.EditorInit();
                    int loose1 = 0;
                    foreach (var rb in go.GetComponentsInChildren<Rigidbody>())
                        if (rb.GetComponent<Joint>() == null && rb.name != "Hips") loose1++;
                    rig.Pose = PrimalCreatureRig.HeadPose.Graze;
                    for (int f = 0; f < 120; f++) rig.EditorStep(0.02f);
                    Physics.SyncTransforms();
                    Transform head = rig.HeadBone, hips = rig.HipsBone;
                    Transform spine = FindDeep(go.transform, "Spine");
                    float d0 = head != null && spine != null ? Vector3.Distance(head.position, spine.position) : 0f;
                    Transform n1r = FindDeep(go.transform, "Neck1"); float hn0 = n1r != null && head != null ? Vector3.Distance(head.position, n1r.position) : 0f;
                    rig.GoRagdoll(go.transform.forward * 2f, go.transform.right);
                    PrimalBodyFall.FixLooseBodies(go);
                    var joints = go.GetComponentsInChildren<CharacterJoint>();
                    float maxGap = 0f, maxDd = 0f;
                    for (int f = 0; f < 250; f++)
                    {
                        Physics.Simulate(0.02f);
                        foreach (var j in joints)
                        {
                            if (j.connectedBody == null) continue;
                            Vector3 a = j.transform.TransformPoint(j.anchor), b = j.connectedBody.transform.TransformPoint(j.connectedAnchor);
                            maxGap = Mathf.Max(maxGap, Vector3.Distance(a, b));
                        }
                        if (head != null && spine != null) maxDd = Mathf.Max(maxDd, Mathf.Abs(Vector3.Distance(head.position, spine.position) - d0));
                    }
                    if (render && (Ids[s] == "WoollyRhino" || Ids[s] == "Mammoth") && head != null && spine != null)
                    {
                        Vector3 mid = Vector3.Lerp(head.position, spine.position, 0.35f);
                        Vector3 axis = head.position - spine.position; axis.y = 0f;
                        Vector3 side = Vector3.Cross(Vector3.up, axis.normalized);
                        Render("death_head_" + Ids[s], mid + side * (d0 * 2.2f + 0.6f) + Vector3.up * (d0 * 0.5f), mid, 800, 500, 40f);
                        Transform n1 = FindDeep(go.transform, "Neck1");
                        sb.Append("[" + Ids[s] + " head-neck1 rest " + hn0.ToString("F2") + " dead " + (n1 != null ? Vector3.Distance(head.position, n1.position).ToString("F2") : "-")
                                  + " headY-spineY " + (head.position.y - spine.position.y).ToString("F2") + "] ");
                    }
                    sb.AppendLine(Ids[s] + ": looseBodies prefab=" + loose0 + " afterInit=" + loose1 + " headSpine d0=" + d0.ToString("F2") + " maxChange=" + maxDd.ToString("F2")
                                  + " maxJointGap=" + maxGap.ToString("F3") + " headY=" + (head != null ? (head.position.y + 500f).ToString("F2") : "-"));
                }
            }
            finally { Physics.simulationMode = old; }
            if (render)
            {
                Vector3 c = root.transform.position;
                Render("death_after_studio", c + new Vector3(0f, 30f, -52f), c + new Vector3(0f, 0f, -2f), 1600, 900, 40f);
            }
            return sb.ToString();
        }

        /// <summary>Graze pose on a ground plane per species: lowest head/muzzle point vs ground (negative = in the ground).</summary>
        public static string GrazeTest()
        {
            var root = Studio();
            var sb = new StringBuilder();
            for (int s = 0; s < Ids.Length; s++)
            {
                var pf = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Creatures/" + Ids[s] + ".prefab");
                var go = (GameObject)Object.Instantiate(pf, root.transform);
                go.transform.localPosition = new Vector3(s * 12f - 110f, 0f, 0f);
                var rig = go.GetComponent<PrimalCreatureRig>();
                rig.EditorInit();
                var smr = go.GetComponentInChildren<SkinnedMeshRenderer>();
                var m = new Mesh();
                string row = Ids[s] + ":";
                foreach (var pose in new[] { PrimalCreatureRig.HeadPose.Graze, PrimalCreatureRig.HeadPose.Drink, PrimalCreatureRig.HeadPose.Neutral })
                {
                    rig.Pose = pose;
                    for (int f = 0; f < 150; f++) rig.EditorStep(0.02f);
                    smr.BakeMesh(m);
                    var v = m.vertices;
                    float minY = float.MaxValue;
                    var w = smr.sharedMesh.boneWeights;
                    var bones = smr.bones;
                    for (int i = 0; i < v.Length; i++)
                    {
                        var bn = bones[w[i].boneIndex0].name;
                        if (bn != "Head" && bn != "Jaw") continue;
                        minY = Mathf.Min(minY, smr.transform.TransformPoint(v[i]).y);
                    }
                    row += " " + pose + " headMin=" + (minY + 500f).ToString("F3") + " clr=" + rig.MuzzleClearance.ToString("F3");
                }
                sb.AppendLine(row);
            }
            Object.DestroyImmediate(GameObject.Find("__bugs_studio"));
            return sb.ToString();
        }

        static object PF(object o, string f)
        {
            var fi = o.GetType().GetField(f, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
            return fi != null ? fi.GetValue(o) : null;
        }

        /// <summary>One-line state dump of an animal (herd phase, target, predecessor, obstacle/slope at target).</summary>
        public static string Describe(PrimalPrey p)
        {
            var sb = new StringBuilder();
            Vector3 pos = p.transform.position;
            Vector3 wt = (Vector3)PF(p, "walkTarget");
            sb.Append(p.name + " " + p.StateName + " pos" + pos.ToString("F1") + " tgt" + wt.ToString("F1") + " d=" + new Vector2(wt.x - pos.x, wt.z - pos.z).magnitude.ToString("F1"));
            sb.Append(" pace=" + PF(p, "travelPace") + " lod" + p.LodTier);
            var h = p.Herd;
            if (h != null)
            {
                sb.Append(" herd=" + h.Now + " lead=" + (h.Leader == p) + " route" + h.RouteIdx + "/" + h.Route.Count);
                if (h.Leader != null) sb.Append(" leaderAt" + h.Leader.transform.position.ToString("F0") + " " + h.Leader.StateName);
                var pred = h.Predecessor(p);
                if (pred != null) sb.Append(" pred=" + pred.name + "@" + pred.transform.position.ToString("F1") + " " + pred.StateName);
            }
            float g = Ground(wt.x, wt.z);
            sb.Append(" tgtGround=" + g.ToString("F1") + " insideTgt=" + PrimalObstacleSteer.Inside(new Vector3(wt.x, g, wt.z), 0.5f)
                      + " water=" + PrimalEcology.WaterDepth(new Vector3(wt.x, g, wt.z)).ToString("F2"));
            return sb.ToString();
        }

        static Transform FindDeep(Transform t, string n)
        {
            if (t.name == n) return t;
            foreach (Transform c in t) { var r = FindDeep(c, n); if (r != null) return r; }
            return null;
        }
    }
}
