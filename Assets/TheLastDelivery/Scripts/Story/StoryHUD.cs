using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace TheLastDelivery
{
    /// <summary>
    /// Hikâye için ekran yazıları: sol üstte görev listesi, altta altyazılar, ekranı karartma,
    /// gece başlık kartı ("THURSDAY") ve kâğıt not. Hepsi oyuncu kamerasına çizilir, yani PS2 efektli görünür.
    /// </summary>
    public class StoryHUD : MonoBehaviour
    {
        public Camera targetCamera;

        Font font;
        Text objectivesText, subtitleText, choiceText, titleText, titleSubText, centerText, noteText, noteHint;
        Image fadeImage;
        GameObject notePanel, progressPanel;
        RawImage hideOverlay;
        Texture2D bedTexture, closetTexture;
        RectTransform progressFill;
        Text progressText;
        float fade = 1f; // Oyun karanlıkta başlar; NightDirector açar.
        float subtitleTimer;
        string lastSubtitle = "";
        float lastSubtitleEnd = -99f;

        public float FadeAmount => fade;

        /// <summary>Son Choose çağrısında seçilen seçeneğin sırası (0'dan).</summary>
        public int ChoiceResult { get; private set; } = -1;
        public bool Choosing { get; private set; }

        void Awake()
        {
            if (targetCamera == null) targetCamera = Camera.main;
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Build();
        }

        void Update()
        {
            if (subtitleTimer > 0f)
            {
                subtitleTimer -= Time.deltaTime;
                if (subtitleTimer <= 0f) subtitleText.text = "";
            }
            fadeImage.color = new Color(0f, 0f, 0f, fade);
        }

        // ---------------------------------------------------------------- Görevler

        public void SetObjectives(string text) => objectivesText.text = text;

        // ---------------------------------------------------------------- Altyazı

        /// <summary>Konuşma satırı gösterir ve okunacak kadar bekler.</summary>
        /// <summary>Ekranda şu an bir altyazı var mı (iç monolog araya girmesin diye).</summary>
        public bool SubtitleActive => subtitleTimer > 0f;

        public IEnumerator Say(string speaker, string line, float seconds = -1f)
        {
            if (seconds < 0f) seconds = 1.4f + line.Length * 0.055f;
            ShowSubtitle(speaker, line, seconds);
            yield return new WaitForSeconds(seconds + 0.25f);
        }

        public void ShowSubtitle(string speaker, string line, float seconds)
        {
            string color = speaker == "Daniel" ? "#e8b26a" : speaker == "Ethan" ? "#9cc6ff" : "#d8d8d8";
            subtitleText.text = string.IsNullOrEmpty(speaker) ? line : "<color=" + color + ">" + speaker + ":</color> " + line;
            subtitleTimer = seconds;
            lastSubtitle = subtitleText.text;
            lastSubtitleEnd = Time.time + seconds;
            // Ethan konuşunca kelimeleri anlaşılmayan bir mırıltı duyulur; ne dediği altyazıda.
            VoiceBabble.Speak(speaker, line, seconds);
        }

        // ---------------------------------------------------------------- Diyalog seçimi

        /// <summary>
        /// Ethan'ın cevap seçeneklerini gösterir; oyuncu 1/2/3'e basana kadar bekler.
        /// Karşı tarafın son sözü (soru) seçim bitene kadar ekranda kalır. Sonuç ChoiceResult'ta.
        /// </summary>
        public IEnumerator Choose(string[] options)
        {
            ChoiceResult = -1;
            Choosing = true;
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < options.Length; i++)
            {
                string option = options[i].Trim('.', ' ').Length == 0 ? "<i>(Say nothing)</i>" : options[i];
                sb.Append("<color=#9cc6ff>[").Append(i + 1).Append("]</color>  ").Append(option);
                if (i < options.Length - 1) sb.Append('\n');
            }
            choiceText.text = sb.ToString();
            // Az önce sorulan soru seçim bitene kadar ekranda kalsın (ses tekrar çalmaz).
            if (Time.time - lastSubtitleEnd < 2f)
            {
                subtitleText.text = lastSubtitle;
                subtitleTimer = 0.5f;
            }
            yield return null;
            while (ChoiceResult < 0)
            {
                int k = GameInput.ChoicePressed();
                if (k >= 0 && k < options.Length) ChoiceResult = k;
                if (subtitleTimer > 0f) subtitleTimer = Mathf.Max(subtitleTimer, 0.5f); // soru ekranda kalsın
                yield return null;
            }
            choiceText.text = "";
            Choosing = false;
            if (subtitleText != null) subtitleText.text = "";
            subtitleTimer = 0f;
        }

        // ---------------------------------------------------------------- Kararma ve başlıklar

        public IEnumerator FadeTo(float target, float seconds)
        {
            float start = fade;
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                fade = Mathf.Lerp(start, target, t / seconds);
                yield return null;
            }
            fade = target;
        }

        public void SetFade(float value) => fade = value;

        public void ShowTitle(string title, string subtitle)
        {
            titleText.text = title;
            titleSubText.text = subtitle;
        }

        public void HideTitle() => ShowTitle("", "");

        /// <summary>Ekran kararıkken ortada kısa yazı ("You finish your homework.").</summary>
        public void SetCenterText(string text) => centerText.text = text;

        // ---------------------------------------------------------------- İlerleme çubuğu

        /// <summary>Ev işi yapılırken altta "Doing homework..." yazısı ve dolan çubuk.</summary>
        public void SetProgress(string label, float amount)
        {
            progressPanel.SetActive(true);
            progressText.text = label;
            progressFill.sizeDelta = new Vector2(196f * Mathf.Clamp01(amount), 6f);
        }

        public void HideProgress() => progressPanel.SetActive(false);

        // ---------------------------------------------------------------- Saklanma görüntüsü

        /// <summary>0 = yatak altı (üstü karanlık), 1 = dolap (kapak aralıkları), -1 = kapalı.</summary>
        public void SetHideOverlay(int kind)
        {
            if (kind < 0)
            {
                hideOverlay.gameObject.SetActive(false);
                return;
            }
            if (bedTexture == null) bedTexture = MakeBedTexture();
            if (closetTexture == null) closetTexture = MakeClosetTexture();
            hideOverlay.texture = kind == 0 ? bedTexture : closetTexture;
            hideOverlay.gameObject.SetActive(true);
        }

        static Texture2D NewMask(int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            return tex;
        }

        static float Vignette(float u, float v, float strength)
        {
            float dx = (u - 0.5f) * 2f, dy = (v - 0.5f) * 2f;
            return Mathf.Clamp01((dx * dx + dy * dy - 0.35f) * strength);
        }

        // Yatak altı: üstte yatağın karanlık alt yüzü ve tahta çıtalar, kenarlarda karanlık, alt tarafta zemin açık.
        static Texture2D MakeBedTexture()
        {
            const int w = 128, h = 96;
            var tex = NewMask(w, h);
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = x / (float)w, v = y / (float)h;
                // Yatağın kenarı: hafif dalgalı çizgi; üstü tamamen karanlık.
                float edge = 0.62f + Mathf.Sin(u * 9f) * 0.012f + Mathf.Sin(u * 31f + 1f) * 0.006f;
                float a = v > edge ? 1f : Mathf.Clamp01((v - edge + 0.06f) / 0.06f) * 0.85f;
                // Yanlarda yatak ayakları.
                if ((u < 0.06f || u > 0.94f) && v > 0.18f) a = 1f;
                a = Mathf.Max(a, Vignette(u, v, 1.6f));
                // Aşağıda yerdeki toz ve gölge.
                a = Mathf.Max(a, Mathf.Clamp01((0.08f - v) / 0.08f) * 0.6f);
                px[y * w + x] = new Color32(0, 0, 0, (byte)(Mathf.Clamp01(a) * 255));
            }
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }

        // Dolap: yatay panjur aralıkları; aralıklardan oda görünür.
        static Texture2D MakeClosetTexture()
        {
            const int w = 128, h = 96;
            var tex = NewMask(w, h);
            var px = new Color32[w * h];
            const int slats = 9;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = x / (float)w, v = y / (float)h;
                float s = v * slats % 1f;
                float a = s < 0.52f ? 1f : (s < 0.58f ? 0.7f : 0.08f); // çıta, çıtanın kenarı, aralık
                if (u < 0.12f || u > 0.88f) a = 1f; // kapak çerçevesi
                a = Mathf.Max(a, Vignette(u, v, 1.2f));
                px[y * w + x] = new Color32(0, 0, 0, (byte)(Mathf.Clamp01(a) * 255));
            }
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }

        // ---------------------------------------------------------------- Not

        /// <summary>Kâğıt notu gösterir; oyuncu E veya Q'ya basana kadar bekler.</summary>
        public IEnumerator ShowNote(string text)
        {
            noteText.text = text;
            notePanel.SetActive(true);
            yield return null;
            yield return new WaitForSeconds(0.4f);
            while (!GameInput.ConfirmPressed() && !GameInput.BackPressed() && !GameInput.InteractPressed()) yield return null;
            notePanel.SetActive(false);
        }

        // ---------------------------------------------------------------- Kurulum

        void Build()
        {
            var hud = MakeCanvas("StoryHUD", 5);
            objectivesText = MakeText(hud, 11, TextAnchor.UpperLeft, new Color(1f, 1f, 1f, 0.85f));
            Place(objectivesText.rectTransform, new Vector2(0f, 1f), new Vector2(16f, -14f), new Vector2(280f, 200f), new Vector2(0f, 1f));

            var overlay = MakeCanvas("StoryOverlay", 30);
            fadeImage = new GameObject("Fade", typeof(RectTransform)).AddComponent<Image>();
            fadeImage.transform.SetParent(overlay, false);
            var fadeRect = fadeImage.rectTransform;
            fadeRect.anchorMin = Vector2.zero;
            fadeRect.anchorMax = Vector2.one;
            fadeRect.offsetMin = fadeRect.offsetMax = Vector2.zero;
            fadeImage.color = Color.black;
            fadeImage.raycastTarget = false;

            titleText = MakeText(overlay, 30, TextAnchor.MiddleCenter, Color.white);
            titleText.fontStyle = FontStyle.Bold;
            Place(titleText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 14f), new Vector2(600f, 44f), new Vector2(0.5f, 0.5f));
            titleSubText = MakeText(overlay, 12, TextAnchor.MiddleCenter, new Color(1f, 1f, 1f, 0.7f));
            Place(titleSubText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -16f), new Vector2(600f, 20f), new Vector2(0.5f, 0.5f));
            centerText = MakeText(overlay, 13, TextAnchor.MiddleCenter, new Color(1f, 1f, 1f, 0.85f));
            Place(centerText.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(600f, 40f), new Vector2(0.5f, 0.5f));

            // Kâğıt not
            notePanel = new GameObject("Note", typeof(RectTransform));
            notePanel.transform.SetParent(overlay, false);
            var paper = notePanel.AddComponent<Image>();
            paper.color = new Color(0.93f, 0.9f, 0.78f, 1f);
            paper.raycastTarget = false;
            Place((RectTransform)notePanel.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(280f, 250f), new Vector2(0.5f, 0.5f));
            noteText = MakeText((RectTransform)notePanel.transform, 12, TextAnchor.UpperLeft, new Color(0.04f, 0.04f, 0.05f, 1f));
            noteText.fontStyle = FontStyle.Italic;
            noteText.GetComponent<Shadow>().enabled = false;
            Place(noteText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 8f), new Vector2(250f, 220f), new Vector2(0.5f, 0.5f));
            noteHint = MakeText((RectTransform)notePanel.transform, 9, TextAnchor.LowerRight, new Color(0.3f, 0.3f, 0.3f, 1f));
            noteHint.GetComponent<Shadow>().enabled = false;
            noteHint.text = "[E] Close";
            Place(noteHint.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -112f), new Vector2(260f, 16f), new Vector2(0.5f, 0.5f));
            notePanel.SetActive(false);

            // Saklanma kaplaması: görev listesinin altında, her şeyi kaplar.
            hideOverlay = new GameObject("HideOverlay", typeof(RectTransform)).AddComponent<RawImage>();
            hideOverlay.transform.SetParent(hud, false);
            hideOverlay.transform.SetAsFirstSibling();
            var hideRect = hideOverlay.rectTransform;
            hideRect.anchorMin = Vector2.zero;
            hideRect.anchorMax = Vector2.one;
            hideRect.offsetMin = hideRect.offsetMax = Vector2.zero;
            hideOverlay.raycastTarget = false;
            hideOverlay.gameObject.SetActive(false);

            // İlerleme çubuğu (ev işleri)
            progressPanel = new GameObject("Progress", typeof(RectTransform));
            progressPanel.transform.SetParent(hud, false);
            Place((RectTransform)progressPanel.transform, new Vector2(0.5f, 0f), new Vector2(0f, 92f), new Vector2(200f, 30f), new Vector2(0.5f, 0f));
            progressText = MakeText((RectTransform)progressPanel.transform, 11, TextAnchor.LowerCenter, Color.white);
            Place(progressText.rectTransform, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(300f, 18f), new Vector2(0.5f, 1f));
            var barBack = new GameObject("Bar", typeof(RectTransform)).AddComponent<Image>();
            barBack.transform.SetParent(progressPanel.transform, false);
            barBack.color = new Color(0f, 0f, 0f, 0.6f);
            barBack.raycastTarget = false;
            Place(barBack.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 2f), new Vector2(200f, 10f), new Vector2(0.5f, 0f));
            var fill = new GameObject("Fill", typeof(RectTransform)).AddComponent<Image>();
            fill.transform.SetParent(barBack.transform, false);
            fill.color = new Color(0.92f, 0.88f, 0.75f, 0.95f);
            fill.raycastTarget = false;
            progressFill = fill.rectTransform;
            Place(progressFill, new Vector2(0f, 0.5f), new Vector2(2f, 0f), new Vector2(0f, 6f), new Vector2(0f, 0.5f));
            progressPanel.SetActive(false);

            // Altyazı en üstte: telefon açıkken ve ekran kararıkken de okunur.
            subtitleText = MakeText(overlay, 14, TextAnchor.LowerCenter, Color.white);
            Place(subtitleText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 26f), new Vector2(620f, 60f), new Vector2(0.5f, 0f));

            // Diyalog seçenekleri: altyazının hemen üstünde, sola yaslı liste.
            choiceText = MakeText(overlay, 13, TextAnchor.LowerLeft, Color.white);
            choiceText.lineSpacing = 1.25f;
            Place(choiceText.rectTransform, new Vector2(0.5f, 0f), new Vector2(-150f, 92f), new Vector2(420f, 80f), new Vector2(0f, 0f));
        }

        RectTransform MakeCanvas(string name, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var canvas = go.AddComponent<Canvas>();
            // Yazılar ekranın gerçek çözünürlüğünde çizilir: oyun dünyası pikselli, yazılar okunaklı.
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.worldCamera = targetCamera;
            canvas.planeDistance = 0.11f;
            canvas.sortingOrder = order;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(640f, 448f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f;
            return (RectTransform)go.transform;
        }

        Text MakeText(RectTransform parent, int size, TextAnchor anchor, Color color)
        {
            var go = new GameObject("Text", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var text = go.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.alignment = anchor;
            text.color = color;
            text.supportRichText = true;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            var shadow = go.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.9f);
            shadow.effectDistance = new Vector2(1f, -1f);
            return text;
        }

        static void Place(RectTransform rect, Vector2 anchor, Vector2 position, Vector2 size, Vector2 pivot)
        {
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }
    }
}
