using System.Collections;
using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Elde taşınan yemek paketini masaya (ya da Ethan'ın masasına) koyma noktası. Kodla kurulur.
    /// Pizza kutusu düz konur, poşet dik durur. Paket masada kalır.
    /// </summary>
    public class FoodOnTable : MonoBehaviour, IInteractable
    {
        public bool Placed { get; private set; }
        GameObject held;
        string prompt;
        float yaw;
        bool busy;

        public string Prompt => Placed || busy || held == null || GameState.InteractionBlocked ? null : prompt;

        /// <summary>Şu an paket bekleyen masa (Interactor ışın bulamazsa buna bakılıyor mu diye sorar).</summary>
        public static FoodOnTable Active { get; private set; }
        Vector3 areaCenter;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Active = null;

        /// <summary>
        /// surface: paketin konacağı nokta (masa yüzeyi). areaCenter/areaSize: masanın tamamını kaplayan etkileşim kutusu,
        /// masanın neresine bakılırsa bakılsın "Put the food" çıkar.
        /// </summary>
        public static FoodOnTable Create(Vector3 surface, float yaw, GameObject held, string prompt, Vector3 areaCenter, Vector3 areaSize)
        {
            var go = new GameObject("FoodOnTable");
            go.layer = 0;
            go.transform.position = surface;
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.center = areaCenter - surface;
            box.size = areaSize;
            var spot = go.AddComponent<FoodOnTable>();
            spot.areaCenter = areaCenter;
            Active = spot;
            spot.held = held;
            spot.prompt = prompt;
            spot.yaw = yaw;
            return spot;
        }

        /// <summary>Yedek: oyuncu masanın yakınında ve masaya doğru bakıyor mu (ışın başka bir şeye takılsa bile).</summary>
        public bool LookedAt(Transform cam)
        {
            if (string.IsNullOrEmpty(Prompt) || cam == null) return false;
            Vector3 d = areaCenter - cam.position;
            Vector3 flat = new Vector3(d.x, 0f, d.z);
            if (flat.magnitude > 2.2f || Mathf.Abs(d.y) > 1.6f) return false;
            return Vector3.Angle(cam.forward, d) < 38f;
        }

        void OnDestroy() { if (Active == this) Active = null; }

        public void Interact(Interactor interactor)
        {
            if (Placed || busy || held == null) return;
            StartCoroutine(Place(0.55f));
        }

        /// <summary>Animasyonsuz hemen koyar (test kısayolu).</summary>
        public void PlaceNow()
        {
            if (Placed || held == null) return;
            StopAllCoroutines();
            Finish();
        }

        IEnumerator Place(float seconds)
        {
            busy = true;
            FirstPersonHands.Reach(transform.position + Vector3.up * 0.1f, 0f, seconds);
            var item = held.GetComponent<HeldItem>();
            if (item != null) Destroy(item);
            held.transform.SetParent(null, true);
            Vector3 p0 = held.transform.position;
            Quaternion r0 = held.transform.rotation;
            Quaternion r1 = Quaternion.Euler(0f, yaw, 0f);
            Vector3 p1 = transform.position + Vector3.up * (BottomOffset(r1) + 0.005f);
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / seconds);
                held.transform.SetPositionAndRotation(Vector3.Lerp(p0, p1, k) + Vector3.up * Mathf.Sin(k * Mathf.PI) * 0.06f, Quaternion.Slerp(r0, r1, k));
                yield return null;
            }
            Finish();
            var clip = ProceduralSounds.Load("hide_closet");
            if (clip != null) AudioSource.PlayClipAtPoint(clip, transform.position, 0.3f);
        }

        /// <summary>Paketin pivotundan alt yüzüne olan yükseklik (verilen dönüşte).</summary>
        float BottomOffset(Quaternion rotation)
        {
            Vector3 keepPos = held.transform.position;
            Quaternion keepRot = held.transform.rotation;
            held.transform.SetPositionAndRotation(Vector3.zero, rotation);
            float minY = 0f;
            bool any = false;
            foreach (var r in held.GetComponentsInChildren<Renderer>())
            {
                minY = any ? Mathf.Min(minY, r.bounds.min.y) : r.bounds.min.y;
                any = true;
            }
            held.transform.SetPositionAndRotation(keepPos, keepRot);
            return any ? -minY : 0f;
        }

        void Finish()
        {
            var item = held.GetComponent<HeldItem>();
            if (item != null) Destroy(item);
            held.transform.SetParent(null, true);
            Quaternion r1 = Quaternion.Euler(0f, yaw, 0f);
            held.transform.SetPositionAndRotation(transform.position + Vector3.up * (BottomOffset(r1) + 0.005f), r1);
            DeliveryManager.ReleaseHeldFood();
            Placed = true;
            if (Active == this) Active = null;
            busy = false;
            var col = GetComponent<Collider>();
            if (col != null) col.enabled = false;
        }
    }
}
