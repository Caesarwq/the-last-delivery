using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Ethan'ın birinci şahıs hareketi: yürüme, koşma (sınırlı nefes), eğilme, fare ile bakış ve kafa sallanması.
    /// Oyuncu nesnesinin pozisyonu ayak hizasındadır; kamera "cameraPivot" altındadır.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class FirstPersonController : MonoBehaviour
    {
        [Header("Referanslar")]
        [Tooltip("Oyuncu kamerası (veya kameranın bağlı olduğu boş nesne).")]
        public Transform cameraPivot;

        [Header("Hareket (metre/saniye)")]
        public float walkSpeed = 2.2f;
        public float sprintSpeed = 4.2f;
        public float crouchSpeed = 1.1f;
        public float gravity = -15f;

        [Header("Bakış")]
        public float mouseSensitivity = 2f;
        public float maxPitch = 85f;

        [Header("Eğilme")]
        public float standHeight = 1.7f;
        public float crouchHeight = 1.0f;
        public float crouchTransitionSpeed = 8f;
        [Tooltip("Kameranın kafa üstünden ne kadar aşağıda duracağı.")]
        public float eyeOffset = 0.1f;

        [Header("Kafa sallanması")]
        public float bobFrequency = 1.8f;
        public float bobAmplitude = 0.035f;

        [Header("Nefes (koşma süresi)")]
        public float maxStamina = 4f;
        public float staminaRecoveryPerSecond = 0.8f;
        [Tooltip("Nefes bittikten sonra tekrar koşabilmek için gereken en az nefes.")]
        public float staminaToSprintAgain = 1.5f;

        [Header("Durum")]
        public bool canMove = true;
        public bool canLook = true;
        [Tooltip("Açıkken kamerayı başka bir script yönetir (ev işi yaparken kamera masaya bakar). Oyuncu hareket edemez.")]
        public bool cinematic;

        public bool IsSprinting { get; private set; }
        public bool IsCrouching { get; private set; }
        public bool IsMoving { get; private set; }
        public float Stamina { get; private set; }

        CharacterController controller;
        float pitch;
        float verticalVelocity;
        float currentHeight;
        float bobTimer;
        bool exhausted;

        void Awake()
        {
            controller = GetComponent<CharacterController>();
            currentHeight = standHeight;
            Stamina = maxStamina;
            ApplyHeight();
        }

        void Start()
        {
            SetCursorLocked(true);
        }

        void Update()
        {
            HandleCursor();
            if (cinematic) return;
            if (canLook && Cursor.lockState == CursorLockMode.Locked) Look();
            Move();
            UpdateHeight();
            HeadBob();
        }

        void HandleCursor()
        {
            if (GameInput.PausePressed()) SetCursorLocked(false);
            else if (Cursor.lockState != CursorLockMode.Locked && GameInput.ClickPressed()) SetCursorLocked(true);
        }

        /// <summary>Oyuncuyu bir noktaya ışınlar ve verilen yöne döndürür (bakış düz).</summary>
        public void TeleportTo(Vector3 position, float yaw)
        {
            bool had = controller != null && controller.enabled;
            if (controller != null) controller.enabled = false;
            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            pitch = 0f;
            verticalVelocity = 0f;
            if (cameraPivot != null) cameraPivot.localRotation = Quaternion.identity;
            if (controller != null) controller.enabled = had;
            Physics.SyncTransforms();
        }

        public static void SetCursorLocked(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        void Look()
        {
            Vector2 look = GameInput.Look() * mouseSensitivity;
            transform.Rotate(0f, look.x, 0f);
            pitch = Mathf.Clamp(pitch - look.y, -maxPitch, maxPitch);
            if (cameraPivot != null) cameraPivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        }

        void Move()
        {
            float dt = Time.deltaTime;
            Vector2 input = canMove ? GameInput.Move() : Vector2.zero;

            // Eğilme tuşu bırakılsa bile, kafanın üstünde engel varsa eğik kalır.
            IsCrouching = (canMove && GameInput.CrouchHeld()) || (IsCrouching && !CanStandUp());

            bool wantsSprint = canMove && GameInput.SprintHeld() && input.y > 0.1f && !IsCrouching;
            if (exhausted && Stamina >= staminaToSprintAgain) exhausted = false;
            IsSprinting = wantsSprint && !exhausted && Stamina > 0f;

            if (IsSprinting)
            {
                Stamina = Mathf.Max(0f, Stamina - dt);
                if (Stamina <= 0f) exhausted = true;
            }
            else
            {
                Stamina = Mathf.Min(maxStamina, Stamina + staminaRecoveryPerSecond * dt);
            }

            float speed = IsCrouching ? crouchSpeed : IsSprinting ? sprintSpeed : walkSpeed;
            Vector3 move = (transform.right * input.x + transform.forward * input.y) * speed;
            IsMoving = input.sqrMagnitude > 0.01f;

            if (controller.isGrounded && verticalVelocity < 0f) verticalVelocity = -2f;
            verticalVelocity += gravity * dt;
            move.y = verticalVelocity;

            controller.Move(move * dt);
        }

        bool CanStandUp()
        {
            Vector3 origin = transform.position + Vector3.up * (currentHeight - 0.05f);
            float distance = standHeight - currentHeight + 0.1f;
            return !Physics.SphereCast(origin, controller.radius * 0.9f, Vector3.up, out _, distance, ~0, QueryTriggerInteraction.Ignore);
        }

        void UpdateHeight()
        {
            float target = IsCrouching ? crouchHeight : standHeight;
            if (Mathf.Abs(currentHeight - target) < 0.001f) return;
            currentHeight = Mathf.MoveTowards(currentHeight, target, crouchTransitionSpeed * Time.deltaTime);
            ApplyHeight();
        }

        void ApplyHeight()
        {
            controller.height = currentHeight;
            controller.center = new Vector3(0f, currentHeight * 0.5f, 0f);
        }

        void HeadBob()
        {
            if (cameraPivot == null) return;

            Vector3 horizontalVelocity = controller.velocity;
            horizontalVelocity.y = 0f;
            float speed = horizontalVelocity.magnitude;

            float bobY = 0f;
            float bobX = 0f;
            if (controller.isGrounded && speed > 0.1f)
            {
                bobTimer += Time.deltaTime * bobFrequency * (speed / walkSpeed);
                bobY = Mathf.Sin(bobTimer * Mathf.PI * 2f) * bobAmplitude;
                bobX = Mathf.Cos(bobTimer * Mathf.PI) * bobAmplitude * 0.5f;
            }
            else
            {
                bobTimer = 0f;
            }

            Vector3 targetPos = new Vector3(bobX, currentHeight - eyeOffset + bobY, 0f);
            cameraPivot.localPosition = Vector3.Lerp(cameraPivot.localPosition, targetPos, 1f - Mathf.Exp(-20f * Time.deltaTime));
        }
    }
}
