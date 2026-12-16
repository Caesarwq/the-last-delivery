using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace TheLastDelivery.EditorTools
{
    /// <summary>
    /// Üst menüye "The Last Delivery > Evi ve Mahalleyi Kur" komutunu ekler.
    /// Tek tıkla Miller ailesinin evini (iki kat + bodrum, garaj, pencereler, kapılar, eşyalar),
    /// önündeki sokağı ve uzaktan görünen ama girilemeyen komşu evleri kurar.
    /// Oyuncu sadece ev, bahçe ve evin önündeki sokakta dolaşabilir; dışı görünmez duvarlarla kapalıdır.
    /// Plan (metre): ev x -6..6, z 0..11, ön cephe sokağa (-z) bakar. Garaj sağda x 6..10, z 3.5..11. Bodrum y -2.75.
    /// </summary>
    public static class TestHouseBuilder
    {
        // Oyun klasörü: normalde Assets/TheLastDelivery. Başka yere kopyalandıysa bu dosyanın yerinden bulunur.
        static string root;
        static string Root => root ?? (root = FindRoot());
        static string TextureFolder => Root + "/Art/Textures";
        static string ScenePath => Root + "/Scenes/MillerHouse.unity";

        static string FindRoot()
        {
            foreach (string guid in AssetDatabase.FindAssets("TestHouseBuilder t:MonoScript"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                const string suffix = "/Editor/TestHouseBuilder.cs";
                if (path.EndsWith(suffix)) return path.Substring(0, path.Length - suffix.Length);
            }
            return "Assets/TheLastDelivery";
        }

        const float T = 0.2f;          // duvar kalınlığı
        const float H = 2.8f;          // oda yüksekliği
        const float F1 = 3.0f;         // üst kat zemini
        const float DoorH = 2.1f;
        const float DoorW = 0.9f;

        static readonly Color FogColor = new Color(0.03f, 0.035f, 0.05f);

        // Malzemeler
        static Material sidingWhite, sidingBlue, sidingYellow, sidingGreen, roofDark, roofBrown;
        static Material paint, paintBlue, wallpaper, woodFloor, carpet, tileFloor, tileBath, concrete, asphalt, road, grass;
        static Material doorFrameMat;
        static Material fence, doorWhite, doorRed, garageDoor, glass, windowLit, bark, leaves, metal, fabric, fabricBlue;
        static Material counter, woodFurniture, brick, screenGlow, white, paperBag;
        static Material tailLight, danielJacket, danielPants, danielSkin;
        static Material sidingGray, doorNavy, curtain, fabricGray, clearGlass, keyBrass, keyholeBlack;
        // Koyu ve soğuk iç mekân paleti (Mert'in tarifi): koyu gri, füme, kırık beyaz, koyu kahve, siyaha yakın ahşap.
        static Material wallDark, wallSmoke, wallOffWhite, wallPale, wallKitchen, woodDark, woodStairs, walnut;
        static Material tileGray, tileBathDark, floorBlack, counterBlack, cabinetDark, concreteRaw, curtainBrown, fabricDark, doorDark;

        // Sistemlerin birbirine bağlanması için sahne kurulurken tutulan referanslar.
        static Doorbell frontDoorbell;
        static Transform deliveryDropPoint;
        static TheLastDelivery.Door frontDoorRef;
        static Light tvLight;
        static DeliveryCar deliveryCar;
        static DanielNPC danielNpc;
        static Transform[] courierPath;
        static GameObject danielModel;
        static string danielModelFolder;

        // ---------------------------------------------------------------- Menü

        [MenuItem("The Last Delivery/Evi ve Mahalleyi Kur")]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            // Yeni kopyalanan dosyalar (dokular, eşya modelleri, Daniel) içe aktarılmış olsun.
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            root = null;
            Debug.Log("The Last Delivery: Oyun klasörü: " + Root);
            missingTextures.Clear();
            createdMaterials.Clear();

            ProcMesh.Prepare();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            CreateMaterials();

            var world = new GameObject("World").transform;
            var house = Group("MillerHouse", world);
            var neighborhood = Group("Neighborhood", world);
            var lights = Group("Lights", world);

            foundProps.Clear();
            windows.Clear();
            propMaterials.Clear();
            missingProps.Clear();

            // Daniel'in modeli, içe aktarma duraklatılmadan önce bulunur.
            danielModel = FindDanielModel();

            // Yüzlerce küçük mesh dosyası oluşacak; içe aktarmayı sona toplamak çok daha hızlı.
            AssetDatabase.StartAssetEditing();
            try
            {
                BuildGround(neighborhood);
                BuildHouseShell(house);
                BuildGroundFloor(Group("GroundFloor", house), lights);
                BuildUpperFloor(Group("UpperFloor", house), lights);
                BuildBasement(Group("Basement", house), lights);
                BuildGarage(Group("Garage", house), lights);
                BuildYard(Group("Yard", world), lights);
                BuildNeighbors(neighborhood);
                BuildStreetProps(neighborhood, lights);
                BuildBoundaries(Group("Boundaries", world));
                BuildChores(Group("Chores", world));
                BuildHideSpots(Group("HideSpots", world));
                BuildCurtains(Group("Curtains", world));
                BuildCourier(Group("Courier", world));
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            MakeDirectional("Moonlight", new Color(0.4f, 0.5f, 0.7f), 0.18f, lights);
            SetupAtmosphere();

            // Oyuncu: üst kattaki kendi odasında (ön cephe, sağ), masasına bakarak başlar.
            GameObject player = BuildPlayer(new Vector3(2.9f, F1, 2.4f), 0f);
            BuildSystems(player);
            // Her lamba için duvara ışık düğmesi (sahneye kaydedilir; Scene görünümünde taşınabilir).
            TheLastDelivery.LightSwitch.SpawnAll();

            EnsureFolder(Root + "/Scenes");
            EditorSceneManager.SaveScene(scene, ScenePath);
            AddSceneToBuildSettings();
            AssetDatabase.SaveAssets();
            Debug.Log("The Last Delivery: Ev ve mahalle kuruldu: " + ScenePath + ". Play tuşuna bas.");
            if (missingTextures.Count > 0)
                Debug.LogWarning("The Last Delivery: Dokular bulunamadı: " + string.Join(", ", missingTextures) + ". " + DiskReport(TextureFolder, "*.png"));
            if (missingProps.Count == 0)
                Debug.Log("The Last Delivery: Eşya modelleri: " + foundProps.Count + " çeşit modelin hepsi yerleştirildi.");
            else
                Debug.LogWarning("The Last Delivery: Eşya modelleri: " + foundProps.Count + " bulundu, " + missingProps.Count +
                    " bulunamadı (kutu kondu): " + string.Join(", ", missingProps) +
                    ". " + DiskReport(PropFolder, "*.fbx"));
        }

        // ---------------------------------------------------------------- Malzemeler

        static void CreateMaterials()
        {
            Vector2 m2 = new Vector2(2f, 2f);
            sidingWhite = Mat("Siding_White", "siding_white", m2);
            sidingBlue = Mat("Siding_Blue", "siding_blue", m2);
            sidingYellow = Mat("Siding_Yellow", "siding_yellow", m2);
            sidingGreen = Mat("Siding_Green", "siding_green", m2);
            roofDark = Mat("Roof_Dark", "roof_shingles", m2);
            roofBrown = Mat("Roof_Brown", "roof_shingles_brown", m2);
            paint = Mat("Paint_Beige", "paint_wall", new Vector2(3f, 3f));
            paintBlue = Mat("Paint_Blue", "paint_wall_blue", new Vector2(3f, 3f));
            wallpaper = Mat("Wallpaper_Green", "wallpaper", new Vector2(1.5f, 1.5f));
            woodFloor = Mat("Floor_Wood", "wood_floor", new Vector2(2f, 2f), smoothness: 0.25f);
            carpet = Mat("Floor_Carpet", "carpet", new Vector2(2f, 2f));
            tileFloor = Mat("Floor_Tile", "tile_floor", new Vector2(1.2f, 1.2f), smoothness: 0.3f);
            tileBath = Mat("Tile_Bath", "tile_bath", new Vector2(1.2f, 1.2f), smoothness: 0.3f);
            concrete = Mat("Concrete", "concrete", new Vector2(3f, 3f));
            asphalt = Mat("Asphalt", "asphalt", new Vector2(4f, 4f));
            road = Mat("Road", "road", new Vector2(4f, 6.5f));
            grass = Mat("Grass", "grass", new Vector2(4f, 4f));
            fence = Mat("Wood_Fence", "wood_fence", new Vector2(2f, 2f));
            doorWhite = Mat("Door_White", "door_white", new Vector2(DoorW - 0.04f, DoorH - 0.05f));
            doorRed = Mat("Door_Red", "door_red", new Vector2(DoorW - 0.04f, DoorH - 0.05f));
            garageDoor = Mat("Garage_Door", "garage_door", new Vector2(3f, 2.4f));
            glass = Mat("Glass_Night", "glass_night", new Vector2(1.5f, 1.5f), smoothness: 0.5f);
            windowLit = Mat("Window_Lit", "window_lit", new Vector2(1.2f, 1.2f), unlit: true);
            bark = Mat("Bark", "bark", new Vector2(1f, 2f));
            leaves = Mat("Leaves", "leaves", new Vector2(2f, 2f));
            metal = Mat("Metal", "metal", new Vector2(1f, 1f), smoothness: 0.4f);
            fabric = Mat("Fabric", "fabric", new Vector2(1f, 1f));
            fabricBlue = Mat("Fabric_Blue", "fabric_blue", new Vector2(1f, 1f));
            counter = Mat("Counter", "counter", new Vector2(1f, 1f), smoothness: 0.35f);
            woodFurniture = Mat("Wood_Furniture", "wood_furniture", new Vector2(1f, 1f), smoothness: 0.2f);
            brick = Mat("Brick", "brick", new Vector2(1.5f, 1.5f));
            white = Mat("White_Plastic", "paint_wall", new Vector2(1f, 1f), tint: new Color(1.15f, 1.15f, 1.15f), smoothness: 0.4f);
            doorFrameMat = white; // kapı pervazları pencere çerçeveleriyle aynı beyaz
            screenGlow = Mat("Screen_Glow", null, Vector2.one, tint: new Color(0.45f, 0.65f, 1f), unlit: true);
            paperBag = Mat("Paper_Bag", "fabric", new Vector2(0.5f, 0.5f), tint: new Color(1.4f, 1.1f, 0.75f));
            sidingGray = Mat("Siding_Gray", "siding_white", m2, tint: new Color(0.74f, 0.76f, 0.79f));
            doorNavy = Mat("Door_Navy", "door_white", new Vector2(DoorW - 0.04f, DoorH - 0.05f), tint: new Color(0.2f, 0.26f, 0.46f));
            fabricGray = Mat("Fabric_Gray", "fabric", new Vector2(1f, 1f), tint: new Color(0.7f, 0.71f, 0.74f));
            tailLight = Mat("Car_TailLight", null, Vector2.one, tint: new Color(0.9f, 0.08f, 0.05f), unlit: true);
            danielJacket = Mat("Daniel_Placeholder_Jacket", "fabric", Vector2.one, tint: new Color(0.16f, 0.16f, 0.18f));
            danielPants = Mat("Daniel_Placeholder_Pants", "fabric", Vector2.one, tint: new Color(0.25f, 0.27f, 0.35f));
            danielSkin = Mat("Daniel_Placeholder_Skin", null, Vector2.one, tint: new Color(0.78f, 0.62f, 0.52f));
            clearGlass = TransparentMat("Glass_Clear_V2", new Color(0.8f, 0.9f, 1f, 0.06f));
            // Not: aynı malzeme kurulum sırasında iki kez oluşturulursa ilki bozulur (mor görünür); bu yüzden hepsi burada bir kez yaratılır.
            keyBrass = Mat("Key_Brass", null, Vector2.one, tint: new Color(0.78f, 0.62f, 0.3f), smoothness: 0.6f);
            keyholeBlack = Mat("Keyhole_Black", null, Vector2.one, tint: new Color(0.02f, 0.02f, 0.02f));

            Vector2 m3 = new Vector2(3f, 3f);
            wallDark = Mat("Paint_DarkGray", "paint_wall", m3, tint: new Color(0.45f, 0.46f, 0.49f));
            wallSmoke = Mat("Paint_Smoke", "paint_wall", m3, tint: new Color(0.63f, 0.63f, 0.65f));
            wallOffWhite = Mat("Paint_OffWhite", "paint_wall", m3, tint: new Color(0.86f, 0.84f, 0.8f));
            wallPale = Mat("Paint_PaleGray", "paint_wall", m3, tint: new Color(0.76f, 0.76f, 0.77f));
            wallKitchen = Mat("Paint_KitchenBeige", "paint_wall", m3, tint: new Color(0.68f, 0.6f, 0.5f));
            woodDark = Mat("Floor_WoodDark", "wood_floor", new Vector2(2f, 2f), tint: new Color(0.45f, 0.36f, 0.31f), smoothness: 0.22f);
            woodStairs = Mat("Wood_NearBlack", "wood_furniture", Vector2.one, tint: new Color(0.36f, 0.29f, 0.25f), smoothness: 0.2f);
            walnut = Mat("Wood_Walnut", "wood_furniture", Vector2.one, tint: new Color(0.62f, 0.46f, 0.35f), smoothness: 0.2f);
            tileGray = Mat("Floor_TileGray", "tile_floor", new Vector2(1.2f, 1.2f), tint: new Color(0.52f, 0.53f, 0.55f), smoothness: 0.25f);
            tileBathDark = Mat("Tile_BathDark", "tile_bath", new Vector2(1.2f, 1.2f), tint: new Color(0.4f, 0.42f, 0.45f), smoothness: 0.3f);
            floorBlack = Mat("Floor_BathBlack", "tile_floor", new Vector2(1.2f, 1.2f), tint: new Color(0.17f, 0.17f, 0.18f), smoothness: 0.3f);
            counterBlack = Mat("Counter_Black", "counter", Vector2.one, tint: new Color(0.2f, 0.2f, 0.21f), smoothness: 0.4f);
            cabinetDark = Mat("Cabinet_DarkBrown", "wood_furniture", Vector2.one, tint: new Color(0.42f, 0.32f, 0.25f), smoothness: 0.15f);
            concreteRaw = Mat("Concrete_Basement", "concrete", m3, tint: new Color(0.62f, 0.62f, 0.6f));
            curtain = Mat("Curtain_DarkGray", "curtain_fabric", new Vector2(0.5f, 2.4f), tint: new Color(0.4f, 0.4f, 0.43f));
            curtainBrown = Mat("Curtain_Brown", "curtain_fabric", new Vector2(0.5f, 2.4f), tint: new Color(0.55f, 0.42f, 0.31f));
            fabricDark = Mat("Fabric_DarkGray", "fabric", Vector2.one, tint: new Color(0.4f, 0.41f, 0.44f));
            doorDark = Mat("Door_DarkWood", "door_white", new Vector2(DoorW - 0.04f, DoorH - 0.05f), tint: new Color(0.42f, 0.35f, 0.3f));
        }

        /// <summary>
        /// Saydam cam: dışarısı net görünür, çok hafif mavimsi. URP Lit'in saydam ayarları koddan her zaman
        /// tutmadığı için (cam süt gibi kalıyordu) her projede saydam çalışan basit bir gölgelendirici kullanılır.
        /// </summary>
        static Material TransparentMat(string name, Color color)
        {
            string folder = Root + "/Generated/Materials";
            EnsureFolder(folder);
            string path = folder + "/" + name + ".mat";
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");

            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader);
                AssetDatabase.CreateAsset(m, path);
            }
            m.shader = shader;
            m.color = color;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            createdMaterials[path] = m;
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material Mat(string name, string texture, Vector2 worldSize, Color? tint = null, bool unlit = false, float smoothness = 0.08f)
        {
            string folder = Root + "/Generated/Materials";
            EnsureFolder(folder);
            string path = folder + "/" + name + ".mat";

            Shader shader = Shader.Find(unlit ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find(unlit ? "Unlit/Texture" : "Standard");

            // Kurulum sırasında içe aktarma duraklatıldığı için yeni yaratılan malzeme diskten okunamaz;
            // aynı adla ikinci kez yaratılırsa ilki bozulur ve mor görünür. Bu yüzden bu kurulumda yaratılanlar hatırlanır.
            if (!createdMaterials.TryGetValue(path, out var material) || material == null)
                material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            else if (material.shader != shader)
            {
                material.shader = shader;
            }
            createdMaterials[path] = material;

            Texture2D tex = texture == null ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(TextureFolder + "/" + texture + ".png");
            if (texture != null && tex == null)
            {
                foreach (string guid in AssetDatabase.FindAssets(texture + " t:Texture2D"))
                {
                    string p = AssetDatabase.GUIDToAssetPath(guid);
                    if (System.IO.Path.GetFileNameWithoutExtension(p) != texture) continue;
                    tex = AssetDatabase.LoadAssetAtPath<Texture2D>(p);
                    if (tex != null) break;
                }
                if (tex == null) missingTextures.Add(texture);
            }
            Vector2 scale = new Vector2(1f / worldSize.x, 1f / worldSize.y);
            foreach (string prop in new[] { "_BaseMap", "_MainTex" })
            {
                if (!material.HasProperty(prop)) continue;
                material.SetTexture(prop, tex);
                material.SetTextureScale(prop, scale);
            }

            Color color = tint ?? Color.white;
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
            if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", smoothness);
            EditorUtility.SetDirty(material);
            return material;
        }

        // ---------------------------------------------------------------- Ev kabuğu

        struct Opening
        {
            public float start, end, bottom, top;
            public bool glass;

            public Opening(float start, float end, float bottom, float top, bool glass)
            {
                this.start = start; this.end = end; this.bottom = bottom; this.top = top; this.glass = glass;
            }
        }

        static Opening DoorOp(float start, float width = DoorW) => new Opening(start, start + width, 0f, DoorH, false);
        static Opening ArchOp(float start, float end) => new Opening(start, end, 0f, 2.3f, false);
        static Opening WindowOp(float start, float end, float bottom = 0.9f, float top = 2.1f, bool hasGlass = true)
            => new Opening(start, end, bottom, top, hasGlass);

        // Ev planı (Mert'in 2026-12-16 tarifi). Ev x -6..6, z 0..D; ön cephe sokağa (-z) bakar.
        // Alt kat: ortada dar uzun giriş holü (merdiven kapının karşısında, altında depo dolabı), solda salon (iki kat yüksekliğinde),
        // sağda yemek odası, arkasında mutfak; holün devamı arka koridor (çamaşır odası, bodrum kapısı, arka kapı).
        // Garaj sağda, arkaya doğru (x 6..10, z GZ..D), mutfaktan kapıyla girilir.
        // Üst kat: dar koridor; önde Ethan'ın odası, garaj tarafında banyo (penceresi garaj çatısına), arkada misafir odası,
        // karşısında ebeveyn odası. Bodrum salonun ve çamaşır odasının altında.
        const float D = 11f;           // evin derinliği
        const float GZ = 3.5f;         // garajın ön yüzü
        const float BF = -2.75f;       // bodrum zemini

        static void BuildHouseShell(Transform house)
        {
            var shell = Group("Shell", house);

            // Dış görünüş: açık gri ahşap kaplama, beyaz pencere çerçeveleri, koyu kahverengi çatı.
            // Her duvarın iç yüzü, arkasındaki odanın boyasıyla kaplanır.
            ExteriorWallRooms("Front_F0", shell, true, 0f, -6.1f, 6.1f, 0f, F1, -1f, sidingGray,
                new[] { (-6.1f, -1f, wallDark), (-1f, 1.4f, wallSmoke), (1.4f, 6.1f, wallSmoke) },
                DoorOp(-0.45f), WindowOp(-5.2f, -1.6f, 0.7f, 2.2f), WindowOp(2.5f, 4.8f));
            ExteriorWallRooms("Front_F1", shell, true, 0f, -6.1f, 6.1f, F1, 2.9f, -1f, sidingGray,
                new[] { (-6.1f, -1f, wallDark), (-1f, 1.4f, wallSmoke), (1.4f, 6.1f, wallDark) },
                WindowOp(-0.4f, 0.4f, 1.0f, 1.8f), WindowOp(2.2f, 4.8f, 0.8f, 2.1f)); // salonun üstündeki yüksek pencere kaldırıldı

            // Arka cephe (z = D): arka kapı, lavabonun üstündeki geniş mutfak penceresi.
            ExteriorWallRooms("Back_F0", shell, true, D, -6.1f, 6.1f, 0f, F1, 1f, sidingGray,
                new[] { (-6.1f, -1f, wallDark), (-1f, 1.4f, wallSmoke), (1.4f, 6.1f, wallKitchen) },
                DoorOp(-0.45f), WindowOp(2.4f, 5.0f, 1.05f, 2.0f));
            ExteriorWallRooms("Back_F1", shell, true, D, -6.1f, 6.1f, F1, 2.9f, 1f, sidingGray,
                new[] { (-6.1f, -1f, wallSmoke), (-1f, 1.4f, wallSmoke), (1.4f, 6.1f, wallPale) },
                WindowOp(-4.5f, -2.5f), WindowOp(-0.35f, 0.75f, 1.0f, 2.0f), WindowOp(2.8f, 4.6f));

            // Sol cephe (x = -6).
            ExteriorWallRooms("Left_F0", shell, false, -6f, 0f, D, 0f, F1, -1f, sidingGray,
                new[] { (0f, 6f, wallDark), (6f, D, wallDark) },
                WindowOp(0.7f, 1.9f), WindowOp(8.4f, 9.3f, 1.4f, 2.1f));
            ExteriorWallRooms("Left_F1", shell, false, -6f, 0f, D, F1, 2.9f, -1f, sidingGray,
                new[] { (0f, 6f, wallDark), (6f, D, wallSmoke) }); // salonun üstündeki yüksek pencere kaldırıldı

            // Sağ cephe (x = 6): yemek odası penceresi, mutfaktan garaja kapı; üstte banyodan garaj çatısına pencere.
            ExteriorWallRooms("Right_F0", shell, false, 6f, 0f, D, 0f, F1, 1f, sidingGray,
                new[] { (0f, 4.8f, wallSmoke), (4.8f, D, wallKitchen) },
                WindowOp(1.0f, 2.6f), DoorOp(8.4f));
            ExteriorWallRooms("Right_F1", shell, false, 6f, 0f, D, F1, 2.9f, 1f, sidingGray,
                new[] { (0f, 4.6f, wallDark), (4.6f, 7.4f, wallSmoke), (7.4f, D, wallPale) },
                WindowOp(5.6f, 6.4f, 0.9f, 1.8f, hasGlass: false), WindowOp(9.0f, 10.2f));

            // Üst kat tavanı ve çatı.
            Block("Ceiling_F1", new Vector3(0f, F1 + 2.85f, D * 0.5f), new Vector3(12f, 0.1f, D), wallOffWhite, shell);
            MeshObject("Roof", ProcMesh.GableRoof(12.8f, D + 1f, 2.4f), new Vector3(0f, F1 + 2.9f, D * 0.5f), roofBrown, shell, collider: false);

            // Ön basamak (veranda) ve temel şeridi.
            Block("Porch", new Vector3(0f, -0.15f, -0.9f), new Vector3(3f, 0.3f, 1.6f), concrete, shell);
            Block("Foundation_Front", new Vector3(0f, -0.15f, -0.13f), new Vector3(12.2f, 0.3f, 0.06f), brick, shell, collider: false);

            // Veranda: iki ahşap sandalye, kapının iki yanında dekoratif lambalar.
            Prop("PorchChair", new Vector3(-1.1f, 0f, -0.75f), new Vector3(0.55f, 0.9f, 0.6f), 200f, woodFurniture, shell);
            Prop("PorchChair", new Vector3(1.15f, 0f, -0.6f), new Vector3(0.55f, 0.9f, 0.6f), 160f, woodFurniture, shell);
            Prop("WallLamp", new Vector3(-0.85f, 1.75f, -0.18f), new Vector3(0.15f, 0.25f, 0.15f), 180f, windowLit, shell, collider: false);
            Prop("WallLamp", new Vector3(1.0f, 1.75f, -0.18f), new Vector3(0.15f, 0.25f, 0.15f), 180f, windowLit, shell, collider: false);

            // Alt kat tavanları. Merdiven boşluğu x -1..0, z 1.6..5.8 açık. Salonun da normal tavanı var (Mert: iki kat yüksekliği kalktı).
            foreach (var r in new[]
            {
                new Rect(-1f, 0f, 2.4f, 1.6f), new Rect(0f, 1.6f, 1.4f, 4.2f), new Rect(-1f, 5.8f, 2.4f, D - 5.8f),
                new Rect(1.4f, 0f, 4.6f, D), new Rect(-6f, 6f, 5f, D - 6f), new Rect(-6f, 0f, 5f, 6f)
            })
            {
                Block("Ceiling_F0", new Vector3(r.x + r.width / 2f, H + 0.025f, r.y + r.height / 2f), new Vector3(r.width, 0.05f, r.height), wallOffWhite, shell);
            }
        }

        struct WindowInfo
        {
            public string name;
            public bool alongX;
            public float wall, outward, start, end, bottom, top;
        }
        static readonly List<WindowInfo> windows = new List<WindowInfo>();

        /// <summary>Dışı siding, içi boya olan iki katmanlı dış duvar.</summary>
        static void ExteriorWall(string name, Transform parent, bool alongX, float fixedCoord, float from, float to,
            float baseY, float height, float outward, Material outer, Material inner, params Opening[] openings)
        {
            ExteriorWallRooms(name, parent, alongX, fixedCoord, from, to, baseY, height, outward, outer,
                new[] { (from, to, inner) }, openings);
        }

        /// <summary>
        /// Dış duvar; iç yüzü odalara göre parçalanır (her parça arkasındaki odanın boyası).
        /// rooms: duvar ekseni boyunca (başlangıç, bitiş, iç malzeme).
        /// </summary>
        static void ExteriorWallRooms(string name, Transform parent, bool alongX, float fixedCoord, float from, float to,
            float baseY, float height, float outward, Material outer, (float a, float b, Material m)[] rooms, params Opening[] openings)
        {
            float half = T * 0.5f;
            Wall(name + "_Out", parent, alongX, fixedCoord + outward * half * 0.5f, from, to, baseY, height, half, outer, openings);
            for (int i = 0; i < rooms.Length; i++)
            {
                float a = Mathf.Max(rooms[i].a, from + 0.1f), b = Mathf.Min(rooms[i].b, to - 0.1f);
                Wall(name + "_In" + i, parent, alongX, fixedCoord - outward * half * 0.5f, a, b, baseY, height, half, rooms[i].m, openings);
            }

            foreach (var o in openings)
            {
                if (o.bottom <= 0f) continue;
                float mid = (o.start + o.end) * 0.5f, w = o.end - o.start, h = o.top - o.bottom;
                float y = baseY + (o.bottom + o.top) * 0.5f;
                if (o.glass)
                {
                    Vector3 pos = alongX ? new Vector3(mid, y, fixedCoord) : new Vector3(fixedCoord, y, mid);
                    Vector3 size = alongX ? new Vector3(w, h, 0.03f) : new Vector3(0.03f, h, w);
                    var pane = Block(name + "_Glass", pos, size, clearGlass, parent);
                    pane.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    windows.Add(new WindowInfo { name = name, alongX = alongX, wall = fixedCoord, outward = outward, start = o.start, end = o.end, bottom = baseY + o.bottom, top = baseY + o.top });
                }
                // Beyaz pencere çerçevesi (dış taraf).
                float fz = outward * 0.11f;
                for (int side = -1; side <= 1; side += 2)
                {
                    float edge = (side < 0 ? o.start : o.end) + side * 0.035f;
                    Vector3 vPos = alongX ? new Vector3(edge, y, fixedCoord + fz) : new Vector3(fixedCoord + fz, y, edge);
                    Vector3 vSize = alongX ? new Vector3(0.07f, h + 0.14f, 0.05f) : new Vector3(0.05f, h + 0.14f, 0.07f);
                    Block(name + "_Frame", vPos, vSize, white, parent, collider: false);
                }
                Vector3 topPos = alongX ? new Vector3(mid, baseY + o.top + 0.035f, fixedCoord + fz) : new Vector3(fixedCoord + fz, baseY + o.top + 0.035f, mid);
                Vector3 topSize = alongX ? new Vector3(w + 0.14f, 0.07f, 0.05f) : new Vector3(0.05f, 0.07f, w + 0.14f);
                Block(name + "_Frame", topPos, topSize, white, parent, collider: false);
                // Pencere denizliği (dış taraf).
                Vector3 sillPos = alongX ? new Vector3(mid, baseY + o.bottom - 0.03f, fixedCoord + outward * 0.15f)
                                         : new Vector3(fixedCoord + outward * 0.15f, baseY + o.bottom - 0.03f, mid);
                Vector3 sillSize = alongX ? new Vector3(w + 0.2f, 0.06f, 0.12f) : new Vector3(0.12f, 0.06f, w + 0.2f);
                Block(name + "_Sill", sillPos, sillSize, white, parent, collider: false);
            }
        }

        /// <summary>Kapı ve pencere boşlukları olan düz duvar. Boşluk koordinatları duvar ekseni boyuncadır.</summary>
        static void Wall(string name, Transform parent, bool alongX, float fixedCoord, float from, float to,
            float baseY, float height, float thickness, Material material, params Opening[] openings)
        {
            var list = new List<Opening>(openings);
            list.Sort((a, b) => a.start.CompareTo(b.start));
            int index = 0;

            void Piece(float a, float b, float y0, float y1)
            {
                a = Mathf.Max(a, from); b = Mathf.Min(b, to);
                if (b - a < 0.01f || y1 - y0 < 0.01f) return;
                float along = (a + b) * 0.5f, cy = baseY + (y0 + y1) * 0.5f;
                Vector3 pos = alongX ? new Vector3(along, cy, fixedCoord) : new Vector3(fixedCoord, cy, along);
                Vector3 size = alongX ? new Vector3(b - a, y1 - y0, thickness) : new Vector3(thickness, y1 - y0, b - a);
                Block(name + "_" + index++, pos, size, material, parent);
            }

            float cursor = from;
            foreach (var o in list)
            {
                Piece(cursor, o.start, 0f, height);
                if (o.bottom > 0f) Piece(o.start, o.end, 0f, o.bottom);
                if (o.top < height) Piece(o.start, o.end, o.top, height);
                cursor = Mathf.Max(cursor, o.end);
            }
            Piece(cursor, to, 0f, height);
        }

        // ---------------------------------------------------------------- Alt kat

        static void BuildGroundFloor(Transform f, Transform lights)
        {
            // ---- Zeminler
            Floor("Floor_Hall", -1f, 1.4f, 0f, D, 0f, woodDark, f);
            Floor("Floor_Living", -6f, -1f, 0f, 6f, 0f, woodDark, f);
            Floor("Floor_Laundry", -6f, -2.2f, 6f, 9.8f, 0f, tileGray, f);
            Floor("Floor_LivingPassage", -2.2f, -1f, 6f, 9.8f, 0f, woodDark, f);   // salonun arkasından arka koridora geçit
            Floor("Floor_BasementLanding", -1.9f, -1f, 9.8f, D, 0f, woodDark, f);   // bodrum merdiveninin başı
            Floor("Floor_Dining", 1.4f, 6f, 0f, 4.8f, 0f, woodDark, f);
            Floor("Floor_Kitchen", 1.4f, 6f, 4.8f, D, 0f, tileGray, f);

            // ---- İç duvarlar
            // Hol ile salon / çamaşır odası / bodrum merdiveni arası.
            Wall("Hall_Left", f, false, -1f, 0.1f, D - 0.1f, 0f, H, T, wallSmoke, ArchOp(0.25f, 1.5f), ArchOp(6.4f, 7.6f), DoorOp(10.0f));
            // Hol ile yemek odası / mutfak arası.
            Wall("Hall_Right", f, false, 1.4f, 0.1f, D - 0.1f, 0f, H, T, wallSmoke, ArchOp(1.0f, 2.6f), DoorOp(7.2f));
            // Salonun arka duvarı iki kat boyunca (üstte ebeveyn odasının ön duvarı). Şömine buna yaslanır.
            Wall("Living_Back", f, true, 6f, -5.9f, -1.1f, 0f, F1 + 2.8f, T, wallDark, ArchOp(-2.05f, -1.15f));
            // Salon çıkmaz sokak olmasın: arka köşesinden dar bir geçitle arka koridora bağlanır; çamaşır odasının kapısı bu geçitte.
            Wall("Laundry_Passage", f, false, -2.2f, 6.1f, 9.7f, 0f, H, T, wallDark, DoorOp(8.2f));
            Wall("Laundry_Stairs", f, true, 9.8f, -5.9f, -1.1f, 0f, H, T, wallDark);
            Wall("Dining_Kitchen", f, true, 4.8f, 1.5f, 5.9f, 0f, H, T, wallSmoke, ArchOp(2.4f, 4.6f));
            // Salonun üst yarısı (iki kat yüksekliği) ile üst kat koridoru arası.
            Wall("Living_Hall_Upper", f, false, -1f, 0.1f, 6.1f, H, F1 + 2.85f - H, T, wallSmoke);

            // ---- Kapılar
            var frontDoor = MakeDoor("FrontDoor", f, new Vector3(-0.45f, 0f, 0f), true, -95f, doorNavy);
            frontDoorRef = frontDoor.GetComponent<TheLastDelivery.Door>();
            Lockable(frontDoor, Vector3.forward, true);   // içeriden (+Z) kilitlenir, dışarıda anahtar deliği
            BuildFrontDoorExtras(f, frontDoor.transform);
            Lockable(MakeDoor("BackDoor", f, new Vector3(-0.45f, 0f, D), true, 95f, doorWhite), Vector3.back, true);
            MakeDoor("KitchenDoor", f, new Vector3(1.4f, 0f, 7.2f), false, 95f, doorDark);
            MakeDoor("LaundryDoor", f, new Vector3(-2.2f, 0f, 8.2f), false, -95f, doorDark);
            MakeDoor("BasementDoor", f, new Vector3(-1f, 0f, 10.0f), false, -95f, doorDark);
            Lockable(MakeDoor("GarageDoor_Inner", f, new Vector3(6f, 0f, 8.4f), false, 95f, doorWhite), Vector3.left);

            // ---- Ana merdiven: kapının karşısında, koyu ahşap. 15 basamak (0.2 m yüksek, 0.28 m derin), x -1..0, z 1.6..5.8.
            // Alçak basamakların altı dolu; yüksek kısmın altında küçük depo dolabı var.
            var stairs = Group("Stairs", f);
            for (int i = 0; i < 15; i++)
            {
                float top = 0.2f * (i + 1), z = 1.6f + 0.28f * i + 0.14f;
                if (i < 8) Block("Step_" + i, new Vector3(-0.5f, top * 0.5f, z), new Vector3(1f, top, 0.28f), woodStairs, stairs);
                else Block("Step_" + i, new Vector3(-0.5f, top - 0.11f, z), new Vector3(1f, 0.22f, 0.28f), woodStairs, stairs);
            }
            Block("Stair_Banister", new Vector3(0.03f, 1.0f, 2.3f), new Vector3(0.05f, 0.9f, 1.4f), woodStairs, stairs, collider: false);
            Block("Stair_Newel", new Vector3(0.03f, 0.55f, 1.62f), new Vector3(0.1f, 1.1f, 0.1f), woodStairs, stairs);

            // Merdiven altı depo dolabı: yan paneli basamakların altına kadar, kapısı holden.
            const float closetDoorZ = 4.95f, closetDoorW = 0.75f;
            for (int i = 8; i < 15; i++)
            {
                float z0 = 1.6f + 0.28f * i, z1 = z0 + 0.28f, bottom = 0.2f * (i + 1) - 0.22f;
                void Piece(float a, float b, float y0, float y1)
                {
                    if (b - a < 0.01f || y1 - y0 < 0.01f) return;
                    Block("UnderStairs_Panel", new Vector3(-0.05f, (y0 + y1) * 0.5f, (a + b) * 0.5f), new Vector3(0.1f, y1 - y0, b - a), woodStairs, stairs);
                }
                float low = Mathf.Min(bottom, DoorH);
                Piece(z0, Mathf.Min(z1, closetDoorZ), 0f, low);
                Piece(Mathf.Max(z0, closetDoorZ + closetDoorW), z1, 0f, low);
                if (bottom > DoorH) Piece(z0, z1, DoorH, bottom);
            }
            Block("UnderStairs_Back", new Vector3(-0.5f, 1.39f, 5.75f), new Vector3(0.9f, 2.78f, 0.1f), woodStairs, stairs);
            MakeDoor("UnderStairsDoor", f, new Vector3(0f, 0f, closetDoorZ), false, 95f, doorDark, width: closetDoorW);

            var furn = Group("Furniture", f);

            // ---- Giriş holü: sağda portmanto, ayakkabılık ve anahtarlıklı konsol; duvarda aile fotoğrafları; eski avize.
            Prop("CoatRack", new Vector3(1.12f, 0f, 0.45f), new Vector3(0.35f, 1.8f, 0.35f), -90f, woodStairs, furn);
            Prop("ShoeCabinet", new Vector3(1.2f, 0f, 3.4f), new Vector3(1.0f, 0.9f, 0.35f), -90f, woodStairs, furn);
            Prop("ConsoleTable", new Vector3(1.2f, 0f, 4.75f), new Vector3(1.1f, 0.8f, 0.35f), -90f, walnut, furn);
            if (HasProp("WallPhotos")) Prop("WallPhotos", new Vector3(1.27f, 1.3f, 4.0f), new Vector3(1.2f, 0.7f, 0.05f), -90f, woodFurniture, furn, collider: false);
            Prop("Chandelier_Old", new Vector3(0.2f, H - 0.8f, 0.85f), new Vector3(0.55f, 0.8f, 0.55f), 0f, metal, furn, collider: false);
            // Arka koridorda eski bir halı yolluk.
            Block("Hall_Runner", new Vector3(0.45f, 0.005f, 8.4f), new Vector3(0.8f, 0.01f, 3.6f), fabricDark, furn, collider: false);

            // ---- Salon: koyu gri duvarlar, L koltuk TV'ye bakar, arka duvarda kullanılmayan şömine ve yanında lambader.
            if (HasProp("Rug")) Prop("Rug", new Vector3(-4.0f, 0f, 3.0f), new Vector3(2.4f, 0.01f, 2.6f), 90f, fabricDark, furn, collider: false);
            else Block("Rug", new Vector3(-4.0f, 0.005f, 3.0f), new Vector3(2.6f, 0.01f, 2.4f), fabricDark, furn, collider: false);
            Prop("SofaL", new Vector3(-2.85f, 0f, 3.0f), new Vector3(2.6f, 0.86f, 1.8f), -90f, fabricDark, furn);
            Prop("ThrowBlanket", new Vector3(-2.6f, 0.48f, 2.0f), new Vector3(0.5f, 0.12f, 0.38f), -80f, fabric, furn, collider: false);
            Prop("CoffeeTable", new Vector3(-4.3f, 0f, 3.2f), new Vector3(1.2f, 0.44f, 0.6f), 90f, woodStairs, furn);
            Prop("Mug", new Vector3(-4.2f, 0.44f, 3.5f), new Vector3(0.1f, 0.1f, 0.1f), 30f, white, furn, collider: false);
            Prop("Remote", new Vector3(-4.35f, 0.44f, 2.95f), new Vector3(0.05f, 0.02f, 0.17f), 20f, metal, furn, collider: false);
            Prop("Magazines", new Vector3(-4.4f, 0.44f, 3.25f), new Vector3(0.22f, 0.03f, 0.28f), 10f, paintBlue, furn, collider: false);
            Prop("TVUnit_Walnut", new Vector3(-5.66f, 0f, 3.0f), new Vector3(1.8f, 1.3f, 0.45f), 90f, walnut, furn);
            if (!HasProp("TVUnit_Walnut"))
                Block("TV_Screen", new Vector3(-5.68f, 0.96f, 3.0f), new Vector3(0.02f, 0.62f, 1.1f), metal, furn, collider: false);
            Prop("Fireplace", new Vector3(-4.2f, 0f, 5.7f), new Vector3(1.5f, 1.2f, 0.4f), 180f, brick, furn);
            Prop("FloorLamp", new Vector3(-2.9f, 0f, 5.55f), new Vector3(0.35f, 1.6f, 0.35f), 0f, metal, furn);

            // ---- Yemek odası: altı kişilik ceviz masa, kumaş sandalyeler, vitrinli dolap, eski duvar saati; avize masanın ortasını aydınlatır.
            Prop("DiningTable6", new Vector3(3.7f, 0f, 2.4f), new Vector3(1.9f, 0.76f, 1.0f), 0f, walnut, furn);
            foreach (float x in new[] { 3.1f, 3.7f, 4.3f })
            {
                Prop("DiningChair", new Vector3(x, 0f, 1.55f), new Vector3(0.46f, 0.9f, 0.5f), 0f, fabricDark, furn);
                Prop("DiningChair", new Vector3(x, 0f, 3.25f), new Vector3(0.46f, 0.9f, 0.5f), 180f, fabricDark, furn);
            }
            Prop("DisplayCabinet", new Vector3(5.3f, 0f, 4.47f), new Vector3(1.0f, 1.85f, 0.42f), 180f, woodStairs, furn);
            Prop("WallClock", new Vector3(1.95f, 1.75f, 4.68f), new Vector3(0.34f, 0.34f, 0.05f), 180f, white, furn, collider: false);
            Prop("Chandelier_Dining", new Vector3(3.7f, H - 0.75f, 2.4f), new Vector3(0.8f, 0.75f, 0.8f), 0f, metal, furn, collider: false);
            if (HasProp("PhotoFrame")) Prop("PhotoFrame", new Vector3(1.53f, 1.35f, 3.7f), new Vector3(0.4f, 0.5f, 0.03f), 90f, woodFurniture, furn, collider: false);

            // ---- Mutfak: koyu kahve dolaplar, siyah tezgâh; lavabo bahçeye bakan pencerenin altında; sağda büyük buzdolabı; ortada ada.
            const float cz = D - 0.4f;   // arka tezgâhın ortası (derinlik 0.6)
            Block("Counter_Base_A", new Vector3(2.1f, 0.45f, cz), new Vector3(1.2f, 0.9f, 0.58f), cabinetDark, furn);
            Prop("Dishwasher", new Vector3(3.0f, 0f, cz), new Vector3(0.6f, 0.86f, 0.6f), 180f, metal, furn);
            Block("Counter_Base_Sink", new Vector3(3.9f, 0.45f, cz), new Vector3(1.2f, 0.9f, 0.58f), cabinetDark, furn);
            Prop("Oven", new Vector3(4.88f, 0f, cz), new Vector3(0.76f, 0.95f, 0.64f), 180f, metal, furn);
            Block("Counter_Base_B", new Vector3(5.58f, 0.45f, cz), new Vector3(0.64f, 0.9f, 0.58f), cabinetDark, furn);
            Block("Counter_Top_A", new Vector3(3.0f, 0.92f, cz), new Vector3(3.0f, 0.04f, 0.62f), counterBlack, furn);
            Block("Counter_Top_B", new Vector3(5.58f, 0.92f, cz), new Vector3(0.64f, 0.04f, 0.62f), counterBlack, furn);
            Block("Sink_Basin", new Vector3(3.9f, 0.942f, cz), new Vector3(0.6f, 0.005f, 0.4f), metal, furn, collider: false);
            Block("Sink_Faucet", new Vector3(3.9f, 1.07f, cz + 0.2f), new Vector3(0.03f, 0.26f, 0.03f), metal, furn, collider: false);
            for (int i = 0; i < 3; i++)
                Block("Sill_Plant", new Vector3(3.2f + i * 0.6f, 1.12f, D - 0.13f), new Vector3(0.1f, 0.14f, 0.1f), leaves, furn, collider: false);
            Prop("Microwave", new Vector3(5.58f, 0.94f, cz + 0.05f), new Vector3(0.5f, 0.3f, 0.38f), 180f, metal, furn, collider: false);
            // Üst dolaplar pencerenin iki yanında; sol dolabın altında tek güçlü ışık: küçük sarı lamba.
            Block("UpperCabinet_L", new Vector3(1.95f, 1.85f, D - 0.28f), new Vector3(0.9f, 0.7f, 0.35f), cabinetDark, furn);
            Block("UpperCabinet_R", new Vector3(5.45f, 1.85f, D - 0.28f), new Vector3(0.9f, 0.7f, 0.35f), cabinetDark, furn);
            Block("UnderCabinet_Lamp", new Vector3(1.95f, 1.49f, D - 0.3f), new Vector3(0.6f, 0.02f, 0.05f), windowLit, furn, collider: false);
            // Tezgâhta yarım kalmış işler: kupa, kesme tahtası.
            Prop("Mug", new Vector3(2.4f, 0.94f, cz + 0.05f), new Vector3(0.1f, 0.1f, 0.1f), 60f, white, furn, collider: false);
            Block("CuttingBoard", new Vector3(1.85f, 0.95f, cz), new Vector3(0.4f, 0.02f, 0.28f), woodFurniture, furn, collider: false);
            Block("Prep_Onion", new Vector3(1.75f, 0.99f, cz - 0.03f), new Vector3(0.07f, 0.06f, 0.07f), paperBag, furn, collider: false);

            Prop("Fridge", new Vector3(5.5f, 0f, 7f), new Vector3(0.8f, 1.9f, 0.71f), -90f, metal, furn);
            if (HasProp("Calendar")) Prop("Calendar", new Vector3(5.88f, 1.2f, 9.8f), new Vector3(0.3f, 0.45f, 0.02f), -90f, white, furn, collider: false);
            Prop("KitchenTrash", new Vector3(5.65f, 0f, 7.95f), new Vector3(0.4f, 0.72f, 0.4f), -90f, metal, furn);
            Prop("KitchenIsland", new Vector3(3.7f, 0f, 8.2f), new Vector3(1.62f, 0.94f, 0.85f), 0f, cabinetDark, furn);
            Prop("FruitBowl", new Vector3(3.25f, 0.94f, 8.15f), new Vector3(0.34f, 0.15f, 0.34f), 0f, white, furn, collider: false);
            Prop("BreadBasket", new Vector3(4.0f, 0.94f, 8.35f), new Vector3(0.32f, 0.16f, 0.22f), 10f, woodFurniture, furn, collider: false);
            Prop("KnifeBlock", new Vector3(4.35f, 0.94f, 8.0f), new Vector3(0.12f, 0.25f, 0.2f), 180f, woodStairs, furn, collider: false);
            Prop("WallClock", new Vector3(1.53f, 1.9f, 9.6f), new Vector3(0.34f, 0.34f, 0.05f), 90f, white, furn, collider: false);

            // ---- Çamaşır odası: koyu gri duvarlar, eski gri fayans, beyaz makineler, ahşap raf, kova; tek kapı.
            Prop("Washer", new Vector3(-5.5f, 0f, 9.35f), new Vector3(0.7f, 0.9f, 0.7f), 180f, white, furn);
            Prop("Dryer", new Vector3(-4.7f, 0f, 9.35f), new Vector3(0.7f, 0.9f, 0.7f), 180f, white, furn);
            Prop("WoodShelf", new Vector3(-5.7f, 0f, 7.2f), new Vector3(1.0f, 1.8f, 0.38f), 90f, woodFurniture, furn);
            Prop("Bucket", new Vector3(-2.75f, 0f, 9.45f), new Vector3(0.3f, 1.2f, 0.3f), 0f, metal, furn);
            Block("Laundry_FoldedBasket", new Vector3(-3.5f, 0.16f, 9.45f), new Vector3(0.5f, 0.32f, 0.36f), white, furn);
            Block("Laundry_FoldedClothes", new Vector3(-3.5f, 0.35f, 9.45f), new Vector3(0.42f, 0.08f, 0.3f), fabricGray, furn, collider: false);
            if (HasProp("FluorescentLight")) Prop("FluorescentLight", new Vector3(-4.1f, H - 0.08f, 7.9f), new Vector3(1.2f, 0.08f, 0.3f), 0f, windowLit, furn, collider: false);

            // ---- Işıklar: loş. Salonda sadece lambader, holde zayıf eski avize, mutfakta dolap altı sarı lamba.
            MakePointLight("Light_Living", new Vector3(-3.5f, H - 0.35f, 3f), new Color(1f, 0.8f, 0.58f), 0.9f, 7f, lights, false);
            MakePointLight("Light_FloorLamp", new Vector3(-2.9f, 1.45f, 5.5f), new Color(1f, 0.74f, 0.48f), 0.75f, 4.5f, lights, true);
            MakePointLight("Light_Hall", new Vector3(0.2f, 2.15f, 0.85f), new Color(1f, 0.78f, 0.5f), 0.45f, 4.5f, lights, true);
            MakePointLight("Light_BackHall", new Vector3(0.2f, 2.6f, 8.6f), new Color(1f, 0.8f, 0.6f), 0.3f, 4f, lights, true);
            MakePointLight("Light_Dining", new Vector3(3.7f, 2.0f, 2.4f), new Color(1f, 0.78f, 0.55f), 0.9f, 2.6f, lights, true);
            MakePointLight("Light_Kitchen", new Vector3(3.7f, 2.6f, 8f), new Color(1f, 0.95f, 0.85f), 1.0f, 7f, lights, false);
            MakePointLight("Light_UnderCabinet", new Vector3(1.95f, 1.42f, D - 0.45f), new Color(1f, 0.8f, 0.4f), 0.8f, 2.8f, lights, true);
            MakePointLight("Light_Laundry", new Vector3(-4.1f, 2.6f, 7.9f), new Color(0.82f, 0.92f, 1f), 0.45f, 4.5f, lights, true);
            tvLight = MakePointLight("Light_TV", new Vector3(-5.2f, 1.0f, 3.0f), new Color(0.45f, 0.6f, 1f), 0.9f, 4.5f, lights, false);
        }

        // ---------------------------------------------------------------- Bodrum

        static void BuildBasement(Transform b, Transform lights)
        {
            // Mutfak koridorundaki kapıdan dar, dik ahşap merdivenle inilir. Ham beton, açıkta borular, şofben, sigorta kutusu.
            Floor("Basement_Floor", -6f, -1f, 2f, D, BF, concreteRaw, b);
            float h = -0.15f - BF;
            Wall("Basement_W", b, false, -6f, 2f, D, BF, h, T, concreteRaw);
            Wall("Basement_E", b, false, -1f, 2.1f, D - 0.1f, BF, h, T, concreteRaw);
            Wall("Basement_S", b, true, 2f, -6f, -1f, BF, h, T, concreteRaw);
            Wall("Basement_N", b, true, D, -6f, -1f, BF, h, T, concreteRaw);
            // Tavan: üst katın döşemesinin altı (merdiven boşluğu hariç).
            Block("Basement_Ceiling", new Vector3(-3.5f, -0.18f, 5.9f), new Vector3(5f, 0.05f, 7.8f), concreteRaw, b, collider: false);

            // Merdiven: 10 basamak, 0.25 m yüksek, 0.25 m derin, batıya doğru iner.
            for (int i = 0; i < 10; i++)
            {
                float top = -0.25f * (i + 1), x = -1.9f - 0.25f * i - 0.125f;
                Block("BasementStep_" + i, new Vector3(x, (top + BF) * 0.5f, 10.4f), new Vector3(0.25f, top - BF, 1.0f), woodStairs, b);
            }
            Block("BasementStair_Rail", new Vector3(-3.15f, -0.35f, 9.92f), new Vector3(3.5f, 0.05f, 0.05f), woodFurniture, b, collider: false)
                .transform.localRotation = Quaternion.Euler(0f, 0f, 45f);

            var furn = Group("Furniture", b);
            Prop("WaterHeater", new Vector3(-5.5f, BF, 2.7f), new Vector3(0.56f, 1.6f, 0.56f), 0f, white, furn);
            // Sigorta kutusu (3. gece: elektrikler kesilince buraya inilir). Kapağın menteşesi sol kenarında.
            var fuse = Prop("ElectricalPanel", new Vector3(-1.15f, BF + 1.25f, 5.0f), new Vector3(0.42f, 0.62f, 0.1f), -90f, metal, furn, collider: false);
            fuse.name = "FuseBox";
            if (HasProp("ElectricalPanel_Door"))
            {
                var door = Prop("ElectricalPanel_Door", new Vector3(-1.15f - 0.058f, BF + 1.25f, 5.0f + 0.21f), new Vector3(0.42f, 0.62f, 0.015f), -90f, metal, furn, collider: false);
                door.name = "FuseBox_Door";
                foreach (var t in door.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = false;
            }
            Prop("MetalShelf", new Vector3(-5.67f, BF, 6.5f), new Vector3(1.2f, 1.9f, 0.48f), 90f, metal, furn);
            Prop("PlasticBin", new Vector3(-1.6f, BF, 9.3f), new Vector3(0.64f, 0.34f, 0.44f), 0f, white, furn);
            Prop("PlasticBin", new Vector3(-1.6f, BF + 0.34f, 9.3f), new Vector3(0.64f, 0.34f, 0.44f), 8f, white, furn);
            Prop("OldChair", new Vector3(-3.6f, BF, 3.4f), new Vector3(0.44f, 0.9f, 0.42f), 30f, woodFurniture, furn);
            Prop("Boxes", new Vector3(-4.4f, BF, 2.55f), new Vector3(0.9f, 0.6f, 0.7f), 0f, concrete, furn);
            Prop("Boxes", new Vector3(-2.0f, BF, 2.55f), new Vector3(0.9f, 0.6f, 0.7f), 0f, concrete, furn);
            // Üzeri örtülü eski kanepe.
            Block("OldSofa_Covered", new Vector3(-3.2f, BF + 0.4f, 7.8f), new Vector3(1.9f, 0.8f, 0.85f), fabricGray, furn);

            // Borular, kablolar, havalandırma kanalı.
            Block("Pipe_A", new Vector3(-3.5f, -0.4f, 4.0f), new Vector3(5f, 0.08f, 0.08f), metal, furn, collider: false);
            Block("Pipe_B", new Vector3(-3.5f, -0.5f, 4.25f), new Vector3(5f, 0.06f, 0.06f), metal, furn, collider: false);
            Block("Pipe_Down", new Vector3(-5.5f, -0.95f, 2.75f), new Vector3(0.06f, 1.0f, 0.06f), metal, furn, collider: false);
            Block("Duct", new Vector3(-2.3f, -0.4f, 5.9f), new Vector3(0.45f, 0.3f, 7.6f), metal, furn, collider: false);
            Block("Cables", new Vector3(-1.2f, -0.3f, 6.5f), new Vector3(0.03f, 0.03f, 8f), keyholeBlack, furn, collider: false);
            Block("Cable_ToPanel", new Vector3(-1.17f, -0.65f, 5.0f), new Vector3(0.03f, 0.7f, 0.03f), keyholeBlack, furn, collider: false);

            // Zemin seviyesinin hemen altında minicik pencere: dışarıdan çok az ay ışığı.
            Block("Basement_Window", new Vector3(-5.89f, -0.5f, 5.0f), new Vector3(0.03f, 0.28f, 0.7f), glass, furn, collider: false);
            MakePointLight("Light_BasementWindow", new Vector3(-5.6f, -0.6f, 5.0f), new Color(0.5f, 0.6f, 0.85f), 0.25f, 2.5f, lights, true);

            // Tek zayıf ampul.
            if (HasProp("CeilingBulb")) Prop("CeilingBulb", new Vector3(-3.5f, -0.5f, 6.0f), new Vector3(0.1f, 0.3f, 0.1f), 0f, windowLit, furn, collider: false);
            else Block("Bulb", new Vector3(-3.5f, -0.3f, 6.0f), new Vector3(0.08f, 0.12f, 0.08f), windowLit, furn, collider: false);
            MakePointLight("Light_Basement", new Vector3(-3.5f, -0.6f, 6.0f), new Color(1f, 0.78f, 0.5f), 0.55f, 6.5f, lights, true);
        }

        // ---------------------------------------------------------------- Üst kat

        static void BuildUpperFloor(Transform f, Transform lights)
        {
            // ---- Zeminler (salonun üstü boş: iki kat yüksekliğinde).
            Floor("Floor_Hall_Front", -1f, 1.4f, 0f, 1.6f, F1, woodDark, f);
            Floor("Floor_Hall_Side", 0f, 1.4f, 1.6f, 5.8f, F1, woodDark, f);
            Floor("Floor_Hall_Back", -1f, 1.4f, 5.8f, D, F1, woodDark, f);
            Floor("Floor_Ethan", 1.4f, 6f, 0f, 4.6f, F1, woodDark, f);
            Floor("Floor_Bath", 1.4f, 6f, 4.6f, 7.4f, F1, floorBlack, f);
            Floor("Floor_Guest", 1.4f, 6f, 7.4f, D, F1, woodDark, f);
            Floor("Floor_Master", -6f, -1f, 6f, D, F1, woodDark, f);

            // ---- İç duvarlar
            Wall("Hall_Left_F1", f, false, -1f, 6.1f, D - 0.1f, F1, H, T, wallSmoke, DoorOp(6.5f));
            Wall("Hall_Right_F1", f, false, 1.4f, 0.1f, D - 0.1f, F1, H, T, wallSmoke, DoorOp(3.0f), DoorOp(5.9f), DoorOp(8.2f));
            Wall("Ethan_Bath", f, true, 4.6f, 1.5f, 5.9f, F1, H, T, wallDark);
            Wall("Bath_Guest", f, true, 7.4f, 1.5f, 5.9f, F1, H, T, wallSmoke);
            // Banyonun alt yarısı koyu gri fayans.
            Block("Bath_Wainscot_N", new Vector3(3.7f, F1 + 0.6f, 4.72f), new Vector3(4.4f, 1.2f, 0.02f), tileBathDark, f, collider: false);
            Block("Bath_Wainscot_S", new Vector3(3.7f, F1 + 0.6f, 7.28f), new Vector3(4.4f, 1.2f, 0.02f), tileBathDark, f, collider: false);
            Block("Bath_Wainscot_E", new Vector3(5.88f, F1 + 0.6f, 6.0f), new Vector3(0.02f, 1.2f, 2.6f), tileBathDark, f, collider: false);


            // Merdiven boşluğunun korkuluğu.
            Block("Railing_Side", new Vector3(0.03f, F1 + 0.45f, 3.7f), new Vector3(0.06f, 0.9f, 4.2f), woodStairs, f);
            Block("Railing_Front", new Vector3(-0.5f, F1 + 0.45f, 1.63f), new Vector3(1f, 0.9f, 0.06f), woodStairs, f);

            // ---- Kapılar (oda kapıları içeriden kilitlenir).
            Lockable(MakeDoor("MasterDoor", f, new Vector3(-1f, F1, 6.5f), false, -95f, doorDark), Vector3.left);
            Lockable(MakeDoor("EthanDoor", f, new Vector3(1.4f, F1, 3.0f), false, 95f, doorDark), Vector3.right);
            Lockable(MakeDoor("BathroomDoor", f, new Vector3(1.4f, F1, 5.9f), false, 95f, doorDark), Vector3.right);
            Lockable(MakeDoor("GuestDoor", f, new Vector3(1.4f, F1, 8.2f), false, 95f, doorDark), Vector3.right);

            // Banyo penceresinden garaj çatısına geçiş.
            var climb = new GameObject("BathroomWindow_Climb");
            climb.transform.SetParent(f, false);
            climb.transform.localPosition = new Vector3(6f, F1 + 1.35f, 6.0f);
            var trigger = climb.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.size = new Vector3(0.4f, 0.9f, 0.8f);
            var climbThrough = climb.AddComponent<ClimbThrough>();
            climbThrough.sideA = Marker("Climb_Inside", f, new Vector3(5.3f, F1, 6.0f), -90f);
            climbThrough.sideB = Marker("Climb_Roof", f, new Vector3(6.8f, 3.15f, 6.0f), 90f);

            var furn = Group("Furniture", f);

            // ---- Koridor: fotoğraflar ve tablolar; iki lamba, biri titriyor.
            for (int i = 0; i < 3; i++)
                Block("Hall_Frame_" + i, new Vector3(1.28f, F1 + 1.45f + (i % 2) * 0.12f, 4.3f + i * 0.5f), new Vector3(0.03f, 0.38f, 0.3f), woodStairs, furn, collider: false);
            Block("Hall_Painting", new Vector3(-0.88f, F1 + 1.5f, 9.0f), new Vector3(0.03f, 0.6f, 0.8f), woodFurniture, furn, collider: false);
            Block("Hall_Lamp_A", new Vector3(0.7f, F1 + 2.76f, 3.2f), new Vector3(0.22f, 0.06f, 0.22f), windowLit, furn, collider: false);
            Block("Hall_Lamp_B", new Vector3(0.2f, F1 + 2.76f, 8.8f), new Vector3(0.22f, 0.06f, 0.22f), windowLit, furn, collider: false);

            // ---- Ethan'ın odası (önde, sokağa bakar): koyu gri duvarlar, dağınık tek kişilik yatak, iki monitörlü masa.
            Prop("EthanBed", new Vector3(5.3f, F1, 1.4f), new Vector3(1.1f, 0.6f, 2.1f), 180f, fabricBlue, furn);
            Prop("Nightstand", new Vector3(5.65f, F1, 2.85f), new Vector3(0.45f, 0.6f, 0.45f), -90f, woodStairs, furn);
            Block("DigitalClock", new Vector3(5.62f, F1 + 0.6f, 2.85f), new Vector3(0.12f, 0.06f, 0.05f), keyholeBlack, furn, collider: false);
            Block("DigitalClock_Digits", new Vector3(5.585f, F1 + 0.61f, 2.85f), new Vector3(0.005f, 0.03f, 0.09f), tailLight, furn, collider: false);
            // Büyük koyu gardırop (saklanma yeri, Mert'in seçimi): sağ duvarda yatağın yanında; kapak aralığından oda kapısı karşıdan görünür.
            ethanWardrobe = Prop("Wardrobe", new Vector3(5.6f, F1, 3.85f), new Vector3(1.2f, 2f, 0.6f), -90f, woodStairs, furn);
            if (HasProp("DeskDualMonitor"))
                Prop("DeskDualMonitor", new Vector3(3.6f, F1, 4.14f), new Vector3(1.6f, 0.76f, 0.7f), 180f, woodStairs, furn);
            else
            {
                Prop("ComputerDesk", new Vector3(3.6f, F1, 4.18f), new Vector3(1.8f, 0.76f, 0.6f), 180f, woodFurniture, furn);
                Block("Ethan_Monitor2", new Vector3(3.0f, F1 + 1.0f, 4.3f), new Vector3(0.5f, 0.32f, 0.04f), screenGlow, furn, collider: false);
            }
            Block("Ethan_Cans", new Vector3(4.32f, F1 + 0.825f, 4.3f), new Vector3(0.07f, 0.13f, 0.07f), tailLight, furn, collider: false);
            Block("Ethan_Cans2", new Vector3(4.25f, F1 + 0.825f, 3.88f), new Vector3(0.07f, 0.13f, 0.07f), paintBlue, furn, collider: false);
            Block("Ethan_Snacks", new Vector3(2.95f, F1 + 0.79f, 4.32f), new Vector3(0.18f, 0.06f, 0.12f), sidingYellow, furn, collider: false);
            Prop("GamingChair", new Vector3(3.6f, F1, 3.4f), new Vector3(0.6f, 1.2f, 0.6f), 0f, fabric, furn);
            Prop("Poster", new Vector3(1.8f, F1 + 1.4f, 4.48f), new Vector3(0.6f, 0.85f, 0.02f), 180f, paintBlue, furn, collider: false);
            Prop(HasProp("Poster2") ? "Poster2" : "Poster", new Vector3(1.52f, F1 + 1.3f, 1.9f), new Vector3(0.6f, 0.85f, 0.02f), 90f, sidingYellow, furn, collider: false);
            if (HasProp("Poster3")) Prop("Poster3", new Vector3(4.2f, F1 + 1.4f, 4.48f), new Vector3(0.6f, 0.85f, 0.02f), 180f, paintBlue, furn, collider: false);
            Block("Ethan_Books", new Vector3(5.1f, F1 + 0.04f, 2.9f), new Vector3(0.3f, 0.08f, 0.22f), paintBlue, furn, collider: false);

            // ---- Ebeveyn yatak odası (arkada, daha büyük ve sade).
            Prop("DoubleBed", new Vector3(-4.85f, F1, 8.5f), new Vector3(1.9f, 1.1f, 2.1f), 90f, fabricGray, furn);
            Prop("Nightstand", new Vector3(-5.7f, F1, 7.15f), new Vector3(0.45f, 0.6f, 0.45f), 90f, woodStairs, furn);
            Prop("Nightstand", new Vector3(-5.7f, F1, 9.85f), new Vector3(0.45f, 0.6f, 0.45f), 90f, woodStairs, furn);
            Block("Master_Lamp_A", new Vector3(-5.7f, F1 + 0.72f, 7.15f), new Vector3(0.2f, 0.25f, 0.2f), fabric, furn, collider: false);
            Block("Master_Lamp_B", new Vector3(-5.7f, F1 + 0.72f, 9.85f), new Vector3(0.2f, 0.25f, 0.2f), fabric, furn, collider: false);
            masterWardrobe = Prop("Wardrobe", new Vector3(-3.0f, F1, 6.42f), new Vector3(1.2f, 2f, 0.6f), 0f, woodStairs, furn);
            Prop("Dresser", new Vector3(-1.37f, F1, 9.2f), new Vector3(1.2f, 0.9f, 0.5f), -90f, woodStairs, furn);
            Prop("SmallTV", new Vector3(-1.42f, F1 + 0.9f, 9.2f), new Vector3(0.8f, 0.5f, 0.16f), -90f, metal, furn, collider: false);
            Prop("MakeupTable", new Vector3(-2.0f, F1, D - 0.33f), new Vector3(1.0f, 1.5f, 0.45f), 180f, white, furn);
            for (int i = 0; i < 3; i++)   // bebek Ethan dahil aile fotoğrafları
                Block("Master_Photo_" + i, new Vector3(-5.88f, F1 + 1.55f + (i % 2) * 0.12f, 8.0f + i * 0.45f), new Vector3(0.03f, 0.3f, 0.24f), woodFurniture, furn, collider: false);

            // ---- Banyo (garaj tarafında, dar): cam duşakabin, koyu dolaplı lavabo, aynalı dolap, klozet, havlu askısı, kirli sepeti.
            Prop("ShowerCabin", new Vector3(2.0f, F1, 5.15f), new Vector3(0.9f, 2f, 0.9f), 0f, glass, furn);
            Prop("BathVanity", new Vector3(3.7f, F1, 7.05f), new Vector3(0.75f, 0.86f, 0.48f), 180f, cabinetDark, furn);
            Prop("MirrorCabinet", new Vector3(3.7f, F1 + 1.2f, 7.3f), new Vector3(0.62f, 0.72f, 0.13f), 180f, glass, furn, collider: false);
            Block("Mirror_Light", new Vector3(3.7f, F1 + 2.0f, 7.25f), new Vector3(0.6f, 0.04f, 0.06f), windowLit, furn, collider: false);
            Prop("Toilet", new Vector3(5.5f, F1, 5.0f), new Vector3(0.42f, 0.8f, 0.68f), -90f, white, furn);
            Prop("TowelRail", new Vector3(3.3f, F1 + 1.0f, 4.7f), new Vector3(0.66f, 0.6f, 0.1f), 0f, metal, furn, collider: false);
            Prop("Hamper", new Vector3(2.6f, F1, 7.05f), new Vector3(0.5f, 0.6f, 0.5f), 0f, woodFurniture, furn);

            // ---- Misafir odası (katın sonunda, ebeveyn odasının karşısında): eski çift kişilik yatak, tozlu, kutular.
            Prop("OldBed", new Vector3(5.35f, F1, 9.6f), new Vector3(1f, 0.6f, 2f), 0f, fabric, furn);
            Prop("Nightstand", new Vector3(5.62f, F1, 8.25f), new Vector3(0.45f, 0.6f, 0.45f), -90f, woodFurniture, furn);
            Block("Guest_OldLamp", new Vector3(5.62f, F1 + 0.72f, 8.25f), new Vector3(0.18f, 0.25f, 0.18f), paperBag, furn, collider: false);
            guestWardrobe = Prop("Wardrobe", new Vector3(3.2f, F1, D - 0.4f), new Vector3(1.2f, 2f, 0.6f), 180f, woodFurniture, furn);
            Prop("Boxes", new Vector3(4.0f, F1, 7.85f), new Vector3(0.9f, 0.6f, 0.7f), 0f, concrete, furn);
            Prop("Boxes", new Vector3(2.0f, F1, D - 0.45f), new Vector3(0.9f, 0.6f, 0.7f), 90f, concrete, furn);

            // ---- Işıklar: Ethan'ın odasında monitörler ve masa lambası; koridorda iki lamba (biri titrer).
            MakePointLight("Light_Ethan", new Vector3(3.5f, F1 + 2.6f, 2.3f), new Color(1f, 0.85f, 0.65f), 1.0f, 6f, lights, false);
            MakePointLight("Light_Ethan_Screen", new Vector3(3.6f, F1 + 1.1f, 3.95f), new Color(0.5f, 0.65f, 1f), 0.8f, 3f, lights, true);
            MakePointLight("Light_Ethan_DeskLamp", new Vector3(4.3f, F1 + 1.15f, 4.1f), new Color(1f, 0.8f, 0.55f), 0.55f, 3f, lights, true);
            MakePointLight("Light_Hall_F1_A", new Vector3(0.7f, F1 + 2.6f, 3.2f), new Color(1f, 0.82f, 0.6f), 0.45f, 4.5f, lights, true);
            var flicker = MakePointLight("Light_Hall_F1_B", new Vector3(0.2f, F1 + 2.6f, 8.8f), new Color(1f, 0.82f, 0.6f), 0.5f, 4.5f, lights, true);
            flicker.gameObject.AddComponent<FlickerLight>();
            MakePointLight("Light_Master", new Vector3(-3.5f, F1 + 2.6f, 8.5f), new Color(1f, 0.85f, 0.65f), 0.8f, 6f, lights, false);
            MakePointLight("Light_Bath", new Vector3(3.7f, F1 + 2.4f, 6.4f), new Color(0.85f, 0.93f, 1f), 0.8f, 4.5f, lights, false);
            MakePointLight("Light_Guest", new Vector3(3.7f, F1 + 2.6f, 9.2f), new Color(1f, 0.85f, 0.65f), 0.7f, 5f, lights, false);
        }

        // ---------------------------------------------------------------- Garaj

        static void BuildGarage(Transform g, Transform lights)
        {
            // Tek araçlık garaj, evin sağında ve arkaya doğru (mutfağın yanında). Önünde uzun bir giriş yolu.
            Floor("Garage_Floor", 6.1f, 10f, GZ, D, 0f, concrete, g);
            ExteriorWall("Garage_Front", g, true, GZ, 6.1f, 10.1f, 0f, F1, -1f, sidingGray, concrete,
                new Opening(6.6f, 9.6f, 0f, 2.4f, false));
            ExteriorWall("Garage_Right", g, false, 10f, GZ, D, 0f, F1, 1f, sidingGray, concrete,
                WindowOp(6.0f, 7.5f, 1.2f, 2.0f));
            // Arka duvar: garaj kapısının yanında arka bahçeye açılan küçük kapı.
            ExteriorWall("Garage_Back", g, true, D, 6.1f, 10.1f, 0f, F1, 1f, sidingGray, concrete,
                DoorOp(8.5f));

            // Kapalı garaj kapısı.
            Block("GarageDoor_Panel", new Vector3(8.1f, 1.2f, GZ - 0.02f), new Vector3(3f, 2.4f, 0.06f), garageDoor, g);
            MakeDoor("GarageSideDoor", g, new Vector3(8.5f, 0f, D), true, 95f, doorWhite);

            // Düz çatı: banyo penceresinden çıkılan yer. Üst yüzey y = 3.15.
            // Evin duvarının dış yüzünden (x = 6.1) başlar; içeri taşarsa banyo duvarının dibinde titreyen doku olur.
            Block("Garage_Roof", new Vector3(8.15f, 3.075f, (GZ + D) * 0.5f), new Vector3(4.1f, 0.15f, D - GZ + 0.2f), asphalt, g);

            // Ailenin koyu renk sedanı, bisiklet, kutular, metal raflar, babanın tezgâhı.
            if (HasProp("Sedan")) Prop("Sedan", new Vector3(8.1f, 0f, 6.7f), new Vector3(1.8f, 1.5f, 4.78f), 0f, metal, g);
            else if (HasProp("FamilyCar")) Prop("FamilyCar", new Vector3(8.1f, 0f, 6.7f), new Vector3(1.8f, 1.5f, 4.4f), 0f, metal, g);
            else BuildCar("FamilyCar", g, new Vector3(8.1f, 0f, 6.7f), 0f, new Color(0.14f, 0.15f, 0.17f));
            Prop("Workbench", new Vector3(7.3f, 0f, D - 0.4f), new Vector3(2f, 1.25f, 0.6f), 180f, woodFurniture, g);
            Prop("MetalShelf", new Vector3(9.65f, 0f, 9.6f), new Vector3(1.2f, 1.9f, 0.48f), -90f, metal, g);
            Prop("MetalShelf", new Vector3(9.65f, 0f, 5.0f), new Vector3(1.2f, 1.9f, 0.48f), -90f, metal, g);
            Prop("Bicycle", new Vector3(6.45f, 0f, 5.6f), new Vector3(0.4f, 1f, 1.7f), 0f, metal, g);
            Prop("Boxes", new Vector3(9.55f, 0f, 7.4f), new Vector3(0.9f, 0.6f, 0.7f), -90f, concrete, g);
            // Mutfak kapısının yanında araba anahtarı askısı (senaryo: garaj sahnesi).
            Block("CarKeys_Hook", new Vector3(6.12f, 1.5f, 9.65f), new Vector3(0.02f, 0.06f, 0.2f), woodFurniture, g, collider: false);
            Block("CarKeys", new Vector3(6.14f, 1.44f, 9.6f), new Vector3(0.01f, 0.07f, 0.03f), keyBrass, g, collider: false);
            // Klima ünitesi: çatıdan arka bahçeye inerken basamak işi görür.
            Block("AC_Unit", new Vector3(7f, 0.6f, D + 0.6f), new Vector3(1f, 1.2f, 0.8f), metal, g);

            if (HasProp("CeilingBulb")) Prop("CeilingBulb", new Vector3(8.1f, 2.65f, 7.2f), new Vector3(0.1f, 0.3f, 0.1f), 0f, windowLit, g, collider: false);
            MakePointLight("Light_Garage", new Vector3(8.1f, 2.6f, 7.2f), new Color(1f, 0.85f, 0.6f), 0.6f, 6f, lights, false);
        }

        // ---------------------------------------------------------------- Bahçe

        static void BuildYard(Transform y, Transform lights)
        {
            Block("FrontPath", new Vector3(0f, -0.11f, -3.85f), new Vector3(1.2f, 0.2f, 4.5f), concrete, y);
            Block("Driveway", new Vector3(8.1f, -0.11f, (GZ - 6f) * 0.5f), new Vector3(4f, 0.2f, GZ + 6f), concrete, y);
            Block("Patio", new Vector3(0f, -0.11f, D + 1.5f), new Vector3(4f, 0.2f, 3f), concrete, y);

            // Arka bahçe çiti.
            Fence("Fence_Back", y, true, 20f, -10f, 14f);
            Fence("Fence_Left", y, false, -10f, 1f, 20f);
            Fence("Fence_Right", y, false, 14f, 7.5f, 20f);
            // Ön bahçe yanlarında çit (komşu bahçeyi ayırır).
            Block("Hedge_Left", new Vector3(-10f, 0.45f, -2.5f), new Vector3(0.7f, 1f, 7f), leaves, y);
            Block("Hedge_Right", new Vector3(14f, 0.45f, -2.5f), new Vector3(0.7f, 1f, 7f), leaves, y);

            // Bahçe eşyaları.
            if (HasProp("GardenShed")) Prop("GardenShed", new Vector3(-7.5f, 0f, 17.5f), new Vector3(3.1f, 2.42f, 2.8f), 180f, sidingGreen, y);
            else
            {
                Block("Shed", new Vector3(-7.5f, 1.1f, 17.5f), new Vector3(3f, 2.2f, 2.5f), sidingGreen, y);
                MeshObject("Shed_Roof", ProcMesh.GableRoof(3.4f, 2.9f, 0.8f), new Vector3(-7.5f, 2.2f, 17.5f), roofBrown, y, collider: false);
            }
            Prop("TrashCan", new Vector3(10.8f, 0f, 7.8f), new Vector3(0.6f, 1f, 0.6f), 0f, metal, y);
            Prop("TrashCan", new Vector3(11.5f, 0f, 7.8f), new Vector3(0.6f, 1f, 0.6f), 0f, metal, y);
            // Eski bahçe masası (verandanın arkasındaki taş zeminde).
            Prop("GardenTable", new Vector3(1.3f, 0f, D + 2f), new Vector3(1.6f, 0.76f, 0.9f), 0f, woodFurniture, y);
            Prop("GardenBench", new Vector3(1.3f, 0f, D + 1.3f), new Vector3(1.4f, 0.45f, 0.4f), 0f, woodFurniture, y);
            Prop("GardenBench", new Vector3(1.3f, 0f, D + 2.7f), new Vector3(1.4f, 0.45f, 0.4f), 180f, woodFurniture, y);
            if (HasProp("Mailbox")) Prop("Mailbox", new Vector3(1.6f, 0f, -5.6f), new Vector3(0.3f, 1.2f, 0.5f), 180f, metal, y);
            else
            {
                Block("Mailbox_Post", new Vector3(1.6f, 0.55f, -5.6f), new Vector3(0.1f, 1.1f, 0.1f), woodFurniture, y);
                Block("Mailbox", new Vector3(1.6f, 1.15f, -5.6f), new Vector3(0.25f, 0.25f, 0.5f), metal, y);
            }

            Tree(y, new Vector3(-5f, 0f, -3.5f), 1f);
            Tree(y, new Vector3(11.5f, 0f, -4f), 0.85f);
            Tree(y, new Vector3(-6f, 0f, 15f), 1.2f);
            Tree(y, new Vector3(9f, 0f, 17f), 1.1f);

            MakePointLight("Light_Porch", new Vector3(0f, 2.4f, -0.5f), new Color(1f, 0.8f, 0.5f), 1.6f, 6.5f, lights, true);
        }

        static void Fence(string name, Transform parent, bool alongX, float fixedCoord, float from, float to)
        {
            float length = to - from, mid = (from + to) * 0.5f;
            Vector3 pos = alongX ? new Vector3(mid, 0.9f, fixedCoord) : new Vector3(fixedCoord, 0.9f, mid);
            Vector3 size = alongX ? new Vector3(length, 1.8f, 0.08f) : new Vector3(0.08f, 1.8f, length);
            Block(name, pos, size, fence, parent);
        }

        // ---------------------------------------------------------------- Zemin, sokak

        static void BuildGround(Transform n)
        {
            // Çim (yol hariç), yol, kaldırımlar. Çim üst yüzeyi y = -0.05, kaldırım y = 0, yol y = -0.12.
            // Kuzey çimi dört parça: ortada bodrumun (x -6..-1, z 2..D) üstü boş kalır, yoksa bodrum merdiveni çimle kapanır.
            Block("Grass_North_Front", new Vector3(0f, -0.15f, -2.75f), new Vector3(160f, 0.2f, 9.5f), grass, n);
            Block("Grass_North_Back", new Vector3(0f, -0.15f, (D + 80f) * 0.5f), new Vector3(160f, 0.2f, 80f - D), grass, n);
            Block("Grass_North_West", new Vector3(-43f, -0.15f, (2f + D) * 0.5f), new Vector3(74f, 0.2f, D - 2f), grass, n);
            Block("Grass_North_East", new Vector3(39.5f, -0.15f, (2f + D) * 0.5f), new Vector3(81f, 0.2f, D - 2f), grass, n);
            Block("Grass_South", new Vector3(0f, -0.15f, -47f), new Vector3(160f, 0.2f, 66f), grass, n);
            Block("Road", new Vector3(0f, -0.2f, -10.75f), new Vector3(160f, 0.16f, 6.5f), road, n);
            Block("Sidewalk_Near", new Vector3(0f, -0.1f, -6.75f), new Vector3(160f, 0.2f, 1.5f), concrete, n);
            Block("Sidewalk_Far", new Vector3(0f, -0.1f, -14.75f), new Vector3(160f, 0.2f, 1.5f), concrete, n);
        }

        static void BuildStreetProps(Transform n, Transform lights)
        {
            StreetLamp(n, lights, new Vector3(-12f, 0f, -6.3f), true);
            StreetLamp(n, lights, new Vector3(5f, 0f, -6.3f), true);
            StreetLamp(n, lights, new Vector3(19f, 0f, -6.3f), true);
            StreetLamp(n, lights, new Vector3(-3f, 0f, -15.2f), false);
            StreetLamp(n, lights, new Vector3(13f, 0f, -15.2f), false);

            BuildCar("ParkedCar_1", n, new Vector3(-14f, -0.12f, -8.6f), 90f, new Color(0.45f, 0.12f, 0.1f));
            BuildCar("ParkedCar_2", n, new Vector3(17f, -0.12f, -12.9f), -90f, new Color(0.08f, 0.08f, 0.09f));

            // Sokak sonlarında yol çalışması bariyerleri (oyun alanının bittiğini gösterir).
            for (int i = 0; i < 4; i++)
            {
                Block("Barrier_W_" + i, new Vector3(-18.2f, 0.35f, -13.2f + i * 1.8f), new Vector3(0.5f, 0.9f, 1.6f), concrete, n);
                Block("Barrier_E_" + i, new Vector3(22.2f, 0.35f, -13.2f + i * 1.8f), new Vector3(0.5f, 0.9f, 1.6f), concrete, n);
            }

            // Uzak ağaçlar.
            var rnd = new System.Random(1977);
            for (int i = 0; i < 40; i++)
            {
                float x = (float)(rnd.NextDouble() * 140 - 70);
                float z = (float)(rnd.NextDouble() * 50 + 25) * (rnd.Next(2) == 0 ? 1f : -1f) - 5f;
                if (z < 0f && z > -40f) z -= 20f;
                Tree(n, new Vector3(x, 0f, z), 0.9f + (float)rnd.NextDouble() * 0.6f);
            }
        }

        static void StreetLamp(Transform parent, Transform lights, Vector3 basePos, bool armTowardNegZ)
        {
            float dir = armTowardNegZ ? -1f : 1f;
            Block("Lamp_Pole", basePos + new Vector3(0f, 2f, 0f), new Vector3(0.14f, 4f, 0.14f), metal, parent);
            Block("Lamp_Arm", basePos + new Vector3(0f, 3.95f, dir * 0.6f), new Vector3(0.1f, 0.1f, 1.2f), metal, parent, collider: false);
            Block("Lamp_Head", basePos + new Vector3(0f, 3.85f, dir * 1.15f), new Vector3(0.35f, 0.15f, 0.5f), windowLit, parent, collider: false);
            MakePointLight("Light_StreetLamp", basePos + new Vector3(0f, 3.6f, dir * 1.15f), new Color(1f, 0.62f, 0.3f), 2.5f, 11f, lights, true);
        }

        // ---------------------------------------------------------------- Komşular

        static void BuildNeighbors(Transform n)
        {
            // Yan komşular (sokağa bakar).
            NeighborHouse(n, "Neighbor_West", new Vector3(-22f, 0f, 0f), 0f, sidingYellow, roofBrown, 1);
            NeighborHouse(n, "Neighbor_East", new Vector3(25f, 0f, 0f), 0f, sidingBlue, roofDark, 2);
            NeighborHouse(n, "Neighbor_FarWest", new Vector3(-40f, 0f, 1f), 0f, sidingGreen, roofDark, 3);
            NeighborHouse(n, "Neighbor_FarEast", new Vector3(43f, 0f, 0.5f), 0f, sidingWhite, roofBrown, 4);
            // Karşı sıra (Miller evine bakar).
            NeighborHouse(n, "Across_West", new Vector3(-17f, 0f, -20f), 180f, sidingBlue, roofDark, 5);
            NeighborHouse(n, "Across_Middle", new Vector3(1f, 0f, -20.5f), 180f, sidingWhite, roofBrown, 6);
            NeighborHouse(n, "Across_East", new Vector3(19f, 0f, -20f), 180f, sidingGreen, roofDark, 7);
            NeighborHouse(n, "Across_FarWest", new Vector3(-35f, 0f, -20f), 180f, sidingYellow, roofBrown, 8);
            NeighborHouse(n, "Across_FarEast", new Vector3(37f, 0f, -20.5f), 180f, sidingBlue, roofBrown, 9);
        }

        /// <summary>İçine girilemeyen basit komşu evi. Yerel koordinatta ön cephe -z'ye bakar.</summary>
        static void NeighborHouse(Transform parent, string name, Vector3 position, float yaw, Material siding, Material roofMat, int seed)
        {
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            root.localPosition = position;
            root.localRotation = Quaternion.Euler(0f, yaw, 0f);
            var rnd = new System.Random(seed);

            Block("Body", new Vector3(0f, 2.95f, 4.5f), new Vector3(10f, 5.9f, 9f), siding, root);
            MeshObject("Roof", ProcMesh.GableRoof(10.8f, 10f, 2.2f), new Vector3(0f, 5.9f, 4.5f), roofMat, root, collider: false);
            Block("Garage", new Vector3(7f, 1.5f, 3.5f), new Vector3(4f, 3f, 7f), siding, root);
            Block("Garage_Roof", new Vector3(7f, 3.05f, 3.5f), new Vector3(4.3f, 0.1f, 7.3f), asphalt, root, collider: false);
            Block("Garage_Door", new Vector3(7f, 1.2f, -0.02f), new Vector3(3f, 2.4f, 0.05f), garageDoor, root, collider: false);
            Block("Door", new Vector3(-0.5f, 1.05f, -0.02f), new Vector3(0.95f, 2.05f, 0.05f), rnd.Next(2) == 0 ? doorRed : doorWhite, root, collider: false);
            Block("Porch", new Vector3(-0.5f, -0.1f, -0.8f), new Vector3(2.6f, 0.2f, 1.6f), concrete, root, collider: false);
            Block("Driveway", new Vector3(7f, -0.11f, -2.25f), new Vector3(3.6f, 0.2f, 4.5f), concrete, root, collider: false);

            // Ön cephe pencereleri: bazıları ışıklı.
            float[] xsDown = { -3.5f, 2.5f };
            float[] xsUp = { -3.5f, -0.5f, 2.5f };
            foreach (float x in xsDown) WindowQuad(root, new Vector3(x, 1.5f, -0.03f), new Vector2(1.5f, 1.2f), rnd.NextDouble() < 0.35);
            foreach (float x in xsUp) WindowQuad(root, new Vector3(x, 4.4f, -0.03f), new Vector2(1.2f, 1.1f), rnd.NextDouble() < 0.3);

            if (rnd.NextDouble() < 0.6) Tree(root, new Vector3(-4f, 0f, -3.5f), 0.9f + (float)rnd.NextDouble() * 0.4f);
        }

        static void WindowQuad(Transform parent, Vector3 pos, Vector2 size, bool lit)
        {
            Block(lit ? "Window_Lit" : "Window_Dark", pos, new Vector3(size.x, size.y, 0.04f), lit ? windowLit : glass, parent, collider: false);
            Block("Window_Sill", pos + new Vector3(0f, -size.y * 0.5f - 0.04f, -0.03f), new Vector3(size.x + 0.2f, 0.08f, 0.1f), white, parent, collider: false);
        }

        // ---------------------------------------------------------------- Sınırlar

        static void BuildBoundaries(Transform b)
        {
            // Oyuncunun gidebileceği alan: bahçe (x -10..14, z -6..20) + sokak şeridi (x -18..22, z -15.3..-6).
            InvisibleWall(b, "Street_Far", new Vector3(2f, 2f, -15.3f), new Vector3(40f, 4f, 0.2f));
            InvisibleWall(b, "Street_West", new Vector3(-18f, 2f, -10.65f), new Vector3(0.2f, 4f, 9.3f));
            InvisibleWall(b, "Street_East", new Vector3(22f, 2f, -10.65f), new Vector3(0.2f, 4f, 9.3f));
            InvisibleWall(b, "Lot_West_Front", new Vector3(-14f, 2f, -6f), new Vector3(8f, 4f, 0.2f));
            InvisibleWall(b, "Lot_East_Front", new Vector3(18f, 2f, -6f), new Vector3(8f, 4f, 0.2f));
            InvisibleWall(b, "Yard_West", new Vector3(-10f, 2f, 7f), new Vector3(0.2f, 4f, 26f));
            InvisibleWall(b, "Yard_East", new Vector3(14f, 2f, 7f), new Vector3(0.2f, 4f, 26f));
            InvisibleWall(b, "Yard_Back", new Vector3(2f, 2f, 20f), new Vector3(24f, 4f, 0.2f));
        }

        static void InvisibleWall(Transform parent, string name, Vector3 center, Vector3 size)
        {
            var go = new GameObject("Invisible_" + name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            var box = go.AddComponent<BoxCollider>();
            box.size = size;
            go.isStatic = true;
        }

        // ---------------------------------------------------------------- Parçalar

        static Transform BuildCar(string name, Transform parent, Vector3 position, float yaw, Color paintColor)
        {
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            root.localPosition = position;
            root.localRotation = Quaternion.Euler(0f, yaw, 0f);

            Material body = Mat("CarPaint_" + ColorUtility.ToHtmlStringRGB(paintColor), "metal", new Vector2(1f, 1f),
                tint: paintColor * 2.2f, smoothness: 0.6f);
            Block("Body", new Vector3(0f, 0.6f, 0f), new Vector3(1.8f, 0.7f, 4.4f), body, root);
            Block("Cabin", new Vector3(0f, 1.2f, 0.2f), new Vector3(1.6f, 0.55f, 2.2f), glass, root);
            Block("Roof", new Vector3(0f, 1.5f, 0.2f), new Vector3(1.62f, 0.06f, 2f), body, root, collider: false);
            foreach (var w in new[] { new Vector3(-0.85f, 0.33f, 1.35f), new Vector3(0.85f, 0.33f, 1.35f), new Vector3(-0.85f, 0.33f, -1.35f), new Vector3(0.85f, 0.33f, -1.35f) })
            {
                var wheel = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                wheel.name = "Wheel";
                Object.DestroyImmediate(wheel.GetComponent<Collider>());
                wheel.transform.SetParent(root, false);
                wheel.transform.localPosition = w;
                wheel.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                wheel.transform.localScale = new Vector3(0.66f, 0.12f, 0.66f);
                wheel.GetComponent<Renderer>().sharedMaterial = metal;
            }
            return root;
        }

        static void Tree(Transform parent, Vector3 position, float scale)
        {
            var root = new GameObject("Tree").transform;
            root.SetParent(parent, false);
            root.localPosition = position;
            root.localScale = Vector3.one * scale;

            var trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            trunk.name = "Trunk";
            trunk.transform.SetParent(root, false);
            trunk.transform.localPosition = new Vector3(0f, 1.5f, 0f);
            trunk.transform.localScale = new Vector3(0.35f, 1.5f, 0.35f);
            trunk.GetComponent<Renderer>().sharedMaterial = bark;
            trunk.isStatic = true;

            MeshObject("Leaves_Low", ProcMesh.Cone(2.2f, 3.2f), new Vector3(0f, 2.2f, 0f), leaves, root, collider: false);
            MeshObject("Leaves_High", ProcMesh.Cone(1.6f, 2.8f), new Vector3(0f, 3.9f, 0f), leaves, root, collider: false);
        }

        static GameObject MakeDoor(string name, Transform parent, Vector3 hinge, bool alongX, float openAngle, Material material,
            bool locked = false, float width = DoorW)
        {
            var hingeObject = new GameObject(name);
            hingeObject.transform.SetParent(parent, false);
            hingeObject.transform.localPosition = hinge;
            // Duvar Z ekseni boyuncaysa kapı paneli +z yönüne uzansın.
            hingeObject.transform.localRotation = Quaternion.Euler(0f, alongX ? 0f : -90f, 0f);

            var door = hingeObject.AddComponent<TheLastDelivery.Door>();
            door.openAngle = openAngle;
            door.locked = locked;

            var audio = hingeObject.AddComponent<AudioSource>();
            audio.playOnAwake = false;
            audio.spatialBlend = 1f;

            // Kapı kanadı boşluğu neredeyse tamamen doldurur (eskiden kenarlarda 2 cm, üstte 5 cm açık kalıyor, dışarısı görünüyordu).
            float panelHeight = DoorH - 0.012f;
            Block(name + "_Panel", new Vector3(width * 0.5f, panelHeight * 0.5f + 0.004f, 0f), new Vector3(width - 0.012f, panelHeight, 0.05f),
                material, hingeObject.transform, isStatic: false);

            // Kasa: duvarın iki yüzünde, boşluğun kenarlarını 1,5 cm örten pervazlar (dönmez, kapı kanadıyla birlikte hareket etmez).
            var frame = new GameObject(name + "_Frame").transform;
            frame.SetParent(parent, false);
            frame.localPosition = hinge;
            frame.localRotation = hingeObject.transform.localRotation;
            var trim = doorFrameMat != null ? doorFrameMat : material;
            foreach (float zs in new[] { -1f, 1f })
            {
                float z = zs * (T * 0.5f + 0.012f);
                Block(name + "_CasingL", new Vector3(-0.03f, (DoorH + 0.07f) * 0.5f, z), new Vector3(0.09f, DoorH + 0.07f, 0.025f), trim, frame, false, false);
                Block(name + "_CasingR", new Vector3(width + 0.03f, (DoorH + 0.07f) * 0.5f, z), new Vector3(0.09f, DoorH + 0.07f, 0.025f), trim, frame, false, false);
                Block(name + "_CasingTop", new Vector3(width * 0.5f, DoorH + 0.03f, z), new Vector3(width + 0.15f, 0.09f, 0.025f), trim, frame, false, false);
            }
            // Eşik: kapının altındaki ince çizgi de kapanır.
            Block(name + "_Threshold", new Vector3(width * 0.5f, 0.006f, 0f), new Vector3(width, 0.012f, T), trim, frame, false, false);
            // Kapı kolları (iki tarafta).
            foreach (float zs in new[] { -1f, 1f })
            {
                Block(name + "_HandleBase", new Vector3(width - 0.1f, 0.98f, zs * 0.03f), new Vector3(0.05f, 0.1f, 0.012f), metal, hingeObject.transform, false, false);
                Block(name + "_Handle", new Vector3(width - 0.16f, 0.98f, zs * 0.055f), new Vector3(0.12f, 0.022f, 0.022f), metal, hingeObject.transform, false, false);
            }
            return hingeObject;
        }

        static void Floor(string name, float x0, float x1, float z0, float z1, float topY, Material material, Transform parent)
        {
            Block(name, new Vector3((x0 + x1) * 0.5f, topY - 0.075f, (z0 + z1) * 0.5f), new Vector3(x1 - x0, 0.15f, z1 - z0), material, parent);
        }

        // ---------------------------------------------------------------- Eşya modelleri

        static string PropFolder => Root + "/Art/Props";
        static readonly SortedSet<string> missingTextures = new SortedSet<string>();
        static readonly SortedSet<string> foundProps = new SortedSet<string>();
        static readonly SortedSet<string> missingProps = new SortedSet<string>();

        static bool HasProp(string name) => LoadProp(name) != null;

        /// <summary>Art/Props/&lt;name&gt;.fbx; orada yoksa projede aynı adlı modeli arar.</summary>
        static GameObject LoadProp(string name)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(PropFolder + "/" + name + ".fbx");
            if (model != null) return model;
            foreach (string guid in AssetDatabase.FindAssets(name + " t:Model"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (System.IO.Path.GetFileNameWithoutExtension(path) == name)
                {
                    model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    if (model != null) return model;
                }
            }
            return null;
        }

        /// <summary>
        /// Eşya yerleştirir: Art/Props/&lt;name&gt;.fbx varsa o model, yoksa aynı ölçüde kutu yer tutucu.
        /// floorCenter: eşyanın alt-orta noktası. size: modelin kendi ölçüsü (genişlik, yükseklik, derinlik; ön yüz +Z).
        /// yaw: eşyanın ön yüzünün döndürülmesi (derece).
        /// </summary>
        static GameObject Prop(string name, Vector3 floorCenter, Vector3 size, float yaw, Material placeholder, Transform parent, bool collider = true)
        {
            var model = LoadProp(name);
            if (model != null) foundProps.Add(name); else missingProps.Add(name);
            if (model != null)
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
                instance.name = name;
                instance.transform.SetParent(parent, false);
                instance.transform.localPosition = floorCenter;
                instance.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
                if (collider)
                {
                    // Çarpışma kutusu modelin gerçek boyutundan hesaplanır.
                    var box = instance.AddComponent<BoxCollider>();
                    // Kutu, modelin kendi (yerel) ölçüsünden hesaplanır. Böylece 120 derece gibi eğik duran eşyaların
                    // (koltuk, veranda sandalyeleri) çarpışma kutusu şişmez ve geçişleri kapatmaz.
                    var filters = instance.GetComponentsInChildren<MeshFilter>();
                    bool any = false;
                    Bounds b = new Bounds();
                    foreach (var mf in filters)
                    {
                        if (mf.sharedMesh == null) continue;
                        Bounds mb = mf.sharedMesh.bounds;
                        for (int c = 0; c < 8; c++)
                        {
                            Vector3 corner = mb.center + Vector3.Scale(mb.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1));
                            Vector3 local = instance.transform.InverseTransformPoint(mf.transform.TransformPoint(corner));
                            if (!any) { b = new Bounds(local, Vector3.zero); any = true; }
                            else b.Encapsulate(local);
                        }
                    }
                    if (any)
                    {
                        box.center = b.center;
                        box.size = b.size;
                    }
                    else
                    {
                        box.center = new Vector3(0f, size.y * 0.5f, 0f);
                        box.size = size;
                    }
                }
                foreach (var t in instance.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = true;
                FixPropMaterials(instance);
                return instance;
            }

            // Yer tutucu kutu: 90/270 derece dönükse genişlik ve derinlik yer değiştirir.
            float y = Mathf.Repeat(yaw, 180f);
            bool sideways = y > 45f && y < 135f;
            Vector3 boxSize = sideways ? new Vector3(size.z, size.y, size.x) : size;
            return Block(name, floorCenter + Vector3.up * (size.y * 0.5f), boxSize, placeholder, parent, collider: collider);
        }

        static readonly Dictionary<string, Material> propMaterials = new Dictionary<string, Material>();
        static readonly Dictionary<string, Material> createdMaterials = new Dictionary<string, Material>();

        /// <summary>
        /// Eşya modellerinin malzemeleri "doku@RRGGBB" adıyla gelir (örn. "tex_painted@26262a" = koyu gri boya).
        /// İçe aktarma ayarı bir sebeple çalışmamışsa modeller bembeyaz görünür; bu yüzden kurulumda her malzeme
        /// adından doğru renk ve dokuyla kalıcı bir malzeme üretilip sahnedeki eşyaya takılır.
        /// </summary>
        static void FixPropMaterials(GameObject instance)
        {
            foreach (var renderer in instance.GetComponentsInChildren<Renderer>(true))
            {
                var mats = renderer.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null) continue;
                    var fixedMat = PropMaterial(mats[i].name);
                    if (fixedMat != null) { mats[i] = fixedMat; changed = true; }
                }
                if (changed) renderer.sharedMaterials = mats;
            }
        }

        static Material PropMaterial(string materialName)
        {
            string key = materialName.Replace(" (Instance)", "").Trim();
            if (propMaterials.TryGetValue(key, out var cached)) return cached;

            string tex = key, hex = null;
            int at = key.IndexOf('@');
            if (at >= 0) { tex = key.Substring(0, at); hex = key.Substring(at + 1); }
            bool hasTexture = tex != "plain" && FindPropTexture(tex) != null;
            if (at < 0 && !hasTexture) { propMaterials[key] = null; return null; } // tanımadığımız malzeme: dokunma

            Color color = Color.white;
            if (hex != null && hex.Length >= 6) ColorUtility.TryParseHtmlString("#" + hex.Substring(0, 6), out color);
            string safe = System.Text.RegularExpressions.Regex.Replace(key, "[^A-Za-z0-9_]", "_");
            bool screen = tex.StartsWith("screen_");
            Material m = Mat("Prop_" + safe, hasTexture ? tex : null, Vector2.one, tint: color, unlit: screen && tex.Contains("monitor"), smoothness: 0.05f);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            propMaterials[key] = m;
            return m;
        }

        static Texture2D FindPropTexture(string name)
        {
            foreach (string folder in new[] { PropFolder + "/Textures", TextureFolder })
            {
                var t = AssetDatabase.LoadAssetAtPath<Texture2D>(folder + "/" + name + ".png");
                if (t != null) return t;
            }
            foreach (string guid in AssetDatabase.FindAssets(name + " t:Texture2D"))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                if (System.IO.Path.GetFileNameWithoutExtension(p) == name) return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
            }
            return null;
        }

        /// <summary>Dosyalar diskte var mı, yoksa Unity mi göremiyor? Mert'e ne yapacağını söyler.</summary>
        static string DiskReport(string folder, string pattern)
        {
            string full = System.IO.Path.Combine(System.IO.Directory.GetCurrentDirectory(), folder);
            if (!System.IO.Directory.Exists(full))
                return "Klasör diskte yok: " + folder + ". TheLastDelivery klasörünü tam olarak kopyaladığından emin ol.";
            int count = System.IO.Directory.GetFiles(full, pattern).Length;
            if (count == 0) return "Klasör var ama içinde " + pattern + " dosyası yok: " + folder;
            return "Diskte " + folder + " içinde " + count + " dosya var ama Unity onları içe aktaramamış. " +
                   "Project penceresinde bu klasöre sağ tıklayıp Reimport de, bitince menüyü tekrar çalıştır. Console'da kırmızı hata varsa onu gönder.";
        }

        static Transform Marker(string name, Transform parent, Vector3 position, float yaw)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            return go.transform;
        }

        static Transform Group(string name, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        static GameObject Block(string name, Vector3 center, Vector3 size, Material material, Transform parent,
            bool isStatic = true, bool collider = true)
        {
            var go = MeshObject(name, ProcMesh.Box(size), center, material, parent, collider);
            go.isStatic = isStatic;
            return go;
        }

        static GameObject MeshObject(string name, Mesh mesh, Vector3 position, Material material, Transform parent, bool collider)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            if (collider) go.AddComponent<BoxCollider>();
            go.isStatic = true;
            return go;
        }

        static void MakeDirectional(string name, Color color, float intensity, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            var light = go.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = color;
            light.intensity = intensity;
            light.shadows = LightShadows.Soft;
        }

        static Light MakePointLight(string name, Vector3 position, Color color, float intensity, float range, Transform parent, bool on)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            light.shadows = LightShadows.None;
            light.enabled = on;
            return light;
        }

        static void SetupAtmosphere()
        {
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.06f, 0.07f, 0.1f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = FogColor;
            RenderSettings.fogStartDistance = 6f;
            RenderSettings.fogEndDistance = 55f;
            // Yansımalar: gökyüzü olmadığında Unity parlak yüzeylere varsayılan GÜNDÜZ gökyüzünü (mavi gök, gri zemin) yansıtır.
            // Cam, ayna ve parlak eşyalar gece sahnesinde gündüz gibi görünmesin diye yansıma kaynağı boş (siyah) yapılır.
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = null;
            RenderSettings.reflectionIntensity = 0.15f;
        }

        // ---------------------------------------------------------------- Oyuncu

        static GameObject BuildPlayer(Vector3 position, float yaw)
        {
            var player = new GameObject("Player (Ethan)");
            player.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));

            var controller = player.AddComponent<CharacterController>();
            controller.height = 1.7f;
            controller.radius = 0.3f;
            controller.center = new Vector3(0f, 0.85f, 0f);
            controller.stepOffset = 0.3f;

            var cameraObject = new GameObject("PlayerCamera");
            cameraObject.tag = "MainCamera";
            cameraObject.transform.SetParent(player.transform, false);
            cameraObject.transform.localPosition = new Vector3(0f, 1.6f, 0f);

            var cam = cameraObject.AddComponent<Camera>();
            cam.fieldOfView = 62f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 90f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = FogColor;
            cameraObject.AddComponent<AudioListener>();

            var display = cameraObject.AddComponent<PS2Display>();
            display.screenShader = Shader.Find("TheLastDelivery/PS2Screen");

            var fpc = player.AddComponent<FirstPersonController>();
            fpc.cameraPivot = cameraObject.transform;

            var interactor = player.AddComponent<Interactor>();
            interactor.cam = cam;

            var flashlightObject = new GameObject("Flashlight");
            flashlightObject.transform.SetParent(cameraObject.transform, false);
            flashlightObject.transform.localPosition = new Vector3(0.2f, -0.15f, 0.1f);
            var spot = flashlightObject.AddComponent<Light>();
            spot.type = LightType.Spot;
            spot.range = 14f;
            spot.spotAngle = 55f;
            spot.intensity = 2.5f;
            spot.color = new Color(1f, 0.93f, 0.78f);
            spot.shadows = LightShadows.Hard;
            flashlightObject.AddComponent<AudioSource>().playOnAwake = false;
            flashlightObject.AddComponent<Flashlight>();
            return player;
        }

        // ---------------------------------------------------------------- Kapı deliği, zil, sistemler

        static void BuildFrontDoorExtras(Transform parent, Transform doorHinge)
        {
            // Kapı deliği: kapının iç yüzünde göz hizasında. Bakış noktası kapının dış yüzünde, sokağa bakar.
            var peepholeObject = new GameObject("Peephole");
            peepholeObject.transform.SetParent(doorHinge, false);
            peepholeObject.transform.localPosition = new Vector3(0.45f, 1.6f, 0.05f);
            var peepholeTrigger = peepholeObject.AddComponent<BoxCollider>();
            peepholeTrigger.isTrigger = true;
            peepholeTrigger.size = new Vector3(0.3f, 0.3f, 0.06f);
            var peephole = peepholeObject.AddComponent<Peephole>();
            peephole.viewPoint = Marker("Peephole_View", doorHinge, new Vector3(0.45f, 1.6f, -0.08f), 180f);
            Block("Peephole_Ring", new Vector3(0.45f, 1.6f, 0.03f), new Vector3(0.04f, 0.04f, 0.01f), metal, doorHinge, isStatic: false, collider: false);

            // Zil düğmesi kapının sağında, dışarıda. Ses holdeki hoparlörden gelir.
            var bell = Block("Doorbell_Button", new Vector3(0.75f, 1.25f, -0.12f), new Vector3(0.08f, 0.12f, 0.04f), windowLit, parent, collider: true);
            frontDoorbell = bell.AddComponent<Doorbell>();
            var speakerObject = new GameObject("Doorbell_Speaker");
            speakerObject.transform.SetParent(parent, false);
            speakerObject.transform.localPosition = new Vector3(0f, 2.5f, 2.5f);
            var speaker = speakerObject.AddComponent<AudioSource>();
            speaker.playOnAwake = false;
            speaker.spatialBlend = 0.4f;
            speaker.maxDistance = 40f;
            frontDoorbell.speaker = speaker;

            // Teslimat poşetinin bırakılacağı yer: veranda.
            deliveryDropPoint = Marker("Delivery_DropPoint", parent, new Vector3(0.6f, 0f, -1.1f), 0f);
        }

        static void BuildSystems(GameObject player)
        {
            var systems = new GameObject("Systems");
            var cam = player.GetComponentInChildren<Camera>();
            var controller = player.GetComponent<FirstPersonController>();

            var phone = systems.AddComponent<PhoneSystem>();
            var phoneAudio = systems.AddComponent<AudioSource>();
            phoneAudio.playOnAwake = false;
            phoneAudio.spatialBlend = 0f;
            phone.audioSource = phoneAudio;

            var phoneUI = systems.AddComponent<PhoneUI>();
            phoneUI.targetCamera = cam;
            phoneUI.player = controller;

            var hud = systems.AddComponent<StoryHUD>();
            hud.targetCamera = cam;

            var delivery = systems.AddComponent<DeliveryManager>();
            delivery.doorbell = frontDoorbell;
            delivery.frontDoor = frontDoorRef;
            delivery.dropPoint = deliveryDropPoint;
            delivery.bagMaterial = paperBag;
            delivery.daniel = danielNpc;
            delivery.car = deliveryCar;
            delivery.hud = hud;
            delivery.pathToDoor = courierPath;
            delivery.porchYaw = 0f;

            var night = systems.AddComponent<NightDirector>();
            night.player = controller;
            night.delivery = delivery;
            night.hud = hud;
            night.tvLight = tvLight;

            systems.AddComponent<AudioDirector>();
        }

        // ---------------------------------------------------------------- Ev işleri

        static void BuildChores(Transform parent)
        {
            // İşlerin eşyaları: iş beklerken görünenler (pending), yapılırken oynayanlar (doing), bitince kalanlar (done).
            Material trashBag = Mat("Trash_Bag", "fabric", new Vector2(0.5f, 0.5f), tint: new Color(0.12f, 0.12f, 0.13f), smoothness: 0.5f);
            Material paperWhite = Mat("Paper_White", null, Vector2.one, tint: new Color(0.93f, 0.92f, 0.88f));
            Material pencil = Mat("Pencil_Yellow", null, Vector2.one, tint: new Color(0.95f, 0.75f, 0.15f));
            Material food = Mat("Food", "fabric", new Vector2(0.3f, 0.3f), tint: new Color(1.1f, 0.62f, 0.3f));

            // ---- Annenin notu: buzdolabında, mıknatısla. Yaklaşınca okunur, E ile tam hali açılır.
            var noteGo = new GameObject("FridgeNote_Paper");
            noteGo.transform.SetParent(parent, false);
            noteGo.transform.localPosition = new Vector3(5.095f, 1.4f, 6.85f);
            noteGo.transform.localRotation = Quaternion.Euler(0f, 90f, 0f); // ön yüzü mutfağa (-X) bakar
            noteGo.AddComponent<PaperNote>().text =
                "Ethan,\nNight shift again, sorry!\n\n- Homework\n- Dishwasher\n- Trash out\n\nTHEN order dinner.\nDad's card is on the app.\n\nLove you!  - Mom";
            var readNote = new Chore.Task
            {
                objectiveId = "note", prompt = "Read Mom's note", minutes = 0f, seconds = 0f,
                view = View("View_FridgeNote", parent, new Vector3(4.45f, 1.5f, 6.85f), new Vector3(5.1f, 1.38f, 6.85f)),
                noteText = "Ethan,\n\nNight shift again, sorry!\n\n- Finish your homework\n- Dishes in the dishwasher\n- Take the trash out\n\nTHEN order something for dinner,\nDad's card is on the app.\n\nLove you!\nMom"
            };
            ChoreSpot("FridgeNote", parent, new Vector3(5.45f, 0.95f, 7f), new Vector3(1f, 2f, 1f), readNote);

            // ---- Ödev (Ethan'ın masası): kamera masaya eğilir, kalem defterde yazar.
            var homework = Task("homework", "Do homework", "Doing homework...", 45f, 5f);
            homework.view = View("View_Homework", parent, new Vector3(3.3f, F1 + 1.12f, 3.56f), new Vector3(3.25f, F1 + 0.77f, 3.95f));
            homework.showBeforeListed = true;
            homework.pendingObjects = new[] { Block("Homework_Textbooks", new Vector3(4.0f, F1 + 0.795f, 3.9f), new Vector3(0.26f, 0.07f, 0.2f), paintBlue, parent, false, false) };
            var notebook = Block("Homework_Notebook", new Vector3(3.25f, F1 + 0.765f, 3.93f), new Vector3(0.34f, 0.008f, 0.24f), paperWhite, parent, false, false);
            var pen = Block("Homework_Pencil", new Vector3(3.25f, F1 + 0.782f, 3.9f), new Vector3(0.008f, 0.008f, 0.15f), pencil, parent, false, false);
            pen.transform.localRotation = Quaternion.Euler(0f, 25f, 0f);
            pen.AddComponent<ActivityMotion>().mode = ActivityMotion.Mode.Scribble;
            pen.GetComponent<ActivityMotion>().amount = 0.11f;
            homework.doingObjects = new[] { notebook, pen };
            homework.doneObjects = new[] { Block("Homework_Done", new Vector3(4.0f, F1 + 0.84f, 3.9f), new Vector3(0.24f, 0.016f, 0.18f), paperWhite, parent, false, false) };

            var games = Task("games", "Play your game", "Playing...", 25f, 6f);
            games.view = View("View_Games", parent, new Vector3(3.6f, F1 + 1.12f, 3.58f), new Vector3(3.6f, F1 + 1.05f, 4.33f));
            var gameGlow = MakePointLight("Games_ScreenGlow", new Vector3(3.6f, F1 + 1.05f, 3.95f), new Color(0.45f, 0.6f, 1f), 1.4f, 2.5f, parent, true);
            gameGlow.gameObject.AddComponent<ActivityMotion>().mode = ActivityMotion.Mode.Flicker;
            games.doingObjects = new[] { gameGlow.gameObject };
            ChoreSpot("Desk", parent, new Vector3(3.6f, F1 + 0.6f, 4.15f), new Vector3(2f, 1.3f, 0.8f), homework, games);

            // ---- Bulaşık: tezgâhta kirli tabaklar; makinenin kapağı açılır, tabaklar yerleşir.
            var dishes = Task("dishes", "Load the dishwasher", "Loading the dishwasher...", 10f, 4.5f);
            dishes.view = View("View_Dishes", parent, new Vector3(3.5f, 1.58f, 9.95f), new Vector3(3.45f, 0.85f, 10.5f));
            dishes.showBeforeListed = true;
            dishes.pendingObjects = new[]
            {
                Block("Dirty_Plates", new Vector3(3.6f, 0.96f, 10.55f), new Vector3(0.26f, 0.08f, 0.26f), white, parent, false, false),
                Block("Dirty_Cups", new Vector3(4.15f, 0.99f, 10.5f), new Vector3(0.09f, 0.11f, 0.09f), paintBlue, parent, false, false),
                Block("Dirty_Pot", new Vector3(2.3f, 1.02f, 10.55f), new Vector3(0.26f, 0.16f, 0.26f), metal, parent, false, false),
            };
            var plate = Block("Dish_Moving", new Vector3(3.0f, 0.45f, 10.1f), new Vector3(0.24f, 0.02f, 0.24f), white, parent, false, false);
            var mover = plate.AddComponent<ActivityMotion>();
            mover.mode = ActivityMotion.Mode.Bob;
            mover.amount = 0.45f;
            mover.speed = 1.3f;
            dishes.doingObjects = new[]
            {
                Block("Dishwasher_DoorOpen", new Vector3(3.0f, 0.12f, 10.03f), new Vector3(0.58f, 0.04f, 0.5f), metal, parent, false, false),
                plate
            };
            ChoreSpot("Dishwasher", parent, new Vector3(3.3f, 0.6f, 10.5f), new Vector3(2.6f, 1.3f, 0.9f), dishes);

            // ---- Çöp: mutfaktaki dolu poşeti al (elinde görünür), dışarıdaki kovaya at.
            var takeBag = Task("trash", "Take the trash bag", "(You grab the trash bag.)", 0f, 0f);
            takeBag.setsFlag = "trashbag";
            takeBag.completesObjective = false;
            takeBag.showBeforeListed = true;
            takeBag.pendingObjects = new[] { Block("Trash_Full", new Vector3(5.65f, 0.8f, 7.95f), new Vector3(0.34f, 0.22f, 0.34f), trashBag, parent, false, false) };
            ChoreSpot("KitchenTrash", parent, new Vector3(5.65f, 0.4f, 7.95f), new Vector3(0.6f, 0.9f, 0.6f), takeBag);

            var throwBag = Task("trash", "Throw away the trash", "Taking out the trash...", 5f, 2f);
            throwBag.requiredFlag = "trashbag";
            throwBag.view = View("View_Trash", parent, new Vector3(11.35f, 1.6f, 7.15f), new Vector3(11.45f, 0.9f, 7.8f));
            var held = Block("Trash_Held", new Vector3(5.65f, 1.2f, 7.95f), new Vector3(0.3f, 0.42f, 0.3f), trashBag, parent, false, false);
            held.AddComponent<HeldItem>();
            throwBag.pendingObjects = new[] { held };
            var falling = Block("Trash_Falling", new Vector3(11.5f, 1.45f, 7.8f), new Vector3(0.3f, 0.42f, 0.3f), trashBag, parent, false, false);
            var drop = falling.AddComponent<ActivityMotion>();
            drop.mode = ActivityMotion.Mode.Drop;
            drop.amount = 0.55f;
            drop.speed = 1.4f;
            throwBag.doingObjects = new[] { falling };
            ChoreSpot("OutdoorTrash", parent, new Vector3(11.15f, 0.55f, 7.8f), new Vector3(1.8f, 1.2f, 1f), throwBag);

            // ---- Yemek: masada tabak; kamera sandalyeye oturur, çatal iner kalkar.
            var eat = Task("eat", "Eat dinner", "Eating...", 20f, 5f);
            eat.view = View("View_Eat", parent, new Vector3(3.7f, 1.15f, 1.76f), new Vector3(3.7f, 0.78f, 2.14f));
            var dinner = new GameObject("Dinner_Full");
            dinner.transform.SetParent(parent, false);
            Block("Plate", new Vector3(3.7f, 0.775f, 2.12f), new Vector3(0.27f, 0.015f, 0.27f), white, dinner.transform, false, false);
            Block("Food", new Vector3(3.7f, 0.81f, 2.12f), new Vector3(0.15f, 0.05f, 0.17f), food, dinner.transform, false, false);
            Block("TakeoutBag", new Vector3(4.15f, 0.88f, 2.45f), new Vector3(0.14f, 0.22f, 0.22f), paperBag, dinner.transform, false, false);
            eat.pendingObjects = new[] { dinner };
            var fork = Block("Fork", new Vector3(3.62f, 0.83f, 2.04f), new Vector3(0.012f, 0.012f, 0.13f), metal, parent, false, false);
            fork.transform.localRotation = Quaternion.Euler(-25f, -20f, 0f);
            var forkMove = fork.AddComponent<ActivityMotion>();
            forkMove.amount = 0.14f;
            forkMove.speed = 1.6f;
            eat.doingObjects = new[] { fork };
            var leftovers = new GameObject("Dinner_Done");
            leftovers.transform.SetParent(parent, false);
            Block("Plate", new Vector3(3.7f, 0.775f, 2.12f), new Vector3(0.27f, 0.015f, 0.27f), white, leftovers.transform, false, false);
            Block("CrumpledBag", new Vector3(4.15f, 0.82f, 2.45f), new Vector3(0.12f, 0.1f, 0.16f), paperBag, leftovers.transform, false, false);
            eat.doneObjects = new[] { leftovers };
            ChoreSpot("DiningTable", parent, new Vector3(3.7f, 0.5f, 2.4f), new Vector3(2.4f, 1.2f, 1.6f), eat);

            // ---- TV: kanepeye oturur, ekranın mavi ışığı titrer.
            var tv = Task("tv", "Watch TV", "Watching TV...", 40f, 6f);
            tv.view = View("View_TV", parent, new Vector3(-2.75f, 1.15f, 3.0f), new Vector3(-5.65f, 0.95f, 3.0f));
            var screen = Block("TV_On", new Vector3(-5.672f, 0.96f, 3.0f), new Vector3(0.01f, 0.6f, 1.06f), screenGlow, parent, false, false);
            var flicker = MakePointLight("TV_Flicker", new Vector3(-5.1f, 1.0f, 3.0f), new Color(0.5f, 0.65f, 1f), 1.3f, 5f, parent, true);
            flicker.gameObject.AddComponent<ActivityMotion>().mode = ActivityMotion.Mode.Flicker;
            tv.doingObjects = new[] { screen, flicker.gameObject };
            tv.doneObjects = new[] { screen };
            ChoreSpot("TV", parent, new Vector3(-5.5f, 0.85f, 3.0f), new Vector3(0.8f, 1.6f, 1.9f), tv);

            // ---- Çamaşır (2. gece): bodrumda ipte asılı kurumuş çamaşırlar toplanır, eski katlanır masada katlanır.
            var laundry = Task("laundry", "Take down the laundry", "Folding the laundry...", 10f, 5f);
            // Duvardaki iki kanca arasında gerili çamaşır ipi (her zaman görünür).
            Block("ClothesLine", new Vector3(-4.2f, BF + 1.85f, 5.3f), new Vector3(2.6f, 0.008f, 0.008f), keyholeBlack, parent, false, false);
            Block("ClothesLine_PostL", new Vector3(-5.5f, BF + 0.93f, 5.3f), new Vector3(0.05f, 1.86f, 0.05f), metal, parent, collider: false);
            Block("ClothesLine_PostR", new Vector3(-2.9f, BF + 0.93f, 5.3f), new Vector3(0.05f, 1.86f, 0.05f), metal, parent, collider: false);
            // İpte asılı çamaşırlar: iş bekliyorken görünür.
            var hanging = new GameObject("Laundry_Hanging");
            hanging.transform.SetParent(parent, false);
            Material[] clothMats = { fabricBlue, white, fabricGray, fabricBlue, white };
            for (int k = 0; k < 5; k++)
            {
                float hx = -5.15f + k * 0.5f, hh = 0.45f + (k % 2) * 0.2f;
                Block("Hanging_" + k, new Vector3(hx, BF + 1.85f - hh * 0.5f, 5.3f), new Vector3(0.38f, hh, 0.01f), clothMats[k], hanging.transform, false, false);
            }
            laundry.pendingObjects = new[] { hanging };
            laundry.showBeforeListed = true;
            // Eski katlanır masa ve sepet.
            Block("FoldingTable_Top", new Vector3(-3.8f, BF + 0.74f, 6.45f), new Vector3(1.0f, 0.03f, 0.6f), woodFurniture, parent);
            foreach (var (lx, lz) in new[] { (-4.25f, 6.2f), (-3.35f, 6.2f), (-4.25f, 6.7f), (-3.35f, 6.7f) })
                Block("FoldingTable_Leg", new Vector3(lx, BF + 0.365f, lz), new Vector3(0.03f, 0.73f, 0.03f), metal, parent, collider: false);
            laundry.view = View("View_Laundry", parent, new Vector3(-3.8f, BF + 1.55f, 5.95f), new Vector3(-3.8f, BF + 0.78f, 6.45f));
            var basket = Block("Laundry_Basket", new Vector3(-3.0f, BF + 0.16f, 6.0f), new Vector3(0.5f, 0.32f, 0.36f), white, parent, false, false);
            var cloth = Block("Laundry_Folding", new Vector3(-3.85f, BF + 0.765f, 6.45f), new Vector3(0.36f, 0.02f, 0.3f), fabricBlue, parent, false, false);
            var fold = cloth.AddComponent<ActivityMotion>();
            fold.mode = ActivityMotion.Mode.Fold;
            fold.amount = 0.08f;
            fold.speed = 1.2f;
            laundry.doingObjects = new[] { basket, cloth };
            laundry.doneObjects = new[] { Block("Laundry_Folded", new Vector3(-3.6f, BF + 0.81f, 6.5f), new Vector3(0.32f, 0.1f, 0.26f), fabricBlue, parent, false, false) };
            ChoreSpot("ClothesLine", parent, new Vector3(-4.0f, BF + 1.1f, 5.9f), new Vector3(2.8f, 1.8f, 1.4f), laundry);

            // Uyumak R ile, Ethan'ın yatağındaki saklanma yerinden yapılır (E saklanmaya ayrıldı); bu yüzden kendi tetik kutusu yok.
            bedChore = ChoreSpot("Bed", parent, new Vector3(5.3f, F1 + 0.4f, 1.4f), new Vector3(1.2f, 1.0f, 2.2f),
                Task("bed", "Go to sleep", "", 0f, 0f));
            Object.DestroyImmediate(bedChore.GetComponent<BoxCollider>());
        }

        static GameObject ethanWardrobe, masterWardrobe, guestWardrobe;

        /// <summary>
        /// Kapıya kilit takar: kapıya bakıp R ile kilitlenir (içeriden); kolun altında içinde sabit anahtar, kilitleyince anahtar döner; dış kapılarda dışarıda anahtar deliği.
        /// lockSide: kapıdan içeriye doğru dünya yönü.
        /// </summary>
        static void Lockable(GameObject hinge, Vector3 lockSide, bool keyholeOutside = false)
        {
            var door = hinge.GetComponent<TheLastDelivery.Door>();
            door.lockable = true;
            door.lockSide = lockSide;
            float zs = Vector3.Dot(hinge.transform.forward, lockSide) >= 0f ? 1f : -1f;
            // Kolun hemen altında, içinde anahtarı hep takılı duran kilit (Türkiye'deki evlerdeki gibi).
            const float x = DoorW - 0.1f, y = 0.86f;
            Material brass = keyBrass;

            Block(hinge.name + "_LockPlate", new Vector3(x, y, zs * 0.03f), new Vector3(0.04f, 0.075f, 0.01f), metal, hinge.transform, false, false);
            var key = new GameObject(hinge.name + "_Key");
            key.transform.SetParent(hinge.transform, false);
            key.transform.localPosition = new Vector3(x, y, zs * 0.035f);
            Block("Shaft", new Vector3(0f, 0f, zs * 0.012f), new Vector3(0.006f, 0.006f, 0.024f), brass, key.transform, false, false);
            Block("Collar", new Vector3(0f, 0f, zs * 0.026f), new Vector3(0.012f, 0.014f, 0.004f), brass, key.transform, false, false);
            Block("Bow", new Vector3(0f, 0f, zs * 0.04f), new Vector3(0.006f, 0.032f, 0.024f), brass, key.transform, false, false);
            var lockGo = new GameObject(hinge.name + "_Lock");
            lockGo.transform.SetParent(hinge.transform, false);
            var doorLock = lockGo.AddComponent<DoorLock>();
            doorLock.door = door;
            doorLock.knob = key.transform;

            if (keyholeOutside)
            {
                Block(hinge.name + "_KeyPlate", new Vector3(x, y, -zs * 0.03f), new Vector3(0.04f, 0.075f, 0.01f), metal, hinge.transform, false, false);
                Block(hinge.name + "_Keyhole", new Vector3(x, y, -zs * 0.037f), new Vector3(0.008f, 0.022f, 0.004f),
                    keyholeBlack, hinge.transform, false, false);
            }
        }

        // ---------------------------------------------------------------- Perdeler

        /// <summary>
        /// Evin pencerelerine kapalı perde asar (mutfak, çamaşır odası, depo ve koridor penceresi hariç; onlardan dışarısı doğrudan görünür).
        /// Her perdenin önünde "Peek through the curtains" vardır: perde hafifçe aralanır ve aradan dışarı bakılır.
        /// </summary>
        static void BuildCurtains(Transform parent)
        {
            foreach (var w in windows)
            {
                bool house = w.name.StartsWith("Front_") || w.name.StartsWith("Back_") || w.name.StartsWith("Left_") || w.name.StartsWith("Right_");
                if (!house) continue;
                float mid = (w.start + w.end) * 0.5f, width = w.end - w.start;
                bool upper = w.bottom > F1 - 0.5f;
                // Perde istenmeyenler: küçük hol penceresi, mutfak (lavabonun üstü), çamaşır odası, salonun yüksek pencereleri.
                if (width < 1.0f) continue;
                if (w.name.StartsWith("Back_F0")) continue;
                if (w.name.StartsWith("Left_F0") && mid > 6f) continue;
                if (w.name.StartsWith("Front_F1") && mid < -1f) continue;
                if (w.name.StartsWith("Left_F1") && mid < 6f) continue;
                // Misafir odasında kahverengi, diğerlerinde koyu gri kalın perdeler.
                bool guestRoom = (w.name.StartsWith("Back_F1") && mid > 1.4f) || (w.name.StartsWith("Right_F1") && mid > 7.4f);
                Material curtainMat = guestRoom ? curtainBrown : curtain;

                float inward = -w.outward;
                Vector3 Along(float a, float y, float off) => w.alongX ? new Vector3(a, y, w.wall + inward * off) : new Vector3(w.wall + inward * off, y, a);
                Vector3 axis = w.alongX ? Vector3.right : Vector3.forward;

                float y0 = w.bottom - 0.12f, y1 = w.top + 0.18f, cy = (y0 + y1) * 0.5f, h = y1 - y0;
                float half = width * 0.5f + 0.12f;
                var panels = new Transform[2];
                for (int i = 0; i < 2; i++)
                {
                    float c = i == 0 ? w.start - 0.12f + half * 0.5f + 0.02f : w.end + 0.12f - half * 0.5f - 0.02f;
                    Vector3 size = w.alongX ? new Vector3(half, h, 0.03f) : new Vector3(0.03f, h, half);
                    panels[i] = Block("Curtain_" + w.name + "_" + i, Along(c, cy, 0.16f + i * 0.015f), size, curtainMat, parent, false, false).transform;
                }
                Vector3 rodSize = w.alongX ? new Vector3(width + 0.4f, 0.025f, 0.025f) : new Vector3(0.025f, 0.025f, width + 0.4f);
                Block("CurtainRod_" + w.name, Along(mid, y1 + 0.02f, 0.16f), rodSize, metal, parent, collider: false);

                var go = new GameObject("Peek_" + w.name);
                go.transform.SetParent(parent, false);
                go.transform.localPosition = Along(mid, cy, 0.3f);
                var box = go.AddComponent<BoxCollider>();
                box.isTrigger = true;
                box.size = w.alongX ? new Vector3(width, h, 0.25f) : new Vector3(0.25f, h, width);
                var peek = go.AddComponent<CurtainPeek>();
                float floorY = upper ? F1 : 0f;
                float eyeY = Mathf.Clamp(floorY + 1.55f, w.bottom + 0.2f, w.top - 0.15f);
                Vector3 eye = Along(mid, eyeY, 0.24f);
                Vector3 outward = w.alongX ? new Vector3(0f, 0f, w.outward) : new Vector3(w.outward, 0f, 0f);
                peek.view = View("View_Peek_" + w.name, parent, eye, eye + outward * 5f + Vector3.down * 0.3f);
                peek.panels = panels;
                peek.slide = new[] { -axis * 0.17f, axis * 0.17f };
            }
        }

        // ---------------------------------------------------------------- Saklanma yerleri

        static void BuildHideSpots(Transform parent)
        {
            // Yatak altları: kamera yere yakın, yatağın kenarından odaya bakar.
            var ethanBed = HideSpotAt("EthanBed", parent, HideSpot.Kind.UnderBed, "Hide under the bed",
                new Vector3(5.3f, F1 + 0.3f, 1.4f), new Vector3(1.25f, 0.6f, 2.2f),
                new Vector3(4.95f, F1 + 0.13f, 1.6f), new Vector3(1.4f, F1 + 0.5f, 3.45f),
                new Vector3(4.35f, F1, 1.6f), -90f);
            ethanBed.sleepChore = bedChore;
            // Ebeveyn yatağı: kapıya doğru bakar.
            HideSpotAt("MasterBed", parent, HideSpot.Kind.UnderBed, "Hide under the bed",
                new Vector3(-4.85f, F1 + 0.3f, 8.5f), new Vector3(2.2f, 0.6f, 2.0f),
                new Vector3(-4.1f, F1 + 0.13f, 8.4f), new Vector3(-1f, F1 + 0.5f, 7.0f),
                new Vector3(-3.4f, F1, 8.4f), 90f);
            // Misafir yatağı: kapıya doğru bakar.
            HideSpotAt("GuestBed", parent, HideSpot.Kind.UnderBed, "Hide under the bed",
                new Vector3(5.35f, F1 + 0.3f, 9.6f), new Vector3(1.1f, 0.6f, 2.1f),
                new Vector3(5.1f, F1 + 0.13f, 9.5f), new Vector3(1.4f, F1 + 0.5f, 8.6f),
                new Vector3(4.4f, F1, 9.5f), -90f);

            // Dolaplar: kapak aralıklarından bakılır.
            // Ethan'ın gardırobu: içinden oda kapısı ve masa karşıdan görünür (senaryo: aralıktan izler).
            if (ethanWardrobe != null)
            {
                var closet = HideSpotAt("EthanCloset", parent, HideSpot.Kind.Closet, "Hide in the wardrobe",
                    new Vector3(5.6f, F1 + 1f, 3.85f), new Vector3(0.75f, 2.1f, 1.4f),
                    new Vector3(5.62f, F1 + 1.45f, 3.85f), new Vector3(1.4f, F1 + 1.2f, 3.45f),
                    new Vector3(4.75f, F1, 3.85f), -90f);
                closet.hideWhileInside = ethanWardrobe.GetComponentsInChildren<Renderer>();
            }
            if (masterWardrobe != null)
            {
                var w = HideSpotAt("MasterWardrobe", parent, HideSpot.Kind.Closet, "Hide in the wardrobe",
                    new Vector3(-3.0f, F1 + 1f, 6.42f), new Vector3(1.4f, 2.1f, 0.75f),
                    new Vector3(-3.0f, F1 + 1.45f, 6.4f), new Vector3(-3.0f, F1 + 1.1f, 9.5f),
                    new Vector3(-3.0f, F1, 7.25f), 0f);
                w.hideWhileInside = masterWardrobe.GetComponentsInChildren<Renderer>();
            }
            if (guestWardrobe != null)
            {
                var w = HideSpotAt("GuestWardrobe", parent, HideSpot.Kind.Closet, "Hide in the wardrobe",
                    new Vector3(3.2f, F1 + 1f, D - 0.4f), new Vector3(1.4f, 2.1f, 0.75f),
                    new Vector3(3.2f, F1 + 1.45f, D - 0.38f), new Vector3(3.2f, F1 + 1.1f, 7.8f),
                    new Vector3(3.2f, F1, D - 1.25f), 180f);
                w.hideWhileInside = guestWardrobe.GetComponentsInChildren<Renderer>();
            }
        }

        static HideSpot HideSpotAt(string name, Transform parent, HideSpot.Kind kind, string prompt, Vector3 center, Vector3 size,
            Vector3 eye, Vector3 lookAt, Vector3 exit, float exitYaw)
        {
            // Yatak altı: tetik alanı yatağı (başlığı dahil) tamamen sarar. Yoksa yatağın kendi çarpışma kutusu
            // bakışı önce yakalar ve "[E] Hide" ancak çok özel bir açıdan görünür.
            if (kind == HideSpot.Kind.UnderBed)
            {
                float floorY = center.y - 0.3f;
                center = new Vector3(center.x, floorY + 0.6f, center.z);
                size = new Vector3(size.x + 0.2f, 1.2f, size.z + 0.2f);
            }
            var go = new GameObject("Hide_" + name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = size;
            var spot = go.AddComponent<HideSpot>();
            spot.kind = kind;
            spot.prompt = prompt;
            spot.view = View("View_" + name, go.transform.parent, eye, lookAt);
            spot.exitPoint = Marker("Exit_" + name, go.transform.parent, exit, exitYaw);
            if (kind == HideSpot.Kind.Closet)
            {
                spot.yawLimit = 35f;
                spot.pitchUp = 12f;
                spot.pitchDown = 20f;
            }
            return spot;
        }

        /// <summary>Ev işi sırasında kameranın duracağı yer ve baktığı nokta.</summary>
        static Transform View(string name, Transform parent, Vector3 position, Vector3 lookAt)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localRotation = Quaternion.LookRotation(lookAt - position, Vector3.up);
            return go.transform;
        }

        static Chore.Task Task(string id, string prompt, string doing, float minutes, float seconds = 1.5f)
        {
            return new Chore.Task { objectiveId = id, prompt = prompt, doingText = doing, minutes = minutes, seconds = seconds };
        }

        static Chore bedChore;

        static Chore ChoreSpot(string name, Transform parent, Vector3 center, Vector3 size, params Chore.Task[] tasks)
        {
            var go = new GameObject("Chore_" + name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = size;
            var chore = go.AddComponent<Chore>();
            chore.tasks = tasks;
            return chore;
        }

        // ---------------------------------------------------------------- Kurye: Daniel ve arabası

        static void BuildCourier(Transform parent)
        {
            // Araba: evin önünde duracağı yerde kurulur, oyun başlayınca gizlenir.
            Transform carRoot = BuildCar("DeliveryCar", parent, new Vector3(2.8f, -0.12f, -8.6f), 90f, new Color(0.2f, 0.21f, 0.23f));
            var car = carRoot.gameObject.AddComponent<DeliveryCar>();
            car.stopPosition = carRoot.localPosition;
            car.stopYaw = 90f;
            car.driverDoor = Marker("DriverDoor", carRoot, new Vector3(-1.3f, 0f, 0.4f), 0f);

            var lightsList = new List<Light>();
            foreach (float x in new[] { -0.6f, 0.6f })
            {
                var headlight = new GameObject("Headlight");
                headlight.transform.SetParent(carRoot, false);
                headlight.transform.localPosition = new Vector3(x, 0.65f, 2.25f);
                headlight.transform.localRotation = Quaternion.Euler(8f, 0f, 0f);
                var spot = headlight.AddComponent<Light>();
                spot.type = LightType.Spot;
                spot.range = 18f;
                spot.spotAngle = 60f;
                spot.intensity = 3f;
                spot.color = new Color(1f, 0.92f, 0.75f);
                spot.shadows = LightShadows.None;
                lightsList.Add(spot);
            }
            car.headlights = lightsList.ToArray();
            car.tailLights = new[]
            {
                Block("TailLight_L", new Vector3(-0.65f, 0.7f, -2.21f), new Vector3(0.3f, 0.12f, 0.03f), tailLight, carRoot, collider: false),
                Block("TailLight_R", new Vector3(0.65f, 0.7f, -2.21f), new Vector3(0.3f, 0.12f, 0.03f), tailLight, carRoot, collider: false)
            };
            var engine = carRoot.gameObject.AddComponent<AudioSource>();
            engine.playOnAwake = false;
            engine.spatialBlend = 1f;
            engine.rolloffMode = AudioRolloffMode.Linear;
            engine.minDistance = 2f;
            engine.maxDistance = 35f;
            engine.volume = 0.6f;
            car.engine = engine;
            MakeDynamic(carRoot);
            deliveryCar = car;

            // Daniel
            var daniel = new GameObject("Daniel");
            daniel.transform.SetParent(parent, false);
            daniel.transform.localPosition = new Vector3(2.6f, -0.12f, -7.3f);
            var capsule = daniel.AddComponent<CapsuleCollider>();
            capsule.center = new Vector3(0f, 0.95f, 0f);
            capsule.height = 1.9f;
            capsule.radius = 0.28f;
            var npc = daniel.AddComponent<DanielNPC>();
            npc.handPoint = Marker("HandPoint", daniel.transform, new Vector3(0f, 1.0f, 0.45f), 0f);
            var voice = daniel.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.spatialBlend = 1f;
            npc.voice = voice;

            var model = danielModel;
            if (model != null)
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
                instance.name = "Model";
                instance.transform.SetParent(daniel.transform, false);
                var face = daniel.AddComponent<TheLastDelivery.Characters.DanielFace>();
                face.smileTexture = FindTexture("Daniel_Albedo_Smile");
                face.coldTexture = FindTexture("Daniel_Albedo_Cold");
                var pose = daniel.AddComponent<DanielPose>();
                pose.npc = npc;
            }
            else
            {
                // Model yoksa kutulardan yer tutucu: koyu ceket, kot, şapka.
                Debug.LogWarning("The Last Delivery: Daniel modeli bulunamadı, kutulardan yer tutucu kullanılıyor. " +
                    "Project penceresinde Assets/TheLastDelivery/Characters/Daniel/Daniel.fbx olmalı. Dosya oradaysa ona sağ tıklayıp Reimport de, sonra menüyü tekrar çalıştır.");
                var t = daniel.transform;
                Block("Legs", new Vector3(0f, 0.45f, 0f), new Vector3(0.38f, 0.9f, 0.24f), danielPants, t, collider: false);
                Block("Jacket", new Vector3(0f, 1.22f, 0f), new Vector3(0.5f, 0.66f, 0.3f), danielJacket, t, collider: false);
                Block("Arm_L", new Vector3(-0.31f, 1.18f, 0f), new Vector3(0.12f, 0.62f, 0.14f), danielJacket, t, collider: false);
                Block("Arm_R", new Vector3(0.31f, 1.18f, 0f), new Vector3(0.12f, 0.62f, 0.14f), danielJacket, t, collider: false);
                Block("Head", new Vector3(0f, 1.68f, 0f), new Vector3(0.24f, 0.28f, 0.26f), danielSkin, t, collider: false);
                Block("Cap", new Vector3(0f, 1.84f, 0.02f), new Vector3(0.27f, 0.08f, 0.29f), danielJacket, t, collider: false);
                Block("Cap_Brim", new Vector3(0f, 1.81f, 0.19f), new Vector3(0.24f, 0.02f, 0.14f), danielJacket, t, collider: false);
            }
            MakeDynamic(daniel.transform);
            danielNpc = npc;

            // Arabadan kapıya giden yol: kaldırım, ön yol, veranda.
            var path = Group("Courier_Path", parent);
            courierPath = new[]
            {
                Marker("P1_Sidewalk", path, new Vector3(2.2f, 0f, -6.7f), 0f),
                Marker("P2_PathStart", path, new Vector3(0.25f, 0f, -5.9f), 0f),
                Marker("P3_PathEnd", path, new Vector3(0.25f, 0f, -2.2f), 0f),
                Marker("P4_Porch", path, new Vector3(0.2f, 0f, -1.25f), 0f)
            };
        }

        /// <summary>
        /// Daniel.fbx'i önce beklenen yerde, bulamazsa projenin her yerinde arar (klasör farklı yere kopyalandıysa).
        /// </summary>
        static GameObject FindDanielModel()
        {
            string expected = Root + "/Characters/Daniel/Daniel.fbx";
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(expected);
            string found = model != null ? expected : null;
            if (model == null)
            {
                foreach (string guid in AssetDatabase.FindAssets("Daniel t:Model"))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    if (!path.EndsWith("/Daniel.fbx")) continue;
                    model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    if (model != null) { found = path; break; }
                }
            }
            if (model == null && System.IO.File.Exists(expected))
                Debug.LogWarning("The Last Delivery: " + expected + " dosyası var ama Unity onu model olarak içe aktaramamış. Dosyaya sağ tıklayıp Reimport de.");
            danielModelFolder = found != null ? System.IO.Path.GetDirectoryName(found).Replace('\\', '/') : null;
            if (found != null) Debug.Log("The Last Delivery: Daniel modeli bulundu: " + found);
            return model;
        }

        static Texture2D FindTexture(string name)
        {
            if (danielModelFolder != null)
            {
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(danielModelFolder + "/Textures/" + name + ".png");
                if (tex != null) return tex;
            }
            foreach (string guid in AssetDatabase.FindAssets(name + " t:Texture2D"))
            {
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GUIDToAssetPath(guid));
                if (tex != null) return tex;
            }
            return null;
        }

        /// <summary>Hareket eden nesneler "static" olmamalı; yoksa Unity onları yerinde dondurur.</summary>
        static void MakeDynamic(Transform root)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
        }

        static void AddSceneToBuildSettings()
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (scenes.Exists(sc => sc.path == ScenePath)) return;
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        // ---------------------------------------------------------------- Klasör

        static void EnsureFolder(string path)
        {
            string[] parts = path.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }
    }
}
