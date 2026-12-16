using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Menteşe etrafında dönen kapı. Bu bileşen menteşe noktasındaki boş nesneye konur,
    /// kapı paneli (görünen küp) onun çocuğudur.
    /// </summary>
    public class Door : MonoBehaviour, IInteractable, ISecondaryInteractable
    {
        [Tooltip("Açılma açısı (derece). Ters yöne açmak için eksi değer ver.")]
        public float openAngle = -95f;
        [Tooltip("Saniyede ne kadar hızlı açılır.")]
        public float speed = 1.6f;
        public bool locked = false;
        public bool startOpen = false;

        [Header("Kilit (R tuşu)")]
        [Tooltip("Oyuncu bu kapıyı R ile kilitleyip açabilir mi? (Bodrum gibi anahtarlı kapılarda kapalı.)")]
        public bool lockable = false;
        [Tooltip("Kilidin olduğu taraf (kapıdan o tarafa dünya yönü), ör. ön kapı için evin içi. Kilit sadece o taraftan çevrilir. Sıfırsa her iki taraftan.")]
        public Vector3 lockSide = Vector3.zero;
        [Tooltip("Kilit sesi (boşsa hazır ses).")]
        public AudioClip lockSound;

        [Header("Sesler (isteğe bağlı)")]
        public AudioClip openSound;
        public AudioClip closeSound;
        public AudioClip lockedSound;

        public bool IsOpen { get; private set; }
        /// <summary>0 = kapalı, 1 = tam açık (animasyon sırasında arada).</summary>
        public float Progress => progress;

        public string Prompt => locked ? "Locked" : IsOpen ? "Close" : "Open";

        Quaternion closedRotation;
        Quaternion openRotation;
        float progress;
        AudioSource audioSource;

        void Awake()
        {
            closedRotation = transform.localRotation;
            openRotation = closedRotation * Quaternion.Euler(0f, openAngle, 0f);
            audioSource = GetComponent<AudioSource>();
            IsOpen = startOpen;
            progress = startOpen ? 1f : 0f;
            transform.localRotation = startOpen ? openRotation : closedRotation;
        }

        public void Interact(Interactor interactor)
        {
            if (locked)
            {
                Play(lockedSound != null ? lockedSound : ProceduralSounds.Locked);
                return;
            }
            SetOpen(!IsOpen);
        }

        public void SetOpen(bool open)
        {
            if (open == IsOpen) return;
            IsOpen = open;
            if (open) Play(openSound != null ? openSound : ProceduralSounds.DoorOpen);
            else Play(closeSound != null ? closeSound : ProceduralSounds.DoorClose);
        }

        void Update()
        {
            float target = IsOpen ? 1f : 0f;
            if (Mathf.Approximately(progress, target)) return;
            progress = Mathf.MoveTowards(progress, target, speed * Time.deltaTime);
            transform.localRotation = Quaternion.Slerp(closedRotation, openRotation, Mathf.SmoothStep(0f, 1f, progress));
        }

        // ---------------------------------------------------------------- Kilit

        public string SecondaryPrompt(Interactor interactor)
        {
            if (!lockable || IsOpen || progress > 0.01f) return null;
            if (!OnLockSide(interactor.transform.position)) return null;
            return locked ? "Unlock" : "Lock";
        }

        public void SecondaryInteract(Interactor interactor)
        {
            if (SecondaryPrompt(interactor) == null) return;
            // El kapı kolunun altındaki kilide uzanıp çevirir.
            DoorLock lockVisual = null;
            foreach (var dl in FindObjectsByType<DoorLock>(FindObjectsSortMode.None)) if (dl.door == this) { lockVisual = dl; break; }
            Vector3 at = lockVisual != null ? lockVisual.transform.position : interactor.cam != null ? interactor.cam.transform.position + interactor.cam.transform.forward * 0.6f : transform.position;
            FirstPersonHands.Reach(at, locked ? 80f : -80f, 0.3f);
            SetLocked(!locked);
        }

        bool OnLockSide(Vector3 position)
        {
            if (lockSide == Vector3.zero) return true;
            Vector3 toPlayer = position - transform.position;
            toPlayer.y = 0f;
            return Vector3.Dot(toPlayer, lockSide) > 0f;
        }

        public void SetLocked(bool value)
        {
            if (locked == value) return;
            locked = value;
            AudioClip clip = lockSound != null ? lockSound : ProceduralSounds.Load(value ? "lock" : "unlock");
            Play(clip != null ? clip : ProceduralSounds.Locked);
        }

        void Play(AudioClip clip)
        {
            if (audioSource != null && clip != null) audioSource.PlayOneShot(clip);
        }
    }
}
