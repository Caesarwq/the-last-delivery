using System;
using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Oyunun sesleri. Önce Resources/TLDAudio klasöründeki kaliteli ses dosyalarını (tools/gen_audio.py ile üretildi) yükler;
    /// dosya yoksa kodla basit bir yedek ses üretir. Kendi ses dosyanı aynı adla o klasöre koyarsan onu kullanır.
    /// </summary>
    public static class ProceduralSounds
    {
        const int Rate = 22050;
        static readonly System.Random Rng = new System.Random(1977);

        static AudioClip dingDong, vibrate, notification, click, doorOpen, doorClose, locked, ringback, engine;

        /// <summary>Araba motorunun rölanti sesi (döngü olarak çalınır).</summary>
        public static AudioClip Engine
        {
            get
            {
                if (engine == null)
                    engine = Load("engine") ?? Make("Engine", 1f, t =>
                    {
                        float rumble = Mathf.Sin(2f * Mathf.PI * 38f * t) * 0.35f + Mathf.Sin(2f * Mathf.PI * 76f * t) * 0.18f;
                        float chug = 0.75f + 0.25f * Mathf.Sin(2f * Mathf.PI * 12f * t);
                        return rumble * chug * 0.5f;
                    });
                return engine;
            }
        }

        public static AudioClip DingDong
        {
            get
            {
                if (dingDong == null)
                    dingDong = Load("doorbell") ?? Make("DingDong", 1.8f, t => (Bell(t, 659.25f, 0f) + Bell(t, 523.25f, 0.55f)) * 0.45f);
                return dingDong;
            }
        }

        public static AudioClip Vibrate
        {
            get
            {
                if (vibrate == null)
                    vibrate = Load("vibrate") ?? Make("Vibrate", 0.7f, t =>
                    {
                        bool on = t < 0.25f || (t > 0.4f && t < 0.65f);
                        if (!on) return 0f;
                        float buzz = Mathf.Sign(Mathf.Sin(2f * Mathf.PI * 150f * t));
                        return buzz * 0.18f * (0.7f + 0.3f * Mathf.Sin(2f * Mathf.PI * 20f * t));
                    });
                return vibrate;
            }
        }

        public static AudioClip Notification
        {
            get
            {
                if (notification == null)
                    notification = Load("notification") ?? Make("Notification", 0.35f, t =>
                    {
                        if (t < 0.12f) return Mathf.Sin(2f * Mathf.PI * 880f * t) * 0.3f * (1f - t / 0.12f);
                        if (t > 0.15f && t < 0.33f) return Mathf.Sin(2f * Mathf.PI * 1320f * t) * 0.3f * (1f - (t - 0.15f) / 0.18f);
                        return 0f;
                    });
                return notification;
            }
        }

        public static AudioClip Click
        {
            get
            {
                if (click == null) click = Load("click") ?? Make("Click", 0.05f, t => Noise() * Mathf.Exp(-t * 120f) * 0.6f);
                return click;
            }
        }

        public static AudioClip DoorOpen
        {
            get
            {
                if (doorOpen == null)
                    doorOpen = Load("door_open") ?? Make("DoorOpen", 0.7f, t =>
                    {
                        float freq = 170f + 60f * Mathf.Sin(2f * Mathf.PI * 3f * t);
                        float saw = 2f * ((t * freq) % 1f) - 1f;
                        return (saw * 0.12f + Noise() * 0.03f) * (1f - t / 0.7f);
                    });
                return doorOpen;
            }
        }

        public static AudioClip DoorClose
        {
            get
            {
                if (doorClose == null)
                    doorClose = Load("door_close") ?? Make("DoorClose", 0.35f, t =>
                        Mathf.Sin(2f * Mathf.PI * 70f * t) * Mathf.Exp(-t * 18f) * 0.7f + Noise() * Mathf.Exp(-t * 40f) * 0.4f);
                return doorClose;
            }
        }

        public static AudioClip Locked
        {
            get
            {
                if (locked == null)
                    locked = Load("locked") ?? Make("Locked", 0.4f, t =>
                    {
                        float v = 0f;
                        foreach (float start in new[] { 0f, 0.12f, 0.24f })
                            if (t >= start) v += Noise() * Mathf.Exp(-(t - start) * 60f) * 0.5f;
                        return v;
                    });
                return locked;
            }
        }

        /// <summary>Arama yapılırken duyulan çalma sesi (döngü için).</summary>
        public static AudioClip Ringback
        {
            get
            {
                if (ringback == null)
                    ringback = Load("ringback") ?? Make("Ringback", 3f, t =>
                        t < 2f ? (Mathf.Sin(2f * Mathf.PI * 440f * t) + Mathf.Sin(2f * Mathf.PI * 480f * t)) * 0.12f : 0f);
                return ringback;
            }
        }

        static AudioClip knock, knockSlow, stingUnknown, stingArrival;
        static readonly System.Collections.Generic.Dictionary<string, AudioClip[]> steps = new System.Collections.Generic.Dictionary<string, AudioClip[]>();

        /// <summary>Kapıya üç kez vurma.</summary>
        public static AudioClip Knock => knock != null ? knock : (knock = Load("knock") ?? Make("Knock", 1.2f, t =>
        {
            float v = 0f;
            foreach (float start in new[] { 0f, 0.28f, 0.56f })
                if (t >= start) v += Mathf.Sin(2f * Mathf.PI * 110f * (t - start)) * Mathf.Exp(-(t - start) * 30f);
            return v * 0.6f;
        }));

        /// <summary>Yavaş, iki kez vurma (daha tedirgin edici).</summary>
        public static AudioClip KnockSlow => knockSlow != null ? knockSlow : (knockSlow = Load("knock_slow") ?? Knock);

        public static AudioClip StingUnknown => stingUnknown != null ? stingUnknown : (stingUnknown = Load("sting_unknown"));
        public static AudioClip StingArrival => stingArrival != null ? stingArrival : (stingArrival = Load("sting_arrival"));

        /// <summary>Ayak sesi: kind = wood, carpet, concrete, grass. Her seferinde rastgele bir varyasyon.</summary>
        public static AudioClip Step(string kind)
        {
            if (!steps.TryGetValue(kind, out var clips))
            {
                var list = new System.Collections.Generic.List<AudioClip>();
                for (int i = 1; i <= 8; i++)
                {
                    var c = Load("step_" + kind + "_" + i);
                    if (c != null) list.Add(c);
                }
                clips = list.ToArray();
                steps[kind] = clips;
            }
            return clips.Length == 0 ? null : clips[UnityEngine.Random.Range(0, clips.Length)];
        }

        /// <summary>Resources/TLDAudio içinden ses dosyası yükler; yoksa null döner.</summary>
        public static AudioClip Load(string name)
        {
            var clip = Resources.Load<AudioClip>("TLDAudio/" + name);
            if (clip == null) return null;
            // Ses verisi bellekte değilse (Play'den çıkınca Unity boşaltabiliyor) çalarken sessiz kalmasın diye yüklenir.
            if (clip.loadState != AudioDataLoadState.Loaded && clip.loadState != AudioDataLoadState.Loading) clip.LoadAudioData();
            return clip;
        }

        /// <summary>
        /// Projede "Enter Play Mode" hızlı ayarlı (domain reload kapalı): statik önbellek bir önceki Play'den kalır.
        /// O sesler Play'den çıkarken boşaltılmış olabildiği için bazen hiç ses gelmiyordu (yeniden derleyince düzeliyordu).
        /// Her Play başında önbellek temizlenir, sesler yeniden yüklenir.
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            dingDong = vibrate = notification = click = doorOpen = doorClose = locked = ringback = engine = null;
            knock = knockSlow = stingUnknown = stingArrival = null;
            steps.Clear();
        }

        // ---------- Yardımcılar ----------

        static float Bell(float t, float freq, float start)
        {
            if (t < start) return 0f;
            float x = t - start;
            return Mathf.Sin(2f * Mathf.PI * freq * x) * Mathf.Exp(-x * 2.8f)
                 + 0.35f * Mathf.Sin(2f * Mathf.PI * freq * 2f * x) * Mathf.Exp(-x * 5f);
        }

        static float Noise() => (float)(Rng.NextDouble() * 2.0 - 1.0);

        static AudioClip Make(string name, float seconds, Func<float, float> sample)
        {
            int count = Mathf.CeilToInt(seconds * Rate);
            var data = new float[count];
            for (int i = 0; i < count; i++) data[i] = Mathf.Clamp(sample(i / (float)Rate), -1f, 1f);
            var clip = AudioClip.Create("Procedural_" + name, count, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
