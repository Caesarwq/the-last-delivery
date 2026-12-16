using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Kameranın baktığı yöne kısa bir ışın gönderir. Bir IInteractable'a bakılıyorsa ekranda ipucu gösterir
    /// ve E tuşuna basılınca onu kullanır. Ekranın ortasına küçük bir nokta (nişangâh) çizer.
    /// </summary>
    public class Interactor : MonoBehaviour
    {
        public Camera cam;
        [Tooltip("Etkileşim mesafesi (metre).")]
        public float range = 2.6f;
        public LayerMask mask = ~0;

        public IInteractable Current { get; private set; }

        GUIStyle promptStyle;

        string secondaryPrompt;
        readonly RaycastHit[] hits = new RaycastHit[64];

        void Start()
        {
            // Sahnede eski (2 m) değer kayıtlı olabilir.
            range = Mathf.Max(range, 2.6f);
        }

        void Update()
        {
            Current = null;
            secondaryPrompt = null;
            if (cam == null || GameState.InteractionBlocked) return;

            // Işının değdiği her şeye yakından uzağa bakılır: ipucu boş olan görünmez kutular (örn. şu an işi olmayan yatak)
            // atlanır ve arkasındaki nesne seçilir (yatağın altına saklanma gibi). Duvar gibi katı bir şeye gelince durulur.
            Transform t = cam.transform;
            int count = Physics.RaycastNonAlloc(t.position, t.forward, hits, range, mask, QueryTriggerInteraction.Collide);
            System.Array.Sort(hits, 0, count, HitComparer.Instance);
            float solidAt = -1f;
            for (int i = 0; i < count; i++)
            {
                // Oyuncunun kendi gövdesi ve elde tutulanlar atlanır.
                if (IsOwn(hits[i].collider)) continue;
                var candidate = hits[i].collider.GetComponentInParent<IInteractable>();
                if (solidAt >= 0f)
                {
                    // Bir eşyaya (duvar değil) değdikten sonra: hemen arkasındaki (80 cm) etkileşimler de seçilir
                    // (masanın kenarındaki çanta gibi; eşyaların çarpışma kutusu görüntüsünden büyük olabiliyor).
                    if (hits[i].distance > solidAt + StepReach) break;
                    if (Usable(candidate)) { Current = candidate; break; }
                    if (!hits[i].collider.isTrigger && IsStructure(hits[i].collider)) break;
                    continue;
                }
                // Sadece R eylemi olan nesneler de seçilir (örn. açık perde: E yok, R ile kapanır).
                if (Usable(candidate))
                {
                    Current = candidate;
                    break;
                }
                if (!hits[i].collider.isTrigger)
                {
                    // Duvar, zemin, tavan: ışın durur. Eşya: arkasına 80 cm daha bakılır.
                    if (IsStructure(hits[i].collider)) break;
                    solidAt = hits[i].distance;
                }
            }
            // Işın tam değmediyse: bakılan yöne çok yakın (birkaç derece), arada duvar/eşya olmayan en uygun etkileşim.
            // Küçük kutular (çanta, kumanda, düğme) tam nişan almadan da seçilebilsin diye.
            if (Current == null) Current = FindNearRay(t.position, t.forward);
            // Işın bir şey bulamadıysa (örn. yatağın kendisine bakılıyor): yakındaki, bakılan yöndeki saklanma yeri.
            if (Current == null) Current = HideSpot.FindLookedAt(t, 1.7f, 40f);
            // Elde yemek varken masaya bakılıyorsa (ışın sandalyeye vb. takılsa bile) "Put the food on the table".
            if (Current == null && FoodOnTable.Active != null && FoodOnTable.Active.LookedAt(t)) Current = FoodOnTable.Active;

            if (Current is ISecondaryInteractable secondary)
            {
                secondaryPrompt = secondary.SecondaryPrompt(this);
                if (!string.IsNullOrEmpty(secondaryPrompt) && GameInput.LockPressed())
                {
                    secondary.SecondaryInteract(this);
                    return;
                }
            }

            if (Current != null && !string.IsNullOrEmpty(Current.Prompt) && GameInput.InteractPressed())
            {
                Current.Interact(this);
            }
        }

        readonly Collider[] near = new Collider[96];

        IInteractable FindNearRay(Vector3 origin, Vector3 dir)
        {
            int n = Physics.OverlapSphereNonAlloc(origin, range + 0.3f, near, mask, QueryTriggerInteraction.Collide);
            IInteractable best = null;
            float bestScore = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var col = near[i];
                if (col == null || !col.enabled) continue;
                var candidate = col.GetComponentInParent<IInteractable>();
                if (candidate == null || string.IsNullOrEmpty(candidate.Prompt)) continue;
                if (candidate is Component comp && comp.GetComponentInParent<FirstPersonController>() != null) continue;
                Bounds b = col.bounds;
                if (b.Contains(origin)) continue; // içinde durulan büyük kutular ışın gibi sayılmaz
                // Işının, kutunun merkezine en yakın noktası; oradan kutunun en yakın noktası.
                float along = Mathf.Clamp(Vector3.Dot(b.center - origin, dir), 0f, range);
                Vector3 onRay = origin + dir * along;
                Vector3 q = ClosestOn(col, onRay);
                float t = Vector3.Dot(q - origin, dir);
                if (t <= 0.05f || t > range) continue;
                float off = Vector3.Distance(q, origin + dir * t);
                if (off > 0.09f + t * 0.07f) continue; // yaklaşık 4-6 derecelik koni
                // Arada katı bir şey var mı?
                Vector3 to = q - origin;
                if (Blocked(origin, to, candidate)) continue;
                float score = off / Mathf.Max(t, 0.3f);
                if (score < bestScore) { bestScore = score; best = candidate; }
            }
            return best;
        }

        readonly RaycastHit[] losHits = new RaycastHit[16];

        bool Blocked(Vector3 origin, Vector3 to, IInteractable candidate)
        {
            int n = Physics.RaycastNonAlloc(origin, to.normalized, losHits, to.magnitude - 0.04f, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = losHits[i].collider;
                if (IsOwn(c) || c.GetComponentInParent<IInteractable>() == candidate) continue;
                if (!IsStructure(c) && losHits[i].distance > to.magnitude - StepReach) continue;
                return true;
            }
            return false;
        }

        const float StepReach = 0.8f;

        bool Usable(IInteractable c) => c != null && (!string.IsNullOrEmpty(c.Prompt) ||
            (c is ISecondaryInteractable sec && !string.IsNullOrEmpty(sec.SecondaryPrompt(this))));

        /// <summary>Duvar/zemin/tavan gibi büyük yapı parçası mı (iki boyutu 1.5 m'den büyük)? Bunların arkası seçilmez.</summary>
        static bool IsStructure(Collider c)
        {
            Vector3 sz = c.bounds.size;
            int big = (sz.x > 1.5f ? 1 : 0) + (sz.y > 1.5f ? 1 : 0) + (sz.z > 1.5f ? 1 : 0);
            return big >= 2 || sz.y > 2.3f; // kısa duvar parçaları da (kapı yanındaki dar duvar) yüksektir
        }
        Transform ownRoot;

        bool IsOwn(Collider c)
        {
            if (c == null) return true;
            if (ownRoot == null)
            {
                var p = GetComponentInParent<FirstPersonController>();
                ownRoot = p != null ? p.transform : transform.root;
            }
            return c.transform.IsChildOf(ownRoot) || (cam != null && c.transform.IsChildOf(cam.transform));
        }

        static Vector3 ClosestOn(Collider col, Vector3 p)
        {
            if (col is BoxCollider || col is SphereCollider || col is CapsuleCollider || (col is MeshCollider mc && mc.convex))
                return col.ClosestPoint(p);
            return col.bounds.ClosestPoint(p);
        }

        class HitComparer : System.Collections.Generic.IComparer<RaycastHit>
        {
            public static readonly HitComparer Instance = new HitComparer();
            public int Compare(RaycastHit a, RaycastHit b) => a.distance.CompareTo(b.distance);
        }

        void OnGUI()
        {
            if (Cursor.lockState != CursorLockMode.Locked || GameState.InteractionBlocked) return;

            float cx = Screen.width * 0.5f;
            float cy = Screen.height * 0.5f;

            GUI.color = Current != null ? Color.white : new Color(1f, 1f, 1f, 0.35f);
            GUI.DrawTexture(new Rect(cx - 2f, cy - 2f, 4f, 4f), Texture2D.whiteTexture);
            GUI.color = Color.white;

            if (Current == null) return;

            if (promptStyle == null)
            {
                promptStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.UpperCenter,
                    fontSize = Mathf.Max(12, Mathf.RoundToInt(Screen.height / 36f))
                };
            }
            string text = string.IsNullOrEmpty(Current.Prompt) ? "" : "[E] " + Current.Prompt;
            // Her tuş kendi satırında; kutu ekranın genişliğine göre, yazı asla kesilmez.
            if (!string.IsNullOrEmpty(secondaryPrompt)) text += (text.Length > 0 ? "\n" : "") + "[R] " + secondaryPrompt;
            promptStyle.fontSize = Mathf.Max(12, Mathf.RoundToInt(Screen.height / 36f));
            promptStyle.wordWrap = false;
            promptStyle.clipping = TextClipping.Overflow;
            float w = Screen.width * 0.9f;
            float h = promptStyle.fontSize * 3.2f;
            GUI.Label(new Rect(cx - w * 0.5f, cy + 18f, w, h), text, promptStyle);
        }
    }
}
