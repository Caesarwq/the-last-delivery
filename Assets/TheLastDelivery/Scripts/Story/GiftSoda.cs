using System.Collections;
using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// 2. gece: poşetten sipariş edilmemiş bir kutu soda çıkar, üstüne el yazısı not bantlanmış ("On the house. - D").
    /// E ile not okunur ve Ethan'ın eşyalarına (NightState.Items) eklenir: 3. gecede kanıt olarak kullanılabilir.
    /// Kodla kurulur.
    /// </summary>
    public class GiftSoda : MonoBehaviour, IInteractable
    {
        public const string ItemId = "note_on_the_house";
        public const string NoteText = "On the house.\n\n                - D";

        public bool Taken { get; private set; }
        public bool Readable { get; set; }
        bool busy;
        Transform note;
        static Material canMat, lidMat, paperMat;

        public string Prompt => Readable && !Taken && !busy && !GameState.InteractionBlocked ? "Read the note" : null;

        static Material Mat(Color c, float smooth, float metallic = 0f)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            var m = new Material(shader);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            m.color = c;
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            return m;
        }

        static Transform Piece(Transform parent, PrimitiveType type, Vector3 pos, Vector3 scale, Material m, Vector3 euler = default)
        {
            var g = GameObject.CreatePrimitive(type);
            Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localRotation = Quaternion.Euler(euler);
            g.transform.localScale = scale;
            g.GetComponent<Renderer>().sharedMaterial = m;
            return g.transform;
        }

        /// <summary>Masanın üstüne (tableTop = masa yüzeyi) soda ve not koyar.</summary>
        public static GiftSoda Create(Vector3 tableTop)
        {
            if (canMat == null) canMat = Mat(new Color(0.55f, 0.07f, 0.06f), 0.6f, 0.5f);
            if (lidMat == null) lidMat = Mat(new Color(0.7f, 0.7f, 0.72f), 0.7f, 0.8f);
            if (paperMat == null) paperMat = Mat(new Color(0.95f, 0.93f, 0.85f), 0.05f);
            var go = new GameObject("GiftSoda");
            go.transform.position = tableTop;
            go.transform.rotation = Quaternion.Euler(0f, 160f, 0f);
            var soda = go.AddComponent<GiftSoda>();
            // Kutu: 12 cm boy, 6.6 cm çap; ortasında beyaz şerit.
            Piece(go.transform, PrimitiveType.Cylinder, new Vector3(0f, 0.06f, 0f), new Vector3(0.066f, 0.06f, 0.066f), canMat);
            Piece(go.transform, PrimitiveType.Cylinder, new Vector3(0f, 0.065f, 0f), new Vector3(0.067f, 0.012f, 0.067f), paperMat);
            Piece(go.transform, PrimitiveType.Cylinder, new Vector3(0f, 0.121f, 0f), new Vector3(0.056f, 0.002f, 0.056f), lidMat);
            // Kutuya bantlanmış, katlanmış kâğıt.
            soda.note = Piece(go.transform, PrimitiveType.Cube, new Vector3(0f, 0.07f, -0.036f), new Vector3(0.05f, 0.04f, 0.002f), paperMat);
            var ink = new GameObject("Ink");
            ink.transform.SetParent(soda.note, false);
            ink.transform.localPosition = new Vector3(0f, 0f, -0.6f);
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var mesh = ink.AddComponent<TextMesh>();
            mesh.font = font;
            mesh.text = "- D";
            mesh.fontSize = 40;
            mesh.characterSize = 0.6f / 4f;
            mesh.anchor = TextAnchor.MiddleCenter;
            mesh.fontStyle = FontStyle.Italic;
            mesh.color = new Color(0.05f, 0.05f, 0.08f);
            ink.transform.localScale = new Vector3(1f / 0.05f * 0.01f, 1f / 0.04f * 0.01f, 1f);
            ink.GetComponent<MeshRenderer>().sharedMaterial = font.material;

            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.center = new Vector3(0f, 0.08f, 0f);
            box.size = new Vector3(0.3f, 0.25f, 0.3f);
            return soda;
        }

        public void Interact(Interactor interactor)
        {
            if (!Readable || Taken || busy) return;
            StartCoroutine(Read());
        }

        IEnumerator Read()
        {
            busy = true;
            FirstPersonHands.Reach(note.position, 0f, 0.5f);
            var clip = ProceduralSounds.Load("hide_closet"); // kâğıt hışırtısı
            if (clip != null) AudioSource.PlayClipAtPoint(clip, note.position, 0.25f);
            yield return new WaitForSeconds(0.35f);
            note.gameObject.SetActive(false);
            var hud = FindAnyObjectByType<StoryHUD>();
            GameState.Busy = true;
            if (hud != null) yield return hud.ShowNote(NoteText);
            GameState.Busy = false;
            NightState.Items.Add(ItemId);
            Taken = true;
            busy = false;
        }
    }
}
