using System.Collections;
using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// 2. gece: rüzgâr Ethan'ın penceresini sertçe açar. Sabit cam gizlenir, yerine menteşeli iki kanat çıkar;
    /// kanatlar içeri savrulur, rüzgârla çarpar, içeri yağmur girer. E ile "Close the window": kanatlar kapanır,
    /// cam geri gelir. Oyun içinde kodla kurulur (sahneyi yeniden kurmak gerekmez).
    /// </summary>
    public class BangingWindow : MonoBehaviour, IInteractable
    {
        public bool IsOpen { get; private set; }
        public bool Busy { get; private set; }

        GameObject glass;
        Transform leftHinge, rightHinge;
        float openAngle, flap;
        AudioSource wind, bangSource;
        ParticleSystem rainIn;
        Vector3 center;
        float width, height;
        static Material frameMat, glassMat;

        public string Prompt => IsOpen && !Busy && !GameState.InteractionBlocked ? "Close the window" : null;

        /// <summary>Sahnedeki camı (adı ve x aralığıyla) bulur ve yerine açılabilir pencere kurar.</summary>
        public static BangingWindow Create(string glassName, float minX, float maxX, float minY)
        {
            GameObject found = null;
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (r.name != glassName) continue;
                Vector3 p = r.transform.position;
                if (p.x < minX || p.x > maxX || p.y < minY) continue;
                found = r.gameObject;
                break;
            }
            if (found == null)
            {
                Debug.LogWarning("The Last Delivery: BangingWindow camı bulamadı: " + glassName);
                return null;
            }
            var go = new GameObject("BangingWindow");
            go.transform.position = found.transform.position;
            var w = go.AddComponent<BangingWindow>();
            w.glass = found;
            w.Build();
            return w;
        }

        static Material Mat(Color c, bool transparent)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            var m = new Material(shader);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            m.color = c;
            if (transparent && m.HasProperty("_Surface"))
            {
                m.SetFloat("_Surface", 1f);
                m.SetFloat("_Blend", 0f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                m.SetInt("_ZWrite", 0);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            }
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", transparent ? 0.9f : 0.2f);
            return m;
        }

        Transform Block(Transform parent, Vector3 localPos, Vector3 size, Material m)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(parent, false);
            g.transform.localPosition = localPos;
            g.transform.localScale = size;
            g.GetComponent<Renderer>().sharedMaterial = m;
            return g.transform;
        }

        void Build()
        {
            if (frameMat == null) frameMat = Mat(new Color(0.88f, 0.88f, 0.86f), false);
            if (glassMat == null) glassMat = Mat(new Color(0.8f, 0.9f, 1f, 0.12f), true);
            var b = glass.GetComponent<Renderer>().bounds;
            center = b.center;
            width = b.size.x;
            height = b.size.y;
            float sashW = width * 0.5f;
            float z = center.z + 0.06f; // camın biraz içinde

            leftHinge = new GameObject("Sash_L_Hinge").transform;
            leftHinge.SetParent(transform, false);
            leftHinge.position = new Vector3(center.x - width * 0.5f, center.y, z);
            rightHinge = new GameObject("Sash_R_Hinge").transform;
            rightHinge.SetParent(transform, false);
            rightHinge.position = new Vector3(center.x + width * 0.5f, center.y, z);

            foreach (var (hinge, dir) in new[] { (leftHinge, 1f), (rightHinge, -1f) })
            {
                float cx = dir * sashW * 0.5f;
                Block(hinge, new Vector3(cx, 0f, 0f), new Vector3(sashW - 0.06f, height - 0.06f, 0.01f), glassMat);
                Block(hinge, new Vector3(cx, height * 0.5f - 0.025f, 0f), new Vector3(sashW, 0.05f, 0.04f), frameMat);
                Block(hinge, new Vector3(cx, -height * 0.5f + 0.025f, 0f), new Vector3(sashW, 0.05f, 0.04f), frameMat);
                Block(hinge, new Vector3(dir * 0.025f, 0f, 0f), new Vector3(0.05f, height, 0.04f), frameMat);
                Block(hinge, new Vector3(dir * (sashW - 0.025f), 0f, 0f), new Vector3(0.05f, height, 0.04f), frameMat);
                Block(hinge, new Vector3(cx, 0f, 0f), new Vector3(0.025f, height, 0.03f), frameMat); // ortadaki kayıt
            }
            SetSashes(0f);
            leftHinge.gameObject.SetActive(false);
            rightHinge.gameObject.SetActive(false);

            var box = gameObject.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.center = new Vector3(0f, 0f, 0.45f);
            box.size = new Vector3(width + 0.3f, height + 0.3f, 0.9f);

            wind = gameObject.AddComponent<AudioSource>();
            wind.clip = ProceduralSounds.Load("wind");
            wind.loop = true;
            wind.spatialBlend = 1f;
            wind.minDistance = 1.5f;
            wind.maxDistance = 14f;
            wind.volume = 0f;
            bangSource = gameObject.AddComponent<AudioSource>();
            bangSource.spatialBlend = 1f;
            bangSource.minDistance = 2f;
            bangSource.maxDistance = 25f;

            // İçeri savrulan yağmur damlaları.
            var psGo = new GameObject("RainIn");
            psGo.transform.SetParent(transform, false);
            psGo.transform.localPosition = new Vector3(0f, 0.2f, -0.05f);
            psGo.transform.rotation = Quaternion.LookRotation(new Vector3(0f, -0.35f, 1f));
            rainIn = psGo.AddComponent<ParticleSystem>();
            rainIn.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = rainIn.main;
            main.startLifetime = 0.7f;
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.5f, 4.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.008f, 0.018f);
            main.startColor = new Color(0.75f, 0.82f, 0.95f, 0.55f);
            main.gravityModifier = 0.6f;
            main.maxParticles = 600;
            main.playOnAwake = false;
            var emission = rainIn.emission;
            emission.rateOverTime = 220f;
            var shape = rainIn.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(width * 0.9f, height * 0.8f, 0.05f);
            var renderer = psGo.GetComponent<ParticleSystemRenderer>();
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            renderer.sharedMaterial = new Material(shader) { color = new Color(0.75f, 0.82f, 0.95f, 0.55f) };
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.lengthScale = 3f;
        }

        void SetSashes(float angle)
        {
            leftHinge.localRotation = Quaternion.Euler(0f, -angle, 0f);
            rightHinge.localRotation = Quaternion.Euler(0f, angle * 0.92f, 0f);
        }

        void Bang(float volume)
        {
            var clip = ProceduralSounds.Load("door_close");
            if (clip != null) bangSource.PlayOneShot(clip, volume);
        }

        /// <summary>Rüzgâr pencereyi sertçe açar (cam kanatlara dönüşür).</summary>
        public IEnumerator BlowOpen()
        {
            if (IsOpen) yield break;
            Busy = true;
            glass.SetActive(false);
            leftHinge.gameObject.SetActive(true);
            rightHinge.gameObject.SetActive(true);
            if (wind.clip != null) wind.Play();
            Bang(1f);
            rainIn.Play();
            // Hızla savrulur, duvara çarpıp geri seker.
            float[] keys = { 0f, 78f, 52f, 64f, 58f };
            float[] times = { 0f, 0.18f, 0.32f, 0.45f, 0.6f };
            for (int i = 1; i < keys.Length; i++)
            {
                for (float t = 0f; t < times[i] - times[i - 1]; t += Time.deltaTime)
                {
                    openAngle = Mathf.Lerp(keys[i - 1], keys[i], t / (times[i] - times[i - 1]));
                    SetSashes(openAngle);
                    yield return null;
                }
            }
            openAngle = keys[keys.Length - 1];
            IsOpen = true;
            Busy = false;
        }

        public void Interact(Interactor interactor)
        {
            if (!IsOpen || Busy) return;
            StartCoroutine(Close());
        }

        IEnumerator Close()
        {
            Busy = true;
            FirstPersonHands.Reach(leftHinge.position + leftHinge.rotation * new Vector3(width * 0.4f, 0f, 0f), 0f, 0.6f);
            float from = openAngle + flap;
            for (float t = 0f; t < 0.9f; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / 0.9f);
                SetSashes(Mathf.Lerp(from, 0f, k));
                wind.volume = Mathf.Lerp(wind.volume, 0f, Time.deltaTime * 4f);
                yield return null;
            }
            SetSashes(0f);
            Bang(0.5f);
            var latch = ProceduralSounds.Load("lock");
            if (latch != null) bangSource.PlayOneShot(latch, 0.6f);
            rainIn.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            wind.Stop();
            glass.SetActive(true);
            leftHinge.gameObject.SetActive(false);
            rightHinge.gameObject.SetActive(false);
            IsOpen = false;
            Busy = false;
        }

        /// <summary>Test kısayolu (F2): pencereyi anında kapatır.</summary>
        public void CloseNow()
        {
            StopAllCoroutines();
            SetSashes(0f);
            rainIn.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            wind.Stop();
            glass.SetActive(true);
            leftHinge.gameObject.SetActive(false);
            rightHinge.gameObject.SetActive(false);
            IsOpen = false;
            Busy = false;
        }

        void Update()
        {
            if (!IsOpen || Busy) return;
            // Rüzgâr kanatları sallar, ara sıra sertçe çarpar.
            float gust = Mathf.PerlinNoise(Time.time * 0.9f, 3.1f);
            flap = Mathf.Sin(Time.time * 5.5f) * 4f * gust + (gust - 0.5f) * 18f;
            SetSashes(openAngle + flap);
            wind.volume = Mathf.Lerp(wind.volume, 0.55f + gust * 0.45f, Time.deltaTime * 2f);
            if (gust > 0.78f && Random.value < Time.deltaTime * 1.2f) Bang(0.35f + gust * 0.3f);
        }
    }
}
