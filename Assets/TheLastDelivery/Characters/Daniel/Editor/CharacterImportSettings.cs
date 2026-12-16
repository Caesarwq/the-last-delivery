using UnityEditor;
using UnityEngine;

namespace TheLastDelivery.EditorTools
{
    /// <summary>
    /// Assets/TheLastDelivery/Characters klasörüne konan modelleri ve dokuları otomatik ayarlar.
    /// - FBX: Rig = Humanoid (Mixamo animasyonları doğrudan çalışsın diye), avatar modelden oluşturulur.
    /// - Doku: piksel filtresi (Point), en fazla 512x512, mipmap kapalı (PS2 görünümü).
    /// - Blendshape'ler (Daniel'in "Smile" sırıtışı) her zaman içeri alınır.
    /// - Daniel_Mat malzemesine Daniel'in dokusu bağlanır.
    /// Ayarlar sadece dosya İLK kez içeri alınırken uygulanır; sonradan Inspector'dan değiştirebilirsin.
    /// </summary>
    public class CharacterImportSettings : AssetPostprocessor
    {
        const string Folder = "Assets/TheLastDelivery/Characters/";
        const string DanielAtlas = "Assets/TheLastDelivery/Characters/Daniel/Textures/Daniel_Albedo_Cold.png";

        bool InFolder => assetPath.Replace('\\', '/').StartsWith(Folder);

        void OnPreprocessModel()
        {
            if (!InFolder) return;
            var mi = (ModelImporter)assetImporter;
            // Daniel v3: sırıtış "Smile" blendshape'i ile yapılıyor, her zaman içeri alınmalı
            mi.importBlendShapes = true;
            if (!assetImporter.importSettingsMissing) return;
            mi.animationType = ModelImporterAnimationType.Human;
            mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            mi.importCameras = false;
            mi.importLights = false;
        }

        void OnPreprocessTexture()
        {
            if (!InFolder || !assetImporter.importSettingsMissing) return;
            var ti = (TextureImporter)assetImporter;
            ti.filterMode = FilterMode.Point;
            ti.maxTextureSize = 512;
            ti.mipmapEnabled = false;
            ti.textureCompression = TextureImporterCompression.Compressed;
        }

        void OnPostprocessMaterial(Material material)
        {
            if (!InFolder || material.name != "Daniel_Mat") return;
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(DanielAtlas);
            if (tex == null) return; // Unity dokuyu adından da bulur; bulamazsa KURULUM'daki elle yöntem
            if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", tex);
            if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", tex);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", Color.white);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0f);
        }
    }
}
