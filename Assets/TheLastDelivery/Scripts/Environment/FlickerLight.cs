using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Bozuk lamba: çoğu zaman sabit yanar, arada bir kısa kısa söner ve titrer (üst kat koridorundaki lamba).
    /// </summary>
    [RequireComponent(typeof(Light))]
    public class FlickerLight : MonoBehaviour
    {
        [Tooltip("İki titreme arası en az / en çok saniye.")]
        public Vector2 calmSeconds = new Vector2(3f, 9f);
        [Tooltip("Titremenin süresi (saniye).")]
        public Vector2 flickerSeconds = new Vector2(0.3f, 1.2f);
        [Range(0f, 1f)] public float hum = 0.06f;

        Light lamp;
        float baseIntensity, timer, flickerLeft;

        void Awake()
        {
            lamp = GetComponent<Light>();
            baseIntensity = lamp.intensity;
            timer = Random.Range(calmSeconds.x, calmSeconds.y);
        }

        void Update()
        {
            if (flickerLeft > 0f)
            {
                flickerLeft -= Time.deltaTime;
                // Hızlı aç-kapa: lamba ya neredeyse söner ya da tam yanar.
                bool on = Random.value > 0.45f;
                lamp.intensity = on ? baseIntensity * Random.Range(0.7f, 1.05f) : baseIntensity * Random.Range(0f, 0.12f);
                if (flickerLeft <= 0f) timer = Random.Range(calmSeconds.x, calmSeconds.y);
                return;
            }

            lamp.intensity = baseIntensity * (1f - hum + hum * Mathf.PerlinNoise(Time.time * 6f, 0.7f));
            timer -= Time.deltaTime;
            if (timer <= 0f) flickerLeft = Random.Range(flickerSeconds.x, flickerSeconds.y);
        }
    }
}
