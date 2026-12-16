using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace TheLastDelivery
{
    /// <summary>
    /// Ethan'ın telefonunun ekranda görünen hali: 2017 tarzı, ana tuşlu, karanlık temalı bir akıllı telefon.
    /// Tab'a basınca telefon aşağıdan kalkar ve ekranın ortasını kaplar, arka plan kararır.
    /// Fare imleci yok, klavyeyle kullanılır:
    ///   W/A/S/D veya ok tuşları: seçim (ana ekranda ızgarada gezinme, mesajlarda hazır cevaplar arasında A/D)
    ///   E, Enter veya sol tık: aç / gönder
    ///   Q, Backspace veya sağ tık: geri
    ///   Tab: telefonu kapat
    /// Arayüz oyuncu kamerasının içine çizilir; böylece o da düşük çözünürlüklü ve PS2 efektli görünür.
    /// Görsellerin hepsi PhoneGraphics'te kodla çizilir; dışarıdan dosya gerekmez.
    /// </summary>
    public class PhoneUI : MonoBehaviour
    {
        public Camera targetCamera;
        public FirstPersonController player;
        public float slideSpeed = 5f;
        public float bannerSeconds = 4f;
        [Range(0f, 1f)] public float backgroundDim = 0.6f;

        enum Screen { Home, Messages, Conversation, Contacts, Calling, FoodHome, FoodMenu, FoodCheckout, FoodStatus, Incoming }

        // Telefon ekranının boyutu (kanvas birimi; kanvas 448 birim yüksekliğinde).
        const float W = 210f, H = 356f;
        const float BodyW = 232f, BodyH = 444f;
        const float DeliveryFee = 2.99f;

        static readonly Color Black = new Color(0f, 0f, 0f, 1f);
        static readonly Color HeaderColor = new Color(0.09f, 0.09f, 0.1f, 1f);
        static readonly Color SeparatorColor = new Color(1f, 1f, 1f, 0.12f);
        static readonly Color SelectedColor = new Color(1f, 1f, 1f, 0.13f);
        static readonly Color CardColor = new Color(0.13f, 0.13f, 0.14f, 1f);
        static readonly Color CardSelectedColor = new Color(0.22f, 0.22f, 0.24f, 1f);
        static readonly Color Gray = new Color(0.56f, 0.56f, 0.6f, 1f);
        static readonly Color Blue = new Color(0.04f, 0.52f, 1f, 1f);
        static readonly Color IncomingColor = new Color(0.16f, 0.16f, 0.17f, 1f);
        static readonly Color Red = new Color(1f, 0.27f, 0.23f, 1f);
        static readonly Color Orange = new Color(0.93f, 0.33f, 0.2f, 1f);

        static readonly PhoneGraphics.AppIcon[] Apps =
        {
            // Üst sıra (ızgara)
            PhoneGraphics.AppIcon.Food, PhoneGraphics.AppIcon.Photos, PhoneGraphics.AppIcon.Clock, PhoneGraphics.AppIcon.Notes,
            // Alt sıra (dock)
            PhoneGraphics.AppIcon.Phone, PhoneGraphics.AppIcon.Messages, PhoneGraphics.AppIcon.Camera, PhoneGraphics.AppIcon.Settings
        };
        const int MessagesAppIndex = 5;

        PhoneSystem phone;
        Screen screen = Screen.Home;
        readonly Stack<Screen> history = new Stack<Screen>();
        Conversation currentConversation;
        Restaurant currentRestaurant;
        FoodItem currentItem;
        int replyIndex;
        string callContact;
        string callOutcome;
        float callTimer;
        float outcomeTimer;

        bool open;
        int openedFrame;
        float slide;
        int selected;
        bool selectLast;
        readonly List<Action> focusActions = new List<Action>();
        string toast;
        float toastTimer;
        string lastSignature;

        Font font;
        AudioSource audioSource;
        RectTransform canvasRoot, phoneRect, screenRect, content;
        Image dimImage;
        Text hintText;
        Text statusTime, statusBattery;
        RectTransform batteryFill;
        RectTransform bannerRect;
        Image bannerIcon;
        Text bannerApp, bannerTitle, bannerBody;
        float bannerTimer;

        public bool IsOpen => open;

        // ---------------------------------------------------------------- Kurulum

        void Start()
        {
            if (targetCamera == null) targetCamera = Camera.main;
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            BuildFrame();
        }

        void OnDestroy()
        {
            if (phone != null)
            {
                phone.MessageReceived -= OnMessageReceived;
                phone.IncomingMissed -= OnIncomingMissed;
            }
        }

        // ---------------------------------------------------------------- Gelen arama

        void OnIncomingMissed(string caller)
        {
            if (open) return;
            ShowBanner(PhoneGraphics.AppIcon.Phone, "PHONE", caller, "Missed call");
        }

        void ShowBanner(PhoneGraphics.AppIcon icon, string app, string title, string body)
        {
            bannerIcon.sprite = PhoneGraphics.Icon(icon);
            bannerApp.text = app;
            bannerTitle.text = title;
            bannerBody.text = body;
            bannerTimer = bannerSeconds;
        }

        /// <summary>Telefon çalarken: kapalıysa üstte kalıcı "Incoming call" kartı; açılınca arama ekranı.</summary>
        void UpdateIncomingCall()
        {
            if (phone.IncomingCaller != null)
            {
                if (open && screen != Screen.Incoming)
                {
                    Navigate(Screen.Incoming);
                }
                else if (!open && !phone.IncomingConnected && bannerRect != null)
                {
                    if (bannerTimer <= 0f || bannerBody.text != "Incoming call  ·  [Tab] answer")
                        ShowBanner(PhoneGraphics.AppIcon.Phone, "PHONE", phone.IncomingCaller, "Incoming call  ·  [Tab] answer");
                    bannerTimer = Mathf.Max(bannerTimer, 1f);
                }
            }
            else if (screen == Screen.Incoming)
            {
                GoBack();
            }
        }

        void BuildIncoming()
        {
            Box(content, 0f, 0f, W, H, Color.white, PhoneGraphics.Wallpaper());
            Box(content, 0f, 0f, W, H, new Color(0f, 0f, 0f, 0.7f));
            string caller = phone.IncomingCaller ?? "";
            Avatar(content, caller, W * 0.5f - 32f, 52f, 64f);
            Label(content, caller, 0f, 124f, W, 26f, 18, Color.white, TextAnchor.MiddleCenter);
            bool connected = phone.IncomingConnected;
            string status = connected ? "00:" + Mathf.FloorToInt(phone.IncomingSeconds).ToString("00") : "incoming call" + new string('.', (int)(Time.time * 2f) % 4);
            Label(content, status, 0f, 150f, W, 16f, 10, new Color(1f, 1f, 1f, 0.75f), TextAnchor.MiddleCenter);

            if (connected)
            {
                Box(content, W * 0.5f - 23f, 280f, 46f, 46f, Red, PhoneGraphics.Circle());
                Box(content, W * 0.5f - 11f, 300f, 22f, 7f, Color.white, PhoneGraphics.Rounded(3));
                Label(content, "End", 0f, 328f, W, 12f, 8, Color.white, TextAnchor.MiddleCenter);
                focusActions.Add(() => phone.EndIncoming());
                return;
            }
            // Kabul (yeşil, solda) ve Reddet (kırmızı, sağda); seçili olanın etrafında halka.
            Color green = new Color(0.2f, 0.78f, 0.35f, 1f);
            float[] xs = { W * 0.27f, W * 0.73f };
            Color[] colors = { green, Red };
            string[] labels = { "Accept", "Decline" };
            for (int i = 0; i < 2; i++)
            {
                if (selected == i) Box(content, xs[i] - 28f, 274f, 56f, 56f, new Color(1f, 1f, 1f, 0.35f), PhoneGraphics.Circle());
                Box(content, xs[i] - 23f, 279f, 46f, 46f, colors[i], PhoneGraphics.Circle());
                Box(content, xs[i] - 11f, 299f, 22f, 7f, Color.white, PhoneGraphics.Rounded(3));
                Label(content, labels[i], xs[i] - 30f, 328f, 60f, 12f, 8, Color.white, TextAnchor.MiddleCenter);
            }
            focusActions.Add(() => phone.AnswerIncoming());
            focusActions.Add(() => phone.DeclineIncoming());
        }

        void OnMessageReceived(Conversation conversation, PhoneMessage message)
        {
            if (open) return; // Telefon açıkken titreşim yeter.
            bool app = conversation.contact == phone.deliveryAppName;
            bannerIcon.sprite = PhoneGraphics.Icon(app ? PhoneGraphics.AppIcon.Food : PhoneGraphics.AppIcon.Messages);
            bannerApp.text = app ? phone.deliveryAppName.ToUpperInvariant() : "MESSAGES";
            bannerTitle.text = conversation.contact;
            bannerBody.text = Trim(message.text, 58);
            bannerTimer = bannerSeconds;
        }

        // ---------------------------------------------------------------- Her kare

        void Update()
        {
            if (phone == null)
            {
                phone = PhoneSystem.Instance;
                if (phone == null) return;
                phone.MessageReceived += OnMessageReceived;
                phone.IncomingMissed += OnIncomingMissed;
            }
            UpdateIncomingCall();

            if (GameInput.PhonePressed())
            {
                if (open) SetOpen(false);
                else if (!GameState.Peeking && !GameState.Busy) SetOpen(true);
            }

            float dt = Time.deltaTime;
            slide = Mathf.MoveTowards(slide, open ? 1f : 0f, dt * slideSpeed);
            float eased = Smooth(slide);
            bool visible = slide > 0.001f;
            phoneRect.anchoredPosition = new Vector2(0f, Mathf.Lerp(-470f, 0f, eased));
            phoneRect.gameObject.SetActive(visible);
            dimImage.gameObject.SetActive(visible);
            dimImage.color = new Color(0f, 0f, 0f, backgroundDim * eased);
            hintText.gameObject.SetActive(open && slide > 0.95f);

            UpdateBanner(dt);
            UpdateCall(dt);
            if (toastTimer > 0f) toastTimer -= dt;

            if (!visible) return;

            if (screen == Screen.Conversation && currentConversation != null) phone.MarkRead(currentConversation);
            RefreshIfNeeded();
            if (open && slide > 0.6f && Time.frameCount != openedFrame)
            {
                HandleInput();
                RefreshIfNeeded();
            }
            UpdateStatusBar();
        }

        void SetOpen(bool value)
        {
            open = value;
            GameState.PhoneOpen = value;
            if (player != null)
            {
                player.canMove = !value;
                player.canLook = !value;
            }

            if (value)
            {
                openedFrame = Time.frameCount;
                bannerTimer = 0f;
                if (screen == Screen.Home) selected = MessagesAppIndex;
                audioSource.PlayOneShot(ProceduralSounds.Click, 0.25f);
            }
            else if (screen == Screen.Calling)
            {
                EndCall();
            }
        }

        void HandleInput()
        {
            if (screen == Screen.Calling)
            {
                if (GameInput.BackPressed() || GameInput.ConfirmPressed()) EndCall();
                return;
            }
            if (screen == Screen.Incoming)
            {
                if (GameInput.LeftPressed() || GameInput.UpPressed()) MoveSelection(-1);
                if (GameInput.RightPressed() || GameInput.DownPressed()) MoveSelection(1);
                if (GameInput.ConfirmPressed() && selected >= 0 && selected < focusActions.Count)
                {
                    Tick();
                    focusActions[selected]?.Invoke();
                }
                else if (GameInput.BackPressed())
                {
                    if (phone.IncomingConnected) phone.EndIncoming();
                    else phone.DeclineIncoming();
                }
                return;
            }

            bool up = GameInput.UpPressed(), down = GameInput.DownPressed();
            bool left = GameInput.LeftPressed(), right = GameInput.RightPressed();

            if (screen == Screen.Home)
            {
                if (up) MoveSelection(-4);
                if (down) MoveSelection(4);
                if (left) MoveSelection(-1);
                if (right) MoveSelection(1);
            }
            else
            {
                if (up) MoveSelection(-1);
                if (down) MoveSelection(1);
                if (screen == Screen.Conversation && (left || right)) CycleReply(left ? -1 : 1);
            }

            if (GameInput.ConfirmPressed())
            {
                if (selected >= 0 && selected < focusActions.Count)
                {
                    Tick();
                    focusActions[selected]?.Invoke();
                }
            }
            else if (GameInput.BackPressed())
            {
                Tick();
                GoBack();
            }
        }

        void MoveSelection(int delta)
        {
            int next = selected + delta;
            if (next < 0 || next >= focusActions.Count) return;
            selected = next;
            Tick();
        }

        void CycleReply(int delta)
        {
            var c = currentConversation;
            if (c == null || !c.CanSend || c.quickReplies.Count < 2) return;
            replyIndex = Mod(replyIndex + delta, c.quickReplies.Count);
            Tick();
        }

        void Tick() => audioSource.PlayOneShot(ProceduralSounds.Click, 0.35f);

        void ShowToast(string text)
        {
            toast = text;
            toastTimer = Mathf.Max(1.8f, text.Length * 0.06f);
        }

        void Navigate(Screen next)
        {
            history.Push(screen);
            screen = next;
            selected = 0;
        }

        void GoBack()
        {
            if (history.Count > 0)
            {
                screen = history.Pop();
                selected = screen == Screen.Home ? MessagesAppIndex : 0;
            }
            else if (screen != Screen.Home)
            {
                screen = Screen.Home;
                selected = MessagesAppIndex;
            }
            else
            {
                SetOpen(false);
            }
        }

        // ---------------------------------------------------------------- Ekranı yeniden çizme

        /// <summary>Ekran sadece gösterdiği bir şey değişince baştan kurulur (her karede değil).</summary>
        void RefreshIfNeeded()
        {
            string signature = Signature();
            if (signature == lastSignature && content != null) return;
            Rebuild();
            lastSignature = Signature();
        }

        string Signature()
        {
            string s = (int)screen + "|" + selected + "|" + phone.Version + "|" + replyIndex + "|" + phone.TimeText + "|" + (toastTimer > 0f);
            if (screen == Screen.Conversation && currentConversation != null && currentConversation.typing)
                s += "|t" + (int)(Time.time * 3f) % 3;
            if (phone.ActiveOrder != null) s += "|o" + Mathf.CeilToInt(phone.ActiveOrder.secondsLeft);
            if (screen == Screen.Calling) s += "|c" + (int)callTimer + callOutcome;
            if (screen == Screen.Incoming) s += "|i" + phone.IncomingCaller + phone.IncomingConnected + (int)phone.IncomingSeconds + (int)(Time.time * 2f) % 4;
            return s;
        }

        void Rebuild()
        {
            if (content != null) Destroy(content.gameObject);
            content = Area("Content", screenRect, 0f, 0f, W, H);
            content.SetAsFirstSibling(); // Durum çubuğu üstte kalsın.
            focusActions.Clear();

            switch (screen)
            {
                case Screen.Home: BuildHome(); break;
                case Screen.Messages: BuildMessages(); break;
                case Screen.Conversation: BuildConversation(); break;
                case Screen.Contacts: BuildContacts(); break;
                case Screen.Calling: BuildCalling(); break;
                case Screen.FoodHome: BuildFoodHome(); break;
                case Screen.FoodMenu: BuildFoodMenu(); break;
                case Screen.FoodCheckout: BuildFoodCheckout(); break;
                case Screen.FoodStatus: BuildFoodStatus(); break;
                case Screen.Incoming: BuildIncoming(); break;
            }

            if (selectLast)
            {
                selected = focusActions.Count - 1;
                selectLast = false;
            }
            selected = focusActions.Count == 0 ? 0 : Mathf.Clamp(selected, 0, focusActions.Count - 1);

            if (toastTimer > 0f && !string.IsNullOrEmpty(toast))
            {
                Box(content, 25f, H - 96f, W - 50f, 24f, new Color(0.08f, 0.08f, 0.09f, 0.95f), PhoneGraphics.Rounded(8));
                Label(content, toast, 25f, H - 96f, W - 50f, 24f, 9, Color.white, TextAnchor.MiddleCenter);
            }
        }

        // ---------------------------------------------------------------- Ana ekran

        void BuildHome()
        {
            Box(content, 0f, 0f, W, H, Color.white, PhoneGraphics.Wallpaper());

            string time = phone.TimeText;
            int space = time.IndexOf(' ');
            Label(content, space > 0 ? time.Substring(0, space) : time, 0f, 22f, W, 46f, 40, Color.white, TextAnchor.MiddleCenter);
            Label(content, phone.dateText, 0f, 68f, W, 14f, 10, new Color(1f, 1f, 1f, 0.85f), TextAnchor.MiddleCenter);

            var order = phone.ActiveOrder;
            if (order != null && order.IsActive)
            {
                Box(content, 22f, 90f, W - 44f, 22f, new Color(0f, 0f, 0f, 0.4f), PhoneGraphics.Rounded(8));
                Box(content, 28f, 94f, 14f, 14f, Color.white, PhoneGraphics.Icon(PhoneGraphics.AppIcon.Food));
                Label(content, PhoneSystem.StateText(order.state) + EtaSuffix(order), 46f, 90f, W - 72f, 22f, 9, Color.white);
            }

            // Dock
            Box(content, 6f, 288f, W - 12f, 62f, new Color(1f, 1f, 1f, 0.16f), PhoneGraphics.Rounded(14));

            for (int i = 0; i < Apps.Length; i++)
            {
                bool dock = i >= 4;
                float x = 5f + (i % 4) * 50f + 6f;
                float y = dock ? 299f : 128f;
                if (i == selected) Box(content, x - 3f, y - 3f, 44f, 44f, new Color(1f, 1f, 1f, 0.4f), PhoneGraphics.Rounded(11));
                Box(content, x, y, 38f, 38f, Color.white, PhoneGraphics.Icon(Apps[i]));
                if (!dock) Label(content, AppName(Apps[i]), x - 6f, y + 40f, 50f, 12f, 8, Color.white, TextAnchor.MiddleCenter);

                if (Apps[i] == PhoneGraphics.AppIcon.Messages && phone.UnreadCount > 0)
                {
                    Box(content, x + 27f, y - 5f, 15f, 15f, Red, PhoneGraphics.Circle());
                    Label(content, phone.UnreadCount.ToString(), x + 27f, y - 5f, 15f, 15f, 8, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
                }

                var icon = Apps[i];
                focusActions.Add(() => OpenApp(icon));
            }

            // Sayfa noktaları
            Box(content, W * 0.5f - 7f, 276f, 5f, 5f, Color.white, PhoneGraphics.Circle());
            Box(content, W * 0.5f + 2f, 276f, 5f, 5f, new Color(1f, 1f, 1f, 0.35f), PhoneGraphics.Circle());
        }

        string AppName(PhoneGraphics.AppIcon icon)
        {
            switch (icon)
            {
                case PhoneGraphics.AppIcon.Food: return phone.deliveryAppName;
                case PhoneGraphics.AppIcon.Messages: return "Messages";
                case PhoneGraphics.AppIcon.Phone: return "Phone";
                default: return icon.ToString();
            }
        }

        void OpenApp(PhoneGraphics.AppIcon icon)
        {
            switch (icon)
            {
                case PhoneGraphics.AppIcon.Messages: Navigate(Screen.Messages); break;
                case PhoneGraphics.AppIcon.Phone: Navigate(Screen.Contacts); break;
                case PhoneGraphics.AppIcon.Food:
                    // Aktif sipariş varsa takip edilebilsin; yoksa önce görevler bitmeli.
                    if (!phone.OrderingAllowed && (phone.ActiveOrder == null || !phone.ActiveOrder.IsActive))
                        ShowToast(phone.orderBlockedReason);
                    else
                        Navigate(Screen.FoodHome);
                    break;
                case PhoneGraphics.AppIcon.Camera: ShowToast("Camera is not available."); break;
                case PhoneGraphics.AppIcon.Photos: ShowToast("No photos."); break;
                case PhoneGraphics.AppIcon.Clock: ShowToast("No alarms set."); break;
                case PhoneGraphics.AppIcon.Notes: ShowToast("No notes."); break;
                default: ShowToast("Not now."); break;
            }
        }

        // ---------------------------------------------------------------- Mesajlar listesi

        void BuildMessages()
        {
            Box(content, 0f, 0f, W, H, Black);
            Label(content, "Messages", 10f, 18f, W - 20f, 24f, 16, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
            Box(content, 0f, 45f, W, 1f, SeparatorColor);

            var list = phone.ConversationsByRecent();
            if (list.Count == 0)
            {
                Label(content, "No Messages", 0f, 150f, W, 20f, 11, Gray, TextAnchor.MiddleCenter);
                return;
            }

            const float top = 46f, rowH = 44f;
            int visibleRows = Mathf.FloorToInt((H - top) / rowH);
            int first = Mathf.Clamp(selected - visibleRows + 1, 0, Mathf.Max(0, list.Count - visibleRows));

            for (int i = 0; i < list.Count; i++)
            {
                var c = list[i];
                focusActions.Add(() => OpenConversation(c));

                int row = i - first;
                if (row < 0 || row >= visibleRows) continue;
                float y = top + row * rowH;

                if (i == selected) Box(content, 0f, y, W, rowH, SelectedColor);
                if (c.unread) Box(content, 3f, y + 19f, 6f, 6f, Blue, PhoneGraphics.Circle());
                Avatar(content, c.contact, 12f, y + 7f, 30f);

                var last = c.LastMessage;
                Label(content, c.contact, 48f, y + 5f, W - 110f, 14f, 11, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
                Label(content, last != null ? last.time : "", W - 62f, y + 5f, 56f, 14f, 8, Gray, TextAnchor.MiddleRight);

                string preview;
                if (c.blocked) preview = "<color=#ff5a4f>Blocked</color>";
                else if (c.typing) preview = "<i>typing...</i>";
                else preview = last != null ? Trim((last.fromMe ? "You: " : "") + last.text, 58) : "";
                Label(content, preview, 48f, y + 19f, W - 56f, 23f, 9, Gray, TextAnchor.UpperLeft);
                Box(content, 48f, y + rowH - 1f, W - 48f, 1f, SeparatorColor);
            }
        }

        void OpenConversation(Conversation c)
        {
            currentConversation = c;
            replyIndex = 0;
            phone.MarkRead(c);
            Navigate(Screen.Conversation);
            selectLast = true;
        }

        // ---------------------------------------------------------------- Mesajlaşma ekranı

        void BuildConversation()
        {
            var c = currentConversation;
            Box(content, 0f, 0f, W, H, Black);

            // Başlık: geri oku, avatar, isim
            Box(content, 0f, 0f, W, 52f, HeaderColor);
            Box(content, 0f, 52f, W, 1f, SeparatorColor);
            Label(content, "<", 6f, 20f, 16f, 22f, 16, Blue, TextAnchor.MiddleLeft, FontStyle.Bold);
            Avatar(content, c.contact, W * 0.5f - 11f, 17f, 22f);
            Label(content, c.contact, 20f, 40f, W - 40f, 11f, 8, Color.white, TextAnchor.MiddleCenter);

            float areaTop = 53f;
            if (c.blocked)
            {
                Box(content, 0f, areaTop, W, 24f, new Color(0.06f, 0.06f, 0.07f, 1f));
                Label(content, "You blocked this number.", 0f, areaTop, W, 24f, 9, Gray, TextAnchor.MiddleCenter);
                areaTop += 25f;
            }
            else if (c.canBlock)
            {
                Box(content, 0f, areaTop, W, 26f, new Color(0.06f, 0.06f, 0.07f, 1f));
                Label(content, "Not in your contacts", 10f, areaTop, 120f, 26f, 9, Gray);
                bool blockSelected = selected == 0;
                Box(content, W - 60f, areaTop + 4f, 50f, 18f, new Color(Red.r, Red.g, Red.b, blockSelected ? 0.45f : 0.16f), PhoneGraphics.Rounded(7));
                Label(content, "Block", W - 60f, areaTop + 4f, 50f, 18f, 9, blockSelected ? Color.white : Red, TextAnchor.MiddleCenter, FontStyle.Bold);
                focusActions.Add(() => phone.Block(c.contact));
                areaTop += 27f;
            }

            const float barH = 40f;
            float barY = H - barH;
            BuildBubbles(c, areaTop, barY);

            // Yazı alanı
            Box(content, 0f, barY, W, barH, HeaderColor);
            Box(content, 0f, barY, W, 1f, SeparatorColor);
            bool inputSelected = selected == focusActions.Count; // yazı alanı her zaman son seçenek
            Box(content, 8f, barY + 7f, 160f, 26f, inputSelected ? new Color(0.21f, 0.21f, 0.23f, 1f) : new Color(0.14f, 0.14f, 0.15f, 1f), PhoneGraphics.Rounded(10));

            string fieldText;
            Color fieldColor = Gray;
            int replyCount = c.quickReplies.Count;
            if (c.blocked) fieldText = "Blocked";
            else if (c.awaitingReply) fieldText = c.typing ? "<i>" + c.contact + " is typing...</i>" : "<i>Waiting for reply...</i>";
            else if (replyCount > 0)
            {
                replyIndex = Mod(replyIndex, replyCount);
                fieldText = Trim(c.quickReplies[replyIndex], 44);
                fieldColor = Color.white;
            }
            else fieldText = "Text Message";

            bool showCounter = c.CanSend && replyCount > 1;
            Label(content, fieldText, 17f, barY + 7f, showCounter ? 112f : 146f, 26f, 9, fieldColor);
            if (showCounter)
                Label(content, "< " + (replyIndex + 1) + "/" + replyCount + " >", 128f, barY + 7f, 38f, 26f, 8, Gray, TextAnchor.MiddleRight);

            Box(content, 176f, barY + 7f, 26f, 26f, c.CanSend ? Blue : new Color(0.24f, 0.24f, 0.26f, 1f), PhoneGraphics.Circle());
            Label(content, "↑", 176f, barY + 7f, 26f, 26f, 14, c.CanSend ? Color.white : Gray, TextAnchor.MiddleCenter, FontStyle.Bold);
            focusActions.Add(TrySend);
        }

        void TrySend()
        {
            var c = currentConversation;
            if (c == null || !c.CanSend)
            {
                audioSource.PlayOneShot(ProceduralSounds.Locked, 0.35f);
                return;
            }

            string text = c.quickReplies[Mod(replyIndex, c.quickReplies.Count)];
            if (phone.SendMessageTo(c.contact, text))
            {
                replyIndex = 0;
                audioSource.PlayOneShot(ProceduralSounds.Click, 0.8f);
            }
        }

        struct ChatItem
        {
            public RectTransform rect;
            public float height;
            public float gapAbove;
        }

        /// <summary>Balonları alttan yukarı dizer; en yeni mesaj en altta. Sığmayanlar maskeyle kesilir.</summary>
        void BuildBubbles(Conversation c, float top, float bottom)
        {
            float areaH = bottom - top;
            var area = Area("Messages", content, 0f, top, W, areaH);
            area.gameObject.AddComponent<RectMask2D>();

            var items = new List<ChatItem>();
            int start = Mathf.Max(0, c.messages.Count - 25);
            string lastTime = null;
            bool? lastFromMe = null;

            for (int i = start; i < c.messages.Count; i++)
            {
                var m = c.messages[i];
                if (m.time != lastTime)
                {
                    var stamp = Area("Time", area, 0f, 0f, W, 12f);
                    Label(stamp, (i == start ? "Today " : "") + m.time, 0f, 0f, W, 12f, 7, Gray, TextAnchor.MiddleCenter);
                    items.Add(new ChatItem { rect = stamp, height = 12f, gapAbove = 8f });
                    lastTime = m.time;
                    lastFromMe = null;
                }

                var bubble = Bubble(area, m.text, m.fromMe, out float h);
                items.Add(new ChatItem { rect = bubble, height = h, gapAbove = lastFromMe == m.fromMe ? 2f : 5f });
                lastFromMe = m.fromMe;
            }

            var lastMessage = c.LastMessage;
            if (lastMessage != null && lastMessage.fromMe && !c.blocked)
            {
                var delivered = Area("Delivered", area, 0f, 0f, W, 10f);
                Label(delivered, "Delivered", 0f, 0f, W - 10f, 10f, 7, Gray, TextAnchor.MiddleRight);
                items.Add(new ChatItem { rect = delivered, height = 10f, gapAbove = 1f });
            }

            if (c.typing)
            {
                int phase = (int)(Time.time * 3f) % 3;
                string dots = "";
                for (int d = 0; d < 3; d++)
                    dots += (d == phase ? "<color=#ffffff>•</color>" : "<color=#77777c>•</color>") + (d < 2 ? " " : "");
                var typing = Area("Typing", area, 8f, 0f, 38f, 20f);
                var image = typing.gameObject.AddComponent<Image>();
                SetSprite(image, PhoneGraphics.Rounded(9), IncomingColor);
                Label(typing, dots, 0f, 0f, 38f, 20f, 11, Color.white, TextAnchor.MiddleCenter);
                items.Add(new ChatItem { rect = typing, height = 20f, gapAbove = 5f });
            }

            if (items.Count == 0 && !c.blocked)
                Label(area, "No messages yet.", 0f, areaH * 0.5f - 8f, W, 16f, 9, Gray, TextAnchor.MiddleCenter);

            float y = areaH - 6f;
            for (int i = items.Count - 1; i >= 0; i--)
            {
                y -= items[i].height;
                var rt = items[i].rect;
                rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, -y);
                y -= items[i].gapAbove;
                if (y < -40f) break;
            }
        }

        RectTransform Bubble(RectTransform area, string text, bool fromMe, out float height)
        {
            const float maxTextW = 128f, padX = 7f, padY = 4f;
            var rt = Area(fromMe ? "Sent" : "Received", area, 0f, 0f, 20f, 20f);
            var image = rt.gameObject.AddComponent<Image>();
            SetSprite(image, PhoneGraphics.Rounded(9), fromMe ? Blue : IncomingColor);

            var label = Label(rt, text, padX, padY, maxTextW, 12f, 10, Color.white, TextAnchor.UpperLeft);
            label.supportRichText = false;
            label.verticalOverflow = VerticalWrapMode.Overflow;

            // Önce tek satır genişliğini ölç; uzun mesajlar en fazla maxTextW genişlikte alt satıra geçer.
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            float textW = Mathf.Min(Mathf.Ceil(label.preferredWidth) + 1f, maxTextW);
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.rectTransform.sizeDelta = new Vector2(textW, 12f);
            float textH = Mathf.Max(12f, Mathf.Ceil(label.preferredHeight));
            label.rectTransform.sizeDelta = new Vector2(textW, textH);

            float bw = textW + padX * 2f;
            height = textH + padY * 2f;
            rt.sizeDelta = new Vector2(bw, height);
            rt.anchoredPosition = new Vector2(fromMe ? W - 8f - bw : 8f, 0f);
            return rt;
        }

        // ---------------------------------------------------------------- Rehber ve arama

        void BuildContacts()
        {
            Box(content, 0f, 0f, W, H, Black);
            Label(content, "Contacts", 10f, 18f, W - 20f, 24f, 16, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
            Box(content, 0f, 45f, W, 1f, SeparatorColor);

            const float top = 46f, rowH = 38f;
            for (int i = 0; i < phone.contacts.Count; i++)
            {
                string name = phone.contacts[i];
                float y = top + i * rowH;
                if (i == selected) Box(content, 0f, y, W, rowH, SelectedColor);
                Avatar(content, name, 10f, y + 6f, 26f);
                Label(content, name, 44f, y + 5f, W - 80f, 14f, 11, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
                Label(content, "mobile", 44f, y + 19f, W - 80f, 12f, 8, Gray);
                Box(content, W - 30f, y + 10f, 18f, 18f, Color.white, PhoneGraphics.Icon(PhoneGraphics.AppIcon.Phone));
                Box(content, 44f, y + rowH - 1f, W - 44f, 1f, SeparatorColor);
                focusActions.Add(() => StartCall(name));
            }
        }

        void BuildCalling()
        {
            Box(content, 0f, 0f, W, H, Color.white, PhoneGraphics.Wallpaper());
            Box(content, 0f, 0f, W, H, new Color(0f, 0f, 0f, 0.6f));

            Avatar(content, callContact, W * 0.5f - 32f, 52f, 64f);
            Label(content, callContact, 0f, 124f, W, 26f, 18, Color.white, TextAnchor.MiddleCenter);

            string status;
            Color statusColor = new Color(1f, 1f, 1f, 0.75f);
            if (callOutcome != null)
            {
                bool connected = callOutcome.StartsWith("Connected");
                status = connected ? "00:" + Mathf.FloorToInt(Mathf.Max(0f, callTimer - phone.callRingSeconds)).ToString("00") : callOutcome;
                statusColor = connected ? Color.white : Red;
            }
            else
            {
                status = "calling mobile" + new string('.', (int)callTimer % 4);
            }
            Label(content, status, 0f, 150f, W, 16f, 10, statusColor, TextAnchor.MiddleCenter);

            string[] buttons = { "mute", "keypad", "speaker" };
            for (int i = 0; i < buttons.Length; i++)
            {
                float x = 27f + i * 60f;
                Box(content, x, 200f, 36f, 36f, new Color(1f, 1f, 1f, 0.18f), PhoneGraphics.Circle());
                Label(content, buttons[i], x - 12f, 238f, 60f, 12f, 8, Color.white, TextAnchor.MiddleCenter);
            }

            Box(content, W * 0.5f - 23f, 280f, 46f, 46f, Red, PhoneGraphics.Circle());
            Box(content, W * 0.5f - 11f, 300f, 22f, 7f, Color.white, PhoneGraphics.Rounded(3));
            Label(content, "End", 0f, 328f, W, 12f, 8, Color.white, TextAnchor.MiddleCenter);
            focusActions.Add(EndCall);
        }

        void StartCall(string contact)
        {
            Navigate(Screen.Calling);
            callContact = contact;
            callOutcome = null;
            callTimer = 0f;
            audioSource.clip = ProceduralSounds.Ringback;
            audioSource.loop = true;
            audioSource.Play();
        }

        void UpdateCall(float dt)
        {
            if (screen != Screen.Calling || phone == null) return;

            callTimer += dt;
            if (callOutcome == null && callTimer >= phone.callRingSeconds)
            {
                callOutcome = phone.StartCall(callContact);
                audioSource.Stop();
                outcomeTimer = phone.CallOutcomeSeconds(callContact);
            }
            else if (callOutcome != null)
            {
                outcomeTimer -= dt;
                // Konuşma (seçmeli diyalog) sürerken arama kapanmaz.
                if (phone.holdCall) outcomeTimer = Mathf.Max(outcomeTimer, 1.5f);
                if (outcomeTimer <= 0f) EndCall();
            }
        }

        void EndCall()
        {
            audioSource.Stop();
            audioSource.loop = false;
            callOutcome = null;
            if (screen == Screen.Calling) GoBack();
        }

        // ---------------------------------------------------------------- Yemek uygulaması (MunchRun)

        void FoodHeader(string title, string subtitle, bool back)
        {
            Box(content, 0f, 0f, W, H, Black);
            Box(content, 0f, 0f, W, 56f, Orange);
            float x = 10f;
            if (back)
            {
                Label(content, "<", 6f, 18f, 14f, 20f, 15, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
                x = 22f;
            }
            Label(content, title, x, 18f, W - x - 8f, 20f, 14, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
            Label(content, subtitle, x, 37f, W - x - 8f, 13f, 8, new Color(1f, 1f, 1f, 0.85f));
        }

        void BuildFoodHome()
        {
            FoodHeader(phone.deliveryAppName, "Delivering to: Home", false);

            var order = phone.ActiveOrder;
            if (order != null && order.IsActive)
            {
                Box(content, 8f, 66f, W - 16f, 62f, selected == 0 ? CardSelectedColor : CardColor, PhoneGraphics.Rounded(8));
                Label(content, "CURRENT ORDER", 18f, 72f, W - 36f, 12f, 7, Gray);
                Label(content, order.item.name, 18f, 85f, W - 36f, 16f, 11, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
                Label(content, PhoneSystem.StateText(order.state) + EtaSuffix(order), 18f, 103f, W - 36f, 14f, 9, Orange);
                Label(content, "Track >", W - 64f, 103f, 46f, 14f, 8, Gray, TextAnchor.MiddleRight);
                focusActions.Add(() => Navigate(Screen.FoodStatus));
                return;
            }

            Label(content, "Restaurants near you", 10f, 62f, W - 20f, 16f, 11, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);

            string[] cuisines = { "Pizza · Italian", "Burgers · American", "Chinese · Noodles" };
            string[] ratings = { "4.6", "4.3", "4.4" };
            Color[] colors = { new Color(0.78f, 0.2f, 0.16f), new Color(0.62f, 0.38f, 0.16f), new Color(0.85f, 0.62f, 0.1f) };

            const float top = 82f, cardH = 58f, step = 64f;
            int visible = Mathf.FloorToInt((H - top) / step);
            int first = Mathf.Clamp(selected - visible + 1, 0, Mathf.Max(0, phone.restaurants.Count - visible));
            for (int i = 0; i < phone.restaurants.Count; i++)
            {
                var r = phone.restaurants[i];
                focusActions.Add(() =>
                {
                    currentRestaurant = r;
                    Navigate(Screen.FoodMenu);
                });

                int row = i - first;
                if (row < 0 || row >= visible) continue;
                float y = top + row * step;
                Box(content, 8f, y, W - 16f, cardH, i == selected ? CardSelectedColor : CardColor, PhoneGraphics.Rounded(8));
                Box(content, 15f, y + 8f, 42f, 42f, colors[i % colors.Length], PhoneGraphics.Rounded(7));
                Label(content, r.name.Substring(0, 1), 15f, y + 8f, 42f, 42f, 20, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
                Label(content, r.name, 64f, y + 7f, W - 80f, 15f, 11, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
                Label(content, i < cuisines.Length ? cuisines[i] : "Restaurant", 64f, y + 22f, W - 80f, 12f, 8, Gray);
                Label(content, (i < ratings.Length ? ratings[i] + " rating · " : "") + "15-25 min · $2.99", 64f, y + 35f, W - 80f, 12f, 8, Gray);
            }
        }

        void BuildFoodMenu()
        {
            var r = currentRestaurant;
            FoodHeader(r.name, "15-25 min · $2.99 delivery", true);
            Label(content, "Menu", 10f, 62f, W - 20f, 16f, 11, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);

            const float top = 80f, rowH = 44f;
            for (int i = 0; i < r.items.Count; i++)
            {
                var item = r.items[i];
                float y = top + i * rowH;
                bool isSelected = i == selected;
                if (isSelected) Box(content, 0f, y, W, rowH, SelectedColor);
                Label(content, item.name, 10f, y + 6f, W - 70f, 16f, 11, Color.white);
                Label(content, item.price, 10f, y + 22f, W - 70f, 14f, 9, Gray);
                Box(content, W - 52f, y + 13f, 42f, 18f, isSelected ? Orange : new Color(Orange.r, Orange.g, Orange.b, 0.25f), PhoneGraphics.Rounded(8));
                Label(content, "Add", W - 52f, y + 13f, 42f, 18f, 9, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
                Box(content, 10f, y + rowH - 1f, W - 10f, 1f, SeparatorColor);

                focusActions.Add(() =>
                {
                    currentItem = item;
                    Navigate(Screen.FoodCheckout);
                });
            }
        }

        void BuildFoodCheckout()
        {
            var r = currentRestaurant;
            var item = currentItem;
            FoodHeader("Checkout", r.name, true);

            float price = ParsePrice(item.price);
            Box(content, 8f, 64f, W - 16f, 44f, CardColor, PhoneGraphics.Rounded(8));
            Label(content, "YOUR ORDER", 18f, 68f, W - 36f, 12f, 7, Gray);
            Label(content, "1x " + item.name, 18f, 82f, W - 90f, 18f, 10, Color.white);
            Label(content, Money(price), W - 80f, 82f, 62f, 18f, 10, Color.white, TextAnchor.MiddleRight);

            float y = 122f;
            CheckoutLine("Subtotal", Money(price), y, false);
            CheckoutLine("Delivery fee", Money(DeliveryFee), y + 16f, false);
            Box(content, 10f, y + 36f, W - 20f, 1f, SeparatorColor);
            CheckoutLine("Total", Money(price + DeliveryFee), y + 42f, true);

            Label(content, "DELIVER TO", 10f, 194f, W - 20f, 12f, 7, Gray);
            Label(content, "Home · Leave at door: No", 10f, 206f, W - 20f, 14f, 10, Color.white);
            Label(content, "PAYMENT", 10f, 226f, W - 20f, 12f, 7, Gray);
            Label(content, "Dad's card ending in 0417", 10f, 238f, W - 20f, 14f, 10, Color.white);

            Box(content, 10f, 300f, W - 20f, 34f, Orange, PhoneGraphics.Rounded(12));
            Label(content, "Place order · " + Money(price + DeliveryFee), 10f, 300f, W - 20f, 34f, 11, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);

            focusActions.Add(() =>
            {
                if (phone.PlaceOrder(r, item))
                {
                    history.Clear();
                    history.Push(Screen.Home);
                    history.Push(Screen.FoodHome);
                    screen = Screen.FoodStatus;
                    selected = 0;
                }
                else
                {
                    ShowToast(phone.OrderingAllowed ? "You already have an active order." : phone.orderBlockedReason);
                }
            });
        }

        void CheckoutLine(string name, string value, float y, bool bold)
        {
            var style = bold ? FontStyle.Bold : FontStyle.Normal;
            Label(content, name, 10f, y, 120f, 14f, bold ? 11 : 9, bold ? Color.white : Gray, TextAnchor.MiddleLeft, style);
            Label(content, value, W - 90f, y, 80f, 14f, bold ? 11 : 9, bold ? Color.white : Gray, TextAnchor.MiddleRight, style);
        }

        void BuildFoodStatus()
        {
            FoodHeader("Order status", phone.deliveryAppName, true);
            var order = phone.ActiveOrder;
            if (order == null)
            {
                Label(content, "No active order.", 0f, 150f, W, 20f, 11, Gray, TextAnchor.MiddleCenter);
                return;
            }

            string title, subtitle;
            switch (order.state)
            {
                case OrderState.Preparing: title = "Preparing your order"; subtitle = "Estimated arrival" + EtaSuffix(order); break;
                case OrderState.OnTheWay: title = "On the way"; subtitle = "Estimated arrival" + EtaSuffix(order); break;
                case OrderState.Arriving: title = "Your driver is here"; subtitle = "Meet " + order.driverName + " at the door."; break;
                default: title = "Delivered"; subtitle = "Enjoy your meal!"; break;
            }
            Label(content, title, 10f, 64f, W - 20f, 20f, 14, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
            Label(content, subtitle, 10f, 84f, W - 20f, 14f, 9, Gray);

            int step = order.state == OrderState.Preparing ? 0 : order.state == OrderState.OnTheWay ? 1 : 2;
            string[] steps = { "Preparing", "On the way", "Arrived" };
            for (int i = 0; i < 3; i++)
            {
                float x = 10f + i * 65f;
                Box(content, x, 106f, 60f, 5f, i <= step ? Orange : new Color(1f, 1f, 1f, 0.15f), PhoneGraphics.Rounded(2));
                Label(content, steps[i], x, 113f, 60f, 11f, 7, i <= step ? Color.white : Gray);
            }

            Box(content, 8f, 134f, W - 16f, 44f, CardColor, PhoneGraphics.Rounded(8));
            Label(content, order.restaurant.name.ToUpperInvariant(), 18f, 138f, W - 36f, 12f, 7, Gray);
            Label(content, "1x " + order.item.name, 18f, 152f, W - 36f, 18f, 10, Color.white);

            if (order.state != OrderState.Preparing)
            {
                Box(content, 8f, 186f, W - 16f, 50f, CardColor, PhoneGraphics.Rounded(8));
                Box(content, 16f, 195f, 32f, 32f, new Color(0.36f, 0.38f, 0.44f), PhoneGraphics.Circle());
                Label(content, order.driverName.Substring(0, 1), 16f, 195f, 32f, 32f, 14, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
                Label(content, order.driverName, 56f, 195f, W - 80f, 16f, 11, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
                Label(content, "Your " + phone.deliveryAppName + " driver", 56f, 211f, W - 80f, 14f, 8, Gray);
            }
        }

        string EtaSuffix(DeliveryOrder order)
        {
            if (order.state >= OrderState.Arriving) return "";
            int minutes = Mathf.Max(1, Mathf.CeilToInt(order.secondsLeft / 60f * 10f));
            return " · ~" + minutes + " min";
        }

        static float ParsePrice(string price)
        {
            float.TryParse(price.Replace("$", "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float value);
            return value;
        }

        static string Money(float value) => "$" + value.ToString("0.00", CultureInfo.InvariantCulture);

        // ---------------------------------------------------------------- Durum çubuğu ve bildirim

        void UpdateStatusBar()
        {
            statusTime.text = phone.TimeText;
            statusBattery.text = phone.battery + "%";
            batteryFill.sizeDelta = new Vector2(Mathf.Max(1f, 13f * phone.battery / 100f), 4f);
            batteryFill.GetComponent<Image>().color = phone.battery <= 20 ? Red : Color.white;
        }

        void UpdateBanner(float dt)
        {
            bool show = bannerTimer > 0f && !open;
            bannerRect.gameObject.SetActive(show);
            if (!show) return;

            bannerTimer -= dt;
            float elapsed = bannerSeconds - bannerTimer;
            float t = Smooth(Mathf.Clamp01(Mathf.Min(elapsed, bannerTimer) / 0.25f));
            bannerRect.anchoredPosition = new Vector2(0f, Mathf.Lerp(60f, -8f, t));
        }

        // ---------------------------------------------------------------- Telefon gövdesi (bir kez kurulur)

        void BuildFrame()
        {
            var canvasObject = new GameObject("PhoneCanvas");
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.AddComponent<Canvas>();
            // Yazılar ekranın gerçek çözünürlüğünde çizilir: oyun dünyası pikselli, yazılar okunaklı.
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.worldCamera = targetCamera;
            canvas.planeDistance = 0.12f;
            canvas.sortingOrder = 10;
            var scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(640f, 448f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f;
            canvasRoot = (RectTransform)canvasObject.transform;

            // Arka planı karartan perde
            var dimObject = new GameObject("Dim", typeof(RectTransform));
            dimObject.transform.SetParent(canvasRoot, false);
            var dimRect = (RectTransform)dimObject.transform;
            dimRect.anchorMin = Vector2.zero;
            dimRect.anchorMax = Vector2.one;
            dimRect.offsetMin = dimRect.offsetMax = Vector2.zero;
            dimImage = dimObject.AddComponent<Image>();
            dimImage.color = new Color(0f, 0f, 0f, 0f);
            dimImage.raycastTarget = false;

            // Kontrol ipuçları (telefonun solunda)
            var hintObject = new GameObject("Hint", typeof(RectTransform));
            hintObject.transform.SetParent(canvasRoot, false);
            var hintRect = (RectTransform)hintObject.transform;
            hintRect.anchorMin = hintRect.anchorMax = new Vector2(0f, 0f);
            hintRect.pivot = new Vector2(0f, 0f);
            hintRect.anchoredPosition = new Vector2(16f, 16f);
            hintRect.sizeDelta = new Vector2(170f, 80f);
            hintText = hintObject.AddComponent<Text>();
            hintText.font = font;
            hintText.fontSize = 10;
            hintText.color = new Color(1f, 1f, 1f, 0.6f);
            hintText.alignment = TextAnchor.LowerLeft;
            hintText.raycastTarget = false;
            hintText.text = "W A S D   move\nA / D   change reply\nE   open / send\nQ   back\nTAB   put phone away";
            hintObject.SetActive(false);

            // Telefon gövdesi: ince gri çerçeve + siyah gövde
            var frameObject = new GameObject("Phone", typeof(RectTransform));
            frameObject.transform.SetParent(canvasRoot, false);
            phoneRect = (RectTransform)frameObject.transform;
            phoneRect.anchorMin = phoneRect.anchorMax = new Vector2(0.5f, 0.5f);
            phoneRect.pivot = new Vector2(0.5f, 0.5f);
            phoneRect.sizeDelta = new Vector2(BodyW, BodyH);
            SetSprite(frameObject.AddComponent<Image>(), PhoneGraphics.Rounded(30), new Color(0.24f, 0.24f, 0.26f, 1f));

            Box(phoneRect, -2f, 92f, 2f, 22f, new Color(0.2f, 0.2f, 0.22f, 1f));  // ses +
            Box(phoneRect, -2f, 120f, 2f, 22f, new Color(0.2f, 0.2f, 0.22f, 1f)); // ses -
            Box(phoneRect, BodyW, 100f, 2f, 30f, new Color(0.2f, 0.2f, 0.22f, 1f)); // kilit tuşu
            Box(phoneRect, 2f, 2f, BodyW - 4f, BodyH - 4f, new Color(0.05f, 0.05f, 0.06f, 1f), PhoneGraphics.Rounded(28));

            Box(phoneRect, BodyW * 0.5f - 22f, 18f, 44f, 5f, new Color(0.16f, 0.16f, 0.18f, 1f), PhoneGraphics.Rounded(2)); // ahize
            Box(phoneRect, BodyW * 0.5f - 42f, 16f, 8f, 8f, new Color(0.1f, 0.11f, 0.16f, 1f), PhoneGraphics.Circle());    // ön kamera
            Box(phoneRect, BodyW * 0.5f - 17f, BodyH - 43f, 34f, 34f, new Color(0.18f, 0.18f, 0.2f, 1f), PhoneGraphics.Circle()); // ana tuş
            Box(phoneRect, BodyW * 0.5f - 15f, BodyH - 41f, 30f, 30f, new Color(0.06f, 0.06f, 0.07f, 1f), PhoneGraphics.Circle());

            // Ekran
            var screenImage = Box(phoneRect, 11f, 38f, W, H, Black);
            screenRect = screenImage.rectTransform;
            screenRect.gameObject.AddComponent<RectMask2D>();

            // Durum çubuğu
            statusTime = Label(screenRect, "", 7f, 1f, 70f, 14f, 9, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
            for (int i = 0; i < 4; i++)
            {
                float h = 3f + i * 1.6f;
                Box(screenRect, W - 86f + i * 3.2f, 11f - h, 2.2f, h, Color.white);
            }
            Label(screenRect, "LTE", W - 72f, 1f, 20f, 14f, 8, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
            statusBattery = Label(screenRect, "", W - 52f, 1f, 26f, 14f, 8, Color.white, TextAnchor.MiddleRight);
            Box(screenRect, W - 24f, 4f, 17f, 8f, Color.white, PhoneGraphics.Rounded(2));
            Box(screenRect, W - 23f, 5f, 15f, 6f, Black);
            batteryFill = Box(screenRect, W - 22f, 6f, 13f, 4f, Color.white).rectTransform;
            Box(screenRect, W - 7f, 6f, 1.5f, 4f, Color.white);

            phoneRect.gameObject.SetActive(false);
            dimObject.SetActive(false);

            // Telefon kapalıyken gelen mesaj bildirimi (ekranın üstünde)
            var bannerObject = new GameObject("Notification", typeof(RectTransform));
            bannerObject.transform.SetParent(canvasRoot, false);
            bannerRect = (RectTransform)bannerObject.transform;
            bannerRect.anchorMin = bannerRect.anchorMax = new Vector2(0.5f, 1f);
            bannerRect.pivot = new Vector2(0.5f, 1f);
            bannerRect.sizeDelta = new Vector2(300f, 48f);
            SetSprite(bannerObject.AddComponent<Image>(), PhoneGraphics.Rounded(10), new Color(0.13f, 0.13f, 0.15f, 0.96f));
            bannerIcon = Box(bannerRect, 8f, 6f, 13f, 13f, Color.white, PhoneGraphics.Icon(PhoneGraphics.AppIcon.Messages));
            bannerApp = Label(bannerRect, "MESSAGES", 26f, 5f, 200f, 14f, 8, Gray);
            Label(bannerRect, "now", 240f, 5f, 52f, 14f, 8, Gray, TextAnchor.MiddleRight);
            bannerTitle = Label(bannerRect, "", 8f, 20f, 284f, 13f, 10, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
            bannerBody = Label(bannerRect, "", 8f, 32f, 284f, 13f, 9, Color.white);
            bannerBody.supportRichText = false;
            bannerObject.SetActive(false);
        }

        // ---------------------------------------------------------------- Yardımcılar

        void Avatar(RectTransform parent, string name, float x, float y, float size)
        {
            if (phone != null && name == phone.deliveryAppName)
            {
                Box(parent, x, y, size, size, Color.white, PhoneGraphics.Icon(PhoneGraphics.AppIcon.Food));
                return;
            }

            bool known = phone != null && phone.contacts.Contains(name);
            Box(parent, x, y, size, size, AvatarColor(name, known), PhoneGraphics.Circle());
            string initial = known && name.Length > 0 ? name.Substring(0, 1).ToUpperInvariant() : "?";
            Label(parent, initial, x, y, size, size, Mathf.RoundToInt(size * 0.45f), Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
        }

        static Color AvatarColor(string name, bool known)
        {
            if (!known) return new Color(0.42f, 0.43f, 0.47f);
            if (name == "Mom") return new Color(0.84f, 0.42f, 0.6f);
            if (name == "Dad") return new Color(0.3f, 0.5f, 0.85f);
            Color[] palette = { new Color(0.35f, 0.7f, 0.45f), new Color(0.85f, 0.55f, 0.25f), new Color(0.6f, 0.45f, 0.85f) };
            int hash = 0;
            foreach (char ch in name) hash = hash * 31 + ch;
            return palette[Mod(hash, palette.Length)];
        }

        /// <summary>Sol üst köşeye göre konumlanan boş bir alan.</summary>
        static RectTransform Area(string name, RectTransform parent, float x, float y, float w, float h)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        static Image Box(RectTransform parent, float x, float y, float w, float h, Color color, Sprite sprite = null)
        {
            var image = Area("Box", parent, x, y, w, h).gameObject.AddComponent<Image>();
            SetSprite(image, sprite, color);
            return image;
        }

        static void SetSprite(Image image, Sprite sprite, Color color)
        {
            image.sprite = sprite;
            image.type = sprite != null && sprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            image.color = color;
            image.raycastTarget = false;
        }

        Text Label(RectTransform parent, string text, float x, float y, float w, float h, int size, Color color,
            TextAnchor anchor = TextAnchor.MiddleLeft, FontStyle style = FontStyle.Normal)
        {
            var label = Area("Text", parent, x, y, w, h).gameObject.AddComponent<Text>();
            label.font = font;
            label.fontSize = size;
            label.fontStyle = style;
            label.alignment = anchor;
            label.color = color;
            label.supportRichText = true;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.raycastTarget = false;
            label.text = text;
            return label;
        }

        static string Trim(string text, int max) => text.Length > max ? text.Substring(0, max - 3) + "..." : text;

        static int Mod(int value, int m) => m <= 0 ? 0 : ((value % m) + m) % m;

        static float Smooth(float t) => t * t * (3f - 2f * t);
    }
}
