using System.Collections.Generic;
using System.Text;
using Primal.Gameplay;
using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>
    /// Ekoloji sinamasi (sahneye hicbir sey koymaz, varliklari degistirmez):
    /// PrimalIslandBuilder.PreviewMap() haritasinda tur biyomlarini, yurt secimini, suru sayilarini,
    /// suya giden rotalari (nehri yuzerek kesmeden) ve avci-av eslesmelerini dener, sonucu metin olarak dondurur.
    /// execute_code: return Primal.EditorTools.PrimalEcologyTests.Run();
    /// </summary>
    public static class PrimalEcologyTests
    {
        const string SpeciesDir = "Assets/_Game/Data/Species";

        [MenuItem("Primal/Ekoloji/Ekoloji Sinamasi (log)")]
        static void Menu() { Debug.Log(Run()); }

        public static string Run(int seed = 12345)
        {
            var sb = new StringBuilder();
            var instField = typeof(PrimalWorldMap).GetField("inst", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            var oldInst = instField != null ? instField.GetValue(null) : null;
            var clones = new List<PreySpecies>();
            int fails = 0;
            try
            {
                var map = PrimalIslandBuilder.PreviewMap();
                if (instField != null) instField.SetValue(null, map);
                PrimalEcology.ResetCache();
                Random.InitState(seed);
                var rng = new System.Random(seed);

                // ---- harita
                var cells = new int[16];
                foreach (var b in map.Biomes) cells[b]++;
                sb.Append("HARITA: hazir=").Append(PrimalEcology.MapReady).Append(" su noktasi=").Append(map.WaterPoints.Length)
                  .Append(" patika=").Append(map.Paths.Count).Append(" gecit=").Append(map.Fords != null ? map.Fords.Length : 0).Append('\n');

                // ---- nehir sorgusu
                int wpIn = 0;
                foreach (var w in map.WaterPoints) if (PrimalEcology.InRiver(w)) wpIn++;
                int lineIn = 0, lineN = 0;
                for (int i = 0; i < map.RiverLine.Length; i++)
                {
                    if (map.RiverHalfWidth[i] > 40f || map.RiverLine[i].y < 0.5f) continue;   // lagun / deniz seviyesi kol
                    lineN++;
                    if (PrimalEcology.InRiver(map.RiverLine[i])) lineIn++;
                }
                int pathPts = 0, pathIn = 0;
                foreach (var gp in map.Paths)
                    for (int i = 0; i < gp.Points.Length - 3; i++) { pathPts++; if (PrimalEcology.InRiver(gp.Points[i])) pathIn++; }
                sb.Append("NEHIR: su noktasi suda=").Append(wpIn).Append('/').Append(map.WaterPoints.Length)
                  .Append(" (0 olmali) | ust kol orta cizgi suda=").Append(lineIn).Append('/').Append(lineN)
                  .Append(" (gecitler haric hepsi) | patika noktasi suda=").Append(pathIn).Append('/').Append(pathPts).Append('\n');
                if (wpIn > 0) fails++;
                if (lineN > 0 && lineIn < lineN * 0.8f) fails++;

                // ---- turler (varliklarin kopyalari: tablo uygulanir, varlik degismez)
                var species = new List<PreySpecies>();
                foreach (var guid in AssetDatabase.FindAssets("t:PreySpecies", new[] { SpeciesDir }))
                {
                    var src = AssetDatabase.LoadAssetAtPath<PreySpecies>(AssetDatabase.GUIDToAssetPath(guid));
                    if (src == null) continue;
                    var c = Object.Instantiate(src);
                    c.name = src.name;
                    c.hideFlags = HideFlags.HideAndDontSave;
                    clones.Add(c);
                    if (!PrimalEcology.Fill(c, true)) { sb.Append("TABLODA YOK: ").Append(src.name).Append('\n'); fails++; continue; }
                    species.Add(c);
                }
                species.Sort((a, b) => PrimalHuntGame.HerdQuota(a).CompareTo(PrimalHuntGame.HerdQuota(b)));
                sb.Append("TUR SAYISI: ").Append(species.Count).Append(" (19 olmali)\n");
                if (species.Count != 19) fails++;

                // ---- yurtlar (PrimalHuntGame.FindHome'un haritali kolu, fizik yerine onizleme egimi)
                var homes = new Dictionary<PreySpecies, List<Vector3>>();
                int total = 0, homesInBiome = 0, homesAll = 0;
                var biomePop = new int[16];
                sb.Append("\nTUR                | biyom                    | hucre | suru | kota | yurt | biyomda | ort.suya(m) | rota ok/patika | ort.rota(m)\n");
                var route = new List<Vector3>();
                int routesOk = 0, routesAll = 0, routesCross = 0, routesFar = 0;
                foreach (var sp in species)
                {
                    var list = new List<Vector3>();
                    homes[sp] = list;
                    int hc = 0;
                    foreach (var b in sp.HomeBiomes) hc += cells[(int)b];
                    float spacing = 140f;
                    for (int h = 0; h < sp.Herds; h++)
                    {
                        for (int t = 0; t < 60; t++)
                        {
                            Vector3 p;
                            if (!PrimalWorldMap.RandomPointIn(sp.HomeBiomes, rng, out p)) break;
                            if (PrimalEcology.InRiver(p, 6f)) continue;
                            if (PrimalIslandBuilder.PreviewNormal(p.x, p.z).y < 0.8f) continue;
                            if (t < 30 && !PrimalHuntGame.MostlyHome(sp, p, Mathf.Min(40f, PrimalHuntGame.HomeRadiusOf(sp) * 0.4f))) continue;
                            bool near = false;
                            if (t < 40) foreach (var q in list) if ((q - p).sqrMagnitude < spacing * spacing) near = true;
                            if (near) continue;
                            list.Add(p);
                            break;
                        }
                    }
                    int quota = PrimalHuntGame.HerdQuota(sp);
                    total += quota;
                    int inB = 0; float dw = 0f;
                    int ok = 0, onPath = 0; float rl = 0f;
                    foreach (var p in list)
                    {
                        if (PrimalEcology.IsHome(sp, PrimalWorldMap.BiomeAt(p))) inB++;
                        Vector3 wpt, wf;
                        PrimalWorldMap.NearestWater(p, out wpt, out wf);
                        dw += Flat(wpt - p).magnitude;
                        biomePop[(int)PrimalWorldMap.BiomeAt(p)] += Mathf.RoundToInt(quota / (float)Mathf.Max(1, sp.Herds));
                        // gunluk su gezisi rotasi
                        routesAll++;
                        Vector3 w, f; bool op;
                        if (PrimalHerd.PlanRoute(map, p, route, out w, out f, out op))
                        {
                            bool cross = PrimalHerd.RouteCrossesRiver(p, route, 0);
                            bool reach = Flat(route[route.Count - 1] - w).magnitude < 2f;
                            float len = 0f; Vector3 a = p;
                            foreach (var r in route) { len += Flat(r - a).magnitude; a = r; }
                            if (cross) routesCross++;
                            if (len > PrimalHerd.MaxTrip * 1.6f) routesFar++;
                            if (!cross && reach) { ok++; routesOk++; rl += len; }
                            if (op) onPath++;
                        }
                    }
                    homesInBiome += inB; homesAll += list.Count;
                    if (list.Count < sp.Herds) fails++;
                    sb.Append(Pad(IdOf(sp), 18)).Append(" | ").Append(Pad(Biomes(sp), 24)).Append(" | ").Append(Pad(hc.ToString(), 5))
                      .Append(" | ").Append(Pad(sp.Herds.ToString(), 4)).Append(" | ").Append(Pad(quota.ToString(), 4))
                      .Append(" | ").Append(Pad(list.Count.ToString(), 4)).Append(" | ").Append(Pad(inB + "/" + list.Count, 7))
                      .Append(" | ").Append(Pad(list.Count > 0 ? (dw / list.Count).ToString("0") : "-", 11))
                      .Append(" | ").Append(Pad(ok + "/" + list.Count + " p" + onPath, 14))
                      .Append(" | ").Append(ok > 0 ? (rl / ok).ToString("0") : "-").Append('\n');
                }
                sb.Append("TOPLAM hedef nufus: ").Append(total).Append(" hayvan, yurt ").Append(homesAll)
                  .Append(", yurtlar biyomunda ").Append(homesInBiome).Append('/').Append(homesAll).Append('\n');
                sb.Append("ROTALAR: basarili ").Append(routesOk).Append('/').Append(routesAll)
                  .Append(", nehri kesen ").Append(routesCross).Append(", asiri uzun ").Append(routesFar).Append('\n');
                if (routesOk < routesAll * 0.85f) fails++;
                if (routesCross > 0) fails++;
                sb.Append("BIYOM NUFUSU (yaklasik): ");
                for (int i = 0; i < 11; i++) if (biomePop[i] > 0) sb.Append((PrimalBiome)i).Append('=').Append(biomePop[i]).Append(' ');
                sb.Append('\n');

                // ---- avci-av: her avcinin biyomunu paylasan ve agirlik araligina giren turler
                sb.Append("\nAVCI -> AV (ayni biyomu paylasanlar *):\n");
                foreach (var pr in species)
                {
                    if (!pr.Hunts) continue;
                    var l = new List<string>();
                    foreach (var o in species)
                    {
                        if (o == pr || o.WeightKg < pr.PreyWeight.x || o.WeightKg > pr.PreyWeight.y) continue;
                        bool share = false;
                        foreach (var b in o.HomeBiomes) if (System.Array.IndexOf(pr.HomeBiomes, b) >= 0) share = true;
                        l.Add(IdOf(o) + (share ? "*" : ""));
                    }
                    int sharedN = 0; foreach (var s in l) if (s.EndsWith("*")) sharedN++;
                    if (sharedN == 0) fails++;
                    sb.Append("  ").Append(Pad(IdOf(pr), 14)).Append(" (").Append(pr.PreyWeight.x).Append('-').Append(pr.PreyWeight.y).Append(" kg): ")
                      .Append(string.Join(", ", l)).Append('\n');
                }
                sb.Append("BOLGECI (kavga egilimi): ");
                foreach (var s in species) if (s.Territorial > 0f) sb.Append(IdOf(s)).Append('=').Append(s.Territorial.ToString("0.##")).Append(' ');
                sb.Append('\n');

                sb.Insert(0, fails == 0 ? "[Primal ekoloji sinamasi] GECTI\n" : "[Primal ekoloji sinamasi] " + fails + " SORUN\n");
            }
            catch (System.Exception e)
            {
                sb.Append("\nHATA: ").Append(e);
            }
            finally
            {
                foreach (var c in clones) if (c != null) Object.DestroyImmediate(c);
                if (instField != null) instField.SetValue(null, oldInst);
                PrimalEcology.ResetCache();
            }
            return sb.ToString();
        }

        /// <summary>Play modunda: durum dagilimi (Drink/Ambush/Travel/Stalk/Charge...) ve avlanan sayisi. execute_code: return Primal.EditorTools.PrimalEcologyTests.Census();</summary>
        public static string Census()
        {
            var cnt = new SortedDictionary<string, int>();
            int hunting = 0, ambushPred = 0, lod0 = 0, lod1 = 0, lod2 = 0;
            foreach (var p in PrimalPrey.All)
            {
                if (p == null) continue;
                string k = p.StateName;
                cnt[k] = (cnt.ContainsKey(k) ? cnt[k] : 0) + 1;
                if (p.Foe != null && !p.Foe.IsDead) hunting++;
                if (p.StateName == "Ambush") ambushPred++;
                if (p.LodTier == 0) lod0++; else if (p.LodTier == 1) lod1++; else lod2++;
            }
            var sb = new StringBuilder("[Primal durum sayimi] hayvan=" + PrimalPrey.All.Count + " suru=" + PrimalHerd.All.Count + " | ");
            foreach (var kv in cnt) sb.Append(kv.Key).Append('=').Append(kv.Value).Append(' ');
            sb.Append("| avlanan(foe)=").Append(hunting).Append(" pusu=").Append(ambushPred).Append(" | lod0/1/2=").Append(lod0).Append('/').Append(lod1).Append('/').Append(lod2);
            sb.Append("\n").Append(Routine());
            return sb.ToString();
        }

        /// <summary>Gunluk duzen sayimi: saat, tur basina etkinlik dagilimi + ortalama ihtiyaclar, suru ozetleri, suru avlari.</summary>
        public static string Routine()
        {
            var sb = new StringBuilder();
            sb.Append("[Primal gunluk duzen] saat=").Append(PrimalEcology.Hour.ToString("00.0")).Append(" gunisigi=").Append(PrimalEcology.Daylight.ToString("0.00"))
              .Append(" ruzgar=").Append(PrimalEcology.Wind.ToString("0.0")).Append('\n');
            var bySp = new SortedDictionary<string, SortedDictionary<string, int>>();
            var needs = new Dictionary<string, Vector4>();
            foreach (var p in PrimalPrey.All)
            {
                if (p == null || p.IsDead) continue;
                string sp = IdOf(p.Species);
                SortedDictionary<string, int> d;
                if (!bySp.TryGetValue(sp, out d)) { d = new SortedDictionary<string, int>(); bySp[sp] = d; }
                string a = p.ActivityName;
                d[a] = (d.ContainsKey(a) ? d[a] : 0) + 1;
                Vector4 v; needs.TryGetValue(sp, out v);
                needs[sp] = v + new Vector4(p.Hunger, p.Thirst, p.Fatigue, 1f);
            }
            foreach (var kv in bySp)
            {
                Vector4 v = needs[kv.Key];
                sb.Append("  ").Append(Pad(kv.Key + "(" + (int)v.w + ")", 18));
                foreach (var a in kv.Value) sb.Append(a.Key).Append('=').Append(a.Value).Append(' ');
                sb.Append(" | ac/sus/yor ").Append((v.x / v.w).ToString("0.00")).Append('/').Append((v.y / v.w).ToString("0.00")).Append('/').Append((v.z / v.w).ToString("0.00")).Append('\n');
            }
            int multi = 0, mixed = 0, sentinelHerds = 0;
            foreach (var h in PrimalHerd.All)
            {
                if (h.AliveCount < 3) continue;
                multi++;
                var acts = new HashSet<string>();
                bool sentinel = false;
                foreach (var m in h.Members) if (m != null && !m.IsDead) { acts.Add(m.ActivityName); if (m.IsSentinel) sentinel = true; }
                if (acts.Count >= 2) mixed++;
                if (sentinel) sentinelHerds++;
            }
            sb.Append("  suru(3+)=").Append(multi).Append(" karisik etkinlikli=").Append(mixed).Append(" nobetcili=").Append(sentinelHerds).Append('\n');
            sb.Append("  suru avi: aktif=").Append(PrimalPackHunt.Active.Count).Append(" baslayan=").Append(PrimalPackHunt.CountStarted)
              .Append(" av=").Append(PrimalPackHunt.CountKills).Append(" vazgecilen=").Append(PrimalPackHunt.CountGaveUp).Append('\n');
            foreach (var ph in PrimalPackHunt.Active)
                sb.Append("   - ").Append(IdOf(ph.Pack.Species)).Append(" x").Append(ph.Members.Count).Append(" ").Append(ph.Now)
                  .Append(" -> ").Append(ph.Target != null ? IdOf(ph.Target.Species) : "-")
                  .Append(ph.Target != null && ph.Members.Count > 0 ? " d=" + Vector3.Distance(ph.Target.transform.position, ph.Members[0].transform.position).ToString("0") : "").Append('\n');
            foreach (var l in PrimalPackHunt.Log) sb.Append("   ").Append(l).Append('\n');
            return sb.ToString();
        }

        /// <summary>Tek tek suruler: uyelerin etkinlikleri (karisik mi, nobetci var mi).</summary>
        public static string Herds(string speciesId)
        {
            var sb = new StringBuilder();
            foreach (var h in PrimalHerd.All)
            {
                if (speciesId != null && IdOf(h.Species) != speciesId) continue;
                sb.Append(IdOf(h.Species)).Append(' ').Append(h.Now).Append(" sus=").Append(h.AvgThirst.ToString("0.00")).Append(": ");
                foreach (var m in h.Members) if (m != null && !m.IsDead) sb.Append(m.ActivityName).Append(m.IsJuvenile ? "(y)" : "").Append(' ');
                sb.Append('\n');
            }
            return sb.ToString();
        }

        // ================================================================ oyun ici test yardimcilari (execute_code)

        /// <summary>Turun en kalabalik (en az minCount uyeli) surusu.</summary>
        public static PrimalHerd HerdOf(string id, int minCount)
        {
            PrimalHerd best = null;
            foreach (var h in PrimalHerd.All)
                if (IdOf(h.Species) == id && h.AliveCount >= minCount && (best == null || h.AliveCount > best.AliveCount)) best = h;
            return best;
        }

        /// <summary>Oyuncuyu bir noktanin dist metre uzagina (yakin LOD icin) tasir; hayvanlar gormesin diye ruzgar ustune degil, yana.</summary>
        public static void PlacePlayerNear(Vector3 p, float dist)
        {
            if (PrimalPlayer.All.Count == 0) return;
            var pl = PrimalPlayer.All[0];
            Vector3 side = Vector3.Cross(Vector3.up, PrimalEcology.Wind);
            Vector3 q = p - side * dist;
            float h; Vector3 n;
            q.y = 300f;
            if (PrimalWorld.GroundHeight(q, out h, out n)) q.y = h + 1f; else q.y = p.y + 2f;
            var cc = pl.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            pl.transform.position = q;
            if (cc != null) cc.enabled = true;
        }

        /// <summary>Gecici kamera ile 960x540 PNG.</summary>
        public static string Capture(Vector3 camPos, Vector3 look, string file, float fov = 45f)
        {
            var go = new GameObject("_HerdShotCam");
            var cam = go.AddComponent<Camera>();
            cam.fieldOfView = fov; cam.nearClipPlane = 0.2f; cam.farClipPlane = 2000f;
            go.transform.position = camPos;
            go.transform.LookAt(look);
            var rt = new RenderTexture(960, 540, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt;
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(960, 540, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 960, 540), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            System.IO.File.WriteAllBytes(file, tex.EncodeToPNG());
            cam.targetTexture = null;
            Object.DestroyImmediate(rt); Object.DestroyImmediate(tex); Object.DestroyImmediate(go);
            return file;
        }

        /// <summary>Surunun fotografi: agirlik merkezine yandan / yukaridan bakar.</summary>
        public static string ShotHerd(PrimalHerd h, string file, float dist, float height, float yawDeg)
        {
            Vector3 c = h.Centroid;
            Vector3 d = Quaternion.Euler(0f, yawDeg, 0f) * Vector3.forward;
            Vector3 cp = c - d * dist; cp.y = 300f;
            float gh; Vector3 n;
            cp.y = PrimalWorld.GroundHeight(cp, out gh, out n) ? Mathf.Max(gh, c.y) + height : c.y + height;
            return Capture(cp, c + Vector3.up * 0.8f, file);
        }

        /// <summary>Bir suru avini cekmek icin: avcilar ve av birlikte kadraja.</summary>
        public static string ShotHunt(PrimalPackHunt ph, string file, float height)
        {
            Vector3 c = Vector3.zero; int n = 0;
            foreach (var m in ph.Members) if (m != null) { c += m.transform.position; n++; }
            if (ph.Target != null) { c += ph.Target.transform.position * 2f; n += 2; }
            if (n == 0) return "-";
            c /= n;
            float r = 10f;
            foreach (var m in ph.Members) if (m != null) r = Mathf.Max(r, Vector3.Distance(m.transform.position, c));
            Vector3 d = Vector3.Cross(Vector3.up, PrimalEcology.Wind);
            Vector3 cp = c - d * (r * 1.6f + 8f); cp.y = 300f;
            float gh; Vector3 nn;
            cp.y = PrimalWorld.GroundHeight(cp, out gh, out nn) ? Mathf.Max(gh, c.y) + height : c.y + height;
            return Capture(cp, c, file, 50f);
        }

        [MenuItem("Primal/Debug/Hayvan Rutini Etiketleri (ac-kapa)")]
        static void ToggleLabels() { PrimalPrey.DebugLabels = !PrimalPrey.DebugLabels; Debug.Log("[Primal] rutin etiketleri: " + PrimalPrey.DebugLabels); }

        [MenuItem("Primal/Debug/Gunluk Duzen Sayimi")]
        static void RoutineMenu() { Debug.Log(Census()); }

        static string IdOf(PreySpecies s) { return PrimalEcology.IdOf(s); }

        static string Biomes(PreySpecies s)
        {
            if (s.HomeBiomes == null) return "-";
            var parts = new string[s.HomeBiomes.Length];
            for (int i = 0; i < parts.Length; i++) parts[i] = s.HomeBiomes[i].ToString();
            return string.Join(",", parts);
        }

        static string Pad(string s, int n) { return s.Length >= n ? s : s + new string(' ', n - s.Length); }
        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
    }
}
