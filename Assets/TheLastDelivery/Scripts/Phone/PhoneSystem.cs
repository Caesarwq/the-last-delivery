using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Ethan'ın telefonunun "beyni": oyun içi saat, mesajlar, numara engelleme, aramalar ve yemek siparişi.
    /// Ekranda nasıl göründüğü PhoneUI'da. Hikâye kodları bu sınıfı kullanır, örneğin:
    /// PhoneSystem.Instance.ReceiveMessage("Dad", "Working late tonight.");
    /// </summary>
    public class PhoneSystem : MonoBehaviour
    {
        public static PhoneSystem Instance { get; private set; }

        [Header("Oyun içi saat")]
        [Tooltip("Başlangıç saati (24 saat). 21.5 = 21:30.")]
        public float startHour = 21.5f;
        [Tooltip("Gerçek 1 saniyede oyunda kaç saniye geçer.")]
        public float clockSpeed = 1f;
        [Range(0, 100)] public int battery = 62;
        [Tooltip("Kilit ve ana ekranda görünen tarih.")]
        public string dateText = "Wednesday, October 18";

        [Header("Rehber")]
        public List<string> contacts = new List<string> { "Mom", "Dad" };
        [Tooltip("Arama yapılınca ne kadar çalacağı (saniye).")]
        public float callRingSeconds = 6f;

        [Header("Yemek uygulaması")]
        public string deliveryAppName = "MunchRun";
        public string driverName = "Daniel";
        [Tooltip("Siparişin kapıya gelme süresi (gerçek saniye).")]
        public float deliverySeconds = 60f;
        [Tooltip("Açıksa süre bitince sipariş kendiliğinden 'kapıda' olur. Kurye (Daniel) sahnedeyse DeliveryManager bunu kapatır; kapıya gelince kendisi geçirir.")]
        public bool autoArrive = true;
        [Tooltip("Doluysa yemek uygulaması açılmaz ve bu yazı gösterilir (örn. önce ev işleri bitmeli). NightDirector ayarlar.")]
        public string orderBlockedReason;
        public bool OrderingAllowed => string.IsNullOrEmpty(orderBlockedReason);
        public List<Restaurant> restaurants = new List<Restaurant>
        {
            new Restaurant { name = "Tony's Pizza", items = new List<FoodItem> { new FoodItem("Pepperoni Pizza", "$14.99"), new FoodItem("Cheese Pizza", "$12.49") } },
            new Restaurant { name = "Burger Barn", items = new List<FoodItem> { new FoodItem("Cheeseburger + Fries", "$11.29"), new FoodItem("Double Bacon Burger", "$13.79") } },
            new Restaurant { name = "Golden Wok", items = new List<FoodItem> { new FoodItem("Orange Chicken", "$10.99"), new FoodItem("Veggie Lo Mein", "$9.49") } }
        };

        [Header("Ses")]
        public AudioSource audioSource;

        public event Action<Conversation, PhoneMessage> MessageReceived;
        public event Action<Conversation, PhoneMessage> MessageSent;
        public event Action<DeliveryOrder> OrderPlaced;
        public event Action<DeliveryOrder> OrderStateChanged;
        public event Action<string> CallStarted;

        public DeliveryOrder ActiveOrder { get; private set; }

        /// <summary>Telefondaki herhangi bir veri değişince artar; ekran buna bakıp kendini yeniler.</summary>
        public int Version { get; private set; }

        readonly Dictionary<string, Conversation> conversations = new Dictionary<string, Conversation>();
        readonly Dictionary<string, string> callOutcomes = new Dictionary<string, string>
        {
            { "Mom", "No answer" },
            { "Dad", "Call declined" }
        };
        readonly Dictionary<string, float> callOutcomeSeconds = new Dictionary<string, float>();
        readonly Dictionary<string, (string reply, float delay)> autoReplies = new Dictionary<string, (string, float)>();

        float gameSeconds;

        // ---------------------------------------------------------------- Yaşam döngüsü

        void Awake()
        {
            Instance = this;
            gameSeconds = startHour * 3600f;
            if (audioSource == null) audioSource = GetComponent<AudioSource>();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            gameSeconds += Time.deltaTime * clockSpeed;
            UpdateOrder(Time.deltaTime);
            UpdateIncoming(Time.deltaTime);
        }

        // ---------------------------------------------------------------- Saat

        public float GameHours => (gameSeconds / 3600f) % 24f;

        public string TimeText
        {
            get
            {
                int totalMinutes = Mathf.FloorToInt(gameSeconds / 60f) % (24 * 60);
                int hour24 = totalMinutes / 60, minute = totalMinutes % 60;
                int hour12 = hour24 % 12 == 0 ? 12 : hour24 % 12;
                return $"{hour12}:{minute:00} {(hour24 < 12 ? "AM" : "PM")}";
            }
        }

        public void SetTime(float hour) => gameSeconds = hour * 3600f;

        /// <summary>Saati ileri alır (ödev, TV gibi işler zaman alır).</summary>
        public void AddMinutes(float minutes)
        {
            gameSeconds += minutes * 60f;
            Version++;
        }

        public void MarkRead(Conversation conversation)
        {
            if (!conversation.unread) return;
            conversation.unread = false;
            Version++;
        }

        // ---------------------------------------------------------------- Mesajlar

        public Conversation GetConversation(string contact)
        {
            if (!conversations.TryGetValue(contact, out Conversation conversation))
            {
                conversation = new Conversation
                {
                    contact = contact,
                    canBlock = !contacts.Contains(contact) && contact != deliveryAppName
                };
                conversations.Add(contact, conversation);
            }
            return conversation;
        }

        /// <summary>En son mesajlaşılan en üstte olacak şekilde konuşmalar.</summary>
        public List<Conversation> ConversationsByRecent()
        {
            var list = new List<Conversation>(conversations.Values);
            list.Sort((a, b) => b.lastActivity.CompareTo(a.lastActivity));
            return list;
        }

        public int UnreadCount
        {
            get
            {
                int count = 0;
                foreach (var c in conversations.Values) if (c.unread) count++;
                return count;
            }
        }

        /// <summary>Ethan'a mesaj gelir. Engellenmiş numaralardan gelenler sessizce düşer.</summary>
        public void ReceiveMessage(string from, string text)
        {
            Conversation conversation = GetConversation(from);
            if (conversation.blocked) return;

            var message = new PhoneMessage { sender = from, text = text, time = TimeText, fromMe = false };
            conversation.messages.Add(message);
            conversation.unread = true;
            conversation.awaitingReply = false;
            conversation.typing = false;
            conversation.lastActivity = Time.time;
            Version++;

            if (audioSource != null) audioSource.PlayOneShot(ProceduralSounds.Vibrate);
            MessageReceived?.Invoke(conversation, message);
        }

        /// <summary>
        /// Ethan bir mesaj gönderir. Cevap gelene kadar aynı kişiye yeni mesaj gönderemez.
        /// Bu metne kayıtlı otomatik cevap varsa, önce "yazıyor..." görünür, sonra cevap gelir.
        /// </summary>
        public bool SendMessageTo(string contact, string text)
        {
            Conversation conversation = GetConversation(contact);
            if (conversation.blocked || conversation.awaitingReply) return false;

            var message = new PhoneMessage { sender = "Me", text = text, time = TimeText, fromMe = true };
            conversation.messages.Add(message);
            conversation.quickReplies.Remove(text);
            conversation.awaitingReply = true;
            conversation.lastActivity = Time.time;
            Version++;
            MessageSent?.Invoke(conversation, message);

            if (autoReplies.TryGetValue(contact + "|" + text, out var reply))
                StartCoroutine(TypedReply(conversation, reply.reply, reply.delay));
            return true;
        }

        IEnumerator TypedReply(Conversation conversation, string text, float delay)
        {
            float typingTime = Mathf.Min(2.5f, delay * 0.6f);
            yield return new WaitForSeconds(delay - typingTime);
            conversation.typing = true;
            Version++;
            yield return new WaitForSeconds(typingTime);
            ReceiveMessage(conversation.contact, text);
        }

        public void AddQuickReplies(string contact, params string[] replies)
        {
            Conversation conversation = GetConversation(contact);
            foreach (string r in replies)
                if (!conversation.quickReplies.Contains(r)) conversation.quickReplies.Add(r);
            Version++;
        }

        /// <summary>Ethan belirli bir cevabı gönderince karşı taraf şu mesajla cevap versin.</summary>
        public void SetAutoReply(string contact, string whenPlayerSends, string reply, float delaySeconds = 5f)
        {
            autoReplies[contact + "|" + whenPlayerSends] = (reply, delaySeconds);
        }

        public void Block(string contact)
        {
            Conversation conversation = GetConversation(contact);
            conversation.blocked = true;
            conversation.typing = false;
            conversation.quickReplies.Clear();
            Version++;
        }

        public bool IsBlocked(string contact) => conversations.TryGetValue(contact, out var c) && c.blocked;

        // ---------------------------------------------------------------- Aramalar

        /// <summary>Kişi aranınca ekranda yazacak sonuç. Hikâye kodları değiştirebilir.</summary>
        /// <summary>True iken bağlanan arama kendiliğinden kapanmaz (telefonda konuşma sürüyor).</summary>
        public bool holdCall;

        public void SetCallOutcome(string contact, string outcome, float showSeconds = 2f)
        {
            callOutcomes[contact] = outcome;
            callOutcomeSeconds[contact] = showSeconds;
        }

        /// <summary>Arama sonucu ekranda kaç saniye kalsın (örneğin "Connected" ise konuşma süresi).</summary>
        public float CallOutcomeSeconds(string contact) => callOutcomeSeconds.TryGetValue(contact, out float s) ? s : 2f;

        public string StartCall(string contact)
        {
            CallStarted?.Invoke(contact);
            return callOutcomes.TryGetValue(contact, out string outcome) ? outcome : "No answer";
        }

        // ---------------------------------------------------------------- Gelen arama

        /// <summary>Şu an çalan ya da bağlı gelen aramanın arayanı (yoksa null).</summary>
        public string IncomingCaller { get; private set; }
        public bool IncomingConnected { get; private set; }
        /// <summary>Bağlandıktan sonra geçen süre (saniye).</summary>
        public float IncomingSeconds { get; private set; }
        public event Action<string> IncomingRinging;
        public event Action<string> IncomingAnswered;
        public event Action<string> IncomingMissed;
        public event Action<string> IncomingEnded;
        [Tooltip("Gelen arama kaç saniye çalınca cevapsız sayılır.")]
        public float incomingRingSeconds = 16f;
        float incomingRingLeft;
        AudioSource ringSource;

        /// <summary>Telefon çalar (örn. "Unknown number"). Ethan telefonu açıp cevaplayabilir ya da reddedebilir.</summary>
        public void RingIncoming(string caller)
        {
            if (IncomingCaller != null) return;
            IncomingCaller = caller;
            IncomingConnected = false;
            IncomingSeconds = 0f;
            incomingRingLeft = incomingRingSeconds;
            if (ringSource == null)
            {
                ringSource = gameObject.AddComponent<AudioSource>();
                ringSource.playOnAwake = false;
                ringSource.spatialBlend = 0f;
            }
            ringSource.clip = ProceduralSounds.Load("ringtone");
            ringSource.loop = true;
            ringSource.volume = 0.8f;
            if (ringSource.clip != null) ringSource.Play();
            Version++;
            IncomingRinging?.Invoke(caller);
        }

        public void AnswerIncoming()
        {
            if (IncomingCaller == null || IncomingConnected) return;
            if (ringSource != null) ringSource.Stop();
            IncomingConnected = true;
            IncomingSeconds = 0f;
            Version++;
            IncomingAnswered?.Invoke(IncomingCaller);
        }

        /// <summary>Reddet ya da süre dolsun: cevapsız arama.</summary>
        public void DeclineIncoming()
        {
            if (IncomingCaller == null || IncomingConnected) return;
            string caller = IncomingCaller;
            if (ringSource != null) ringSource.Stop();
            IncomingCaller = null;
            Version++;
            IncomingMissed?.Invoke(caller);
        }

        /// <summary>Bağlı aramayı kapatır (Ethan kapattı ya da hat düştü).</summary>
        public void EndIncoming(bool lineDropped = false)
        {
            if (IncomingCaller == null) return;
            if (!IncomingConnected) { DeclineIncoming(); return; }
            string caller = IncomingCaller;
            IncomingCaller = null;
            IncomingConnected = false;
            if (lineDropped)
            {
                var drop = ProceduralSounds.Load("call_drop");
                if (drop != null && ringSource != null) ringSource.PlayOneShot(drop, 0.7f);
            }
            Version++;
            IncomingEnded?.Invoke(caller);
        }

        void UpdateIncoming(float dt)
        {
            if (IncomingCaller == null) return;
            if (IncomingConnected) { IncomingSeconds += dt; return; }
            incomingRingLeft -= dt;
            if (incomingRingLeft <= 0f) DeclineIncoming();
        }

        // ---------------------------------------------------------------- Yemek siparişi

        public bool PlaceOrder(Restaurant restaurant, FoodItem item)
        {
            if (ActiveOrder != null && ActiveOrder.IsActive) return false;
            if (!OrderingAllowed) return false;

            ActiveOrder = new DeliveryOrder
            {
                restaurant = restaurant,
                item = item,
                state = OrderState.Preparing,
                totalSeconds = deliverySeconds,
                secondsLeft = deliverySeconds,
                driverName = driverName
            };
            Version++;
            OrderPlaced?.Invoke(ActiveOrder);
            ReceiveMessage(deliveryAppName, $"Order confirmed: {item.name} from {restaurant.name}. We'll let you know when it's on the way.");
            return true;
        }

        public void SetOrderState(OrderState state)
        {
            if (ActiveOrder == null || ActiveOrder.state == state) return;
            ActiveOrder.state = state;
            Version++;

            switch (state)
            {
                case OrderState.OnTheWay:
                    ReceiveMessage(deliveryAppName, $"{ActiveOrder.driverName} is on the way with your order!");
                    break;
                case OrderState.Arriving:
                    ReceiveMessage(deliveryAppName, $"{ActiveOrder.driverName} has arrived. Please meet your driver at the door.");
                    break;
                case OrderState.Delivered:
                    ReceiveMessage(deliveryAppName, "Your order was delivered. Enjoy your meal!");
                    break;
            }
            OrderStateChanged?.Invoke(ActiveOrder);
        }

        void UpdateOrder(float dt)
        {
            if (ActiveOrder == null || ActiveOrder.state >= OrderState.Arriving) return;

            ActiveOrder.secondsLeft = Mathf.Max(0f, ActiveOrder.secondsLeft - dt);
            if (ActiveOrder.state == OrderState.Preparing && ActiveOrder.secondsLeft <= ActiveOrder.totalSeconds * 0.6f)
                SetOrderState(OrderState.OnTheWay);
            else if (autoArrive && ActiveOrder.state == OrderState.OnTheWay && ActiveOrder.secondsLeft <= 0f)
                SetOrderState(OrderState.Arriving);
        }

        public static string StateText(OrderState state)
        {
            switch (state)
            {
                case OrderState.Preparing: return "Preparing";
                case OrderState.OnTheWay: return "On the way";
                case OrderState.Arriving: return "At your door";
                default: return "Delivered";
            }
        }
    }
}
