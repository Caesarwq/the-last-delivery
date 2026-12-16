using UnityEngine;

namespace TheLastDelivery.Characters
{
    /// <summary>
    /// Daniel'in yüz ifadesi. İki parça birlikte çalışır:
    ///  - "Smile" blendshape'i (yanaklar şişer, ağız açılır, dişler öne çıkar)
    ///  - yüz dokusu (Cold: ağır kapaklı ruhsuz bakış, Smile: dişler, yukarı kaymış gözler, kırışıklar)
    /// Cold varsayılandır. Smile'a geçiş yavaşça olur (smileSeconds); istersen anında: Set(..., true).
    /// Koddan: GetComponent&lt;DanielFace&gt;().Set(DanielFace.Expression.Smile);
    /// </summary>
    public class DanielFace : MonoBehaviour
    {
        public enum Expression { Smile, Cold }

        public Texture2D smileTexture;
        public Texture2D coldTexture;
        public Expression startExpression = Expression.Cold;
        [Tooltip("Sırıtışın yayılma süresi (saniye). Yavaş = daha ürkütücü.")]
        public float smileSeconds = 1.6f;
        [Tooltip("Sırıtıştan normale dönüş süresi (saniye).")]
        public float unsmileSeconds = 0.35f;
        public string blendShapeName = "Smile";

        public Expression Current { get; private set; }
        public float SmileAmount => weight;

        SkinnedMeshRenderer[] renderers;
        int[] shapeIndex;
        MaterialPropertyBlock block;
        float weight, target;
        bool smileTexOn;

        void Awake()
        {
            renderers = GetComponentsInChildren<SkinnedMeshRenderer>(true);
            shapeIndex = new int[renderers.Length];
            for (int i = 0; i < renderers.Length; i++)
                shapeIndex[i] = renderers[i].sharedMesh != null ? renderers[i].sharedMesh.GetBlendShapeIndex(blendShapeName) : -1;
            block = new MaterialPropertyBlock();
            Set(startExpression, true);
        }

        public void Set(Expression expression) => Set(expression, false);

        public void Set(Expression expression, bool instant)
        {
            Current = expression;
            target = expression == Expression.Smile ? 1f : 0f;
            if (instant) weight = target;
            Apply(true);
        }

        void Update()
        {
            if (Mathf.Approximately(weight, target)) return;
            float dur = target > weight ? smileSeconds : unsmileSeconds;
            weight = Mathf.MoveTowards(weight, target, Time.deltaTime / Mathf.Max(0.01f, dur));
            Apply(false);
        }

        void Apply(bool force)
        {
            if (renderers == null) return;
            // ağız açılmaya başlayınca dişli dokuya geç
            bool wantSmileTex = weight > 0.15f;
            for (int i = 0; i < renderers.Length; i++)
                if (shapeIndex[i] >= 0) renderers[i].SetBlendShapeWeight(shapeIndex[i], weight * 100f);
            if (!force && wantSmileTex == smileTexOn) return;
            smileTexOn = wantSmileTex;
            var tex = wantSmileTex ? smileTexture : coldTexture;
            if (tex == null) return;
            foreach (var r in renderers)
            {
                r.GetPropertyBlock(block);
                block.SetTexture("_BaseMap", tex);
                block.SetTexture("_MainTex", tex);
                r.SetPropertyBlock(block);
            }
        }
    }
}
