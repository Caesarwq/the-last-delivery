using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Buzdolabına mıknatısla tutturulmuş kâğıt not. Kâğıdı ve üstündeki el yazısını oyun başlayınca kendisi çizer,
    /// yani yaklaşınca okunur. Objenin yerel -Z yönü notun ön yüzüdür (okuyan kişi o taraftan bakar).
    /// Tam okuma ekranını (E) Chore gösterir.
    /// </summary>
    public class PaperNote : MonoBehaviour
    {
        [TextArea(3, 12)] public string text = "Ethan,\n...";
        [Tooltip("Kâğıdın eni ve boyu (metre).")]
        public Vector2 size = new Vector2(0.2f, 0.27f);
        public Color paper = new Color(0.96f, 0.93f, 0.72f);
        public Color ink = new Color(0.04f, 0.04f, 0.05f);
        [Tooltip("Bir satırın yüksekliği (metre).")]
        public float lineHeight = 0.016f;
        public Color magnet = new Color(0.8f, 0.12f, 0.1f);

        void Start()
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null) lit = Shader.Find("Standard");

            var sheet = GameObject.CreatePrimitive(PrimitiveType.Cube);
            sheet.name = "Paper";
            Destroy(sheet.GetComponent<Collider>());
            sheet.transform.SetParent(transform, false);
            sheet.transform.localScale = new Vector3(size.x, size.y, 0.002f);
            sheet.transform.localRotation = Quaternion.Euler(0f, 0f, 2.5f); // hafif yamuk
            sheet.GetComponent<Renderer>().material = Colored(lit, paper);

            var pin = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pin.name = "Magnet";
            Destroy(pin.GetComponent<Collider>());
            pin.transform.SetParent(transform, false);
            pin.transform.localPosition = new Vector3(0f, size.y * 0.5f - 0.015f, -0.006f);
            pin.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            pin.transform.localScale = new Vector3(0.03f, 0.005f, 0.03f);
            pin.GetComponent<Renderer>().material = Colored(lit, magnet);

            var go = new GameObject("Handwriting");
            go.transform.SetParent(sheet.transform.parent, false);
            go.transform.localRotation = sheet.transform.localRotation;
            go.transform.localPosition = sheet.transform.localRotation * new Vector3(-size.x * 0.5f + 0.014f, size.y * 0.5f - 0.03f, -0.0025f);

            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var mesh = go.AddComponent<TextMesh>();
            mesh.font = font;
            mesh.text = text;
            mesh.fontSize = 48;
            mesh.characterSize = lineHeight / (mesh.fontSize * 0.1f);
            mesh.anchor = TextAnchor.UpperLeft;
            mesh.alignment = TextAlignment.Left;
            mesh.fontStyle = FontStyle.Italic;
            mesh.color = ink;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = font.material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static Material Colored(Shader shader, Color color)
        {
            var m = new Material(shader);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Color")) m.SetColor("_Color", color);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.05f);
            return m;
        }
    }
}
