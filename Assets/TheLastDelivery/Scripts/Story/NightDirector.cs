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

        public int Night { get; private set; }

        static readonly string[] DayNames = { "WEDNESDAY", "THURSDAY", "FRIDAY" };
        static readonly string[] Dates = { "Wednesday, October 18", "Thursday, October 19", "Friday, October 20" };
        static readonly float[] StartHours = { 20.5f, 20.5f, 21.5f };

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
        bool choreRunning;
        string foodName = "food";

        // ---------------------------------------------------------------- Başlangıç

        void Awake()
        {
            Instance = this;
            GameState.PhoneOpen = false;
            GameState.Peeking = false;
            GameState.Busy = true;
            Night = NightState.Night >= 0 ? NightState.Night : startNight;
            NightState.Night = Night;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (phone != null) phone.CallStarted -= OnCallStarted;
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
                    Complete("food");
                };
            }
            ConfigureDelivery();
            if (tvLight != null) tvLight.enabled = false;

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

        // ---------------------------------------------------------------- 1. gece: Çarşamba

        IEnumerator NightOne()
        {
            Add("note", "Read Mom's note on the fridge");
            StartCoroutine(NightOneMessages());
            yield return Until("note");

            Add("homework", "Finish your homework");
            Add("dishes", "Load the dishwasher");
            Add("trash", "Take out the trash");
            Add("order", "Order dinner on " + phone.deliveryAppName);
            yield return Until("order");

            Add("food", "Get the food at the front door");
            yield return Until("food");
            Add("eat", "Eat dinner at the dining table");

            yield return new WaitUntil(() => AllDone("homework", "dishes", "trash", "eat"));
            Add("bed", "Go to bed");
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

        // ---------------------------------------------------------------- 2. gece: Perşembe

        IEnumerator NightTwo()
        {
            phone.SetCallOutcome("Mom", "Connected", 18f);
            Add("callmom", "Call Mom");
            Add("homework", "Finish your homework");
            Add("laundry", "Get the laundry from the dryer");
            Add("tv", "Watch some TV");
            Add("order", "Order dinner on " + phone.deliveryAppName);
            StartCoroutine(NightTwoMessages());

            yield return Until("order");
            Add("food", "Get the food at the front door");
            yield return Until("food");
            Add("eat", "Eat dinner at the dining table");

            yield return new WaitUntil(() => AllDone("callmom", "homework", "laundry", "tv", "eat"));
            Add("bed", "Go to bed");
        }

        IEnumerator NightTwoMessages()
        {
            yield return new WaitForSeconds(15f);
            phone.ReceiveMessage("Dad", "Late again tonight, buddy. Sorry. Get yourself some dinner on the app.");
            phone.AddQuickReplies("Dad", "Again?", "Ok");
            phone.SetAutoReply("Dad", "Again?", "I know. This weekend, I promise.", 6f);
            phone.SetAutoReply("Dad", "Ok", "Lock the door.", 4f);
        }

        void OnCallStarted(string contact)
        {
            if (Night == 1 && contact == "Mom" && IsActive("callmom")) StartCoroutine(MomCall());
        }

        IEnumerator MomCall()
        {
            yield return hud.Say("Mom", "Hey, sweetie! I'm on my break, I only have a minute.");
            yield return hud.Say("Ethan", "Hey, Mom.");
            yield return hud.Say("Mom", "Did you finish your homework?");
            yield return hud.Say("Ethan", "Working on it.");
            yield return hud.Say("Mom", "And don't order from that app every night, okay? Lock the doors. Love you.");
            Complete("callmom");
        }

        // ---------------------------------------------------------------- 3. gece: Cuma (şimdilik 1. bölüm)

        IEnumerator NightThree()
        {
            yield return new WaitForSeconds(3f);
            phone.ReceiveMessage("Dad", "Working late. Don't open the door for strangers. Just grab the food and don't let anyone inside.");
            phone.AddQuickReplies("Dad", "I know dad");
            phone.SetAutoReply("Dad", "I know dad", "Good. Call me if anything happens.", 5f);

            Add("order", "Order a pizza on " + phone.deliveryAppName);
            yield return Until("order");
            Add("food", "Get the food at the front door");
            yield return Until("food");
            Add("games", "Go back upstairs and play your game");
            yield return Until("games");

            yield return new WaitForSeconds(4f);
            string food = foodName.ToLowerInvariant().Contains("pizza") ? "pizza" : "food";
            phone.ReceiveMessage(unknownNumber, "Did you enjoy your " + food + "?");
            yield return new WaitForSeconds(14f);

            GameState.Busy = true;
            SetFrozen(true);
            yield return hud.FadeTo(1f, 2f);
            hud.SetObjectives("");
            hud.ShowTitle("TO BE CONTINUED", "The rest of Friday night is coming in the next step.");
        }

        // ---------------------------------------------------------------- Daniel'in her geceki teslimatı

        void ConfigureDelivery()
        {
            if (delivery == null) return;
            delivery.linesAtDoor.Clear();
            delivery.linesAfterHandOver.Clear();

            switch (Night)
            {
                case 0:
                    delivery.linesAtDoor.Add(new DeliveryManager.Line("Daniel", "MunchRun?"));
                    delivery.linesAtDoor.Add(new DeliveryManager.Line("Daniel", "Here you go."));
                    delivery.linesAfterHandOver.Add(new DeliveryManager.Line("Daniel", "Enjoy your meal."));
                    // Tek ipucu: kapı kapandıktan sonra araba sokakta bir süre daha bekler.
                    delivery.leaveMode = DeliveryManager.LeaveMode.WaitThenDriveAway;
                    delivery.carWaitSeconds = 25f;
                    break;

                case 1:
                    delivery.linesAtDoor.Add(new DeliveryManager.Line("Daniel", "Hey. Ethan, right?"));
                    delivery.linesAtDoor.Add(new DeliveryManager.Line("Daniel", "Same house as last night."));
                    delivery.linesAtDoor.Add(new DeliveryManager.Line("Daniel", "Parents working late again?"));
                    delivery.linesAtDoor.Add(new DeliveryManager.Line("Ethan", "...Yeah."));
                    delivery.linesAfterHandOver.Add(new DeliveryManager.Line("Daniel", "Enjoy your meal, Ethan."));
                    // Gittikten sonra karşı kaldırıma ışıkları kapalı park eder; pencereden görülebilir.
                    delivery.leaveMode = DeliveryManager.LeaveMode.ParkAcrossStreet;
                    delivery.DanielLeft += () => StartCoroutine(RateYourDriver());
                    break;

                default:
                    delivery.linesAtDoor.Add(new DeliveryManager.Line("Daniel", "Pizza for Ethan."));
                    delivery.linesAtDoor.Add(new DeliveryManager.Line("Daniel", "Have a good evening."));
                    delivery.linesAfterHandOver.Add(new DeliveryManager.Line("Daniel", "Staying home alone tonight, kid?"));
                    delivery.leaveMode = DeliveryManager.LeaveMode.DriveAway;
                    break;
            }
        }

        IEnumerator RateYourDriver()
        {
            yield return new WaitForSeconds(20f);
            phone.ReceiveMessage(phone.deliveryAppName, "How was your delivery with Daniel? Rate your driver in the app.");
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
            hud.SetObjectives(text.ToString());
        }

        // ---------------------------------------------------------------- Ev işleri (Chore)

        public bool CanDo(Chore.Task task)
        {
            if (choreRunning || task == null || GameState.Busy) return false;
            if (!IsActive(task.objectiveId)) return false;
            if (!string.IsNullOrEmpty(task.requiredFlag) && !flags.Contains(task.requiredFlag)) return false;
            if (!string.IsNullOrEmpty(task.setsFlag) && flags.Contains(task.setsFlag)) return false;
            return true;
        }

        public void DoChore(Chore.Task task)
        {
            if (CanDo(task)) StartCoroutine(ChoreRoutine(task));
        }

        IEnumerator ChoreRoutine(Chore.Task task)
        {
            choreRunning = true;
            GameState.Busy = true;
            SetFrozen(true);
            bool faded = false;

            if (!string.IsNullOrEmpty(task.noteText))
            {
                yield return hud.ShowNote(task.noteText);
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
            if (task.completesObjective) Complete(task.objectiveId);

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

        // ---------------------------------------------------------------- Gecenin sonu

        IEnumerator EndNight()
        {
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
