using System.Collections;
using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Görünür yağmur ve şimşek.
    /// Kameranın üstünde geniş bir alanda yağmur çizgileri düşer; çatıya ve zemine çarpınca söner ve küçük sıçrama yapar,
    /// bu yüzden ev içinde yağmur görünmez ama pencereden dışarısı yağmurlu görünür.
    /// Şimşek: ay ışığı ve ortam ışığı bir an parlayıp titrer; gök gürültüsü sesi biraz sonra gelir (AudioDirector).
    /// AudioDirector gecenin yağmur miktarıyla kendisi kurar; sahneyi yeniden kurmak gerekmez.
    /// </summary>
    public class RainFX : MonoBehaviour
    {
        public static RainFX Instance { get; private set; }

        [Tooltip("Saniyede düşen damla sayısı.")]
        public float dropsPerSecond = 2500f;
        public float fallSpeed = 13f;
        [Tooltip("Rüzgârın yağmuru yana eğmesi (m/sn).")]
        public Vector3 wind = new Vector3(-1.6f, 0f, 0.8f);
        public float areaSize = 36f;
        public float heightAboveCamera = 13f;
        public Color dropColor = new Color(0.6f, 0.65f, 0.72f, 0.45f);

        ParticleSystem rain, splash;
        ParticleSystem.Particle[] buffer;
        // Çatıların altı (çatılarda çarpışma kutusu yok): bu kutulara giren damla anında söner.
        readonly System.Collections.Generic.List<Bounds> shelters = new System.Collections.Generic.List<Bounds>();
        Transform follow;
        Light moon;
        float moonBase;
        Color ambientBase, fogBase;
        bool flashing;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Instance = null;

        /// <summary>Sahnede yağmur yoksa kurar. amount: 0 = yok, 1 = sağanak.</summary>
        public static RainFX Ensure(float amount)
        {
            if (Instance == null)
            {
                var go = new GameObject("RainFX");
                Instance = go.AddComponent<RainFX>();
            }
            Instance.SetAmount(amount);
            return Instance;
        }

        /// <summary>Şimşek çakar (ekran bir an aydınlanır).</summary>
        public static void Flash()
        {
            if (Instance != null && !Instance.flashing) Instance.StartCoroutine(Instance.FlashRoutine());
        }

        void Awake()
        {
            Instance = this;
            BuildRain();
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (l.type != LightType.Directional) continue;
                if (moon == null || l.name.Contains("Moon")) moon = l;
            }
            if (moon != null) moonBase = moon.intensity;
            FindShelters();
            ambientBase = RenderSettings.ambientLight;
            fogBase = RenderSettings.fogColor;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (flashing) RestoreLight();
        }

        public void SetAmount(float amount)
        {
            if (rain == null) return;
            var emission = rain.emission;
            emission.rateOverTime = dropsPerSecond * Mathf.Clamp01(amount);
            if (amount <= 0f) rain.Stop();
            else if (!rain.isPlaying) rain.Play();
        }

        void LateUpdate()
        {
            if (follow == null && Camera.main != null) follow = Camera.main.transform;
            if (follow == null) return;
            // Bulut alanı kamerayla gider; damlalar dünya uzayında kalır (kamera dönünce yağmur sürüklenmez).
            Vector3 p = follow.position;
            transform.position = new Vector3(p.x - wind.x * 0.5f, p.y + heightAboveCamera, p.z - wind.z * 0.5f);
            KillSheltered();
        }

        /// <summary>Sahnedeki çatıları bulur (adı Roof ile biten objeler). Çatının altındaki hacim yağmursuzdur.</summary>
        void FindShelters()
        {
            shelters.Clear();
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!r.name.EndsWith("Roof") || r is ParticleSystemRenderer) continue;
                var b = r.bounds;
                if (b.size.x < 2f || b.size.z < 2f) continue; // arabanın tavanı gibi küçükler değil
                // Saçak hizasının biraz üstüne kadar: çatının içinde kalan damlalar zaten görünmez.
                float top = b.min.y + 0.25f;
                var shelter = new Bounds();
                shelter.SetMinMax(new Vector3(b.min.x - 0.1f, -20f, b.min.z - 0.1f), new Vector3(b.max.x + 0.1f, top, b.max.z + 0.1f));
                shelters.Add(shelter);
            }
        }

        void KillSheltered()
        {
            if (rain == null || shelters.Count == 0) return;
            int max = rain.main.maxParticles;
            if (buffer == null || buffer.Length < max) buffer = new ParticleSystem.Particle[max];
            int count = rain.GetParticles(buffer);
            bool changed = false;
            for (int i = 0; i < count; i++)
            {
                Vector3 p = buffer[i].position;
                for (int s = 0; s < shelters.Count; s++)
                {
                    if (!shelters[s].Contains(p)) continue;
                    buffer[i].remainingLifetime = -1f;
                    changed = true;
                    break;
                }
            }
            if (changed) rain.SetParticles(buffer, count);
        }

        // ---------------------------------------------------------------- Kurulum

        void BuildRain()
        {
            var material = MakeMaterial(MakeStreakTexture());

            rain = gameObject.AddComponent<ParticleSystem>();
            rain.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = rain.main;
            main.loop = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            float life = (heightAboveCamera + 6f) / fallSpeed;
            main.startLifetime = life;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.05f);
            main.startColor = dropColor;
            main.maxParticles = 9000;
            main.gravityModifier = 0f;

            var shape = rain.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(areaSize, 0.5f, areaSize);

            var velocity = rain.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(wind.x * 0.8f, wind.x * 1.2f);
            velocity.y = new ParticleSystem.MinMaxCurve(-fallSpeed * 1.1f, -fallSpeed * 0.9f);
            velocity.z = new ParticleSystem.MinMaxCurve(wind.z * 0.8f, wind.z * 1.2f);

            // Çatıya, duvara, zemine çarpan damla söner: ev içine yağmur girmez.
            var collision = rain.collision;
            collision.enabled = true;
            collision.type = ParticleSystemCollisionType.World;
            collision.mode = ParticleSystemCollisionMode.Collision3D;
            collision.quality = ParticleSystemCollisionQuality.High;
            collision.dampen = 1f;
            collision.bounce = 0f;
            collision.lifetimeLoss = 1f;
            collision.radiusScale = 0.1f;
            collision.collidesWith = ~(1 << 2); // Ignore Raycast hariç her şey
            collision.enableDynamicColliders = false;

            var renderer = GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.lengthScale = 2f;
            renderer.velocityScale = 0.045f;
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            // Yere düşünce küçük sıçrama.
            var splashGo = new GameObject("Splash");
            splashGo.transform.SetParent(transform, false);
            splash = splashGo.AddComponent<ParticleSystem>();
            splash.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var sMain = splash.main;
            sMain.playOnAwake = false;
            sMain.loop = false;
            sMain.simulationSpace = ParticleSystemSimulationSpace.World;
            sMain.startLifetime = new ParticleSystem.MinMaxCurve(0.15f, 0.3f);
            sMain.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.4f);
            sMain.startSize = new ParticleSystem.MinMaxCurve(0.015f, 0.03f);
            sMain.startColor = new Color(dropColor.r, dropColor.g, dropColor.b, dropColor.a * 0.8f);
            sMain.gravityModifier = 1.5f;
            sMain.maxParticles = 4000;
            var sEmission = splash.emission;
            sEmission.rateOverTime = 0f;
            sEmission.SetBursts(new[] { new ParticleSystem.Burst(0f, 1, 3) });
            var sShape = splash.shape;
            sShape.shapeType = ParticleSystemShapeType.Sphere;
            sShape.radius = 0.02f;
            var sRenderer = splashGo.GetComponent<ParticleSystemRenderer>();
            sRenderer.renderMode = ParticleSystemRenderMode.Billboard;
            sRenderer.sharedMaterial = material;
            sRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var sub = rain.subEmitters;
            sub.enabled = true;
            sub.AddSubEmitter(splash, ParticleSystemSubEmitterType.Collision, ParticleSystemSubEmitterProperties.InheritNothing, 0.35f);

            rain.Play();
        }

        static Texture2D MakeStreakTexture()
        {
            const int w = 8, h = 32;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float cx = 1f - Mathf.Abs((x + 0.5f) / w * 2f - 1f);
                float cy = Mathf.Sin((y + 0.5f) / h * Mathf.PI);
                float a = Mathf.Pow(cx, 1.5f) * cy;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            tex.Apply();
            return tex;
        }

        static Material MakeMaterial(Texture2D tex)
        {
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            var m = new Material(shader) { name = "Rain (runtime)" };
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            m.mainTexture = tex;
            if (m.HasProperty("_Surface"))
            {
                // URP parçacık: saydam, alfa karışımı, derinliğe yazmaz.
                m.SetFloat("_Surface", 1f);
                m.SetFloat("_Blend", 0f);
                m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0f);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            }
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
            return m;
        }

        // ---------------------------------------------------------------- Şimşek

        IEnumerator FlashRoutine()
        {
            flashing = true;
            // Çakma deseni: parla, sön, tekrar parla, yavaşça sön.
            float[] pattern = { 1f, 0.15f, 0.8f, 0.05f, 0.55f };
            float[] holds = { 0.06f, 0.07f, 0.09f, 0.05f, 0.12f };
            int flashes = Random.Range(3, pattern.Length + 1);
            for (int i = 0; i < flashes; i++)
            {
                SetFlash(pattern[i]);
                yield return new WaitForSeconds(holds[i]);
            }
            float t = 0f;
            float from = pattern[flashes - 1];
            while (t < 0.35f)
            {
                t += Time.deltaTime;
                SetFlash(Mathf.Lerp(from, 0f, t / 0.35f));
                yield return null;
            }
            RestoreLight();
            flashing = false;
        }

        void SetFlash(float k)
        {
            if (moon != null) moon.intensity = Mathf.Lerp(moonBase, 2.2f, k);
            RenderSettings.ambientLight = Color.Lerp(ambientBase, new Color(0.55f, 0.6f, 0.75f), k);
            RenderSettings.fogColor = Color.Lerp(fogBase, new Color(0.45f, 0.5f, 0.62f), k * 0.8f);
        }

        void RestoreLight()
        {
            if (moon != null) moon.intensity = moonBase;
            RenderSettings.ambientLight = ambientBase;
            RenderSettings.fogColor = fogBase;
        }
    }
}
