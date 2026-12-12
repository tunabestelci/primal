using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Primal.Gameplay
{
    /// <summary>
    /// Sade arayuz: nisangah, mizrak guc halkasi, isabet isareti, ziplayan hasar sayilari, av bildirimi.
    /// Tum gorseller kodla uretilir (doku dosyasi gerekmez).
    /// </summary>
    public class PrimalHud : MonoBehaviour
    {
        static PrimalHud inst;
        /// <summary>Var olan HUD (yoksa olusturmaz).</summary>
        public static PrimalHud Current { get { return inst; } }
        public static PrimalHud I
        {
            get
            {
                if (inst == null)
                {
                    inst = FindAnyObjectByType<PrimalHud>();
                    if (inst == null) inst = new GameObject("PrimalHud").AddComponent<PrimalHud>();
                }
                return inst;
            }
        }

        [Range(0, 1)] public float Charge;      // mizrak atici yazar
        public bool ShowCrosshair = true;

        RectTransform canvasRect;
        Image dot, ring, ringBack;
        Image[] marker = new Image[4];
        float markerTime = -10f, markerStrength;
        Text toast, counter, prompt, carryText, healthText, trackInfo;
        Image healthBack, healthFill, vignette, carryBack, carryFill;
        float toastTime = -10f;
        int kills, money, sold;
        float damageFlash;
        Color toastColor = new Color(1f, 0.93f, 0.7f);

        /// <summary>Etkilesim istemi (her kare yazilir, bos ise gizli).</summary>
        [System.NonSerialized] public string PromptText;
        /// <summary>Bakilan izin bilgisi (iz sistemi yazar).</summary>
        [System.NonSerialized] public string TrackText;
        /// <summary>Tasima paneli: ad + agirlik, guc orani (0-1+), bos ise gizli.</summary>
        [System.NonSerialized] public string CarryLabel;
        [System.NonSerialized] public float CarryRatio;
        [System.NonSerialized] public float Health01 = 1f;
        Font font;
        Sprite circleSprite, ringSprite, rectSprite;

        class Popup { public Text Text; public Vector3 World; public float Born; public float Size; public Vector3 Drift; }
        readonly List<Popup> popups = new List<Popup>();
        readonly Stack<Text> textPool = new Stack<Text>();

        void Awake()
        {
            if (inst != null && inst != this) { Destroy(gameObject); return; }
            inst = this;
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            circleSprite = MakeSprite(64, false);
            ringSprite = MakeSprite(128, true);
            rectSprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f));
            Build();
        }

        void Build()
        {
            var cgo = new GameObject("HUD Canvas", typeof(Canvas), typeof(CanvasScaler));
            cgo.transform.SetParent(transform, false);
            var canvas = cgo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            var scaler = cgo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            canvasRect = cgo.GetComponent<RectTransform>();

            ringBack = MakeImage("RingBack", ringSprite, 74, new Color(0, 0, 0, 0.18f));
            ring = MakeImage("Ring", ringSprite, 74, Color.white);
            ring.type = Image.Type.Filled;
            ring.fillMethod = Image.FillMethod.Radial360;
            ring.fillOrigin = (int)Image.Origin360.Top;
            ring.fillClockwise = true;
            dot = MakeImage("Dot", circleSprite, 9, Color.white);
            var sh = dot.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0, 0, 0, 0.5f);
            sh.effectDistance = new Vector2(1, -1);

            for (int i = 0; i < 4; i++)
            {
                var m = MakeImage("Hit" + i, rectSprite, 1, Color.white);
                m.rectTransform.sizeDelta = new Vector2(5, 18);
                m.rectTransform.localRotation = Quaternion.Euler(0, 0, 45f + 90f * i);
                marker[i] = m;
            }

            toast = MakeText("Toast", 54, TextAnchor.MiddleCenter);
            toast.rectTransform.anchorMin = toast.rectTransform.anchorMax = new Vector2(0.5f, 0.72f);
            toast.rectTransform.sizeDelta = new Vector2(1200, 100);
            toast.text = "";

            counter = MakeText("Counter", 34, TextAnchor.UpperLeft);
            counter.rectTransform.anchorMin = counter.rectTransform.anchorMax = new Vector2(0, 1);
            counter.rectTransform.pivot = new Vector2(0, 1);
            counter.rectTransform.anchoredPosition = new Vector2(36, -28);
            counter.rectTransform.sizeDelta = new Vector2(600, 60);
            counter.text = "Kabuk: 0";

            prompt = MakeText("Prompt", 30, TextAnchor.MiddleCenter);
            prompt.rectTransform.anchorMin = prompt.rectTransform.anchorMax = new Vector2(0.5f, 0.42f);
            prompt.rectTransform.sizeDelta = new Vector2(1000, 60);

            trackInfo = MakeText("TrackInfo", 26, TextAnchor.MiddleCenter);
            trackInfo.rectTransform.anchorMin = trackInfo.rectTransform.anchorMax = new Vector2(0.5f, 0.36f);
            trackInfo.rectTransform.sizeDelta = new Vector2(1400, 50);

            // tasima paneli (alt orta)
            carryBack = MakeImage("CarryBack", rectSprite, 1, new Color(0.1f, 0.06f, 0.03f, 0.55f));
            carryBack.rectTransform.anchorMin = carryBack.rectTransform.anchorMax = new Vector2(0.5f, 0f);
            carryBack.rectTransform.anchoredPosition = new Vector2(0, 120);
            carryBack.rectTransform.sizeDelta = new Vector2(520, 22);
            carryFill = MakeImage("CarryFill", rectSprite, 1, new Color(0.55f, 0.85f, 0.35f));
            carryFill.rectTransform.anchorMin = carryFill.rectTransform.anchorMax = new Vector2(0.5f, 0f);
            carryFill.rectTransform.pivot = new Vector2(0f, 0.5f);
            carryFill.rectTransform.anchoredPosition = new Vector2(-256, 120);
            carryFill.rectTransform.sizeDelta = new Vector2(512, 14);
            carryText = MakeText("CarryText", 30, TextAnchor.MiddleCenter);
            carryText.rectTransform.anchorMin = carryText.rectTransform.anchorMax = new Vector2(0.5f, 0f);
            carryText.rectTransform.anchoredPosition = new Vector2(0, 160);
            carryText.rectTransform.sizeDelta = new Vector2(1000, 50);

            // can (alt sol)
            healthBack = MakeImage("HealthBack", rectSprite, 1, new Color(0.1f, 0.05f, 0.03f, 0.55f));
            healthBack.rectTransform.anchorMin = healthBack.rectTransform.anchorMax = new Vector2(0f, 0f);
            healthBack.rectTransform.pivot = new Vector2(0f, 0f);
            healthBack.rectTransform.anchoredPosition = new Vector2(36, 36);
            healthBack.rectTransform.sizeDelta = new Vector2(330, 26);
            healthFill = MakeImage("HealthFill", rectSprite, 1, new Color(0.9f, 0.32f, 0.25f));
            healthFill.rectTransform.anchorMin = healthFill.rectTransform.anchorMax = new Vector2(0f, 0f);
            healthFill.rectTransform.pivot = new Vector2(0f, 0f);
            healthFill.rectTransform.anchoredPosition = new Vector2(40, 40);
            healthFill.rectTransform.sizeDelta = new Vector2(322, 18);
            healthText = MakeText("HealthText", 26, TextAnchor.LowerLeft);
            healthText.rectTransform.anchorMin = healthText.rectTransform.anchorMax = new Vector2(0f, 0f);
            healthText.rectTransform.pivot = new Vector2(0f, 0f);
            healthText.rectTransform.anchoredPosition = new Vector2(40, 66);
            healthText.rectTransform.sizeDelta = new Vector2(300, 40);
            healthText.text = "Can";

            // hasar kizarmasi (tam ekran)
            vignette = MakeImage("Vignette", MakeVignette(), 1, new Color(0.75f, 0.05f, 0.03f, 0f));
            vignette.rectTransform.anchorMin = Vector2.zero;
            vignette.rectTransform.anchorMax = Vector2.one;
            vignette.rectTransform.sizeDelta = Vector2.zero;
            vignette.transform.SetAsFirstSibling();
        }

        static Sprite MakeVignette()
        {
            int res = 128;
            var tex = new Texture2D(res, res, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            var px = new Color32[res * res];
            for (int y = 0; y < res; y++)
                for (int x = 0; x < res; x++)
                {
                    float dx = (x - res * 0.5f) / (res * 0.5f), dy = (y - res * 0.5f) / (res * 0.5f);
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1.35f, d));
                    px[y * res + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            tex.SetPixels32(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, res, res), new Vector2(0.5f, 0.5f));
        }

        Image MakeImage(string n, Sprite s, float size, Color c)
        {
            var go = new GameObject(n, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(canvasRect, false);
            var img = go.GetComponent<Image>();
            img.sprite = s;
            img.color = c;
            img.raycastTarget = false;
            img.rectTransform.sizeDelta = new Vector2(size, size);
            return img;
        }

        Text MakeText(string n, int size, TextAnchor anchor)
        {
            var go = new GameObject(n, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(canvasRect, false);
            var t = go.GetComponent<Text>();
            t.font = font;
            t.fontSize = size;
            t.fontStyle = FontStyle.Bold;
            t.alignment = anchor;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            var o = go.AddComponent<Outline>();
            o.effectColor = new Color(0.12f, 0.07f, 0.04f, 0.9f);
            o.effectDistance = new Vector2(2.5f, -2.5f);
            var s = go.AddComponent<Shadow>();
            s.effectColor = new Color(0, 0, 0, 0.35f);
            s.effectDistance = new Vector2(0, -5);
            return t;
        }

        static Sprite MakeSprite(int res, bool ring)
        {
            var tex = new Texture2D(res, res, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            float c = (res - 1) * 0.5f;
            float outer = res * 0.5f - 1f;
            float inner = outer - res * 0.085f;
            var px = new Color32[res * res];
            for (int y = 0; y < res; y++)
                for (int x = 0; x < res; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                    float a = Mathf.Clamp01(outer - d + 0.5f);
                    if (ring) a *= Mathf.Clamp01(d - inner + 0.5f);
                    px[y * res + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            tex.SetPixels32(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, res, res), new Vector2(0.5f, 0.5f), 100f);
        }

        // ------------------------------------------------------------ olaylar

        /// <summary>Isabet isareti (X). Kafa vurusunda turuncu ve buyuk.</summary>
        public static void HitMarker(bool strong)
        {
            var h = I;
            h.markerTime = Time.unscaledTime;
            h.markerStrength = strong ? 1f : 0.6f;
        }

        public static void DamageNumber(Vector3 world, float amount, bool crit)
        {
            var h = I;
            var t = h.textPool.Count > 0 ? h.textPool.Pop() : h.MakeText("Dmg", 52, TextAnchor.MiddleCenter);
            t.gameObject.SetActive(true);
            t.rectTransform.sizeDelta = new Vector2(400, 90);
            int v = Mathf.Max(1, Mathf.RoundToInt(amount));
            t.text = crit ? v + "!" : v.ToString();
            t.color = crit ? new Color(1f, 0.55f, 0.15f) : new Color(1f, 0.96f, 0.85f);
            h.popups.Add(new Popup
            {
                Text = t, World = world, Born = Time.unscaledTime, Size = crit ? 1.45f : 1f,
                Drift = new Vector3(Random.Range(-0.6f, 0.6f), 0, Random.Range(-0.6f, 0.6f))
            });
        }

        public static void Label(Vector3 world, string text, Color color, float size = 0.8f)
        {
            var h = I;
            var t = h.textPool.Count > 0 ? h.textPool.Pop() : h.MakeText("Dmg", 52, TextAnchor.MiddleCenter);
            t.gameObject.SetActive(true);
            t.rectTransform.sizeDelta = new Vector2(500, 90);
            t.text = text;
            t.color = color;
            h.popups.Add(new Popup { Text = t, World = world, Born = Time.unscaledTime, Size = size, Drift = Vector3.zero });
        }

        public static int Money { get { return I.money; } }

        /// <summary>Kabuk harca (yetenek satin alma vb.). Yetmezse false, hic harcamaz.</summary>
        public static bool Spend(int amount)
        {
            var h = I;
            if (amount < 0 || h.money < amount) return false;
            h.money -= amount;
            h.RefreshCounter();
            return true;
        }

        public static void Toast(string text, Color color)
        {
            var h = I;
            h.toast.text = text;
            h.toastColor = color;
            h.toastTime = Time.unscaledTime;
        }

        /// <summary>Kisa ipucu mesaji (ornegin kesim sirasi uyarisi).</summary>
        public static void Hint(string text)
        {
            Toast(text, new Color(1f, 0.82f, 0.55f));
        }

        /// <summary>Hayvan oldu: para henuz yok, sunaga tasinmali.</summary>
        public static void Kill(string animalName, float weightKg)
        {
            var h = I;
            h.kills++;
            Toast(animalName + " avlandı!  (" + Mathf.RoundToInt(weightKg) + " kg)  →  Sunağa taşı", new Color(1f, 0.93f, 0.7f));
            h.RefreshCounter();
        }

        /// <summary>Sunakta satildi.</summary>
        public static void Sold(string animalName, int value)
        {
            var h = I;
            h.sold++;
            h.money += value;
            Toast(animalName + " satıldı!  +" + value + " Kabuk", new Color(1f, 0.85f, 0.35f));
            h.RefreshCounter();
        }

        public static void Damage(float amount01)
        {
            var h = I;
            h.damageFlash = Mathf.Clamp01(h.damageFlash + 0.35f + amount01);
        }

        void RefreshCounter()
        {
            counter.text = "Kabuk: " + money + "    Av: " + kills + "    Satılan: " + sold;
        }

        // ------------------------------------------------------------ guncelleme

        void LateUpdate()
        {
            float now = Time.unscaledTime;

            // nisangah + guc halkasi
            dot.enabled = ShowCrosshair;
            float c = Charge;
            bool full = c >= 0.999f;
            ring.fillAmount = c;
            float pulse = full ? 1f + 0.08f * Mathf.Sin(now * 22f) : 1f;
            ring.rectTransform.localScale = Vector3.one * (0.75f + 0.25f * c) * pulse;
            ringBack.rectTransform.localScale = ring.rectTransform.localScale;
            ring.color = Color.Lerp(new Color(1, 1, 1, 0.9f), new Color(1f, 0.62f, 0.2f, 1f), full ? 1f : c * 0.4f);
            ring.enabled = ringBack.enabled = c > 0.01f && ShowCrosshair;

            // isabet isareti
            float mt = (now - markerTime) / 0.22f;
            for (int i = 0; i < 4; i++)
            {
                var m = marker[i];
                bool on = mt < 1f;
                m.enabled = on;
                if (!on) continue;
                float a = 1f - mt;
                float dist = 14f + 16f * mt * markerStrength + 6f * markerStrength;
                float ang = (45f + 90f * i) * Mathf.Deg2Rad;
                m.rectTransform.anchoredPosition = new Vector2(-Mathf.Sin(ang), Mathf.Cos(ang)) * dist;
                m.rectTransform.sizeDelta = new Vector2(5f, 14f + 10f * markerStrength);
                m.color = markerStrength > 0.9f ? new Color(1f, 0.55f, 0.15f, a) : new Color(1, 1, 1, a);
            }

            // bildirim
            float tt = now - toastTime;
            if (tt < 2.4f)
            {
                float pop = tt < 0.18f ? Mathf.Lerp(0.3f, 1.25f, tt / 0.18f) : Mathf.Lerp(1.25f, 1f, Mathf.Clamp01((tt - 0.18f) / 0.12f));
                toast.rectTransform.localScale = Vector3.one * pop;
                var col = toastColor;
                col.a = 1f - Mathf.Clamp01((tt - 1.8f) / 0.6f);
                toast.color = col;
                toast.enabled = true;
            }
            else toast.enabled = false;

            // istem
            trackInfo.enabled = !string.IsNullOrEmpty(TrackText);
            if (trackInfo.enabled) { trackInfo.text = TrackText; trackInfo.color = new Color(1f, 0.82f, 0.55f, 0.95f); }
            prompt.enabled = !string.IsNullOrEmpty(PromptText);
            if (prompt.enabled) { prompt.text = PromptText; prompt.color = new Color(1f, 0.96f, 0.85f, 0.95f); }

            // tasima
            bool carrying = !string.IsNullOrEmpty(CarryLabel);
            carryBack.enabled = carryFill.enabled = carryText.enabled = carrying;
            if (carrying)
            {
                carryText.text = CarryLabel;
                float r = Mathf.Clamp01(CarryRatio);
                carryFill.rectTransform.sizeDelta = new Vector2(512f * r, 14f);
                bool ok = CarryRatio >= 1f;
                carryFill.color = ok ? new Color(0.55f, 0.85f, 0.35f) : Color.Lerp(new Color(0.95f, 0.3f, 0.2f), new Color(1f, 0.6f, 0.2f), 0.5f + 0.5f * Mathf.Sin(now * 8f));
                carryText.color = ok ? new Color(1f, 0.96f, 0.85f) : new Color(1f, 0.6f, 0.45f);
            }

            // can
            healthFill.rectTransform.sizeDelta = new Vector2(322f * Mathf.Clamp01(Health01), 18f);
            healthFill.color = Color.Lerp(new Color(0.95f, 0.2f, 0.15f), new Color(0.55f, 0.85f, 0.35f), Health01);
            damageFlash = Mathf.Max(0f, damageFlash - Time.unscaledDeltaTime * 1.4f);
            float low = Mathf.Clamp01((0.35f - Health01) / 0.35f) * (0.25f + 0.1f * Mathf.Sin(now * 5f));
            vignette.color = new Color(0.75f, 0.05f, 0.03f, Mathf.Max(damageFlash * 0.8f, low));

            // hasar sayilari
            var cam = Camera.main;
            for (int i = popups.Count - 1; i >= 0; i--)
            {
                var p = popups[i];
                float age = now - p.Born;
                if (age > 1.1f || cam == null)
                {
                    p.Text.gameObject.SetActive(false);
                    textPool.Push(p.Text);
                    popups.RemoveAt(i);
                    continue;
                }
                Vector3 w = p.World + Vector3.up * (0.4f + 1.1f * (1f - Mathf.Exp(-age * 3f))) + p.Drift * age;
                Vector3 sp = cam.WorldToScreenPoint(w);
                if (sp.z < 0.1f) { p.Text.enabled = false; continue; }
                p.Text.enabled = true;
                Vector2 local;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, sp, null, out local);
                p.Text.rectTransform.anchoredPosition = local;
                float pop = age < 0.09f ? Mathf.Lerp(0.2f, 1.5f, age / 0.09f) : Mathf.Lerp(1.5f, 1f, Mathf.Clamp01((age - 0.09f) / 0.12f));
                float distScale = Mathf.Clamp(14f / Mathf.Max(1f, sp.z), 0.55f, 1.3f);
                p.Text.rectTransform.localScale = Vector3.one * pop * p.Size * distScale;
                var col = p.Text.color;
                col.a = 1f - Mathf.Clamp01((age - 0.7f) / 0.4f);
                p.Text.color = col;
            }
        }
    }
}
