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
    }
}
