using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Gecenin sesleri: arka planda hafif fon müziği (sakin + gergin katman), yağmur/rüzgâr, evin içindeki uğultu ve gök gürültüsü.
    /// Gerilim (0-1) yükselince gergin katman açılır: bilinmeyen numaradan mesaj, Daniel'in gelişi, kapıya vurulması...
    /// Ev içindeyken yağmur boğuk, dışarı çıkınca net duyulur.
    /// </summary>
    public class AudioDirector : MonoBehaviour
    {
        public static AudioDirector Instance { get; private set; }

        [Header("Ses seviyeleri")]
        [Range(0f, 1f)] public float musicVolume = 0.22f;
        [Range(0f, 1f)] public float ambienceVolume = 0.85f;
        [Tooltip("Gergin müziğin seviyesi (korku anında baskın olsun diye sakin müzikten yüksek).")]
        [Range(0f, 1f)] public float tenseMusicVolume = 0.5f;
        [Range(0f, 1f)] public float stingVolume = 0.6f;

        [Header("Ev sınırları (içeride mi?)")]
        public Vector3 houseMin = new Vector3(-6f, -3.5f, 0f);
        public Vector3 houseMax = new Vector3(10f, 6.5f, 11f);

        [Header("Korku anı (Mert): önce müzik tamamen susar, sonra olay bitene kadar gergin müzik")]
        [Tooltip("Korku anı başlayınca müziğin tamamen sustuğu süre (saniye).")]
        public float silenceSeconds = 2f;

        [Header("Gerilim (sadece okuma)")]
        [SerializeField] float tension;
        float baseTension, spike, spikeHold, holdLevel;
        readonly System.Collections.Generic.HashSet<string> scares = new System.Collections.Generic.HashSet<string>();
        float silenceLeft, scareTimer;
        bool tenseRestarted;
        bool Scared => scares.Count > 0 || scareTimer > 0f;

        AudioSource calm, tense, rainIn, rainOut, room, stings;
        Transform listener;
        float thunderTimer;
        int night;

        public float Tension => tension;

        // Domain reload kapalıyken bir önceki Play'in yöneticisi statikte kalmasın.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Instance = null; autoLightning = true; }

        void Awake()
        {
            Instance = this;
            // Domain reload kapalı: önceki Play'den kalan genel ses durumu (duraklatma, sessiz) sıfırlanır.
            AudioListener.pause = false;
            AudioListener.volume = 1f;
            EnsureListener();
        }

        /// <summary>Sahnede açık bir AudioListener yoksa (kamera değiştiyse vb.) ana kameraya ekler.</summary>
        static void EnsureListener()
        {
            foreach (var l in FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
                if (l.isActiveAndEnabled) return;
            var cam = Camera.main;
            if (cam != null) cam.gameObject.AddComponent<AudioListener>();
        }

        float watchdog;

        /// <summary>
        /// Döngü seslerini kontrol eder: ses verisi boşaltılmışsa yeniden yükler, durmuşsa yeniden başlatır.
        /// (Bazen Play'e basınca hiç ses gelmiyordu; bu her iki saniyede bir kendini düzeltir.)
        /// </summary>
        void Watchdog()
        {
            watchdog -= Time.unscaledDeltaTime;
            if (watchdog > 0f) return;
            watchdog = 2f;
            if (AudioListener.pause) AudioListener.pause = false;
            EnsureListener();
            foreach (var s in new[] { calm, tense, rainOut, rainIn, room })
            {
                if (s == null || s.clip == null) continue;
                if (s.clip.loadState == AudioDataLoadState.Unloaded || s.clip.loadState == AudioDataLoadState.Failed) s.clip.LoadAudioData();
                if (s.clip.loadState == AudioDataLoadState.Loaded && !s.isPlaying) s.Play();
            }
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Start()
        {
            night = Mathf.Clamp(NightState.Night, 0, 2);
            calm = Loop("Music_Calm", ProceduralSounds.Load("music_calm"));
            tense = Loop("Music_Tense", ProceduralSounds.Load("music_tense"));
            // İki müzik katmanı aynı anda başlar, böylece birbirine uyumlu kalır.
            if (calm.clip != null) calm.Play();
            if (tense.clip != null) { tense.timeSamples = 0; tense.Play(); }

            // Her gece yağmur yağar (sesi ve görüntüsü birlikte): 1. gece hafif, 2. gece orta, 3. gece (cuma) sağanak ve şimşek.
            string outside = night == 2 ? "rain_outside" : "rain_light";
            rainOut = Loop("Ambience_Outside", ProceduralSounds.Load(outside));
            rainIn = Loop("Ambience_Inside", ProceduralSounds.Load("rain_inside"));
            room = Loop("RoomTone", ProceduralSounds.Load("room_tone"));
            foreach (var s in new[] { rainOut, rainIn, room }) if (s.clip != null) s.Play();

            stings = gameObject.AddComponent<AudioSource>();
            stings.playOnAwake = false;
            stings.spatialBlend = 0f;

            // Görünen yağmur: bir hata olsa bile sesler etkilenmesin.
            try { RainFX.Ensure(RainAmount); }
            catch (System.Exception e) { Debug.LogException(e); }

            baseTension = night == 2 ? 0.12f : 0f;
            thunderTimer = Random.Range(15f, 35f);

            var phone = PhoneSystem.Instance != null ? PhoneSystem.Instance : FindAnyObjectByType<PhoneSystem>();
            if (phone != null) phone.MessageReceived += (c, m) => OnMessage(phone, c);

            // Ayak sesleri: Ethan ve Daniel.
            var player = FindAnyObjectByType<FirstPersonController>();
            if (player != null && player.GetComponent<Footsteps>() == null) player.gameObject.AddComponent<Footsteps>();
            foreach (var daniel in FindObjectsByType<DanielNPC>(FindObjectsSortMode.None))
            {
                if (daniel.GetComponent<Footsteps>() != null) continue;
                var steps = daniel.gameObject.AddComponent<Footsteps>();
                steps.volume = 0.55f;
                steps.pitch = 0.88f;
                steps.spatial = true;
            }
        }

        AudioSource Loop(string name, AudioClip clip)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            s.clip = clip;
            s.loop = true;
            s.playOnAwake = false;
            s.spatialBlend = 0f;
            s.volume = 0f;
            return s;
        }

        void OnMessage(PhoneSystem phone, Conversation conversation)
        {
            if (conversation == null) return;
            string from = conversation.contact;
            bool known = phone.contacts.Contains(from) || from == phone.deliveryAppName;
            if (known) return;
            // Bilinmeyen numara: ani gerilim.
            PlaySting(ProceduralSounds.StingUnknown, 1f);
            Spike(1f, 30f);
            ScareFor(30f);
        }

        // ---------------------------------------------------------------- Gerilim API'si

        /// <summary>Kısa süreli gerilim: level'e çıkar, hold saniye kalır, sonra yavaşça söner.</summary>
        public static void Spike(float level, float hold)
        {
            var d = Instance;
            if (d == null) return;
            if (level >= d.spike) { d.spike = level; d.spikeHold = hold; }
            else d.spikeHold = Mathf.Max(d.spikeHold, hold * 0.5f);
        }

        /// <summary>Kalıcı taban gerilimi (örn. Daniel'in arabası karşıda park etmiş).</summary>
        public static void SetBaseTension(float level)
        {
            if (Instance != null) Instance.baseTension = level;
        }

        /// <summary>Kapı önünde beklerken gerilimi sabit tutar; 0 verince bırakır.</summary>
        public static void Hold(float level)
        {
            if (Instance != null) Instance.holdLevel = level;
        }

        /// <summary>
        /// Korku anı başlar (zil, kapıya vurma...): müzik 2 sn tamamen susar, sonra gergin müzik başlar ve
        /// aynı anahtarla EndScare çağrılana kadar sürer. Birden çok olay üst üste binebilir.
        /// </summary>
        public static void BeginScare(string key)
        {
            var d = Instance;
            if (d == null) return;
            if (!d.Scared) d.StartSilence();
            d.scares.Add(key);
        }

        public static void EndScare(string key)
        {
            if (Instance != null) Instance.scares.Remove(key);
        }

        /// <summary>Belli bir süre süren korku anı (örn. bilinmeyen numaradan mesaj).</summary>
        public static void ScareFor(float seconds)
        {
            var d = Instance;
            if (d == null) return;
            if (!d.Scared) d.StartSilence();
            d.scareTimer = Mathf.Max(d.scareTimer, seconds);
        }

        void StartSilence()
        {
            silenceLeft = silenceSeconds;
            tenseRestarted = false;
        }

        public static void PlaySting(AudioClip clip, float volume = 1f)
        {
            var d = Instance;
            if (d == null || clip == null || d.stings == null) return;
            d.stings.PlayOneShot(clip, d.stingVolume * volume);
        }

        // ---------------------------------------------------------------- Karışım

        void Update()
        {
            Watchdog();
            if (calm == null || tense == null || rainIn == null || rainOut == null || room == null) return;
            float dt = Time.deltaTime;
            if (spikeHold > 0f) spikeHold -= dt;
            else spike = Mathf.MoveTowards(spike, 0f, dt / 12f);

            float target = Mathf.Max(baseTension, Mathf.Max(spike, holdLevel));
            // Yükselirken hızlı, inerken yavaş.
            tension = Mathf.MoveTowards(tension, target, dt * (target > tension ? 0.6f : 0.05f));

            if (scareTimer > 0f) scareTimer -= dt;
            float calmTarget, tenseTarget, calmRate, tenseRate;
            if (Scared)
            {
                if (silenceLeft > 0f)
                {
                    // Önce tam sessizlik: müzik çok hızlı kesilir.
                    silenceLeft -= dt;
                    calmTarget = tenseTarget = 0f;
                    calmRate = musicVolume / 0.2f;
                    tenseRate = tenseMusicVolume / 0.2f;
                }
                else
                {
                    // Sessizliğin ardından gergin müzik baştan başlar ve olay bitene kadar sürer.
                    if (!tenseRestarted && tense.clip != null) { tense.timeSamples = 0; tenseRestarted = true; }
                    calmTarget = 0f;
                    tenseTarget = tenseMusicVolume;
                    calmRate = musicVolume / 0.5f;
                    tenseRate = tenseMusicVolume / 1.2f;
                }
            }
            else
            {
                // Normal: sakin ve gergin katman gerilime göre karışır; korku anından sonra yavaşça normale döner.
                calmTarget = musicVolume * Mathf.Lerp(1f, 0.25f, tension) * 0.8f;
                tenseTarget = tenseMusicVolume * Mathf.SmoothStep(0f, 1f, tension);
                calmRate = musicVolume / 4f;
                tenseRate = tenseMusicVolume / (tense.volume > tenseTarget ? 5f : 1f);
            }
            calm.volume = Mathf.MoveTowards(calm.volume, calmTarget, calmRate * dt);
            tense.volume = Mathf.MoveTowards(tense.volume, tenseTarget, tenseRate * dt);

            if (listener == null && Camera.main != null) listener = Camera.main.transform;
            bool inside = listener == null || IsInside(listener.position);
            float k = 1f - Mathf.Exp(-dt * 3f);
            float rainAmount = RainAmount;
            rainIn.volume = Mathf.Lerp(rainIn.volume, inside ? ambienceVolume * 0.8f * rainAmount : 0f, k);
            rainOut.volume = Mathf.Lerp(rainOut.volume, inside ? 0f : ambienceVolume * rainAmount, k);
            room.volume = Mathf.Lerp(room.volume, inside ? ambienceVolume * 0.5f : 0f, k);

            if (night >= 1 && autoLightning)
            {
                // 2. gece ara sıra, 3. gece sık şimşek.
                thunderTimer -= dt;
                if (thunderTimer <= 0f)
                {
                    thunderTimer = night == 1 ? Random.Range(45f, 90f) : Random.Range(25f, 60f);
                    StartCoroutine(Lightning(-1f));
                }
            }
        }

        /// <summary>Gecenin yağmur miktarı (0..1): ses ve görünen yağmur aynı değeri kullanır.</summary>
        float RainAmount => night == 0 ? 0.45f : night == 1 ? 0.7f : 1f;

        /// <summary>Önce şimşek çakar, gök gürültüsü biraz gecikmeyle gelir (ışık sesten hızlı).</summary>
        /// <summary>Hikâye için şimşek kapatılabilir (örn. senaryolu şimşekten önce rastgele çakmasın).</summary>
        public static bool autoLightning = true;

        /// <summary>Şimdi bir şimşek çaktırır; gök gürültüsü thunderDelay saniye sonra (negatifse rastgele).</summary>
        public static void Strike(float thunderDelay = -1f)
        {
            if (Instance != null) Instance.StartCoroutine(Instance.Lightning(thunderDelay));
            else RainFX.Flash();
        }

        System.Collections.IEnumerator Lightning(float thunderDelay)
        {
            RainFX.Flash();
            yield return new WaitForSeconds(thunderDelay >= 0f ? thunderDelay : Random.Range(0.5f, 2.2f));
            var clip = ProceduralSounds.Load("thunder_" + Random.Range(1, 4));
            bool inside = listener == null || IsInside(listener.position);
            if (clip != null) stings.PlayOneShot(clip, (inside ? 0.45f : 0.8f) * ambienceVolume * 1.4f);
            HangingSway.Kick(1f); // gök gürültüsü evi sarsar: avize ve ampuller sallanır
        }

        bool IsInside(Vector3 p) =>
            p.x > houseMin.x && p.x < houseMax.x && p.y > houseMin.y && p.y < houseMax.y && p.z > houseMin.z && p.z < houseMax.z;
    }
}
