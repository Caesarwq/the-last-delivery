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

        public event System.Action<PickupItem> PickedUp;

        public string Prompt => prompt;

        public void Interact(Interactor interactor)
        {
            PickedUp?.Invoke(this);
            Destroy(gameObject);
        }
    }
}
