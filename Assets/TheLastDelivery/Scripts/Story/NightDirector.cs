using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TheLastDelivery
{
    /// <summary>
    /// Gecelerin yöneticisi. Üç gece art arda: 0 = Çarşamba, 1 = Perşembe, 2 = Cuma.
    /// Her gece: başlık kartı, görev listesi (ödev, bulaşık, TV...), ailenin mesajları, Daniel'in teslimatı ve yatağa gitme.
    /// Yatağa yatınca ekran kararır, sahne bir sonraki gece için yeniden yüklenir.
    /// 3. gece şimdilik sadece 1. bölüm (pizza); kalan bölümler sonraki adımlarda eklenecek.
    /// </summary>
    public class NightDirector : MonoBehaviour
    {
        public static NightDirector Instance { get; private set; }

        [Tooltip("Play'e basınca hangi gece başlasın: 0 = Çarşamba, 1 = Perşembe, 2 = Cuma. Test için değiştirebilirsin.")]
        [Range(0, 2)] public int startNight = 0;
        public FirstPersonController player;
        public DeliveryManager delivery;
        public StoryHUD hud;
        [Tooltip("TV izlenince yanan mavi ışık.")]
        public Light tvLight;
        public string unknownNumber = "(555) 014-2290";

        [Header("Test")]
        [Tooltip("Açıkken F2 sıradaki görevi atlar, F3 sonraki geceye geçer. Oyunu yayınlamadan önce kapat.")]
        public bool testShortcuts = true;

        public int Night { get; private set; }

        static readonly string[] DayNames = { "FRIDAY", "SUNDAY", "WEDNESDAY" };
        static readonly string[] Dates = { "Friday, October 13", "Sunday, October 15", "Wednesday, October 18" };
        static readonly float[] StartHours = { 20.5f, 20.5f, 21.5f };
        // Her gecenin tüm görevleri (listeye sırayla eklenir ama eşyalar baştan hazır görünür: kirli tabaklar, dolu çöp...).
        static readonly string[][] PlannedObjectives =
        {
            new[] { "note", "homework", "dishes", "trash", "order", "food", "table", "sit", "dinner", "bed", "water", "room", "lookout" },
            new[] { "callmom", "homework", "laundry", "tv", "order", "food", "table", "sit", "dinner", "readnote", "upstairs", "closewindow", "bed" },
            new[] { "curtains", "order", "food", "table", "games" },
        };
        const string ChoresFirst = "Mom's list first. Then food.";

        class Objective
        {
            public string id;
            public string text;
            public bool done;
        }

        readonly List<Objective> objectives = new List<Objective>();
        readonly HashSet<string> flags = new HashSet<string>();
        readonly HashSet<string> happenedEarly = new HashSet<string>();
        PhoneSystem phone;
        bool choreRunning, endingNight;
        Chore.Task runningTask;
        string foodName = "food";

        // ---------------------------------------------------------------- Başlangıç

        void Awake()
        {
            Instance = this;
            if (GetComponent<EthanMonologue>() == null) gameObject.AddComponent<EthanMonologue>();
            LightSwitch.SpawnAll();
            FirstPersonHands.Ensure();
            steps = ChoreSteps.Ensure(this);
            HangingSway.AttachAll();
            // Verandada, kapının solunda, lambanın yanında rüzgâr çanı (her gece).
            WindChime.Ensure(new Vector3(-1.3f, 2.35f, -0.45f), delivery != null ? delivery.frontDoor : null);
            GameState.PhoneOpen = false;
            GameState.Peeking = false;
            GameState.Busy = true;
            Night = NightState.Night >= 0 ? NightState.Night : startNight;
            NightState.Night = Night;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (phone != null)
            {
                phone.CallStarted -= OnCallStarted;
                phone.MessageSent -= OnRatingSent;
            }
        }

        IEnumerator Start()
        {
            while (PhoneSystem.Instance == null) yield return null;
            phone = PhoneSystem.Instance;
            phone.dateText = Dates[Night];
            phone.SetTime(StartHours[Night]);
            phone.OrderPlaced += _ => Complete("order");
            phone.CallStarted += OnCallStarted;
            if (delivery != null)
            {
                delivery.FoodPickedUp += order =>
                {
                    foodName = order.item.name;
                    ChoreLife.CurrentFood = order.item.name + " | " + (order.restaurant != null ? order.restaurant.name : "");
                    Complete("food");
                };
            }
            ConfigureDelivery();
            if (tvLight != null) tvLight.enabled = false;
            // İlk iki gece annenin listesi bitmeden yemek uygulaması açılmaz.
            phone.orderBlockedReason = Night < 2 ? ChoresFirst : null;

            // 2. gece Ethan odasında, masasının başında başlar.
            if (Night == 1 && player != null) player.TeleportTo(new Vector3(3.0f, 3.0f, 2.4f), 0f);

            // Başlık kartı: "WEDNESDAY / October 18 · 8:30 PM"
            SetFrozen(true);
            hud.SetFade(1f);
            hud.ShowTitle(DayNames[Night], Dates[Night].Split(',')[1].Trim() + "   ·   " + phone.TimeText);
            yield return new WaitForSeconds(3f);
            hud.HideTitle();
            yield return hud.FadeTo(0f, 1.5f);
            SetFrozen(false);
            GameState.Busy = false;

            switch (Night)
            {
                case 0: yield return NightOne(); break;
                case 1: yield return NightTwo(); break;
                default: yield return NightThree(); break;
            }
        }

        // ---------------------------------------------------------------- Test kısayolları

        void Update()
        {
            if (!testShortcuts || phone == null) return;
            if (GameInput.DebugNextNightPressed() && !endingNight)
            {
                StartCoroutine(EndNight());
                return;
            }
            if (GameInput.DebugSkipPressed() && !choreRunning && !endingNight) SkipCurrent();
        }

        /// <summary>Listede sıradaki bitmemiş görevi anında tamamlar.</summary>
        void SkipCurrent()
        {
            var objective = objectives.Find(o => !o.done);
            if (objective == null) return;
            hud.ShowSubtitle("", "[TEST] Skipped: " + objective.text, 2f);
            if (steps != null) steps.Skip(objective.id);

            switch (objective.id)
            {
                case "order":
                    // Gerçek sipariş verilir ama Daniel hemen yola çıkar.
                    phone.orderBlockedReason = null;
                    if (phone.restaurants.Count > 0 && phone.restaurants[0].items.Count > 0)
                        phone.PlaceOrder(phone.restaurants[0], phone.restaurants[0].items[0]);
                    if (phone.ActiveOrder != null) phone.ActiveOrder.secondsLeft = Mathf.Min(phone.ActiveOrder.secondsLeft, 5f);
                    Complete("order");
                    break;
                case "table":
                    if (foodSpot != null) foodSpot.PlaceNow();
                    Complete("table");
                    break;
                case "sit":
                case "dinner":
                    if (meal != null) meal.SkipAll();
                    Complete("sit");
                    Complete("dinner");
                    break;
                case "bed":
                    Complete("bed");
                    StartCoroutine(EndNight());
                    break;
                case "trash":
                    flags.Add("trashbag");
                    Complete("trash");
                    break;
                case "tv":
                    if (tvLight != null) tvLight.enabled = true;
                    Complete("tv");
                    break;
                default:
                    Complete(objective.id);
                    break;
            }
        }

        // ---------------------------------------------------------------- 1. gece: Çarşamba

        IEnumerator NightOne()
        {
            Add("note", "Read Mom's note on the fridge");
            StartCoroutine(NightOneMessages());
            yield return Until("note");

            Add("homework", "Finish your homework");
            Add("dishes", "Load the dishwasher");
            Add("trash", "Take out the trash");
            yield return new WaitUntil(() => AllDone("homework", "dishes", "trash"));

            AllowOrdering();
            Add("order", "Order dinner on " + phone.deliveryAppName);
            yield return Until("order");

            Add("food", "Get the food at the front door");
            yield return Until("food");
            yield return PutFoodDown(false);

            StartCoroutine(NightOneRating());
            yield return Dinner();
            Add("bed", "Go to bed");
        }

        /// <summary>
        /// 1. gece: Ethan yemek yerken MunchRun kuryeyi puanlamasını ister (isteğe bağlı, 1-5 yıldız).
        /// Puan NightState.DanielRating'e yazılır; 2. gecede Daniel bundan bahseder.
        /// </summary>
        IEnumerator NightOneRating()
        {
            float guard = 0f;
            while ((meal == null || !meal.Seated) && !Done("sit") && guard < 300f) { guard += Time.deltaTime; yield return null; }
            yield return new WaitForSeconds(3f);
            string app = phone.deliveryAppName;
            phone.ReceiveMessage(app, "How was your delivery with Daniel? Rate your driver.");
            string[] options = { "5 stars", "4 stars", "3 stars", "2 stars", "1 star" };
            phone.AddQuickReplies(app, options);
            foreach (var o in options) phone.SetAutoReply(app, o, "Thanks for your feedback!", 2f);
            phone.MessageSent += OnRatingSent;
        }

        void OnRatingSent(Conversation conversation, PhoneMessage message)
        {
            if (conversation == null || message == null || conversation.contact != phone.deliveryAppName) return;
            if (message.text == null || !message.text.Contains("star")) return;
            int n;
            if (int.TryParse(message.text.Split(' ')[0], out n) && n >= 1 && n <= 5)
            {
                NightState.DanielRating = n;
                phone.MessageSent -= OnRatingSent;
            }
        }

        // ---------------------------------------------------------------- 1. gece: gece yarısı ara sahnesi

        bool interludeDone;
        GameObject strangerCar;

        /// <summary>
        /// Ethan yatınca: kararma, "3:12 AM". Ethan su içmek için uyanır (perdeleri açık). Mutfakta su içer,
        /// odasına dönünce pencerede bir şey dikkatini çeker: karşıda karanlık, park etmiş bir araba, içinde telefon ışığı.
        /// Bakınca kamera yakınlaşır; telefon ışığı söner, farlar yanar, araba yavaşça gider. Kimin arabası olduğu belli değil.
        /// </summary>
        IEnumerator NightOneInterlude()
        {
            GameState.Busy = true;
            SetFrozen(true);
            yield return hud.FadeTo(1f, 1.5f);
            objectives.Clear();
            RefreshHud();
            yield return new WaitForSeconds(0.8f);
            hud.ShowTitle("3:12 AM", "");
            yield return new WaitForSeconds(2.2f);
            hud.HideTitle();

            // Ethan yatağın yanında, ayakta; odasının perdeleri açık.
            if (player != null) player.TeleportTo(new Vector3(4.4f, 3.0f, 1.9f), 270f);
            foreach (var c in CurtainPeek.All)
                if (c != null && c.FacesStreet && c.transform.position.x > 1.4f && c.transform.position.y > 2.5f) c.SetOpenInstant(true);
            strangerCar = SpawnStrangerCar();

            yield return hud.FadeTo(0f, 1.2f);
            SetFrozen(false);
            GameState.Busy = false;
            hud.ShowSubtitle("Ethan", "...Need water.", 2.5f);

            // Mutfakta su.
            var water = WaterSpot.Create(new Vector3(3.9f, 1.05f, 10.45f));
            Add("water", "Get a glass of water in the kitchen");
            while (!water.Drank && !Done("water")) yield return null;
            if (!water.Drank) water.SkipAll();
            Complete("water");
            Destroy(water.gameObject, 0.1f);

            // Odasına dönünce pencerede bir ışık dikkatini çeker.
            Add("room", "Go back to your room");
            while (!Done("room") && !(player != null && player.transform.position.y > 2.5f && player.transform.position.x > 1.4f && player.transform.position.z < 4.6f)) yield return null;
            Complete("room");
            yield return new WaitForSeconds(0.8f);
            hud.ShowSubtitle("Ethan", "What's that?", 2f);
            Add("lookout", "Look out the window");
            // Mert'in seçimi: pencerede "Look outside" (E). Basınca kamera pencerenin önündeki sabit noktaya süzülür
            // ve arabaya yakınlaşır; oyuncunun nerede durduğu önemli değil.
            Vector3 win = new Vector3(3.5f, 4.45f, 0f); // Ethan'ın ön penceresi (x 2.2-4.8); salondaki koridor penceresi de aynı adı taşıyor
            bool look = false;
            var lookPoint = StepPoint.Create("LookOut_EthanWindow", null, new Vector3(win.x, 3.0f + 1.45f, win.z + 0.3f), new Vector3(1.6f, 1.5f, 0.45f),
                () => look || Done("lookout") ? null : "Look outside", () => look = true);
            while (!look && !Done("lookout")) yield return null;
            Destroy(lookPoint.gameObject);
            Complete("lookout");

            if (strangerCar != null)
            {
                AudioDirector.ScareFor(14f);
                LookOut.Begin(new Vector3(win.x, 3.0f + 1.5f, win.z + 0.45f), strangerCar.transform, new Vector3(0f, 1.0f, 0f), 0.4f);
                yield return new WaitForSeconds(2.2f);
                var leaving = StartCoroutine(StrangerCarLeaves(strangerCar));
                yield return new WaitForSeconds(6f);
                yield return LookOut.End();
                yield return leaving;
            }
            yield return new WaitForSeconds(0.6f);
            yield return hud.Say("Ethan", "...Just someone going home.");

            // Yatağa geri dön: gece biter.
            var bed = Find("bed");
            if (bed != null) objectives.Remove(bed);
            Add("bed", "Go back to bed");
        }

        /// <summary>Karşı kaldırımda tanınmayan koyu bir araba (Daniel'in arabası değil, yazısı yok); içinde telefon ışığı.</summary>
        GameObject SpawnStrangerCar()
        {
            var source = GameObject.Find("ParkedCar_2");
            Vector3 pos = delivery != null ? delivery.parkPosition : new Vector3(-4f, -0.12f, -12.9f);
            float yaw = delivery != null ? delivery.parkYaw : -90f;
            pos.x = 3.5f; // Ethan'ın penceresinin tam karşısı
            GameObject car;
            if (source != null)
            {
                car = Instantiate(source, pos, Quaternion.Euler(0f, yaw, 0f));
                foreach (var c in car.GetComponentsInChildren<Collider>()) c.enabled = false;
            }
            else
            {
                car = GameObject.CreatePrimitive(PrimitiveType.Cube);
                car.transform.SetPositionAndRotation(pos + Vector3.up * 0.7f, Quaternion.Euler(0f, yaw, 0f));
                car.transform.localScale = new Vector3(1.8f, 1.4f, 4.4f);
                Destroy(car.GetComponent<Collider>());
            }
            car.name = "StrangerCar";
            // Telefon ışığı: sürücü koltuğunda soluk mavi-beyaz parıltı.
            var glow = new GameObject("PhoneGlow").AddComponent<Light>();
            glow.transform.SetParent(car.transform, false);
            glow.transform.localPosition = new Vector3(-0.35f, 1.15f, 0.2f);
            glow.type = LightType.Point;
            glow.color = new Color(0.65f, 0.78f, 1f);
            glow.intensity = 1.2f;
            glow.range = 1.6f;
            glow.gameObject.AddComponent<ActivityMotion>().mode = ActivityMotion.Mode.Flicker;
            return car;
        }

        IEnumerator StrangerCarLeaves(GameObject car)
        {
            var glow = car.transform.Find("PhoneGlow");
            if (glow != null) glow.gameObject.SetActive(false); // telefon kapandı
            yield return new WaitForSeconds(1.2f);
            // Farlar yanar, motor çalışır, araba yavaşça gider.
            Vector3 fwd = car.transform.forward;
            foreach (float side in new[] { -0.6f, 0.6f })
            {
                var l = new GameObject("Headlight").AddComponent<Light>();
                l.transform.SetParent(car.transform, false);
                l.transform.localPosition = new Vector3(side, 0.75f, 2.1f);
                l.type = LightType.Spot;
                l.spotAngle = 60f;
                l.range = 18f;
                l.intensity = 3f;
                l.color = new Color(1f, 0.92f, 0.75f);
            }
            var engine = car.AddComponent<AudioSource>();
            engine.clip = ProceduralSounds.Load("engine");
            engine.loop = true;
            engine.spatialBlend = 1f;
            engine.minDistance = 3f;
            engine.maxDistance = 40f;
            if (engine.clip != null) engine.Play();
            yield return new WaitForSeconds(1.5f);
            Vector3 start = car.transform.position;
            for (float t = 0f; t < 9f; t += Time.deltaTime)
            {
                float d = 0.35f * t * t; // yavaşça hızlanır
                car.transform.position = start + fwd * d;
                yield return null;
            }
            Destroy(car);
        }

        IEnumerator NightOneMessages()
        {
            yield return new WaitForSeconds(25f);
            phone.ReceiveMessage("Dad", "Stuck at the office again. Order something if you're hungry. Don't let anyone in, just grab the food at the door.");
            phone.AddQuickReplies("Dad", "Ok dad", "When will you be home?");
            phone.SetAutoReply("Dad", "When will you be home?", "Late. Don't wait up. Lock the door.", 6f);
            phone.SetAutoReply("Dad", "Ok dad", "Good. Love you.", 4f);

            yield return new WaitForSeconds(20f);
            phone.ReceiveMessage("Mom", "Night shift tonight sweetie. Did you see my note? Homework first!");
            phone.AddQuickReplies("Mom", "Love you mom", "Ok, homework first");
            phone.SetAutoReply("Mom", "Love you mom", "Love you too! Lock the doors.", 5f);
            phone.SetAutoReply("Mom", "Ok, homework first", "That's my boy. Lock the doors.", 5f);
        }

        // ---------------------------------------------------------------- 2. gece: Pazar (Mert onayladı, senaryo thread'i 2026-12-16)

        GiftSoda gift;

        IEnumerator NightTwo()
        {
            yield return new WaitForSeconds(0.8f);
            yield return hud.Say("Ethan", "Sunday night. Alone again.");
            StartCoroutine(NightTwoMessages());
            yield return new WaitForSeconds(3f);

            // İşler, istenen sırayla.
            phone.SetCallOutcome("Mom", "Connected", 3f);
            Add("callmom", "Call Mom");
            Add("homework", "Finish your homework");
            Add("laundry", "Bring up the laundry from the basement");
            Add("tv", "Watch some TV");
            yield return new WaitUntil(() => AllDone("callmom", "homework", "laundry", "tv"));

            AllowOrdering();
            Add("order", "Order dinner on " + phone.deliveryAppName);
            yield return Until("order");
            // Uygulama sürücüyü gösterince: yine Daniel.
            while (phone.ActiveOrder != null && phone.ActiveOrder.state < OrderState.OnTheWay) yield return null;
            yield return new WaitForSeconds(1.5f);
            hud.ShowSubtitle("Ethan", "Oh. Same guy.", 2.5f);

            Add("food", "Get the food at the front door");
            yield return Until("food");
            yield return PutFoodDown(false);

            // Poşet masaya konunca: içinden sipariş edilmemiş bir soda çıkar. Not, masada otururken okunur
            // ve Ethan'ın eşyalarına girer (3. gece kanıt).
            yield return GiftSodaAppears();
            yield return Dinner(() =>
            {
                if (!Done("readnote") && Find("readnote") == null && meal != null && meal.Seated)
                    Add("readnote", "Read the note on the soda");
            }, () => gift == null || gift.Taken || Done("readnote"));
            if (gift != null && !gift.Taken) gift.Readable = true;
            if (Find("readnote") == null) Add("readnote", "Read the note on the soda");
            while (gift != null && !gift.Taken && !Done("readnote")) yield return null;
            NightState.Items.Add(GiftSoda.ItemId); // F2 ile atlansa da not eşyalarda olsun
            Complete("readnote");
            hud.ShowSubtitle("", "[The note was added to your items]", 2.5f);

            // Yatmaya giderken: telefon çalar, sonra rüzgâr pencereyi açar.
            Add("upstairs", "Get ready for bed in your room");
            while (!InEthansRoom() && !Done("upstairs")) yield return null;
            Complete("upstairs");
            yield return UnknownCall();
            yield return WindowScene();

            Add("bed", "Go to bed");
        }

        static readonly Vector3 GiftSpot = new Vector3(3.48f, 0.768f, 2.02f);

        bool InEthansRoom() =>
            player != null && player.transform.position.y > 2.5f && player.transform.position.x > 1.4f && player.transform.position.z < 4.6f;

        /// <summary>Yemek masaya konunca poşetin yanında bir kutu soda belirir (sipariş edilmemiş). Ethan fark eder.</summary>
        IEnumerator GiftSodaAppears()
        {
            yield return new WaitForSeconds(0.6f);
            if (gift == null) gift = GiftSoda.Create(GiftSpot);
            gift.Readable = true;
            var rustle = ProceduralSounds.Load("hide_closet");
            if (rustle != null) AudioSource.PlayClipAtPoint(rustle, GiftSpot, 0.35f);
            yield return new WaitForSeconds(0.5f);
            yield return hud.Say("Ethan", "...I didn't order this.");
        }

        /// <summary>
        /// Bilinmeyen numara arar. Cevaplanırsa: hatta sessizlik, yağmur ve çatlak çanın motifi; bir saniye sonra
        /// gerçek veranda çanı alt katta aynı anda yüksek sesle çalar. Hat düşer. Cevaplanmazsa: cevapsız arama.
        /// </summary>
        IEnumerator UnknownCall()
        {
            yield return new WaitForSeconds(2f);
            bool answered = false, missed = false;
            System.Action<string> onAnswer = _ => answered = true;
            System.Action<string> onMissed = _ => missed = true;
            phone.IncomingAnswered += onAnswer;
            phone.IncomingMissed += onMissed;
            phone.RingIncoming("Unknown number");
            AudioDirector.ScareFor(20f);
            while (!answered && !missed) yield return null;
            phone.IncomingAnswered -= onAnswer;
            phone.IncomingMissed -= onMissed;

            if (!answered)
            {
                AddFlag("ignored_unknown");
                yield return new WaitForSeconds(1.5f);
                yield break;
            }

            AddFlag("answered_unknown");
            var line = gameObject.AddComponent<AudioSource>();
            line.spatialBlend = 0f;
            line.clip = ProceduralSounds.Load("phone_line_chime");
            line.volume = 0.9f;
            if (line.clip != null) line.Play();
            hud.ShowSubtitle("", "(silence... rain on the line)", 2.5f);
            // Hattaki çan 2.2 sn'de çalar; gerçek çan ondan bir saniye sonra.
            bool rang = false;
            for (float t = 0f; t < 6.5f && phone.IncomingConnected; t += Time.deltaTime)
            {
                if (!rang && t >= 3.2f)
                {
                    rang = true;
                    RingPorchChime(1.6f, true);
                    AudioDirector.Spike(1f, 15f);
                }
                yield return null;
            }
            if (!rang) RingPorchChime(1.6f, true);
            line.Stop();
            Destroy(line, 0.2f);
            if (phone.IncomingConnected) phone.EndIncoming(true);
            yield return new WaitForSeconds(0.4f);
            yield return hud.Say("Ethan", "...That's our chime.");
        }

        CurtainPeek EthansFrontCurtain()
        {
            foreach (var c in CurtainPeek.All)
                if (c != null && c.FacesStreet && c.transform.position.x > 1.4f && c.transform.position.y > 2.5f) return c;
            return null;
        }

        /// <summary>
        /// Rüzgâr Ethan'ın penceresini sertçe açar (perdeler kapalı olsa bile), perdeler uçuşur, içeri yağmur girer.
        /// Kapattıktan sonra perdeye uzanırken şimşek: bir anlık ışıkta ön bahçenin ortasında uzun bir silüet, pencereye bakıyor.
        /// Sonraki şimşekte bahçe boş. Ethan: "I'm just tired." Perdeler kapanır.
        /// </summary>
        IEnumerator WindowScene()
        {
            yield return new WaitForSeconds(1.5f);
            AudioDirector.autoLightning = false;
            var window = BangingWindow.Create("Front_F1_Glass", 1.4f, 6.5f, 3.2f);
            var curtain = EthansFrontCurtain();
            if (window == null) { AudioDirector.autoLightning = true; yield break; }

            AudioDirector.ScareFor(25f);
            yield return window.BlowOpen();
            HangingSway.Kick(0.6f);
            if (curtain != null) { curtain.SetOpen(true); curtain.flutter = 1f; }
            hud.ShowSubtitle("Ethan", "Whoa!", 1.5f);
            Add("closewindow", "Close the window");
            while ((window.IsOpen || window.Busy) && !Done("closewindow")) yield return null;
            if (window.IsOpen || window.Busy) window.CloseNow();
            Complete("closewindow");
            if (curtain != null) curtain.flutter = 0f;

            // Perdeye uzanır: şimşek.
            GameState.Busy = true;
            SetFrozen(true);
            Vector3 glassCenter = window.transform.position;
            var figure = SpawnSilhouette(new Vector3(glassCenter.x, 0f, -6.5f), glassCenter);
            figure.SetActive(false);
            CinematicFocus.Hold(figure.transform, new Vector3(0f, 1.5f, 0f), 0.85f, 4f);
            if (curtain != null && curtain.panels.Length > 0 && curtain.panels[0] != null)
                FirstPersonHands.Reach(curtain.panels[0].position + Vector3.up * 0.1f, 0f, 1.2f);
            yield return new WaitForSeconds(0.9f);

            figure.SetActive(true);
            AudioDirector.Strike(0.7f);
            AudioDirector.PlaySting(ProceduralSounds.Load("sting_arrival"), 1f);
            AudioDirector.Spike(1f, 20f);
            yield return new WaitForSeconds(0.28f);
            figure.SetActive(false);
            yield return new WaitForSeconds(1.8f);
            AudioDirector.Strike(0.4f); // ikinci şimşek: bahçe boş
            yield return new WaitForSeconds(1.4f);
            Destroy(figure);
            CinematicFocus.Release();

            yield return hud.Say("Ethan", "I'm just tired.");
            yield return hud.Say("Ethan", "I'm just tired.");
            if (curtain != null)
            {
                if (curtain.panels.Length > 0 && curtain.panels[0] != null) FirstPersonHands.Reach(curtain.panels[0].position + Vector3.up * 0.1f, 0f, 0.5f);
                curtain.SetOpen(false);
            }
            yield return new WaitForSeconds(0.8f);
            SetFrozen(false);
            GameState.Busy = false;
            AudioDirector.autoLightning = true;
        }

        /// <summary>Uzun, sıska, simsiyah bir figür (yüzü görünmez); bakışı pencereye dönük.</summary>
        GameObject SpawnSilhouette(Vector3 feet, Vector3 lookAt)
        {
            var root = new GameObject("LawnSilhouette");
            root.transform.position = feet;
            Vector3 dir = lookAt - feet;
            dir.y = 0f;
            root.transform.rotation = Quaternion.LookRotation(dir.sqrMagnitude > 0.01f ? dir : Vector3.forward);
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            var black = new Material(shader);
            if (black.HasProperty("_BaseColor")) black.SetColor("_BaseColor", new Color(0.01f, 0.01f, 0.012f));
            black.color = new Color(0.01f, 0.01f, 0.012f);
            void Part(PrimitiveType type, Vector3 pos, Vector3 scale, float tiltZ = 0f)
            {
                var g = GameObject.CreatePrimitive(type);
                Destroy(g.GetComponent<Collider>());
                g.transform.SetParent(root.transform, false);
                g.transform.localPosition = pos;
                g.transform.localRotation = Quaternion.Euler(0f, 0f, tiltZ);
                g.transform.localScale = scale;
                g.GetComponent<Renderer>().sharedMaterial = black;
            }
            Part(PrimitiveType.Capsule, new Vector3(-0.1f, 0.48f, 0f), new Vector3(0.11f, 0.5f, 0.11f));   // bacaklar
            Part(PrimitiveType.Capsule, new Vector3(0.1f, 0.48f, 0f), new Vector3(0.11f, 0.5f, 0.11f));
            Part(PrimitiveType.Capsule, new Vector3(0f, 1.3f, 0.02f), new Vector3(0.34f, 0.42f, 0.2f));   // gövde
            Part(PrimitiveType.Capsule, new Vector3(-0.26f, 1.1f, 0f), new Vector3(0.07f, 0.5f, 0.07f), -4f); // uzun kollar
            Part(PrimitiveType.Capsule, new Vector3(0.26f, 1.1f, 0f), new Vector3(0.07f, 0.5f, 0.07f), 4f);
            Part(PrimitiveType.Cylinder, new Vector3(0f, 1.78f, 0.04f), new Vector3(0.08f, 0.1f, 0.08f));  // boyun
            Part(PrimitiveType.Sphere, new Vector3(0f, 1.96f, 0.06f), new Vector3(0.2f, 0.26f, 0.22f));    // baş
            return root;
        }

        /// <summary>
        /// Oyuncu şu noktaya bakıyor mu: perdeyi aralamış ya da kapı deliğinden bakıyorsa, ya da dışarıdaysa,
        /// ve nokta bakış yönünün maxAngle derece içinde ise.
        /// </summary>
        bool LookingAt(Vector3 point, float maxAngle)
        {
            var cam = Camera.main;
            if (cam == null) return false;
            Vector3 p = cam.transform.position;
            bool outside = p.z < -0.2f || p.z > D + 0.2f || p.x < -6.2f || p.x > 10.2f;
            if (Vector3.Angle(cam.transform.forward, point - p) >= maxAngle) return false;
            if (GameState.Peeking || outside) return true;
            // İçeriden, perdesi açık bir pencereden bakıyorsa da sayılır: arada sadece cam (ya da hiçbir şey) olmalı.
            var hits = Physics.RaycastAll(p, (point - p).normalized, Vector3.Distance(p, point) - 1f, ~0, QueryTriggerInteraction.Ignore);
            foreach (var h in hits)
            {
                string n = h.collider.name;
                if (n.Contains("Glass") || n.Contains("glass") || h.collider.GetComponentInParent<FirstPersonController>() != null) continue;
                return false;
            }
            return true;
        }

        const float D = 11f;

        IEnumerator NightTwoMessages()
        {
            yield return new WaitForSeconds(8f);
            phone.ReceiveMessage("Mom", "Picked up an extra shift, sweetie. Back in the morning. Laundry's in the basement. Call me on my break?");
            phone.AddQuickReplies("Mom", "Ok mom", "Again?");
            phone.SetAutoReply("Mom", "Ok mom", "You're the best. Lock the doors.", 4f);
            phone.SetAutoReply("Mom", "Again?", "I know. I'm sorry. Next weekend is ours, I promise.", 5f);

            yield return new WaitForSeconds(18f);
            phone.ReceiveMessage("Dad", "Still stuck at the conference. Flight's tomorrow night. You good, buddy?");
            phone.AddQuickReplies("Dad", "I'm good", "Kinda bored");
            phone.SetAutoReply("Dad", "I'm good", "That's my guy. Order something on me.", 4f);
            phone.SetAutoReply("Dad", "Kinda bored", "Bored is good. Bored is safe. Order something on me.", 5f);
        }

        void OnCallStarted(string contact)
        {
            if (Night == 1 && contact == "Mom" && IsActive("callmom")) StartCoroutine(MomCall());
        }

        IEnumerator MomCall()
        {
            bool homeworkDone = IsDone("homework");
            phone.holdCall = true;
            yield return Dialogue.Play(hud, new List<DeliveryManager.Line>
            {
                Line("Mom", "Hey, sweetie! I'm on my break, I only have a minute."),
                DeliveryManager.Line.Choice(
                    new DialogueChoice("Hey, Mom."),
                    new DialogueChoice("You sound tired.", null, Line("Mom", "Long shift. I'm okay."))),
                Line("Mom", "Did you finish your homework?"),
                homeworkDone
                    ? DeliveryManager.Line.Choice(
                        new DialogueChoice("Yeah, all done.", null, Line("Mom", "Look at you!")),
                        new DialogueChoice("Mom, I'm fifteen.", null, Line("Mom", "Fifteen and still my baby.")))
                    : DeliveryManager.Line.Choice(
                        new DialogueChoice("Working on it.", null, Line("Mom", "Good. Finish it before you eat.")),
                        new DialogueChoice("Yeah, all done.", "lied_mom", Line("Mom", "Hmm. I'll check when I get home.")),
                        new DialogueChoice("Mom, I'm fifteen.", null, Line("Mom", "Fifteen and still my baby."))),
                Line("Mom", "And don't order from that app every night, okay? Lock the doors."),
                DeliveryManager.Line.Choice(
                    new DialogueChoice("Okay, okay. Love you.", null, Line("Mom", "Love you more. Bye, sweetie.")),
                    new DialogueChoice("The delivery guy on Friday was kind of weird.", "told_mom",
                        Line("Mom", "Weird how?"),
                        DeliveryManager.Line.Choice(
                            new DialogueChoice("He just stared. Kind of creepy.", null,
                                Line("Mom", "Then don't open the door all the way. Take the bag and lock up."),
                                Line("Mom", "I have to go. Love you.")),
                            new DialogueChoice("Never mind. It's nothing.", null, Line("Mom", "Okay... Lock the doors. Love you.")))))
            });
            phone.holdCall = false;
            Complete("callmom");
        }

        // ---------------------------------------------------------------- 3. gece: Cuma (şimdilik 1. bölüm)

        IEnumerator NightThree()
        {
            // Biri dün gece evin etrafında dolaşmış: sokaktan Ethan'ın penceresinin altına çamurlu izler.
            Footprints.Spawn("Footprints_ToEthansWindow", new Vector3(4.6f, 0f, -7.6f), new Vector3(3.8f, 0f, -0.45f));
            yield return new WaitForSeconds(3f);
            phone.ReceiveMessage("Dad", "Working late. Don't open the door for strangers. Just grab the food and don't let anyone inside.");
            phone.AddQuickReplies("Dad", "I know dad");
            phone.SetAutoReply("Dad", "I know dad", "Good. Call me if anything happens.", 5f);

            // Gece hazırlığı: sokağa bakan perdeler açık bırakılmış. Ethan hepsini kapatır (dışarıdan görünmemek için).
            int opened = 0;
            foreach (var c in CurtainPeek.All)
                if (c != null && c.FacesStreet) { c.SetOpenInstant(true); opened++; }
            if (opened > 0)
            {
                yield return new WaitForSeconds(2f);
                hud.ShowSubtitle("Ethan", HasFlag("asked_room") ? "He saw my room through the window. Not again." : "I'm closing every curtain tonight.", 3f);
                Add("curtains", "Close the curtains at the front of the house");
                while (true)
                {
                    if (Done("curtains")) break;
                    bool anyOpen = false;
                    foreach (var c in CurtainPeek.All) if (c != null && c.FacesStreet && c.IsOpen) anyOpen = true;
                    if (!anyOpen) break;
                    yield return new WaitForSeconds(0.3f);
                }
                Complete("curtains");
            }

            Add("order", "Order a pizza on " + phone.deliveryAppName);
            yield return Until("order");
            Add("food", "Get the food at the front door");
            yield return Until("food");
            yield return PutFoodDown(true);
            Add("games", "Play your game");
            yield return Until("games");

            yield return new WaitForSeconds(4f);
            string food = foodName.ToLowerInvariant().Contains("pizza") ? "pizza" : "food";
            phone.ReceiveMessage(unknownNumber, "Did you enjoy your " + food + "?");
            phone.AddQuickReplies(unknownNumber, "Who is this?", "Wrong number.");
            yield return new WaitForSeconds(14f);

            GameState.Busy = true;
            SetFrozen(true);
            yield return hud.FadeTo(1f, 2f);
            hud.SetObjectives("");
            hud.ShowTitle("TO BE CONTINUED", "The rest of Wednesday night is coming in the next step.");
        }

        // ---------------------------------------------------------------- Daniel'in her geceki teslimatı

        void ConfigureDelivery()
        {
            if (delivery == null) return;
            delivery.linesAtDoor.Clear();
            delivery.linesAfterHandOver.Clear();
            delivery.knockFirst = Night >= 2;
            delivery.slowKnock = Night >= 2;
            delivery.arrivalTension = Night == 0 ? 0.2f : Night == 1 ? 0.5f : 0.7f;

            switch (Night)
            {
                case 0:
                    // Mert'in onayladığı yeni 1. gece kapı konuşması (senaryo thread'i, 2026-12-16).
                    // Kapı açılınca annenin çanı çalar; Ethan söylenir (çan 2. gecede telefonda tanınsın diye).
                    delivery.linesAtDoor.Add(Line("Ethan", "Mom's stupid wind chime. One of the bells is cracked."));
                    var who = Line("Daniel", "MunchRun. Pizza for... Ethan?");
                    who.textFn = () => "MunchRun. " + (foodName.ToLowerInvariant().Contains("pizza") ? "Pizza" : "Order") + " for... Ethan?";
                    delivery.linesAtDoor.Add(who);
                    // Eğilip Ethan'ın omzunun üstünden içeri, hole bakar.
                    delivery.linesAtDoor.Add(Line("Daniel", "Your parents home?").With(() => DanielLook(new Vector3(0.3f, 1.3f, 3.2f), 1f)));
                    delivery.linesAtDoor.Add(DeliveryManager.Line.Choice(
                        new DialogueChoice("No, they're working.", "told_alone",
                            Line("Daniel", "Must be nice. Having the whole house to yourself.").With(() => { DanielLook(null, 0f); DanielSmile(1.6f); })),
                        new DialogueChoice("Yeah, my dad's upstairs.", "lied_dad",
                            // Başını çevirip karanlık merdivenin yukarısına bakar.
                            Line("Daniel", "Huh. Quiet house.").With(() => DanielLook(new Vector3(-0.5f, 3.6f, 5.4f), 0.35f))),
                        new DialogueChoice("...", null,
                            Line("Daniel", "Never mind.").With(() => DanielLook(null, 0f)))));
                    delivery.linesAfterHandOver.Add(Line("Daniel", "Enjoy your meal.").With(() => DanielLook(null, 0f)));
                    // Tek ipucu: kapı kapandıktan sonra araba sokakta bir süre daha bekler.
                    // Arabaya biner ve hemen gider (Mert: "driver nearby" yok).
                    delivery.leaveMode = DeliveryManager.LeaveMode.DriveAway;
                    delivery.lookBack = false; // ilk gece dönüp bakmaz; şüphe uyandırmaz
                    break;

                case 1:
                    // Mert'in onayladığı 2. gece kapı konuşması: 1. gecedeki puana göre.
                    delivery.linesAtDoor.Add(Line("Daniel", "Ethan. We meet again."));
                    var rating = Line("Daniel", "You didn't rate me. That's okay.");
                    rating.textFn = RatingLine;
                    delivery.linesAtDoor.Add(rating.With(() => { if (NightState.DanielRating >= 4) DanielSmile(1.4f); }));
                    // Poşeti verirken başını kaldırıp Ethan'ın odasının penceresine bakar.
                    delivery.linesAfterHandOver.Add(Line("Daniel", "Gaming tonight?").With(() => DanielLook(new Vector3(3.5f, 4.4f, 0.2f), 0f)));
                    delivery.linesAfterHandOver.Add(Line("Daniel", "...Two monitors. Nice setup.").With(() => DanielLook(null, 0f)));
                    delivery.linesAfterHandOver.Add(DeliveryManager.Line.Choice(
                        new DialogueChoice("How do you know that?", "asked_room",
                            Line("Daniel", "Your curtains were open.").With(() => DanielSmile(1.1f))),
                        new DialogueChoice("...Thanks.", null, Line("Daniel", "Don't stay up too late.")),
                        new DialogueChoice("...")));
                    // Yolun yarısında durur, dönüp bakar, sırıtır, sonra gider.
                    delivery.leaveMode = DeliveryManager.LeaveMode.DriveAway;
                    delivery.lookBack = true;
                    break;

                default:
                    // 2. gecedeki cevaplar geri döner.
                    if (HasFlag("rude_daniel")) delivery.linesAtDoor.Add(Line("Daniel", "Hope you're in a better mood tonight, Ethan."));
                    delivery.linesAtDoor.Add(Line("Daniel", "Pizza for Ethan."));
                    delivery.linesAtDoor.Add(Line("Daniel", "Have a good evening."));
                    delivery.linesAfterHandOver.Add(Line("Daniel", HasFlag("lied_dad")
                        ? "Your dad's not upstairs tonight either, is he?"
                        : "Staying home alone tonight, kid?"));
                    delivery.linesAfterHandOver.Add(DeliveryManager.Line.Choice(
                        new DialogueChoice("No. My dad's home.", "lied_dad_friday", Line("Daniel", "Sure he is. Haha.")),
                        new DialogueChoice("...Yeah.", "told_alone_friday", Line("Daniel", "Heh heh heh.")),
                        new DialogueChoice("...")));
                    delivery.leaveMode = DeliveryManager.LeaveMode.DriveAway;
                    break;
            }
        }

        static DeliveryManager.Line Line(string speaker, string text) => new DeliveryManager.Line(speaker, text);

        /// <summary>Verandadaki rüzgâr çanını belirgin şekilde çaldırır (örn. telefon konuşması sırasında).</summary>
        public void RingPorchChime(float strength = 1.4f, bool throughHouse = false) => WindChime.Ring(strength, throughHouse);

        Transform danielLookPoint;

        /// <summary>Daniel'in bakışı ve eğilmesi: point null ise tekrar Ethan'a (kameraya) bakar.</summary>
        void DanielLook(Vector3? point, float lean)
        {
            var d = delivery != null ? delivery.daniel : null;
            if (d == null) return;
            var pose = d.GetComponentInChildren<DanielPose>();
            if (pose != null) pose.lean = lean;
            if (point.HasValue)
            {
                if (danielLookPoint == null) danielLookPoint = new GameObject("DanielLookPoint").transform;
                danielLookPoint.position = point.Value;
                d.lookTarget = danielLookPoint;
            }
            else if (Camera.main != null) d.lookTarget = Camera.main.transform;
        }

        /// <summary>Kısa, belli belirsiz gülümseme: sonra yine ruhsuz yüz.</summary>
        void DanielSmile(float seconds)
        {
            var face = FindAnyObjectByType<TheLastDelivery.Characters.DanielFace>();
            if (face == null) return;
            face.Set(TheLastDelivery.Characters.DanielFace.Expression.Smile);
            StartCoroutine(Unsmile(face, seconds));
        }

        System.Collections.IEnumerator Unsmile(TheLastDelivery.Characters.DanielFace face, float seconds)
        {
            yield return new WaitForSeconds(seconds);
            if (face != null) face.Set(TheLastDelivery.Characters.DanielFace.Expression.Cold);
        }

        void AllowOrdering()
        {
            phone.orderBlockedReason = null;
            hud.ShowSubtitle("Ethan", "Finally. Time to order some food.", 3f);
        }

        /// <summary>2. gece Daniel'in puan repliği (1. gecede verilen yıldıza göre).</summary>
        static string RatingLine()
        {
            int r = NightState.DanielRating;
            string[] words = { "Zero", "One", "Two", "Three", "Four", "Five" };
            if (r >= 4) return words[r] + " stars. Thank you, Ethan. Nobody ever does that.";
            if (r >= 1) return words[r] + (r == 1 ? " star" : " stars") + ", Ethan? That hurt my feelings.";
            return "You didn't rate me. That's okay.";
        }

        // ---------------------------------------------------------------- Görevler

        void Add(string id, string text)
        {
            if (Find(id) != null) return;
            objectives.Add(new Objective { id = id, text = text, done = happenedEarly.Contains(id) });
            RefreshHud();
        }

        void Complete(string id)
        {
            var objective = Find(id);
            if (objective == null)
            {
                // Görev listeye eklenmeden yapıldı (örn. notu okumadan sipariş verdi); eklenince tamamlanmış görünsün.
                happenedEarly.Add(id);
                return;
            }
            if (objective.done) return;
            objective.done = true;
            RefreshHud();
        }

        Objective Find(string id) => objectives.Find(o => o.id == id);

        bool Done(string id) => Find(id)?.done ?? false;

        public bool IsActive(string id)
        {
            var objective = Find(id);
            return objective != null && !objective.done;
        }

        public bool IsDone(string id) => Done(id);

        /// <summary>Bu görev bu gece var mı (listeye henüz eklenmemiş olsa bile)?</summary>
        public bool IsTonight(string id) => System.Array.IndexOf(PlannedObjectives[Mathf.Clamp(Night, 0, 2)], id) >= 0;

        public bool HasFlag(string flag) => flags.Contains(flag) || NightState.Choices.Contains(flag);

        /// <summary>Diyalog seçimi gibi kalıcı kararlar: sonraki gecelerde de hatırlanır.</summary>
        public void AddFlag(string flag)
        {
            flags.Add(flag);
            NightState.Choices.Add(flag);
        }

        /// <summary>İş bekliyor mu: eşyası görünsün mü (kirli tabaklar, dolu çöp poşeti, eldeki poşet)?</summary>
        public bool IsPending(Chore.Task task)
        {
            if (task == null || !IsTonight(task.objectiveId) || Done(task.objectiveId)) return false;
            if (Find(task.objectiveId) == null && !task.showBeforeListed) return false;
            if (steps != null && steps.MainDone(task.objectiveId)) return false;
            if (!string.IsNullOrEmpty(task.requiredFlag) && !flags.Contains(task.requiredFlag)) return false;
            if (!string.IsNullOrEmpty(task.setsFlag) && flags.Contains(task.setsFlag)) return false;
            return true;
        }

        public bool IsDoing(Chore.Task task) => task != null && task == runningTask;

        bool AllDone(params string[] ids)
        {
            foreach (string id in ids)
                if (!Done(id)) return false;
            return true;
        }

        WaitUntil Until(string id) => new WaitUntil(() => Done(id));

        void RefreshHud()
        {
            var text = new System.Text.StringBuilder("<b>TONIGHT</b>\n");
            foreach (var o in objectives)
            {
                if (o.done) text.Append("<color=#7d7d7d>[x] ").Append(o.text).Append("</color>\n");
                else text.Append("[  ] ").Append(o.text).Append('\n');
            }
            if (testShortcuts) text.Append("\n<color=#e0b050><size=9>TEST: [F2] skip task   [F3] next night</size></color>");
            hud.SetObjectives(text.ToString());
        }

        // ---------------------------------------------------------------- Ev işleri (Chore)

        ChoreSteps steps;

        /// <summary>ChoreSteps zinciri bitince görevi tamamlar.</summary>
        public void CompleteFromSteps(string id) => Complete(id);

        public bool IsActiveObjective(string id) => IsActive(id);

        public void SetTvOn(bool on) { if (tvLight != null) tvLight.enabled = on; }

        public bool CanDo(Chore.Task task)
        {
            if (choreRunning || task == null || GameState.Busy) return false;
            if (!IsActive(task.objectiveId)) return false;
            if (!string.IsNullOrEmpty(task.requiredFlag) && !flags.Contains(task.requiredFlag)) return false;
            if (!string.IsNullOrEmpty(task.setsFlag) && flags.Contains(task.setsFlag)) return false;
            if (steps != null && !steps.Allows(task)) return false;
            return true;
        }

        public void DoChore(Chore.Task task)
        {
            if (CanDo(task)) StartCoroutine(ChoreRoutine(task));
        }

        IEnumerator ChoreRoutine(Chore.Task task)
        {
            choreRunning = true;
            runningTask = task;
            if (steps != null) steps.OnChoreStart(task);
            GameState.Busy = true;
            SetFrozen(true);
            bool faded = false;
            CameraShot shot = null;

            if (task.view != null && player != null && player.cameraPivot != null)
            {
                // Kamera işin yapıldığı yere gider: masaya eğilip ödev yapmak, kanepeden TV izlemek...
                shot = new CameraShot(player);
                activeView = PickView(task);
                yield return shot.MoveTo(activeView, 0.7f);
            }

            if (!string.IsNullOrEmpty(task.noteText))
            {
                yield return hud.ShowNote(task.noteText);
            }
            else if (shot != null && task.seconds > 0f)
            {
                // Elde taşınan eşya (çöp poşeti) iş sırasında elden bırakılır.
                foreach (var go in task.pendingObjects)
                    if (go != null && go.GetComponent<HeldItem>() != null) go.SetActive(false);
                Chore.SetActive(task.doingObjects, true);
                var life = ChoreLife.Begin(task);
                string label = string.IsNullOrEmpty(task.doingText) ? task.prompt : task.doingText;
                // Ödev ve TV biraz daha uzun sürer; kamera canlı kalır (nefes, bakışlar).
                float duration = task.objectiveId == "homework" ? Mathf.Max(task.seconds, 8f)
                               : task.objectiveId == "tv" ? Mathf.Max(task.seconds, 9f)
                               : task.objectiveId == "dishes" ? Mathf.Max(task.seconds, ChoreLife.DishCycle * 4f)
                               : task.objectiveId == "laundry" ? Mathf.Max(task.seconds, ChoreLife.FoldCycle * 4f) : task.seconds;
                if (life != null) life.duration = duration;
                for (float t = 0f; t < duration; t += Time.deltaTime)
                {
                    hud.SetProgress(label, t / duration);
                    ApplyLife(task, t, duration);
                    yield return null;
                }
                if (life != null) life.End();
                hud.SetProgress(label, 1f);
                yield return new WaitForSeconds(0.25f);
                hud.HideProgress();
                Chore.SetActive(task.doingObjects, false);
            }
            else if (task.seconds > 0f)
            {
                faded = true;
                yield return hud.FadeTo(1f, 0.5f);
                hud.SetCenterText(task.doingText);
                yield return new WaitForSeconds(task.seconds);
                hud.SetCenterText("");
            }
            else if (!string.IsNullOrEmpty(task.doingText))
            {
                hud.ShowSubtitle("", task.doingText, 2.5f);
            }

            if (task.minutes > 0f) phone.AddMinutes(task.minutes);
            if (!string.IsNullOrEmpty(task.setsFlag)) flags.Add(task.setsFlag);
            if (task.objectiveId == "tv" && tvLight != null) tvLight.enabled = true;
            if (task.completesObjective && (steps == null || !steps.HandlesCompletion(task))) Complete(task.objectiveId);
            runningTask = null;
            if (steps != null) steps.OnChoreDone(task);

            if (shot != null)
            {
                // Ayakta yapılan işlerde (çöp, bulaşık, çamaşır) oyuncu işi yaptığı yerde kalır: kamera eski yerine ışınlanmaz.
                if (StandingChore(task.objectiveId) && activeView != null)
                    yield return shot.Settle(new Vector3(activeView.position.x, player.transform.position.y, activeView.position.z), activeView.eulerAngles.y, 0.5f);
                else
                    yield return shot.Return(0.6f);
            }
            if (mirroredView != null) { Destroy(mirroredView.gameObject); mirroredView = null; }
            activeView = null;

            choreRunning = false;
            if (task.objectiveId == "bed")
            {
                StartCoroutine(EndNight());
                yield break;
            }

            if (faded) yield return hud.FadeTo(0f, 0.6f);
            GameState.Busy = false;
            SetFrozen(false);
        }

        /// <summary>
        /// İş sürerken kameraya küçük canlı hareketler: nefes, ödevde kalemi takip edip arada kitaba bakmak,
        /// TV'de kanepeye yayılıp yavaşça sallanmak (2. gece bir an pencereye bakar).
        /// </summary>
        void ApplyLife(Chore.Task task, float t, float duration)
        {
            if (activeView == null || player == null || player.cameraPivot == null) return;
            Transform pivot = player.cameraPivot;
            float breathe = Mathf.Sin(t * Mathf.PI * 2f / 3.8f);
            Vector3 pos = activeView.position + Vector3.up * breathe * 0.006f;
            Quaternion rot = activeView.rotation;
            float yaw = (Mathf.PerlinNoise(t * 0.35f, 1.3f) - 0.5f) * 3f;
            float pitch = breathe * 0.4f;
            float ease = Mathf.SmoothStep(0f, 1f, t / 1.2f); // işe yerleşme

            switch (task.objectiveId)
            {
                case "homework":
                {
                    // Kalem satırda ilerledikçe baş hafif takip eder; arada kitaba bakıp geri döner.
                    float along = ((t * 2f) % 3f) / 3f;
                    yaw += (along - 0.5f) * 5f * ease;
                    pitch += 3f * ease; // deftere eğilir
                    float glance = Pulse(t, 3.1f, 0.9f) + Pulse(t, 6.3f, 0.8f);
                    yaw += glance * 14f;
                    pitch -= glance * 6f;
                    pos += activeView.forward * 0.04f * ease + Vector3.down * 0.02f * ease;
                    break;
                }
                case "tv":
                {
                    // Kanepeye yayılır: biraz aşağı ve geriye kayar, yavaş sallanır.
                    pos += Vector3.down * 0.09f * ease - activeView.forward * 0.05f * ease;
                    pitch -= 2f * ease;
                    yaw += Mathf.Sin(t * 0.5f) * 1.5f;
                    // 2. gece: bir an ön pencereye (sokağa) bakar.
                    if (Night == 1)
                    {
                        float look = Pulse(t, duration * 0.62f, 1.4f);
                        if (look > 0f)
                        {
                            Vector3 window = new Vector3(-3.5f, 1.3f, -0.2f);
                            Quaternion toWindow = Quaternion.LookRotation(window - pos);
                            rot = Quaternion.Slerp(rot, toWindow, look * 0.85f);
                        }
                    }
                    break;
                }
                case "dishes":
                {
                    // Göz lavabodaki tabakla makinedeki raf arasında gider gelir; ovarken öne eğilir.
                    float phase = (t % ChoreLife.DishCycle) / ChoreLife.DishCycle;
                    float toRack = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((phase - 0.6f) / 0.3f));
                    if (phase < 0.08f) toRack = 1f - Mathf.SmoothStep(0f, 1f, phase / 0.08f);
                    Vector3 sink = new Vector3(3.9f, 0.95f, 10.6f), rack = new Vector3(3.0f, 0.35f, 10.03f);
                    Vector3 look = Vector3.Lerp(sink, rack, toRack);
                    pos += activeView.forward * 0.06f * ease + Vector3.right * 0.18f * (1f - toRack) * ease;
                    rot = Quaternion.Slerp(rot, Quaternion.LookRotation(look - pos), 0.75f * ease);
                    yaw *= 0.4f;
                    break;
                }
                case "eat":
                {
                    // Tabağa eğilir, ısırır, doğrulup çiğner.
                    float bite = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(t * 1.9f)), 3f);
                    pitch += (4f + bite * 7f) * ease;
                    pos += activeView.forward * 0.05f * bite * ease + Vector3.down * 0.03f * bite * ease;
                    pos += Vector3.up * Mathf.Sin(t * 9f) * 0.002f * (1f - bite); // çiğneme
                    break;
                }
                case "games":
                    yaw += Mathf.Sin(t * 7f) * 0.6f + (Mathf.PerlinNoise(t * 3f, 4f) - 0.5f) * 2f;
                    break;
            }
            pivot.SetPositionAndRotation(pos, rot * Quaternion.Euler(pitch, yaw, 0f));
        }

        // ---------------------------------------------------------------- Yemeği masaya koyma

        FoodOnTable foodSpot;
        GameObject placedFood;

        /// <summary>
        /// Teslim alınan paket Ethan'ın elinde kalır; önce masaya konur (pizza kutusu düz, poşet dik), sonra yenir.
        /// desk = 3. gece: Ethan'ın odasındaki masasına konur.
        /// </summary>
        IEnumerator PutFoodDown(bool desk)
        {
            var held = DeliveryManager.HeldFood;
            if (held == null) yield break;
            Vector3 spot = desk ? new Vector3(4.15f, 3.76f, 3.95f) : MealSpot;
            string text = desk ? "Put the food on your desk" : "Put the food on the dining table";
            // Etkileşim kutusu masanın tamamını kaplar: yemek masası 1.9 x 1.0 m, Ethan'ın masası 1.6 x 0.7 m.
            Vector3 areaCenter = desk ? new Vector3(3.6f, 3.0f + 0.9f, 4.14f) : new Vector3(3.7f, 0.9f, 2.4f);
            Vector3 areaSize = desk ? new Vector3(1.7f, 0.5f, 0.8f) : new Vector3(2.0f, 0.5f, 1.1f);
            foodSpot = FoodOnTable.Create(spot, desk ? 180f : 0f, held, desk ? "Put the food on the desk" : "Put the food on the table", areaCenter, areaSize);
            Add("table", text);
            while (!foodSpot.Placed && !Done("table")) yield return null;
            if (!foodSpot.Placed) foodSpot.PlaceNow();
            Complete("table");
            placedFood = held;
        }

        // Ethan her zaman aynı sandalyede yer: masanın köşesindeki, salona en yakın sandalye (x 3.1, z 1.55). Yemek onun önüne konur.
        static readonly Vector3 SeatChair = new Vector3(3.1f, 0f, 1.55f);
        static readonly Vector3 MealSpot = new Vector3(3.1f, 0.768f, 2.15f);
        MealScene meal;

        /// <summary>
        /// Yemek: önce E ile sandalyeye oturulur, sonra masadaki gerçek paketten yenir (pizza, burger, Çin yemeği).
        /// whileSeated: oturulurken her kare çağrılır (2. gece notu okuma görevi). mustDoBeforeStanding: kalkmadan önce yapılacak.
        /// </summary>
        IEnumerator Dinner(System.Action whileSeated = null, System.Func<bool> mustDoBeforeStanding = null)
        {
            if (placedFood == null) { Complete("sit"); Complete("dinner"); yield break; }
            string f = foodName.ToLowerInvariant();
            var kind = f.Contains("pizza") ? MealScene.Kind.Pizza : f.Contains("burger") ? MealScene.Kind.Burger : MealScene.Kind.Wok;
            meal = MealScene.Create(placedFood, kind,
                new Vector3(SeatChair.x, 1.15f, 1.72f), MealSpot + Vector3.up * 0.03f,
                SeatChair, new Vector3(SeatChair.x, 0f, 1.0f), 0f);
            meal.mustDoBeforeStanding = mustDoBeforeStanding;

            Add("sit", "Sit down at the dining table");
            while (!meal.Seated && !Done("sit")) yield return null;
            Complete("sit");

            Add("dinner", "Eat your dinner");
            while (!meal.Finished)
            {
                if (meal.Seated) whileSeated?.Invoke();
                if (Done("dinner") && !meal.Eaten) meal.SkipAll();
                yield return null;
            }
            Complete("dinner");
        }

        Transform activeView, mirroredView;

        static bool StandingChore(string id) => id == "trash" || id == "dishes" || id == "laundry";

        /// <summary>
        /// Ayakta yapılan işlerde oyuncu işin öbür tarafındaysa bakış noktası işin etrafında 180° döndürülür:
        /// kamera karşı tarafa uçmaz, oyuncunun durduğu taraftan bakar.
        /// </summary>
        Transform PickView(Chore.Task task)
        {
            if (!StandingChore(task.objectiveId) || player == null) return task.view;
            Vector3 v = task.view.position;
            Vector3 fwd = task.view.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.001f) return task.view;
            Vector3 look = v + fwd.normalized * 0.8f;
            Vector3 toView = v - look, toPlayer = player.transform.position - look;
            toView.y = toPlayer.y = 0f;
            if (Vector3.Dot(toView, toPlayer) >= 0f) return task.view;
            if (mirroredView == null) mirroredView = new GameObject("View_Mirrored").transform;
            Quaternion turn = Quaternion.Euler(0f, 180f, 0f);
            mirroredView.SetPositionAndRotation(look + turn * (v - look), turn * task.view.rotation);
            return mirroredView;
        }

        /// <summary>start anında başlayıp length sürede 0-1-0 yapan yumuşak tepe.</summary>
        static float Pulse(float t, float start, float length)
        {
            if (t < start || t > start + length) return 0f;
            return Mathf.Sin((t - start) / length * Mathf.PI);
        }

        /// <summary>Ev işi sırasında oyuncu kamerasını bir bakış noktasına götürüp geri getirir.</summary>
        class CameraShot
        {
            readonly FirstPersonController player;
            readonly Transform pivot;
            readonly Vector3 localPos;
            readonly Quaternion localRot;

            public CameraShot(FirstPersonController player)
            {
                this.player = player;
                pivot = player.cameraPivot;
                localPos = pivot.localPosition;
                localRot = pivot.localRotation;
                player.cinematic = true;
            }

            public IEnumerator MoveTo(Transform target, float seconds)
            {
                Vector3 p0 = pivot.position;
                Quaternion r0 = pivot.rotation;
                for (float t = 0f; t < seconds; t += Time.deltaTime)
                {
                    float k = Mathf.SmoothStep(0f, 1f, t / seconds);
                    pivot.SetPositionAndRotation(Vector3.Lerp(p0, target.position, k), Quaternion.Slerp(r0, target.rotation, k));
                    yield return null;
                }
                pivot.SetPositionAndRotation(target.position, target.rotation);
            }

            /// <summary>Oyuncunun gövdesini kameranın altına taşır (işin yapıldığı yer), sonra kamera normal göz hizasına iner/kalkar.</summary>
            public IEnumerator Settle(Vector3 feet, float yaw, float seconds)
            {
                Vector3 worldPos = pivot.position;
                Quaternion worldRot = pivot.rotation;
                player.TeleportTo(feet, yaw);
                pivot.SetPositionAndRotation(worldPos, worldRot);
                Vector3 p0 = pivot.localPosition;
                Quaternion r0 = pivot.localRotation;
                for (float t = 0f; t < seconds; t += Time.deltaTime)
                {
                    float k = Mathf.SmoothStep(0f, 1f, t / seconds);
                    pivot.localPosition = Vector3.Lerp(p0, localPos, k);
                    pivot.localRotation = Quaternion.Slerp(r0, Quaternion.identity, k);
                    yield return null;
                }
                pivot.localPosition = localPos;
                pivot.localRotation = Quaternion.identity;
                player.cinematic = false;
            }

            public IEnumerator Return(float seconds)
            {
                Vector3 p0 = pivot.localPosition;
                Quaternion r0 = pivot.localRotation;
                for (float t = 0f; t < seconds; t += Time.deltaTime)
                {
                    float k = Mathf.SmoothStep(0f, 1f, t / seconds);
                    pivot.localPosition = Vector3.Lerp(p0, localPos, k);
                    pivot.localRotation = Quaternion.Slerp(r0, localRot, k);
                    yield return null;
                }
                pivot.localPosition = localPos;
                pivot.localRotation = localRot;
                player.cinematic = false;
            }
        }

        // ---------------------------------------------------------------- Gecenin sonu

        IEnumerator EndNight()
        {
            if (endingNight) yield break;
            if (Night == 0 && !interludeDone)
            {
                interludeDone = true;
                yield return NightOneInterlude();
                yield break;
            }
            endingNight = true;
            GameState.Busy = true;
            SetFrozen(true);
            yield return hud.FadeTo(1f, 1.5f);
            hud.SetObjectives("");
            yield return new WaitForSeconds(1.2f);

            NightState.Night = Mathf.Min(Night + 1, 2);
            ReloadScene();
        }

        static void ReloadScene()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (Application.CanStreamedLevelBeLoaded(scene.name))
            {
                SceneManager.LoadScene(scene.name);
                return;
            }
#if UNITY_EDITOR
            // Sahne Build Settings'e eklenmemişse editörde yine de yükle.
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(scene.path, new LoadSceneParameters(LoadSceneMode.Single));
#else
            Debug.LogError("The Last Delivery: Sahne Build Settings'e eklenmemiş: " + scene.name);
#endif
        }

        void SetFrozen(bool frozen)
        {
            if (player == null) return;
            player.canMove = !frozen;
            player.canLook = !frozen;
        }
    }
}
