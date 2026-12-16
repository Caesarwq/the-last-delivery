using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Sipariş verilince olanlar: Daniel'in arabası evin önüne gelir, Daniel elinde poşetle kapıya yürür ve zili çalar.
    /// Ethan kapıyı açarsa Daniel konuşur ve poşeti uzatır (E ile alınır). Açmazsa bir süre sonra poşeti verandaya bırakıp gider.
    /// Ne söyleyeceği ve gittikten sonra ne olacağı her gece NightDirector tarafından ayarlanır.
    /// Daniel veya araba sahnede yoksa eski basit davranış: zil çalar, poşet verandada belirir.
    /// </summary>
    public class DeliveryManager : MonoBehaviour
    {
        public enum LeaveMode
        {
            [Tooltip("Arabaya biner ve gider.")] DriveAway,
            [Tooltip("Arabaya biner, bir süre motor çalışır halde bekler, sonra gider (1. gece).")] WaitThenDriveAway,
            [Tooltip("Gider, sonra karşı kaldırıma ışıkları kapalı park eder (2. gece).")] ParkAcrossStreet
        }

        [Serializable]
        public struct Line
        {
            public string speaker;
            public string text;
            /// <summary>Doluysa bu satır Ethan'ın cevap seçimidir: oyuncu 1/2/3 ile seçer (text kullanılmaz).</summary>
            [NonSerialized] public DialogueChoice[] choices;
            /// <summary>Satır söylenmeden hemen önce çalışır (Daniel'in eğilmesi, gülümsemesi gibi).</summary>
            [NonSerialized] public Action onStart;
            /// <summary>Doluysa metin söylendiği an buradan alınır (örn. sipariş edilen yemeğin adı).</summary>
            [NonSerialized] public Func<string> textFn;
            public Line(string speaker, string text) { this.speaker = speaker; this.text = text; choices = null; onStart = null; textFn = null; }
            public Line With(Action action) { onStart = action; return this; }

            /// <summary>Oyuncunun seçeceği Ethan cevabı.</summary>
            public static Line Choice(params DialogueChoice[] options) => new Line("Ethan", "") { choices = options };
        }

        [Header("Sahne")]
        public Doorbell doorbell;
        public Door frontDoor;
        [Tooltip("Poşetin bırakılacağı nokta (veranda).")]
        public Transform dropPoint;
        public Material bagMaterial;
        public DanielNPC daniel;
        public DeliveryCar car;
        public StoryHUD hud;
        [Tooltip("Arabadan kapıya giden yol (sıralı). Dönüşte tersten yürür.")]
        public Transform[] pathToDoor = new Transform[0];
        [Tooltip("Kapının önünde dururken baktığı yön.")]
        public float porchYaw = 0f;

        [Header("Zamanlama")]
        [Tooltip("Kimse açmazsa kapıda en fazla kaç saniye bekler.")]
        public float waitAtDoorSeconds = 45f;
        public float ringAgainSeconds = 12f;
        [Tooltip("Kapı açıldıktan sonra poşeti almazsan kaç saniye sonra yere bırakır.")]
        public float handOverSeconds = 20f;
        [Tooltip("Daniel yokken: sipariş kapıya geldikten kaç saniye sonra zil çalsın.")]
        public float ringDelay = 1.5f;

        [Header("Bu gecenin senaryosu (NightDirector doldurur)")]
        public List<Line> linesAtDoor = new List<Line> { new Line("Daniel", "Enjoy your meal.") };
        public List<Line> linesAfterHandOver = new List<Line>();
        public LeaveMode leaveMode = LeaveMode.DriveAway;
        public float carWaitSeconds = 25f;

        [Header("Gerilim ve kapı")]
        [Tooltip("Zile basmadan önce kapıya vurur.")]
        public bool knockFirst;
        [Tooltip("Vuruş yavaş ve iki kez olur (daha ürkütücü).")]
        public bool slowKnock;
        [Tooltip("Daniel gelirken müziğin ne kadar gerileceği (0-1). NightDirector her gece ayarlar.")]
        [Range(0f, 1f)] public float arrivalTension = 0.3f;
        public Vector3 parkPosition = new Vector3(-4f, -0.12f, -12.9f);
        public float parkYaw = -90f;

        public event Action<DeliveryOrder> FoodPickedUp;
        /// <summary>Daniel kapıdan ayrılıp arabasına bindiğinde.</summary>
        public event Action DanielLeft;
        /// <summary>Ethan kapıyı Daniel'e açtığında.</summary>
        public event Action DoorOpenedForDaniel;

        public bool DanielAtDoor { get; private set; }
        static readonly Vector3 DanielFace = new Vector3(0f, 1.8f, 0f); // Daniel v2: 2,0 m, kambur
        /// <summary>2. gece: araba karşı kaldırıma, ışıkları kapalı park etti.</summary>
        public bool CarParkedAcross { get; private set; }

        PhoneSystem phone;
        bool visitStarted;
        PickupItem currentBag;

        [Header("Kapı sahnesi")]
        [Tooltip("Sahne bitince oyuncunun kapı eşiğinden ne kadar içeride (kapıya dönük) başlayacağı.")]
        public float respawnDistance = 1.3f; // merdiven z 1.6de başlıyor
        [Tooltip("Daniel giderken yolun yarısında durup eve kaç saniye bakar.")]
        public float lookBackSeconds = 2.2f;
        [Tooltip("Daniel giderken dönüp eve bakar mı (1. gece bakmaz).")]
        public bool lookBack = true;
        [Tooltip("Paket alındıktan sonra kapının kapanma hızı (normal kapı 1.6).")]
        public float slowCloseSpeed = 0.55f;

        FirstPersonController watchPlayer;
        Interactor watchInteractor;
        bool watchWasCinematic;
        Vector3 watchRespawn;
        float watchYaw;

        /// <summary>Daniel arabasına bindi ama henüz gitmedi (1. gece motor çalışır halde bekler).</summary>
        public bool CarWaiting { get; private set; }
        /// <summary>Bekleme süresi bittiğinde, oyuncu bakmamışsa araba yine de gider. Bakınca NightDirector bunu kısaltır.</summary>
        [System.NonSerialized] public bool carMayLeave;

        bool HasCourier => daniel != null && car != null && pathToDoor != null && pathToDoor.Length > 0;

        void Awake()
        {
            // Perdeden/kapı deliğinden bakınca kamera bunlara bir an yakınlaşır.
            if (daniel != null && daniel.GetComponent<FocusPoint>() == null)
                daniel.gameObject.AddComponent<FocusPoint>().offset = DanielFace;
            if (car != null && car.GetComponent<FocusPoint>() == null)
            {
                var point = car.gameObject.AddComponent<FocusPoint>();
                point.offset = new Vector3(0f, 0.9f, 0f);
                point.zoom = 0.5f;
            }
        }

        IEnumerator Start()
        {
            while (PhoneSystem.Instance == null) yield return null;
            phone = PhoneSystem.Instance;
            phone.autoArrive = !HasCourier;
            phone.OrderStateChanged += OnOrderStateChanged;
        }

        void OnDestroy()
        {
            if (phone != null) phone.OrderStateChanged -= OnOrderStateChanged;
        }

        void OnOrderStateChanged(DeliveryOrder order)
        {
            if (HasCourier)
            {
                if (order.state == OrderState.OnTheWay) StartCoroutine(VisitWhenFree(order));
            }
            else if (order.state == OrderState.Arriving)
            {
                StartCoroutine(SimpleArrive(order));
            }
        }

        // ---------------------------------------------------------------- Daniel'in ziyareti

        IEnumerator Visit(DeliveryOrder order)
        {
            // Araba, sipariş süresi bitmeye yakın yola çıkar.
            float walkSeconds = EstimateWalkSeconds();
            while (order.secondsLeft > car.driveSeconds + walkSeconds) yield return null;

            AudioDirector.Spike(arrivalTension, 20f);
            if (arrivalTension >= 0.45f) AudioDirector.PlaySting(ProceduralSounds.StingArrival, 0.8f);
            yield return car.DriveIn();
            car.SetEngine(false);
            yield return new WaitForSeconds(0.8f);

            // Arabadan in, elinde poşet.
            Vector3 door = car.driverDoor != null ? car.driverDoor.position : car.transform.position;
            daniel.Teleport(door, car.transform.eulerAngles.y - 90f);
            daniel.SetVisible(true);
            currentBag = SpawnBag(order, daniel.handPoint);
            daniel.SetVisible(false);
            yield return daniel.ExitCar(car.transform.position, door, car.transform.eulerAngles.y - 90f);
            // Poşet görünür kalsın (SetVisible eldeki paketi de gizler).
            foreach (var r in currentBag.GetComponentsInChildren<Renderer>(true)) r.enabled = true;

            var path = new List<Vector3>();
            foreach (var p in pathToDoor) path.Add(p.position);
            yield return daniel.WalkPath(path);
            yield return daniel.TurnTo(porchYaw);
            DanielAtDoor = true;

            phone.SetOrderState(OrderState.Arriving);
            AudioDirector.Hold(Mathf.Min(1f, arrivalTension + 0.2f));
            // Zil / kapıya vurma: müzik susar, sonra Daniel'in arabası gidene kadar gergin müzik.
            AudioDirector.BeginScare("delivery");
            yield return new WaitForSeconds(0.6f);
            if (knockFirst)
            {
                Knock();
                yield return new WaitForSeconds(slowKnock ? 4.5f : 3f);
            }
            if (doorbell != null && (frontDoor == null || !frontDoor.IsOpen)) RingBell();

            // Kapı açılana kadar bekle, arada tekrar çal.
            float waited = 0f, sinceRing = 0f;
            while (waited < waitAtDoorSeconds && (frontDoor == null || !frontDoor.IsOpen))
            {
                waited += Time.deltaTime;
                sinceRing += Time.deltaTime;
                if (sinceRing >= ringAgainSeconds && doorbell != null)
                {
                    // Zil ile vurmayı sırayla dener.
                    if (knockFirst && UnityEngine.Random.value < 0.5f) Knock();
                    else RingBell();
                    sinceRing = 0f;
                }
                yield return null;
            }

            bool opened = frontDoor != null && frontDoor.IsOpen;
            if (opened)
            {
                DoorOpenedForDaniel?.Invoke();
                WindChime.Ring(1.1f); // kapı açılınca rüzgâr içeri dolar, çan belirgin çalar (oyuncu sesi tanısın)
                // Kamera kapı tam açılmadan Daniel'e yakınlaşmasın: kapı kanadı görüşü kapatmasın.
                for (float w = 0f; w < 1.5f && frontDoor != null && frontDoor.Progress < 0.97f; w += Time.deltaTime) yield return null;
                Camera cam = Camera.main;
                if (cam != null) daniel.lookTarget = cam.transform;

                // Kapı açılınca oyuncu kontrolü bırakır: kamera bir an Daniel'in yüzüne sertçe yakınlaşır,
                // sonra konuşma bitene kadar ona sabit kalır.
                var player = cam != null ? cam.GetComponentInParent<FirstPersonController>() : null;
                var interactor = player != null ? player.GetComponentInChildren<Interactor>() : null;
                bool wasCinematic = player != null && player.cinematic;
                if (player != null) player.cinematic = true;
                if (interactor != null) interactor.enabled = false;
                GameState.Busy = true;
                // Kamera kapı aralığına, Daniel'in 1 m önüne alınır: açık kapı kanadı araya girmez.
                Vector3 toHouse = daniel.transform.forward; // kapıya dönük duruyor
                toHouse.y = 0f;
                float eyeY = cam != null ? cam.transform.position.y : daniel.transform.position.y + 1.6f;
                // Kapı düzlemine olan uzaklık: kamera her zaman eşiğin 0.35 m içinde durur (dışarıda kalmaz).
                float toDoorPlane = frontDoor != null ? Vector3.Dot(frontDoor.transform.position - daniel.transform.position, toHouse.normalized) : 0.7f;
                toDoorPlane = Mathf.Clamp(toDoorPlane, 0.3f, 2.5f);
                Vector3 viewPos = daniel.transform.position + toHouse.normalized * (toDoorPlane + 0.35f);
                viewPos.y = eyeY;
                CinematicFocus.SetViewPoint(viewPos);
                CinematicFocus.Hold(daniel.transform, DanielFace, 0.4f, 5f);
                AudioDirector.Spike(Mathf.Min(1f, arrivalTension + 0.35f), 6f);
                yield return new WaitForSeconds(0.9f);
                CinematicFocus.Retarget(daniel.transform, DanielFace, 0.72f);

                yield return Dialogue.Play(hud, linesAtDoor);

                // Poşeti uzatır; kamera poşete iner, Ethan E ile alana kadar (ya da sabrı bitene kadar) bekler.
                if (currentBag != null)
                {
                    OfferPackage();
                    yield return new WaitForSeconds(0.55f); // kol uzanırken
                    if (currentBag != null) CinematicFocus.Retarget(currentBag.transform, Vector3.zero, 0.8f);
                    if (hud != null) hud.ShowSubtitle("", "[E] Take the food", handOverSeconds);
                }
                float handTimer = 0f;
                while (currentBag != null && handTimer < handOverSeconds)
                {
                    handTimer += Time.deltaTime;
                    if (GameInput.InteractPressed()) currentBag.Interact(interactor);
                    yield return null;
                }
                if (hud != null) hud.ShowSubtitle("", "", 0.01f);
                if (currentBag != null) PutBagDown();
                CinematicFocus.Retarget(daniel.transform, DanielFace, 0.72f);

                yield return new WaitForSeconds(0.5f);
                yield return Dialogue.Play(hud, linesAfterHandOver);

                // Konuşma bitti ama sahne sürüyor: Ethan kapıda durup Daniel'in gidişini izler (aşağıda).
                watchPlayer = player;
                watchInteractor = interactor;
                watchWasCinematic = wasCinematic;
                // Sahne bitince oyuncu hep aynı yerde, kapının karşısında ve kapıya dönük başlar.
                Vector3 inside = daniel.transform.position + toHouse.normalized * (toDoorPlane + respawnDistance);
                inside.y = player != null ? player.transform.position.y : inside.y;
                watchRespawn = inside;
                watchYaw = Quaternion.LookRotation(-toHouse.normalized).eulerAngles.y;
            }
            else
            {
                PutBagDown();
                phone.ReceiveMessage(phone.deliveryAppName, "Your driver couldn't reach you. Your order was left at the door.");
            }

            // Arabaya dön.
            DanielAtDoor = false;
            AudioDirector.Hold(0f);
            yield return new WaitForSeconds(0.6f);
            daniel.lookTarget = null;
            path.Reverse();
            path.Add(door);
            if (watchPlayer != null && lookBack)
            {
                // Kamera kapı aralığından Daniel'i izler. Yolun yarısında durur, dönüp eve bakar, sırıtır, sonra devam eder.
                CinematicFocus.Retarget(daniel.transform, new Vector3(0f, 1.2f, 0f), 0.85f);
                int half = Mathf.Max(1, path.Count / 2);
                yield return daniel.WalkPath(path.GetRange(0, half));
                Camera cam = Camera.main;
                if (cam != null) daniel.lookTarget = cam.transform;
                yield return daniel.TurnTo(Quaternion.LookRotation(watchRespawn - daniel.transform.position).eulerAngles.y);
                CinematicFocus.Retarget(daniel.transform, DanielFace, 0.55f);
                var face = daniel.GetComponentInChildren<TheLastDelivery.Characters.DanielFace>();
                if (face == null) face = FindAnyObjectByType<TheLastDelivery.Characters.DanielFace>();
                if (face != null) face.Set(TheLastDelivery.Characters.DanielFace.Expression.Smile);
                AudioDirector.Spike(Mathf.Min(1f, arrivalTension + 0.3f), 5f);
                yield return new WaitForSeconds(lookBackSeconds);
                if (face != null) face.Set(TheLastDelivery.Characters.DanielFace.Expression.Cold);
                daniel.lookTarget = null;
                CinematicFocus.Retarget(daniel.transform, new Vector3(0f, 1.2f, 0f), 0.85f);
                yield return daniel.WalkPath(path.GetRange(half, path.Count - half));
            }
            else
            {
                if (watchPlayer != null) CinematicFocus.Retarget(daniel.transform, new Vector3(0f, 1.2f, 0f), 0.85f);
                yield return daniel.WalkPath(path);
            }
            yield return daniel.EnterCar(car.transform.position);
            daniel.SetVisible(false);

            car.SetEngine(true);
            if (watchPlayer != null)
            {
                // Arabaya bindi: farlar yanar, kamera arabaya yakınlaşır. Sonra Ethan kapıyı kapatır.
                car.SetLights(true);
                CinematicFocus.Retarget(car.transform, new Vector3(0f, 1.0f, 0f), 0.6f);
                yield return new WaitForSeconds(1.6f);

                // Ethan kapının koluna uzanır ve kapıyı yavaşça kapatırken birkaç adım geri çekilir (kamera kapı aralığından içeri kayar).
                Camera cam2 = Camera.main;
                Vector3 from = cam2 != null ? cam2.transform.position : watchRespawn;
                watchPlayer.TeleportTo(watchRespawn, watchYaw);
                Vector3 eye = watchPlayer.cameraPivot != null ? watchPlayer.cameraPivot.position : watchRespawn + Vector3.up * 1.6f;
                var doorMark = new GameObject("DoorCloseFocus").transform;
                doorMark.position = new Vector3(from.x, eye.y - 0.1f, from.z) - (eye - from).normalized * 0.6f;
                CinematicFocus.Retarget(doorMark, Vector3.zero, 0.9f);
                CinematicFocus.SetViewPoint(from);
                float closeTime = 1f / Mathf.Max(0.1f, slowCloseSpeed) + 0.2f;
                float normalSpeed = frontDoor != null ? frontDoor.speed : 1f;
                if (frontDoor != null)
                {
                    FirstPersonHands.Reach(frontDoor.transform.position + Vector3.up * 1.0f - (eye - from).normalized * 0.4f, 0f, 0.6f);
                    yield return new WaitForSeconds(0.3f);
                    frontDoor.speed = slowCloseSpeed;
                    frontDoor.SetOpen(false);
                }
                // Geri adım: kapının kapanmasıyla birlikte, hafif adım sallantısıyla.
                for (float t = 0f; t < closeTime; t += Time.deltaTime)
                {
                    float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / (closeTime * 0.85f)));
                    Vector3 p = Vector3.Lerp(from, eye, k);
                    p.y += Mathf.Sin(k * Mathf.PI * 3f) * 0.015f * (1f - k);
                    CinematicFocus.SetViewPoint(p);
                    yield return null;
                }
                CinematicFocus.SetViewPoint(eye);
                if (frontDoor != null) frontDoor.speed = normalSpeed;
                Destroy(doorMark.gameObject, 2f);
                CinematicFocus.SetViewPoint(null);
                CinematicFocus.Release(2.5f);
                yield return new WaitForSeconds(0.35f);
                watchPlayer.cinematic = watchWasCinematic;
                if (watchInteractor != null) watchInteractor.enabled = true;
                GameState.Busy = false;
                watchPlayer = null;
                watchInteractor = null;
            }
            DanielLeft?.Invoke();
            switch (leaveMode)
            {
                case LeaveMode.DriveAway:
                    yield return new WaitForSeconds(1.5f);
                    yield return car.DriveOut();
                    break;
                case LeaveMode.WaitThenDriveAway:
                {
                    // Motor çalışır, farlar açık bekler. Oyuncu pencereden/kapı deliğinden bakana kadar (en fazla bir süre) gitmez.
                    CarWaiting = true;
                    carMayLeave = false;
                    float w = 0f;
                    while (w < carWaitSeconds * 24f && !carMayLeave) { w += Time.deltaTime; yield return null; }
                    yield return new WaitForSeconds(carMayLeave ? 3f : 0f);
                    CarWaiting = false;
                    yield return car.DriveOut();
                    break;
                }
                case LeaveMode.ParkAcrossStreet:
                    yield return new WaitForSeconds(1.5f);
                    yield return car.DriveOut();
                    yield return new WaitForSeconds(4f);
                    car.ParkAt(parkPosition, parkYaw, false);
                    CarParkedAcross = true;
                    break;
            }
            AudioDirector.EndScare("delivery");
        }

        void RingBell()
        {
            if (daniel != null && daniel.Visible) StartCoroutine(FreeArmGesture(0.75f, 0.5f, 0.35f));
            else if (doorbell != null) doorbell.Ring();
        }

        /// <summary>
        /// Daniel boştaki (sol) koluyla zile uzanır ya da kapıya vurur. Zil sesi kol uzanınca çalar.
        /// Pizza kutusunu iki eliyle tuttuğu için o an kutuyu tek eline alır.
        /// </summary>
        IEnumerator FreeArmGesture(float reach, float hold, float ringAt)
        {
            var pose = daniel != null ? daniel.GetComponentInChildren<DanielPose>() : null;
            if (pose == null) { if (doorbell != null) doorbell.Ring(); yield break; }
            float before = pose.reachLeft;
            var follow = currentBag != null ? currentBag.GetComponent<CarryFollow>() : null;
            Transform secondHand = follow != null ? follow.hand2 : null;
            if (follow != null) follow.hand2 = null;
            pose.reachLeft = reach;
            yield return new WaitForSeconds(ringAt);
            if (doorbell != null && (frontDoor == null || !frontDoor.IsOpen)) doorbell.Ring();
            yield return new WaitForSeconds(hold);
            pose.reachLeft = before;
            yield return new WaitForSeconds(0.5f);
            if (follow != null) follow.hand2 = secondHand;
        }

        IEnumerator KnockGesture()
        {
            var pose = daniel != null ? daniel.GetComponentInChildren<DanielPose>() : null;
            if (pose == null) yield break;
            float before = pose.reachLeft;
            var follow = currentBag != null ? currentBag.GetComponent<CarryFollow>() : null;
            Transform secondHand = follow != null ? follow.hand2 : null;
            if (follow != null) follow.hand2 = null;
            int knocks = slowKnock ? 2 : 3;
            for (int i = 0; i < knocks; i++)
            {
                pose.reachLeft = 0.7f;
                yield return new WaitForSeconds(slowKnock ? 0.45f : 0.16f);
                pose.reachLeft = 0.5f;
                yield return new WaitForSeconds(slowKnock ? 0.35f : 0.12f);
            }
            pose.reachLeft = before;
            yield return new WaitForSeconds(0.5f);
            if (follow != null) follow.hand2 = secondHand;
        }

        void Knock()
        {
            if (daniel != null && daniel.Visible) StartCoroutine(KnockGesture());
            AudioSource source = frontDoor != null ? frontDoor.GetComponent<AudioSource>() : null;
            if (source == null && doorbell != null) source = doorbell.speaker;
            if (source != null) source.PlayOneShot(slowKnock ? ProceduralSounds.KnockSlow : ProceduralSounds.Knock, 1f);
            AudioDirector.Spike(Mathf.Min(1f, arrivalTension + 0.3f), 15f);
        }

        /// <summary>Aynı gece ikinci sipariş verilirse Daniel önceki ziyareti bitirdikten sonra yine gelir.</summary>
        IEnumerator VisitWhenFree(DeliveryOrder order)
        {
            while (visitStarted) yield return null;
            visitStarted = true;
            yield return Visit(order);
            visitStarted = false;
        }

        float EstimateWalkSeconds()
        {
            float distance = 0f;
            Vector3 previous = car.stopPosition;
            foreach (var p in pathToDoor)
            {
                distance += Vector3.Distance(previous, p.position);
                previous = p.position;
            }
            return distance / Mathf.Max(0.1f, daniel.walkSpeed) + 2f;
        }

        void PutBagDown()
        {
            SetReach(0f, 0f);
            if (currentBag == null || dropPoint == null) return;
            var follow = currentBag.GetComponent<CarryFollow>();
            if (follow != null) { follow.enabled = false; Destroy(follow); }
            currentBag.transform.SetParent(null, true);
            PlaceOnGround(currentBag.gameObject, dropPoint.position, dropPoint.rotation);
        }

        // ---------------------------------------------------------------- Daniel yokken

        IEnumerator SimpleArrive(DeliveryOrder order)
        {
            yield return new WaitForSeconds(ringDelay);
            if (doorbell != null) doorbell.Ring();
            if (dropPoint != null)
            {
                var bag = SpawnBag(order, null);
                PlaceOnGround(bag.gameObject, dropPoint.position, dropPoint.rotation);
            }
        }

        // ---------------------------------------------------------------- Poşet

        /// <summary>Paketin türü siparişe göre: pizza kutusu, kahverengi kese kâğıdı ya da beyaz Çin yemeği poşeti.</summary>
        enum PackageKind { PizzaBox, PaperBag, TakeoutBag }

        static PackageKind KindFor(DeliveryOrder order)
        {
            string r = order != null && order.restaurant != null ? order.restaurant.name : "";
            string i = order != null && order.item != null ? order.item.name : "";
            if (r.Contains("Pizza") || i.Contains("Pizza")) return PackageKind.PizzaBox;
            if (r.Contains("Burger") || i.Contains("Burger")) return PackageKind.PaperBag;
            return PackageKind.TakeoutBag;
        }

        static Material litMat;
        static Material Mat(Color c)
        {
            if (litMat == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) shader = Shader.Find("Standard");
                litMat = new Material(shader);
            }
            var m = new Material(litMat);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            m.color = c;
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.08f);
            return m;
        }

        static void Part(Transform parent, string name, Vector3 pos, Vector3 size, Color color, Vector3 euler = default)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.name = name;
            DestroyImmediate(g.GetComponent<Collider>());
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localRotation = Quaternion.Euler(euler);
            g.transform.localScale = size;
            g.GetComponent<Renderer>().sharedMaterial = Mat(color);
        }

        PickupItem SpawnBag(DeliveryOrder order, Transform holder)
        {
            var kind = KindFor(order);
            var bag = new GameObject(kind == PackageKind.PizzaBox ? "PizzaBox" : "DeliveryBag");
            var col = bag.AddComponent<BoxCollider>();
            col.isTrigger = true; // Daniel'in gövdesine takılmasın; Interactor tetikleyicileri de görür.
            float halfH;

            switch (kind)
            {
                case PackageKind.PizzaBox:
                {
                    // Düz karton kutu, kapağında kırmızı logo.
                    Color card = new Color(0.78f, 0.66f, 0.48f);
                    Part(bag.transform, "Box", Vector3.zero, new Vector3(0.40f, 0.05f, 0.40f), card);
                    Part(bag.transform, "LidLine", new Vector3(0f, 0.0255f, 0.17f), new Vector3(0.40f, 0.002f, 0.01f), card * 0.8f);
                    Part(bag.transform, "Logo", new Vector3(0f, 0.026f, -0.02f), new Vector3(0.20f, 0.002f, 0.13f), new Color(0.72f, 0.08f, 0.06f));
                    Part(bag.transform, "LogoText", new Vector3(0f, 0.027f, -0.02f), new Vector3(0.14f, 0.002f, 0.03f), new Color(0.95f, 0.9f, 0.8f));
                    Part(bag.transform, "Grease", new Vector3(0.12f, 0.026f, 0.10f), new Vector3(0.06f, 0.001f, 0.05f), card * 0.62f, new Vector3(0f, 25f, 0f));
                    col.size = new Vector3(0.42f, 0.08f, 0.42f);
                    halfH = 0.025f;
                    break;
                }
                case PackageKind.PaperBag:
                {
                    // Kahverengi kese kâğıdı, ağzı katlanmış, yanında yağ lekesi.
                    Color kraft = new Color(0.55f, 0.40f, 0.25f);
                    Part(bag.transform, "Bag", Vector3.zero, new Vector3(0.24f, 0.30f, 0.15f), kraft);
                    Part(bag.transform, "Fold", new Vector3(0f, 0.17f, 0f), new Vector3(0.24f, 0.05f, 0.035f), kraft * 0.85f);
                    Part(bag.transform, "Grease", new Vector3(0.05f, -0.03f, -0.0755f), new Vector3(0.07f, 0.06f, 0.002f), kraft * 0.6f);
                    Part(bag.transform, "Sticker", new Vector3(-0.05f, 0.06f, -0.0755f), new Vector3(0.08f, 0.05f, 0.002f), new Color(0.9f, 0.75f, 0.2f));
                    col.size = new Vector3(0.26f, 0.42f, 0.18f);
                    col.center = new Vector3(0f, 0.03f, 0f);
                    halfH = 0.20f;
                    break;
                }
                default:
                {
                    // Beyaz plastik poşet, kırmızı şerit, iki sap.
                    Color white = new Color(0.86f, 0.86f, 0.84f);
                    Part(bag.transform, "Bag", Vector3.zero, new Vector3(0.30f, 0.28f, 0.18f), white);
                    Part(bag.transform, "Stripe", new Vector3(0f, 0.02f, -0.0905f), new Vector3(0.30f, 0.05f, 0.002f), new Color(0.75f, 0.08f, 0.06f));
                    Part(bag.transform, "HandleL", new Vector3(-0.06f, 0.18f, 0f), new Vector3(0.02f, 0.09f, 0.02f), white * 0.95f, new Vector3(0f, 0f, 20f));
                    Part(bag.transform, "HandleR", new Vector3(0.06f, 0.18f, 0f), new Vector3(0.02f, 0.09f, 0.02f), white * 0.95f, new Vector3(0f, 0f, -20f));
                    col.size = new Vector3(0.32f, 0.42f, 0.2f);
                    col.center = new Vector3(0f, 0.04f, 0f);
                    halfH = 0.22f;
                    break;
                }
            }

            // Daniel'in eline bağla: pizza kutusu iki elin arasında düz, poşet elden sarkar.
            if (holder != null)
            {
                var pose = daniel != null ? daniel.GetComponentInChildren<DanielPose>() : null;
                Transform hand = pose != null && pose.RightHand != null ? pose.RightHand : holder;
                var follow = bag.AddComponent<CarryFollow>();
                follow.hand = hand;
                follow.owner = daniel != null ? daniel.transform : holder;
                follow.style = kind == PackageKind.PizzaBox ? CarryFollow.Style.Box : CarryFollow.Style.Bag;
                follow.halfHeight = halfH;
                if (kind == PackageKind.PizzaBox && pose != null) follow.hand2 = pose.LeftHand;
                bag.transform.position = hand.position;
                SetReach(kind == PackageKind.PizzaBox ? 0.45f : 0f, kind == PackageKind.PizzaBox ? 0.45f : 0f);
            }
            currentKind = kind;

            var pickup = bag.AddComponent<PickupItem>();
            string what = kind == PackageKind.PizzaBox ? "pizza" : "food";
            pickup.prompt = "Take " + what + " (" + order.item.name + ")";
            pickup.itemId = "food";
            pickup.destroyOnPickup = false;
            bool box = kind == PackageKind.PizzaBox;
            pickup.PickedUp += _ =>
            {
                SetReach(0f, 0f);
                TakeIntoHands(bag, box);
                phone.SetOrderState(OrderState.Delivered);
                FoodPickedUp?.Invoke(order);
            };
            return pickup;
        }

        PackageKind currentKind;

        /// <summary>Ethan'ın elindeki yemek paketi (masaya koyana kadar). Yoksa null.</summary>
        public static GameObject HeldFood { get; private set; }
        /// <summary>Elindeki paket pizza kutusu mu (düz taşınır, masaya düz konur).</summary>
        public static bool HeldFoodIsBox { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetHeldFood() { HeldFood = null; HeldFoodIsBox = false; }

        /// <summary>Paket Ethan'ın eline geçer: pizza kutusu iki elde önde düz, poşet sağ elde sarkar.</summary>
        static void TakeIntoHands(GameObject bag, bool box)
        {
            if (bag == null) return;
            var follow = bag.GetComponent<CarryFollow>();
            if (follow != null) { follow.enabled = false; Destroy(follow); }
            foreach (var c in bag.GetComponentsInChildren<Collider>()) c.enabled = false;
            var held = bag.AddComponent<HeldItem>();
            held.offset = box ? new Vector3(0f, -0.38f, 0.5f) : new Vector3(0.3f, -0.45f, 0.5f);
            held.euler = box ? new Vector3(8f, 0f, 0f) : new Vector3(0f, -20f, 0f);
            HeldFood = bag;
            HeldFoodIsBox = box;
        }

        /// <summary>Paket masaya kondu: artık elde değil.</summary>
        public static void ReleaseHeldFood()
        {
            HeldFood = null;
        }

        /// <summary>Paketi verandaya, alt yüzü zemine değecek şekilde koyar.</summary>
        static void PlaceOnGround(GameObject item, Vector3 ground, Quaternion rotation)
        {
            item.transform.SetPositionAndRotation(ground, rotation);
            float minY = float.MaxValue;
            foreach (var r in item.GetComponentsInChildren<Renderer>()) minY = Mathf.Min(minY, r.bounds.min.y);
            if (minY < float.MaxValue) item.transform.position += Vector3.up * (ground.y - minY + 0.005f);
        }

        /// <summary>Daniel'in kollarını öne uzatır (0 = yanda, 1 = tam uzanmış).</summary>
        void SetReach(float right, float left)
        {
            var pose = daniel != null ? daniel.GetComponentInChildren<DanielPose>() : null;
            if (pose == null) return;
            pose.reachRight = right;
            pose.reachLeft = left;
        }

        /// <summary>Kapıda paketi Ethan'a doğru uzatır.</summary>
        void OfferPackage()
        {
            if (currentKind == PackageKind.PizzaBox) SetReach(0.9f, 0.9f);
            else SetReach(0.85f, 0f);
        }
    }
}
