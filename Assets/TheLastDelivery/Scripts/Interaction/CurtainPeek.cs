using System.Collections;
using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Kapalı perde. E ile perdeyi hafifçe aralayıp dışarı bakılır; E veya Q ile perde bırakılır.
    /// Bakarken kamera perdenin hemen arkasındadır, kumaşın kenarları görüşü daraltır; kafa biraz döner.
    /// R ile perde tamamen açılır / kapanır (açıkken pencereden normal bakılır).
    /// </summary>
    public class CurtainPeek : MonoBehaviour, IInteractable, ISecondaryInteractable
    {
        [Tooltip("Tam açıkken perde parçaları aralama yolunun kaç katı kayar.")]
        public float openMultiplier = 2.6f;
        public bool IsOpen { get; private set; }
        Vector3[] closedPositions;
        float openAmount;

        public string prompt = "Peek through the curtains";
        public Transform view;
        [Tooltip("Aralanacak perde parçaları.")]
        public Transform[] panels = new Transform[0];
        [Tooltip("Her parçanın açılınca kayacağı yol (dünya yönünde, metre).")]
        public Vector3[] slide = new Vector3[0];
        public float yawLimit = 35f;
        public float pitchLimit = 20f;

        bool busy;

        /// <summary>Sahnedeki bütün perdeler (görevler ve Daniel'in fark etmesi için).</summary>
        public static readonly System.Collections.Generic.List<CurtainPeek> All = new System.Collections.Generic.List<CurtainPeek>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => All.Clear();

        void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        void OnDisable() => All.Remove(this);

        /// <summary>Evin ön cephesinde (sokağa bakan) pencere mi.</summary>
        public bool FacesStreet => transform.position.z < 0.8f;

        /// <summary>Perdeyi animasyonsuz açar/kapatır (gece başında hazırlık için).</summary>
        public void SetOpenInstant(bool open)
        {
            CaptureClosed();
            IsOpen = open;
            openAmount = open ? openMultiplier : 0f;
            SetPanels(closedPositions, openAmount);
        }

        /// <summary>Rüzgâr: 0'dan büyükken perde parçaları dalgalanır (pencere açıkken).</summary>
        [System.NonSerialized] public float flutter;
        float flutterSeed = -1f;

        /// <summary>Perdeyi animasyonla açar/kapatır (hikâye için).</summary>
        public void SetOpen(bool open)
        {
            if (busy || IsOpen == open) return;
            StartCoroutine(Toggle());
        }

        void Update()
        {
            if (flutter <= 0f || busy || closedPositions == null) return;
            if (flutterSeed < 0f) flutterSeed = Random.value * 100f;
            float n = Mathf.PerlinNoise(Time.time * 2.6f, flutterSeed) - 0.35f;
            float gust = Mathf.Sin(Time.time * 7.3f) * 0.08f;
            SetPanels(closedPositions, Mathf.Max(0f, openAmount + (n * 1.4f + gust) * flutter));
        }

        public string Prompt => busy || IsOpen || GameState.InteractionBlocked ? null : prompt;

        public string SecondaryPrompt(Interactor interactor) =>
            busy || GameState.InteractionBlocked ? null : IsOpen ? "Close the curtains" : "Open the curtains";

        public void SecondaryInteract(Interactor interactor)
        {
            if (busy || GameState.InteractionBlocked) return;
            if (panels.Length > 0 && panels[0] != null) FirstPersonHands.Reach(panels[0].position + Vector3.up * 0.1f, 0f, 0.45f);
            StartCoroutine(Toggle());
        }

        void CaptureClosed()
        {
            if (closedPositions != null) return;
            closedPositions = new Vector3[panels.Length];
            for (int i = 0; i < panels.Length; i++) closedPositions[i] = panels[i].position;
        }

        IEnumerator Toggle()
        {
            CaptureClosed();
            busy = true;
            IsOpen = !IsOpen;
            var clip = ProceduralSounds.Load("hide_closet");
            if (clip != null) AudioSource.PlayClipAtPoint(clip, transform.position, 0.35f);
            float from = openAmount, to = IsOpen ? openMultiplier : 0f;
            for (float t = 0f; t < 0.7f; t += Time.deltaTime)
            {
                openAmount = Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / 0.7f));
                SetPanels(closedPositions, openAmount);
                yield return null;
            }
            openAmount = to;
            SetPanels(closedPositions, openAmount);
            busy = false;
        }

        public void Interact(Interactor interactor)
        {
            var player = interactor.GetComponent<FirstPersonController>();
            if (player == null || player.cameraPivot == null || view == null || busy) return;
            StartCoroutine(Peek(player));
        }

        IEnumerator Peek(FirstPersonController player)
        {
            busy = true;
            GameState.Peeking = true;
            player.cinematic = true;
            Transform pivot = player.cameraPivot;
            Vector3 localPos = pivot.localPosition;
            Quaternion localRot = pivot.localRotation;

            CaptureClosed();
            var closed = closedPositions;
            if (panels.Length > 0 && panels[0] != null) FirstPersonHands.Reach(panels[0].position + Vector3.up * 0.1f, 0f, 0.5f);

            Vector3 p0 = pivot.position;
            Quaternion r0 = pivot.rotation;
            for (float t = 0f; t < 0.6f; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / 0.6f);
                pivot.SetPositionAndRotation(Vector3.Lerp(p0, view.position, k), Quaternion.Slerp(r0, view.rotation, k));
                SetPanels(closed, k);
                yield return null;
            }
            SetPanels(closed, 1f);

            float yaw = 0f, pitch = 0f;
            yield return null;
            while (!(GameInput.InteractPressed() || GameInput.BackPressed()))
            {
                if (Cursor.lockState == CursorLockMode.Locked)
                {
                    Vector2 look = GameInput.Look() * player.mouseSensitivity;
                    yaw = Mathf.Clamp(yaw + look.x, -yawLimit, yawLimit);
                    pitch = Mathf.Clamp(pitch - look.y, -pitchLimit, pitchLimit);
                }
                pivot.SetPositionAndRotation(view.position, view.rotation * Quaternion.Euler(pitch, yaw, 0f));
                yield return null;
            }

            Vector3 endPos = player.transform.TransformPoint(localPos);
            Quaternion endRot = player.transform.rotation * localRot;
            Vector3 fromPos = pivot.position;
            Quaternion fromRot = pivot.rotation;
            for (float t = 0f; t < 0.5f; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / 0.5f);
                pivot.SetPositionAndRotation(Vector3.Lerp(fromPos, endPos, k), Quaternion.Slerp(fromRot, endRot, k));
                SetPanels(closed, 1f - k);
                yield return null;
            }
            SetPanels(closed, 0f);
            pivot.localPosition = localPos;
            pivot.localRotation = localRot;

            player.cinematic = false;
            GameState.Peeking = false;
            busy = false;
        }

        void SetPanels(Vector3[] closed, float amount)
        {
            for (int i = 0; i < panels.Length; i++)
            {
                Vector3 offset = i < slide.Length ? slide[i] : Vector3.zero;
                panels[i].position = closed[i] + offset * amount;
            }
        }
    }
}
