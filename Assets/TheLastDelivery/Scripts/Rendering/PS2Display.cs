using UnityEngine;
using UnityEngine.UI;

namespace TheLastDelivery
{
    /// <summary>
    /// PS2 görünümünün kalbi. Oyuncu kamerasını düşük çözünürlüklü bir RenderTexture'a çizdirir,
    /// sonra bu görüntüyü tam ekran bir UI resmi olarak, piksel piksel büyüterek ekrana basar.
    /// Ekrana basarken PS2Screen shader'ı renk azaltma, dithering, gren ve vinyet ekler.
    /// Bu bileşeni oyuncu kamerasına ekle. Sadece Play modunda çalışır.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class PS2Display : MonoBehaviour
    {
        [Header("Çözünürlük")]
        [Tooltip("Dikey piksel sayısı. Küçüldükçe pikseller büyür (eski konsol görünümü). 240 = belirgin pikseller, 448 = PS2 netliği.")]
        public int pixelHeight = 240;
        public int verticalResolution { get => pixelHeight; set => pixelHeight = value; }

        [Header("Ekran efekti")]
        public Shader screenShader;
        [Tooltip("Kanal başına renk kademesi. 32 = PS2'nin 16 bit modu gibi.")]
        [Range(2f, 256f)] public float colorLevels = 32f;
        [Range(0f, 1f)] public float ditherStrength = 0.6f;
        [Tooltip("Ekran kenarlarının kararması. 0.12 = çok hafif; kapı deliğinde geçici olarak 1 (tam daire).")]
        [Range(0f, 1f)] public float vignetteAmount = 0.12f;
        /// <summary>Kodun kullandığı ad (kapı deliği geçici olarak 1 yapar).</summary>
        public float vignette { get => vignetteAmount; set => vignetteAmount = value; }
        [Range(0f, 0.2f)] public float grain = 0.03f;
        [Range(0f, 0.5f)] public float scanlines = 0.06f;

        Camera cam;
        RenderTexture lowResTexture;
        Material screenMaterial;
        GameObject screenRoot;
        RawImage screenImage;
        int lastScreenWidth;
        int lastScreenHeight;
        int lastResolution;

        static readonly int ColorLevelsId = Shader.PropertyToID("_ColorLevels");
        static readonly int DitherId = Shader.PropertyToID("_DitherStrength");
        static readonly int VignetteId = Shader.PropertyToID("_Vignette");
        static readonly int GrainId = Shader.PropertyToID("_Grain");
        static readonly int ScanlinesId = Shader.PropertyToID("_Scanlines");
        static readonly int PeepholeId = Shader.PropertyToID("_Peephole");

        /// <summary>1 = kapı deliği görünümü (yuvarlak çerçeve, balık gözü). Peephole açar/kapatır.</summary>
        [System.NonSerialized] public float peephole;

        void OnEnable()
        {
            cam = GetComponent<Camera>();
            if (screenShader == null) screenShader = Shader.Find("TheLastDelivery/PS2Screen");
            if (screenShader != null) screenMaterial = new Material(screenShader);
            else Debug.LogWarning("PS2Display: 'TheLastDelivery/PS2Screen' shader'ı bulunamadı. Efektsiz devam ediliyor.");

            BuildScreen();
            RebuildTexture();
        }

        void OnDisable()
        {
            if (cam != null) cam.targetTexture = null;
            ReleaseTexture();
            if (screenRoot != null) Destroy(screenRoot);
            if (screenMaterial != null) Destroy(screenMaterial);
        }

        void LateUpdate()
        {
            if (Screen.width != lastScreenWidth || Screen.height != lastScreenHeight || verticalResolution != lastResolution)
            {
                RebuildTexture();
            }

            if (screenMaterial != null)
            {
                screenMaterial.SetFloat(ColorLevelsId, colorLevels);
                screenMaterial.SetFloat(DitherId, ditherStrength);
                screenMaterial.SetFloat(VignetteId, vignette);
                screenMaterial.SetFloat(GrainId, grain);
                screenMaterial.SetFloat(ScanlinesId, scanlines);
                screenMaterial.SetFloat(PeepholeId, peephole);
            }
        }

        void BuildScreen()
        {
            screenRoot = new GameObject("PS2 Screen");

            // Ekrana sadece UI'ı çizen, sahneyi görmeyen ikinci kamera.
            var screenCamera = screenRoot.AddComponent<Camera>();
            screenCamera.cullingMask = 0;
            screenCamera.clearFlags = CameraClearFlags.SolidColor;
            screenCamera.backgroundColor = Color.black;
            screenCamera.depth = cam.depth + 1f;
            screenCamera.useOcclusionCulling = false;

            var canvasObject = new GameObject("PS2 Screen Canvas");
            canvasObject.transform.SetParent(screenRoot.transform, false);
            var canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = -100; // Oyunun diğer arayüzleri bunun üstünde kalsın.

            var imageObject = new GameObject("Low Res Image");
            imageObject.transform.SetParent(canvasObject.transform, false);
            screenImage = imageObject.AddComponent<RawImage>();
            screenImage.raycastTarget = false;
            if (screenMaterial != null) screenImage.material = screenMaterial;

            RectTransform rect = screenImage.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        void RebuildTexture()
        {
            lastScreenWidth = Screen.width;
            lastScreenHeight = Screen.height;
            lastResolution = verticalResolution;

            int height = Mathf.Max(16, verticalResolution);
            float aspect = Screen.width / (float)Mathf.Max(1, Screen.height);
            int width = Mathf.Max(16, Mathf.RoundToInt(height * aspect));

            if (cam != null) cam.targetTexture = null;
            ReleaseTexture();

            lowResTexture = new RenderTexture(width, height, 24)
            {
                name = "PS2 Low Res",
                filterMode = FilterMode.Point,
                antiAliasing = 1,
                useMipMap = false
            };
            lowResTexture.Create();

            cam.targetTexture = lowResTexture;
            if (screenImage != null) screenImage.texture = lowResTexture;
        }

        void ReleaseTexture()
        {
            if (lowResTexture == null) return;
            lowResTexture.Release();
            Destroy(lowResTexture);
            lowResTexture = null;
        }
    }
}
