using UnityEditor;
using UnityEngine;

namespace TheLastDelivery.EditorTools
{
    /// <summary>
    /// Assets/TheLastDelivery/Art klasörüne konan her dokuyu otomatik olarak PS2 tarzına ayarlar:
    /// piksel filtresi (Point), en fazla 256x256 boyut, mipmap kapalı.
    /// </summary>
    public class PS2TextureImporter : AssetPostprocessor
    {
        const string ArtFolder = "Assets/TheLastDelivery/Art/";

        // Sürüm artınca Unity bu klasördeki dosyaları bu ayarlarla yeniden içe aktarır.
        public override uint GetVersion() => 3;

        void OnPreprocessTexture()
        {
            if (!assetPath.Replace('\\', '/').StartsWith(ArtFolder)) return;

            var importer = (TextureImporter)assetImporter;
            importer.filterMode = FilterMode.Point;
            importer.maxTextureSize = Mathf.Min(importer.maxTextureSize, 256);
            importer.mipmapEnabled = false;
            importer.textureCompression = TextureImporterCompression.Compressed;
        }
    }
}
