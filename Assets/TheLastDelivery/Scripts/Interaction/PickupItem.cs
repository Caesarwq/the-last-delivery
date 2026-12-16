using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// E ile alınıp yok olan basit eşya (yemek poşeti, anahtar, not...).
    /// Alındığında PickedUp olayı tetiklenir; hikâye kodları buna abone olur.
    /// </summary>
    public class PickupItem : MonoBehaviour, IInteractable
    {
        public string prompt = "Take";
        public string itemId = "item";
        [Tooltip("Kapalıysa eşya alınınca yok olmaz (örn. yemek paketi elde taşınır); sadece bu bileşen kalkar.")]
        public bool destroyOnPickup = true;

        public event System.Action<PickupItem> PickedUp;

        public string Prompt => prompt;

        public void Interact(Interactor interactor)
        {
            PickedUp?.Invoke(this);
            if (destroyOnPickup) Destroy(gameObject);
            else Destroy(this);
        }
    }
}
