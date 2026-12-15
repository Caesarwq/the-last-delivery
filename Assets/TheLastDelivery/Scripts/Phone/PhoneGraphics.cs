using System;
using System.Collections.Generic;
using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Telefon arayüzünün bütün görselleri (yuvarlak köşeler, daireler, uygulama ikonları, duvar kâğıdı)
    /// oyun açılırken kodla çizilir. Dışarıdan dosya gerekmez.
    /// </summary>
    public static class PhoneGraphics
    {
        static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();

        // ---------------------------------------------------------------- Temel şekiller

        /// <summary>9 parçalı (sliced) yuvarlak köşeli dikdörtgen. Image.type = Sliced ile kullanılır.</summary>
        public static Sprite Rounded(int radius)
        {
            string key = "rounded" + radius;
            if (Cache.TryGetValue(key, out Sprite s) && s != null) return s;
            int size = radius * 2 + 4;
            var tex = Draw(size, size, (x, y) =>
            {
                float cx = Mathf.Clamp(x, radius, size - radius);
                float cy = Mathf.Clamp(y, radius, size - radius);
                return Mathf.Clamp01(radius - Vector2.Distance(new Vector2(x, y), new Vector2(cx, cy)) + 0.5f);
            }, Color.white);
            var border = new Vector4(radius + 1, radius + 1, radius + 1, radius + 1);
            s = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
            Cache[key] = s;
            return s;
        }

        public static Sprite Circle()
        {
            if (Cache.TryGetValue("circle", out Sprite s) && s != null) return s;
            const int size = 64;
            var tex = Draw(size, size, (x, y) => Mathf.Clamp01(31.5f - Vector2.Distance(new Vector2(x, y), new Vector2(32f, 32f)) + 0.5f), Color.white);
            s = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
            Cache["circle"] = s;
            return s;
        }

        /// <summary>Dikey renk geçişli duvar kâğıdı.</summary>
        public static Sprite Wallpaper()
        {
            if (Cache.TryGetValue("wallpaper", out Sprite s) && s != null) return s;
            const int w = 32, h = 128;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var top = new Color(0.10f, 0.12f, 0.28f);
            var mid = new Color(0.28f, 0.12f, 0.32f);
            var bottom = new Color(0.05f, 0.05f, 0.09f);
            for (int y = 0; y < h; y++)
            {
                float t = y / (float)(h - 1);
                Color c = t > 0.5f ? Color.Lerp(mid, top, (t - 0.5f) * 2f) : Color.Lerp(bottom, mid, t * 2f);
                for (int x = 0; x < w; x++)
                {
                    float glow = Mathf.Exp(-Mathf.Pow((x - w * 0.7f) / 10f, 2f) - Mathf.Pow((y - h * 0.62f) / 18f, 2f)) * 0.25f;
                    tex.SetPixel(x, y, c + new Color(glow * 0.8f, glow * 0.4f, glow, 0f));
                }
            }
            tex.Apply();
            s = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
            Cache["wallpaper"] = s;
            return s;
        }

        // ---------------------------------------------------------------- Uygulama ikonları

        public enum AppIcon { Messages, Phone, Food, Camera, Photos, Settings, Clock, Notes }

        public static Sprite Icon(AppIcon icon)
        {
            string key = "icon" + icon;
            if (Cache.TryGetValue(key, out Sprite s) && s != null) return s;

            const int n = 64;
            var pixels = new Color[n * n];
            Color bg;
            switch (icon)
            {
                case AppIcon.Messages: bg = new Color(0.2f, 0.78f, 0.35f); break;
                case AppIcon.Phone: bg = new Color(0.18f, 0.72f, 0.38f); break;
                case AppIcon.Food: bg = new Color(0.93f, 0.33f, 0.2f); break;
                case AppIcon.Camera: bg = new Color(0.55f, 0.56f, 0.6f); break;
                case AppIcon.Photos: bg = new Color(0.96f, 0.96f, 0.96f); break;
                case AppIcon.Settings: bg = new Color(0.45f, 0.46f, 0.5f); break;
                case AppIcon.Clock: bg = new Color(0.08f, 0.08f, 0.09f); break;
                default: bg = new Color(0.98f, 0.98f, 0.95f); break;
            }

            // Arka plan: yuvarlak kare.
            Fill(pixels, n, (x, y) => RoundedBox(x, y, 32f, 32f, 31f, 31f, 14f), bg);

            Color white = Color.white;
            switch (icon)
            {
                case AppIcon.Messages:
                    Fill(pixels, n, (x, y) => Ellipse(x, y, 32f, 34f, 20f, 15f), white);
                    Fill(pixels, n, (x, y) => Triangle(x, y, new Vector2(18f, 26f), new Vector2(28f, 22f), new Vector2(14f, 14f)), white);
                    break;
                case AppIcon.Phone:
                    Fill(pixels, n, (x, y) => Capsule(x, y, new Vector2(21f, 44f), new Vector2(43f, 20f), 5f), white);
                    Fill(pixels, n, (x, y) => Ellipse(x, y, 19f, 46f, 7f, 7f), white);
                    Fill(pixels, n, (x, y) => Ellipse(x, y, 45f, 18f, 7f, 7f), white);
                    break;
                case AppIcon.Food:
                    Fill(pixels, n, (x, y) => Ellipse(x, y, 32f, 36f, 19f, 12f) > 0 && y > 36f ? 1f : 0f, new Color(1f, 0.85f, 0.55f));
                    Fill(pixels, n, (x, y) => RoundedBox(x, y, 32f, 32f, 20f, 3f, 3f), new Color(0.45f, 0.25f, 0.15f));
                    Fill(pixels, n, (x, y) => RoundedBox(x, y, 32f, 27f, 18f, 2f, 2f), new Color(0.4f, 0.8f, 0.3f));
                    Fill(pixels, n, (x, y) => RoundedBox(x, y, 32f, 21f, 19f, 4f, 4f), new Color(1f, 0.85f, 0.55f));
                    break;
                case AppIcon.Camera:
                    Fill(pixels, n, (x, y) => RoundedBox(x, y, 32f, 30f, 20f, 14f, 4f), white);
                    Fill(pixels, n, (x, y) => RoundedBox(x, y, 26f, 46f, 6f, 3f, 2f), white);
                    Fill(pixels, n, (x, y) => Ellipse(x, y, 32f, 30f, 9f, 9f), new Color(0.2f, 0.2f, 0.25f));
                    Fill(pixels, n, (x, y) => Ellipse(x, y, 32f, 30f, 5f, 5f), new Color(0.4f, 0.5f, 0.7f));
                    break;
                case AppIcon.Photos:
                    Color[] petals = { new Color(1f, 0.6f, 0.1f), new Color(1f, 0.3f, 0.4f), new Color(0.6f, 0.4f, 1f), new Color(0.2f, 0.7f, 1f), new Color(0.3f, 0.85f, 0.4f), new Color(1f, 0.85f, 0.2f) };
                    for (int i = 0; i < 6; i++)
                    {
                        float a = i * Mathf.PI / 3f;
                        float px = 32f + Mathf.Cos(a) * 10f, py = 32f + Mathf.Sin(a) * 10f;
                        Color c = petals[i];
                        c.a = 0.85f;
                        Fill(pixels, n, (x, y) => Ellipse(x, y, px, py, 9f, 9f), c);
                    }
                    break;
                case AppIcon.Settings:
                    for (int i = 0; i < 8; i++)
                    {
                        float a = i * Mathf.PI / 4f;
                        float px = 32f + Mathf.Cos(a) * 17f, py = 32f + Mathf.Sin(a) * 17f;
                        Fill(pixels, n, (x, y) => Ellipse(x, y, px, py, 5f, 5f), white);
                    }
                    Fill(pixels, n, (x, y) => Ellipse(x, y, 32f, 32f, 17f, 17f), white);
                    Fill(pixels, n, (x, y) => Ellipse(x, y, 32f, 32f, 7f, 7f), bg);
                    break;
                case AppIcon.Clock:
                    Fill(pixels, n, (x, y) => Ellipse(x, y, 32f, 32f, 22f, 22f), white);
                    Fill(pixels, n, (x, y) => Capsule(x, y, new Vector2(32f, 32f), new Vector2(32f, 48f), 1.8f), Color.black);
                    Fill(pixels, n, (x, y) => Capsule(x, y, new Vector2(32f, 32f), new Vector2(42f, 28f), 1.8f), Color.black);
                    break;
                case AppIcon.Notes:
                    Fill(pixels, n, (x, y) => y > 46f ? RoundedBox(x, y, 32f, 32f, 31f, 31f, 14f) : 0f, new Color(1f, 0.8f, 0.15f));
                    for (int i = 0; i < 3; i++)
                    {
                        float ly = 36f - i * 9f;
                        Fill(pixels, n, (x, y) => RoundedBox(x, y, 32f, ly, 18f, 1f, 1f), new Color(0.75f, 0.75f, 0.75f));
                    }
                    break;
            }

            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            tex.SetPixels(pixels);
            tex.Apply();
            s = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
            Cache[key] = s;
            return s;
        }

        // ---------------------------------------------------------------- Çizim yardımcıları

        /// <summary>Kapsama (0..1) döndüren fonksiyonla beyaz bir doku çizer; 2x2 örneklemeyle kenarlar yumuşar.</summary>
        static Texture2D Draw(int w, int h, Func<float, float, float> coverage, Color color)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var pixels = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float a = coverage(x + 0.5f, y + 0.5f);
                    pixels[y * w + x] = new Color(color.r, color.g, color.b, a);
                }
            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

        static void Fill(Color[] pixels, int n, Func<float, float, float> coverage, Color color)
        {
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    // 2x2 alt örnekleme
                    float a = 0f;
                    a += coverage(x + 0.25f, y + 0.25f);
                    a += coverage(x + 0.75f, y + 0.25f);
                    a += coverage(x + 0.25f, y + 0.75f);
                    a += coverage(x + 0.75f, y + 0.75f);
                    a = Mathf.Clamp01(a * 0.25f) * color.a;
                    if (a <= 0f) continue;
                    int i = y * n + x;
                    Color dst = pixels[i];
                    float outA = a + dst.a * (1f - a);
                    Color rgb = (new Color(color.r, color.g, color.b) * a + new Color(dst.r, dst.g, dst.b) * dst.a * (1f - a)) / Mathf.Max(outA, 0.0001f);
                    pixels[i] = new Color(rgb.r, rgb.g, rgb.b, outA);
                }
        }

        static float Ellipse(float x, float y, float cx, float cy, float rx, float ry)
        {
            float dx = (x - cx) / rx, dy = (y - cy) / ry;
            return dx * dx + dy * dy <= 1f ? 1f : 0f;
        }

        static float RoundedBox(float x, float y, float cx, float cy, float hw, float hh, float r)
        {
            float qx = Mathf.Abs(x - cx) - (hw - r);
            float qy = Mathf.Abs(y - cy) - (hh - r);
            float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
            return outside <= 0f ? 1f : 0f;
        }

        static float Capsule(float x, float y, Vector2 a, Vector2 b, float r)
        {
            Vector2 p = new Vector2(x, y), ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return Vector2.Distance(p, a + ab * t) <= r ? 1f : 0f;
        }

        static float Triangle(float x, float y, Vector2 a, Vector2 b, Vector2 c)
        {
            Vector2 p = new Vector2(x, y);
            float d1 = Sign(p, a, b), d2 = Sign(p, b, c), d3 = Sign(p, c, a);
            bool neg = d1 < 0 || d2 < 0 || d3 < 0, pos = d1 > 0 || d2 > 0 || d3 > 0;
            return neg && pos ? 0f : 1f;
        }

        static float Sign(Vector2 p1, Vector2 p2, Vector2 p3) => (p1.x - p3.x) * (p2.y - p3.y) - (p2.x - p3.x) * (p1.y - p3.y);
    }
}
