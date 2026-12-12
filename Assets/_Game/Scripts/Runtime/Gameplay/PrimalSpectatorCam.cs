using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Primal.Gameplay
{
    /// <summary>
    /// TEST / HATA AYIKLAMA gozlemci kamerasi (yalnizca editor + development build).
    ///  F1: FPS oyuncu &lt;-&gt; gozlemci.  Gozlemcideyken oyuncu girdisi kapali (PrimalPlayer + PrimalSpearThrower devre disi).
    ///  , / . (veya Sol/Sag ok): onceki/sonraki hayvan.  PageUp / PageDown: onceki/sonraki tur.  N: en yakin "aksiyon" (kavga, av, kacis, les, su).
    ///  M: kamera modu (Auto / Orbit / Free).  Sol fare surukle: yorunge, tekerlek: yakinlik.  Free: WASD + sag fare, Space/Ctrl yukari/asagi, Shift hizli.
    ///  1..5: 1x 2x 4x 8x 16x, P/0: duraklat.
    /// Hayvan durumunu PrimalPrey / PrimalPreyRoutine / PrimalPackHunt'tan REFLECTION ile okur; uye yoksa "-" gosterir.
    /// </summary>
    public class PrimalSpectatorCam : MonoBehaviour
    {
        public enum Mode { Auto, Orbit, Free }

        public static PrimalSpectatorCam I;
        public static bool Active { get { return I != null && I.on; } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!Application.isPlaying) return;
            if (!(Application.isEditor || Debug.isDebugBuild)) return;
            if (I != null) return;
            var go = new GameObject("PrimalSpectatorCam");
            DontDestroyOnLoad(go);
            go.AddComponent<PrimalSpectatorCam>();
        }

        // ---------------------------------------------------------------- durum
        bool on;
        Mode mode = Mode.Auto;
        Camera cam;
        AudioListener listener;
        PrimalPrey sel;
        string selName = "";
        bool selWasDead;
        Vector3 focus, focusVel, lastFocus;
        float yaw = 30f, pitch = 14f, distScale = 1f, dist = 8f, distVel;
        float shotT, shotPitch = 12f, shotDistMul = 1f, shotDrift = 7f;
        Vector3 camVel;
        float freeYaw, freeYawPitch;
        float timeMul = 1f;
        int speciesFilter = -1; // -1 hepsi
        float nextRefresh;
        Vector2 scroll;
        string toast = ""; float toastUntil;
        bool dragging, dragFromGui;
        Rect panelRect = new Rect(8, 48, 392, 640), hudRect = new Rect(0, 8, 250, 150);

        // oyuncu durumu (geri yukleme)
        Camera playerCam; bool playerCamWas; AudioListener playerListener; bool playerListenerWas;
        PrimalPlayer playerComp; PrimalSpearThrower throwerComp; bool playerWas, throwerWas;
        CursorLockMode prevLock; bool prevVisible;
        float prevMaxDt;

        class Row { public PrimalPrey p; public string text; public string species; }
        readonly List<Row> rows = new List<Row>();
        readonly List<string> speciesNames = new List<string>();
        readonly Dictionary<string, int> speciesCount = new Dictionary<string, int>();
        readonly Dictionary<object, int> herdIds = new Dictionary<object, int>();
        Renderer[] selRend = new Renderer[0];
        float selSize = 2f;
        readonly RaycastHit[] hits = new RaycastHit[16];

        GUIStyle sRow, sRowSel, sHead, sSmall, sBox;
        Texture2D white;

        void Awake()
        {
            if (I != null && I != this) { Destroy(gameObject); return; }
            I = this;
        }

        void OnDestroy() { if (I == this) { if (on) Exit(); I = null; } }

        // ---------------------------------------------------------------- reflection yardimcilari
        static readonly Dictionary<string, MemberInfo> memCache = new Dictionary<string, MemberInfo>();

        public static object Get(object o, string name)
        {
            if (o == null) return null;
            var t = o.GetType();
            string key = t.FullName + "." + name;
            MemberInfo m;
            if (!memCache.TryGetValue(key, out m))
            {
                const BindingFlags bf = BindingFlags.Public | BindingFlags.Instance;
                m = (MemberInfo)t.GetProperty(name, bf) ?? t.GetField(name, bf);
                memCache[key] = m;
            }
            if (m == null) return null;
            try
            {
                var p = m as PropertyInfo;
                return p != null ? p.GetValue(o, null) : ((FieldInfo)m).GetValue(o);
            }
            catch { return null; }
        }

        static string S(object o, string name)
        {
            var v = Get(o, name);
            return v == null ? "-" : v.ToString();
        }

        static bool B(object o, string name)
        {
            var v = Get(o, name);
            return v is bool && (bool)v;
        }

        static float F(object o, string name, float def)
        {
            var v = Get(o, name);
            if (v is float) return (float)v;
            if (v is int) return (int)v;
            if (v is double) return (float)(double)v;
            return def;
        }

        static string Pct(object o, string name)
        {
            float f = F(o, name, float.NaN);
            return float.IsNaN(f) ? "-" : Mathf.RoundToInt(f * 100f) + "%";
        }

        string SpeciesOf(PrimalPrey p)
        {
            if (p == null) return "-";
            if (p.Species != null && !string.IsNullOrEmpty(p.Species.DisplayName)) return p.Species.DisplayName;
            return p.name;
        }

        int HerdId(PrimalPrey p)
        {
            var h = Get(p, "Herd");
            if (h == null) return -1;
            int id;
            if (!herdIds.TryGetValue(h, out id)) { id = herdIds.Count + 1; herdIds[h] = id; }
            return id;
        }

        static string Activity(PrimalPrey p)
        {
            var v = Get(p, "ActivityName") as string;
            if (string.IsNullOrEmpty(v)) v = Get(p, "StateName") as string;
            return string.IsNullOrEmpty(v) ? "-" : v;
        }

        static bool IsAction(PrimalPrey p)
        {
            if (p == null || p.IsDead) return false;
            if (B(p, "IsFightingAnimal") || B(p, "IsFleeing") || B(p, "IsFeeding") || B(p, "IsDrinking")) return true;
            if (Get(p, "Foe") != null) return true;
            string a = Activity(p);
            if (a.StartsWith("Travel")) return false;
            string[] keys = { "Flee", "HuntAnimal", "Pack", "Feed", "Drink", "Fight", "Charge", "Attack", "Pounce", "Circle", "Stalk", "Threat", "Ambush", "Hunt" };
            for (int i = 0; i < keys.Length; i++)
                if (a.IndexOf(keys[i], StringComparison.OrdinalIgnoreCase) >= 0 && a != "DrinkDone") return true;
            return false;
        }

        // ---------------------------------------------------------------- liste
        void Refresh()
        {
            rows.Clear();
            speciesCount.Clear();
            speciesNames.Clear();
            Vector3 refPos = cam != null ? cam.transform.position : Vector3.zero;
            var all = PrimalPrey.All;
            var tmp = new List<PrimalPrey>(all.Count);
            for (int i = 0; i < all.Count; i++)
            {
                var p = all[i];
                if (p == null || p.IsDead) continue;
                tmp.Add(p);
                string sp = SpeciesOf(p);
                int c; speciesCount.TryGetValue(sp, out c); speciesCount[sp] = c + 1;
            }
            foreach (var k in speciesCount.Keys) speciesNames.Add(k);
            speciesNames.Sort(StringComparer.Ordinal);
            if (speciesFilter >= speciesNames.Count) speciesFilter = -1;
            string filt = speciesFilter >= 0 ? speciesNames[speciesFilter] : null;

            tmp.Sort((a, b) =>
            {
                int c = string.CompareOrdinal(SpeciesOf(a), SpeciesOf(b));
                if (c != 0) return c;
                return (a.transform.position - refPos).sqrMagnitude.CompareTo((b.transform.position - refPos).sqrMagnitude);
            });
            for (int i = 0; i < tmp.Count; i++)
            {
                var p = tmp[i];
                string sp = SpeciesOf(p);
                if (filt != null && sp != filt) continue;
                int hid = HerdId(p);
                string age = Get(p, "IsJuvenile") == null ? "-" : (B(p, "IsJuvenile") ? "juv" : "adult");
                float hp = F(p, "Health01", float.NaN);
                string hps = float.IsNaN(hp) ? "-" : Mathf.RoundToInt(hp * 100f) + "%";
                rows.Add(new Row
                {
                    p = p,
                    species = sp,
                    text = sp + "  H" + (hid < 0 ? "-" : hid.ToString()) + "  " + age + "  " + Activity(p) + "  HP " + hps
                });
            }
        }

        List<PrimalPrey> Cycle()
        {
            var l = new List<PrimalPrey>();
            for (int i = 0; i < rows.Count; i++) l.Add(rows[i].p);
            return l;
        }

        void Step(int dir)
        {
            Refresh();
            var l = Cycle();
            if (l.Count == 0) return;
            int idx = l.IndexOf(sel);
            idx = idx < 0 ? (dir > 0 ? 0 : l.Count - 1) : (idx + dir + l.Count) % l.Count;
            Select(l[idx]);
        }

        void StepSpecies(int dir)
        {
            Refresh();
            if (speciesNames.Count == 0) return;
            int cur = sel != null ? speciesNames.IndexOf(SpeciesOf(sel)) : -1;
            int next = cur < 0 ? 0 : (cur + dir + speciesNames.Count) % speciesNames.Count;
            string name = speciesNames[next];
            Vector3 refPos = focus;
            PrimalPrey best = null; float bd = float.MaxValue;
            var all = PrimalPrey.All;
            for (int i = 0; i < all.Count; i++)
            {
                var p = all[i];
                if (p == null || p.IsDead || SpeciesOf(p) != name) continue;
                float d = (p.transform.position - refPos).sqrMagnitude;
                if (d < bd) { bd = d; best = p; }
            }
            if (best != null) { Select(best); Toast("Species: " + name); }
        }

        void NearestAction()
        {
            Vector3 refPos = cam != null ? cam.transform.position : Vector3.zero;
            PrimalPrey best = null; float bd = float.MaxValue;
            var all = PrimalPrey.All;
            // secili olandan baska, en yakin aksiyon
            for (int i = 0; i < all.Count; i++)
            {
                var p = all[i];
                if (p == null || p == sel || !IsAction(p)) continue;
                float d = (p.transform.position - refPos).sqrMagnitude;
                if (d < bd) { bd = d; best = p; }
            }
            if (best == null) { Toast("No action found"); return; }
            Select(best);
            Toast("Action: " + SpeciesOf(best) + " " + Activity(best));
        }

        void Select(PrimalPrey p)
        {
            sel = p;
            selWasDead = false;
            if (p == null) { selRend = new Renderer[0]; return; }
            selName = SpeciesOf(p);
            selRend = p.GetComponentsInChildren<Renderer>();
            float br = F(p, "BodyRadius", 1f);
            selSize = Mathf.Max(1f, br);
            distScale = 1f;
            Vector3 c = FocusPoint();
            if (!on || mode == Mode.Free) return;
            // yeni hedefe yumusak gecis (kamera kendi konumundan ucar)
            focusVel = Vector3.zero;
        }

        Vector3 FocusPoint()
        {
            if (sel == null) return lastFocus;
            Bounds b = new Bounds();
            bool any = false;
            for (int i = 0; i < selRend.Length; i++)
            {
                var r = selRend[i];
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            Vector3 f = any ? b.center : sel.transform.position + Vector3.up * selSize * 0.6f;
            if (any) selSize = Mathf.Lerp(selSize, Mathf.Clamp(b.extents.magnitude, 0.8f, 12f), 0.1f);
            lastFocus = f;
            return f;
        }

        void Toast(string s) { toast = s; toastUntil = Time.unscaledTime + 2.5f; }

        // ---------------------------------------------------------------- aç / kapa
        void Enter()
        {
            playerComp = PrimalPlayer.All.Count > 0 ? PrimalPlayer.All[0] : FindAnyObjectByType<PrimalPlayer>();
            if (playerComp != null)
            {
                playerCam = playerComp.Cam;
                if (playerCam != null)
                {
                    playerCamWas = playerCam.enabled;
                    playerListener = playerCam.GetComponent<AudioListener>();
                    if (playerListener != null) playerListenerWas = playerListener.enabled;
                }
                throwerComp = playerComp.GetComponentInChildren<PrimalSpearThrower>();
                if (throwerComp == null) throwerComp = FindAnyObjectByType<PrimalSpearThrower>();
            }
            prevLock = Cursor.lockState; prevVisible = Cursor.visible;
            prevMaxDt = Time.maximumDeltaTime;

            BuildCamera();
            if (playerCam != null)
            {
                cam.transform.SetPositionAndRotation(playerCam.transform.position, playerCam.transform.rotation);
                cam.CopyFrom(playerCam);
                cam.enabled = true;
                CopyUrpData();
            }
            // oyuncu girdisini kapat (PrimalPlayer All listesinde kalsin: hayvanlar oyuncuyu hala gorsun)
            if (playerComp != null) { playerWas = playerComp.enabled; playerComp.enabled = false; if (!PrimalPlayer.All.Contains(playerComp)) PrimalPlayer.All.Add(playerComp); }
            if (throwerComp != null) { throwerWas = throwerComp.enabled; throwerComp.enabled = false; }
            if (playerCam != null) playerCam.enabled = false;
            if (playerListener != null) playerListener.enabled = false;
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;

            on = true;
            mode = Mode.Auto;
            Vector3 origin = playerCam != null ? playerCam.transform.position : transform.position;
            Refresh();
            if (sel == null || sel.IsDead)
            {
                PrimalPrey best = null; float bd = float.MaxValue;
                for (int i = 0; i < rows.Count; i++)
                {
                    float d = (rows[i].p.transform.position - origin).sqrMagnitude;
                    if (d < bd) { bd = d; best = rows[i].p; }
                }
                Select(best);
            }
            focus = FocusPoint();
            if (sel == null) focus = origin + (playerCam != null ? playerCam.transform.forward * 10f : Vector3.forward);
            dist = Vector3.Distance(origin, focus);
            Vector3 d0 = origin - focus;
            if (d0.sqrMagnitude > 0.01f) { yaw = Mathf.Atan2(d0.x, d0.z) * Mathf.Rad2Deg; }
            SetTime(1f);
        }

        void Exit()
        {
            on = false;
            SetTime(1f);
            Time.maximumDeltaTime = prevMaxDt > 0f ? prevMaxDt : Time.maximumDeltaTime;
            if (cam != null) { cam.enabled = false; }
            if (playerCam != null) playerCam.enabled = playerCamWas;
            if (playerListener != null) playerListener.enabled = playerListenerWas;
            if (playerComp != null)
            {
                PrimalPlayer.All.Remove(playerComp); // OnEnable tekrar ekler
                playerComp.enabled = playerWas;
                if (playerWas && !PrimalPlayer.All.Contains(playerComp)) PrimalPlayer.All.Add(playerComp);
            }
            if (throwerComp != null) throwerComp.enabled = throwerWas;
            Cursor.lockState = prevLock; Cursor.visible = prevVisible;
        }

        void BuildCamera()
        {
            if (cam != null) return;
            var go = new GameObject("SpectatorCamera");
            go.transform.SetParent(transform, false);
            cam = go.AddComponent<Camera>();
            cam.nearClipPlane = 0.2f;
            cam.farClipPlane = 1500f;
            cam.fieldOfView = 55f;
            go.tag = "MainCamera";
            listener = go.AddComponent<AudioListener>();
        }

        void CopyUrpData()
        {
            // URP ek kamera verisi (post-process, AA) reflection ile; yoksa sessizce gec
            try
            {
                var src = playerCam.GetComponent("UniversalAdditionalCameraData");
                if (src == null) return;
                var t = src.GetType();
                var dst = cam.GetComponent(t) ?? cam.gameObject.AddComponent(t);
                foreach (var pn in new[] { "renderPostProcessing", "antialiasing", "antialiasingQuality", "renderShadows", "requiresDepthOption", "requiresColorOption", "volumeLayerMask", "stopNaN", "dithering" })
                {
                    var pi = t.GetProperty(pn);
                    if (pi != null && pi.CanRead && pi.CanWrite) pi.SetValue(dst, pi.GetValue(src, null), null);
                }
            }
            catch (Exception) { }
        }

        // ---------------------------------------------------------------- zaman
        void SetTime(float m)
        {
            timeMul = m;
            PrimalFeel.DebugTimeScale = m;
        }

        // ---------------------------------------------------------------- girdi
        void Update()
        {
            var kb = Keyboard.current;
            if (kb == null) return;
            if (kb.f1Key.wasPressedThisFrame) { if (on) Exit(); else Enter(); return; }
            if (!on) return;

            if (kb.periodKey.wasPressedThisFrame || kb.rightArrowKey.wasPressedThisFrame) Step(1);
            if (kb.commaKey.wasPressedThisFrame || kb.leftArrowKey.wasPressedThisFrame) Step(-1);
            if (kb.pageUpKey.wasPressedThisFrame) StepSpecies(-1);
            if (kb.pageDownKey.wasPressedThisFrame) StepSpecies(1);
            if (kb.nKey.wasPressedThisFrame) NearestAction();
            if (kb.mKey.wasPressedThisFrame) SetMode((Mode)(((int)mode + 1) % 3));
            if (kb.digit1Key.wasPressedThisFrame) SetTime(1f);
            if (kb.digit2Key.wasPressedThisFrame) SetTime(2f);
            if (kb.digit3Key.wasPressedThisFrame) SetTime(4f);
            if (kb.digit4Key.wasPressedThisFrame) SetTime(8f);
            if (kb.digit5Key.wasPressedThisFrame) SetTime(16f);
            if (kb.pKey.wasPressedThisFrame || kb.digit0Key.wasPressedThisFrame) SetTime(timeMul == 0f ? 1f : 0f);

            // unity "yok edilmis" nesne: secim kaybolduysa son odakta kal (atlama yok)
            if (sel == null && selName != "" && selRend.Length > 0) { selRend = new Renderer[0]; }
            if (sel != null && sel.IsDead && !selWasDead) { selWasDead = true; Toast(selName + " died: staying on carcass"); }
            if (Time.unscaledTime >= nextRefresh) { nextRefresh = Time.unscaledTime + 0.3f; Refresh(); }
        }

        void SetMode(Mode m)
        {
            if (m == Mode.Free && cam != null)
            {
                var e = cam.transform.eulerAngles;
                freeYaw = e.y; freeYawPitch = e.x > 180f ? e.x - 360f : e.x;
            }
            mode = m;
            Toast("Camera: " + m);
        }

        Rect Scaled(Rect r, float k) { return new Rect(r.x * k, r.y * k, r.width * k, r.height * k); }
        float UiScale { get { return Mathf.Max(1f, Screen.height / 800f); } }

        bool OverGui(Vector2 mp)
        {
            float k = UiScale;
            Vector2 g = new Vector2(mp.x, Screen.height - mp.y) / k;
            return panelRect.Contains(g) || hudRect.Contains(g);
        }

        void LateUpdate()
        {
            if (!on || cam == null) return;
            var kb = Keyboard.current; var mouse = Mouse.current;
            float dt = Mathf.Max(0.0001f, Time.unscaledDeltaTime);
            if (dt > 0.1f) dt = 0.1f;
            Vector2 mp = mouse != null ? mouse.position.ReadValue() : Vector2.zero;

            Vector2 md = Vector2.zero; float wheel = 0f;
            if (mouse != null)
            {
                if (mouse.leftButton.wasPressedThisFrame) { dragging = true; dragFromGui = OverGui(mp); }
                if (!mouse.leftButton.isPressed) dragging = false;
                bool free = mode == Mode.Free;
                bool look = free ? mouse.rightButton.isPressed : (dragging && !dragFromGui);
                if (look) md = mouse.delta.ReadValue();
                if (!OverGui(mp)) wheel = mouse.scroll.ReadValue().y;
            }

            if (mode == Mode.Free) { FreeFly(kb, md, wheel, dt); return; }

            // ---- takip / orbit
            Vector3 target = FocusPoint();
            float ts = Mathf.Max(1f, timeMul);
            float follow = 0.22f / Mathf.Sqrt(ts);
            focus = Vector3.SmoothDamp(focus, target, ref focusVel, follow, Mathf.Infinity, dt);

            yaw += md.x * 0.22f;
            pitch = Mathf.Clamp(pitch - md.y * 0.18f, -5f, 80f);
            if (Mathf.Abs(wheel) > 0.01f) distScale = Mathf.Clamp(distScale * Mathf.Exp(-wheel * 0.0015f), 0.25f, 6f);

            float wantPitch = pitch, wantMul = 1f;
            if (mode == Mode.Auto)
            {
                shotT -= dt;
                if (shotT <= 0f)
                {
                    shotT = UnityEngine.Random.Range(9f, 15f);
                    int s = UnityEngine.Random.Range(0, 4);
                    shotPitch = s == 0 ? 5f : s == 1 ? 11f : s == 2 ? 22f : 8f;      // alcak aci agirlikli
                    shotDistMul = s == 0 ? 0.7f : s == 1 ? 1f : s == 2 ? 1.5f : 0.85f;
                    shotDrift = UnityEngine.Random.Range(4f, 9f) * (UnityEngine.Random.value < 0.5f ? -1f : 1f);
                }
                yaw += shotDrift * dt * 0.6f;
                pitch = Mathf.Lerp(pitch, shotPitch + Mathf.Sin(Time.unscaledTime * 0.23f) * 3f, 1f - Mathf.Exp(-0.7f * dt));
                wantPitch = pitch; wantMul = shotDistMul;
            }

            float baseDist = Mathf.Max(3f, selSize * 2.6f + 2f);
            float wantDist = baseDist * distScale * wantMul;
            dist = Mathf.SmoothDamp(dist, wantDist, ref distVel, 0.6f, Mathf.Infinity, dt);

            Quaternion rot = Quaternion.Euler(wantPitch, yaw, 0f);
            Vector3 aim = focus;
            Vector3 desired = focus - rot * Vector3.forward * dist;

            // arazi / kaya icine girmeyi engelle: odaktan kameraya sphere-cast
            Vector3 dir = desired - aim;
            float len = dir.magnitude;
            if (len > 0.01f)
            {
                dir /= len;
                float allowed = Clip(aim, dir, len, 0.35f);
                desired = aim + dir * allowed;
            }
            // zeminin ustunde kal
            float gy = GroundY(desired);
            float minY = gy + 0.55f;
            if (desired.y < minY) desired.y = minY;

            Vector3 pos = Vector3.SmoothDamp(cam.transform.position, desired, ref camVel, 0.18f / Mathf.Sqrt(ts), Mathf.Infinity, dt);
            if (pos.y < minY - 0.2f) pos.y = Mathf.Max(pos.y, GroundY(pos) + 0.5f);
            Quaternion look2 = Quaternion.LookRotation((aim + Vector3.up * selSize * 0.05f - pos).normalized, Vector3.up);
            cam.transform.position = pos;
            cam.transform.rotation = Quaternion.Slerp(cam.transform.rotation, look2, 1f - Mathf.Exp(-9f * dt));
        }

        bool Ignored(Collider c)
        {
            if (c == null || c.isTrigger) return true;
            if (c.GetComponentInParent<PrimalPrey>() != null) return true;
            if (c.GetComponentInParent<PrimalCarcass>() != null) return true;
            if (c.GetComponentInParent<PrimalPlayer>() != null) return true;
            if (c.GetComponentInParent<Rigidbody>() != null && c.attachedRigidbody != null && !c.attachedRigidbody.isKinematic) return true; // ragdoll / etler
            return false;
        }

        float Clip(Vector3 from, Vector3 dir, float len, float radius)
        {
            int n = Physics.SphereCastNonAlloc(from, radius, dir, hits, len, ~0, QueryTriggerInteraction.Ignore);
            float best = len;
            for (int i = 0; i < n; i++)
            {
                if (Ignored(hits[i].collider)) continue;
                if (hits[i].distance <= 0.0001f) continue;
                if (hits[i].distance < best) best = hits[i].distance;
            }
            return Mathf.Max(best - 0.1f, Mathf.Min(1.5f, len));
        }

        float GroundY(Vector3 p)
        {
            float best = float.NegativeInfinity;
            var t = Terrain.activeTerrain;
            if (t != null) best = t.SampleHeight(p) + t.transform.position.y;
            Vector3 o = p + Vector3.up * 40f;
            int n = Physics.RaycastNonAlloc(o, Vector3.down, hits, 140f, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                if (Ignored(hits[i].collider)) continue;
                if (hits[i].point.y > best && hits[i].point.y < p.y + 40f) best = hits[i].point.y;
            }
            return float.IsNegativeInfinity(best) ? p.y - 1f : best;
        }

        void FreeFly(Keyboard kb, Vector2 md, float wheel, float dt)
        {
            freeYaw += md.x * 0.2f;
            freeYawPitch = Mathf.Clamp(freeYawPitch - md.y * 0.2f, -89f, 89f);
            Quaternion rot = Quaternion.Euler(freeYawPitch, freeYaw, 0f);
            Vector3 mv = Vector3.zero;
            if (kb != null)
            {
                if (kb.wKey.isPressed) mv += Vector3.forward;
                if (kb.sKey.isPressed) mv += Vector3.back;
                if (kb.dKey.isPressed) mv += Vector3.right;
                if (kb.aKey.isPressed) mv += Vector3.left;
                if (kb.spaceKey.isPressed) mv += Vector3.up * 0.8f;
                if (kb.leftCtrlKey.isPressed) mv += Vector3.down * 0.8f;
            }
            float speed = 14f * (kb != null && kb.leftShiftKey.isPressed ? 4f : 1f);
            Vector3 p = cam.transform.position + rot * mv * speed * dt;
            if (Mathf.Abs(wheel) > 0.01f) p += rot * Vector3.forward * wheel * 0.02f;
            float gy = GroundY(p);
            if (p.y < gy + 0.5f) p.y = gy + 0.5f;
            cam.transform.position = p;
            cam.transform.rotation = rot;
        }

        // ---------------------------------------------------------------- OnGUI
        void InitStyles()
        {
            if (sRow != null) return;
            white = Texture2D.whiteTexture;
            sRow = new GUIStyle(GUI.skin.button) { alignment = TextAnchor.MiddleLeft, fontSize = 12, richText = true, fixedHeight = 20 };
            sRowSel = new GUIStyle(sRow) { fontStyle = FontStyle.Bold };
            sHead = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, richText = true };
            sSmall = new GUIStyle(GUI.skin.label) { fontSize = 11, richText = true, wordWrap = true };
            sBox = new GUIStyle(GUI.skin.box);
        }

        void OnGUI()
        {
            if (!on) return;
            InitStyles();
            float k = UiScale;
            var old = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(k, k, 1f));
            float sw = Screen.width / k, sh = Screen.height / k;
            panelRect.height = Mathf.Min(sh - 56f, 700f);
            hudRect.x = sw - hudRect.width - 8f;

            // ---- panel
            GUI.Box(panelRect, GUIContent.none);
            GUILayout.BeginArea(new Rect(panelRect.x + 6, panelRect.y + 4, panelRect.width - 12, panelRect.height - 8));
            GUILayout.Label("SPECTATOR  <color=#aaa>F1 exit | ,/. animal | PgUp/PgDn species | N action | M mode | 1-5 speed | P pause</color>", sHead);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Cam:", GUILayout.Width(34));
            for (int i = 0; i < 3; i++)
                if (GUILayout.Toggle(mode == (Mode)i, ((Mode)i).ToString(), GUI.skin.button)) { if (mode != (Mode)i) SetMode((Mode)i); }
            if (GUILayout.Button("Nearest action (N)")) NearestAction();
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("Time:", GUILayout.Width(34));
            float[] ts = { 0f, 1f, 2f, 4f, 8f, 16f };
            string[] tl = { "Pause", "1x", "2x", "4x", "8x", "16x" };
            for (int i = 0; i < ts.Length; i++)
                if (GUILayout.Toggle(Mathf.Approximately(timeMul, ts[i]), tl[i], GUI.skin.button)) { if (!Mathf.Approximately(timeMul, ts[i])) SetTime(ts[i]); }
            GUILayout.EndHorizontal();

            // tur filtresi
            var labels = new List<string>();
            int total = 0; foreach (var kv in speciesCount) total += kv.Value;
            labels.Add("All (" + total + ")");
            for (int i = 0; i < speciesNames.Count; i++) labels.Add(speciesNames[i] + " (" + speciesCount[speciesNames[i]] + ")");
            int cur = GUILayout.SelectionGrid(speciesFilter + 1, labels.ToArray(), 3, sRow);
            if (cur - 1 != speciesFilter) { speciesFilter = cur - 1; Refresh(); scroll = Vector2.zero; }

            GUILayout.Label(rows.Count + " animals" + (sel != null && sel.IsDead ? "   <color=#f66>[selected is dead: following carcass]</color>" : ""), sSmall);
            scroll = GUILayout.BeginScrollView(scroll);
            string lastSp = null;
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                if (r.p == null) continue;
                if (r.species != lastSp) { lastSp = r.species; GUILayout.Label("<color=#fc6>" + r.species + "</color>", sSmall); }
                bool isSel = r.p == sel;
                if (GUILayout.Button((isSel ? "> " : "  ") + r.text, isSel ? sRowSel : sRow)) Select(r.p);
            }
            GUILayout.EndScrollView();
            if (Time.unscaledTime < toastUntil) GUILayout.Label("<color=#9f9>" + toast + "</color>", sSmall);
            GUILayout.EndArea();

            // ---- HUD (saat + secili hayvan ihtiyaclari)
            DrawHud();
            GUI.matrix = old;
        }

        void Bar(Rect r, float v, Color c)
        {
            var o = GUI.color;
            GUI.color = new Color(0, 0, 0, 0.6f); GUI.DrawTexture(r, white);
            GUI.color = c; GUI.DrawTexture(new Rect(r.x, r.y, r.width * Mathf.Clamp01(v), r.height), white);
            GUI.color = o;
        }

        void DrawHud()
        {
            float hour = -1f;
            try
            {
                var t = Type.GetType("Primal.Gameplay.PrimalEcology");
                if (t != null)
                {
                    var m = t.GetProperty("Hour", BindingFlags.Public | BindingFlags.Static);
                    if (m != null) hour = (float)m.GetValue(null, null);
                }
            }
            catch (Exception) { hour = -1f; }
            string clock = hour < 0f ? "--:--" : Mathf.FloorToInt(hour).ToString("00") + ":" + Mathf.FloorToInt((hour % 1f) * 60f).ToString("00");
            GUI.Box(hudRect, GUIContent.none);
            GUILayout.BeginArea(new Rect(hudRect.x + 8, hudRect.y + 4, hudRect.width - 16, hudRect.height - 8));
            GUILayout.Label("Clock " + clock + "   <color=#fc6>" + (timeMul == 0f ? "PAUSED" : timeMul + "x") + "</color>   " + (1f / Mathf.Max(0.0001f, Time.unscaledDeltaTime)).ToString("0") + " fps", sHead);
            if (sel != null)
            {
                GUILayout.Label(SpeciesOf(sel) + (sel.IsDead ? " [dead]" : "") + "  " + Activity(sel), sSmall);
                NeedLine("Hunger", F(sel, "Hunger", float.NaN), new Color(0.9f, 0.5f, 0.2f));
                NeedLine("Thirst", F(sel, "Thirst", float.NaN), new Color(0.3f, 0.65f, 1f));
                NeedLine("Fatigue", F(sel, "Fatigue", float.NaN), new Color(0.7f, 0.5f, 0.9f));
                NeedLine("HP", F(sel, "Health01", float.NaN), new Color(0.9f, 0.25f, 0.25f));
            }
            else GUILayout.Label("No animal selected", sSmall);
            GUILayout.EndArea();
        }

        void NeedLine(string n, float v, Color c)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(n, sSmall, GUILayout.Width(52));
            Rect r = GUILayoutUtility.GetRect(110, 12);
            r.y += 5;
            if (float.IsNaN(v)) GUILayout.Label("-", sSmall);
            else { Bar(r, v, c); GUILayout.Label(Mathf.RoundToInt(v * 100f) + "%", sSmall); }
            GUILayout.EndHorizontal();
        }

        // ---------------------------------------------------------------- test yardimcilari
        /// <summary>Gozlemci kamerasini PNG'ye render eder (IMGUI haric).</summary>
        public static bool Shot(string path, int w, int h)
        {
            if (I == null || I.cam == null) return false;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            var prev = I.cam.targetTexture;
            I.cam.targetTexture = rt;
            I.cam.Render();
            I.cam.targetTexture = prev;
            var old = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = old;
            System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.Destroy(tex); rt.Release(); UnityEngine.Object.Destroy(rt);
            return true;
        }

        public static void TestToggle() { if (I != null) { if (I.on) I.Exit(); else I.Enter(); } }
        public static void TestSpecies(int dir) { if (I != null && I.on) I.StepSpecies(dir); }
        public static void TestNext(int dir) { if (I != null && I.on) I.Step(dir); }
        public static void TestAction() { if (I != null && I.on) I.NearestAction(); }
        public static void TestTime(float m) { if (I != null && I.on) I.SetTime(m); }
        public static void TestMode(int m) { if (I != null && I.on) I.SetMode((Mode)m); }
        public static string TestInfo() { return I == null ? "none" : "on=" + I.on + " sel=" + (I.sel != null ? I.SpeciesOf(I.sel) + "/" + Activity(I.sel) : "-") + " rows=" + I.rows.Count + " mode=" + I.mode; }
    }
}
