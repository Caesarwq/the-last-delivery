using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Kurye Daniel. Şimdilik sadece senaryolu hareket eder: arabadan iner, kapıya yürür, bekler, döner.
    /// 3. gecedeki arama/kovalama yapay zekâsı sonraki adımlarda bu sınıfa eklenecek.
    /// </summary>
    public class DanielNPC : MonoBehaviour
    {
        public float walkSpeed = 1.25f;
        [Tooltip("Saniyede kaç derece döner.")]
        public float turnSpeed = 240f;
        [Tooltip("Elindeki poşetin duracağı nokta (göğsünün önü).")]
        public Transform handPoint;
        [Tooltip("Doluysa kafası bu noktaya döner (kapı açılınca oyuncunun kamerası).")]
        public Transform lookTarget;
        public AudioSource voice;

        public bool IsWalking { get; private set; }
        public float CurrentSpeed { get; private set; }
        public bool Visible { get; private set; } = true;

        void Awake()
        {
            SetVisible(false);
        }

        public void SetVisible(bool visible)
        {
            Visible = visible;
            foreach (var r in GetComponentsInChildren<Renderer>(true)) r.enabled = visible;
            foreach (var c in GetComponentsInChildren<Collider>(true)) c.enabled = visible;
        }

        public void Teleport(Vector3 position, float yaw)
        {
            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
        }

        /// <summary>Noktaları sırayla yürür. Yüksekliği de noktalar arasında yumuşakça değiştirir.</summary>
        public IEnumerator WalkPath(IList<Vector3> points)
        {
            IsWalking = true;
            foreach (Vector3 target in points)
            {
                while (true)
                {
                    Vector3 position = transform.position;
                    Vector3 flat = new Vector3(target.x - position.x, 0f, target.z - position.z);
                    float distance = flat.magnitude;
                    if (distance < 0.05f) break;

                    Quaternion look = Quaternion.LookRotation(flat.normalized, Vector3.up);
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, look, turnSpeed * Time.deltaTime);

                    // Dönerken yavaşla, düz giderken normal hızda yürü.
                    float facing = Mathf.Clamp01(Vector3.Dot(transform.forward, flat.normalized));
                    CurrentSpeed = walkSpeed * Mathf.Lerp(0.3f, 1f, facing);
                    float step = Mathf.Min(distance, CurrentSpeed * Time.deltaTime);
                    Vector3 next = position + flat.normalized * step;
                    next.y = Mathf.MoveTowards(position.y, target.y, 1f * Time.deltaTime);
                    transform.position = next;
                    yield return null;
                }
            }
            CurrentSpeed = 0f;
            IsWalking = false;
        }

        public IEnumerator TurnTo(float yaw)
        {
            Quaternion target = Quaternion.Euler(0f, yaw, 0f);
            while (Quaternion.Angle(transform.rotation, target) > 1f)
            {
                transform.rotation = Quaternion.RotateTowards(transform.rotation, target, turnSpeed * Time.deltaTime);
                yield return null;
            }
            transform.rotation = target;
        }

        /// <summary>Arabadan iner: kapı açılır, Daniel koltuktan doğrulup dışarı adım atar, kapı kapanır.</summary>
        public IEnumerator ExitCar(Vector3 carCenter, Vector3 doorPoint, float yaw)
        {
            Vector3 inward = carCenter - doorPoint; inward.y = 0f;
            inward = inward.sqrMagnitude > 0.001f ? inward.normalized : Vector3.zero;
            Vector3 seat = doorPoint + inward * 0.45f + Vector3.down * 0.55f;
            Teleport(seat, yaw);
            SetVisible(true);
            Play(ProceduralSounds.DoorOpen, doorPoint, 0.6f);
            yield return new WaitForSeconds(0.25f);
            yield return Slide(seat, doorPoint, 0.9f);
            yield return new WaitForSeconds(0.2f);
            Play(ProceduralSounds.DoorClose, doorPoint, 0.8f);
        }

        /// <summary>Arabaya biner: kapıyı açar, koltuğa eğilip oturur, kapıyı kapatır.</summary>
        public IEnumerator EnterCar(Vector3 carCenter)
        {
            Vector3 doorPoint = transform.position;
            Vector3 inward = carCenter - doorPoint; inward.y = 0f;
            inward = inward.sqrMagnitude > 0.001f ? inward.normalized : Vector3.zero;
            // Arabanın yönüne (sürüş yönüne) dönük oturur: kapıya yan döner.
            Vector3 along = Vector3.Cross(Vector3.up, inward);
            yield return TurnTo(Quaternion.LookRotation(along).eulerAngles.y);
            Play(ProceduralSounds.DoorOpen, doorPoint, 0.6f);
            yield return new WaitForSeconds(0.3f);
            yield return Slide(doorPoint, doorPoint + inward * 0.45f + Vector3.down * 0.55f, 0.9f);
            SetVisible(false);
            Play(ProceduralSounds.DoorClose, doorPoint, 0.9f);
            yield return new WaitForSeconds(0.3f);
        }

        IEnumerator Slide(Vector3 from, Vector3 to, float seconds)
        {
            CurrentSpeed = 0.4f; // DanielPose hafif adım atsın
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / seconds);
                transform.position = Vector3.Lerp(from, to, k);
                yield return null;
            }
            transform.position = to;
            CurrentSpeed = 0f;
        }

        static void Play(AudioClip clip, Vector3 at, float volume)
        {
            if (clip != null) AudioSource.PlayClipAtPoint(clip, at, volume);
        }
    }
}
