using System.Collections;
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

        bool busy;
        public string Prompt => busy || GameState.InteractionBlocked ? null : prompt;

        public void Interact(Interactor interactor)
        {
            if (sideA == null || sideB == null || busy) return;

            Transform player = interactor.transform;
            float distA = (player.position - sideA.position).sqrMagnitude;
            float distB = (player.position - sideB.position).sqrMagnitude;
            Transform target = distA > distB ? sideA : sideB;
            Transform from = target == sideA ? sideB : sideA;
            var fpc = player.GetComponent<FirstPersonController>();
            if (fpc != null && fpc.cameraPivot != null) StartCoroutine(Climb(fpc, from, target));
            else Teleport(player, target);
        }

        /// <summary>
        /// Görünür tırmanma: eller pencere pervazına uzanır, kamera eğilip pervazın üstünden geçer
        /// (bacak atma sallantısıyla), diğer tarafta doğrulur.
        /// </summary>
        IEnumerator Climb(FirstPersonController player, Transform from, Transform target)
        {
            busy = true;
            GameState.Busy = true;
            player.cinematic = true;
            Transform pivot = player.cameraPivot;
            Vector3 localPos = pivot.localPosition;
            Quaternion localRot = pivot.localRotation;
            Vector3 eyeOffset = Vector3.up * localPos.y;

            Vector3 sill = transform.position;
            Vector3 across = target.position - from.position; across.y = 0f;
            Quaternion facing = Quaternion.LookRotation(across.sqrMagnitude > 0.001f ? across.normalized : transform.forward);
            Vector3 p0 = pivot.position; Quaternion r0 = pivot.rotation;
            Vector3 before = sill - facing * Vector3.forward * 0.45f; before.y = sill.y + 0.25f;
            Vector3 over = sill + Vector3.up * 0.35f;
            Vector3 after = target.position + eyeOffset * 0.6f;
            Vector3 end = target.position + eyeOffset;

            FirstPersonHands.Reach(sill + Vector3.up * 0.05f - facing * Vector3.forward * 0.1f, 0f, 0.7f);
            yield return Move(pivot, p0, r0, before, facing * Quaternion.Euler(25f, 0f, 0f), 0.5f);
            if (climbSound != null) AudioSource.PlayClipAtPoint(climbSound, sill);
            else { var c = ProceduralSounds.Load("hide_closet"); if (c != null) AudioSource.PlayClipAtPoint(c, sill, 0.6f); }
            yield return Move(pivot, before, facing * Quaternion.Euler(25f, 0f, 0f), over, facing * Quaternion.Euler(35f, 0f, -8f), 0.55f);
            yield return Move(pivot, over, facing * Quaternion.Euler(35f, 0f, -8f), after, facing * Quaternion.Euler(10f, 0f, 4f), 0.5f);
            yield return Move(pivot, after, facing * Quaternion.Euler(10f, 0f, 4f), end, Quaternion.Euler(0f, target.eulerAngles.y, 0f), 0.4f);

            Teleport(player.transform, target);
            pivot.localPosition = localPos;
            pivot.localRotation = Quaternion.identity;
            player.cinematic = false;
            GameState.Busy = false;
            busy = false;
        }

        static IEnumerator Move(Transform pivot, Vector3 p0, Quaternion r0, Vector3 p1, Quaternion r1, float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / seconds);
                pivot.SetPositionAndRotation(Vector3.Lerp(p0, p1, k), Quaternion.Slerp(r0, r1, k));
                yield return null;
            }
            pivot.SetPositionAndRotation(p1, r1);
        }

        void Teleport(Transform player, Transform target)
        {
            var fpc = player.GetComponent<FirstPersonController>();
            if (fpc != null) { fpc.TeleportTo(target.position, target.eulerAngles.y); return; }
            var controller = player.GetComponent<CharacterController>();
            if (controller != null) controller.enabled = false;
            player.SetPositionAndRotation(target.position, Quaternion.Euler(0f, target.eulerAngles.y, 0f));
            if (controller != null) controller.enabled = true;
        }
    }
}
