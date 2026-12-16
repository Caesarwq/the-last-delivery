using System.Collections.Generic;
using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Ethan'ın iç monoloğu: oyun boyunca kendi kendine konuşur.
    /// Ses anlaşılmaz bir mırıltıdır (VoiceBabble); ne dediği sadece altyazıda yazar.
    /// Olaylara tepki verir (görev bitince, Daniel gelince/gidince, bilinmeyen mesaj, bodrum, garaj, saklanma)
    /// ve arada bir, ortalık sakinken, kendi kendine söylenir.
    /// NightDirector bu bileşeni kendisi ekler; sahneyi yeniden kurmak gerekmez.
    /// Repliklerin hepsi bu dosyada; değiştirmek için aşağıdaki metinleri düzenle.
    /// </summary>
    public class EthanMonologue : MonoBehaviour
    {
        [Tooltip("Kendi kendine söylenmeler arasındaki en kısa / en uzun süre (saniye).")]
        public float idleMin = 75f, idleMax = 120f;
        [Tooltip("İki replik arasında en az bu kadar sessizlik olur (saniye).")]
        public float gapBetweenLines = 4f;

        // ---------------------------------------------------------------- Replikler

        static readonly string[] NightStart =
        {
            "Another night alone. Great.",
            null, // 2. gece açılış repliği NightDirector'da ("Sunday night. Alone again.")
            "Rain again. Nobody home.",
        };

        // (gece, görev id) -> görev bitince söylenen replik. Gece -1 = her gece.
        static readonly (int night, string id, string line)[] OnDone =
        {
            (0, "note", "Homework, dishes, trash. Same as always."),
            (-1, "homework", "Done. I'm never using any of this in real life."),
            (0, "dishes", "Who even used this many plates?"),
            (0, "trash", "Freezing out here."),
            (1, "callmom", "She worries too much."),
            (1, "laundry", "I hate that basement."),
            (1, "tv", "Nothing good on. As usual."),
            (0, "order", "Thirty minutes. I can survive that long."),
            (1, "order", "Please don't be the same guy."),
            (2, "order", "Just food. Then sleep."),
            (0, "dinner", "Okay. Bed."),
            (1, "dinner", "I'm not hungry anymore."),
        };

        static readonly string[] AtDoor = { "Food!", "That's him.", "..." };

        static readonly string[] Idle =
        {
            "It's so quiet in here.",
            "I hate how this house creaks.",
            "Was that the wind?",
            "I should check the doors.",
            "Mom said she'd be home by midnight.",
        };

        static readonly string[] IdleNightThree =
        {
            "Something feels wrong tonight.",
            "Stop it. It's just the rain.",
        };

        // ---------------------------------------------------------------- Durum

        struct Pending
        {
            public string line;
            public float at;
        }

        readonly List<Pending> queue = new List<Pending>();
        readonly HashSet<string> said = new HashSet<string>();
        readonly List<string> idleBag = new List<string>();
        NightDirector director;
        DeliveryManager delivery;
        PhoneSystem phone;
        bool wasAtDoor, wasHiding, wasInBasement, wasInGarage, hookedPhone, hookedDelivery;
        float nextIdle, quietUntil;

        void Start()
        {
            director = GetComponent<NightDirector>() ?? NightDirector.Instance;
            nextIdle = Time.time + Random.Range(idleMin, idleMax);
        }

        void OnDestroy()
        {
            if (phone != null) phone.MessageReceived -= OnMessage;
            if (delivery != null) delivery.DanielLeft -= OnDanielLeft;
        }

        int Night => director != null ? director.Night : 0;

        void Update()
        {
            if (director == null || director.hud == null) return;
            Hook();

            // Başlık kartı bitince gecenin ilk repliği.
            if (!said.Contains("start") && !GameState.Busy && director.hud.FadeAmount < 0.1f)
            {
                said.Add("start");
                Say(NightStart[Mathf.Clamp(Night, 0, 2)], 1.5f);
            }

            // Görev bitişleri.
            foreach (var entry in OnDone)
            {
                if (entry.night != -1 && entry.night != Night) continue;
                string key = "done:" + entry.id;
                if (said.Contains(key) || !director.IsDone(entry.id)) continue;
                said.Add(key);
                Say(entry.line, 1.2f);
            }

            if (Night == 0 && !said.Contains("trashbag") && director.HasFlag("trashbag"))
            {
                said.Add("trashbag");
                Say("Ugh, it leaks.", 0.6f);
            }

            // Daniel kapıda.
            bool atDoor = delivery != null && delivery.DanielAtDoor;
            if (atDoor && !wasAtDoor) Say(AtDoor[Mathf.Clamp(Night, 0, 2)], 0.3f, true);
            wasAtDoor = atDoor;

            // Saklanma (ilk kez).
            if (GameState.Hiding && !wasHiding && !said.Contains("hide"))
            {
                said.Add("hide");
                Say("Don't move. Don't breathe.", 1f, true);
            }
            wasHiding = GameState.Hiding;

            // Bodrum / garaj (ilk giriş).
            var player = director.player != null ? director.player.transform : null;
            if (player != null)
            {
                Vector3 p = player.position;
                bool basement = p.y < -1f;
                bool garage = p.x > 6.1f && p.x < 10f && p.z > 3.5f && p.z < 11f && p.y < 1f;
                if (basement && !wasInBasement && !said.Contains("basement"))
                {
                    said.Add("basement");
                    Say("I hate the basement.", 0.5f);
                }
                if (garage && !wasInGarage && !said.Contains("garage"))
                {
                    said.Add("garage");
                    Say("Dad's car. He never lets me drive it.", 0.8f);
                }
                wasInBasement = basement;
                wasInGarage = garage;
            }

            // Arada bir kendi kendine.
            if (Time.time >= nextIdle)
            {
                nextIdle = Time.time + Random.Range(idleMin, idleMax);
                if (!GameState.Busy && !GameState.Hiding && !GameState.PhoneOpen && queue.Count == 0)
                    Say(NextIdle(), 0f);
            }

            Flush();
        }

        void Hook()
        {
            if (!hookedPhone && PhoneSystem.Instance != null)
            {
                phone = PhoneSystem.Instance;
                phone.MessageReceived += OnMessage;
                hookedPhone = true;
            }
            if (!hookedDelivery && director.delivery != null)
            {
                delivery = director.delivery;
                delivery.DanielLeft += OnDanielLeft;
                hookedDelivery = true;
            }
        }

        void OnMessage(Conversation conversation, PhoneMessage message)
        {
            if (conversation == null || director == null) return;
            if (conversation.contact != director.unknownNumber || said.Contains("unknown")) return;
            said.Add("unknown");
            Say("Who is this?", 2f, true);
            Say("...How does he know?", 6f, true);
        }

        void OnDanielLeft()
        {
            switch (Night)
            {
                case 0:
                    Say("Weird guy. Whatever, food's here.", 2f);
                    break;
                case 1:
                    Say("How does he know what's in my room?", 2f);
                    Say("I'm closing the blinds tonight.", 6f);
                    break;
                default:
                    Say("Okay. Doors locked. Doors locked.", 3f);
                    break;
            }
        }

        string NextIdle()
        {
            if (idleBag.Count == 0)
            {
                idleBag.AddRange(Idle);
                if (Night >= 2) idleBag.AddRange(IdleNightThree);
            }
            int i = Random.Range(0, idleBag.Count);
            string line = idleBag[i];
            idleBag.RemoveAt(i);
            return line;
        }

        // ---------------------------------------------------------------- Sıra

        /// <summary>Repliği sıraya koyar; delay saniye sonra, ekranda başka altyazı yokken söylenir.</summary>
        public void Say(string line, float delay, bool urgent = false)
        {
            if (string.IsNullOrEmpty(line)) return;
            var pending = new Pending { line = line, at = Time.time + delay };
            if (urgent) queue.Insert(0, pending);
            else queue.Add(pending);
        }

        void Flush()
        {
            if (queue.Count == 0 || Time.time < quietUntil) return;
            var hud = director.hud;
            if (hud.SubtitleActive || hud.FadeAmount > 0.5f) return;

            int index = queue.FindIndex(q => Time.time >= q.at);
            if (index < 0) return;
            string line = queue[index].line;
            queue.RemoveAt(index);

            float seconds = Mathf.Clamp(1.2f + line.Length * 0.06f, 2f, 5f);
            hud.ShowSubtitle("Ethan", line, seconds);
            quietUntil = Time.time + seconds + gapBetweenLines;
            // Az önce konuştu: kendi kendine söylenme biraz ertelenir.
            nextIdle = Mathf.Max(nextIdle, Time.time + idleMin * 0.5f);
        }
    }
}
