using System.Collections.Generic;
using System.Linq;
using Rosel.VehicleDynamics.DriveDemo;
using UnityEditor;
using UnityEngine;

/// <summary>Night, the mirror of the lake, and the barriers across the closed streets of the town.
/// Estimated: colour, brightness and range of the lamps, which windows are lit. The barriers do not exist in the real town.</summary>
public static partial class DriveDemoScene
{
    static readonly List<float> shining = new List<float>();

    /// <summary>Here a lamp gives light at night; kind 0: main road, 1: street.</summary>
    static void Shine(Vector3 at, int kind) => shining.AddRange(new[] { at.x, at.y, at.z, kind });

    static Material Fresh(string name, string shader)
    {
        string path = $"{D100Generated}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) AssetDatabase.CreateAsset(m = new Material(Shader.Find(shader)), path);
        m.shader = Shader.Find(shader);
        EditorUtility.SetDirty(m);
        return m;
    }

    static void Darkness(Transform root, VehicleBridge car)
    {
        var bytes = new byte[4 * shining.Count];
        System.Buffer.BlockCopy(shining.ToArray(), 0, bytes, 0, bytes.Length);
        Light sun = RenderSettings.sun;
        Material road = Fresh("RoadGlow", "Rosel/Glow"), street = Fresh("StreetGlow", "Rosel/Glow");
        road.SetColor("_Color", new Color(7f, 4.6f, 2.3f));
        street.SetColor("_Color", new Color(5f, 3.9f, 2.5f));
        road.SetFloat("_Size", 0.75f);
        street.SetFloat("_Size", 0.5f);
        road.enableInstancing = street.enableInstancing = true;

        // Low beams where the car has its daytime lights, red light at the tail
        Transform body = car.transform.Find("Body");
        (Vector3 low, Vector3 high) Where(string material)
        {
            Mesh mesh = body.GetComponent<MeshFilter>().sharedMesh;
            int part = System.Array.FindIndex(body.GetComponent<Renderer>().sharedMaterials, m => m.name.EndsWith(material));
            Vector3[] v = mesh.vertices;
            var at = mesh.GetTriangles(part).Select(i => v[i]).ToArray();
            return (at.Aggregate(Vector3.Min), at.Aggregate(Vector3.Max));
        }
        float front = body.GetComponent<MeshFilter>().sharedMesh.bounds.max.z, back = body.GetComponent<MeshFilter>().sharedMesh.bounds.min.z;
        var (dayLow, dayHigh) = Where("DayLight");
        var (tailLow, tailHigh) = Where("BrakeLight");
        Light On(string name, Vector3 at, LightType type)
        {
            Light l = new GameObject(name).AddComponent<Light>();
            l.transform.SetParent(car.transform, false);
            l.transform.localPosition = at;
            l.type = type;
            l.enabled = false;
            return l;
        }
        Texture2D beam = LowBeam();
        var beams = new Light[2];
        var tails = new Light[2];
        for (int k = 0; k < 2; k++)
        {
            float side = k == 0 ? -1f : 1f;
            Light l = beams[k] = On(k == 0 ? "Left headlight" : "Right headlight", new Vector3(side * 0.84f * dayHigh.x, 0.5f * (dayLow.y + dayHigh.y), front + 0.06f), LightType.Spot);
            l.color = new Color(1f, 0.96f, 0.90f);
            l.intensity = 21000f;
            l.range = 170f;
            l.spotAngle = BeamAngle;
            l.innerSpotAngle = BeamAngle - 2f;
            l.cookie = beam;
            l.shadows = LightShadows.Soft;
            l.shadowNearPlane = 0.2f;
            var data = new SerializedObject(l.gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalLightData>());
            data.FindProperty("m_AdditionalLightsShadowResolutionTier").intValue = 2;
            data.ApplyModifiedPropertiesWithoutUndo();
            l = tails[k] = On(k == 0 ? "Left tail light" : "Right tail light", new Vector3(side * 0.75f * tailHigh.x, tailLow.y, back - 0.05f), LightType.Spot);
            l.transform.localRotation = Quaternion.Euler(58f, 180f, 0f);                   // backwards and down: the body stays out of it
            l.color = new Color(1f, 0.05f, 0.03f);
            l.range = 11f;
            l.spotAngle = 150f;
            l.innerSpotAngle = 10f;
        }
        var details = car.GetComponent<CarDetails>();
        Set(details, ("rear", tails));
        Renderer[] windows = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None).Where(r => r.sharedMaterial != null && r.sharedMaterial.name == "GlassCurtain").ToArray();
        var night = root.gameObject.AddComponent<Night>();
        night.looks = new[] { Now(sun), Later("Evening", 0.62f, 0.40f, new Color(1f, 0.58f, 0.32f), 1.5f, 6f, 0.8f), Later("Night", 0.85f, 0.50f, new Color(0.66f, 0.78f, 1f), 0.42f, 20f, 1f) };
        Set(night, ("sun", sun), ("lamps", Stored("Lamps", bytes)), ("roadGlow", road), ("streetGlow", street), ("windows", windows), ("headlights", beams), ("car", details));
        Debug.Log($"Night: {shining.Count / 4} lamps, {windows.Length} groups of windows");
    }

    /// <summary>The scene as Daylight left it.</summary>
    static Night.Look Now(Light sun) => new Night.Look
    {
        sky = RenderSettings.skybox, mirrored = RenderSettings.customReflectionTexture, sunlight = sun.transform.forward, sun = sun.color, strength = sun.intensity,
        above = RenderSettings.ambientSkyColor, side = RenderSettings.ambientEquatorColor, ground = RenderSettings.ambientGroundColor, haze = RenderSettings.fogColor,
        thick = RenderSettings.fogDensity, mirror = RenderSettings.reflectionIntensity
    };

    /// <summary>Another photographed sky; shown: its brightness, much: that of its light, lowest: the light comes from at least so many degrees above the ground.</summary>
    static Night.Look Later(string name, float shown, float much, Color sun, float strength, float lowest, float lamps)
    {
        Cubemap sky = SkyCube($"Sky{name}.hdr", readable: true);
        Measure(sky, out Vector3 way, out Color above, out Color level);
        sky = SkyCube($"Sky{name}.hdr", readable: false);
        Debug.Log($"Sky {name}: brightest {Mathf.Asin(way.y) * Mathf.Rad2Deg:0} deg high at {Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg:0} deg from north, light from above {above}, from the side {level}");
        Material box = Fresh("Sky" + name, "Skybox/Cubemap");
        box.SetTexture("_Tex", sky);
        box.SetFloat("_Exposure", shown);
        Color Soft(Color c) { Color d = Color.Lerp(c, Color.white * c.grayscale, 0.35f) * much; d.a = 1f; return d; }
        Vector3 flat = new Vector3(way.x, 0f, way.z).normalized;
        float high = Mathf.Max(Mathf.Asin(way.y), lowest * Mathf.Deg2Rad);
        Color missing = Color.white - new Color(Soft(above).r / RenderSettings.ambientSkyColor.r, Soft(above).g / RenderSettings.ambientSkyColor.g, Soft(above).b / RenderSettings.ambientSkyColor.b);
        return new Night.Look
        {
            sky = box, mirrored = SkyCube($"SkyAndGround{name}.hdr", readable: false), sunlight = -(flat * Mathf.Cos(high) + Vector3.up * Mathf.Sin(high)), sun = sun, strength = strength,
            above = Soft(above), side = Soft(level), ground = Soft(level) * 0.35f, haze = Color.Lerp(Soft(level), Soft(above), 0.7f) * (name == "Evening" ? 0.62f : 0.9f)          /* away from the glow the sky low down is darker than its mean */, thick = RenderSettings.fogDensity * 1.15f, mirror = 0.5f * (much + shown), dim = missing, lamps = lamps
        };
    }

    const float BeamAngle = 86f;                                  // degrees that the picture of the beam covers

    /// <summary>Low beam for driving on the right: a sharp edge just below the horizon that rises to the right, brightest under it, weaker towards the car
    /// so that the road is lit evenly. The shape follows the rule for European headlights in outline only; the values are estimates.</summary>
    static Texture2D LowBeam()
    {
        const int size = 1024;
        string path = D100Generated + "/LowBeam.asset";
        AssetDatabase.DeleteAsset(path);
        var t = new Texture2D(size, size, TextureFormat.RGBAHalf, false, true) { name = "LowBeam", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        var px = new Color[size * size];
        float reach = Mathf.Tan(0.5f * BeamAngle * Mathf.Deg2Rad), deg = Mathf.Deg2Rad;
        for (int j = 0; j < size; j++)
            for (int i = 0; i < size; i++)
            {
                float x = ((i + 0.5f) / size * 2f - 1f) * reach, y = ((j + 0.5f) / size * 2f - 1f) * reach;
                float edge = -0.010f + Mathf.Clamp(x * Mathf.Tan(15f * deg), 0f, 0.035f), below = edge - y;
                float down = Mathf.Max(-y, 0.012f), inside = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(below / 0.009f + 0.5f));
                float along = Mathf.Pow(0.012f / down, 1.75f);                                       // weaker where the road is near
                float wide = 0.20f + 2.6f * Mathf.Clamp01(down - 0.012f), across = Mathf.Exp(-Mathf.Pow((x - 0.02f) / wide, 2f));
                float stripes = 1f + 0.07f * Mathf.Sin(x * 61f + 3f * Mathf.Sin(y * 23f)) * Mathf.Exp(-Mathf.Abs(x) * 2f);
                float v = inside * along * across * stripes * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(8f * (0.60f - down))) + 0.0012f * Mathf.Exp(-4f * (x * x + y * y));
                float frame = Mathf.Min(Mathf.Min(i, size - 1 - i), Mathf.Min(j, size - 1 - j)) / 12f;
                v *= Mathf.Clamp01(frame);
                float blue = 0.10f * Mathf.Exp(-Mathf.Pow((below - 0.002f) / 0.004f, 2f));            // the lens colours the edge a little
                px[j * size + i] = new Color(v * (1f - blue), v, v * (1f + blue), 1f);
            }
        t.SetPixels(px);
        t.Apply(false);
        AssetDatabase.CreateAsset(t, path);
        return t;
    }

    static void Mirror(Transform root)
    {
        Renderer[] lakes = root.GetComponentsInChildren<Renderer>().Where(r => r.sharedMaterial != null && r.sharedMaterial.shader.name == "Rosel/Water").ToArray();
        // In play Unity joins static meshes into one that cannot be read, and LakeMirror reads the outline of the water
        foreach (Renderer lake in lakes)
            GameObjectUtility.SetStaticEditorFlags(lake.gameObject, GameObjectUtility.GetStaticEditorFlags(lake.gameObject) & ~StaticEditorFlags.BatchingStatic);
        Set(root.gameObject.AddComponent<LakeMirror>(), ("lakes", lakes));
        // Too small to be missed in the water, or in the middle of the town where no water shows it
        string[] small = { "House frames", "House iron", "House glass", "Parked", "Garden", "Shop", "Awning", "Seen", "Side road", "Barrier" };
        foreach (Renderer r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            if (small.Any(s => r.name.StartsWith(s)) || r.transform.root.name.StartsWith("Modelled")) r.gameObject.layer = MeadowGrass.Unmirrored;
    }

    /// <summary>Red and white concrete blocks with a round sign: closed to vehicles.</summary>
    static void Barriers(Transform root, HillRoad road)
    {
        Faces3 red = new Faces3(), white = new Faces3(), post = new Faces3(), rim = new Faces3(), plate = new Faces3();
        foreach (HillRoad.Barrier b in road.Barriers)
        {
            Vector3 out_ = new Vector3(b.Out.x, 0f, b.Out.y), side = new Vector3(b.Out.y, 0f, -b.Out.x);
            Vector3 On(float t, float back) { Vector3 p = new Vector3(b.At.x, 0f, b.At.y) + side * t - out_ * back; p.y = Ground(road, p.x, p.z); return p; }
            int n = Mathf.Max(2, Mathf.RoundToInt(2f * b.Half / 1.25f));
            float l = b.Half / n;
            for (int k = 0; k < n; k++)
            {
                Vector3 p = On(-b.Half + l * (2 * k + 1), 0.35f);
                Faces3 to = k % 2 == 0 ? red : white;
                to.Box(p, side, out_, l - 0.02f, 0.29f, p.y - 0.25f, p.y + 0.22f, 1f);
                to.Box(p, side, out_, l - 0.02f, 0.13f, p.y + 0.22f, p.y + 0.82f, 1f);
            }
            Vector3 foot = On(0f, 0.8f), face = foot + Vector3.up * 1.95f;
            Bar(post, foot - Vector3.up * 0.3f, foot + Vector3.up * 2.25f, 0.03f, 0.03f);
            void Disc(Faces3 to, float r, float before)
            {
                var ring = new Vector3[20];
                for (int k = 0; k < ring.Length; k++) { float a = -2f * Mathf.PI * k / ring.Length; ring[k] = face + out_ * before + side * (r * Mathf.Cos(a)) + Vector3.up * (r * Mathf.Sin(a)); }
                to.Outward(face - out_, 1f, side, ring);
            }
            Disc(rim, 0.33f, 0.05f);
            Disc(plate, 0.24f, 0.06f);
        }
        Material redPaint = PaintIn(D100Generated, "BarrierRed", new Color(0.52f, 0.05f, 0.04f), 0.25f), whitePaint = PaintIn(D100Generated, "BarrierWhite", new Color(0.70f, 0.69f, 0.66f), 0.2f);
        SaveTiles("Barriers red", root, redPaint, red, true);
        SaveTiles("Barriers white", root, whitePaint, white, true);
        SaveTiles("Barrier posts", root, PaintIn(D100Generated, "BarrierPost", new Color(0.45f, 0.46f, 0.47f), 0.4f), post, false);
        SaveTiles("Barrier signs red", root, redPaint, rim, false);
        SaveTiles("Barrier signs white", root, whitePaint, plate, false);
        Debug.Log($"Closed streets: {road.Barriers.Count} barriers");
    }
}
