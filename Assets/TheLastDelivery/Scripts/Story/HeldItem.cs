using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Elde taşınan eşya (örn. çöp poşeti): oyun başlayınca oyuncu kamerasına bağlanır ve ekranın sağ altında görünür.
    /// Görünüp görünmemesini Chore ayarlar.
    /// </summary>
    public class HeldItem : MonoBehaviour
    {
        public Vector3 offset = new Vector3(0.32f, -0.42f, 0.55f);
        public Vector3 euler = new Vector3(0f, -20f, 0f);

        void Start()
        {
            var player = FindAnyObjectByType<FirstPersonController>();
            if (player == null || player.cameraPivot == null) return;
            transform.SetParent(player.cameraPivot, false);
            transform.localPosition = offset;
            transform.localRotation = Quaternion.Euler(euler);
            foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
            this.player = player;
        }

        FirstPersonController player;
        float phase, swing;

        void LateUpdate()
        {
            // Yürürken elde sallanır, dururken hafifçe sakinleşir.
            if (player == null || transform.parent != player.cameraPivot) return;
            float moving = player.IsMoving ? 1f : 0f;
            phase += Time.deltaTime * (player.IsSprinting ? 11f : 7f) * moving;
            swing = Mathf.Lerp(swing, moving, 1f - Mathf.Exp(-6f * Time.deltaTime));
            transform.localPosition = offset + new Vector3(Mathf.Sin(phase) * 0.025f, -Mathf.Abs(Mathf.Cos(phase)) * 0.03f, 0f) * swing;
            transform.localRotation = Quaternion.Euler(euler) * Quaternion.Euler(Mathf.Sin(phase) * 6f * swing, 0f, Mathf.Sin(phase * 0.5f) * 8f * swing);
        }
    }
}
