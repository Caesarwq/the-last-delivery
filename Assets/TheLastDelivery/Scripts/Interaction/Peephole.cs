using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Kapı deliği. Oyuncu E'ye basınca kamera kapının dış tarafındaki bakış noktasına geçer,
    /// geniş açılı (balık gözü) ve kenarları kararmış bir görüntü verir. Fareyle biraz etrafa bakılabilir.
    /// E, Q veya sağ tık ile çıkılır.
    /// </summary>
    public class Peephole : MonoBehaviour, IInteractable
    {
        [Tooltip("Kapının dış yüzünde, sokağa bakan nokta.")]
        public Transform viewPoint;
        public float fieldOfView = 115f;
        public float maxYaw = 30f;
        public float maxPitch = 20f;

        public string Prompt => "Look through peephole";

        public bool IsActive { get; private set; }

        Interactor activeInteractor;
        FirstPersonController controller;
        Camera cam;
        Transform cameraParent;
        Vector3 cameraLocalPosition;
        Quaternion cameraLocalRotation;
        float cameraFov;
        PS2Display display;
        float vignetteBefore;
        Flashlight flashlight;
        bool flashlightWasOn;
        int enterFrame;
        int exitFrame = -1;
        float yaw, pitch;

        public void Interact(Interactor interactor)
        {
            // Çıkışta basılan E aynı karede tekrar girmesin.
            if (IsActive || Time.frameCount == exitFrame || viewPoint == null || interactor.cam == null) return;

            activeInteractor = interactor;
            cam = interactor.cam;
            controller = interactor.GetComponent<FirstPersonController>();

            cameraParent = cam.transform.parent;
            cameraLocalPosition = cam.transform.localPosition;
            cameraLocalRotation = cam.transform.localRotation;
            cameraFov = cam.fieldOfView;

            if (controller != null) controller.enabled = false;
            interactor.enabled = false;

            flashlight = cam.GetComponentInChildren<Flashlight>();
            flashlightWasOn = flashlight != null && flashlight.IsOn;
            if (flashlight != null) flashlight.SetOn(false, playSound: false);

            cam.transform.SetParent(viewPoint, false);
            cam.transform.localPosition = Vector3.zero;
            cam.transform.localRotation = Quaternion.identity;
            cam.fieldOfView = fieldOfView;

            display = cam.GetComponent<PS2Display>();
            if (display != null)
            {
                vignetteBefore = display.pixelHeight;
                display.peephole = 1f;
                display.pixelHeight = Mathf.RoundToInt(display.pixelHeight * 0.8f); // mercekten bakınca daha kaba
            }

            yaw = pitch = 0f;
            enterFrame = Time.frameCount;
            IsActive = true;
            GameState.Peeking = true;
        }

        void Update()
        {
            if (!IsActive || Time.frameCount == enterFrame) return;

            Vector2 look = GameInput.Look();
            yaw = Mathf.Clamp(yaw + look.x, -maxYaw, maxYaw);
            pitch = Mathf.Clamp(pitch - look.y, -maxPitch, maxPitch);
            cam.transform.localRotation = Quaternion.Euler(pitch, yaw, 0f);

            if (GameInput.InteractPressed() || GameInput.BackPressed()) Exit();
        }

        public void Exit()
        {
            if (!IsActive) return;

            cam.transform.SetParent(cameraParent, false);
            cam.transform.localPosition = cameraLocalPosition;
            cam.transform.localRotation = cameraLocalRotation;
            cam.fieldOfView = cameraFov;
            if (display != null)
            {
                display.peephole = 0f;
                display.pixelHeight = Mathf.RoundToInt(vignetteBefore);
            }
            if (flashlight != null && flashlightWasOn) flashlight.SetOn(true, playSound: false);

            if (controller != null) controller.enabled = true;
            if (activeInteractor != null) activeInteractor.enabled = true;

            IsActive = false;
            exitFrame = Time.frameCount;
            GameState.Peeking = false;
        }

        void OnDisable() => Exit();
    }
}
