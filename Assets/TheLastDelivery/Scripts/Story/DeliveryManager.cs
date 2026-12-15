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
            public Line(string speaker, string text) { this.speaker = speaker; this.text = text; }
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
        public Vector3 parkPosition = new Vector3(-4f, -0.12f, -12.9f);
        public float parkYaw = -90f;

        public event Action<DeliveryOrder> FoodPickedUp;
        /// <summary>Daniel kapıdan ayrılıp arabasına bindiğinde.</summary>
        public event Action DanielLeft;
        /// <summary>Ethan kapıyı Daniel'e açtığında.</summary>
        public event Action DoorOpenedForDaniel;

        public bool DanielAtDoor { get; private set; }

        PhoneSystem phone;
        bool visitStarted;
        PickupItem currentBag;

        bool HasCourier => daniel != null && car != null && pathToDoor != null && pathToDoor.Length > 0;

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

            yield return car.DriveIn();
            car.SetEngine(false);
            yield return new WaitForSeconds(0.8f);

            // Arabadan in, elinde poşet.
            Vector3 door = car.driverDoor != null ? car.driverDoor.position : car.transform.position;
            daniel.Teleport(door, car.transform.eulerAngles.y - 90f);
            daniel.SetVisible(true);
            currentBag = SpawnBag(order, daniel.handPoint);

            var path = new List<Vector3>();
            foreach (var p in pathToDoor) path.Add(p.position);
            yield return daniel.WalkPath(path);
            yield return daniel.TurnTo(porchYaw);
            DanielAtDoor = true;

            phone.SetOrderState(OrderState.Arriving);
            yield return new WaitForSeconds(0.6f);
            if (doorbell != null) doorbell.Ring();

            // Kapı açılana kadar bekle, arada tekrar çal.
            float waited = 0f, sinceRing = 0f;
            while (waited < waitAtDoorSeconds && (frontDoor == null || !frontDoor.IsOpen))
            {
                waited += Time.deltaTime;
                sinceRing += Time.deltaTime;
                if (sinceRing >= ringAgainSeconds && doorbell != null)
                {
                    doorbell.Ring();
                    sinceRing = 0f;
                }
                yield return null;
            }

            bool opened = frontDoor != null && frontDoor.IsOpen;
            if (opened)
            {
                DoorOpenedForDaniel?.Invoke();
                Camera cam = Camera.main;
                if (cam != null) daniel.lookTarget = cam.transform;
                yield return new WaitForSeconds(0.7f);

                foreach (var line in linesAtDoor)
                {
                    if (hud != null) yield return hud.Say(line.speaker, line.text);
                    else yield return new WaitForSeconds(2f);
                }

                // Poşeti uzatır; Ethan alana kadar (ya da sabrı bitene kadar) bekler.
                float handTimer = 0f;
                while (currentBag != null && handTimer < handOverSeconds)
                {
                    handTimer += Time.deltaTime;
                    yield return null;
                }
                if (currentBag != null) PutBagDown();

                yield return new WaitForSeconds(0.5f);
                foreach (var line in linesAfterHandOver)
                {
                    if (hud != null) yield return hud.Say(line.speaker, line.text);
                    else yield return new WaitForSeconds(2f);
                }
            }
            else
            {
                PutBagDown();
                phone.ReceiveMessage(phone.deliveryAppName, "Your driver couldn't reach you. Your order was left at the door.");
            }

            // Arabaya dön.
            DanielAtDoor = false;
            yield return new WaitForSeconds(0.6f);
            daniel.lookTarget = null;
            path.Reverse();
            path.Add(door);
            yield return daniel.WalkPath(path);
            daniel.SetVisible(false);
            DanielLeft?.Invoke();

            car.SetEngine(true);
            switch (leaveMode)
            {
                case LeaveMode.DriveAway:
                    yield return new WaitForSeconds(1.5f);
                    yield return car.DriveOut();
                    break;
                case LeaveMode.WaitThenDriveAway:
                    yield return new WaitForSeconds(carWaitSeconds);
                    yield return car.DriveOut();
                    break;
                case LeaveMode.ParkAcrossStreet:
                    yield return new WaitForSeconds(1.5f);
                    yield return car.DriveOut();
                    yield return new WaitForSeconds(4f);
                    car.ParkAt(parkPosition, parkYaw, false);
                    break;
            }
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
            if (currentBag == null || dropPoint == null) return;
            currentBag.transform.SetParent(null, true);
            currentBag.transform.SetPositionAndRotation(dropPoint.position + Vector3.up * 0.16f, dropPoint.rotation);
        }

        // ---------------------------------------------------------------- Daniel yokken

        IEnumerator SimpleArrive(DeliveryOrder order)
        {
            yield return new WaitForSeconds(ringDelay);
            if (doorbell != null) doorbell.Ring();
            if (dropPoint != null)
            {
                var bag = SpawnBag(order, null);
                bag.transform.SetPositionAndRotation(dropPoint.position + Vector3.up * 0.16f, dropPoint.rotation);
            }
        }

        // ---------------------------------------------------------------- Poşet

        PickupItem SpawnBag(DeliveryOrder order, Transform holder)
        {
            var bag = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bag.name = "DeliveryBag";
            if (holder != null)
            {
                bag.transform.SetParent(holder, false);
                bag.transform.localPosition = Vector3.zero;
                bag.transform.localRotation = Quaternion.identity;
            }
            bag.transform.localScale = new Vector3(0.35f, 0.32f, 0.25f);
            if (bagMaterial != null) bag.GetComponent<Renderer>().sharedMaterial = bagMaterial;

            var pickup = bag.AddComponent<PickupItem>();
            pickup.prompt = "Take food (" + order.item.name + ")";
            pickup.itemId = "food";
            pickup.PickedUp += _ =>
            {
                phone.SetOrderState(OrderState.Delivered);
                FoodPickedUp?.Invoke(order);
            };
            return pickup;
        }
    }
}
