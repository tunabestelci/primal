using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Big static obstacles (rocks, ice blocks / spires, landmark and big trees, altar ...) as a cached XZ disc grid,
    /// built once from the scene colliders on first use. Cheap enough for ~130 animals every frame (no physics queries):
    ///  - Steer   : look-ahead along the desired heading; if a disc blocks it, turn to the tangent that clears it
    ///              (side is committed for a while so the animal does not flip back and forth).
    ///  - PushOut : last resort hard collision. The animal body is a flat capsule (head..rump segment + half width);
    ///              it is pushed out of every disc it overlaps (low rocks the animal can step over are ignored).
    ///  - TargetOk: walk targets / pasture / spawn points never inside a rock, never across steep ground or cliffs.
    ///  - Stuck   : net-progress watchdog per animal. Moving for a while but going nowhere (circling, pushing a wall,
    ///              unreachable waypoint) -> true once, the AI re-picks a reachable target.
    /// Owner: agent "bugs". Hooks in PrimalPrey.Move / PickWalkTarget, PrimalHerd.PlanMove, PrimalHuntGame.SpawnOne.
    /// </summary>
    public static class PrimalObstacleSteer
    {
        /// <summary>A/B switch for steering, push-out and target checks (tests).</summary>
        public static bool Enabled = true;
        /// <summary>A/B switch for the stuck watchdog (tests).</summary>
        public static bool StuckEnabled = true;
        /// <summary>Statistics (tests / debug).</summary>
        public static int PushCount, SteerCount, StuckCount, RejectCount;

        public const byte KindHard = 0, KindTree = 1;

        struct Disc { public float X, Z, R, Top, Base; public byte Kind; }

        static Disc[] discs = new Disc[0];
        static int[] cellStart, cellItems, stamp;
        static int curStamp;
        static float ox, oz;
        static int nx, nz;
        const float Cell = 8f;
        static bool built;
        static int builtScene = -1;
        static float maxR;

        public static int DiscCount { get { Ensure(); return discs.Length; } }

        // ================================================================ build

        static void Ensure()
        {
            var sc = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            int h = sc.GetHashCode(); // SceneHandle->int dolayli donusumu Unity 6.5'te kaldirildi
            if (built && h == builtScene) return;
            Build();
            builtScene = h;
        }

        /// <summary>Forces a rebuild (after editing rocks / spires in the scene).</summary>
        public static void Rebuild() { built = false; Ensure(); }

        static readonly Dictionary<Mesh, Vector3[]> meshPts = new Dictionary<Mesh, Vector3[]>();

        static Vector3[] SamplePoints(Mesh m)
        {
            Vector3[] r;
            if (meshPts.TryGetValue(m, out r)) return r;
            if (!m.isReadable) { var b = m.bounds; r = BoxCorners(b.center, b.extents); meshPts[m] = r; return r; }
            var v = m.vertices;
            int step = Mathf.Max(1, v.Length / 500);
            r = new Vector3[(v.Length + step - 1) / step];
            for (int i = 0, k = 0; i < v.Length && k < r.Length; i += step, k++) r[k] = v[i];
            meshPts[m] = r;
            return r;
        }

        static Vector3[] BoxCorners(Vector3 c, Vector3 e)
        {
            var r = new Vector3[8];
            for (int i = 0; i < 8; i++) r[i] = c + new Vector3((i & 1) != 0 ? e.x : -e.x, (i & 2) != 0 ? e.y : -e.y, (i & 4) != 0 ? e.z : -e.z);
            return r;
        }

        static bool Excluded(Collider c)
        {
            if (c.isTrigger || !c.enabled) return true;
            if (((1 << c.gameObject.layer) & PrimalLayers.ObstacleMask) == 0) return true;
            if (c.attachedRigidbody != null) return true;                       // spears, meat, carcass parts ...
            if (c.GetComponentInParent<PrimalPrey>() != null || c.GetComponentInParent<PrimalPlayer>() != null) return true;
            var b = c.bounds;
            if (b.size.y < 0.35f) return true;
            if (Mathf.Max(b.size.x, b.size.z) > 45f) return true;                // cave shell etc.: walkable inside
            return false;
        }

        static void Build()
        {
            built = true;
            var list = new List<Disc>(8000);
            var cols = Object.FindObjectsByType<Collider>(FindObjectsSortMode.None);
            var band = new List<Vector2>(512);
            foreach (var c in cols)
            {
                if (c == null || Excluded(c)) continue;
                var b = c.bounds;
                float gy = b.min.y;
                RaycastHit hit;
                if (Physics.Raycast(new Vector3(b.center.x, b.max.y + 2f, b.center.z), Vector3.down, out hit, b.size.y + 40f, PrimalLayers.GroundMask, QueryTriggerInteraction.Ignore))
                    gy = Mathf.Max(b.min.y, hit.point.y);
                if (b.max.y < gy + 0.3f) continue;                                // buried

                var cap = c as CapsuleCollider;
                if (cap != null && cap.direction == 1)
                {
                    var t = c.transform;
                    Vector3 ls = t.lossyScale;
                    float r = cap.radius * Mathf.Max(Mathf.Abs(ls.x), Mathf.Abs(ls.z));
                    Vector3 cw = t.TransformPoint(cap.center);
                    // tree trunk collider: tree kind (big animals crush / brush thin ones); ice spire capsule: hard
                    bool tree = c.name.IndexOf("Serak") < 0 && c.name.IndexOf("Buz") < 0;
                    if (r < (tree ? 0.12f : 0.05f)) continue;
                    list.Add(new Disc { X = cw.x, Z = cw.z, R = r, Top = b.max.y, Base = gy, Kind = tree && r < 0.9f ? KindTree : KindHard });
                    if (!tree)
                    {
                        // leaning spire: extra discs where the capsule axis crosses body heights (footprint is offset from centre)
                        Vector3 ax = t.up * Mathf.Max(0f, cap.height * 0.5f * Mathf.Abs(ls.y) - r);
                        for (float yy = gy + 0.4f; yy < gy + 3.2f; yy += 0.9f)
                        {
                            if (Mathf.Abs(ax.y) < 1e-3f) break;
                            float k = Mathf.Clamp((yy - cw.y) / ax.y, -1f, 1f);
                            Vector3 q = cw + ax * k;
                            if ((new Vector2(q.x - cw.x, q.z - cw.z)).sqrMagnitude > r * r * 0.04f)
                                list.Add(new Disc { X = q.x, Z = q.z, R = r * 1.05f, Top = b.max.y, Base = gy, Kind = KindHard });
                        }
                    }
                    continue;
                }
                var sph = c as SphereCollider;
                if (sph != null)
                {
                    Vector3 cw = c.transform.TransformPoint(sph.center);
                    float r = sph.radius * Mathf.Max(Mathf.Abs(c.transform.lossyScale.x), Mathf.Abs(c.transform.lossyScale.z));
                    float y0 = gy + 0.25f;
                    if (cw.y + r < y0) continue;
                    float dy = Mathf.Max(0f, y0 - cw.y);
                    float rr = Mathf.Sqrt(Mathf.Max(0f, r * r - dy * dy));
                    if (rr > 0.15f) list.Add(new Disc { X = cw.x, Z = cw.z, R = rr, Top = b.max.y, Base = gy, Kind = KindHard });
                    continue;
                }
                // mesh / box / other: footprint from points in the body band (ground .. ground + 2.4 m)
                Vector3[] pts;
                var mc = c as MeshCollider;
                var bx = c as BoxCollider;
                if (mc != null && mc.sharedMesh != null) pts = SamplePoints(mc.sharedMesh);
                else if (bx != null) pts = BoxCorners(bx.center, bx.size * 0.5f);
                else
                {
                    pts = BoxCorners(c.transform.InverseTransformPoint(b.center), c.transform.InverseTransformVector(b.extents));
                }
                var tr = c.transform.localToWorldMatrix;
                band.Clear();
                float hiY = gy + Mathf.Max(2.4f, (b.max.y - gy) * 0.35f), loY = gy - 0.2f;
                for (int pass = 0; pass < 2 && band.Count < 6; pass++)
                {
                    band.Clear();
                    for (int i = 0; i < pts.Length; i++)
                    {
                        Vector3 w = tr.MultiplyPoint3x4(pts[i]);
                        if (w.y < loY || (pass == 0 && w.y > hiY)) continue;
                        band.Add(new Vector2(w.x, w.z));
                    }
                }
                if (bx != null && band.Count < 6)
                {
                    band.Clear();
                    for (int i = 0; i < pts.Length; i++) { Vector3 w = tr.MultiplyPoint3x4(pts[i]); band.Add(new Vector2(w.x, w.z)); }
                }
                if (band.Count < 3) continue;
                AddFootprint(list, band, b.max.y, gy, bx != null ? 1f : 0.93f);
            }
            discs = list.ToArray();
            BuildGrid();
            Debug.Log("[Primal] Obstacle grid: " + discs.Length + " discs from " + cols.Length + " colliders, " + nx + "x" + nz + " cells");
        }

        /// <summary>PCA footprint: round -> one disc, long -> a row of discs along the major axis.</summary>
        static void AddFootprint(List<Disc> list, List<Vector2> pts, float top, float gy, float shrink)
        {
            Vector2 c = Vector2.zero;
            foreach (var p in pts) c += p;
            c /= pts.Count;
            float sxx = 0f, szz = 0f, sxz = 0f;
            foreach (var p in pts) { Vector2 d = p - c; sxx += d.x * d.x; szz += d.y * d.y; sxz += d.x * d.y; }
            float ang = 0.5f * Mathf.Atan2(2f * sxz, sxx - szz);
            Vector2 u = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)), v = new Vector2(-u.y, u.x);
            float u0 = float.MaxValue, u1 = float.MinValue, v0 = float.MaxValue, v1 = float.MinValue;
            foreach (var p in pts)
            {
                Vector2 d = p - c;
                float a = Vector2.Dot(d, u), b = Vector2.Dot(d, v);
                u0 = Mathf.Min(u0, a); u1 = Mathf.Max(u1, a); v0 = Mathf.Min(v0, b); v1 = Mathf.Max(v1, b);
            }
            float L = u1 - u0, W = Mathf.Max(0.2f, v1 - v0);
            if (Mathf.Max(L, W) < 0.5f) return;
            int n = L <= W * 1.45f ? 1 : Mathf.Min(8, Mathf.CeilToInt(L / W));
            var cs = new Vector2[n];
            float vm = (v0 + v1) * 0.5f;
            for (int i = 0; i < n; i++)
            {
                float t = n == 1 ? (u0 + u1) * 0.5f : Mathf.Lerp(u0 + W * 0.5f, u1 - W * 0.5f, i / (float)(n - 1));
                cs[i] = c + u * t + v * vm;
            }
            var rs = new float[n];
            foreach (var p in pts)
            {
                int bi = 0; float bd = float.MaxValue;
                for (int i = 0; i < n; i++) { float d = (p - cs[i]).sqrMagnitude; if (d < bd) { bd = d; bi = i; } }
                rs[bi] = Mathf.Max(rs[bi], Mathf.Sqrt(bd));
            }
            for (int i = 0; i < n; i++)
            {
                float r = Mathf.Max(rs[i], W * 0.35f) * shrink;
                if (r < 0.25f) continue;
                list.Add(new Disc { X = cs[i].x, Z = cs[i].y, R = r, Top = top, Base = gy, Kind = KindHard });
            }
        }

        static void BuildGrid()
        {
            maxR = 0f;
            if (discs.Length == 0) { nx = nz = 1; ox = oz = 0f; cellStart = new int[2]; cellItems = new int[0]; stamp = new int[0]; return; }
            float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
            foreach (var d in discs)
            {
                x0 = Mathf.Min(x0, d.X - d.R); z0 = Mathf.Min(z0, d.Z - d.R);
                x1 = Mathf.Max(x1, d.X + d.R); z1 = Mathf.Max(z1, d.Z + d.R);
                maxR = Mathf.Max(maxR, d.R);
            }
            ox = x0 - Cell; oz = z0 - Cell;
            nx = Mathf.Max(1, Mathf.CeilToInt((x1 - ox) / Cell) + 2);
            nz = Mathf.Max(1, Mathf.CeilToInt((z1 - oz) / Cell) + 2);
            var counts = new int[nx * nz + 1];
            for (int pass = 0; pass < 2; pass++)
            {
                if (pass == 1)
                {
                    int s = 0;
                    for (int i = 0; i < counts.Length; i++) { int k = counts[i]; counts[i] = s; s += k; }
                    cellStart = (int[])counts.Clone();
                    cellItems = new int[s];
                }
                for (int i = 0; i < discs.Length; i++)
                {
                    var d = discs[i];
                    int cx0 = CX(d.X - d.R), cx1 = CX(d.X + d.R), cz0 = CZ(d.Z - d.R), cz1 = CZ(d.Z + d.R);
                    for (int z = cz0; z <= cz1; z++)
                        for (int x = cx0; x <= cx1; x++)
                        {
                            int ci = z * nx + x;
                            if (pass == 0) counts[ci]++;
                            else cellItems[counts[ci]++] = i;
                        }
                }
            }
            // cellStart[i] .. cellStart[i+1]
            stamp = new int[discs.Length];
        }

        static int CX(float x) { return Mathf.Clamp((int)((x - ox) / Cell), 0, nx - 1); }
        static int CZ(float z) { return Mathf.Clamp((int)((z - oz) / Cell), 0, nz - 1); }

        static readonly List<int> found = new List<int>(64);

        /// <summary>Discs whose AABB touches the rectangle (deduplicated).</summary>
        static List<int> Query(float x0, float z0, float x1, float z1)
        {
            found.Clear();
            if (discs.Length == 0) return found;
            if (++curStamp == int.MaxValue) { curStamp = 1; System.Array.Clear(stamp, 0, stamp.Length); }
            int cx0 = CX(x0), cx1 = CX(x1), cz0 = CZ(z0), cz1 = CZ(z1);
            for (int z = cz0; z <= cz1; z++)
                for (int x = cx0; x <= cx1; x++)
                {
                    int ci = z * nx + x;
                    for (int k = cellStart[ci], e = cellStart[ci + 1]; k < e; k++)
                    {
                        int di = cellItems[k];
                        if (stamp[di] == curStamp) continue;
                        stamp[di] = curStamp;
                        found.Add(di);
                    }
                }
            return found;
        }

        // ================================================================ per animal

        class Agent
        {
            public float HalfW = 0.4f, Front = 0.8f, Back = 0.8f, Height = 1f, StepH = 0.3f;
            public bool Big;
            public int Side;            // committed avoidance side (+1 left / -1 right), 0 none
            public float SideUntil;
            // stuck watchdog
            public Vector3 Anchor; public float AnchorT = -1f, Path, ActiveT, Commanded;
            public int StuckHits;
            public float StuckHitT;
            public Vector3 Last;
            public float NextStuckOk;
        }

        static readonly Dictionary<PrimalPrey, Agent> agents = new Dictionary<PrimalPrey, Agent>();

        static Agent Get(PrimalPrey p)
        {
            Agent a;
            if (agents.TryGetValue(p, out a)) return a;
            a = new Agent();
            float sc = Mathf.Max(0.05f, p.transform.localScale.y);
            var smr = p.GetComponentInChildren<SkinnedMeshRenderer>();
            if (smr != null && smr.sharedMesh != null)
            {
                var mb = smr.sharedMesh.bounds;
                float xa = float.MaxValue, xb = float.MinValue, za = float.MaxValue, zb = float.MinValue, yb = float.MinValue;
                var rel = p.transform.worldToLocalMatrix * smr.transform.localToWorldMatrix;
                foreach (var q in BoxCorners(mb.center, mb.extents))
                {
                    Vector3 l = rel.MultiplyPoint3x4(q);
                    xa = Mathf.Min(xa, l.x); xb = Mathf.Max(xb, l.x); za = Mathf.Min(za, l.z); zb = Mathf.Max(zb, l.z); yb = Mathf.Max(yb, l.y);
                }
                // local units are unscaled only if the SMR is under the root: rel already includes the root scale? no:
                // worldToLocal removes the root scale, so multiply back.
                a.HalfW = Mathf.Max(0.12f, (xb - xa) * 0.5f * sc * 0.72f);
                a.Front = Mathf.Max(a.HalfW, zb * sc * 0.88f);
                a.Back = Mathf.Max(a.HalfW, -za * sc * 0.8f);
                a.Height = Mathf.Max(0.3f, yb * sc);
            }
            else
            {
                float r = p.BodyRadius;
                a.HalfW = r * 0.4f; a.Front = r; a.Back = r; a.Height = r;
            }
            a.StepH = Mathf.Clamp(a.Height * 0.22f, 0.15f, 0.9f);
            a.Big = a.HalfW > 1.1f;
            agents[p] = a;
            if (agents.Count > 600) Prune();
            return a;
        }

        static readonly List<PrimalPrey> dead = new List<PrimalPrey>();
        static void Prune()
        {
            dead.Clear();
            foreach (var k in agents.Keys) if (k == null || k.IsDead) dead.Add(k);
            foreach (var k in dead) agents.Remove(k);
        }

        static bool Ignore(ref Disc d, Agent a, float footY)
        {
            if (d.Top < footY + a.StepH) return true;                     // low rock: steps over
            if (d.Base > footY + a.Height) return true;                   // overhang above the body
            if (d.Kind == KindTree && (a.Big || a.HalfW > d.R * 3.5f)) return true;   // big animal crushes / brushes thin trunks
            return false;
        }

        // ================================================================ queries

        /// <summary>Is the point inside a hard obstacle footprint (plus margin)?</summary>
        public static bool Inside(Vector3 p, float margin)
        {
            if (!Enabled) return false;
            Ensure();
            float q = margin + maxR;
            var l = Query(p.x - q, p.z - q, p.x + q, p.z + q);
            for (int i = 0; i < l.Count; i++)
            {
                var d = discs[l[i]];
                if (d.Kind == KindTree && margin < 1f) continue;
                if (d.Top < p.y + 0.4f) continue;
                float dx = p.x - d.X, dz = p.z - d.Z, rr = d.R + margin;
                if (dx * dx + dz * dz < rr * rr) return true;
            }
            return false;
        }

        /// <summary>
        /// Walk target / pasture check: target not in a rock, ground there not steep, and the straight path is
        /// walkable (no cliff / steep step / big obstacle in the way). Rejections are counted in RejectCount.
        /// </summary>
        public static bool TargetOk(Vector3 from, Vector3 to, float bodyR)
        {
            if (!Enabled) return true;
            Ensure();
            float h; Vector3 n;
            if (Inside(new Vector3(to.x, from.y, to.z), Mathf.Clamp(bodyR * 0.6f, 0.4f, 3f))) { RejectCount++; return false; }
            Vector3 d = to - from; d.y = 0f;
            float len = d.magnitude;
            int steps = Mathf.Clamp(Mathf.CeilToInt(len / 2.5f), 1, 24);
            float py = from.y;
            for (int i = 1; i <= steps; i++)
            {
                Vector3 q = from + d * (i / (float)steps);
                q.y = py + 30f;
                if (!PrimalWorld.GroundHeight(q, out h, out n)) { RejectCount++; return false; }
                float seg = len / steps;
                // steeper than ~38 deg on the way (cliff, mesa wall, crater rim) or at the target
                if (n.y < 0.78f || Mathf.Abs(h - py) > seg * 0.8f + 0.25f) { RejectCount++; return false; }
                py = h;
            }
            return true;
        }

        /// <summary>
        /// Obstacle avoidance. Returns the (possibly turned) heading. Cheap: one grid query + disc tests.
        /// </summary>
        public static Vector3 Steer(PrimalPrey p, Vector3 pos, Vector3 desired, float speed)
        {
            if (!Enabled || speed <= 0.01f) return desired;
            Ensure();
            if (discs.Length == 0) return desired;
            var a = Get(p);
            desired.y = 0f;
            if (desired.sqrMagnitude < 1e-6f) return desired;
            desired.Normalize();
            float look = Mathf.Clamp(1.2f + speed * 0.9f, 1.8f, 9f) + a.Front;
            float clr = a.HalfW + 0.25f;
            float hitT; int hi = FirstBlock(a, pos, desired, look, clr, out hitT);
            if (hi < 0) { if (Time.time > a.SideUntil) a.Side = 0; return desired; }
            SteerCount++;
            var d = discs[hi];
            Vector3 to = new Vector3(d.X - pos.x, 0f, d.Z - pos.z);
            float dist = to.magnitude;
            float need = d.R + clr;
            int side = a.Side;
            if (side == 0 || Time.time > a.SideUntil)
            {
                // pass on the side where the heading already points (less turning); cross.y > 0: disc on the right
                side = Vector3.Cross(desired, to).y > 0f ? 1 : -1;
            }
            Vector3 best = desired; float bestT = -1f; int bestSide = side;
            for (int k = 0; k < 2; k++)
            {
                int s = k == 0 ? side : -side;
                Vector3 dir;
                if (dist > need + 0.01f)
                {
                    float off = Mathf.Asin(Mathf.Clamp01(need / dist)) * Mathf.Rad2Deg + 6f;
                    dir = Quaternion.Euler(0f, -s * off, 0f) * (to / dist);
                }
                else
                {
                    // already touching: slide along the rim, slightly outward
                    Vector3 tang = Quaternion.Euler(0f, -s * 90f, 0f) * (to / Mathf.Max(dist, 1e-3f));
                    dir = (tang - to / Mathf.Max(dist, 1e-3f) * 0.35f).normalized;
                }
                float t2; int h2 = FirstBlock(a, pos, dir, look, clr, out t2);
                if (h2 < 0) { best = dir; bestSide = s; bestT = float.MaxValue; break; }
                if (t2 > bestT) { bestT = t2; best = dir; bestSide = s; }
            }
            a.Side = bestSide;
            a.SideUntil = Time.time + 1.5f;
            return best;
        }

        static int FirstBlock(Agent a, Vector3 pos, Vector3 dir, float look, float clr, out float tHit)
        {
            tHit = float.MaxValue;
            float q = clr + maxR;
            Vector3 e = pos + dir * look;
            var l = Query(Mathf.Min(pos.x, e.x) - q, Mathf.Min(pos.z, e.z) - q, Mathf.Max(pos.x, e.x) + q, Mathf.Max(pos.z, e.z) + q);
            int best = -1;
            for (int i = 0; i < l.Count; i++)
            {
                var d = discs[l[i]];
                if (Ignore(ref d, a, pos.y)) continue;
                float rx = d.X - pos.x, rz = d.Z - pos.z;
                float along = rx * dir.x + rz * dir.z;
                float need = d.R + clr;
                if (along < -need || along > look + need) continue;
                float px = rx - dir.x * along, pz = rz - dir.z * along;
                if (px * px + pz * pz >= need * need) continue;
                // behind us and we are moving away: ignore
                if (along < 0f) continue;
                if (along < tHit) { tHit = along; best = l[i]; }
            }
            return best;
        }

        /// <summary>
        /// Hard collision (last resort): pushes the body capsule out of overlapped obstacle discs.
        /// The push per call is limited (no teleport pops for animals that start deep inside).
        /// </summary>
        // ================================================================ drinking: wading for long-legged species
        // Muzzle shortfall (m, scale 1) at full neck reach on flat ground (edit-mode drink test, round12).
        static readonly string[] shortName = { "Hipparion", "Megaloceros", "Smilodon", "Megatherium", "Parasaurolophus", "Gastornis", "DireWolf", "Velociraptor", "Compsognathus", "TRex" };
        static readonly float[] shortVal = { 0.37f, 0.84f, 0.44f, 0.48f, 0.78f, 0.57f, 0.18f, 0.20f, 0.12f, 0.10f };

        /// <summary>Water depth (m) the front feet may stand in while drinking so the muzzle reaches the surface (max 0.4).</summary>
        public static float WadeDepth(PrimalPrey p)
        {
            if (p == null || p.Species == null) return 0f;
            string n = p.Species.name;
            for (int i = 0; i < shortName.Length; i++)
                if (n.IndexOf(shortName[i], System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return Mathf.Clamp(shortVal[i] * Mathf.Abs(p.transform.lossyScale.y) + 0.03f, 0f, 0.4f);
            return 0f;
        }

        /// <summary>How far (m) to step forward from a dry shore spot so the front feet stand at WadeDepth (body stays nearly dry).</summary>
        public static float DrinkWade(PrimalPrey p, Vector3 spot, Vector3 f)
        {
            float want = WadeDepth(p);
            if (want < 0.05f) return 0f;
            f.y = 0f; f.Normalize();
            float best = 0f;
            for (float d = 0.2f; d <= 3f; d += 0.2f)
            {
                if (PrimalEcology.WaterDepth(spot + f * d, false) > 0.12f) break;          // body would get wet
                float fd = PrimalEcology.WaterDepth(spot + f * (d + p.FrontReach), false);
                if (fd > want) break;
                best = d;
                if (fd > want - 0.06f) break;
            }
            return best;
        }

        /// <summary>KeepDry exception: a drinking animal may move its front feet into water up to WadeDepth.</summary>
        public static bool MayWade(PrimalPrey p, Vector3 nu, Quaternion rot)
        {
            float want = WadeDepth(p);
            return want > 0.05f && PrimalEcology.WaterDepth(nu, false) < 0.12f && PrimalEcology.WaterDepth(nu + rot * Vector3.forward * p.FrontReach, false) < want;
        }

        public static Vector3 PushOut(PrimalPrey p, Vector3 pos, Quaternion rot, float dt)
        {
            if (!Enabled) return pos;
            Ensure();
            if (discs.Length == 0) return pos;
            var a = Get(p);
            Vector3 f = rot * Vector3.forward; f.y = 0f; f.Normalize();
            float maxPush = 0.05f + Mathf.Max(dt, 0.02f) * 6f;
            float total = 0f;
            for (int iter = 0; iter < 2; iter++)
            {
                float fr = Mathf.Max(0f, a.Front - a.HalfW), bk = Mathf.Max(0f, a.Back - a.HalfW);
                Vector3 A = pos + f * fr, B = pos - f * bk;
                float q = a.HalfW + maxR;
                var l = Query(Mathf.Min(A.x, B.x) - q, Mathf.Min(A.z, B.z) - q, Mathf.Max(A.x, B.x) + q, Mathf.Max(A.z, B.z) + q);
                bool moved = false;
                for (int i = 0; i < l.Count; i++)
                {
                    var d = discs[l[i]];
                    if (Ignore(ref d, a, pos.y)) continue;
                    // closest point of the segment to the disc centre
                    Vector3 c = new Vector3(d.X, pos.y, d.Z);
                    Vector3 ab = B - A; ab.y = 0f;
                    float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector3.Dot(c - A, ab) / ab.sqrMagnitude) : 0f;
                    Vector3 cp = A + ab * t;
                    Vector3 off = cp - c; off.y = 0f;
                    float dist = off.magnitude, need = d.R + a.HalfW;
                    if (dist >= need) continue;
                    Vector3 dir = dist > 1e-3f ? off / dist : -f;
                    float push = Mathf.Min(need - dist, maxPush - total);
                    if (push <= 0f) break;
                    pos += dir * push;
                    total += push;
                    moved = true;
                }
                if (!moved || total >= maxPush) break;
            }
            if (total > 0f) PushCount++;
            return pos;
        }

        /// <summary>
        /// Net-progress watchdog. Call every Move with the commanded speed. Returns true once when the animal has been
        /// trying to move (Walk / Travel) for a while without getting anywhere: circling, wall pushing, unreachable target.
        /// </summary>
        public static bool Stuck(PrimalPrey p, Vector3 pos, float targetSpeed, float dt, bool watch)
        {
            var a = Get(p);
            float now = Time.time;
            if (!watch || targetSpeed < 0.25f)
            {
                a.AnchorT = -1f;
                return false;
            }
            if (a.AnchorT < 0f) { a.Anchor = pos; a.AnchorT = now; a.Path = 0f; a.Last = pos; a.ActiveT = 0f; a.Commanded = 0f; return false; }
            Vector3 step = pos - a.Last; step.y = 0f;
            a.Path += step.magnitude;
            a.Last = pos;
            a.ActiveT += dt;
            a.Commanded += targetSpeed * dt;
            float window = 9f;
            if (a.ActiveT < window) return false;
            Vector3 net = pos - a.Anchor; net.y = 0f;
            // commanded distance must be meaningful (> 8 m); net progress below 20% of it (min 2.5 m) = stuck
            float expect = a.Commanded;
            a.Commanded = 0f;
            bool stuck = expect > 8f && net.magnitude < Mathf.Max(2.5f, expect * 0.2f) && now >= a.NextStuckOk;
            // re-anchor (sliding window)
            a.Anchor = pos; a.AnchorT = now; a.Path = 0f; a.ActiveT = 0f;
            if (stuck)
            {
                StuckCount++;
                a.NextStuckOk = now + 3f;
                // repeated hits within 60 s escalate the recovery (Unstick)
                a.StuckHits = now - a.StuckHitT < 60f ? a.StuckHits + 1 : 1;
                a.StuckHitT = now;
                if (StuckLog.Count < 200)
                    StuckLog.Add(p.name + " " + p.StateName + " at " + pos.ToString("F0") + " " + (PrimalWorldMap.Ready ? PrimalWorldMap.BiomeAt(pos).ToString() : "?")
                                 + " cmd=" + expect.ToString("F1") + " net=" + net.magnitude.ToString("F1"));
            }
            return stuck && StuckEnabled;
        }

        /// <summary>
        /// Recovery for a stuck herd traveller: the herd's unreachable goal is moved to a reachable spot near the animal
        /// (pasture / home), or the leader skips the waypoint it cannot reach.
        /// </summary>
        public static void Unstick(PrimalPrey p)
        {
            var h = p.Herd;
            if (h == null) return;
            Vector3 pos = p.transform.position;
            Agent a;
            int hits = agents.TryGetValue(p, out a) ? a.StuckHits : 1;
            if (h.Leader == p && h.Now != PrimalHerd.Phase.Home && h.Now != PrimalHerd.Phase.Drinking)
            {
                // skip the unreachable waypoint; at the last one (water / new pasture / home) the goal is unreachable:
                // after a 2nd hit the leader "arrives" where it stands (herd drinks / settles here instead of circling)
                // creature c15: ara noktayi korlemesine atlamak yerine bulundugu yerden yerel A* ile rotaya baglanir
                // (karli sirt / mesa cikintisi); 3 denemede su noktasi elenir (PrimalHerd.LeaderStuck)
                bool farWater = h.Now == PrimalHerd.Phase.ToWater && new Vector2(h.Water.x - pos.x, h.Water.z - pos.z).magnitude > 12f + p.BodyRadius * 2f;
                if (h.RouteIdx < h.Route.Count - 1 || farWater) h.LeaderStuck(Time.time);
                else if (hits >= 2)
                {
                    h.RouteIdx = h.Route.Count;
                    h.LeaderArrived(Time.time);
                }
                return;
            }
            if (h.Now == PrimalHerd.Phase.Drinking && hits >= 2)
            {
                // drink spot unreachable: give up this trip (queue moves on, the animal rests and drinks next trip)
                h.DoneDrinking(p);
                return;
            }
            if (h.Now == PrimalHerd.Phase.Home)
            {
                if (p.Species != null && p.Species.Hunts) { if (PrimalEcology.OnLand(pos, 30f)) h.Home = Vector3.Lerp(h.Home, pos, 0.5f); }   // ai: yurt denize kaymasin
                else h.Pasture = Vector3.Lerp(h.Pasture, pos, 0.7f);
            }
        }

        public static readonly List<string> StuckLog = new List<string>();
        public static void ResetStats() { PushCount = SteerCount = StuckCount = RejectCount = 0; StuckLog.Clear(); }
    }
}
