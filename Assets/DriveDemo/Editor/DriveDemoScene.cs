using System.IO;
using Rosel.VehicleDynamics.DriveDemo;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Builds the drive scenes from code: a race track and an empty test ground, each with a
/// car model, camera, sound and dashboard. Menu: Rosel. Building again overwrites them.</summary>
public static partial class DriveDemoScene
{
    const string Folder = "Assets/DriveDemo";
    const string Generated = Folder + "/Generated";
    public const string TestGroundPath = Folder + "/DriveDemo.unity", TrackPath = Folder + "/Track.unity";
    const float GroundSize = 4000f, GridSize = 10f;

    [MenuItem("Rosel/Build Track Scene")]
    public static void BuildTrack() => Build(TrackPath, Track);

    [MenuItem("Rosel/Build Test Ground Scene")]
    public static void BuildTestGround() => Build(TestGroundPath, () => { Ground(); Markers(); });

    static void Build(string path, System.Action world, float view = 1500f)
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Directory.CreateDirectory(Generated);
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        Daylight(view);

        world();
        VehicleBridge car = Car();
        HillRoad hills = Object.FindFirstObjectByType<HillRoad>();
        if (hills != null) PlaceOnRoad(car.transform, hills);

        var cam = new GameObject("Main Camera") { tag = "MainCamera" };
        var eye = cam.AddComponent<Camera>();
        eye.farClipPlane = view + 1000f;
        CameraLook(eye);
        cam.AddComponent<AudioListener>();
        cam.transform.position = car.transform.position + new Vector3(0f, 2f, -6f);
        cam.transform.LookAt(car.transform.position + Vector3.up * 0.9f);
        Set(cam.AddComponent<FollowCamera>(), ("target", car.transform));

        var sound = new GameObject("Sound");
        sound.transform.SetParent(car.transform, false);
        sound.AddComponent<AudioSource>().playOnAwake = false;
        Set(sound.AddComponent<CarSound>(), ("car", car));

