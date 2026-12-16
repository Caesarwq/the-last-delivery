using System.Collections;
using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Lavabodan bir bardak su içme (1. gecenin gece yarısı ara sahnesi), adım adım (Mert'in isteği):
    /// 1) üst dolabı aç (E), 2) bardağı al (E; bardak elde taşınır), 3) musluğun altında doldur (E; su yükselir),
    /// 4) iç (E; bardak ağza gelir, eğilir, kamera hafif yukarı bakar), bardak tezgâha bırakılır. Kodla kurulur.
    /// </summary>
    public class WaterSpot : MonoBehaviour, IInteractable
    {
        public bool Drank { get; private set; }
        bool busy;
        Transform glass, water, stream;
        Vector3 glassRest;
        static Material glassMat, waterMat;

        // 0 = dolap kapalı, 1 = dolap açık, 2 = bardak elde (boş), 3 = bardak dolu, 4 = içildi
        int stage;
        bool holding;
        Transform cabinetDoor;
        static readonly Vector3 HoldLocal = new Vector3(0.2f, -0.24f, 0.42f);

        public string Prompt => busy || GameState.InteractionBlocked ? null
            : stage == 2 ? "Fill the glass at the faucet"
            : stage == 3 ? "Drink the water" : null;

        public static WaterSpot Create(Vector3 at)
        {
            var go = new GameObject("WaterSpot");
            go.transform.position = at;
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(0.9f, 0.5f, 0.6f);
            var spot = go.AddComponent<WaterSpot>();
            spot.Build();
            return spot;
        }

        static Material Mat(Color c, bool transparent)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            var m = new Material(shader);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            m.color = c;
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.9f);
            if (transparent && m.HasProperty("_Surface"))
            {
                m.SetFloat("_Surface", 1f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                m.SetInt("_ZWrite", 0);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            }
            return m;
        }

        static Transform Cyl(Transform parent, Vector3 pos, Vector3 scale, Material m)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localScale = scale;
            var r = g.GetComponent<Renderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return g.transform;
        }

        void Build()
        {
            if (glassMat == null) glassMat = Mat(new Color(0.85f, 0.92f, 1f, 0.28f), true);
            if (waterMat == null) waterMat = Mat(new Color(0.55f, 0.75f, 0.95f, 0.55f), true);
            // Lavabonun sağındaki üst dolap (UpperCabinet_R, ön yüzü z = 10.545): sol kapağı menteşesinden açılır.
            var wood = Mat(new Color(0.16f, 0.11f, 0.08f), false);
            var dark = Mat(new Color(0.03f, 0.03f, 0.03f), false);
            var hinge = new GameObject("WaterCabinet_Hinge").transform;
            hinge.position = new Vector3(5.0f, 1.85f, 10.53f);
            var door = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(door.GetComponent<Collider>());
            door.transform.SetParent(hinge, false);
            door.transform.localPosition = new Vector3(0.22f, 0f, 0f);
            door.transform.localScale = new Vector3(0.44f, 0.66f, 0.02f);
            door.GetComponent<Renderer>().sharedMaterial = wood;
            var knob = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(knob.GetComponent<Collider>());
            knob.transform.SetParent(hinge, false);
            knob.transform.localPosition = new Vector3(0.4f, -0.22f, -0.02f);
            knob.transform.localScale = new Vector3(0.015f, 0.08f, 0.015f);
            knob.GetComponent<Renderer>().sharedMaterial = Mat(new Color(0.6f, 0.58f, 0.5f), false);
            cabinetDoor = hinge;
            // Dolabın içi: koyu arka yüz ve alt raf.
            var inside = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(inside.GetComponent<Collider>());
            inside.transform.position = new Vector3(5.22f, 1.85f, 10.542f);
            inside.transform.localScale = new Vector3(0.42f, 0.62f, 0.004f);
            inside.GetComponent<Renderer>().sharedMaterial = dark;
            var shelf = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(shelf.GetComponent<Collider>());
            shelf.transform.position = new Vector3(5.22f, 1.55f, 10.5f);
            shelf.transform.localScale = new Vector3(0.42f, 0.015f, 0.09f);
            shelf.GetComponent<Renderer>().sharedMaterial = wood;
            StepPoint.Create("Step_OpenCabinet", null, new Vector3(5.22f, 1.85f, 10.45f), new Vector3(0.5f, 0.7f, 0.2f),
                () => busy || stage != 0 ? null : "Open the cabinet", () => StartCoroutine(OpenCabinet()));

            // Bardak dolabın rafında (pivot: bardağın dibi); bitince tezgâha, lavabonun soluna bırakılır.
            glass = new GameObject("WaterGlass").transform;
            glassRest = transform.position + new Vector3(-0.38f, -0.1f, 0.05f);
            glass.position = new Vector3(5.22f, 1.558f, 10.5f);
            var grab = new GameObject("Step_TakeGlass");
            grab.transform.SetParent(glass, false);
            grab.transform.localPosition = new Vector3(0f, 0.06f, 0f);
            StepPoint.Attach(grab, new Vector3(0.14f, 0.16f, 0.14f), () => busy || stage != 1 ? null : "Take a glass", () => StartCoroutine(TakeGlass()));
            Cyl(glass, new Vector3(0f, 0.06f, 0f), new Vector3(0.07f, 0.06f, 0.07f), glassMat);
            water = Cyl(glass, new Vector3(0f, 0.005f, 0f), new Vector3(0.062f, 0.001f, 0.062f), waterMat);
            water.gameObject.SetActive(false);
            stream = Cyl(transform, Vector3.zero, new Vector3(0.012f, 0.1f, 0.012f), waterMat);
            stream.gameObject.SetActive(false);
        }

        void SetWater(float level)
        {
            water.gameObject.SetActive(level > 0.01f);
            float h = 0.11f * Mathf.Clamp01(level);
            water.localScale = new Vector3(0.062f, h * 0.5f, 0.062f);
            water.localPosition = new Vector3(0f, 0.006f + h * 0.5f, 0f);
        }

        public void Interact(Interactor interactor)
        {
            if (busy) return;
            if (stage == 2) StartCoroutine(Fill());
            else if (stage == 3) StartCoroutine(Drink());
        }

        IEnumerator OpenCabinet()
        {
            busy = true;
            FirstPersonHands.Reach(cabinetDoor.TransformPoint(new Vector3(0.4f, -0.22f, -0.02f)), 0f, 0.3f);
            yield return new WaitForSeconds(0.25f);
            var creak = ProceduralSounds.Load("hide_closet");
            if (creak != null) AudioSource.PlayClipAtPoint(creak, cabinetDoor.position, 0.35f);
            for (float t = 0f; t < 0.5f; t += Time.deltaTime)
            {
                cabinetDoor.localRotation = Quaternion.Euler(0f, Mathf.SmoothStep(0f, 1f, t / 0.5f) * 100f, 0f);
                yield return null;
            }
            cabinetDoor.localRotation = Quaternion.Euler(0f, 100f, 0f);
            stage = 1;
            busy = false;
        }

        IEnumerator TakeGlass()
        {
            busy = true;
            FirstPersonHands.Grip(glass, new Vector3(0.04f, 0.06f, 0f));
            var cam = Camera.main;
            if (cam != null)
            {
                Vector3 p0 = glass.position;
                for (float t = 0f; t < 0.5f; t += Time.deltaTime)
                {
                    float k = Mathf.SmoothStep(0f, 1f, t / 0.5f);
                    glass.position = Vector3.Lerp(p0, cam.transform.TransformPoint(HoldLocal), k);
                    glass.rotation = Quaternion.Euler(0f, cam.transform.eulerAngles.y, 0f);
                    yield return null;
                }
            }
            holding = true;
            stage = 2;
            busy = false;
        }

        /// <summary>Bardak elde: kameranın sağ altında taşınır, yürürken hafifçe sallanır.</summary>
        void LateUpdate()
        {
            if (!holding || busy) return;
            var cam = Camera.main;
            if (cam == null) return;
            float sway = Mathf.Sin(Time.time * 6f) * 0.006f;
            glass.SetPositionAndRotation(cam.transform.TransformPoint(HoldLocal + new Vector3(sway, Mathf.Abs(sway), 0f)),
                Quaternion.Euler(0f, cam.transform.eulerAngles.y, 0f));
        }

        IEnumerator Move(Vector3 to, Quaternion rot, float seconds)
        {
            Vector3 p0 = glass.position;
            Quaternion r0 = glass.rotation;
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / seconds);
                glass.SetPositionAndRotation(Vector3.Lerp(p0, to, k) + Vector3.up * Mathf.Sin(k * Mathf.PI) * 0.03f, Quaternion.Slerp(r0, rot, k));
                yield return null;
            }
            glass.SetPositionAndRotation(to, rot);
        }

        IEnumerator Fill()
        {
            busy = true;
            GameState.Busy = true;
            var player = FindAnyObjectByType<FirstPersonController>();
            Transform pivot = player != null ? player.cameraPivot : null;
            Quaternion pivotLocal = pivot != null ? pivot.localRotation : Quaternion.identity;
            if (player != null) { player.canMove = false; player.cinematic = true; }

            // Bardak musluğun altına; kamera musluğa bakar. Musluk açılır, su yükselir.
            Vector3 under = transform.position + new Vector3(0f, -0.08f, 0.12f);
            Vector3 spout = under + Vector3.up * 0.24f;
            FirstPersonHands.Reach(spout + Vector3.right * 0.03f, 25f, 0.3f); // musluğu açan el
            StartCoroutine(LookAt(pivot, spout - Vector3.up * 0.12f, 0.5f));
            yield return Move(under, Quaternion.identity, 0.6f);
            FirstPersonHands.Grip(glass, new Vector3(0.04f, 0.06f, 0f));

            var src = gameObject.AddComponent<AudioSource>();
            src.spatialBlend = 1f;
            src.clip = ProceduralSounds.Load("water_run");
            src.volume = 0.5f;
            if (src.clip != null) src.Play();
            stream.gameObject.SetActive(true);
            for (float t = 0f; t < 1.8f; t += Time.deltaTime)
            {
                float level = t / 1.8f * 0.85f;
                SetWater(level);
                float top = under.y + 0.006f + 0.11f * level;
                float len = Mathf.Max(0.01f, spout.y - top);
                stream.position = new Vector3(under.x, top + len * 0.5f, under.z);
                stream.localScale = new Vector3(0.012f + Mathf.Sin(t * 40f) * 0.001f, len * 0.5f, 0.012f);
                yield return null;
            }
            stream.gameObject.SetActive(false);
            src.Stop();
            Destroy(src, 0.1f);

            // Bardak tekrar ele.
            var cam = Camera.main;
            if (pivot != null)
            {
                Quaternion from = pivot.localRotation;
                for (float t = 0f; t < 0.4f; t += Time.deltaTime)
                {
                    pivot.localRotation = Quaternion.Slerp(from, pivotLocal, t / 0.4f);
                    if (cam != null) glass.position = Vector3.Lerp(glass.position, cam.transform.TransformPoint(HoldLocal), t / 0.4f);
                    yield return null;
                }
                pivot.localRotation = pivotLocal;
            }
            if (player != null) { player.cinematic = false; player.canMove = true; }
            GameState.Busy = false;
            stage = 3;
            busy = false;
        }

        IEnumerator Drink()
        {
            busy = true;
            GameState.Busy = true;
            var player = FindAnyObjectByType<FirstPersonController>();
            Transform pivot = player != null ? player.cameraPivot : null;
            Quaternion pivotLocal = pivot != null ? pivot.localRotation : Quaternion.identity;
            if (player != null) { player.canMove = false; player.cinematic = true; }
            var cam = Camera.main;

            // Bardak ağza gelir ve eğilir; kamera hafif yukarı bakar, su azalır.
            if (cam != null)
            {
                Vector3 mouth = cam.transform.position + cam.transform.forward * 0.16f + cam.transform.up * -0.09f;
                Quaternion face = Quaternion.LookRotation(cam.transform.forward, Vector3.up);
                yield return Move(mouth, face, 0.5f);
                if (pivot != null) StartCoroutine(LookAt(pivot, cam.transform.position + cam.transform.forward + Vector3.up * 0.35f, 0.9f));
                for (float t = 0f; t < 1.6f; t += Time.deltaTime)
                {
                    float k = t / 1.6f;
                    Vector3 m = cam.transform.position + cam.transform.forward * 0.13f + cam.transform.up * (-0.07f);
                    glass.SetPositionAndRotation(m, Quaternion.LookRotation(cam.transform.forward, Vector3.up) * Quaternion.Euler(-Mathf.Lerp(20f, 75f, k), 0f, 0f));
                    SetWater(0.85f * (1f - k));
                    yield return null;
                }
                SetWater(0f);
            }
            holding = false;

            // Tezgâha bırak.
            if (pivot != null) StartCoroutine(LookAt(pivot, glassRest, 0.5f));
            yield return Move(glassRest, Quaternion.identity, 0.6f);
            var clink = ProceduralSounds.Load("dish_clink_1");
            if (clink != null) AudioSource.PlayClipAtPoint(clink, glassRest, 0.4f);
            FirstPersonHands.ReleaseGrip();
            yield return new WaitForSeconds(0.3f);

            if (pivot != null)
            {
                Quaternion from = pivot.localRotation;
                for (float t = 0f; t < 0.4f; t += Time.deltaTime) { pivot.localRotation = Quaternion.Slerp(from, pivotLocal, t / 0.4f); yield return null; }
                pivot.localRotation = pivotLocal;
            }
            if (player != null) { player.cinematic = false; player.canMove = true; }
            GameState.Busy = false;
            stage = 4;
            Drank = true;
            busy = false;
        }

        /// <summary>Test kısayolu (F2): adımları atla.</summary>
        public void SkipAll()
        {
            StopAllCoroutines();
            holding = false;
            FirstPersonHands.ReleaseGrip();
            if (glass != null) glass.SetPositionAndRotation(glassRest, Quaternion.identity);
            stage = 4;
            Drank = true;
            busy = false;
        }

        IEnumerator LookAt(Transform pivot, Vector3 point, float seconds)
        {
            if (pivot == null) yield break;
            Quaternion from = pivot.rotation;
            Quaternion to = Quaternion.LookRotation(point - pivot.position, Vector3.up);
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                pivot.rotation = Quaternion.Slerp(from, to, Mathf.SmoothStep(0f, 1f, t / seconds));
                yield return null;
            }
            pivot.rotation = to;
        }
    }
}
