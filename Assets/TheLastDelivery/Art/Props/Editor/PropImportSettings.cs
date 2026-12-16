using UnityEditor;
using UnityEngine;

namespace TheLastDelivery.EditorTools
{
    /// <summary>
    /// Assets/TheLastDelivery/Art/Props içindeki eşya modellerini ayarlar.
    /// Malzeme adları "doku@RRGGBB" biçiminde gelir (ör. "tex_fabric@9a9ca2"):
    /// doku Art/Props/Textures veya Art/Textures klasöründen bulunur, renk _BaseColor olarak uygulanır.
    /// "plain@RRGGBB" dokusuz düz renktir. "glassclear@RRGGBB" yarı saydam camdır. Ekran dokuları (screen_monitor) hafifçe ışık verir.
    /// </summary>
    public class PropImportSettings : AssetPostprocessor
    {
        const string Folder = "Assets/TheLastDelivery/Art/Props/";

        // Sürüm artınca Unity bu klasördeki dosyaları bu ayarlarla yeniden içe aktarır.
        public override uint GetVersion() => 3;

        bool InFolder => assetPath.Replace('\\', '/').StartsWith(Folder);

        void OnPreprocessModel()
        {
            if (!InFolder || !assetImporter.importSettingsMissing) return;
            var mi = (ModelImporter)assetImporter;
            mi.animationType = ModelImporterAnimationType.None;
            mi.importAnimation = false;
            mi.importCameras = false;
            mi.importLights = false;
            mi.importBlendShapes = false;
        }

        void OnPostprocessMaterial(Material material)
        {
            if (!InFolder) return;
            string name = material.name;
            string tex = name, hex = null;
            int at = name.IndexOf('@');
            if (at >= 0) { tex = name.Substring(0, at); hex = name.Substring(at + 1); }

            Texture2D t = null;
            if (tex != "plain")
            {
                t = AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + "Textures/" + tex + ".png");
                if (t == null) t = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/TheLastDelivery/Art/Textures/" + tex + ".png");
            }
            Color c = Color.white;
            if (hex != null && hex.Length >= 6) ColorUtility.TryParseHtmlString("#" + hex.Substring(0, 6), out c);

            if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", t);
            if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", t);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", c);
            if (material.HasProperty("_Color")) material.SetColor("_Color", c);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0f);
            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", 0f);

            if (tex == "glassclear")
            {
                // URP Lit, transparent glass
                c.a = 0.25f;
                if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", c);
                if (material.HasProperty("_Surface")) material.SetFloat("_Surface", 1f);
                if (material.HasProperty("_Blend")) material.SetFloat("_Blend", 0f);
                material.SetOverrideTag("RenderType", "Transparent");
                material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                material.SetInt("_ZWrite", 0);
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.8f);
            }

            if (tex == "screen_monitor" && t != null && material.HasProperty("_EmissionColor"))
            {
                material.EnableKeyword("_EMISSION");
                material.SetTexture("_EmissionMap", t);
                material.SetColor("_EmissionColor", Color.white * 0.8f);
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
        }
    }
}
