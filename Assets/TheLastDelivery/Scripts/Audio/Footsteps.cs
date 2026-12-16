using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Ayak sesleri. Yürüyen her karaktere (Ethan, Daniel) konabilir. Ayağın altındaki zemine bakar:
    /// tahta, halı, beton/asfalt veya çim. Ne kadar yol alındığına göre adım atar; koşarken daha sık, eğilince daha sessiz.
    /// </summary>
    public class Footsteps : MonoBehaviour
    {
        [Range(0f, 1.5f)] public float volume = 0.28f;
        public float pitch = 1f;
        [Tooltip("Bir adımın uzunluğu (metre).")]
        public float stride = 0.7f;
        [Tooltip("Ses 3 boyutlu mu (Daniel için açık: uzaktan duyulur).")]
        public bool spatial;

        AudioSource source;
        CharacterController controller;
        FirstPersonController fpc;
        Vector3 lastPos;
        float travelled;

        void Start()
        {
            controller = GetComponent<CharacterController>();
            fpc = GetComponent<FirstPersonController>();
            var go = new GameObject("FootstepAudio");
            go.transform.SetParent(transform, false);
            source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = spatial ? 1f : 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 1.5f;
            source.maxDistance = 22f;
            lastPos = transform.position;
        }

        void Update()
        {
            Vector3 delta = transform.position - lastPos;
            lastPos = transform.position;
            delta.y = 0f;
            float dist = delta.magnitude;
            if (dist > 1.5f) return; // ışınlanma (teleport)

            if (controller != null && !controller.isGrounded) return;
            var daniel = GetComponent<DanielNPC>();
            if (daniel != null && !daniel.Visible) return;

            travelled += dist;
            float step = stride;
            if (fpc != null && fpc.IsSprinting) step = stride * 1.25f;
            if (travelled < step) return;
            travelled = 0f;

            string kind = Surface();
            var clip = ProceduralSounds.Step(kind);
            if (clip == null) return;
            float v = volume;
            if (fpc != null && fpc.IsCrouching) v *= 0.35f;
            if (fpc != null && fpc.IsSprinting) v *= 1.15f;
            source.pitch = pitch * Random.Range(0.92f, 1.08f);
            source.PlayOneShot(clip, v * Random.Range(0.85f, 1f));
        }

        string Surface()
        {
            Vector3 origin = transform.position + Vector3.up * 0.4f;
            if (!Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 1.2f, ~0, QueryTriggerInteraction.Ignore))
                return "concrete";
            var renderer = hit.collider.GetComponent<Renderer>();
            string name = renderer != null && renderer.sharedMaterial != null ? renderer.sharedMaterial.name : hit.collider.name;
            name = name.ToLowerInvariant();
            if (name.Contains("grass") || name.Contains("leaves")) return "grass";
            if (name.Contains("carpet") || name.Contains("rug") || name.Contains("fabric")) return "carpet";
            if (name.Contains("concrete") || name.Contains("asphalt") || name.Contains("road") || name.Contains("tile") || name.Contains("brick")) return "concrete";
            return "wood";
        }
    }
}
