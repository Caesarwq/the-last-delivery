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
    /// Tek tıkla Miller ailesinin iki katlı evini (odalar, merdiven, garaj, pencereler, kapılar, mobilya yer tutucuları),
    /// önündeki sokağı ve uzaktan görünen ama girilemeyen komşu evleri kurar.
    /// Oyuncu sadece ev, bahçe ve evin önündeki sokakta dolaşabilir; dışı görünmez duvarlarla kapalıdır.
    /// Plan (metre): ev x -6..6, z 0..10, ön cephe sokağa (-z) bakar. Garaj sağda x 6..10, z 0..7.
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
        static Material fence, doorWhite, doorRed, garageDoor, glass, windowLit, bark, leaves, metal, fabric, fabricBlue;
        static Material counter, woodFurniture, brick, screenGlow, white, paperBag;
        static Material tailLight, danielJacket, danielPants, danielSkin;
        static Material sidingGray, doorNavy, curtain, fabricGray;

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

            ProcMesh.Prepare();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            CreateMaterials();

            var world = new GameObject("World").transform;
            var house = Group("MillerHouse", world);
            var neighborhood = Group("Neighborhood", world);
            var lights = Group("Lights", world);

            foundProps.Clear();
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
                BuildGarage(Group("Garage", house), lights);
                BuildYard(Group("Yard", world), lights);
                BuildNeighbors(neighborhood);
                BuildStreetProps(neighborhood, lights);
                BuildBoundaries(Group("Boundaries", world));
                BuildChores(Group("Chores", world));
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
            glass = Mat("Glass_Night", "glass_night", new Vector2(1.5f, 1.5f), smoothness: 0.9f);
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
            screenGlow = Mat("Screen_Glow", null, Vector2.one, tint: new Color(0.45f, 0.65f, 1f), unlit: true);
            paperBag = Mat("Paper_Bag", "fabric", new Vector2(0.5f, 0.5f), tint: new Color(1.4f, 1.1f, 0.75f));
            sidingGray = Mat("Siding_Gray", "siding_white", m2, tint: new Color(0.74f, 0.76f, 0.79f));
            doorNavy = Mat("Door_Navy", "door_white", new Vector2(DoorW - 0.04f, DoorH - 0.05f), tint: new Color(0.2f, 0.26f, 0.46f));
            curtain = Mat("Curtain", "fabric", new Vector2(1f, 1f), tint: new Color(1.3f, 1.25f, 1.12f));
            fabricGray = Mat("Fabric_Gray", "fabric", new Vector2(1f, 1f), tint: new Color(0.7f, 0.71f, 0.74f));
            tailLight = Mat("Car_TailLight", null, Vector2.one, tint: new Color(0.9f, 0.08f, 0.05f), unlit: true);
            danielJacket = Mat("Daniel_Placeholder_Jacket", "fabric", Vector2.one, tint: new Color(0.16f, 0.16f, 0.18f));
            danielPants = Mat("Daniel_Placeholder_Pants", "fabric", Vector2.one, tint: new Color(0.25f, 0.27f, 0.35f));
            danielSkin = Mat("Daniel_Placeholder_Skin", null, Vector2.one, tint: new Color(0.78f, 0.62f, 0.52f));
        }

        static Material Mat(string name, string texture, Vector2 worldSize, Color? tint = null, bool unlit = false, float smoothness = 0.08f)
        {
            string folder = Root + "/Generated/Materials";
            EnsureFolder(folder);
            string path = folder + "/" + name + ".mat";

            Shader shader = Shader.Find(unlit ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find(unlit ? "Unlit/Texture" : "Standard");

            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            else if (material.shader != shader)
            {
                material.shader = shader;
            }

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

        static void BuildHouseShell(Transform house)
        {
            var shell = Group("Shell", house);

            // Dış görünüş (Mert'in tarifi): açık gri ahşap kaplama, beyaz pencere çerçeveleri, koyu kahverengi çatı.
            // Ön cephe (z = 0), dış taraf -z. Kapının yanında salonun geniş pencereleri.
            ExteriorWall("Front_F0", shell, true, 0f, -6.1f, 6.1f, 0f, F1, -1f, sidingGray, paint,
                DoorOp(-0.45f), WindowOp(-5.2f, -1.6f, 0.7f, 2.2f), WindowOp(2.5f, 4.5f));
            ExteriorWall("Front_F1", shell, true, 0f, -6.1f, 6.1f, F1, 2.9f, -1f, sidingGray, paint,
                WindowOp(-4.5f, -2.8f, 0.9f, 2.0f), WindowOp(-0.4f, 0.4f, 1.0f, 1.8f), WindowOp(2.2f, 4.8f, 0.8f, 2.1f));

            // Arka cephe (z = 10), dış taraf +z.
            ExteriorWall("Back_F0", shell, true, 10f, -6.1f, 6.1f, 0f, F1, 1f, sidingGray, paint,
                DoorOp(-0.45f), WindowOp(-5f, -4f, 1.2f, 2.0f), WindowOp(3f, 5f, 1.0f, 2.0f));
            ExteriorWall("Back_F1", shell, true, 10f, -6.1f, 6.1f, F1, 2.9f, 1f, sidingGray, paint,
                WindowOp(-4.5f, -2.5f), WindowOp(2.5f, 4.5f));

            // Sol cephe (x = -6), dış taraf -x.
            ExteriorWall("Left_F0", shell, false, -6f, 0f, 10f, 0f, F1, -1f, sidingGray, paint,
                WindowOp(0.7f, 1.9f));
            ExteriorWall("Left_F1", shell, false, -6f, 0f, 10f, F1, 2.9f, -1f, sidingGray, paint,
                WindowOp(7f, 8.5f));

            // Sağ cephe (x = 6), dış taraf +x. Alt katta mutfaktan garaja kapı, üst katta banyodan garaj çatısına pencere.
            ExteriorWall("Right_F0", shell, false, 6f, 0f, 10f, 0f, F1, 1f, sidingGray, paint,
                DoorOp(5.5f), WindowOp(8f, 9.5f, 1.0f, 2.0f));
            ExteriorWall("Right_F1", shell, false, 6f, 0f, 10f, F1, 2.9f, 1f, sidingGray, paint,
                WindowOp(5.2f, 6.2f, 0.9f, 1.8f, hasGlass: false));

            // Üst kat tavanı ve çatı.
            Block("Ceiling_F1", new Vector3(0f, F1 + 2.85f, 5f), new Vector3(12f, 0.1f, 10f), paint, shell);
            MeshObject("Roof", ProcMesh.GableRoof(12.8f, 11f, 2.4f), new Vector3(0f, F1 + 2.9f, 5f), roofBrown, shell, collider: false);

            // Ön basamak (veranda) ve temel şeridi.
            Block("Porch", new Vector3(0f, -0.15f, -0.9f), new Vector3(3f, 0.3f, 1.6f), concrete, shell);
            Block("Foundation_Front", new Vector3(0f, -0.15f, -0.13f), new Vector3(12.2f, 0.3f, 0.06f), brick, shell, collider: false);

            // Veranda: iki ahşap sandalye, kapının iki yanında dekoratif lambalar.
            Prop("PorchChair", new Vector3(-1.1f, 0f, -0.75f), new Vector3(0.55f, 0.9f, 0.6f), 200f, woodFurniture, shell);
            Prop("PorchChair", new Vector3(1.15f, 0f, -0.6f), new Vector3(0.55f, 0.9f, 0.6f), 160f, woodFurniture, shell);
            Prop("WallLamp", new Vector3(-0.85f, 1.75f, -0.18f), new Vector3(0.15f, 0.25f, 0.15f), 180f, windowLit, shell, collider: false);
            Prop("WallLamp", new Vector3(1.0f, 1.75f, -0.18f), new Vector3(0.15f, 0.25f, 0.15f), 180f, windowLit, shell, collider: false);

            // Merdiven boşluğu bırakılmış alt kat tavanı. Boşluk: x 0..1, z 3..7.2
            foreach (var r in new[]
            {
                new Rect(-6f, 0f, 6f, 10f), new Rect(1f, 0f, 5f, 10f),
                new Rect(0f, 0f, 1f, 3f), new Rect(0f, 7.2f, 1f, 2.8f)
            })
            {
                Block("Ceiling_F0", new Vector3(r.x + r.width / 2f, H + 0.025f, r.y + r.height / 2f), new Vector3(r.width, 0.05f, r.height), paint, shell);
            }
        }

        /// <summary>Dışı siding, içi boya olan iki katmanlı dış duvar.</summary>
        static void ExteriorWall(string name, Transform parent, bool alongX, float fixedCoord, float from, float to,
            float baseY, float height, float outward, Material outer, Material inner, params Opening[] openings)
        {
            float half = T * 0.5f;
            Wall(name + "_Out", parent, alongX, fixedCoord + outward * half * 0.5f, from, to, baseY, height, half, outer, openings);
            Wall(name + "_In", parent, alongX, fixedCoord - outward * half * 0.5f, from + 0.1f, to - 0.1f, baseY, height, half, inner, openings);

            foreach (var o in openings)
            {
                if (o.bottom <= 0f) continue;
                float mid = (o.start + o.end) * 0.5f, w = o.end - o.start, h = o.top - o.bottom;
                float y = baseY + (o.bottom + o.top) * 0.5f;
                if (o.glass)
                {
                    Vector3 pos = alongX ? new Vector3(mid, y, fixedCoord) : new Vector3(fixedCoord, y, mid);
                    Vector3 size = alongX ? new Vector3(w, h, 0.03f) : new Vector3(0.03f, h, w);
                    Block(name + "_Glass", pos, size, glass, parent);
                }
                // Beyaz pencere çerçevesi (dış taraf).
                if (o.glass || o.bottom > 0f)
                {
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
                }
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
            // Plan (Mert'in tarifi): ön kapıdan doğrudan salona girilir. Salonun sağında yemek odası,
            // onun arkasında açık mutfak. Arkada çamaşır odası, bodrum kapısı ve arka kapıya giden koridor.
            Floor("Floor_Living", -6f, 1f, 0f, 7f, 0f, carpet, f);
            Floor("Floor_BackHall", -1f, 1f, 7f, 10f, 0f, woodFloor, f);
            Floor("Floor_Laundry", -6f, -3f, 7f, 10f, 0f, tileBath, f);
            Floor("Floor_BasementLanding", -3f, -1f, 7f, 10f, 0f, concrete, f);
            Floor("Floor_Dining", 1f, 6f, 0f, 5f, 0f, woodFloor, f);
            Floor("Floor_Kitchen", 1f, 6f, 5f, 10f, 0f, tileFloor, f);

            // İç duvarlar.
            Wall("Living_Back", f, true, 7f, -5.9f, -1.1f, 0f, H, T, wallpaper, DoorOp(-5f), DoorOp(-2.4f));
            Wall("Laundry_Basement", f, false, -3f, 7.1f, 9.9f, 0f, H, T, paint);
            Wall("BackHall_Left", f, false, -1f, 7.1f, 9.9f, 0f, H, T, paint);
            Wall("Living_Dining", f, false, 1f, 0.1f, 9.9f, 0f, H, T, paint, ArchOp(0.6f, 2.6f), DoorOp(8f));
            Wall("Dining_Kitchen", f, true, 5f, 1.1f, 5.9f, 0f, H, T, paint, ArchOp(1.6f, 5.2f));

            // Kapılar.
            var frontDoor = MakeDoor("FrontDoor", f, new Vector3(-0.45f, 0f, 0f), true, -95f, doorNavy);
            frontDoorRef = frontDoor.GetComponent<TheLastDelivery.Door>();
            BuildFrontDoorExtras(f, frontDoor.transform);
            MakeDoor("BackDoor", f, new Vector3(-0.45f, 0f, 10f), true, 95f, doorWhite);
            MakeDoor("KitchenDoor", f, new Vector3(1f, 0f, 8f), false, 95f, doorWhite);
            MakeDoor("LaundryDoor", f, new Vector3(-5f, 0f, 7f), true, -95f, doorWhite);
            MakeDoor("BasementDoor", f, new Vector3(-2.4f, 0f, 7f), true, -95f, doorWhite, locked: true);
            MakeDoor("GarageDoor_Inner", f, new Vector3(6f, 0f, 5.5f), false, 95f, doorWhite);

            // Merdiven: 15 basamak, her biri 0.2 m yüksek, 0.28 m derin. x 0..1, z 3..7.2. Salondan çıkılır.
            var stairs = Group("Stairs", f);
            for (int i = 0; i < 15; i++)
            {
                float top = 0.2f * (i + 1);
                Block("Step_" + i, new Vector3(0.5f, top * 0.5f, 3f + 0.28f * i + 0.14f), new Vector3(1f, top, 0.28f), woodFloor, stairs);
            }
            Block("Stair_Banister", new Vector3(-0.03f, 1.0f, 5.1f), new Vector3(0.06f, 0.9f, 4.2f), woodFurniture, stairs, collider: false);

            var furn = Group("Furniture", f);

            // Salon: ortada gri kanepe, karşısında TV, yanında kitaplık; köşede lambader ve aile fotoğrafları.
            if (HasProp("Rug")) Prop("Rug", new Vector3(-4f, 0f, 3.5f), new Vector3(2.4f, 0.01f, 2.6f), 90f, fabricBlue, furn, collider: false);
            else Block("Rug", new Vector3(-4f, 0.005f, 3.5f), new Vector3(2.6f, 0.01f, 2.4f), fabricBlue, furn, collider: false);
            if (HasProp("Armchair")) Prop("Armchair", new Vector3(-3.7f, 0f, 5.7f), new Vector3(0.9f, 0.9f, 0.9f), -120f, fabricGray, furn);
            Prop("Sofa", new Vector3(-2.55f, 0f, 3.5f), new Vector3(2.4f, 0.85f, 0.9f), -90f, fabricGray, furn);
            Prop("CoffeeTable", new Vector3(-4f, 0f, 3.5f), new Vector3(1.2f, 0.44f, 0.6f), 90f, woodFurniture, furn);
            Prop("TVStand", new Vector3(-5.65f, 0f, 3.5f), new Vector3(1.8f, 1.1f, 0.45f), 90f, woodFurniture, furn);
            if (!HasProp("TVStand"))
                Block("TV_Screen", new Vector3(-5.41f, 0.92f, 3.5f), new Vector3(0.02f, 0.62f, 1.1f), metal, furn, collider: false);
            Prop("Bookshelf", new Vector3(-5.68f, 0f, 5.5f), new Vector3(1.2f, 2f, 0.4f), 90f, woodFurniture, furn);
            Prop("FloorLamp", new Vector3(-5.6f, 0f, 0.5f), new Vector3(0.35f, 1.6f, 0.35f), 0f, metal, furn);
            Prop("SideTable", new Vector3(-5.6f, 0f, 6.6f), new Vector3(0.5f, 0.7f, 0.5f), 90f, woodFurniture, furn);
            if (HasProp("WallPhotos")) Prop("WallPhotos", new Vector3(-3.5f, 1.3f, 6.85f), new Vector3(1.2f, 0.7f, 0.05f), 180f, woodFurniture, furn, collider: false);
            else for (int i = 0; i < 3; i++)
                Block("FamilyPhoto_" + i, new Vector3(-3.9f + i * 0.45f, 1.55f + (i % 2) * 0.18f, 6.88f), new Vector3(0.3f, 0.36f, 0.03f), woodFurniture, furn, collider: false);
            Curtains(furn, true, 0.12f, -5.2f, -1.6f, 0f);

            // Yemek odası: altı kişilik masa, örtü, vazo; dolap.
            Prop("DiningTable6", new Vector3(3.6f, 0f, 2.5f), new Vector3(1f, 0.76f, 2f), 0f, woodFurniture, furn);
            if (!HasProp("DiningTable6"))
            {
                Block("TableCloth", new Vector3(3.6f, 0.77f, 2.5f), new Vector3(0.7f, 0.01f, 2.1f), white, furn, collider: false);
                Block("Vase", new Vector3(3.6f, 0.88f, 2.5f), new Vector3(0.12f, 0.22f, 0.12f), paintBlue, furn, collider: false);
            }
            foreach (float z in new[] { 1.8f, 2.5f, 3.2f })
            {
                Prop("DiningChair", new Vector3(2.9f, 0f, z), new Vector3(0.45f, 0.9f, 0.45f), 90f, woodFurniture, furn);
                Prop("DiningChair", new Vector3(4.3f, 0f, z), new Vector3(0.45f, 0.9f, 0.45f), -90f, woodFurniture, furn);
            }
            Prop("Hutch", new Vector3(5.62f, 0f, 2.5f), new Vector3(1.4f, 1.8f, 0.5f), -90f, woodFurniture, furn);

            // Mutfak: beyaz dolaplar, mermer tezgâh, büyük buzdolabı, ortada küçük masa.
            Prop("KitchenCounter", new Vector3(3.5f, 0f, 9.58f), new Vector3(4.9f, 0.9f, 0.6f), 180f, counter, furn);
            Prop("UpperCabinets", new Vector3(2.6f, 1.65f, 9.7f), new Vector3(2.4f, 0.7f, 0.35f), 180f, white, furn);
            Prop("Fridge", new Vector3(5.5f, 0f, 7f), new Vector3(0.8f, 1.9f, 0.75f), -90f, white, furn);
            if (!HasProp("Fridge"))
                Block("Fridge_Magnets", new Vector3(5.11f, 1.3f, 7f), new Vector3(0.01f, 0.4f, 0.5f), paperBag, furn, collider: false);
            if (HasProp("WallClock")) Prop("WallClock", new Vector3(1.12f, 1.9f, 6.5f), new Vector3(0.3f, 0.3f, 0.05f), 90f, white, furn, collider: false);
            if (HasProp("Calendar")) Prop("Calendar", new Vector3(5.88f, 1.2f, 8.4f), new Vector3(0.3f, 0.45f, 0.02f), -90f, white, furn, collider: false);
            Prop("KitchenTable", new Vector3(3.1f, 0f, 7.3f), new Vector3(1f, 0.76f, 0.8f), 0f, woodFurniture, furn);
            Prop("KitchenChair", new Vector3(2.35f, 0f, 7.3f), new Vector3(0.45f, 0.9f, 0.45f), 90f, woodFurniture, furn);
            Prop("KitchenChair", new Vector3(3.85f, 0f, 7.3f), new Vector3(0.45f, 0.9f, 0.45f), -90f, woodFurniture, furn);
            Prop("KitchenTrash", new Vector3(5.65f, 0f, 8.4f), new Vector3(0.4f, 0.7f, 0.4f), -90f, metal, furn);

            // Çamaşır odası: dar, tek tavan ışığı.
            Prop("Washer", new Vector3(-5.5f, 0f, 9.55f), new Vector3(0.7f, 0.9f, 0.7f), 180f, white, furn);
            Prop("Dryer", new Vector3(-4.7f, 0f, 9.55f), new Vector3(0.7f, 0.9f, 0.7f), 180f, white, furn);
            Prop("LaundryShelf", new Vector3(-3.3f, 0f, 8.6f), new Vector3(1f, 1.8f, 0.4f), -90f, metal, furn);

            // Işıklar: sıcak renkli.
            MakePointLight("Light_Living", new Vector3(-3.5f, 2.6f, 3f), new Color(1f, 0.8f, 0.58f), 1.3f, 7f, lights, true);
            MakePointLight("Light_FloorLamp", new Vector3(-5.6f, 1.5f, 0.6f), new Color(1f, 0.75f, 0.5f), 0.6f, 3.5f, lights, true);
            MakePointLight("Light_Dining", new Vector3(3.6f, 2.4f, 2.5f), new Color(1f, 0.82f, 0.6f), 1.1f, 6f, lights, false);
            MakePointLight("Light_Kitchen", new Vector3(3.5f, 2.6f, 7.5f), new Color(1f, 0.95f, 0.85f), 1.2f, 7f, lights, true);
            MakePointLight("Light_BackHall", new Vector3(0f, 2.6f, 8.5f), new Color(1f, 0.85f, 0.65f), 0.6f, 4f, lights, false);
            MakePointLight("Light_Utility", new Vector3(-4.5f, 2.6f, 8.5f), new Color(0.9f, 0.95f, 1f), 0.8f, 4f, lights, false);
            tvLight = MakePointLight("Light_TV", new Vector3(-5.1f, 1.0f, 3.5f), new Color(0.45f, 0.6f, 1f), 0.9f, 4.5f, lights, false);
        }

        /// <summary>Pencerenin iki yanında açık renk perdeler.</summary>
        static void Curtains(Transform parent, bool alongX, float inset, float from, float to, float baseY)
        {
            foreach (float a in new[] { from - 0.05f, to + 0.05f })
            {
                Vector3 pos = alongX ? new Vector3(a, baseY + 1.35f, inset) : new Vector3(inset, baseY + 1.35f, a);
                Vector3 size = alongX ? new Vector3(0.45f, 2.3f, 0.04f) : new Vector3(0.04f, 2.3f, 0.45f);
                Block("Curtain", pos, size, curtain, parent, collider: false);
            }
        }

        // ---------------------------------------------------------------- Üst kat

        static void BuildUpperFloor(Transform f, Transform lights)
        {
            // Plan: koridorun solunda ebeveyn odası (ön) ve misafir odası (arka, merdivenin karşısında);
            // sağında Ethan'ın odası (ön cephe), aradaki ortak banyo (garaj çatısına açılan pencere) ve depo.
            Floor("Floor_Master", -6f, -1f, 0f, 5.6f, F1, carpet, f);
            Floor("Floor_Guest", -6f, -1f, 5.6f, 10f, F1, woodFloor, f);
            Floor("Floor_Hall_A", -1f, 0f, 0f, 10f, F1, woodFloor, f);
            Floor("Floor_Hall_B", 0f, 1f, 0f, 3f, F1, woodFloor, f);
            Floor("Floor_Hall_C", 0f, 1f, 7.2f, 10f, F1, woodFloor, f);
            Floor("Floor_Ethan", 1f, 6f, 0f, 4.6f, F1, carpet, f);
            Floor("Floor_Bath", 1f, 6f, 4.6f, 8.2f, F1, tileBath, f);
            Floor("Floor_Storage", 1f, 6f, 8.2f, 10f, F1, woodFloor, f);

            // İç duvarlar.
            Wall("Hall_Left_F1", f, false, -1f, 0.1f, 9.9f, F1, H, T, paint, DoorOp(1.2f), DoorOp(8.2f));
            Wall("Hall_Right_F1", f, false, 1f, 0.1f, 9.9f, F1, H, T, paint, DoorOp(1f), DoorOp(7.3f), DoorOp(8.95f));
            Wall("Master_Guest", f, true, 5.6f, -5.9f, -1.1f, F1, H, T, paint);
            Wall("Ethan_Bath", f, true, 4.6f, 1.1f, 5.9f, F1, H, T, paintBlue);
            Wall("Bath_Storage", f, true, 8.2f, 1.1f, 5.9f, F1, H, T, tileBath);

            // Ethan'ın gardırop dolabı (saklanma yeri), odanın arka sağ köşesi. İç ölçü yaklaşık 1.0 x 1.1 m.
            Wall("Closet_Front", f, true, 3.4f, 4.9f, 5.9f, F1, H, 0.1f, paintBlue, DoorOp(5f, 0.8f));
            Wall("Closet_Side", f, false, 4.9f, 3.45f, 4.5f, F1, H, 0.1f, paintBlue);

            // Merdiven korkuluğu.
            Block("Railing_Side", new Vector3(-0.03f, F1 + 0.45f, 5.1f), new Vector3(0.06f, 0.9f, 4.2f), woodFurniture, f);
            Block("Railing_Front", new Vector3(0.5f, F1 + 0.45f, 3.03f), new Vector3(1f, 0.9f, 0.06f), woodFurniture, f);

            // Kapılar.
            MakeDoor("MasterDoor", f, new Vector3(-1f, F1, 1.2f), false, -95f, doorWhite);
            MakeDoor("GuestDoor", f, new Vector3(-1f, F1, 8.2f), false, -95f, doorWhite);
            MakeDoor("EthanDoor", f, new Vector3(1f, F1, 1f), false, 95f, doorWhite);
            MakeDoor("BathroomDoor", f, new Vector3(1f, F1, 7.3f), false, 95f, doorWhite);
            MakeDoor("StorageDoor", f, new Vector3(1f, F1, 8.95f), false, 95f, doorWhite);
            MakeDoor("ClosetDoor", f, new Vector3(5f, F1, 3.4f), true, 95f, doorWhite, width: 0.8f);

            // Banyo penceresinden garaj çatısına geçiş.
            var climb = new GameObject("BathroomWindow_Climb");
            climb.transform.SetParent(f, false);
            climb.transform.localPosition = new Vector3(6f, F1 + 1.35f, 5.7f);
            var trigger = climb.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.size = new Vector3(0.4f, 0.9f, 1f);
            var climbThrough = climb.AddComponent<ClimbThrough>();
            climbThrough.sideA = Marker("Climb_Inside", f, new Vector3(5.3f, F1, 5.7f), -90f);
            climbThrough.sideB = Marker("Climb_Roof", f, new Vector3(6.8f, 3.15f, 5.7f), 90f);

            var furn = Group("Furniture", f);

            // Ethan'ın odası: tipik 15 yaşında bir gencin odası.
            Prop("EthanBed", new Vector3(5.3f, F1, 1.4f), new Vector3(1.1f, 0.6f, 2.1f), 180f, fabricBlue, furn);
            Prop("Nightstand", new Vector3(5.65f, F1, 2.85f), new Vector3(0.45f, 0.6f, 0.45f), -90f, woodFurniture, furn);
            Prop("ComputerDesk", new Vector3(2.9f, F1, 4.18f), new Vector3(1.8f, 0.76f, 0.6f), 180f, woodFurniture, furn);
            if (!HasProp("ComputerDesk"))
            {
                Block("Ethan_Monitor", new Vector3(2.9f, F1 + 1.0f, 4.33f), new Vector3(0.6f, 0.4f, 0.05f), screenGlow, furn, collider: false);
                Block("Ethan_PC", new Vector3(3.6f, F1 + 0.98f, 4.22f), new Vector3(0.22f, 0.45f, 0.45f), metal, furn, collider: false);
                Block("Ethan_Headphones", new Vector3(2.2f, F1 + 0.8f, 4.2f), new Vector3(0.18f, 0.06f, 0.16f), metal, furn, collider: false);
                Block("Ethan_Cans", new Vector3(2.45f, F1 + 0.83f, 4.05f), new Vector3(0.07f, 0.13f, 0.07f), tailLight, furn, collider: false);
                Block("Ethan_Books", new Vector3(3.3f, F1 + 0.8f, 4.0f), new Vector3(0.3f, 0.08f, 0.22f), paintBlue, furn, collider: false);
            }
            Prop("GamingChair", new Vector3(2.9f, F1, 3.5f), new Vector3(0.6f, 1.2f, 0.6f), 0f, fabric, furn);
            Prop("Poster", new Vector3(1.8f, F1 + 1.4f, 4.48f), new Vector3(0.6f, 0.85f, 0.02f), 180f, paintBlue, furn, collider: false);
            Prop(HasProp("Poster2") ? "Poster2" : "Poster", new Vector3(1.12f, F1 + 1.3f, 3.0f), new Vector3(0.6f, 0.85f, 0.02f), 90f, sidingYellow, furn, collider: false);
            if (HasProp("Poster3")) Prop("Poster3", new Vector3(4.2f, F1 + 1.4f, 4.48f), new Vector3(0.6f, 0.85f, 0.02f), 180f, paintBlue, furn, collider: false);
            Curtains(furn, true, 0.12f, 2.2f, 4.8f, F1);

            // Ebeveyn yatak odası: düzenli ve temiz.
            Prop("DoubleBed", new Vector3(-4.85f, F1, 2.8f), new Vector3(1.9f, 1.1f, 2.1f), 90f, fabric, furn);
            Prop("Nightstand", new Vector3(-5.7f, F1, 1.45f), new Vector3(0.45f, 0.6f, 0.45f), 90f, woodFurniture, furn);
            Prop("Nightstand", new Vector3(-5.7f, F1, 4.15f), new Vector3(0.45f, 0.6f, 0.45f), 90f, woodFurniture, furn);
            Prop("Wardrobe", new Vector3(-3.1f, F1, 5.2f), new Vector3(1.4f, 2f, 0.55f), 180f, woodFurniture, furn);
            Prop("Dresser", new Vector3(-1.35f, F1, 3.6f), new Vector3(1.2f, 0.9f, 0.5f), -90f, woodFurniture, furn);
            Prop("SmallTV", new Vector3(-1.4f, F1 + 0.9f, 3.6f), new Vector3(0.8f, 0.5f, 0.08f), -90f, metal, furn, collider: false);
            Curtains(furn, true, 0.12f, -4.5f, -2.8f, F1);

            // Banyo: lavabo, klozet, duşakabin, aynalı dolap. Floresan ışık (titreme ileride).
            Prop("ShowerCabin", new Vector3(1.7f, F1, 5.3f), new Vector3(1.2f, 2f, 1.2f), 0f, glass, furn);
            Prop("BathVanity", new Vector3(3.6f, F1, 7.85f), new Vector3(1f, 0.9f, 0.45f), 180f, counter, furn);
            Prop("MirrorCabinet", new Vector3(3.6f, F1 + 1.3f, 8.03f), new Vector3(0.7f, 0.6f, 0.15f), 180f, glass, furn, collider: false);
            if (HasProp("FluorescentLight")) Prop("FluorescentLight", new Vector3(3.5f, F1 + 2.72f, 6.4f), new Vector3(1.2f, 0.08f, 0.3f), 0f, windowLit, furn, collider: false);
            Prop("Toilet", new Vector3(5.55f, F1, 7.5f), new Vector3(0.4f, 0.8f, 0.65f), -90f, white, furn);

            // Misafir odası: az kullanılan, dağınık.
            Prop("OldBed", new Vector3(-5.4f, F1, 8.6f), new Vector3(1f, 0.6f, 2f), 0f, fabric, furn);
            Prop("Nightstand", new Vector3(-5.6f, F1, 7.25f), new Vector3(0.45f, 0.6f, 0.45f), 90f, woodFurniture, furn);
            Prop("Wardrobe", new Vector3(-3.2f, F1, 9.6f), new Vector3(1.4f, 2f, 0.55f), 180f, woodFurniture, furn);
            Prop("Boxes", new Vector3(-2f, F1, 6.2f), new Vector3(0.8f, 0.6f, 0.6f), 0f, concrete, furn);

            // Depo
            Prop("Boxes", new Vector3(5.3f, F1, 9.4f), new Vector3(0.8f, 0.6f, 0.6f), 0f, concrete, furn);
            Prop("Boxes", new Vector3(4.3f, F1, 9.5f), new Vector3(0.8f, 0.6f, 0.6f), 0f, concrete, furn);

            // Işıklar.
            MakePointLight("Light_Ethan", new Vector3(3.5f, F1 + 2.6f, 2.3f), new Color(1f, 0.85f, 0.65f), 1.2f, 6f, lights, true);
            MakePointLight("Light_Ethan_Screen", new Vector3(2.9f, F1 + 1.1f, 4.0f), new Color(0.5f, 0.65f, 1f), 0.6f, 2.5f, lights, true);
            MakePointLight("Light_Hall_F1", new Vector3(0f, F1 + 2.6f, 8.5f), new Color(1f, 0.85f, 0.65f), 0.7f, 5f, lights, false);
            MakePointLight("Light_Master", new Vector3(-3.5f, F1 + 2.6f, 2.8f), new Color(1f, 0.85f, 0.65f), 1f, 6f, lights, false);
            MakePointLight("Light_Bath", new Vector3(3.5f, F1 + 2.6f, 6.4f), new Color(0.92f, 0.97f, 1f), 1f, 5f, lights, false);
            MakePointLight("Light_Guest", new Vector3(-3.5f, F1 + 2.6f, 7.8f), new Color(1f, 0.85f, 0.65f), 0.9f, 6f, lights, false);
        }

        // ---------------------------------------------------------------- Garaj

        static void BuildGarage(Transform g, Transform lights)
        {
            Floor("Garage_Floor", 6.1f, 10f, 0f, 7f, 0f, concrete, g);
            ExteriorWall("Garage_Front", g, true, 0f, 6.1f, 10.1f, 0f, F1, -1f, sidingGray, concrete,
                new Opening(6.6f, 9.6f, 0f, 2.4f, false));
            ExteriorWall("Garage_Right", g, false, 10f, 0f, 7f, 0f, F1, 1f, sidingGray, concrete,
                WindowOp(3f, 4.5f, 1.2f, 2.0f));
            ExteriorWall("Garage_Back", g, true, 7f, 6.1f, 10.1f, 0f, F1, 1f, sidingGray, concrete,
                DoorOp(8.5f));

            // Kapalı garaj kapısı (ileride açılabilir yapılacak).
            Block("GarageDoor_Panel", new Vector3(8.1f, 1.2f, -0.02f), new Vector3(3f, 2.4f, 0.06f), garageDoor, g);
            MakeDoor("GarageSideDoor", g, new Vector3(8.5f, 0f, 7f), true, 95f, doorWhite);

            // Düz çatı: banyo penceresinden çıkılan yer. Üst yüzey y = 3.15.
            Block("Garage_Roof", new Vector3(8.05f, 3.075f, 3.5f), new Vector3(4.3f, 0.15f, 7.3f), asphalt, g);

            // Aile arabası ve garaj eşyaları.
            // Aile arabası, alet dolabı, bisikletler, karton kutular. Arka duvarda bahçeye açılan küçük kapı.
            if (HasProp("FamilyCar")) Prop("FamilyCar", new Vector3(8.1f, 0f, 3.3f), new Vector3(1.8f, 1.5f, 4.4f), 0f, metal, g);
            else BuildCar("FamilyCar", g, new Vector3(8.1f, 0f, 3.3f), 0f, new Color(0.35f, 0.38f, 0.42f));
            Prop("Workbench", new Vector3(9.6f, 0f, 5.6f), new Vector3(2f, 0.9f, 0.6f), -90f, woodFurniture, g);
            Prop("ToolCabinet", new Vector3(9.62f, 0f, 1.3f), new Vector3(1.6f, 2f, 0.5f), -90f, metal, g);
            Prop("Bicycle", new Vector3(6.45f, 0f, 2.1f), new Vector3(0.4f, 1f, 1.7f), 0f, metal, g);
            Prop("Bicycle", new Vector3(6.45f, 0f, 4.0f), new Vector3(0.4f, 1f, 1.7f), 0f, paintBlue, g);
            Prop("Boxes", new Vector3(6.6f, 0f, 6.6f), new Vector3(0.8f, 0.6f, 0.6f), 0f, concrete, g);
            Prop("Boxes", new Vector3(7.5f, 0f, 6.65f), new Vector3(0.8f, 0.6f, 0.6f), 0f, concrete, g);
            // Klima ünitesi: çatıdan arka bahçeye inerken basamak işi görür.
            Block("AC_Unit", new Vector3(7f, 0.6f, 7.6f), new Vector3(1f, 1.2f, 0.8f), metal, g);

            MakePointLight("Light_Garage", new Vector3(8f, 2.7f, 3.5f), new Color(0.9f, 0.95f, 1f), 0.8f, 6f, lights, false);
        }

        // ---------------------------------------------------------------- Bahçe

        static void BuildYard(Transform y, Transform lights)
        {
            Block("FrontPath", new Vector3(0f, -0.11f, -3.85f), new Vector3(1.2f, 0.2f, 4.5f), concrete, y);
            Block("Driveway", new Vector3(8.1f, -0.11f, -3f), new Vector3(4f, 0.2f, 6f), concrete, y);
            Block("Patio", new Vector3(0f, -0.11f, 11.5f), new Vector3(4f, 0.2f, 3f), concrete, y);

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
            Prop("GardenTable", new Vector3(1.3f, 0f, 12f), new Vector3(1.6f, 0.76f, 0.9f), 0f, woodFurniture, y);
            Prop("GardenBench", new Vector3(1.3f, 0f, 11.3f), new Vector3(1.4f, 0.45f, 0.4f), 0f, woodFurniture, y);
            Prop("GardenBench", new Vector3(1.3f, 0f, 12.7f), new Vector3(1.4f, 0.45f, 0.4f), 180f, woodFurniture, y);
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

            MakePointLight("Light_Porch", new Vector3(0f, 2.4f, -0.5f), new Color(1f, 0.8f, 0.5f), 1f, 5f, lights, true);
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
            Block("Grass_North", new Vector3(0f, -0.15f, 36.25f), new Vector3(160f, 0.2f, 87.5f), grass, n);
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

            float panelHeight = DoorH - 0.05f;
            Block(name + "_Panel", new Vector3(width * 0.5f, panelHeight * 0.5f, 0f), new Vector3(width - 0.04f, panelHeight, 0.05f),
                material, hingeObject.transform, isStatic: false);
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
                    var renderers = instance.GetComponentsInChildren<Renderer>();
                    if (renderers.Length > 0)
                    {
                        Bounds b = renderers[0].bounds;
                        foreach (var r in renderers) b.Encapsulate(r.bounds);
                        float ry = Mathf.Repeat(yaw, 180f);
                        bool side = ry > 45f && ry < 135f;
                        box.center = instance.transform.InverseTransformPoint(b.center);
                        box.size = side ? new Vector3(b.size.z, b.size.y, b.size.x) : b.size;
                    }
                    else
                    {
                        box.center = new Vector3(0f, size.y * 0.5f, 0f);
                        box.size = size;
                    }
                }
                foreach (var t in instance.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = true;
                return instance;
            }

            // Yer tutucu kutu: 90/270 derece dönükse genişlik ve derinlik yer değiştirir.
            float y = Mathf.Repeat(yaw, 180f);
            bool sideways = y > 45f && y < 135f;
            Vector3 boxSize = sideways ? new Vector3(size.z, size.y, size.x) : size;
            return Block(name, floorCenter + Vector3.up * (size.y * 0.5f), boxSize, placeholder, parent, collider: collider);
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
        }

        // ---------------------------------------------------------------- Ev işleri

        static void BuildChores(Transform parent)
        {
            ChoreSpot("FridgeNote", parent, new Vector3(5.45f, 0.95f, 7f), new Vector3(1f, 2f, 1f),
                new Chore.Task
                {
                    objectiveId = "note", prompt = "Read Mom's note", minutes = 0f, seconds = 0f,
                    noteText = "Ethan,\n\nNight shift again, sorry!\n\n- Finish your homework\n- Dishes in the dishwasher\n- Take the trash out\n\nOrder something for dinner,\nDad's card is on the app.\n\nLove you!\nMom"
                });
            ChoreSpot("Desk", parent, new Vector3(2.9f, F1 + 0.6f, 4.15f), new Vector3(2f, 1.3f, 0.8f),
                Task("homework", "Do homework", "You finish your homework.", 45f),
                Task("games", "Play your game", "You play for a while...", 25f));
            ChoreSpot("Dishwasher", parent, new Vector3(3.5f, 0.6f, 9.5f), new Vector3(5f, 1.3f, 0.8f),
                Task("dishes", "Load the dishwasher", "You load the dishwasher.", 10f));
            var takeBag = Task("trash", "Take the trash bag", "(You grab the trash bag.)", 0f, 0f);
            takeBag.setsFlag = "trashbag";
            takeBag.completesObjective = false;
            ChoreSpot("KitchenTrash", parent, new Vector3(5.65f, 0.4f, 8.4f), new Vector3(0.6f, 0.9f, 0.6f), takeBag);
            var throwBag = Task("trash", "Throw away the trash", "You take the trash out.", 5f, 1.2f);
            throwBag.requiredFlag = "trashbag";
            ChoreSpot("OutdoorTrash", parent, new Vector3(11.15f, 0.55f, 7.8f), new Vector3(1.8f, 1.2f, 1f), throwBag);
            ChoreSpot("DiningTable", parent, new Vector3(3.6f, 0.5f, 2.5f), new Vector3(1.6f, 1.2f, 2.6f),
                Task("eat", "Eat dinner", "You eat your dinner.", 20f));
            ChoreSpot("TV", parent, new Vector3(-5.6f, 0.8f, 3.5f), new Vector3(0.8f, 1.5f, 2f),
                Task("tv", "Watch TV", "You watch TV for a while.", 40f));
            ChoreSpot("Dryer", parent, new Vector3(-5.1f, 0.5f, 9.55f), new Vector3(1.8f, 1.1f, 1f),
                Task("laundry", "Take the laundry", "You fold the laundry.", 10f));
            ChoreSpot("Bed", parent, new Vector3(5.3f, F1 + 0.4f, 1.4f), new Vector3(1.3f, 1f, 2.3f),
                Task("bed", "Go to sleep", "", 0f, 0f));
        }

        static Chore.Task Task(string id, string prompt, string doing, float minutes, float seconds = 1.5f)
        {
            return new Chore.Task { objectiveId = id, prompt = prompt, doingText = doing, minutes = minutes, seconds = seconds };
        }

        static void ChoreSpot(string name, Transform parent, Vector3 center, Vector3 size, params Chore.Task[] tasks)
        {
            var go = new GameObject("Chore_" + name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = size;
            go.AddComponent<Chore>().tasks = tasks;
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
