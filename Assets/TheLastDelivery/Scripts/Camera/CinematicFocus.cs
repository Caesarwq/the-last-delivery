using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Kamera vurguları:
    /// - Punch: bir olay olunca kamera bir an hedefe döner ve yakınlaşır, sonra geri bırakır.
    /// - Hold: hedefe kilitlenir ve yakın kalır (örn. kapıda Daniel'le konuşurken), Release ile bırakır.
    /// - Perdeden ya da kapı deliğinden bakarken bir FocusPoint görüş alanına girince otomatik Punch.
    /// Kendini kurar; sahneye eklemek gerekmez. Diğer scriptler kamerayı Update'te ayarlar, bu LateUpdate'te üstüne yazar.
    /// </summary>
    public class CinematicFocus : MonoBehaviour
    {
        static CinematicFocus instance;

        [Tooltip("Perdeden/kapı deliğinden bakarken hedefin bakış yönüne en fazla kaç derece uzakta olunca yakınlaşsın.")]
        public float peekAngle = 22f;

        Camera cam;
        Vector3 targetPoint;
        Transform target;
        Vector3 targetOffset;
        float weight, wanted, fovFactor = 1f, fovSmoothed = 1f, speed = 6f;
        // Kameranın taşınacağı nokta (örn. kapı aralığı: açık kapı kanadı araya girmesin). null = yerinde kalır.
        Vector3? viewPoint;
        Vector3 baseLocalPos;
        bool snapTarget;
        float baseFov, lastSetFov = -1f;
        Quaternion baseLocal, lastSetLocal;
        Transform lastParent;
        bool hasLast;
        bool holding;
        Coroutine punch;
        bool wasPeeking;
        readonly HashSet<FocusPoint> shownThisPeek = new HashSet<FocusPoint>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => instance = null;

        static CinematicFocus Instance
        {
            get
            {
                if (instance == null) instance = new GameObject("CinematicFocus").AddComponent<CinematicFocus>();
                return instance;
            }
        }

        public static bool Busy => instance != null && (instance.holding || instance.weight > 0.01f);

        /// <summary>Bir an hedefe dönüp yakınlaşır: inSeconds'ta yaklaşır, holdSeconds bekler, geri çekilir.</summary>
        public static void Punch(Transform target, Vector3 offset, float zoom = 0.45f, float holdSeconds = 1.1f)
        {
            var f = Instance;
            if (f.holding) return;
            if (f.punch != null) f.StopCoroutine(f.punch);
            f.punch = f.StartCoroutine(f.PunchRoutine(target, offset, zoom, holdSeconds));
        }

        public static void Punch(FocusPoint point, float holdSeconds = 1.1f) => Punch(point.transform, point.offset, point.zoom, holdSeconds);

        /// <summary>Hedefe kilitlenir. zoom: görüş açısı oranı (0.45 = sert yakınlaşma, 0.75 = hafif).</summary>
        public static void Hold(Transform target, Vector3 offset, float zoom, float speed = 9f)
        {
            var f = Instance;
            if (f.punch != null) { f.StopCoroutine(f.punch); f.punch = null; }
            f.holding = true;
            f.SetTarget(target, offset);
            f.fovFactor = zoom;
            if (f.weight <= 0.01f) f.fovSmoothed = zoom; // ilk yakınlaşma sert, sonraki değişimler yumuşak
            f.wanted = 1f;
            f.speed = speed;
        }

        /// <summary>Kilitliyken hedefi veya yakınlığı değiştirir (örn. Daniel'in yüzünden uzattığı poşete).</summary>
        public static void Retarget(Transform target, Vector3 offset, float zoom)
        {
            if (instance == null || !instance.holding) return;
            instance.SetTarget(target, offset);
            instance.fovFactor = zoom;
        }

        public static void Release(float speed = 3f)
        {
            if (instance == null) return;
            instance.holding = false;
            instance.wanted = 0f;
            instance.speed = speed;
        }

        void SetTarget(Transform t, Vector3 offset)
        {
            target = t;
            targetOffset = offset;
            // Odak yokken hedef hemen alınır; odak sürerken yeni hedefe yumuşakça kayar.
            if (weight <= 0.01f) snapTarget = true;
        }

        /// <summary>Odak sürerken kamerayı bu dünya noktasına taşır (Release ile geri döner). null = taşıma.</summary>
        public static void SetViewPoint(Vector3? point)
        {
            Instance.viewPoint = point;
        }

        IEnumerator PunchRoutine(Transform t, Vector3 offset, float zoom, float holdSeconds)
        {
            SetTarget(t, offset);
            fovFactor = fovSmoothed = zoom;
            speed = 7f;
            wanted = 1f;
            yield return new WaitForSeconds(0.35f + holdSeconds);
            speed = 2.5f;
            wanted = 0f;
            punch = null;
        }

        void LateUpdate()
        {
            cam = Camera.main;
            if (cam == null) return;

            AutoPeekFocus();

            weight = Mathf.MoveTowards(weight, wanted, speed * Time.deltaTime);
            if (target != null)
            {
                Vector3 goal = target.position + targetOffset;
                // Hedef değişince (yüzden poşete) bakış yumuşakça kayar.
                targetPoint = snapTarget ? goal : Vector3.Lerp(targetPoint, goal, 1f - Mathf.Exp(-3.5f * Time.deltaTime));
                snapTarget = false;
            }
            fovSmoothed = Mathf.Lerp(fovSmoothed, fovFactor, 1f - Mathf.Exp(-4f * Time.deltaTime));

            // Başka bir script görüş açısını değiştirdiyse (kapı deliğine girip çıkmak gibi) yeni temel odur.
            if (lastSetFov < 0f || !Mathf.Approximately(cam.fieldOfView, lastSetFov)) baseFov = cam.fieldOfView;

            // Kameranın kendi dönüşü: başka script bu karede ayarladıysa (kapı deliği, perde) o temel olur;
            // kimse ayarlamadıysa (oyuncu kamerası) bizim önceki karede yazdığımızı geri alıp temele döneriz.
            var t = cam.transform;
            if (!hasLast || t.parent != lastParent || Quaternion.Angle(t.localRotation, lastSetLocal) > 0.01f)
            {
                baseLocal = t.localRotation;
                baseLocalPos = t.localPosition;
            }
            else
            {
                t.localRotation = baseLocal;
                t.localPosition = baseLocalPos;
            }

            if (weight <= 0.0001f)
            {
                if (lastSetFov >= 0f) cam.fieldOfView = baseFov;
                lastSetFov = -1f;
                hasLast = false;
                viewPoint = null;
                return;
            }

            float w = Mathf.SmoothStep(0f, 1f, weight);
            if (viewPoint.HasValue) t.position = Vector3.Lerp(t.position, viewPoint.Value, w);
            Vector3 dir = targetPoint - cam.transform.position;
            if (dir.sqrMagnitude > 0.01f)
                cam.transform.rotation = Quaternion.Slerp(cam.transform.rotation, Quaternion.LookRotation(dir), w);
            cam.fieldOfView = Mathf.Lerp(baseFov, baseFov * fovSmoothed, w);
            lastSetFov = cam.fieldOfView;
            lastSetLocal = t.localRotation;
            lastParent = t.parent;
            hasLast = true;
        }

        /// <summary>Perdeden/kapı deliğinden bakarken önemli bir şey görüş alanına girince bir kez yakınlaş.</summary>
        void AutoPeekFocus()
        {
            if (!GameState.Peeking)
            {
                if (wasPeeking) shownThisPeek.Clear();
                wasPeeking = false;
                return;
            }
            wasPeeking = true;
            if (holding || punch != null) return;

            Vector3 eye = cam.transform.position;
            foreach (var point in FocusPoint.All)
            {
                if (point == null || shownThisPeek.Contains(point) || !point.Available) continue;
                Vector3 to = point.Point - eye;
                if (to.magnitude < 2f || to.magnitude > 45f) continue;
                if (Vector3.Angle(cam.transform.forward, to) > peekAngle) continue;
                shownThisPeek.Add(point);
                Punch(point);
                AudioDirector.Spike(0.6f, 6f);
                break;
            }
        }
    }
}
