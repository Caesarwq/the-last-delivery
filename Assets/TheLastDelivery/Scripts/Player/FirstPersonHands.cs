using System.Collections;
using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Birinci şahıs eller:
    /// - Fener açıkken sağ elde fener gövdesi görünür (fener ışığı ucundan çıkar).
    /// - Reach(nokta): el ekranın sağ altından o noktaya uzanır, isterse çevirir (kilit), sonra geri çekilir.
    ///   Kapı kilidi, perde, ışık düğmesi gibi etkileşimler bunu çağırır.
    /// Oyun başında kendiliğinden kurulur; sahneyi yeniden kurmak gerekmez.
    /// </summary>
    public class FirstPersonHands : MonoBehaviour
    {
        static FirstPersonHands instance;
        Camera cam;
        Transform reachHand, reachArm;
        Transform torchBody, torchHand;
        Flashlight flashlight;
        Coroutine reachRoutine;
        static Material skin, sleeve, torchMat, lensMat;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { instance = null; }

        static FirstPersonHands Instance
        {
            get
            {
                if (instance == null)
                {
                    var cam = Camera.main;
                    if (cam == null) return null;
                    instance = cam.gameObject.GetComponent<FirstPersonHands>();
                    if (instance == null) instance = cam.gameObject.AddComponent<FirstPersonHands>();
                }
                return instance;
            }
        }

        /// <summary>Oyun başında çağrılır (NightDirector): feneri ve elleri hazırlar.</summary>
        public static void Ensure() { var _ = Instance; }

        /// <summary>El dünya noktasına uzanır. twist: bilekte dönüş (derece, kilit için). hold: noktada bekleme süresi.</summary>
        public static void Reach(Vector3 worldPoint, float twist = 0f, float hold = 0.2f)
        {
            var h = Instance;
            if (h == null) return;
            if (h.reachRoutine != null) h.StopCoroutine(h.reachRoutine);
            h.gripTarget = null;
            h.reachRoutine = h.StartCoroutine(h.ReachRoutine(worldPoint, twist, hold));
        }

        Transform gripTarget;
        Vector3 gripOffset;
        float gripRoll;

        /// <summary>
        /// El bir nesneyi tutar ve onu her karede takip eder (bardak, pizza dilimi, not...). ReleaseGrip ile bırakılır.
        /// offset: nesnenin yerel ekseninde tutma noktası. roll: avucun dönüşü (-70 yandan kavrama, 0 avuç aşağı).
        /// </summary>
        public static void Grip(Transform target, Vector3 offset = default, float roll = -70f)
        {
            var h = Instance;
            if (h == null || target == null) return;
            if (h.reachRoutine != null) { h.StopCoroutine(h.reachRoutine); h.reachRoutine = null; }
            h.gripTarget = target;
            h.gripOffset = offset;
            h.gripRoll = roll;
            h.reachHand.gameObject.SetActive(true);
            h.reachArm.gameObject.SetActive(true);
        }

        public static void ReleaseGrip()
        {
            var h = instance;
            if (h == null) return;
            h.gripTarget = null;
            if (h.reachRoutine == null)
            {
                h.reachHand.gameObject.SetActive(false);
                h.reachArm.gameObject.SetActive(false);
            }
        }

        void UpdateGrip()
        {
            if (gripTarget == null) return;
            Vector3 p = gripTarget.TransformPoint(gripOffset);
            Vector3 elbow = transform.TransformPoint(new Vector3(0.3f, -0.5f, -0.05f));
            Vector3 dir = (p - elbow).sqrMagnitude > 0.0001f ? (p - elbow).normalized : transform.forward;
            reachHand.position = p - dir * 0.03f;
            reachHand.rotation = Quaternion.LookRotation(dir, transform.up) * Quaternion.Euler(0f, 0f, gripRoll);
            reachArm.position = reachHand.position - dir * 0.04f;
            Vector3 armDir = reachArm.position - elbow;
            if (armDir.sqrMagnitude > 0.0001f) reachArm.rotation = Quaternion.LookRotation(armDir, transform.up);
        }

        void Awake()
        {
            cam = GetComponent<Camera>();
            if (skin == null) skin = Mat(new Color(0.78f, 0.6f, 0.48f));
            if (sleeve == null) sleeve = Mat(new Color(0.16f, 0.18f, 0.22f));
            if (torchMat == null) torchMat = Mat(new Color(0.12f, 0.12f, 0.13f));
            if (lensMat == null) lensMat = Mat(new Color(1f, 0.95f, 0.8f));

            reachHand = BuildHand("FP_ReachHand");
            reachArm = new GameObject("FP_ReachArm").transform;
            reachArm.SetParent(transform, false);
            Part(reachArm, new Vector3(0f, 0f, -0.2f), new Vector3(0.075f, 0.065f, 0.4f), sleeve);
            reachHand.gameObject.SetActive(false);
            reachArm.gameObject.SetActive(false);

            flashlight = GetComponentInChildren<Flashlight>();
            if (flashlight != null)
            {
                // Feneri biraz öne al ki gövde ekranda görünsün; ışık ucundan çıkar.
                flashlight.transform.localPosition = new Vector3(0.19f, -0.2f, 0.36f);
                torchBody = new GameObject("FP_TorchBody").transform;
                torchBody.SetParent(flashlight.transform, false);
                Part(torchBody, new Vector3(0f, 0f, -0.11f), new Vector3(0.035f, 0.035f, 0.2f), torchMat);
                Part(torchBody, new Vector3(0f, 0f, -0.005f), new Vector3(0.05f, 0.05f, 0.03f), torchMat);
                Part(torchBody, new Vector3(0f, 0f, 0.0105f), new Vector3(0.042f, 0.042f, 0.002f), lensMat);
                torchHand = BuildHand("FP_TorchHand");
                torchHand.SetParent(torchBody, false);
                torchHand.localPosition = new Vector3(0.0f, -0.012f, -0.14f);
                torchHand.localRotation = Quaternion.Euler(0f, 0f, 90f);
                var arm = Part(torchBody, new Vector3(0.02f, -0.04f, -0.36f), new Vector3(0.075f, 0.065f, 0.36f), sleeve);
                arm.localRotation = Quaternion.Euler(-8f, -6f, 0f);
            }
        }

        void LateUpdate()
        {
            if (gripTarget != null) UpdateGrip();
            else if (reachRoutine == null && reachHand != null && reachHand.gameObject.activeSelf) { reachHand.gameObject.SetActive(false); reachArm.gameObject.SetActive(false); }
            if (torchBody != null) torchBody.gameObject.SetActive(flashlight != null && flashlight.IsOn && !GameState.PhoneOpen);
        }

        IEnumerator ReachRoutine(Vector3 target, float twist, float hold)
        {
            reachHand.gameObject.SetActive(true);
            reachArm.gameObject.SetActive(true);
            Vector3 restLocal = new Vector3(0.3f, -0.55f, 0.3f);
            float t = 0f, total = 0.25f + hold + 0.3f;
            while (t < total)
            {
                t += Time.deltaTime;
                float k = t < 0.25f ? Mathf.SmoothStep(0f, 1f, t / 0.25f)
                        : t < 0.25f + hold ? 1f
                        : 1f - Mathf.SmoothStep(0f, 1f, (t - 0.25f - hold) / 0.3f);
                Vector3 rest = transform.TransformPoint(restLocal);
                // Hedefin 6 cm önünde durur (yüzeyin içine girmez).
                Vector3 stop = target - (target - transform.position).normalized * 0.06f;
                Vector3 p = Vector3.Lerp(rest, stop, k);
                reachHand.position = p;
                float tw = t > 0.25f && t < 0.25f + hold ? Mathf.SmoothStep(0f, 1f, (t - 0.25f) / Mathf.Max(0.05f, hold)) * twist : (t >= 0.25f + hold ? twist * k : 0f);
                Vector3 dir = (stop - rest).sqrMagnitude > 0.0001f ? (stop - rest).normalized : transform.forward;
                reachHand.rotation = Quaternion.LookRotation(dir, transform.up) * Quaternion.Euler(0f, 0f, -70f + tw);
                Vector3 elbow = transform.TransformPoint(new Vector3(0.32f, -0.5f, -0.05f));
                reachArm.position = p - dir * 0.04f;
                Vector3 armDir = reachArm.position - elbow;
                if (armDir.sqrMagnitude > 0.0001f) reachArm.rotation = Quaternion.LookRotation(armDir, transform.up);
                yield return null;
            }
            reachHand.gameObject.SetActive(false);
            reachArm.gameObject.SetActive(false);
            reachRoutine = null;
        }

        // ---------------------------------------------------------------- Parçalar

        Transform BuildHand(string name)
        {
            var hand = new GameObject(name).transform;
            hand.SetParent(transform, false);
            Part(hand, new Vector3(0f, 0f, 0.0f), new Vector3(0.08f, 0.028f, 0.085f), skin);             // avuç
            for (int i = 0; i < 4; i++)
                Part(hand, new Vector3(-0.03f + i * 0.02f, 0f, 0.065f), new Vector3(0.017f, 0.017f, 0.05f - (i == 3 ? 0.012f : 0f)), skin, new Vector3(18f, 0f, 0f));
            Part(hand, new Vector3(-0.05f, -0.005f, 0.02f), new Vector3(0.018f, 0.018f, 0.045f), skin, new Vector3(0f, -35f, 0f)); // başparmak
            Part(hand, new Vector3(0f, 0f, -0.055f), new Vector3(0.06f, 0.045f, 0.04f), skin);         // bilek
            return hand;
        }

        static Material Mat(Color c)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            var m = new Material(shader);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            m.color = c;
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.15f);
            return m;
        }

        static Transform Part(Transform parent, Vector3 pos, Vector3 size, Material m, Vector3 euler = default)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(euler);
            go.transform.localScale = size;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go.transform;
        }
    }
}
