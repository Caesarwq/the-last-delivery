using UnityEngine;

namespace TheLastDelivery.Characters
{
    /// <summary>
    /// Daniel'in yüz ifadesini değiştirir. PS2 oyunlarındaki gibi yüz dokusu değiştirilerek yapılır.
    /// Cold: varsayılan, ruhsuz ve soğuk bakış. Smile: güldüğünde, gözlerine ulaşmayan geniş ve korkutucu sırıtış.
    /// Kullanım: Daniel'in en üst objesine ekle, iki dokuyu Inspector'da ata.
    /// Koddan: GetComponent&lt;DanielFace&gt;().Set(DanielFace.Expression.Cold);
    /// </summary>
    public class DanielFace : MonoBehaviour
    {
        public enum Expression { Smile, Cold }

        public Texture2D smileTexture;
        public Texture2D coldTexture;
        public Expression startExpression = Expression.Cold;

        public Expression Current { get; private set; }

        Renderer[] renderers;
        MaterialPropertyBlock block;

        void Awake()
        {
            renderers = GetComponentsInChildren<SkinnedMeshRenderer>(true);
            block = new MaterialPropertyBlock();
            Set(startExpression);
        }

        public void Set(Expression expression)
        {
            Current = expression;
            var tex = expression == Expression.Cold ? coldTexture : smileTexture;
            if (tex == null || renderers == null) return;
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
