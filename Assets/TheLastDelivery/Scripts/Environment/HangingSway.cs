using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Asılı lambalar (avize, tek ampul) çok hafif sallanır; gök gürleyince (3. gece) bir an daha çok sallanır.
    /// NightDirector oyun başında adı Chandelier / CeilingBulb ile başlayan eşyalara ekler.
    /// </summary>
    public class HangingSway : MonoBehaviour
    {
        public float amount = 1.2f;
        public float speed = 0.9f;
        static float kick;
        Quaternion baseRot;
        float seed;

        /// <summary>Gök gürültüsü gibi bir sarsıntı: bütün asılı lambalar birkaç saniye daha çok sallanır.</summary>
        public static void Kick(float strength = 1f) => kick = Mathf.Max(kick, strength);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { kick = 0f; count = 0; }

        public static void AttachAll()
        {
            foreach (var t in FindObjectsByType<Transform>(FindObjectsSortMode.None))
                if ((t.name.StartsWith("Chandelier") || t.name.StartsWith("CeilingBulb")) && t.GetComponent<HangingSway>() == null)
                    t.gameObject.AddComponent<HangingSway>();
        }

        void Awake()
        {
            baseRot = transform.localRotation;
            seed = Random.value * 10f;
        }

        void Update()
        {
            kick = Mathf.MoveTowards(kick, 0f, Time.deltaTime * 0.25f / Mathf.Max(1, FindCount));
            float a = amount * (1f + kick * 4f);
            float t = Time.time * speed + seed;
            transform.localRotation = baseRot * Quaternion.Euler(Mathf.Sin(t) * a, 0f, Mathf.Sin(t * 0.73f + 1.3f) * a * 0.7f);
        }

        // Her nesne kick'i azalttığı için toplam sönüm hızını nesne sayısına böleriz.
        static int FindCount => count;
        static int count;
        void OnEnable() => count++;
        void OnDisable() => count--;
    }
}
