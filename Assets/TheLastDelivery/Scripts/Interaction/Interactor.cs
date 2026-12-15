using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Kameranın baktığı yöne kısa bir ışın gönderir. Bir IInteractable'a bakılıyorsa ekranda ipucu gösterir
    /// ve E tuşuna basılınca onu kullanır. Ekranın ortasına küçük bir nokta (nişangâh) çizer.
    /// </summary>
    public class Interactor : MonoBehaviour
    {
        public Camera cam;
        [Tooltip("Etkileşim mesafesi (metre).")]
        public float range = 2f;
        public LayerMask mask = ~0;

        public IInteractable Current { get; private set; }

        GUIStyle promptStyle;

        void Update()
        {
            Current = null;
            if (cam == null || GameState.InteractionBlocked) return;

            Transform t = cam.transform;
            if (Physics.Raycast(t.position, t.forward, out RaycastHit hit, range, mask, QueryTriggerInteraction.Collide))
            {
                Current = hit.collider.GetComponentInParent<IInteractable>();
                // İpucu metni boşsa (örneğin şu an yapılacak bir iş yoksa) etkileşim yok.
                if (Current != null && string.IsNullOrEmpty(Current.Prompt)) Current = null;
            }

            if (Current != null && GameInput.InteractPressed())
            {
                Current.Interact(this);
            }
        }

        void OnGUI()
        {
            if (Cursor.lockState != CursorLockMode.Locked || GameState.InteractionBlocked) return;

            float cx = Screen.width * 0.5f;
            float cy = Screen.height * 0.5f;

            GUI.color = Current != null ? Color.white : new Color(1f, 1f, 1f, 0.35f);
            GUI.DrawTexture(new Rect(cx - 2f, cy - 2f, 4f, 4f), Texture2D.whiteTexture);
            GUI.color = Color.white;

            if (Current == null) return;

            if (promptStyle == null)
            {
                promptStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.UpperCenter,
                    fontSize = Mathf.Max(12, Mathf.RoundToInt(Screen.height / 36f))
                };
            }
            GUI.Label(new Rect(cx - 200f, cy + 18f, 400f, 60f), "[E] " + Current.Prompt, promptStyle);
        }
    }
}
