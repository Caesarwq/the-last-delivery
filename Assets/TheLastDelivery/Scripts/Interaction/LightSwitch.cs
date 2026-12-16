using System.Collections.Generic;
using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Duvardaki ışık düğmesi: E ile bağlı lambaları açar/kapatır.
    /// Düğmeler oyun başında kodla yerleştirilir (LightSwitch.SpawnAll): her odanın kapısının yanındaki duvara
    /// ışın atılır, düğme duvarın yüzeyine konur. Sahneyi yeniden kurmak gerekmez.
    /// </summary>
    public class LightSwitch : MonoBehaviour, IInteractable
    {
        public string roomName = "";
        public Light[] lights = new Light[0];
        [SerializeField] Transform toggle;

        public bool IsOn
        {
            get
            {
                foreach (var l in lights) if (l != null && l.enabled) return true;
                return false;
            }
        }

        public string Prompt
        {
            get
            {
                if (GameState.InteractionBlocked) return null;
                string room = string.IsNullOrEmpty(roomName) ? "" : " (" + roomName + ")";
                return (IsOn ? "Turn off the lights" : "Turn on the lights") + room;
            }
        }

        public void Interact(Interactor interactor)
        {
            FirstPersonHands.Reach(transform.position, 0f, 0.12f);
            Set(!IsOn);
        }

        public void Set(bool on)
        {
            foreach (var l in lights) if (l != null) l.enabled = on;
            var src = GetComponent<AudioSource>();
            if (src != null) src.PlayOneShot(ProceduralSounds.Click, 0.8f);
            UpdateToggle();
        }

        void UpdateToggle()
        {
            if (toggle != null) toggle.localRotation = Quaternion.Euler(IsOn ? -18f : 18f, 0f, 0f);
        }

        void Update() => UpdateToggle(); // başka bir şey (elektrik kesintisi) lambaları değiştirirse düğme de döner

        // ---------------------------------------------------------------- Yerleştirme

        struct Spec
        {
            public string room; public string[] lights; public Vector3 origin; public Vector3 dir; public bool exact;
            public Spec(string room, Vector3 origin, Vector3 dir, params string[] lights) { this.room = room; this.origin = origin; this.dir = dir; this.lights = lights; exact = false; }
            /// <summary>Tam yer: ışının değdiği noktaya konur, boş yer aranmaz.</summary>
            public static Spec At(string room, Vector3 origin, Vector3 dir, params string[] lights) => new Spec(room, origin, dir, lights) { exact = true };
        }

        const float F1 = 3.0f;
        const float H = 1.2f; // düğme yüksekliği (zeminden)

        // Sadece odaların tavan ışıkları (Mert: masa lambası, lambader gibi küçük ışıklara düğme yok). Yerlerini Mert değiştirecek.
        // Mert'in kuralı (2026-12-16): kapılı odalarda düğme odanın içinde, kapı kolu tarafındaki duvarda (kasadan ~20 cm ötede);
        // koridorlarda koridorun başladığı duvarda; banyonun düğmesi dışarıda, koridorda. Kapısız odalarda (salon, yemek odası) eski arama.
        // Kapı menteşeleri builder'dan: kanat menteşeden +z yönüne 0.9 m uzanır, kol öbür uçtadır.
        static readonly Spec[] Specs =
        {
            Spec.At("Hallway", new Vector3(0.67f, H, 0.6f), Vector3.back, "Light_Hall"),                   // ön kapının kol tarafı
            new Spec("Living room", new Vector3(-1.4f, H, 0.5f), Vector3.right, "Light_Living"),
            new Spec("Dining room", new Vector3(1.7f, H, 0.45f), Vector3.left, "Light_Dining"),
            Spec.At("Kitchen", new Vector3(1.7f, H, 8.32f), Vector3.left, "Light_Kitchen"),                 // mutfak kapısı (z 7.2-8.1)
            Spec.At("Back hallway", new Vector3(0.9f, H, 6.25f), Vector3.right, "Light_BackHall"),          // arka koridorun başı
            Spec.At("Laundry", new Vector3(-2.5f, H, 9.32f), Vector3.right, "Light_Laundry"),               // çamaşır odası kapısı (z 8.2-9.1)
            Spec.At("Garage", new Vector3(6.3f, H, 9.52f), Vector3.left, "Light_Garage"),                   // garaj kapısı (z 8.4-9.3)
            Spec.At("Basement", new Vector3(-0.7f, H, 9.75f), Vector3.left, "Light_Basement"),              // bodrum kapısının yanı, koridorda
            Spec.At("Upstairs hallway (front)", new Vector3(1.0f, F1 + H, 5.38f), Vector3.right, "Light_Hall_F1_A"), // merdivenin tepesi
            Spec.At("Upstairs hallway (back)", new Vector3(1.0f, F1 + H, 5.52f), Vector3.right, "Light_Hall_F1_B"),
            Spec.At("Your room", new Vector3(1.7f, F1 + H, 4.12f), Vector3.left, "Light_Ethan"),            // Ethan'ın kapısı (z 3.0-3.9)
            Spec.At("Bathroom", new Vector3(1.0f, F1 + H, 7.02f), Vector3.right, "Light_Bath"),             // dışarıda, koridorda
            Spec.At("Guest room", new Vector3(1.7f, F1 + H, 9.32f), Vector3.left, "Light_Guest"),           // misafir kapısı (z 8.2-9.1)
            Spec.At("Bedroom", new Vector3(-1.3f, F1 + H, 7.62f), Vector3.right, "Light_Master"),           // ebeveyn kapısı (z 6.5-7.4)
        };

        /// <summary>Sahneye önceden kaydedilmiş düğmeler: tam yeri belli olanlar kurala göre yerine taşınır.</summary>
        static void Relocate()
        {
            Physics.SyncTransforms();
            foreach (var sw in FindObjectsByType<LightSwitch>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                foreach (var spec in Specs)
                {
                    if (!spec.exact || spec.room != sw.roomName) continue;
                    if (!WallHit(spec, sw.transform, out var point, out var normal)) break;
                    sw.transform.SetPositionAndRotation(point + normal * 0.006f, Quaternion.LookRotation(normal));
                    break;
                }
        }

        static bool WallHit(Spec spec, Transform ignore, out Vector3 point, out Vector3 normal)
        {
            point = normal = Vector3.zero;
            var hits = Physics.RaycastAll(spec.origin, spec.dir, 1.6f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            foreach (var h in hits)
            {
                if (ignore != null && h.collider.transform.IsChildOf(ignore)) continue;
                if (h.collider.GetComponentInParent<LightSwitch>() != null) continue;
                if (h.distance < best) { best = h.distance; point = h.point; normal = h.normal; }
            }
            return best < float.MaxValue;
        }

        static Material plateMat, toggleMat;

        /// <summary>Sahnede düğme yoksa hepsini yerleştirir.</summary>
        public static void SpawnAll()
        {
            // Sahnede elle yerleştirilmiş düğmeler varsa (Unity menüsünden konup taşınmış) onlara dokunulmaz.
            if (FindAnyObjectByType<LightSwitch>(FindObjectsInactive.Include) != null) { Relocate(); return; }
            Physics.SyncTransforms();
            taken.Clear();
            var root = new GameObject("LightSwitches").transform;
            var byName = new Dictionary<string, Light>();
            foreach (var l in FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (!byName.ContainsKey(l.name)) byName[l.name] = l;

            int placed = 0;
            foreach (var spec in Specs)
            {
                var list = new List<Light>();
                foreach (var n in spec.lights) if (byName.TryGetValue(n, out var l)) list.Add(l);
                if (list.Count == 0) continue;
                Vector3 point, normal;
                if (spec.exact && WallHit(spec, null, out point, out normal))
                {
                    Spawn(root, spec.room, list.ToArray(), point, normal);
                    taken.Add(new Bounds(point, Vector3.one * 0.3f));
                    placed++;
                    continue;
                }
                // Duvarı bul: kısa ışın, sadece katı (tetikleyici olmayan) yüzeyler.
                if (!FindFreeSpot(spec, out point, out normal))
                {
                    // Boş yer yoksa yine de ilk duvara konur (Unity'de elle taşınabilir).
                    if (!Physics.Raycast(spec.origin, spec.dir, out var any, 3f, ~0, QueryTriggerInteraction.Ignore))
                    {
                        Debug.LogWarning("The Last Delivery: '" + spec.room + "' için duvar bulunamadı, düğme konmadı.");
                        continue;
                    }
                    Debug.LogWarning("The Last Delivery: '" + spec.room + "' düğmesi için boş yer bulunamadı; elle taşıman gerekebilir.");
                    point = any.point; normal = any.normal;
                }
                Spawn(root, spec.room, list.ToArray(), point, normal);
                placed++;
            }
            Debug.Log("The Last Delivery: " + placed + " ışık düğmesi yerleştirildi.");
        }

        static readonly List<Bounds> taken = new List<Bounds>();

        /// <summary>
        /// Duvar boyunca (sağa-sola 1.4 m'ye kadar, üç yükseklikte) dener; düğmenin çevresinde başka eşya, kapı kasası,
        /// kapı, lamba ya da başka düğme olmayan ve arkasında düz duvar devam eden ilk yeri seçer.
        /// </summary>
        static bool FindFreeSpot(Spec spec, out Vector3 point, out Vector3 normal)
        {
            point = normal = Vector3.zero;
            if (!Physics.Raycast(spec.origin, spec.dir, out var first, 1.6f, ~0, QueryTriggerInteraction.Ignore)) return false;
            if (Vector3.Dot(first.normal, -spec.dir) < 0.7f) return false;
            Vector3 n = first.normal;
            Vector3 tangent = Vector3.Cross(Vector3.up, n).normalized;
            float[] offsets = { 0f, 0.15f, -0.15f, 0.3f, -0.3f, 0.45f, -0.45f, 0.6f, -0.6f, 0.8f, -0.8f, 1.0f, -1.0f, 1.2f, -1.2f, 1.4f, -1.4f };
            float[] heights = { 0f, 0.1f, -0.1f };
            var renderers = FindObjectsByType<Renderer>(FindObjectsSortMode.None);
            foreach (float h in heights)
                foreach (float o in offsets)
                {
                    Vector3 origin = spec.origin + tangent * o + Vector3.up * h;
                    if (!Physics.Raycast(origin, spec.dir, out var hit, 1.6f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    // Aynı duvar düzlemi olmalı (kapı boşluğu ya da öne çıkan eşya değil).
                    if (Vector3.Dot(hit.normal, n) < 0.98f || Mathf.Abs(hit.distance - first.distance) > 0.04f) continue;
                    // Düğmenin çevresi (biraz pay bırakarak) ve düğmenin 40 cm önü boş olmalı.
                    var area = new Bounds(hit.point + n * 0.2f, Vector3.zero);
                    area.Encapsulate(hit.point + tangent * 0.12f + Vector3.up * 0.15f + n * 0.01f);
                    area.Encapsulate(hit.point - tangent * 0.12f - Vector3.up * 0.15f + n * 0.4f);
                    area.Encapsulate(hit.point + tangent * 0.12f - Vector3.up * 0.15f);
                    area.Encapsulate(hit.point - tangent * 0.12f + Vector3.up * 0.15f);
                    if (Blocked(area, hit, renderers)) continue;
                    // Kapı kanadı açılınca süpürdüğü alan: yakında kapı varsa 0.95 m'den yakına koyma.
                    bool nearDoor = false;
                    foreach (var d in FindObjectsByType<Door>(FindObjectsSortMode.None))
                    {
                        Vector3 dp = d.transform.position; dp.y = hit.point.y;
                        if (Mathf.Abs(d.transform.position.y - (hit.point.y - 1.2f)) < 1.5f && Vector3.Distance(dp, hit.point) < 0.95f) { nearDoor = true; break; }
                    }
                    if (nearDoor) continue;
                    point = hit.point;
                    normal = n;
                    var mine = new Bounds(hit.point, Vector3.one * 0.3f);
                    taken.Add(mine);
                    return true;
                }
            return false;
        }

        static bool Blocked(Bounds area, RaycastHit wallHit, Renderer[] renderers)
        {
            foreach (var b in taken) if (b.Intersects(area)) return true;
            var wallRenderer = wallHit.collider.GetComponent<Renderer>();
            foreach (var r in renderers)
            {
                if (r == null || !r.enabled || r == wallRenderer) continue;
                if (r is ParticleSystemRenderer || r.GetComponentInParent<LightSwitch>() != null) continue;
                var b = r.bounds;
                Vector3 sz = b.size;
                int big = (sz.x > 1.5f ? 1 : 0) + (sz.y > 1.5f ? 1 : 0) + (sz.z > 1.5f ? 1 : 0);
                if (big >= 2) continue; // duvar, zemin, tavan gibi büyük yüzeyler
                if (b.Intersects(area)) return true;
            }
            foreach (var c in Physics.OverlapBox(area.center, area.extents, Quaternion.identity, ~0, QueryTriggerInteraction.Collide))
            {
                if (c == wallHit.collider || c.GetComponentInParent<LightSwitch>() != null) continue;
                Vector3 sz = c.bounds.size;
                int big = (sz.x > 1.5f ? 1 : 0) + (sz.y > 1.5f ? 1 : 0) + (sz.z > 1.5f ? 1 : 0);
                if (big >= 2) continue;
                if (c.GetComponent<Door>() != null || c.GetComponentInParent<Door>() != null) return true;
                if (c.isTrigger && c.GetComponentInParent<IInteractable>() != null) return true; // başka bir etkileşim alanı (perde, saklanma yeri)
                if (!c.isTrigger) return true;
            }
            return false;
        }

        static void Kill(Object o)
        {
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

        static Material Mat(Color c)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            var m = new Material(shader);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            m.color = c;
            return m;
        }

        static void Spawn(Transform root, string room, Light[] lights, Vector3 point, Vector3 normal)
        {
            if (plateMat == null) plateMat = Mat(new Color(0.88f, 0.87f, 0.82f));
            if (toggleMat == null) toggleMat = Mat(new Color(0.95f, 0.94f, 0.9f));
            var go = new GameObject("LightSwitch_" + room.Replace(" ", ""));
            go.transform.SetParent(root, false);
            go.transform.SetPositionAndRotation(point + normal * 0.006f, Quaternion.LookRotation(normal));

            var plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Kill(plate.GetComponent<Collider>());
            plate.transform.SetParent(go.transform, false);
            plate.transform.localScale = new Vector3(0.075f, 0.115f, 0.01f);
            plate.GetComponent<Renderer>().sharedMaterial = plateMat;

            var pivot = new GameObject("Toggle").transform;
            pivot.SetParent(go.transform, false);
            pivot.localPosition = new Vector3(0f, 0f, 0.006f);
            var nub = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Kill(nub.GetComponent<Collider>());
            nub.transform.SetParent(pivot, false);
            nub.transform.localPosition = new Vector3(0f, 0f, 0.008f);
            nub.transform.localScale = new Vector3(0.018f, 0.04f, 0.016f);
            nub.GetComponent<Renderer>().sharedMaterial = toggleMat;

            // Bakması kolay olsun diye tetikleyici kutu düğmeden biraz büyük.
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(0.22f, 0.26f, 0.12f);
            box.center = new Vector3(0f, 0f, 0.05f);

            var audio = go.AddComponent<AudioSource>();
            audio.spatialBlend = 1f;
            audio.playOnAwake = false;
            audio.minDistance = 0.5f;
            audio.maxDistance = 8f;

            var sw = go.AddComponent<LightSwitch>();
            sw.roomName = room;
            sw.lights = lights;
            sw.toggle = pivot;
            sw.UpdateToggle();
        }
    }
}
