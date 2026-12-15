using System.Collections;
using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Daniel'in arabası. Sipariş gelirken sokağın başından gelip evin önünde durur, sonra gider.
    /// Hareketi fizik değil, basit bir kayma: oyuncu arabanın önüne geçse bile araba durmaz (şimdilik).
    /// </summary>
    public class DeliveryCar : MonoBehaviour
    {
        [Tooltip("Evin önünde duracağı yer.")]
        public Vector3 stopPosition = new Vector3(2.8f, -0.12f, -8.6f);
        public float stopYaw = 90f;
        [Tooltip("Durma noktasına kaç metre geriden gelsin.")]
        public float approachDistance = 20f;
        [Tooltip("Durma noktasından kaç metre ileri gidip kaybolsun.")]
        public float leaveDistance = 18f;
        public float driveSeconds = 6f;
        [Tooltip("Daniel'in arabadan indiği yer (sürücü kapısı).")]
        public Transform driverDoor;
        public Light[] headlights = new Light[0];
        public GameObject[] tailLights = new GameObject[0];
        public AudioSource engine;

        public bool Visible { get; private set; } = true;

        void Awake()
        {
            SetVisible(false);
        }

        public IEnumerator DriveIn()
        {
            Quaternion rotation = Quaternion.Euler(0f, stopYaw, 0f);
            Vector3 from = stopPosition - rotation * Vector3.forward * approachDistance;
            transform.SetPositionAndRotation(from, rotation);
            SetVisible(true);
            SetLights(true);
            SetEngine(true);

            for (float t = 0f; t < driveSeconds; t += Time.deltaTime)
            {
                float k = t / driveSeconds;
                float eased = 1f - (1f - k) * (1f - k); // yavaşlayarak dur
                transform.position = Vector3.Lerp(from, stopPosition, eased);
                yield return null;
            }
            transform.position = stopPosition;
        }

        public IEnumerator DriveOut()
        {
            SetEngine(true);
            SetLights(true);
            Vector3 from = transform.position;
            Vector3 to = from + transform.forward * leaveDistance;
            for (float t = 0f; t < driveSeconds; t += Time.deltaTime)
            {
                float k = t / driveSeconds;
                transform.position = Vector3.Lerp(from, to, k * k); // hızlanarak git
                yield return null;
            }
            SetVisible(false);
        }

        /// <summary>Arabayı bir yere park eder (örn. 2. gece karşı kaldırımda, ışıkları kapalı).</summary>
        public void ParkAt(Vector3 position, float yaw, bool lightsOn)
        {
            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            SetVisible(true);
            SetLights(lightsOn);
            SetEngine(lightsOn);
        }

        public void SetLights(bool on)
        {
            foreach (var l in headlights) if (l != null) l.enabled = on && Visible;
            foreach (var t in tailLights) if (t != null) t.SetActive(on && Visible);
        }

        public void SetEngine(bool on)
        {
            if (engine == null) return;
            if (on && Visible)
            {
                if (engine.clip == null) engine.clip = ProceduralSounds.Engine;
                engine.loop = true;
                if (!engine.isPlaying) engine.Play();
            }
            else engine.Stop();
        }

        public void SetVisible(bool visible)
        {
            Visible = visible;
            foreach (var r in GetComponentsInChildren<Renderer>(true)) r.enabled = visible;
            foreach (var c in GetComponentsInChildren<Collider>(true)) c.enabled = visible;
            if (!visible)
            {
                SetLights(false);
                SetEngine(false);
            }
        }
    }
}
