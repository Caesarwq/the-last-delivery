using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Daniel'in elindeki paket elin kemiğini takip eder.
    /// Box (pizza kutusu): avucun üstünde düz durur. Bag (kese kâğıdı): elin altında sarkar, hafif sallanır.
    /// </summary>
    [DefaultExecutionOrder(200)] // DanielPose kemikleri ayarladıktan sonra
    public class CarryFollow : MonoBehaviour
    {
        public enum Style { Box, Bag }
        public Transform hand;
        [Tooltip("İki elle taşınan kutuda ikinci el (kutu iki elin ortasında durur).")] public Transform hand2;
        public Transform owner;
        public Style style = Style.Bag;
        public float halfHeight = 0.15f;

        Vector3 lastHand;
        float swing;

        void LateUpdate()
        {
            if (hand == null || owner == null) return;
            Vector3 h = hand2 != null && style == Style.Box ? (hand.position + hand2.position) * 0.5f : hand.position;
            Quaternion yaw = Quaternion.Euler(0f, owner.eulerAngles.y, 0f);
            if (style == Style.Box)
            {
                // Kutu avuçta, Daniel'in önüne doğru düz.
                transform.SetPositionAndRotation(h + owner.forward * 0.12f + Vector3.up * (halfHeight + 0.01f), yaw);
            }
            else
            {
                // Poşet sapından sarkar; yürürken hafifçe sallanır.
                Vector3 vel = (h - lastHand) / Mathf.Max(Time.deltaTime, 0.0001f);
                swing = Mathf.Lerp(swing, Mathf.Clamp(Vector3.Dot(vel, owner.forward) * 6f, -14f, 14f), 1f - Mathf.Exp(-5f * Time.deltaTime));
                Quaternion rot = yaw * Quaternion.Euler(-swing, 0f, 0f);
                transform.SetPositionAndRotation(h + rot * (Vector3.down * (halfHeight + 0.04f)), rot);
            }
            lastHand = h;
        }
    }
}