        DashboardCanvas(car);
        if (hills != null) Darkness(hills.transform, car);
        if (hills != null) PlainShadows(hills.transform);
        EditorSceneManager.SaveScene(scene, path);
        AssetDatabase.SaveAssets();
    }

    static void Ground()
    {
        const int n = 512;
        var tex = new Texture2D(n, n, TextureFormat.RGB24, false);
        var random = new System.Random(1);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float g = 0.20f + 0.03f * (float)random.NextDouble();
                if (x < 5 || y < 5) g = 0.42f;                 // 10 cm line every 10 m
                tex.SetPixel(x, y, new Color(g, g, g * 1.03f));
            }
        string path = Generated + "/Asphalt.png";
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.anisoLevel = 16;
        importer.wrapMode = TextureWrapMode.Repeat;
        importer.SaveAndReimport();

        Material m = Paint("Ground", Color.white, 0.05f);
        m.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        m.mainTextureScale = Vector2.one * (GroundSize / GridSize);
        GameObject ground = Shape(PrimitiveType.Quad, "Ground", null, Vector3.zero, new Vector3(GroundSize, GroundSize, 1f), m);
        ground.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
    }

    /// <summary>Straight ahead: distance boards every 100 m. Right: slalom. Left: circle of 50 m radius.</summary>
    static void Markers()
    {
        Transform root = new GameObject("Markers").transform;
        Material orange = Paint("Cone", new Color(1f, 0.35f, 0.05f), 0.2f), white = Paint("Board", Color.white, 0.1f);
        for (int d = 100; d <= 1500; d += 100)
            foreach (float side in new[] { -6f, 6f })
                Shape(PrimitiveType.Cube, d + " m", root, new Vector3(side, 0.6f, d), new Vector3(0.15f, 1.2f, d % 500 == 0 ? 1.5f : 0.4f), white);
        for (int i = 0; i < 12; i++) Cone(root, new Vector3(40f, 0f, 60f + 18f * i), orange);
        var centre = new Vector3(-90f, 0f, 90f);
        for (int i = 0; i < 48; i++)
            Cone(root, centre + Quaternion.Euler(0f, i * 7.5f, 0f) * Vector3.forward * 50f, orange);
    }

    static void Cone(Transform parent, Vector3 at, Material m) =>
        Shape(PrimitiveType.Cylinder, "Cone", parent, at + Vector3.up * 0.25f, new Vector3(0.22f, 0.25f, 0.22f), m);

    /// <summary>A coupe with the size of the C 63 S; the wheels hang on the root because the model moves them itself.</summary>
    static VehicleBridge Car()
    {
        var meshes = CarMeshes();
        Transform root = new GameObject("Car").transform;
        GameObject hull = CarPart("Body", root, meshes["Body"]);
        Transform body = hull.transform;
        Transform[] wheels = new Transform[4], calipers = new Transform[4];
        for (int i = 0; i < 4; i++)
        {
            bool front = i < 2, left = i % 2 == 0;
            string end = front ? "Front" : "Rear";
            Transform w = wheels[i] = new GameObject("Wheel " + new[] { "FL", "FR", "RL", "RR" }[i]).transform;
            w.SetParent(root, false);
            w.localPosition = new Vector3((left ? -1f : 1f) * (front ? 0.818f : 0.796f), front ? 0.326f : 0.335f, front ? 1.29f : -1.55f);
            CarPart("Wheel", w, meshes["Wheel" + end]).transform.localRotation = Quaternion.Euler(0f, left ? 180f : 0f, 0f);
            Transform c = calipers[i] = new GameObject("Caliper " + i).transform;
            c.SetParent(root, false);
            c.localPosition = w.localPosition;
            Transform part = CarPart("Caliper", c, meshes["Caliper" + end]).transform;     // behind the front axle, ahead of the rear axle
            part.localScale = new Vector3(left ? -1f : 1f, 1f, 1f);
        }

        var bridge = root.gameObject.AddComponent<VehicleBridge>();
        root.gameObject.AddComponent<DriverInput>();
        Set(root.gameObject.AddComponent<TireEffects>(), ("markMaterial", SeeThrough("SkidMark", false)), ("smokeMaterial", SeeThrough("Smoke", true)));
        GroundSurface track = Object.FindFirstObjectByType<GroundSurface>();
        if (track != null) Set(bridge, ("track", track));
        Set(bridge, ("carFile", AssetDatabase.LoadAssetAtPath<TextAsset>(Folder + "/Cars/c63s_coupe_c205.json")), ("body", body));
        var so = new SerializedObject(bridge);
        SerializedProperty list = so.FindProperty("wheels");
        list.arraySize = 4;
        for (int i = 0; i < 4; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = wheels[i];
        so.ApplyModifiedPropertiesWithoutUndo();

        var details = root.gameObject.AddComponent<CarDetails>();
        Set(details, ("car", bridge), ("body", hull.GetComponent<Renderer>()));
        so = new SerializedObject(details);
        so.FindProperty("brakeLight").intValue = System.Array.IndexOf(meshes["Body"].materials, "BrakeLight");
        foreach (var (field, parts) in new[] { ("wheels", wheels), ("calipers", calipers) })
        {
            list = so.FindProperty(field);
            list.arraySize = 4;
            for (int i = 0; i < 4; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = parts[i];
        }
        so.ApplyModifiedPropertiesWithoutUndo();
        return bridge;
    }

    static void DashboardCanvas(VehicleBridge car)
    {
        var canvas = new GameObject("Dashboard").AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvas.gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280f, 720f);
        scaler.matchWidthOrHeight = 0.5f;                      // stays readable in a narrow or flat window
        TMP_Text speed = Panel(canvas, "Speed", new Vector2(0f, 0f), new Vector2(430f, 122f), 19f);
        TMP_Text g = Panel(canvas, "G Force", new Vector2(1f, 1f), new Vector2(240f, 66f), 19f);
        TMP_Text tires = Panel(canvas, "Tires", new Vector2(0f, 1f), new Vector2(360f, 124f), 17f);
        Panel(canvas, "Keys", new Vector2(1f, 0f), new Vector2(300f, 140f), 15f).text =
            "W / S<pos=38%>Gaz / fren\nA / D<pos=38%>Direksiyon\nBoşluk<pos=38%>Tam fren\nM, sonra E / Q<pos=38%>Manuel, vites + / -\nR<pos=38%>Geri vites\nBackspace / C<pos=38%>Başa dön / soğuk\nK<pos=38%>Kaynaklar";
        TMP_Text sources = Panel(canvas, "Credits", new Vector2(0.5f, 0.5f), new Vector2(800f, 400f), 15f);
        sources.text = CreditText();
        var plate = (RectTransform)sources.transform.parent;
        plate.anchoredPosition = Vector2.zero;
        plate.GetComponent<Image>().color = new Color(0.03f, 0.04f, 0.06f, 0.95f);
        Set(canvas.gameObject.AddComponent<Credits>(), ("plate", plate.gameObject));
        plate.gameObject.SetActive(false);
        Set(canvas.gameObject.AddComponent<Dashboard>(), ("car", car), ("speedText", speed), ("gForceText", g), ("tireText", tires));
    }

    /// <summary>Everybody whose data or pictures are in the scenes; the full list with links is in Tools/*/README.md.</summary>
    static string CreditText()
    {
        string text = "<size=20><b>Kaynaklar</b></size>\n\n" +
            "Map data and Street View imagery © 2026 Google\n" +
            "© OpenStreetMap contributors (ODbL)\n" +
            "Microsoft Global ML Building Footprints (ODbL)\n" +
            "High Resolution Canopy Height Maps, Meta and World Resources Institute (CC BY 4.0)\n" +
            "Copernicus DEM GLO-30: © DLR e.V. 2010-2014 and © Airbus Defence and Space GmbH\n2014-2018, provided under COPERNICUS by the European Union and ESA\n" +
            "Sentinel-2 cloudless 2016 by EOX (s2maps.eu), contains modified Copernicus\nSentinel data (CC BY 4.0)\n" +
            "Poly Haven: sky, textures and plants (CC0)\n";
        if (Directory.Exists("Assets/DriveDemo/Art/Car")) text += "Car model: \"Mercedes-AMG C 63 Coupe S (W205)\" by GT Cars: Hyperspeed (CC BY 4.0), changed\n";
        return text + "\nNon-commercial, educational project. No connection with Google or with any car maker.";
    }

    /// <summary>Text on a dark plate in a corner of the screen.</summary>
    static TMP_Text Panel(Canvas canvas, string name, Vector2 corner, Vector2 size, float fontSize)
    {
        var plate = new GameObject(name + " Panel").AddComponent<Image>();
        plate.transform.SetParent(canvas.transform, false);
        plate.color = new Color(0.03f, 0.04f, 0.06f, 0.85f);
        plate.raycastTarget = false;
        RectTransform r = plate.rectTransform;
        r.anchorMin = r.anchorMax = r.pivot = corner;
        r.sizeDelta = size;
        r.anchoredPosition = new Vector2(corner.x == 0f ? 14f : -14f, corner.y == 0f ? 14f : -14f);

        var t = new GameObject(name).AddComponent<TextMeshProUGUI>();
        t.transform.SetParent(plate.transform, false);
        t.fontSize = fontSize;
        t.alignment = TextAlignmentOptions.Left;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.raycastTarget = false;
        t.rectTransform.anchorMin = Vector2.zero;
        t.rectTransform.anchorMax = Vector2.one;
        t.rectTransform.offsetMin = new Vector2(14f, 6f);
        t.rectTransform.offsetMax = new Vector2(-10f, -6f);
        return t;
    }

    static GameObject Shape(PrimitiveType type, string name, Transform parent, Vector3 at, Vector3 scale, Material m)
    {
        GameObject o = GameObject.CreatePrimitive(type);
        o.name = name;
        Object.DestroyImmediate(o.GetComponent<Collider>());   // the model does not use Unity physics
        o.transform.SetParent(parent, false);
        o.transform.localPosition = at;
        o.transform.localScale = scale;
        o.GetComponent<Renderer>().sharedMaterial = m;
        return o;
    }

    static Material Paint(string name, Color color, float smoothness)
    {
        string path = $"{Generated}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) AssetDatabase.CreateAsset(m = new Material(Shader.Find("Universal Render Pipeline/Lit")), path);
        m.color = color;
        m.SetFloat("_Smoothness", smoothness);
        EditorUtility.SetDirty(m);
        return m;
    }

    /// <summary>Transparent material that shows vertex colours; soft = round and fading towards the edge.</summary>
    static Material SeeThrough(string name, bool soft)
    {
        string path = $"{Generated}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) AssetDatabase.CreateAsset(m = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit")), path);
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_ZWrite", 0f);
        m.SetFloat("_Cull", 0f);
        m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.SetOverrideTag("RenderType", "Transparent");
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent + (soft ? 10 : 0);
        if (soft)
        {
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float r = new Vector2(x - 31.5f, y - 31.5f).magnitude / 31.5f, a = Mathf.Clamp01(1f - r);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a * (3f - 2f * a)));
                }
            string image = $"{Generated}/{name}.png";
            File.WriteAllBytes(image, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(image);
            var importer = (TextureImporter)AssetImporter.GetAtPath(image);
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.SaveAndReimport();
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(image));
        }
        EditorUtility.SetDirty(m);
        return m;
    }

    static void Set(Object target, params (string field, object value)[] values)
    {
        var so = new SerializedObject(target);
        foreach (var (field, value) in values)
        {
            SerializedProperty p = so.FindProperty(field);
            if (!(value is Object[] many)) { p.objectReferenceValue = (Object)value; continue; }
            p.arraySize = many.Length;
            for (int i = 0; i < many.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = many[i];
        }
        so.ApplyModifiedPropertiesWithoutUndo();
    }
}
