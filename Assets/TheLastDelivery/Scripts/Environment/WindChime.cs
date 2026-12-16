using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Verandada, ön kapının solunda, veranda lambasının yanında asılı küçük metal rüzgâr çanı (her gece).
    /// Rüzgârda sallanır ve arada yumuşakça çalar (3D ses). Kapı açıkken ya da Ethan verandaya / ön pencerelere yakınken
    /// iyi duyulur; evin içinde derinlerde çok kısık kalır. Ring() ile istenen anda daha yüksek çaldırılır
    /// (kapı sahneleri, NightDirector.RingPorchChime). Oyun başında kodla kurulur, sahneyi yeniden kurmak gerekmez.
    /// </summary>
    public class WindChime : MonoBehaviour
    {
        static WindChime instance;
        Transform pivot;
        Transform[] tubes;
        AudioSource source;
        Door frontDoor;
        float nextChime, swayKick, loudUntil;
        static Material metal, dark;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => instance = null;

        /// <summary>Çanı çaldırır. strength 1 = normal, 1.3+ = belirgin, yüksek.</summary>
        /// <summary>
        /// Çanı çaldırır. throughHouse: evin her yerinden net duyulsun (örn. telefondaki çanla aynı anda alt katta çalması).
        /// </summary>
        public static void Ring(float strength = 1f, bool throughHouse = false)
        {
            if (instance == null) return;
            if (throughHouse) instance.loudUntil = Time.time + 5f;
            instance.swayKick = Mathf.Max(instance.swayKick, strength);
            var clip = ProceduralSounds.Load(strength > 1.15f ? "chime_loud" : "chime_" + Random.Range(1, 5));
            if (clip != null) instance.source.PlayOneShot(clip, Mathf.Clamp(strength, 0.3f, 1.6f));
            instance.nextChime = Time.time + Random.Range(5f, 10f);
        }

        public static void Ensure(Vector3 hangPoint, Door door)
        {
            if (instance != null) return;
            var go = new GameObject("WindChime");
            go.transform.position = hangPoint;
            instance = go.AddComponent<WindChime>();
            instance.frontDoor = door;
            instance.Build();
        }

        static Material Mat(Color c, float smooth)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            var m = new Material(shader);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            m.color = c;
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0.8f);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            return m;
        }

        Transform Piece(Transform parent, PrimitiveType type, Vector3 pos, Vector3 scale, Material m)
        {
            var g = GameObject.CreatePrimitive(type);
            Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localScale = scale;
            g.GetComponent<Renderer>().sharedMaterial = m;
            return g.transform;
        }

        void Build()
        {
            if (metal == null) metal = Mat(new Color(0.62f, 0.63f, 0.6f), 0.7f);
            if (dark == null) dark = Mat(new Color(0.12f, 0.11f, 0.1f), 0.3f);
            // Duvardan çıkan küçük kanca (duvar z = 0, dışarısı -z).
            Piece(transform, PrimitiveType.Cube, new Vector3(0f, 0.02f, 0.22f), new Vector3(0.015f, 0.015f, 0.44f), dark);
            pivot = new GameObject("ChimePivot").transform;
            pivot.SetParent(transform, false);
            Piece(pivot, PrimitiveType.Cube, new Vector3(0f, -0.08f, 0f), new Vector3(0.004f, 0.16f, 0.004f), dark);      // ip
            Piece(pivot, PrimitiveType.Cylinder, new Vector3(0f, -0.17f, 0f), new Vector3(0.13f, 0.008f, 0.13f), dark);   // üst disk
            float[] lengths = { 0.32f, 0.28f, 0.25f, 0.22f, 0.19f };
            tubes = new Transform[lengths.Length];
            for (int i = 0; i < lengths.Length; i++)
            {
                float a = i / (float)lengths.Length * Mathf.PI * 2f;
                var hang = new GameObject("Tube" + i).transform;
                hang.SetParent(pivot, false);
                hang.localPosition = new Vector3(Mathf.Cos(a) * 0.05f, -0.18f, Mathf.Sin(a) * 0.05f);
                Piece(hang, PrimitiveType.Cylinder, new Vector3(0f, -0.03f - lengths[i] * 0.5f, 0f), new Vector3(0.014f, lengths[i] * 0.5f, 0.014f), metal);
                tubes[i] = hang;
            }
            Piece(pivot, PrimitiveType.Cylinder, new Vector3(0f, -0.33f, 0f), new Vector3(0.045f, 0.004f, 0.045f), dark);  // tokmak
            Piece(pivot, PrimitiveType.Cube, new Vector3(0f, -0.48f, 0f), new Vector3(0.05f, 0.09f, 0.003f), dark);        // rüzgâr yaprağı

            source = gameObject.AddComponent<AudioSource>();
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Logarithmic;
            source.minDistance = 1.2f;
            source.maxDistance = 16f;
            source.playOnAwake = false;
            nextChime = Time.time + Random.Range(3f, 8f);
        }

        void Update()
        {
            float wind = 0.6f + 0.4f * Mathf.PerlinNoise(Time.time * 0.25f, 3.1f);
            swayKick = Mathf.MoveTowards(swayKick, 0f, Time.deltaTime * 0.35f);
            float a = (3f + swayKick * 9f) * wind;
            float t = Time.time;
            pivot.localRotation = Quaternion.Euler(Mathf.Sin(t * 1.3f) * a, 0f, Mathf.Sin(t * 0.9f + 0.7f) * a * 0.8f);
            for (int i = 0; i < tubes.Length; i++)
                tubes[i].localRotation = Quaternion.Euler(Mathf.Sin(t * (2.1f + i * 0.37f) + i) * a * 0.6f, 0f, Mathf.Cos(t * (1.7f + i * 0.29f)) * a * 0.6f);

            // Duvarlar sesi kesmediği için: içerideysek ve kapı kapalıysa sesi kıs (ön tarafta biraz daha duyulur).
            var cam = Camera.main;
            float vol = 1f;
            if (cam != null)
            {
                Vector3 p = cam.transform.position;
                bool inside = p.x > -6f && p.x < 6f && p.z > 0.05f && p.z < 11f && p.y > -3f && p.y < 6f;
                bool doorOpen = frontDoor != null && frontDoor.IsOpen;
                if (inside && !doorOpen) vol = p.z < 2.5f ? 0.4f : 0.12f;
            }
            bool loud = Time.time < loudUntil;
            if (loud) vol = Mathf.Max(vol, 0.9f);
            source.spatialBlend = loud ? 0.55f : 1f;
            source.volume = vol;

            if (Time.time >= nextChime)
            {
                var clip = ProceduralSounds.Load("chime_" + Random.Range(1, 5));
                if (clip != null) source.PlayOneShot(clip, Random.Range(0.25f, 0.5f) * wind);
                nextChime = Time.time + Random.Range(6f, 16f);
            }
        }
    }
}
