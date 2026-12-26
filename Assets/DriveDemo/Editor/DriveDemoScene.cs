using System.IO;
using Rosel.VehicleDynamics.DriveDemo;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Builds the drive scenes from code: a race track and an empty test ground, each with a
/// car of simple shapes, camera, sound and dashboard. Menu: Rosel. Building again overwrites them.</summary>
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

        var sun = new GameObject("Sun").AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.intensity = 1.6f;
        sun.shadows = LightShadows.Soft;
        sun.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
        RenderSettings.sun = sun;
        RenderSettings.skybox = AssetDatabase.GetBuiltinExtraResource<Material>("Default-Skybox.mat");
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = new Color(0.72f, 0.78f, 0.84f);
        RenderSettings.fogStartDistance = view / 6f;
        RenderSettings.fogEndDistance = view;

        world();
        VehicleBridge car = Car();
        HillRoad hills = Object.FindFirstObjectByType<HillRoad>();
        if (hills != null) PlaceOnRoad(car.transform, hills);

        var cam = new GameObject("Main Camera") { tag = "MainCamera" };
        cam.AddComponent<Camera>().farClipPlane = view + 1000f;
        cam.AddComponent<AudioListener>();
        cam.transform.position = car.transform.position + new Vector3(0f, 2f, -6f);
        cam.transform.LookAt(car.transform.position + Vector3.up * 0.9f);
        Set(cam.AddComponent<FollowCamera>(), ("target", car.transform));

        var sound = new GameObject("Sound");
        sound.transform.SetParent(car.transform, false);
        sound.AddComponent<AudioSource>().playOnAwake = false;
        Set(sound.AddComponent<CarSound>(), ("car", car));

        DashboardCanvas(car);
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

    /// <summary>Stand-in for a real car model, about the size of a C 63 Coupe.</summary>
    static VehicleBridge Car()
    {
        Material paint = Paint("CarPaint", new Color(0.55f, 0.02f, 0.04f), 0.8f), glass = Paint("Glass", new Color(0.04f, 0.05f, 0.06f), 0.95f),
            rubber = Paint("Rubber", new Color(0.03f, 0.03f, 0.03f), 0.15f), metal = Paint("Rim", new Color(0.7f, 0.7f, 0.72f), 0.7f),
            red = Paint("TailLight", new Color(0.9f, 0f, 0f), 0.6f), lamp = Paint("HeadLight", new Color(0.95f, 0.95f, 0.85f), 0.9f);
        Transform root = new GameObject("Car").transform;
        Transform body = new GameObject("Body").transform;
        body.SetParent(root, false);
        Shape(PrimitiveType.Cube, "Hull", body, new Vector3(0f, 0.55f, 0f), new Vector3(1.50f, 0.62f, 4.70f), paint);
        Shape(PrimitiveType.Cube, "Sides", body, new Vector3(0f, 0.66f, 0f), new Vector3(1.86f, 0.38f, 2.00f), paint);
        Shape(PrimitiveType.Cube, "Shoulders", body, new Vector3(0f, 0.80f, 0f), new Vector3(1.84f, 0.16f, 4.40f), paint);
        Shape(PrimitiveType.Cube, "Cabin", body, new Vector3(0f, 1.10f, -0.35f), new Vector3(1.42f, 0.48f, 1.90f), glass);
        Shape(PrimitiveType.Cube, "Roof", body, new Vector3(0f, 1.36f, -0.40f), new Vector3(1.34f, 0.06f, 1.60f), paint);
        foreach (float x in new[] { -0.68f, 0.68f })
        {
            Shape(PrimitiveType.Cube, "TailLight", body, new Vector3(x, 0.72f, -2.34f), new Vector3(0.36f, 0.12f, 0.06f), red);
            Shape(PrimitiveType.Cube, "HeadLight", body, new Vector3(x, 0.68f, 2.34f), new Vector3(0.34f, 0.12f, 0.06f), lamp);
        }

        var wheels = new Transform[4];
        for (int i = 0; i < 4; i++)
        {
            float radius = i < 2 ? 0.326f : 0.335f, width = i < 2 ? 0.255f : 0.285f;
            Transform w = wheels[i] = new GameObject("Wheel " + new[] { "FL", "FR", "RL", "RR" }[i]).transform;
            w.SetParent(root, false);
            w.localPosition = new Vector3((i % 2 == 0 ? -1f : 1f) * (i < 2 ? 0.818f : 0.796f), radius, i < 2 ? 1.29f : -1.55f);
            GameObject tire = Shape(PrimitiveType.Cylinder, "Tire", w, Vector3.zero, new Vector3(radius * 2f, width / 2f, radius * 2f), rubber);
            tire.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            for (int spoke = 0; spoke < 5; spoke++)            // makes the wheel's spin visible
            {
                GameObject s = Shape(PrimitiveType.Cube, "Spoke", w, Vector3.zero, new Vector3(width + 0.02f, 0.05f, radius * 0.72f), metal);
                s.transform.localRotation = Quaternion.Euler(spoke * 72f, 0f, 0f);
                s.transform.localPosition = s.transform.localRotation * new Vector3(0f, 0f, radius * 0.36f);
            }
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
        Panel(canvas, "Keys", new Vector2(1f, 0f), new Vector2(300f, 122f), 15f).text =
            "W / S<pos=38%>Gaz / fren\nA / D<pos=38%>Direksiyon\nBoşluk<pos=38%>Tam fren\nM, sonra E / Q<pos=38%>Manuel, vites + / -\nR<pos=38%>Geri vites\nBackspace / C<pos=38%>Başa dön / soğuk";
        Set(canvas.gameObject.AddComponent<Dashboard>(), ("car", car), ("speedText", speed), ("gForceText", g), ("tireText", tires));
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

    static void Set(Object target, params (string field, Object value)[] values)
    {
        var so = new SerializedObject(target);
        foreach (var (field, value) in values) so.FindProperty(field).objectReferenceValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }
}
