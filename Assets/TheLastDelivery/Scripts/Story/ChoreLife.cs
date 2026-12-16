using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace TheLastDelivery
{
    /// <summary>
    /// Ev işlerini daha gerçekçi gösteren ekler (iş sürerken çalışır, bitince kendini temizler):
    /// - Ödev: kalemi tutan bir el ve kol; kalemle birlikte yazar.
    /// - TV: ekranda düşük çözünürlüklü, piksel piksel renkli görüntüler (haber, çizgi film, manzara, yakın çekim, araba kovalamacası,
    ///   arada parazit); ışık ekranın ortalama rengiyle titrer, televizyondan boğuk konuşma sesi.
    /// - Bulaşık: tabak lavaboda süngerle ovulur (akan su, köpük), sonra makinenin rafına dizilir; su ve tabak tıngırtısı sesi.
    /// Kamera hareketleri (nefes, defter ile kitap arasında bakış, kanepede yayılma) NightDirector.ApplyLife içinde.
    /// </summary>
    public class ChoreLife : MonoBehaviour
    {
        Chore.Task task;
        Transform pencil, hand, forearm;
        Renderer screen;
        Light tvLight;
        Material screenMat;
        Color screenBase;
        AudioSource tvAudio;
        AudioClip[] tvVoices;
        Color sceneColor, sceneTarget;
        static Material skin, sleeve;

        // TV piksel görüntüsü
        const int TvW = 32, TvH = 24;
        Texture2D tvTex;
        Color32[] tvPixels;
        Texture screenBaseTex;
        int tvScene;
        float tvSceneTime, tvFrameTimer, tvStaticTimer;
        Color32 tvA, tvB, tvC;

        // Yemek
        /// <summary>Son siparişin adı ve restoranı (NightDirector yazar). Masadaki yemek buna göre kurulur.</summary>
        public static string CurrentFood = "";
        /// <summary>Şu an yapılan işin kimliği (yoksa boş).</summary>
        public static string ActiveTask = "";
        [System.NonSerialized] public float duration = 10f;
        float lifeTime;
        readonly List<Transform> mealParts = new List<Transform>();
        readonly List<Transform> built = new List<Transform>();
        readonly List<GameObject> hiddenForMeal = new List<GameObject>();
        int eaten;
        Transform burgerT;
        Transform fork;
        static Material crustMat, cheeseMat, pepMat, bunMat, pattyMat, friesMat, redMat, cardMat, noodleMat, chickenMat, boxWhiteMat, lettuceMat;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { CurrentFood = ""; ActiveTask = ""; }

        // Bulaşık
        public const float DishCycle = 2.6f;
        Vector3 sinkPos, rackBase;
        Transform washPlate, sponge, waterStream, washHand;
        readonly List<Transform> rackPlates = new List<Transform>();
        readonly List<Transform> bubbles = new List<Transform>();
        AudioSource waterAudio;
        int dishIndex = -1;
        bool dishClinked;
        float dishTime;
        static Material plateMat, spongeMat, waterMat, foamMat;

        static readonly Color[] TvPalette =
        {
            new Color(0.55f, 0.62f, 0.85f), new Color(0.85f, 0.7f, 0.5f), new Color(0.4f, 0.6f, 0.45f),
            new Color(0.9f, 0.9f, 0.95f), new Color(0.7f, 0.35f, 0.3f), new Color(0.35f, 0.4f, 0.6f),
        };

        public static ChoreLife Begin(Chore.Task task)
        {
            if (task == null) return null;
            ActiveTask = task.objectiveId;
            if (task.objectiveId != "homework" && task.objectiveId != "tv" && task.objectiveId != "dishes" && task.objectiveId != "eat" && task.objectiveId != "laundry") return null;
            var life = new GameObject("ChoreLife_" + task.objectiveId).AddComponent<ChoreLife>();
            life.task = task;
            life.Setup();
            return life;
        }

        public void End()
        {
            ActiveTask = "";
            if (screenMat != null)
            {
                SetScreenColor(screenBase);
                if (screenMat.HasProperty("_BaseMap")) screenMat.SetTexture("_BaseMap", screenBaseTex);
                if (screenMat.HasProperty("_EmissionMap")) screenMat.SetTexture("_EmissionMap", null);
            }
            Destroy(gameObject);
        }

        void Setup()
        {
            foreach (var go in task.doingObjects)
            {
                if (go == null) continue;
                if (go.name.Contains("Pencil")) pencil = go.transform;
                if (go.GetComponent<Renderer>() != null && go.name.StartsWith("TV_On")) screen = go.GetComponent<Renderer>();
                if (go.GetComponent<Light>() != null) tvLight = go.GetComponent<Light>();
            }
            if (pencil != null) { PencilModel.Ensure(pencil); BuildHand(); }
            if (task.objectiveId == "dishes") SetupDishes();
            if (task.objectiveId == "eat") SetupMeal();
            if (task.objectiveId == "laundry") SetupLaundry();
            if (screen != null)
            {
                screenMat = screen.material; // kopya: diğer eşyaları etkilemez
                screenBase = GetScreenColor();
                sceneColor = sceneTarget = TvPalette[0];
                screenBaseTex = screenMat.HasProperty("_BaseMap") ? screenMat.GetTexture("_BaseMap") : null;
                tvTex = new Texture2D(TvW, TvH, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "TV_Pixels" };
                tvPixels = new Color32[TvW * TvH];
                if (screenMat.HasProperty("_BaseMap")) { screenMat.SetTexture("_BaseMap", tvTex); screenMat.SetTextureScale("_BaseMap", Vector2.one); }
                screenMat.mainTexture = tvTex;
                if (screenMat.HasProperty("_EmissionMap")) { screenMat.EnableKeyword("_EMISSION"); screenMat.SetTexture("_EmissionMap", tvTex); }
                SetScreenColor(Color.white);
                NextTvScene();
                tvAudio = screen.gameObject.AddComponent<AudioSource>();
                tvAudio.spatialBlend = 1f;
                tvAudio.minDistance = 1.5f;
                tvAudio.maxDistance = 14f;
                tvAudio.rolloffMode = AudioRolloffMode.Linear;
                var list = new List<AudioClip>();
                foreach (var voice in new[] { "dad", "mom" })
                    for (int i = 1; i <= 18; i++)
                    {
                        var c = ProceduralSounds.Load(voice + "_mumble_" + i);
                        if (c != null) list.Add(c);
                    }
                tvVoices = list.ToArray();
                if (tvVoices.Length > 0) StartCoroutine(TvTalk());
            }
        }

        void OnDestroy()
        {
            if (hand != null) Destroy(hand.gameObject);
            if (forearm != null) Destroy(forearm.gameObject);
            if (tvAudio != null) Destroy(tvAudio);
            if (tvTex != null) Destroy(tvTex);
            foreach (var t in rackPlates) if (t != null) Destroy(t.gameObject);
            foreach (var t in bubbles) if (t != null) Destroy(t.gameObject);
            foreach (var t in new[] { washPlate, sponge, waterStream, washHand }) if (t != null) Destroy(t.gameObject);
            if (waterAudio != null) Destroy(waterAudio.gameObject);
            foreach (var t in built) if (t != null) Destroy(t.gameObject);
            foreach (var go in hiddenForMeal) if (go != null) go.SetActive(true);
            if (fork != null) fork.gameObject.SetActive(true);
        }

        // ---------------------------------------------------------------- Ödev: el

        static Material MakeMat(string name, Color c)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            var m = new Material(shader) { name = name };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            m.color = c;
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.15f);
            return m;
        }

        static Transform Part(Transform parent, Vector3 localPos, Vector3 size, Material m, Vector3 euler = default)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(euler);
            go.transform.localScale = size;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        void BuildHand()
        {
            if (skin == null) skin = MakeMat("Skin (runtime)", new Color(0.78f, 0.6f, 0.48f));
            if (sleeve == null) sleeve = MakeMat("Sleeve (runtime)", new Color(0.16f, 0.18f, 0.22f)); // koyu kapüşonlu
            hand = new GameObject("Ethan_Hand").transform;
            // Avuç ve kalemi kavrayan parmaklar (sağ el, avuç aşağı).
            // El kalemin ucuna yakın ama arkasında ve sağında durur: kalemin gövdesi elin solundan yukarı çıkar, görünür.
            Part(hand, new Vector3(0.045f, 0.03f, -0.04f), new Vector3(0.065f, 0.028f, 0.075f), skin);                              // avuç (sağ arkada)
            Part(hand, new Vector3(0.004f, 0.012f, 0.006f), new Vector3(0.015f, 0.014f, 0.045f), skin, new Vector3(24f, 0f, 0f));   // işaret parmağı kalemin üstünde
            Part(hand, new Vector3(-0.012f, 0.008f, -0.006f), new Vector3(0.015f, 0.014f, 0.04f), skin, new Vector3(15f, -30f, 0f)); // başparmak solda
            Part(hand, new Vector3(0.016f, 0.004f, 0.0f), new Vector3(0.015f, 0.013f, 0.036f), skin, new Vector3(35f, 0f, 0f));     // orta parmak altta
            Part(hand, new Vector3(0.04f, 0.01f, -0.02f), new Vector3(0.015f, 0.013f, 0.028f), skin, new Vector3(70f, 0f, 0f));      // yüzük kıvrık
            Part(hand, new Vector3(0.057f, 0.012f, -0.024f), new Vector3(0.013f, 0.012f, 0.024f), skin, new Vector3(75f, 0f, 0f));   // serçe
            forearm = new GameObject("Ethan_Forearm").transform;
            Part(forearm, new Vector3(0f, 0f, -0.17f), new Vector3(0.075f, 0.065f, 0.34f), sleeve);
            Part(forearm, new Vector3(0f, 0f, 0.0f), new Vector3(0.06f, 0.05f, 0.04f), skin); // bilek
        }

        void LateUpdate()
        {
            if (hand != null && pencil != null)
            {
                // El kalemi ucuna yakın tutar; kolu yazana (kameraya) doğru uzanır.
                var cam = Camera.main;
                var motion = pencil.GetComponent<ActivityMotion>();
                float half = motion != null ? motion.HalfLength : 0.075f;
                Vector3 tip = pencil.position + pencil.forward * half;
                Vector3 penDir = pencil.forward; penDir.y = 0f;
                if (penDir.sqrMagnitude < 0.0001f) penDir = Vector3.forward;
                penDir.Normalize();
                float wobble = Mathf.Sin(Time.time * 17f) * 3f;
                hand.position = tip - penDir * 0.03f + Vector3.up * 0.012f;
                hand.rotation = Quaternion.LookRotation(penDir, Vector3.up) * Quaternion.Euler(0f, wobble, 0f);
                if (cam != null && forearm != null)
                {
                    Vector3 wrist = hand.TransformPoint(new Vector3(0.045f, 0.03f, -0.085f));
                    Vector3 elbow = cam.transform.position + cam.transform.right * 0.28f + Vector3.down * 0.42f;
                    forearm.position = wrist;
                    Vector3 dir = wrist - elbow;
                    if (dir.sqrMagnitude > 0.001f) forearm.rotation = Quaternion.LookRotation(dir, Vector3.up);
                }
            }

            if (tvTex != null) UpdateTv();
            if (washPlate != null) UpdateDishes();
            if (mealParts.Count > 0 || burgerT != null) UpdateMeal();
            if (cloth != null) UpdateLaundry();
        }

        // ---------------------------------------------------------------- TV: piksel görüntü

        static Color32 C(float r, float g, float b) => new Color32((byte)(r * 255), (byte)(g * 255), (byte)(b * 255), 255);

        void NextTvScene()
        {
            int prev = tvScene;
            // Renk çubukları nadiren; diğerleri eşit.
            do tvScene = Random.value < 0.06f ? 3 : Random.Range(0, 6); while (tvScene == prev && tvScene != 3);
            tvSceneTime = 0f;
            tvSceneTimerLeft = tvScene == 3 ? Random.Range(0.6f, 1.0f) : Random.Range(1.6f, 4.2f);
            var a = TvPalette[Random.Range(0, TvPalette.Length)];
            var b = TvPalette[Random.Range(0, TvPalette.Length)];
            tvA = a; tvB = b;
            tvC = Color.HSVToRGB(Random.value, Random.Range(0.5f, 0.9f), Random.Range(0.6f, 1f));
            if (Random.value < 0.35f) tvStaticTimer = Random.Range(0.08f, 0.2f); // kanal değişirken kısa parazit
        }

        float tvSceneTimerLeft;

        void UpdateTv()
        {
            tvSceneTime += Time.deltaTime;
            tvSceneTimerLeft -= Time.deltaTime;
            if (tvSceneTimerLeft <= 0f) NextTvScene();
            tvFrameTimer -= Time.deltaTime;
            if (tvFrameTimer > 0f) return;
            tvFrameTimer = 1f / 12f; // eski yayın gibi düşük kare hızı

            if (tvStaticTimer > 0f) { tvStaticTimer -= 1f / 12f; DrawStatic(); }
            else
            {
                float t = tvSceneTime;
                switch (tvScene)
                {
                    case 0: DrawLandscape(t); break;
                    case 1: DrawNews(t); break;
                    case 2: DrawCartoon(t); break;
                    case 3: DrawBars(); break;
                    case 4: DrawFace(t); break;
                    default: DrawChase(t); break;
                }
            }
            tvTex.SetPixels32(tvPixels);
            tvTex.Apply(false);

            // Oda ışığı ekranın ortalama rengini alır.
            if (tvLight != null)
            {
                float r = 0, g = 0, b = 0;
                for (int i = 0; i < tvPixels.Length; i += 3) { r += tvPixels[i].r; g += tvPixels[i].g; b += tvPixels[i].b; }
                float n = tvPixels.Length / 3f * 255f;
                var avg = new Color(r / n, g / n, b / n) * 1.6f;
                tvLight.color = Color.Lerp(tvLight.color, avg, 0.6f);
            }
        }

        void Px(int x, int y, Color32 c) { if (x >= 0 && x < TvW && y >= 0 && y < TvH) tvPixels[y * TvW + x] = c; }
        void Fill(Color32 c) { for (int i = 0; i < tvPixels.Length; i++) tvPixels[i] = c; }
        void Rect(int x0, int y0, int w, int h, Color32 c) { for (int y = y0; y < y0 + h; y++) for (int x = x0; x < x0 + w; x++) Px(x, y, c); }
        void Disc(float cx, float cy, float r, Color32 c)
        {
            for (int y = Mathf.FloorToInt(cy - r); y <= cy + r; y++)
                for (int x = Mathf.FloorToInt(cx - r); x <= cx + r; x++)
                    if ((x - cx) * (x - cx) + (y - cy) * (y - cy) <= r * r) Px(x, y, c);
        }

        void DrawStatic()
        {
            for (int i = 0; i < tvPixels.Length; i++) { byte v = (byte)Random.Range(30, 230); tvPixels[i] = new Color32(v, v, v, 255); }
        }

        void DrawBars()
        {
            Color32[] bars = { C(.75f, .75f, .75f), C(.75f, .75f, 0), C(0, .75f, .75f), C(0, .75f, 0), C(.75f, 0, .75f), C(.75f, 0, 0), C(0, 0, .75f), C(.1f, .1f, .1f) };
            for (int x = 0; x < TvW; x++) for (int y = 0; y < TvH; y++) Px(x, y, bars[x * bars.Length / TvW]);
        }

        void DrawLandscape(float t)
        {
            // Gökyüzü geçişi, güneş, tepeler, yürüyen küçük adam.
            for (int y = 0; y < TvH; y++)
            {
                float k = y / (float)TvH;
                Color sky = Color.Lerp((Color)tvA * 1.1f, (Color)tvB * 0.6f, k);
                Rect(0, y, TvW, 1, sky);
            }
            Disc(24, 18, 3, C(1f, .85f, .4f));
            for (int x = 0; x < TvW; x++)
            {
                int hill = 6 + Mathf.RoundToInt(Mathf.Sin((x + t * 3f) * 0.35f) * 2f);
                Rect(x, 0, 1, hill, C(.25f, .5f, .25f));
                Rect(x, 0, 1, 3, C(.35f, .28f, .18f));
            }
            int fx = Mathf.RoundToInt(t * 6f) % (TvW + 4) - 2;
            int step = Mathf.RoundToInt(t * 8f) % 2;
            Rect(fx, 5 + step, 2, 4, tvC);
            Px(fx, 9 + step, C(.9f, .75f, .6f)); Px(fx + 1, 9 + step, C(.9f, .75f, .6f));
        }

        void DrawNews(float t)
        {
            // Mavi stüdyo, masada spiker (ağzı oynar), altta kayan kırmızı haber bandı.
            Fill(C(.08f, .14f, .35f));
            Rect(0, 12, TvW, 12, C(.12f, .2f, .45f));
            Rect(20, 13, 9, 8, tvC); // yandaki küçük haber görüntüsü
            Rect(21, 14, 7, 6, (Color)tvC * 0.6f);
            Rect(8, 6, 8, 7, C(.15f, .15f, .2f));         // takım elbise
            Rect(11, 9, 2, 4, C(.85f, .85f, .9f));        // gömlek
            Disc(11.5f, 15.5f, 2.6f, C(.85f, .66f, .52f)); // kafa
            Rect(9, 17, 6, 2, C(.2f, .13f, .08f));        // saç
            if (Mathf.Sin(t * 18f) > 0f) Rect(11, 14, 2, 1, C(.4f, .15f, .15f));
            Rect(0, 3, TvW, 4, C(.45f, .25f, .15f));     // masa
            Rect(0, 0, TvW, 3, C(.75f, .1f, .1f));       // haber bandı
            int off = Mathf.RoundToInt(t * 10f);
            for (int x = 0; x < TvW; x++) if (((x + off) % 7) < 4) Px(x, 1, C(1f, 1f, 1f));
        }

        void DrawCartoon(float t)
        {
            // Parlak zemin, zıplayan renkli bloklar.
            Fill((Color)tvA * 1.2f);
            Rect(0, 0, TvW, 4, (Color)tvB * 0.9f);
            Color32[] cols = { tvC, C(1f, .85f, .1f), C(.95f, .3f, .6f) };
            for (int i = 0; i < 3; i++)
            {
                float x = 5 + i * 9 + Mathf.Sin(t * (1.3f + i * 0.4f)) * 3f;
                float y = 4 + Mathf.Abs(Mathf.Sin(t * (3f + i))) * 10f;
                Rect(Mathf.RoundToInt(x), Mathf.RoundToInt(y), 5, 5, cols[i]);
                Px(Mathf.RoundToInt(x) + 1, Mathf.RoundToInt(y) + 3, C(0, 0, 0));
                Px(Mathf.RoundToInt(x) + 3, Mathf.RoundToInt(y) + 3, C(0, 0, 0));
            }
        }

        void DrawFace(float t)
        {
            // Yakın çekim yüz: göz kırpar, konuşur.
            Fill((Color)tvA * 0.5f);
            Disc(16, 11, 9.5f, C(.82f, .62f, .5f));
            Rect(7, 17, 18, 5, C(.25f, .17f, .1f));
            bool blink = (t % 2.7f) < 0.12f;
            Rect(11, 13, 3, blink ? 1 : 2, C(.1f, .1f, .12f));
            Rect(18, 13, 3, blink ? 1 : 2, C(.1f, .1f, .12f));
            int mouth = Mathf.Sin(t * 14f) > 0.2f ? 2 : 1;
            Rect(13, 6, 6, mouth, C(.45f, .15f, .15f));
        }

        void DrawChase(float t)
        {
            // Gece yolu: kayan şeritler, farlar, yanıp sönen polis ışığı.
            Fill(C(.03f, .03f, .08f));
            Rect(0, 0, TvW, 10, C(.12f, .12f, .14f));
            int off = Mathf.RoundToInt(t * 20f);
            for (int x = 0; x < TvW; x++) if (((x + off) % 6) < 3) Px(x, 4, C(.9f, .85f, .4f));
            Rect(6, 6, 8, 3, tvC);
            Px(14, 7, C(1f, 1f, .8f)); Px(14, 6, C(1f, 1f, .8f));
            bool red = (t % 0.5f) < 0.25f;
            Rect(22, 6, 7, 3, C(.85f, .85f, .9f));
            Rect(24, 9, 3, 1, red ? C(1f, .1f, .1f) : C(.1f, .2f, 1f));
            for (int i = 0; i < 6; i++) Px((i * 11 + off / 2) % TvW, 14 + (i * 5) % 9, C(.6f, .6f, .7f));
        }

        // ---------------------------------------------------------------- Bulaşık

        void SetupDishes()
        {
            if (plateMat == null) plateMat = MakeMat("Plate (runtime)", new Color(0.92f, 0.92f, 0.9f));
            if (spongeMat == null) spongeMat = MakeMat("Sponge (runtime)", new Color(0.95f, 0.8f, 0.2f));
            if (waterMat == null) waterMat = MakeMat("Water (runtime)", new Color(0.7f, 0.82f, 0.95f));
            if (foamMat == null) foamMat = MakeMat("Foam (runtime)", new Color(1f, 1f, 1f));
            if (skin == null) skin = MakeMat("Skin (runtime)", new Color(0.78f, 0.6f, 0.48f));

            var basin = GameObject.Find("Sink_Basin");
            sinkPos = basin != null ? basin.transform.position : new Vector3(3.9f, 0.942f, 10.6f);
            Transform door = null;
            foreach (var go in task.doingObjects)
            {
                if (go == null) continue;
                if (go.name.StartsWith("Dishwasher_DoorOpen")) door = go.transform;
                if (go.name.StartsWith("Dish_Moving")) go.transform.localScale = Vector3.zero; // eski iniş-kalkış tabağı yerine bu sahne
            }
            rackBase = door != null ? door.position + Vector3.up * 0.14f : new Vector3(3.0f, 0.26f, 10.03f);

            washPlate = Disk("Wash_Plate", 0.24f, 0.012f, plateMat);
            sponge = Part(null, Vector3.zero, new Vector3(0.09f, 0.035f, 0.06f), spongeMat);
            sponge.name = "Wash_Sponge";
            washHand = Part(null, Vector3.zero, new Vector3(0.08f, 0.03f, 0.09f), skin);
            washHand.name = "Wash_Hand";
            waterStream = Part(null, Vector3.zero, new Vector3(0.018f, 0.16f, 0.018f), waterMat);
            waterStream.name = "Wash_Water";
            waterStream.position = sinkPos + new Vector3(0f, 0.12f, 0.12f);

            var audioGo = new GameObject("Wash_Audio");
            audioGo.transform.position = sinkPos + Vector3.up * 0.1f;
            waterAudio = audioGo.AddComponent<AudioSource>();
            waterAudio.clip = ProceduralSounds.Load("water_run");
            waterAudio.loop = true;
            waterAudio.spatialBlend = 1f;
            waterAudio.minDistance = 1f;
            waterAudio.maxDistance = 10f;
            waterAudio.volume = 0f;
            if (waterAudio.clip != null) waterAudio.Play();
        }

        static Transform Disk(string name, float diameter, float thickness, Material m)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.localScale = new Vector3(diameter, thickness * 0.5f, diameter); // silindir 2 birim yüksek
            go.GetComponent<Renderer>().sharedMaterial = m;
            return go.transform;
        }

        void UpdateDishes()
        {
            dishTime += Time.deltaTime;
            int index = Mathf.FloorToInt(dishTime / DishCycle);
            float p = (dishTime % DishCycle) / DishCycle;
            if (index != dishIndex) { dishIndex = index; dishClinked = false; }

            Vector3 basinTop = sinkPos + Vector3.up * 0.09f;
            int slot = rackPlates.Count;
            Vector3 rackPos = rackBase + new Vector3(-0.22f + (slot % 7) * 0.07f, 0.11f, -0.08f + (slot / 7) * 0.14f);
            Quaternion flat = Quaternion.Euler(-25f, 0f, 0f); // tabak Ethan'a doğru eğik tutulur
            Quaternion upright = Quaternion.Euler(0f, 0f, 90f); // rafta dik durur

            bool waterOn = p > 0.08f && p < 0.62f;
            if (p < 0.62f)
            {
                // Lavaboda: tabak hafif döner, sünger daireler çizer.
                float k = Mathf.SmoothStep(0f, 1f, p / 0.08f);
                washPlate.SetPositionAndRotation(Vector3.Lerp(basinTop + Vector3.up * 0.15f, basinTop, k), flat * Quaternion.Euler(0f, p * 220f, 0f));
                float a = dishTime * 9f;
                Vector3 local = new Vector3(Mathf.Cos(a) * 0.06f, 0.02f, Mathf.Sin(a) * 0.06f);
                sponge.SetPositionAndRotation(washPlate.TransformPoint(new Vector3(local.x / 0.24f, 1.6f, local.z / 0.24f)), washPlate.rotation);
                sponge.localScale = new Vector3(0.09f, 0.035f, 0.06f);
                if (Random.value < Time.deltaTime * 10f) SpawnBubble(sponge.position);
            }
            else
            {
                // Makineye taşı: yay çizerek rafa iner ve dikilir.
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((p - 0.62f) / 0.3f));
                Vector3 pos = Vector3.Lerp(basinTop, rackPos, k) + Vector3.up * Mathf.Sin(k * Mathf.PI) * 0.22f;
                washPlate.SetPositionAndRotation(pos, Quaternion.Slerp(flat, upright, k));
                sponge.localScale = Vector3.Lerp(sponge.localScale, Vector3.zero, Time.deltaTime * 10f);
                if (k >= 0.999f && !dishClinked)
                {
                    dishClinked = true;
                    var clip = ProceduralSounds.Load("dish_clink_" + Random.Range(1, 4));
                    if (clip != null) AudioSource.PlayClipAtPoint(clip, rackPos, 0.6f);
                    if (rackPlates.Count < 14)
                    {
                        var stay = Disk("Rack_Plate", 0.24f, 0.012f, plateMat);
                        stay.SetPositionAndRotation(rackPos, upright);
                        rackPlates.Add(stay);
                    }
                    washPlate.localScale = Vector3.zero; // yenisi gelene kadar gizli
                }
            }
            if (!dishClinked) washPlate.localScale = new Vector3(0.24f, 0.006f, 0.24f);

            // Su: musluktan akar, açılıp kapanırken incelir.
            float w = Mathf.MoveTowards(waterStream.localScale.x, waterOn ? 0.018f : 0f, Time.deltaTime * 0.1f);
            waterStream.localScale = new Vector3(w, 0.16f + Mathf.Sin(Time.time * 40f) * 0.004f, w);
            if (waterAudio != null) waterAudio.volume = Mathf.MoveTowards(waterAudio.volume, waterOn ? 0.55f : 0f, Time.deltaTime * 2f);

            // El lavabodayken süngeri tutar, taşırken tabağın kenarını.
            bool carrying = p >= 0.62f && !dishClinked;
            if (carrying)
            {
                washHand.position = washPlate.position + Vector3.down * 0.02f - Vector3.forward * 0.11f;
                washHand.rotation = washPlate.rotation;
            }
            else
            {
                washHand.position = sponge.position + Vector3.up * 0.03f;
                washHand.rotation = sponge.rotation;
            }
            washHand.localScale = (carrying || sponge.localScale.x > 0.01f) ? new Vector3(0.08f, 0.03f, 0.09f) : Vector3.zero;

            // Köpükler büyüyüp söner.
            for (int i = bubbles.Count - 1; i >= 0; i--)
            {
                var b = bubbles[i];
                b.localScale *= 1f - Time.deltaTime * 1.8f;
                b.position += Vector3.up * Time.deltaTime * 0.02f;
                if (b.localScale.x < 0.004f) { Destroy(b.gameObject); bubbles.RemoveAt(i); }
            }
        }

        void SpawnBubble(Vector3 at)
        {
            if (bubbles.Count > 24) return;
            var b = Part(null, at + new Vector3(Random.Range(-0.06f, 0.06f), 0.01f, Random.Range(-0.06f, 0.06f)), Vector3.one * Random.Range(0.012f, 0.025f), foamMat);
            b.name = "Foam";
            bubbles.Add(b);
        }

        // ---------------------------------------------------------------- Yemek: siparişe göre masada, ısırdıkça azalır

        static Material M(ref Material m, string name, Color c) { if (m == null) m = MakeMat(name, c); return m; }

        Transform Piece(Transform parent, Vector3 pos, Vector3 size, Material m, Vector3 euler = default, bool cylinder = false)
        {
            Transform t;
            if (cylinder)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Destroy(go.GetComponent<Collider>());
                go.transform.SetParent(parent, false);
                go.transform.localPosition = pos;
                go.transform.localRotation = Quaternion.Euler(euler);
                go.transform.localScale = new Vector3(size.x, size.y * 0.5f, size.z);
                go.GetComponent<Renderer>().sharedMaterial = m;
                t = go.transform;
            }
            else t = Part(parent, pos, size, m, euler);
            return t;
        }

        void SetupMeal()
        {
            var dinner = GameObject.Find("Dinner_Full");
            if (dinner == null) return;
            Transform foodBlock = null, bagBlock = null;
            foreach (Transform c in dinner.transform)
            {
                if (c.name.StartsWith("Food")) foodBlock = c;
                if (c.name.StartsWith("TakeoutBag")) bagBlock = c;
            }
            if (foodBlock == null) return;
            foreach (var go in task.doingObjects) if (go != null && go.name.StartsWith("Fork")) fork = go.transform;

            string f = CurrentFood ?? "";
            bool pizza = f.Contains("Pizza"), burger = f.Contains("Burger");
            var root = new GameObject("Meal").transform;
            built.Add(root);
            Vector3 plateTop = new Vector3(foodBlock.position.x, foodBlock.position.y - foodBlock.lossyScale.y * 0.5f, foodBlock.position.z);
            root.position = plateTop;
            foodBlock.gameObject.SetActive(false);
            hiddenForMeal.Add(foodBlock.gameObject);

            M(ref redMat, "Red (runtime)", new Color(0.7f, 0.1f, 0.08f));
            if (pizza)
            {
                // Tabakta 3 dilim (her biri ince kenar + peynir + 2 pepperoni), yanda açık pizza kutusu.
                M(ref crustMat, "Crust (runtime)", new Color(0.8f, 0.58f, 0.3f));
                M(ref cheeseMat, "Cheese (runtime)", new Color(0.95f, 0.78f, 0.35f));
                M(ref pepMat, "Pepperoni (runtime)", new Color(0.6f, 0.12f, 0.08f));
                for (int i = 0; i < 3; i++)
                {
                    var slice = new GameObject("Slice").transform;
                    slice.SetParent(root, false);
                    slice.localPosition = new Vector3(-0.05f + i * 0.05f, 0.006f + i * 0.004f, (i - 1) * 0.02f);
                    slice.localRotation = Quaternion.Euler(0f, -30f + i * 25f, 0f);
                    Piece(slice, new Vector3(0f, 0f, 0f), new Vector3(0.07f, 0.008f, 0.12f), cheeseMat);
                    Piece(slice, new Vector3(0f, 0.002f, 0.06f), new Vector3(0.08f, 0.014f, 0.022f), crustMat);
                    Piece(slice, new Vector3(-0.015f, 0.005f, 0.01f), new Vector3(0.022f, 0.004f, 0.022f), pepMat, default, true);
                    Piece(slice, new Vector3(0.012f, 0.005f, -0.025f), new Vector3(0.02f, 0.004f, 0.02f), pepMat, default, true);
                    mealParts.Add(slice);
                }
                if (bagBlock != null)
                {
                    M(ref cardMat, "Cardboard (runtime)", new Color(0.78f, 0.66f, 0.48f));
                    var box = new GameObject("PizzaBox_Open").transform;
                    built.Add(box);
                    box.position = new Vector3(bagBlock.position.x + 0.05f, plateTop.y - 0.005f, bagBlock.position.z + 0.05f);
                    box.rotation = Quaternion.Euler(0f, 15f, 0f);
                    Piece(box, new Vector3(0f, 0.012f, 0f), new Vector3(0.4f, 0.025f, 0.4f), cardMat);
                    Piece(box, new Vector3(0f, 0.026f, 0f), new Vector3(0.34f, 0.004f, 0.34f), cheeseMat); // kalan pizza
                    Piece(box, new Vector3(0f, 0.15f, 0.21f), new Vector3(0.4f, 0.3f, 0.012f), cardMat, new Vector3(-12f, 0f, 0f)); // açık kapak
                    Piece(box, new Vector3(0f, 0.16f, 0.2f), new Vector3(0.2f, 0.12f, 0.002f), redMat, new Vector3(-12f, 0f, 0f));
                    bagBlock.gameObject.SetActive(false);
                    hiddenForMeal.Add(bagBlock.gameObject);
                }
                if (fork != null) fork.gameObject.SetActive(false);
            }
            else if (burger)
            {
                // Burger (alt ekmek, köfte, peynir, marul, üst ekmek) ve kırmızı kapta patates.
                M(ref bunMat, "Bun (runtime)", new Color(0.78f, 0.52f, 0.25f));
                M(ref pattyMat, "Patty (runtime)", new Color(0.3f, 0.17f, 0.1f));
                M(ref cheeseMat, "Cheese (runtime)", new Color(0.95f, 0.78f, 0.35f));
                M(ref lettuceMat, "Lettuce (runtime)", new Color(0.35f, 0.6f, 0.25f));
                M(ref friesMat, "Fries (runtime)", new Color(0.95f, 0.8f, 0.35f));
                var b = new GameObject("Burger").transform;
                b.SetParent(root, false);
                b.localPosition = new Vector3(-0.03f, 0f, 0f);
                Piece(b, new Vector3(0f, 0.012f, 0f), new Vector3(0.1f, 0.022f, 0.1f), bunMat, default, true);
                Piece(b, new Vector3(0f, 0.032f, 0f), new Vector3(0.105f, 0.02f, 0.105f), pattyMat, default, true);
                Piece(b, new Vector3(0f, 0.044f, 0f), new Vector3(0.1f, 0.004f, 0.1f), cheeseMat, new Vector3(0f, 45f, 0f));
                Piece(b, new Vector3(0f, 0.049f, 0f), new Vector3(0.11f, 0.006f, 0.11f), lettuceMat, default, true);
                Piece(b, new Vector3(0f, 0.068f, 0f), new Vector3(0.1f, 0.034f, 0.1f), bunMat, default, true);
                burgerT = b; // ısırdıkça küçülür
                var fries = new GameObject("Fries").transform;
                fries.SetParent(root, false);
                fries.localPosition = new Vector3(0.07f, 0f, 0.03f);
                Piece(fries, new Vector3(0f, 0.03f, 0f), new Vector3(0.06f, 0.06f, 0.035f), redMat);
                for (int i = 0; i < 7; i++)
                    mealParts.Add(Piece(fries, new Vector3(-0.022f + i * 0.007f, 0.07f + (i % 3) * 0.006f, (i % 2) * 0.01f - 0.005f),
                        new Vector3(0.006f, 0.05f, 0.006f), friesMat, new Vector3((i % 3 - 1) * 8f, 0f, (i % 2 == 0 ? 7f : -6f))));
                if (fork != null) fork.gameObject.SetActive(false);
            }
            else
            {
                // Çin yemeği: beyaz katlanmış karton kutu, tabakta erişte ve tavuk parçaları (çatalla yenir).
                M(ref boxWhiteMat, "TakeoutBox (runtime)", new Color(0.92f, 0.92f, 0.9f));
                M(ref noodleMat, "Noodles (runtime)", new Color(0.88f, 0.72f, 0.4f));
                M(ref chickenMat, "Chicken (runtime)", new Color(0.85f, 0.42f, 0.12f));
                for (int i = 0; i < 9; i++)
                {
                    float a = i * 2.4f, r = 0.02f + (i % 3) * 0.022f;
                    bool chicken = i % 2 == 0;
                    mealParts.Add(Piece(root, new Vector3(Mathf.Cos(a) * r, 0.01f + (i % 3) * 0.004f, Mathf.Sin(a) * r),
                        chicken ? new Vector3(0.025f, 0.018f, 0.022f) : new Vector3(0.05f, 0.006f, 0.012f),
                        chicken ? chickenMat : noodleMat, new Vector3(0f, i * 40f, 0f)));
                }
                if (bagBlock != null)
                {
                    var box = new GameObject("TakeoutBox").transform;
                    built.Add(box);
                    box.position = new Vector3(bagBlock.position.x, plateTop.y, bagBlock.position.z);
                    Piece(box, new Vector3(0f, 0.05f, 0f), new Vector3(0.1f, 0.1f, 0.09f), boxWhiteMat);
                    Piece(box, new Vector3(0f, 0.065f, -0.0455f), new Vector3(0.1f, 0.025f, 0.002f), redMat);
                    Piece(box, new Vector3(0f, 0.13f, 0f), new Vector3(0.004f, 0.05f, 0.004f), boxWhiteMat, new Vector3(0f, 0f, 90f)); // tel sap
                    bagBlock.gameObject.SetActive(false);
                    hiddenForMeal.Add(bagBlock.gameObject);
                }
            }
        }

        void UpdateMeal()
        {
            lifeTime += Time.deltaTime;
            float k = Mathf.Clamp01(lifeTime / Mathf.Max(1f, duration * 0.92f));
            if (burgerT != null)
            {
                // Burger ısırık ısırık küçülür (patatesler arada biter).
                int bites = 6;
                int bite = Mathf.Min(bites, Mathf.FloorToInt(k * (bites + 1)));
                float left = 1f - bite / (float)bites;
                burgerT.localScale = Vector3.Lerp(burgerT.localScale, new Vector3(Mathf.Max(0.001f, left), 1f, Mathf.Max(0.001f, 0.4f + 0.6f * left)), Time.deltaTime * 8f);
            }
            int target = Mathf.FloorToInt(k * mealParts.Count);
            while (eaten < target && eaten < mealParts.Count)
            {
                var part = mealParts[eaten++];
                if (part != null) part.gameObject.SetActive(false);
            }
        }

        // ---------------------------------------------------------------- Çamaşır: sepetten al, iki kez katla, yığına koy

        public const float FoldCycle = 2.6f;
        Transform cloth, handL, handR;
        Vector3 basketTop, foldSpot, pileBase;
        readonly List<Transform> pile = new List<Transform>();
        int foldIndex = -1;
        float foldTime;
        Material clothMat;
        static readonly Color[] ClothColors =
        {
            new Color(0.25f, 0.32f, 0.5f), new Color(0.75f, 0.75f, 0.72f), new Color(0.15f, 0.15f, 0.17f),
            new Color(0.55f, 0.2f, 0.2f), new Color(0.35f, 0.45f, 0.35f), new Color(0.6f, 0.55f, 0.45f),
        };

        void SetupLaundry()
        {
            if (skin == null) skin = MakeMat("Skin (runtime)", new Color(0.78f, 0.6f, 0.48f));
            Transform basket = null, folding = null;
            foreach (var go in task.doingObjects)
            {
                if (go == null) continue;
                if (go.name.StartsWith("Laundry_Basket")) basket = go.transform;
                if (go.name.StartsWith("Laundry_Folding")) folding = go.transform;
            }
            basketTop = basket != null ? basket.position + Vector3.up * 0.18f : new Vector3(-4.15f, 0.34f, 8.8f);
            foldSpot = folding != null ? folding.position : new Vector3(-4.7f, 0.93f, 9.25f);
            if (folding != null) { var am = folding.GetComponent<ActivityMotion>(); if (am != null) am.enabled = false; folding.localScale = Vector3.zero; }
            pileBase = foldSpot + new Vector3(0.32f, -0.005f, 0.02f);
            clothMat = MakeMat("Cloth (runtime)", ClothColors[0]);
            cloth = Part(null, Vector3.zero, new Vector3(0.42f, 0.012f, 0.5f), clothMat);
            cloth.name = "Folding_Cloth";
            handL = Part(null, Vector3.zero, new Vector3(0.07f, 0.03f, 0.09f), skin);
            handR = Part(null, Vector3.zero, new Vector3(0.07f, 0.03f, 0.09f), skin);
            built.Add(cloth); built.Add(handL); built.Add(handR);
        }

        void UpdateLaundry()
        {
            foldTime += Time.deltaTime;
            int index = Mathf.FloorToInt(foldTime / FoldCycle);
            float p = (foldTime % FoldCycle) / FoldCycle;
            if (index != foldIndex)
            {
                foldIndex = index;
                var c = ClothColors[index % ClothColors.Length];
                var m = new Material(clothMat);
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
                m.color = c;
                cloth.GetComponent<Renderer>().sharedMaterial = m;
            }
            Vector3 full = new Vector3(0.42f, 0.012f, 0.5f);
            Vector3 pos; Vector3 size; Quaternion rot = Quaternion.identity;
            if (p < 0.22f)
            {
                // Sepetten buruşuk halde çekip masaya serer.
                float k = Mathf.SmoothStep(0f, 1f, p / 0.22f);
                pos = Vector3.Lerp(basketTop, foldSpot, k) + Vector3.up * Mathf.Sin(k * Mathf.PI) * 0.25f;
                size = Vector3.Lerp(new Vector3(0.2f, 0.08f, 0.2f), full, k);
                rot = Quaternion.Euler(0f, (1f - k) * 40f, (1f - k) * 25f);
            }
            else if (p < 0.5f)
            {
                // Birinci katlama: boyuna ikiye.
                float k = Mathf.SmoothStep(0f, 1f, (p - 0.22f) / 0.28f);
                pos = foldSpot + Vector3.up * (0.006f + k * 0.006f) + Vector3.forward * (k * 0.125f) * -1f;
                size = new Vector3(full.x, full.y * (1f + k), full.z * (1f - 0.5f * k));
            }
            else if (p < 0.75f)
            {
                // İkinci katlama: enine ikiye.
                float k = Mathf.SmoothStep(0f, 1f, (p - 0.5f) / 0.25f);
                pos = foldSpot + Vector3.up * (0.012f + k * 0.012f) - Vector3.forward * 0.125f + Vector3.right * (k * 0.105f) * -1f;
                size = new Vector3(full.x * (1f - 0.5f * k), full.y * (2f + 2f * k), full.z * 0.5f);
            }
            else
            {
                // Yığına koyar.
                float k = Mathf.SmoothStep(0f, 1f, (p - 0.75f) / 0.2f);
                Vector3 start = foldSpot + Vector3.up * 0.024f - Vector3.forward * 0.125f - Vector3.right * 0.105f;
                Vector3 target = pileBase + Vector3.up * (0.024f + pile.Count * 0.05f);
                pos = Vector3.Lerp(start, target, k) + Vector3.up * Mathf.Sin(k * Mathf.PI) * 0.12f;
                size = new Vector3(full.x * 0.5f, full.y * 4f, full.z * 0.5f);
                if (p > 0.95f && pile.Count <= foldIndex && pile.Count < 8)
                {
                    var stay = Part(null, target, size, cloth.GetComponent<Renderer>().sharedMaterial);
                    stay.name = "Folded_Cloth";
                    pile.Add(stay); built.Add(stay);
                    var clip = ProceduralSounds.Load("hide_closet");
                    if (clip != null) AudioSource.PlayClipAtPoint(clip, target, 0.25f);
                }
            }
            bool placed = p > 0.95f;
            cloth.localScale = placed ? Vector3.zero : size;
            cloth.SetPositionAndRotation(pos, rot);
            // Eller kumaşın iki köşesinde.
            Vector3 half = rot * new Vector3(size.x * 0.5f, 0.02f, -size.z * 0.5f);
            handL.position = pos + new Vector3(-half.x, 0.02f, half.z);
            handR.position = pos + new Vector3(half.x, 0.02f, half.z);
            handL.rotation = handR.rotation = rot;
            handL.localScale = handR.localScale = placed ? Vector3.zero : new Vector3(0.07f, 0.03f, 0.09f);
        }

        // ---------------------------------------------------------------- TV ses

        Color GetScreenColor()
        {
            if (screenMat.HasProperty("_BaseColor")) return screenMat.GetColor("_BaseColor");
            return screenMat.color;
        }

        void SetScreenColor(Color c)
        {
            if (screenMat.HasProperty("_BaseColor")) screenMat.SetColor("_BaseColor", c);
            if (screenMat.HasProperty("_EmissionColor")) screenMat.SetColor("_EmissionColor", c * 0.9f);
            screenMat.color = c;
        }

        IEnumerator TvTalk()
        {
            // Televizyondan boğuk konuşma: kısa cümleler, aralarında sessizlik.
            while (true)
            {
                int words = Random.Range(3, 9);
                float pitch = Random.Range(0.85f, 1.15f);
                for (int w = 0; w < words; w++)
                {
                    int syllables = Random.Range(1, 4);
                    for (int s = 0; s < syllables; s++)
                    {
                        var clip = tvVoices[Random.Range(0, tvVoices.Length)];
                        tvAudio.pitch = pitch * Random.Range(0.95f, 1.05f);
                        tvAudio.PlayOneShot(clip, 0.35f);
                        yield return new WaitForSeconds(clip.length * 0.8f / tvAudio.pitch);
                    }
                    yield return new WaitForSeconds(Random.Range(0.04f, 0.12f));
                }
                yield return new WaitForSeconds(Random.Range(0.4f, 1.4f));
            }
        }
    }
}
