using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Pencereden geçme gibi "tırmanma" noktaları. Oyuncu E'ye basınca iki hedef noktadan
    /// kendisine uzak olanına taşınır. Örnek: banyo penceresinden garaj çatısına çıkış.
    /// Bu bileşenin olduğu nesnede ışının çarpabileceği bir collider (trigger olabilir) bulunmalı.
    /// </summary>
    public class ClimbThrough : MonoBehaviour, IInteractable
    {
        public Transform sideA;
        public Transform sideB;
        public string prompt = "Climb through";
        public AudioClip climbSound;

        public string Prompt => prompt;

        public void Interact(Interactor interactor)
        {
            if (sideA == null || sideB == null) return;

            Transform player = interactor.transform;
            float distA = (player.position - sideA.position).sqrMagnitude;
            float distB = (player.position - sideB.position).sqrMagnitude;
            Transform target = distA > distB ? sideA : sideB;

            var controller = player.GetComponent<CharacterController>();
            if (controller != null) controller.enabled = false;
            player.SetPositionAndRotation(target.position, Quaternion.Euler(0f, target.eulerAngles.y, 0f));
            if (controller != null) controller.enabled = true;

            if (climbSound != null) AudioSource.PlayClipAtPoint(climbSound, target.position);
        }
    }
}
