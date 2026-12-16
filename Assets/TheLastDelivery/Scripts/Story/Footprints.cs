using System.Collections.Generic;
using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Çamurlu ayak izleri: iki nokta arasında sol-sağ adımlar dizer (zemine raycast ile oturur).
    /// 3. gecenin başında sokaktan Ethan'ın penceresinin altına giden izler: biri geceleyin evin etrafında dolaşmış.
    /// Oyuncu yakına gelince ya da perdeden görünce Ethan fark eder.
    /// </summary>
    public class Footprints : MonoBehaviour
    {
        public float noticeDistance = 4f;
        public string noticeLine = "Were those footprints there before?";
        public string secondLine = "They stop right under my window.";

        readonly List<Vector3> steps = new List<Vector3>();
        bool noticed;
        static Material mud;

        public static Footprints Spawn(string name, Vector3 from, Vector3 to, float stepLength = 0.62f)
        {
            var root = new GameObject(name).AddComponent<Footprints>();
            if (mud == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Unlit");
                if (shader == null) shader = Shader.Find("Unlit/Color");
                mud = new Material(shader) { name = "Mud (runtime)" };
                var c = new Color(0.07f, 0.05f, 0.035f);
                if (mud.HasProperty("_BaseColor")) mud.SetColor("_BaseColor", c);
                mud.color = c;
            }

            Vector3 dir = to - from;
            dir.y = 0f;
            float length = dir.magnitude;
            dir.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, dir);
            var rot = Quaternion.LookRotation(dir);
            int count = Mathf.Max(2, Mathf.FloorToInt(length / stepLength));
            for (int i = 0; i <= count; i++)
            {
                float k = i / (float)count;
                Vector3 p = Vector3.Lerp(from, to, k) + side * (i % 2 == 0 ? 0.11f : -0.11f);
                // Zemine otur.
                if (Physics.Raycast(p + Vector3.up * 3f, Vector3.down, out var hit, 6f, ~0, QueryTriggerInteraction.Ignore))
                    p.y = hit.point.y;
                var step = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.Destroy(step.GetComponent<Collider>());
                step.name = "Step";
                step.transform.SetParent(root.transform, false);
                step.transform.SetPositionAndRotation(p + Vector3.up * 0.012f, rot * Quaternion.Euler(0f, Random.Range(-8f, 8f), 0f));
                step.transform.localScale = new Vector3(0.11f, 0.01f, 0.27f);
                var r = step.GetComponent<Renderer>();
                r.sharedMaterial = mud;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                root.steps.Add(p);
            }
            // Perdeden bakınca kamera izlerin bittiği yere yakınlaşsın.
            var focus = root.gameObject.AddComponent<FocusPoint>();
            root.transform.position = Vector3.zero;
            focus.offset = to;
            focus.zoom = 0.5f;
            return root;
        }

        void Update()
        {
            if (noticed || steps.Count == 0) return;
            var cam = Camera.main;
            if (cam == null) return;
            Vector3 eye = cam.transform.position;
            bool near = false;
            foreach (var p in steps)
            {
                if ((p - eye).sqrMagnitude < noticeDistance * noticeDistance) { near = true; break; }
            }
            // Perdeden ya da kapı deliğinden izlerin sonuna bakmak da sayılır.
            Vector3 end = steps[steps.Count - 1];
            bool seen = GameState.Peeking && Vector3.Angle(cam.transform.forward, end - eye) < 25f;
            if (!near && !seen) return;

            noticed = true;
            AudioDirector.Spike(0.65f, 8f);
            var hud = FindAnyObjectByType<StoryHUD>();
            if (seen && !near)
            {
                // Perdeden/kapı deliğinden bakarken kamera zaten sabit: kısa yakınlaşma yeter.
                CinematicFocus.Punch(transform, end, 0.55f, 1.4f);
                if (hud != null) StartCoroutine(Speak(hud));
                return;
            }
            // Yakından: Mert'in seçimi, E ile bakılır; kamera izlerin yanındaki sabit noktadan izlerin sonuna yakınlaşır.
            if (hud != null) hud.ShowSubtitle("Ethan", "What's that on the grass?", 2.5f);
            Vector3 first = steps[0];
            Vector3 dir = end - first; dir.y = 0f; dir.Normalize();
            Vector3 mid = (first + end) * 0.5f;
            Vector3 size = new Vector3(Mathf.Abs(end.x - first.x) + 1.2f, 0.5f, Mathf.Abs(end.z - first.z) + 1.2f);
            bool look = false;
            lookPoint = StepPoint.Create("LookAt_Footprints", transform, new Vector3(mid.x, end.y + 0.2f, mid.z), size,
                () => look ? null : "Look at the footprints", () => { look = true; StartCoroutine(LookClose(hud, end, dir)); });
        }

        StepPoint lookPoint;

        System.Collections.IEnumerator LookClose(StoryHUD hud, Vector3 end, Vector3 dir)
        {
            if (lookPoint != null) Destroy(lookPoint.gameObject);
            Vector3 side = Vector3.Cross(Vector3.up, dir);
            Vector3 view = end - dir * 1.9f + side * 0.5f + Vector3.up * 1.6f;
            LookOut.Begin(view, transform, end - dir * 0.6f, 0.55f);
            yield return new WaitForSeconds(1.0f);
            if (hud != null)
            {
                yield return hud.Say("Ethan", noticeLine);
                yield return hud.Say("Ethan", secondLine);
            }
            else yield return new WaitForSeconds(2f);
            yield return LookOut.End();
        }

        System.Collections.IEnumerator Speak(StoryHUD hud)
        {
            yield return new WaitForSeconds(0.6f);
            yield return hud.Say("Ethan", noticeLine);
            yield return hud.Say("Ethan", secondLine);
        }
    }
}
