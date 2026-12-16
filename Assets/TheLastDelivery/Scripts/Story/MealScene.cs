using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Yemek masası sahnesi (Mert'in isteği): paket masaya konduktan sonra
    /// 1) "Sit down" (E, sandalye): kamera sandalyeye oturur, fareyle sınırlı bakılır;
    /// 2) "Eat" (E, yemeğin üstüne bakarak): siparişe göre yemek görünür ve el ile yenir:
    ///    pizza: kutunun kapağı açılır, 8 dilimden biri alınır, ısırıldıkça kısalır;
    ///    burger: poşetten kâğıda burger ve patates çıkar, burger ısırıldıkça küçülür;
    ///    Çin yemeği: kutu açılır, çubuklarla erişte alınır, kutudaki seviye düşer.
    /// 3) Oturmuşken masadaki not okunabilir (2. gece, GiftSoda). Yemek bitince (ve not okunduysa) Ethan kalkar;
    ///    istenirse Q ile de kalkılır. Ekstra tabak yok. Kodla kurulur.
    /// </summary>
    public class MealScene : MonoBehaviour
    {
        public enum Kind { Pizza, Burger, Wok }

        public bool Seated { get; private set; }
        public bool Eaten { get; private set; }
        public bool Finished { get; private set; }
        /// <summary>Doluysa (örn. 2. gecedeki not), Ethan bu okunmadan kendiliğinden kalkmaz.</summary>
        public System.Func<bool> mustDoBeforeStanding;

        Kind kind;
        GameObject package;
        Vector3 seatEye, lookAt, standFeet;
        float standYaw;
        bool busy;
        FirstPersonController player;
        Transform pivot;
        Vector3 pivotLocalPos;
        Quaternion pivotLocalRot;
        float lookYaw, lookPitch;
        Quaternion seatRot;
        readonly List<Transform> slices = new List<Transform>();
        Transform eatable, noodleFill, lid;
        int bitesLeft;
        static Material cardMat, cheeseMat, crustMat, pepMat, bunMat, pattyMat, lettuceMat, cheeseSliceMat, paperMat, friesMat, redMat, noodleMat, whiteMat, stickMat;

        public static MealScene Create(GameObject package, Kind kind, Vector3 seatEye, Vector3 lookAt, Vector3 chairPos, Vector3 standFeet, float standYaw)
        {
            var go = new GameObject("MealScene");
            var m = go.AddComponent<MealScene>();
            m.package = package;
            m.kind = kind;
            m.seatEye = seatEye;
            m.lookAt = lookAt;
            m.standFeet = standFeet;
            m.standYaw = standYaw;
            m.player = FindAnyObjectByType<FirstPersonController>();
            m.pivot = m.player != null ? m.player.cameraPivot : null;
            StepPoint.Create("Step_SitDown", go.transform, chairPos + Vector3.up * 0.55f, new Vector3(0.6f, 1.0f, 0.6f),
                () => m.Seated || m.busy || m.Finished ? null : "Sit down", () => m.StartCoroutine(m.SitDown()));
            if (package != null)
            {
                var spot = new GameObject("Step_Eat");
                spot.transform.SetParent(go.transform, false);
                spot.transform.position = package.transform.position + Vector3.up * 0.08f;
                StepPoint.Attach(spot, new Vector3(0.45f, 0.3f, 0.45f), () => m.Seated && !m.busy && !m.Eaten ? "Eat" : null, () => m.StartCoroutine(m.Eat()));
            }
            return m;
        }

        // ---------------------------------------------------------------- Oturma

        IEnumerator SitDown()
        {
            if (player == null || pivot == null) yield break;
            busy = true;
            pivotLocalPos = pivot.localPosition;
            pivotLocalRot = pivot.localRotation;
            player.cinematic = true;
            player.canMove = false;
            player.canLook = false;
            seatRot = Quaternion.LookRotation(lookAt - seatEye, Vector3.up);
            Vector3 p0 = pivot.position;
            Quaternion r0 = pivot.rotation;
            var scrape = ProceduralSounds.Load("hide_closet");
            if (scrape != null) AudioSource.PlayClipAtPoint(scrape, seatEye, 0.3f);
            for (float t = 0f; t < 0.9f; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / 0.9f);
                // Önce sandalyeye doğru, sonra aşağı (oturma).
                Vector3 p = Vector3.Lerp(p0, seatEye, k);
                p.y = Mathf.Lerp(p0.y, seatEye.y, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.3f) / 0.6f)));
                pivot.SetPositionAndRotation(p, Quaternion.Slerp(r0, seatRot, k));
                yield return null;
            }
            lookYaw = lookPitch = 0f;
            Seated = true;
            busy = false;
        }

        void LateUpdate()
        {
            if (!Seated || player == null || pivot == null) return;
            player.canMove = false; // telefon kapanınca hareket açılmasın
            player.canLook = false;
            if (!busy && !GameState.PhoneOpen && Cursor.lockState == CursorLockMode.Locked)
            {
                Vector2 look = GameInput.Look() * player.mouseSensitivity;
                lookYaw = Mathf.Clamp(lookYaw + look.x, -55f, 55f);
                lookPitch = Mathf.Clamp(lookPitch - look.y, -35f, 30f);
            }
            if (!busy) pivot.SetPositionAndRotation(seatEye, seatRot * Quaternion.Euler(lookPitch, lookYaw, 0f));

            if (!busy && Eaten && GameInput.BackPressed()) StartCoroutine(StandUp());
            else if (!busy && Eaten && (mustDoBeforeStanding == null || mustDoBeforeStanding())) StartCoroutine(StandUp());
        }

        void OnGUI()
        {
            if (!Seated || busy || GameState.InteractionBlocked || !Eaten) return;
            var style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.LowerRight, fontSize = Mathf.Max(11, Screen.height / 48) };
            GUI.Label(new Rect(0f, 0f, Screen.width - 16f, Screen.height - 12f), "[Q] Stand up", style);
        }

        IEnumerator StandUp()
        {
            busy = true;
            Vector3 p0 = pivot.position;
            Quaternion r0 = pivot.rotation;
            player.TeleportTo(standFeet, standYaw);
            pivot.SetPositionAndRotation(p0, r0);
            for (float t = 0f; t < 0.7f; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / 0.7f);
                pivot.localPosition = Vector3.Lerp(pivot.localPosition, pivotLocalPos, k);
                pivot.localRotation = Quaternion.Slerp(pivot.localRotation, Quaternion.identity, k);
                yield return null;
            }
            pivot.localPosition = pivotLocalPos;
            pivot.localRotation = Quaternion.identity;
            player.cinematic = false;
            player.canMove = true;
            player.canLook = true;
            Seated = false;
            Finished = true;
            busy = false;
        }

        /// <summary>Test kısayolu (F2): yemeği yemiş say, kaldır.</summary>
        public void SkipAll()
        {
            StopAllCoroutines();
            FirstPersonHands.ReleaseGrip();
            Eaten = true;
            if (Seated) StartCoroutine(StandUp());
            else Finished = true;
        }

        // ---------------------------------------------------------------- Yemek

        static Material M(ref Material m, Color c)
        {
            if (m != null) return m;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            m = new Material(shader);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            m.color = c;
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.2f);
            return m;
        }

        static Transform P(Transform parent, PrimitiveType type, Vector3 pos, Vector3 scale, Material m, Vector3 euler = default)
        {
            var g = GameObject.CreatePrimitive(type);
            Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localRotation = Quaternion.Euler(euler);
            g.transform.localScale = scale;
            var r = g.GetComponent<Renderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return g.transform;
        }

        /// <summary>Pizza dilimi: daire diliminin (45°) kalın mesh'i; pivot dilimin ucu (merkez).</summary>
        static Mesh SliceMesh(float radius, float angleDeg, float thickness)
        {
            int seg = 6;
            var v = new List<Vector3>();
            var tri = new List<int>();
            float a0 = -angleDeg * 0.5f * Mathf.Deg2Rad, a1 = angleDeg * 0.5f * Mathf.Deg2Rad;
            for (int layer = 0; layer < 2; layer++)
            {
                float y = layer == 0 ? thickness : 0f;
                v.Add(new Vector3(0f, y, 0f));
                for (int i = 0; i <= seg; i++)
                {
                    float a = Mathf.Lerp(a0, a1, i / (float)seg);
                    v.Add(new Vector3(Mathf.Sin(a) * radius, y, Mathf.Cos(a) * radius));
                }
            }
            int n = seg + 2;
            for (int i = 1; i <= seg; i++) { tri.Add(0); tri.Add(i); tri.Add(i + 1); }               // üst
            for (int i = 1; i <= seg; i++) { tri.Add(n); tri.Add(n + i + 1); tri.Add(n + i); }       // alt
            for (int i = 1; i <= seg; i++)                                                         // kenar (kabuk)
            {
                int a = i, b = i + 1, c = n + i, d = n + i + 1;
                tri.Add(a); tri.Add(c); tri.Add(b); tri.Add(b); tri.Add(c); tri.Add(d);
            }
            var mesh = new Mesh { name = "PizzaSlice" };
            mesh.SetVertices(v);
            mesh.SetTriangles(tri, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        void BuildFood()
        {
            Transform root = package.transform;
            Quaternion yaw = Quaternion.Euler(0f, root.eulerAngles.y, 0f);
            switch (kind)
            {
                case Kind.Pizza:
                {
                    // Kutunun üst süslerini gizle (kapak açılınca içi görünür); menteşeli kapak arkadan kalkar.
                    foreach (Transform c in root)
                        if (c.name == "LidLine" || c.name == "Logo" || c.name == "LogoText" || c.name == "Grease") c.gameObject.SetActive(false);
                    M(ref cardMat, new Color(0.78f, 0.66f, 0.48f));
                    var hinge = new GameObject("PizzaLid").transform;
                    hinge.SetParent(root, false);
                    hinge.localPosition = new Vector3(0f, 0.026f, 0.2f);
                    P(hinge, PrimitiveType.Cube, new Vector3(0f, 0.004f, -0.2f), new Vector3(0.4f, 0.008f, 0.4f), cardMat);
                    P(hinge, PrimitiveType.Cube, new Vector3(0f, 0.009f, -0.22f), new Vector3(0.2f, 0.002f, 0.13f), M(ref redMat, new Color(0.72f, 0.08f, 0.06f)));
                    lid = hinge;
                    // 8 dilim, kutunun içinde (kutunun üst yüzü = pizzanın tabanı).
                    M(ref cheeseMat, new Color(0.95f, 0.76f, 0.33f));
                    M(ref pepMat, new Color(0.6f, 0.12f, 0.08f));
                    var mesh = SliceMesh(0.17f, 44f, 0.012f);
                    for (int i = 0; i < 8; i++)
                    {
                        var s = new GameObject("Slice" + i).transform;
                        s.SetParent(root, false);
                        s.localPosition = new Vector3(0f, 0.026f, 0f);
                        s.localRotation = Quaternion.Euler(0f, i * 45f, 0f);
                        s.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                        s.gameObject.AddComponent<MeshRenderer>().sharedMaterial = cheeseMat;
                        P(s, PrimitiveType.Cylinder, new Vector3(0.02f, 0.013f, 0.09f), new Vector3(0.03f, 0.002f, 0.03f), pepMat);
                        P(s, PrimitiveType.Cylinder, new Vector3(-0.025f, 0.013f, 0.135f), new Vector3(0.028f, 0.002f, 0.028f), pepMat);
                        slices.Add(s);
                    }
                    // Ethan'a en yakın dilimden başlar.
                    slices.Sort((a, b) => Vector3.Distance(a.TransformPoint(0f, 0f, 0.09f), seatEye).CompareTo(Vector3.Distance(b.TransformPoint(0f, 0f, 0.09f), seatEye)));
                    bitesLeft = 6; // iki dilim, üçer ısırık
                    break;
                }
                case Kind.Burger:
                {
                    // Poşetin önüne yağlı kâğıt; üstünde burger; yanında kırmızı kapta patates.
                    var paper = new GameObject("BurgerPaper").transform;
                    paper.position = new Vector3(lookAt.x - 0.05f, TableY(), lookAt.z - 0.12f);
                    paper.rotation = yaw * Quaternion.Euler(0f, 12f, 0f);
                    P(paper, PrimitiveType.Cube, new Vector3(0f, 0.001f, 0f), new Vector3(0.3f, 0.002f, 0.3f), M(ref paperMat, new Color(0.9f, 0.86f, 0.74f)));
                    var burger = new GameObject("Burger").transform;
                    burger.SetParent(paper, false);
                    burger.localPosition = new Vector3(0f, 0.002f, 0f);
                    M(ref bunMat, new Color(0.78f, 0.5f, 0.22f));
                    P(burger, PrimitiveType.Cylinder, new Vector3(0f, 0.012f, 0f), new Vector3(0.11f, 0.012f, 0.11f), bunMat);
                    P(burger, PrimitiveType.Cylinder, new Vector3(0f, 0.033f, 0f), new Vector3(0.115f, 0.009f, 0.115f), M(ref pattyMat, new Color(0.3f, 0.17f, 0.1f)));
                    P(burger, PrimitiveType.Cube, new Vector3(0f, 0.044f, 0f), new Vector3(0.1f, 0.004f, 0.1f), M(ref cheeseSliceMat, new Color(0.98f, 0.72f, 0.15f)), new Vector3(0f, 45f, 0f));
                    P(burger, PrimitiveType.Cylinder, new Vector3(0f, 0.05f, 0f), new Vector3(0.118f, 0.003f, 0.118f), M(ref lettuceMat, new Color(0.35f, 0.62f, 0.2f)));
                    P(burger, PrimitiveType.Sphere, new Vector3(0f, 0.066f, 0f), new Vector3(0.112f, 0.05f, 0.112f), bunMat);
                    eatable = burger;
                    var fries = new GameObject("Fries").transform;
                    fries.SetParent(paper, false);
                    fries.localPosition = new Vector3(0.18f, 0f, 0.06f);
                    P(fries, PrimitiveType.Cube, new Vector3(0f, 0.045f, 0f), new Vector3(0.08f, 0.09f, 0.05f), M(ref redMat, new Color(0.72f, 0.08f, 0.06f)));
                    M(ref friesMat, new Color(0.95f, 0.78f, 0.35f));
                    for (int i = 0; i < 9; i++)
                        P(fries, PrimitiveType.Cube, new Vector3(-0.03f + (i % 5) * 0.015f, 0.1f + (i % 3) * 0.006f, -0.01f + (i / 5) * 0.02f), new Vector3(0.008f, 0.06f, 0.008f), friesMat, new Vector3((i % 3 - 1) * 8f, 0f, (i % 4 - 1.5f) * 6f));
                    bitesLeft = 5;
                    break;
                }
                default:
                {
                    // Beyaz Çin yemeği kutusu açık, içinde erişte; yanında çubuklar.
                    var box = new GameObject("WokBox").transform;
                    box.position = new Vector3(lookAt.x - 0.05f, TableY(), lookAt.z - 0.1f);
                    box.rotation = yaw;
                    M(ref whiteMat, new Color(0.92f, 0.92f, 0.9f));
                    P(box, PrimitiveType.Cube, new Vector3(0f, 0.055f, 0f), new Vector3(0.11f, 0.11f, 0.1f), whiteMat);
                    P(box, PrimitiveType.Cube, new Vector3(0f, 0.12f, 0.06f), new Vector3(0.11f, 0.004f, 0.06f), whiteMat, new Vector3(-50f, 0f, 0f)); // açık kapak
                    P(box, PrimitiveType.Cube, new Vector3(0f, 0.12f, -0.06f), new Vector3(0.11f, 0.004f, 0.06f), whiteMat, new Vector3(50f, 0f, 0f));
                    var fill = new GameObject("Noodles").transform;
                    fill.SetParent(box, false);
                    fill.localPosition = new Vector3(0f, 0.105f, 0f);
                    M(ref noodleMat, new Color(0.9f, 0.74f, 0.4f));
                    for (int i = 0; i < 7; i++)
                        P(fill, PrimitiveType.Cube, new Vector3(-0.04f + i * 0.013f, 0f, (i % 2) * 0.02f - 0.01f), new Vector3(0.006f, 0.01f, 0.09f), noodleMat, new Vector3(0f, (i - 3) * 9f, 0f));
                    noodleFill = fill;
                    var sticks = new GameObject("Chopsticks").transform;
                    sticks.position = box.position + box.right * 0.12f + Vector3.up * 0.005f;
                    sticks.rotation = yaw * Quaternion.Euler(0f, 10f, 0f);
                    M(ref stickMat, new Color(0.75f, 0.6f, 0.4f));
                    P(sticks, PrimitiveType.Cube, new Vector3(-0.006f, 0f, 0f), new Vector3(0.006f, 0.006f, 0.23f), stickMat);
                    P(sticks, PrimitiveType.Cube, new Vector3(0.006f, 0f, 0f), new Vector3(0.006f, 0.006f, 0.23f), stickMat, new Vector3(0f, 3f, 0f));
                    eatable = sticks;
                    bitesLeft = 5;
                    break;
                }
            }
        }

        float TableY() => package != null ? package.transform.position.y + 0.0f - BottomOf(package) : 0.768f;

        static float BottomOf(GameObject go)
        {
            float minY = float.MaxValue;
            foreach (var r in go.GetComponentsInChildren<Renderer>()) minY = Mathf.Min(minY, r.bounds.min.y);
            return minY < float.MaxValue ? go.transform.position.y - minY : 0f;
        }

        Vector3 Mouth()
        {
            var cam = Camera.main;
            return cam != null ? cam.transform.position + cam.transform.forward * 0.12f - cam.transform.up * 0.06f : seatEye;
        }

        IEnumerator MoveTo(Transform t, Vector3 to, Quaternion rot, float seconds)
        {
            Vector3 p0 = t.position;
            Quaternion r0 = t.rotation;
            for (float x = 0f; x < seconds; x += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, x / seconds);
                t.SetPositionAndRotation(Vector3.Lerp(p0, to, k) + Vector3.up * Mathf.Sin(k * Mathf.PI) * 0.03f, Quaternion.Slerp(r0, rot, k));
                yield return null;
            }
            t.SetPositionAndRotation(to, rot);
        }

        /// <summary>Isırma: kamera öne eğilir, ısırık sesi, çiğneme.</summary>
        IEnumerator Bite(System.Action onBite)
        {
            var crunch = ProceduralSounds.Load("hide_bed");
            for (float t = 0f; t < 0.35f; t += Time.deltaTime)
            {
                pivot.SetPositionAndRotation(seatEye + seatRot * Vector3.forward * 0.03f * (t / 0.35f), seatRot * Quaternion.Euler(lookPitch + 6f * (t / 0.35f), lookYaw, 0f));
                yield return null;
            }
            if (crunch != null) AudioSource.PlayClipAtPoint(crunch, seatEye, 0.22f);
            onBite?.Invoke();
            for (float t = 0f; t < 0.9f; t += Time.deltaTime)
            {
                float k = t / 0.9f;
                pivot.SetPositionAndRotation(seatEye + seatRot * Vector3.forward * 0.03f * (1f - k) + Vector3.up * Mathf.Sin(t * 14f) * 0.002f,
                    seatRot * Quaternion.Euler(lookPitch + 6f * (1f - k), lookYaw, 0f));
                yield return null;
            }
        }

        IEnumerator Eat()
        {
            busy = true;
            GameState.Busy = true;
            var hud = FindAnyObjectByType<StoryHUD>();
            if (package == null) { Eaten = true; GameState.Busy = false; busy = false; yield break; }
            // Önce bakış yemeğe döner.
            Quaternion from = pivot.rotation;
            for (float t = 0f; t < 0.4f; t += Time.deltaTime)
            {
                pivot.SetPositionAndRotation(seatEye, Quaternion.Slerp(from, seatRot, t / 0.4f));
                yield return null;
            }
            lookYaw = lookPitch = 0f;
            BuildFood();
            int total = bitesLeft, done = 0;
            System.Action progress = () => { done++; if (hud != null) hud.SetProgress("Eating...", done / (float)total); };
            if (hud != null) hud.SetProgress("Eating...", 0f);

            switch (kind)
            {
                case Kind.Pizza:
                {
                    // Kapak açılır.
                    FirstPersonHands.Reach(lid.TransformPoint(new Vector3(0f, 0f, -0.38f)), 0f, 0.3f);
                    yield return new WaitForSeconds(0.2f);
                    for (float t = 0f; t < 0.5f; t += Time.deltaTime) { lid.localRotation = Quaternion.Euler(-Mathf.SmoothStep(0f, 1f, t / 0.5f) * 105f, 0f, 0f); yield return null; }
                    lid.localRotation = Quaternion.Euler(-105f, 0f, 0f);
                    for (int s = 0; s < 2 && slices.Count > 0; s++)
                    {
                        var slice = slices[0];
                        slices.RemoveAt(0);
                        slice.SetParent(null, true);
                        FirstPersonHands.Grip(slice, new Vector3(0f, 0.01f, 0.15f), -10f); // kenarından (kabuk) tutar
                        // Dilim ağza: uç ağza dönük.
                        for (int b = 0; b < 3; b++)
                        {
                            Vector3 mouth = Mouth();
                            // Dilimin ucu (pivot) ağızda, gövdesi (kabuk) ileri-aşağı, ele doğru.
                            Quaternion hold = Quaternion.LookRotation(Camera.main.transform.forward - Vector3.up * 0.5f, Vector3.up);
                            yield return MoveTo(slice, mouth + Camera.main.transform.forward * 0.02f, hold, b == 0 ? 0.6f : 0.35f);
                            int bite = b;
                            yield return Bite(() =>
                            {
                                // Uçtan ısırık: dilim kısalır (pivot uçta olduğu için ölçek uçtan küçültür, sonra ileri itilir).
                                float keep = 1f - (bite + 1) / 3f;
                                slice.localScale = new Vector3(1f, 1f, Mathf.Max(0.02f, keep));
                                progress();
                            });
                            if (b < 2) yield return MoveTo(slice, Vector3.Lerp(slice.position, package.transform.position + Vector3.up * 0.15f, 0.5f), slice.rotation, 0.35f);
                        }
                        FirstPersonHands.ReleaseGrip();
                        Destroy(slice.gameObject);
                        yield return new WaitForSeconds(0.25f);
                    }
                    break;
                }
                case Kind.Burger:
                {
                    // Poşet açılır (hışırtı), burger kâğıda çıkar; burger ele alınır, ısırılır.
                    var rustle = ProceduralSounds.Load("hide_closet");
                    if (rustle != null) AudioSource.PlayClipAtPoint(rustle, package.transform.position, 0.35f);
                    FirstPersonHands.Reach(package.transform.position + Vector3.up * 0.15f, 0f, 0.4f);
                    yield return new WaitForSeconds(0.6f);
                    Transform burger = eatable;
                    Transform paper = burger.parent;
                    Vector3 home = burger.position;
                    Quaternion homeRot = burger.rotation;
                    burger.SetParent(null, true);
                    FirstPersonHands.Grip(burger, new Vector3(0.06f, 0.04f, 0f), -70f);
                    for (int b = 0; b < bitesLeft; b++)
                    {
                        Vector3 mouth = Mouth();
                        Quaternion face = Quaternion.Euler(0f, Camera.main.transform.eulerAngles.y, 0f) * Quaternion.Euler(-18f, 0f, 0f);
                        yield return MoveTo(burger, mouth + Camera.main.transform.forward * 0.05f - Vector3.up * 0.05f, face, b == 0 ? 0.6f : 0.35f);
                        yield return Bite(() =>
                        {
                            // Ön kenardan ısırık: burger biraz küçülür ve kısalır.
                            float k = 1f - (b + 1) / (float)bitesLeft * 0.85f;
                            burger.localScale = new Vector3(k, 1f, Mathf.Lerp(k, 1f, 0.3f));
                            progress();
                        });
                        if (b < bitesLeft - 1)
                        {
                            // Arada patates.
                            yield return MoveTo(burger, home + Vector3.up * 0.12f, homeRot, 0.35f);
                        }
                    }
                    FirstPersonHands.ReleaseGrip();
                    Destroy(burger.gameObject);
                    // Buruşuk kâğıt kalır.
                    if (paper != null) paper.localScale = new Vector3(0.5f, 1f, 0.5f);
                    break;
                }
                default:
                {
                    // Çubuklar alınır; erişte kutudan ağza; kutudaki seviye düşer.
                    Transform sticks = eatable;
                    Transform box = noodleFill.parent;
                    FirstPersonHands.Grip(sticks, new Vector3(0f, 0.01f, -0.06f), -40f);
                    var bundleMat = noodleMat;
                    for (int b = 0; b < bitesLeft; b++)
                    {
                        // Kutuya dal.
                        yield return MoveTo(sticks, box.position + Vector3.up * 0.2f, Quaternion.LookRotation((box.position - Camera.main.transform.position).normalized + Vector3.down * 0.6f, Vector3.up), b == 0 ? 0.5f : 0.3f);
                        var bundle = P(sticks, PrimitiveType.Cube, new Vector3(0f, -0.01f, 0.1f), new Vector3(0.02f, 0.03f, 0.012f), bundleMat);
                        noodleFill.localPosition = new Vector3(0f, Mathf.Lerp(0.105f, 0.04f, (b + 1) / (float)bitesLeft), 0f);
                        yield return MoveTo(sticks, Mouth() - Camera.main.transform.forward * 0.1f, Quaternion.LookRotation(Camera.main.transform.forward, Vector3.up), 0.45f);
                        yield return Bite(() => { Destroy(bundle.gameObject); progress(); });
                    }
                    noodleFill.gameObject.SetActive(false);
                    yield return MoveTo(sticks, box.position + box.right * 0.12f + Vector3.up * 0.005f, box.rotation, 0.4f);
                    FirstPersonHands.ReleaseGrip();
                    break;
                }
            }

            if (hud != null) { hud.SetProgress("Eating...", 1f); yield return new WaitForSeconds(0.25f); hud.HideProgress(); }
            GameState.Busy = false;
            Eaten = true;
            busy = false;
        }
    }
}
