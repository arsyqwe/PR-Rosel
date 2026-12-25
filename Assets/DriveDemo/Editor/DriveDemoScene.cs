using System.IO;
using Rosel.VehicleDynamics.DriveDemo;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Builds the test scene from code: flat ground, car of simple shapes, camera, dashboard.
/// Menu: Rosel > Build Drive Demo Scene. Building again overwrites the scene and its materials.</summary>
public static class DriveDemoScene
{
    const string Folder = "Assets/DriveDemo";
    const string Generated = Folder + "/Generated";
    public const string ScenePath = Folder + "/DriveDemo.unity";
    const float GroundSize = 4000f, GridSize = 10f;

    [MenuItem("Rosel/Build Drive Demo Scene")]
    public static void Build()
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
        RenderSettings.fogStartDistance = 250f;
        RenderSettings.fogEndDistance = 1500f;

        Ground();
        Markers();
        VehicleBridge car = Car();

        var cam = new GameObject("Main Camera") { tag = "MainCamera" };
        cam.AddComponent<Camera>().farClipPlane = 2500f;
        cam.AddComponent<AudioListener>();
        cam.transform.position = car.transform.position + new Vector3(0f, 2f, -6f);
        cam.transform.LookAt(car.transform.position + Vector3.up * 0.9f);
        Set(cam.AddComponent<FollowCamera>(), ("target", car.transform));

        DashboardCanvas(car);
        EditorSceneManager.SaveScene(scene, ScenePath);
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
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        TMP_Text speed = Text(canvas, "Speed", new Vector2(0f, 1f), 38f, TextAlignmentOptions.TopLeft);
        TMP_Text g = Text(canvas, "G Force", new Vector2(1f, 1f), 30f, TextAlignmentOptions.TopRight);
        TMP_Text tires = Text(canvas, "Tires", new Vector2(0f, 0f), 24f, TextAlignmentOptions.BottomLeft);
        Text(canvas, "Keys", new Vector2(1f, 0f), 22f, TextAlignmentOptions.BottomRight).text =
            "W/S: gaz, fren   A/D: direksiyon   Boşluk: tam fren\nM: otomatik/manuel   E/Q: vites   R: geri   Backspace: başa dön";
        Set(canvas.gameObject.AddComponent<Dashboard>(), ("car", car), ("speedText", speed), ("gForceText", g), ("tireText", tires));
    }

    static TMP_Text Text(Canvas canvas, string name, Vector2 corner, float size, TextAlignmentOptions align)
    {
        var t = new GameObject(name).AddComponent<TextMeshProUGUI>();
        t.transform.SetParent(canvas.transform, false);
        t.fontSize = size;
        t.alignment = align;
        t.raycastTarget = false;
        RectTransform r = t.rectTransform;
        r.anchorMin = r.anchorMax = r.pivot = corner;
        r.sizeDelta = new Vector2(940f, 200f);
        r.anchoredPosition = new Vector2(corner.x == 0f ? 30f : -30f, corner.y == 0f ? 24f : -24f);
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

    static void Set(Object target, params (string field, Object value)[] values)
    {
        var so = new SerializedObject(target);
        foreach (var (field, value) in values) so.FindProperty(field).objectReferenceValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }
}
