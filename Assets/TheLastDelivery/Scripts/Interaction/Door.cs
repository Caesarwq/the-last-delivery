using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Menteşe etrafında dönen kapı. Bu bileşen menteşe noktasındaki boş nesneye konur,
    /// kapı paneli (görünen küp) onun çocuğudur.
    /// </summary>
    public class Door : MonoBehaviour, IInteractable
    {
        [Tooltip("Açılma açısı (derece). Ters yöne açmak için eksi değer ver.")]
        public float openAngle = -95f;
        [Tooltip("Saniyede ne kadar hızlı açılır.")]
        public float speed = 1.6f;
        public bool locked = false;
        public bool startOpen = false;

        [Header("Sesler (isteğe bağlı)")]
        public AudioClip openSound;
        public AudioClip closeSound;
        public AudioClip lockedSound;

        public bool IsOpen { get; private set; }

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

        void Play(AudioClip clip)
        {
            if (audioSource != null && clip != null) audioSource.PlayOneShot(clip);
        }
    }
}
