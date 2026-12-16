using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Saklanma yeri: yatağın altı veya dolap. E ile girilir (kısa kararmalı ara sahne), E veya Q ile çıkılır.
    /// İçerideyken kamera saklanılan yerdedir ve sadece oradan görülebilecek kadar etrafa bakılabilir:
    /// yatak altında yere yakın, üstü karanlık; dolapta kapağın aralıklarından.
    /// Saklanırken telefon kullanılabilir (Tab). Daniel'in yapay zekâsı ileride GameState.Hiding'e bakacak.
    /// </summary>
    public class HideSpot : MonoBehaviour, IInteractable, ISecondaryInteractable
    {
        public enum Kind { UnderBed, Closet }

        public Kind kind = Kind.UnderBed;
        public string prompt = "Hide under the bed";
        [Tooltip("Saklanınca kameranın duracağı yer ve baktığı yön.")]
        public Transform view;
        [Tooltip("Çıkınca oyuncunun duracağı yer ve baktığı yön.")]
        public Transform exitPoint;

        [Header("Görüş sınırı")]
        public float yawLimit = 50f;
        public float pitchUp = 10f;
        public float pitchDown = 8f;
        public float fieldOfView = 58f;

        [Header("İsteğe bağlı")]
        [Tooltip("Dolap kapağı: saklanırken kapanır.")]
        public Door door;
        [Tooltip("İçerideyken gizlenen parçalar (dolap kapağı, gardırop). Aralıklardan bakma görüntüsünü ekran kaplaması verir.")]
        public Renderer[] hideWhileInside = new Renderer[0];

        [Tooltip("Yataktaki 'Go to sleep' işi: E ile yapılır (saklanma R tuşunda).")]
        public Chore sleepChore;

        public bool Occupied { get; private set; }

        // Mert'in isteği: saklanma R tuşunda. E ise (sadece Ethan'ın yatağında) uyumak için.
        public string HidePrompt => GameState.Hiding || GameState.Busy ? null : prompt;

        public string Prompt => sleepChore == null || GameState.Hiding || GameState.Busy ? null : sleepChore.Prompt;

        public string SecondaryPrompt(Interactor interactor) => HidePrompt;

        public void SecondaryInteract(Interactor interactor)
        {
            var player = interactor.GetComponent<FirstPersonController>();
            if (player == null || player.cameraPivot == null || view == null || Occupied || string.IsNullOrEmpty(HidePrompt)) return;
            StartCoroutine(Hide(player));
        }

        // Yakındaki saklanma yerleri: ışın tam denk gelmese de (yatak gibi alçak eşyalar) bakılan yöndeki yer seçilir.
        static readonly List<HideSpot> all = new List<HideSpot>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => all.Clear();

        void OnEnable() { if (!all.Contains(this)) all.Add(this); }
        void OnDisable() => all.Remove(this);

        /// <summary>Oyuncunun yakınında olup baktığı yöndeki saklanma yeri (yoksa null).</summary>
        public static HideSpot FindLookedAt(Transform eye, float maxDistance, float maxAngle)
        {
            HideSpot best = null;
            float bestScore = float.MaxValue;
            foreach (var spot in all)
            {
                if (spot == null || (string.IsNullOrEmpty(spot.HidePrompt) && string.IsNullOrEmpty(spot.Prompt))) continue;
                var box = spot.GetComponent<Collider>();
                if (box == null) continue;
                Vector3 closest = box.ClosestPoint(eye.position);
                float distance = Vector3.Distance(eye.position, closest);
                if (distance > maxDistance) continue;
                float angle = Mathf.Min(Vector3.Angle(eye.forward, closest - eye.position),
                                        Vector3.Angle(eye.forward, box.bounds.center - eye.position));
                if (distance < 0.05f) angle = 0f;
                if (angle > maxAngle) continue;
                float score = angle + distance * 10f;
                if (score < bestScore) { bestScore = score; best = spot; }
            }
            return best;
        }

        public void Interact(Interactor interactor)
        {
            if (sleepChore != null && !string.IsNullOrEmpty(Prompt)) sleepChore.Interact(interactor);
        }

        IEnumerator Hide(FirstPersonController player)
        {
            Occupied = true;
            GameState.Hiding = true;
            GameState.HideSpot = this;
            player.cinematic = true;
            player.canMove = false;

            Transform pivot = player.cameraPivot;
            Vector3 localPos = pivot.localPosition;
            Quaternion localRot = pivot.localRotation;
            var cam = pivot.GetComponent<Camera>();
            float fov = cam != null ? cam.fieldOfView : 60f;
            var hud = FindAnyObjectByType<StoryHUD>();
            var sfx = gameObject.AddComponent<AudioSource>();
            sfx.spatialBlend = 0f;

            // Girişi görürüz (kararma yok): yatağın altına sırt üstü geri geri kayar / dolabın kapağını açıp içine girer, döner, kapatır.
            AudioClip enterClip = ProceduralSounds.Load(kind == Kind.UnderBed ? "hide_bed" : "hide_closet");
            Vector3 p0 = pivot.position; Quaternion r0 = pivot.rotation;
            if (kind == Kind.UnderBed)
            {
                // Yatağın kenarında yere uzanır (yüzü dışarı dönük), sonra altına kayar.
                Vector3 edge = view.position + view.forward * 0.75f + Vector3.up * 0.05f;
                FirstPersonHands.Reach(view.position + view.forward * 0.45f + Vector3.up * 0.3f, 0f, 0.5f);
                yield return Move(pivot, p0, r0, edge, view.rotation * Quaternion.Euler(-10f, 0f, 0f), 0.8f);
                if (enterClip != null) sfx.PlayOneShot(enterClip, 0.9f);
                if (cam != null) StartCoroutine(Fov(cam, fieldOfView, 0.7f));
                yield return Crawl(pivot, edge, view.position, view.rotation, 0.75f);
            }
            else
            {
                // Dolabın önüne gelir, kapağı açar, içine girer ve dönüp kapağı çeker.
                Vector3 front = view.position + view.forward * 0.85f;
                front.y = p0.y;
                Quaternion faceIn = Quaternion.LookRotation(-new Vector3(view.forward.x, 0f, view.forward.z));
                yield return Move(pivot, p0, r0, front, faceIn, 0.5f);
                if (door != null) { FirstPersonHands.Reach(door.transform.position + Vector3.up * 1.0f, 0f, 0.2f); door.SetOpen(true); }
                else sfx.PlayOneShot(ProceduralSounds.DoorOpen, 0.5f);
                if (enterClip != null) sfx.PlayOneShot(enterClip, 0.9f);
                yield return new WaitForSeconds(0.35f);
                yield return Move(pivot, front, faceIn, view.position, view.rotation, 0.8f);
                if (cam != null) StartCoroutine(Fov(cam, fieldOfView, 0.4f));
                FirstPersonHands.Reach(view.position + view.forward * 0.35f, 0f, 0.2f);
                if (door != null) door.SetOpen(false);
                else sfx.PlayOneShot(ProceduralSounds.DoorClose, 0.35f);
                yield return new WaitForSeconds(0.25f);
            }
            if (door != null && door.IsOpen) door.SetOpen(false);
            foreach (var r in hideWhileInside) if (r != null) r.enabled = false;
            if (cam != null) cam.fieldOfView = fieldOfView;
            pivot.SetPositionAndRotation(view.position, view.rotation);
            if (hud != null) hud.SetHideOverlay(kind == Kind.UnderBed ? 0 : 1);

            var breath = gameObject.AddComponent<AudioSource>();
            breath.clip = ProceduralSounds.Load("breathing");
            breath.loop = true;
            breath.volume = 0.22f;
            breath.spatialBlend = 0f;
            if (breath.clip != null) breath.Play();

            float yaw = 0f, pitch = 0f;
            yield return null;
            while (true)
            {
                if (!GameState.PhoneOpen)
                {
                    if (Cursor.lockState == CursorLockMode.Locked)
                    {
                        Vector2 look = GameInput.Look() * player.mouseSensitivity;
                        yaw = Mathf.Clamp(yaw + look.x, -yawLimit, yawLimit);
                        pitch = Mathf.Clamp(pitch - look.y, -pitchUp, pitchDown);
                    }
                    if (GameInput.LockPressed() || GameInput.BackPressed()) break;
                }
                // Saklanırken kafa sadece biraz döner; nefesle hafif oynar.
                float sway = Mathf.Sin(Time.time * 2.4f) * 0.004f;
                pivot.SetPositionAndRotation(view.position + Vector3.up * sway, view.rotation * Quaternion.Euler(pitch, yaw, 0f));
                yield return null;
            }

            // Çıkış da görünür: yatağın altından kayıp kalkar / dolabın kapağını itip çıkar.
            Destroy(breath);
            if (hud != null) hud.SetHideOverlay(-1);
            foreach (var r in hideWhileInside) if (r != null) r.enabled = true;
            if (enterClip != null) sfx.PlayOneShot(enterClip, 0.8f);
            Vector3 endPos = exitPoint != null ? exitPoint.position + Vector3.up * localPos.y : player.transform.TransformPoint(localPos);
            Quaternion endRot = exitPoint != null ? Quaternion.Euler(0f, exitPoint.eulerAngles.y, 0f) : player.transform.rotation * localRot;
            if (cam != null) StartCoroutine(Fov(cam, fov, 0.6f));
            if (kind == Kind.UnderBed)
            {
                Vector3 edge = view.position + view.forward * 0.75f + Vector3.up * 0.05f;
                FirstPersonHands.Reach(view.position + view.forward * 0.6f, 0f, 0.3f);
                yield return Crawl(pivot, view.position, edge, view.rotation, 0.7f);
                yield return Move(pivot, edge, view.rotation, endPos, endRot, 0.8f);
            }
            else
            {
                FirstPersonHands.Reach(view.position + view.forward * 0.35f, 0f, 0.15f);
                if (door != null) door.SetOpen(true); else sfx.PlayOneShot(ProceduralSounds.DoorOpen, 0.5f);
                yield return new WaitForSeconds(0.3f);
                yield return Move(pivot, view.position, view.rotation, endPos, endRot, 0.7f);
                if (door != null) door.SetOpen(false); else sfx.PlayOneShot(ProceduralSounds.DoorClose, 0.35f);
            }
            if (cam != null) cam.fieldOfView = fov;
            if (exitPoint != null)
            {
                var controller = player.GetComponent<CharacterController>();
                if (controller != null) controller.enabled = false;
                player.transform.SetPositionAndRotation(exitPoint.position, Quaternion.Euler(0f, exitPoint.eulerAngles.y, 0f));
                if (controller != null) controller.enabled = true;
            }
            pivot.localPosition = localPos;
            pivot.localRotation = localRot;
            Destroy(sfx, 2f);

            player.cinematic = false;
            player.canMove = true;
            GameState.Hiding = false;
            GameState.HideSpot = null;
            Occupied = false;
        }

        /// <summary>Yerde sürünerek kayma: küçük omuz sallantılarıyla.</summary>
        static IEnumerator Crawl(Transform pivot, Vector3 from, Vector3 to, Quaternion rot, float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / seconds);
                float wob = Mathf.Sin(t * 18f) * (1f - k);
                pivot.SetPositionAndRotation(Vector3.Lerp(from, to, k) + Vector3.up * Mathf.Abs(wob) * 0.012f, rot * Quaternion.Euler(0f, 0f, wob * 3f));
                yield return null;
            }
            pivot.SetPositionAndRotation(to, rot);
        }

        static IEnumerator Fov(Camera cam, float target, float seconds)
        {
            float from = cam.fieldOfView;
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                cam.fieldOfView = Mathf.Lerp(from, target, Mathf.SmoothStep(0f, 1f, t / seconds));
                yield return null;
            }
            cam.fieldOfView = target;
        }

        static IEnumerator Fade(StoryHUD hud, float target, float seconds)
        {
            if (hud != null) yield return hud.FadeTo(target, seconds);
            else yield return new WaitForSeconds(seconds);
        }

        static IEnumerator Move(Transform pivot, Vector3 p0, Quaternion r0, Vector3 p1, Quaternion r1, float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / seconds);
                pivot.SetPositionAndRotation(Vector3.Lerp(p0, p1, k), Quaternion.Slerp(r0, r1, k));
                yield return null;
            }
            pivot.SetPositionAndRotation(p1, r1);
        }
    }
}
