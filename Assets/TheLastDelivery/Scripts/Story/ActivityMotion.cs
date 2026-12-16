using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Ev işi yapılırken eşyayı küçük hareketlerle canlandırır: kalem defterde yazar, tabak iner kalkar,
    /// ekran ışığı titrer, poşet çöpe düşer. Obje her açıldığında baştan başlar.
    /// </summary>
    public class ActivityMotion : MonoBehaviour
    {
        public enum Mode { Scribble, Bob, Flicker, Drop, Fold }

        public Mode mode = Mode.Bob;
        [Tooltip("Hareketin büyüklüğü (metre).")]
        public float amount = 0.05f;
        [Tooltip("Hızı.")]
        public float speed = 2f;

        Vector3 startPos;
        Quaternion startRot;
        Vector3 startScale;
        Light lightSource;
        float baseIntensity;
        float timer;
        bool captured;
        float halfLength;

        /// <summary>Nesnenin +Z ucuna kadar olan yarım boyu (kalemin ucu için).</summary>
        public float HalfLength { get { Capture(); return halfLength; } }

        void Capture()
        {
            if (captured) return;
            captured = true;
            startPos = transform.localPosition;
            startRot = transform.localRotation;
            startScale = transform.localScale;
            // Builder ölçüyü mesh'e işliyor (ölçek 1): kalemin yarım boyu mesh'in sınırlarından okunur.
            var mf = GetComponent<MeshFilter>();
            halfLength = mf != null && mf.sharedMesh != null ? mf.sharedMesh.bounds.extents.z * startScale.z : startScale.z * 0.5f;
            lightSource = GetComponent<Light>();
            if (lightSource != null) baseIntensity = lightSource.intensity;
        }

        void OnEnable()
        {
            Capture();
            timer = 0f;
            transform.localPosition = startPos;
            transform.localRotation = startRot;
            transform.localScale = startScale;
        }

        void OnDisable()
        {
            if (!captured) return;
            transform.localPosition = startPos;
            transform.localRotation = startRot;
            transform.localScale = startScale;
            if (lightSource != null) lightSource.intensity = baseIntensity;
        }

        void Update()
        {
            timer += Time.deltaTime * speed;
            switch (mode)
            {
                case Mode.Scribble:
                {
                    // Satır satır yazı. Kalemin UCU defterin sayfasında kalır (sayfa: başlangıç noktasının çevresi, 18 x 13 cm);
                    // gövdesi yazana (kameraya) doğru, 30° eğik durur. Satır sonunda uç kalkar ve bir alt satırın başına gider.
                    float line = Mathf.Floor(timer / 3f) % 5f;
                    float along = (timer % 3f) / 3f;
                    float lift = along > 0.9f ? Mathf.Sin((along - 0.9f) / 0.1f * Mathf.PI) * 0.012f : 0f;
                    float x = along < 0.9f ? Mathf.Lerp(-0.09f, 0.08f, along / 0.9f) : Mathf.Lerp(0.08f, -0.09f, (along - 0.9f) / 0.1f);
                    Vector3 tip = startPos + new Vector3(
                        x + Mathf.Sin(timer * 23f) * 0.003f,
                        -0.012f + Mathf.Abs(Mathf.Sin(timer * 9f)) * 0.0015f + lift,
                        0.09f - line * 0.03f + Mathf.Sin(timer * 17f) * 0.004f);
                    Quaternion rot = startRot * Quaternion.Euler(30f, 0f, Mathf.Sin(timer * 17f) * 5f);
                    transform.localRotation = rot;
                    // Uç kalemin +Z ucu: merkez, ucun gövde yönünde yarım boy gerisindedir.
                    transform.localPosition = tip - rot * Vector3.forward * halfLength;
                    break;
                }

                case Mode.Bob:
                    transform.localPosition = startPos + Vector3.up * (Mathf.Sin(timer * Mathf.PI) * 0.5f + 0.5f) * amount;
                    break;

                case Mode.Flicker:
                    if (lightSource != null)
                        lightSource.intensity = baseIntensity * (0.6f + 0.4f * Mathf.PerlinNoise(timer * 3f, 0.3f) + (Random.value < 0.03f ? 0.5f : 0f));
                    break;

                case Mode.Drop:
                    float d = Mathf.Clamp01(timer);
                    transform.localPosition = startPos + Vector3.down * (d * d) * amount;
                    break;

                case Mode.Fold:
                    float f = Mathf.PingPong(timer, 1f);
                    transform.localRotation = startRot * Quaternion.Euler(f * 160f, 0f, 0f);
                    transform.localPosition = startPos + Vector3.up * Mathf.Sin(f * Mathf.PI) * amount;
                    break;
            }
        }
    }
}
