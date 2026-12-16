using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Kapının kolunun altındaki kilitte takılı duran anahtar (görsel). Kapı R ile kilitlenince anahtar 90 derece döner.
    /// </summary>
    public class DoorLock : MonoBehaviour
    {
        public Door door;
        [Tooltip("Dönen anahtar.")]
        public Transform knob;

        Quaternion knobOpen;
        bool captured;

        void Capture()
        {
            if (captured || knob == null) return;
            captured = true;
            knobOpen = knob.localRotation;
        }

        void Start() => Capture();

        void Update()
        {
            if (knob == null || door == null) return;
            Capture();
            Quaternion target = door.locked ? knobOpen * Quaternion.Euler(0f, 0f, 90f) : knobOpen;
            knob.localRotation = Quaternion.Slerp(knob.localRotation, target, 1f - Mathf.Exp(-Time.deltaTime * 18f));
        }
    }
}
