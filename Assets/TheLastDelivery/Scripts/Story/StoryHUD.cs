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
        Text objectivesText, subtitleText, titleText, titleSubText, centerText, noteText, noteHint;
        Image fadeImage;
        GameObject notePanel;
        float fade = 1f; // Oyun karanlıkta başlar; NightDirector açar.
        float subtitleTimer;

        public float FadeAmount => fade;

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
            noteText = MakeText((RectTransform)notePanel.transform, 12, TextAnchor.UpperLeft, new Color(0.12f, 0.12f, 0.2f, 1f));
            noteText.fontStyle = FontStyle.Italic;
            noteText.GetComponent<Shadow>().enabled = false;
            Place(noteText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 8f), new Vector2(250f, 220f), new Vector2(0.5f, 0.5f));
            noteHint = MakeText((RectTransform)notePanel.transform, 9, TextAnchor.LowerRight, new Color(0.3f, 0.3f, 0.3f, 1f));
            noteHint.GetComponent<Shadow>().enabled = false;
            noteHint.text = "[E] Close";
            Place(noteHint.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -112f), new Vector2(260f, 16f), new Vector2(0.5f, 0.5f));
            notePanel.SetActive(false);

            // Altyazı en üstte: telefon açıkken ve ekran kararıkken de okunur.
            subtitleText = MakeText(overlay, 14, TextAnchor.LowerCenter, Color.white);
            Place(subtitleText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 26f), new Vector2(620f, 60f), new Vector2(0.5f, 0f));
        }

        RectTransform MakeCanvas(string name, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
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
