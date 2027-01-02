using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Rosel.VehicleDynamics.DriveDemo;

/// <summary>Sky, sun, camera effects and photo-based materials (Assets/DriveDemo/Art, made by Tools/art from CC0 scans).</summary>
public static partial class DriveDemoScene
{
    const string Art = Folder + "/Art";

    /// <summary>A photographed sky lights the scene; the sun stands where it is in the picture.</summary>
    static void Daylight(float view)
    {
        Cubemap sky = SkyCube("Sky.hdr", readable: true);
        Measure(sky, out Vector3 toSun, out Color above, out Color level);
        sky = SkyCube("Sky.hdr", readable: false);

        string skyPath = Generated + "/Sky.mat";
        var box = AssetDatabase.LoadAssetAtPath<Material>(skyPath);
        if (box == null) AssetDatabase.CreateAsset(box = new Material(Shader.Find("Skybox/Cubemap")), skyPath);
        box.SetTexture("_Tex", sky);
        box.SetFloat("_Exposure", 1f);
        box.SetColor("_Tint", new Color(0.47f, 0.495f, 0.59f, 0.5f));  // clear June sky; only what is seen, the light stays as measured
        EditorUtility.SetDirty(box);

        var sun = new GameObject("Sun").AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.color = new Color(1f, 0.935f, 0.83f);
        sun.intensity = 4.2f;                                   // about five times the light of the sky on level ground, as on a clear day
        sun.shadows = LightShadows.Soft;
        sun.shadowStrength = 1f;
        sun.transform.rotation = Quaternion.LookRotation(-toSun);
        RenderSettings.sun = sun;
        RenderSettings.skybox = box;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        Color Softer(Color c) => Color.Lerp(c, Color.white * c.grayscale, 0.55f);      // light bounced off dry land is less blue than the sky
        RenderSettings.ambientSkyColor = Softer(above) * 1.12f;
        RenderSettings.ambientEquatorColor = Softer(level) * 0.95f;
        RenderSettings.ambientGroundColor = new Color(0.27f, 0.25f, 0.18f);
        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
        RenderSettings.customReflectionTexture = SkyCube("SkyAndGround.hdr", readable: false);
        RenderSettings.fog = true;                              // haze: takes on the colour of the sky low down
        RenderSettings.fogMode = FogMode.Exponential;
        RenderSettings.fogColor = Color.Lerp(level, above, 0.35f);
        RenderSettings.fogDensity = 3.6f / view;
        Debug.Log($"Sky: sun {Mathf.Asin(toSun.y) * Mathf.Rad2Deg:0} deg high at {Mathf.Atan2(toSun.x, toSun.z) * Mathf.Rad2Deg:0} deg from north, light from above {above}, from the side {level}");

        var volume = new GameObject("Camera effects").AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 1f;
        volume.sharedProfile = Effects();
        string airPath = Generated + "/Atmosphere.mat";
        var air = AssetDatabase.LoadAssetAtPath<Material>(airPath);
        if (air == null) AssetDatabase.CreateAsset(air = new Material(Shader.Find("Rosel/Atmosphere")), airPath);
        Set(volume.gameObject.AddComponent<Atmosphere>(), ("material", air));
    }

    static Cubemap SkyCube(string file, bool readable)
    {
        string path = $"{Art}/{file}";
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureShape = TextureImporterShape.TextureCube;
        importer.generateCubemap = TextureImporterGenerateCubemap.Cylindrical;
        var settings = new TextureImporterSettings();
        importer.ReadTextureSettings(settings);
        settings.cubemapConvolution = !file.StartsWith("SkyAnd") ? TextureImporterCubemapConvolution.None : TextureImporterCubemapConvolution.Specular;
        settings.readable = readable;
        importer.SetTextureSettings(settings);
        importer.maxTextureSize = 4096;
        importer.mipmapEnabled = file.StartsWith("SkyAnd");
        importer.textureCompression = readable ? TextureImporterCompression.Uncompressed : TextureImporterCompression.CompressedHQ;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Cubemap>(path);
    }

    static readonly CubemapFace[] Faces =
        { CubemapFace.PositiveX, CubemapFace.NegativeX, CubemapFace.PositiveY, CubemapFace.NegativeY, CubemapFace.PositiveZ, CubemapFace.NegativeZ };

    /// <summary>Direction of the brightest spot, and mean colour of the upper sky and of the sky near the horizon, without the sun.</summary>
    static void Measure(Cubemap sky, out Vector3 toSun, out Color above, out Color level)
    {
        int n = sky.width;
        float brightest = 0f, high = 0f, low = 0f;
        toSun = Vector3.up;
        above = level = Color.black;
        for (int f = 0; f < 6; f++)
        {
            Color[] pixels = sky.GetPixels(Faces[f], 0);
            for (int k = 0; k < pixels.Length; k += 3)
            {
                float a = 2f * (k % n + 0.5f) / n - 1f, b = 2f * (k / n + 0.5f) / n - 1f;
                Vector3 d = (f == 0 ? new Vector3(1, -b, -a) : f == 1 ? new Vector3(-1, -b, a) : f == 2 ? new Vector3(a, 1, b)
                    : f == 3 ? new Vector3(a, -1, -b) : f == 4 ? new Vector3(a, -b, 1) : new Vector3(-a, -b, -1)).normalized;
                Color c = pixels[k];
                float g = c.grayscale;
                if (g > brightest) { brightest = g; toSun = d; }
                if (d.y < 0.02f) continue;
                Color soft = c * Mathf.Min(1f, 3f / Mathf.Max(g, 1e-3f));
                if (d.y > 0.35f) { above += soft; high++; }
                else { level += soft; low++; }
            }
        }
        above /= Mathf.Max(high, 1f);
        level /= Mathf.Max(low, 1f);
        above.a = level.a = 1f;
    }

    static VolumeProfile Effects()
    {
        string path = Generated + "/Effects.asset";
        AssetDatabase.DeleteAsset(path);
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, path);
        T Add<T>() where T : VolumeComponent
        {
            T c = profile.Add<T>(true);
            c.SetAllOverridesTo(false);
            AssetDatabase.AddObjectToAsset(c, profile);
            return c;
        }
        Add<Tonemapping>().mode.Override(TonemappingMode.ACES);
        var bloom = Add<Bloom>();
        bloom.threshold.Override(1.0f);
        bloom.intensity.Override(0.32f);
        bloom.scatter.Override(0.68f);
        var colour = Add<ColorAdjustments>();
        colour.postExposure.Override(0.45f);
        colour.contrast.Override(4f);
        colour.saturation.Override(-4f);
        var tones = Add<SplitToning>();                         // cool shadows, warm light
        tones.shadows.Override(new Color(0.44f, 0.50f, 0.56f));
        tones.highlights.Override(new Color(0.56f, 0.51f, 0.44f));
        Add<Vignette>().intensity.Override(0.24f);
        EditorUtility.SetDirty(profile);
        return profile;
    }

    static void CameraLook(Camera camera)
    {
        camera.allowHDR = camera.allowMSAA = true;
        UniversalAdditionalCameraData data = camera.GetUniversalAdditionalCameraData();
        data.renderPostProcessing = true;
        data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        data.antialiasingQuality = AntialiasingQuality.High;
        data.dithering = true;
    }

    static Texture2D Picture(string file, bool normal = false, bool cutOut = false, bool repeat = true)
    {
        string path = $"{Art}/{file}";
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        string before = EditorJsonUtility.ToJson(importer);
        importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        importer.maxTextureSize = 4096;
        importer.anisoLevel = 16;
        importer.wrapMode = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
        importer.mipmapEnabled = true;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.textureCompression = TextureImporterCompression.CompressedHQ;
        if (cutOut)
        {
            importer.mipMapsPreserveCoverage = true;             // trees keep their leaves in the distance
            importer.alphaTestReferenceValue = 0.4f;
        }
        if (EditorJsonUtility.ToJson(importer) != before) importer.SaveAndReimport();           // half a minute for all of them
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    /// <summary>Material from scanned colour and normal pictures; smoothness below 0 = in the colour picture's alpha.</summary>
    static Material Scanned(string folder, string name, string colour, string normal, float smoothness, float bumps = 1f)
    {
        Material m = PaintIn(folder, name, Color.white, smoothness < 0f ? 1f : smoothness);
        m.SetTexture("_BaseMap", Picture(colour));
        m.SetTexture("_BumpMap", Picture(normal, normal: true));
        m.SetFloat("_BumpScale", bumps);
        m.EnableKeyword("_NORMALMAP");
        if (smoothness < 0f)
        {
            m.SetFloat("_SmoothnessTextureChannel", 1f);
            m.EnableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
        }
        EditorUtility.SetDirty(m);
        return m;
    }

    /// <summary>Worn road or concrete, see Rosel/Worn. size: metres per unit of the mesh coordinates.</summary>
    static Material Worn(string name, int kind, Color colour, Vector2 size, float smoothness, float foot = 0f, float stone = 1f, Color paint = default)
    {
        string path = $"{D100Generated}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null || m.shader.name != "Rosel/Worn")
        {
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(m = new Material(Shader.Find("Rosel/Worn")), path);
        }
        m.SetTexture("_Base", Picture(kind == 0 ? "Concrete.jpg" : "AsphaltOld.jpg"));
        m.SetTexture("_BaseNormal", Picture(kind == 0 ? "ConcreteNormal.png" : "AsphaltOldNormal.png", normal: true));
        m.SetTexture("_Second", Picture("AsphaltNew.jpg"));
        m.SetTexture("_SecondNormal", Picture("AsphaltNewNormal.png", normal: true));
        m.SetColor("_Color", colour);
        m.SetColor("_Paint", paint);
        m.SetVector("_Size", size);
        m.SetFloat("_Kind", kind);
        m.SetFloat("_Foot", foot);
        m.SetFloat("_Stone", stone);
        m.SetFloat("_Smooth", smoothness);
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material Leafy(string folder, string name, string picture, Color tint, float sway, float through, float fadeEnd)
    {
        string path = $"{folder}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) AssetDatabase.CreateAsset(m = new Material(Shader.Find("Rosel/Foliage")), path);
        m.shader = Shader.Find("Rosel/Foliage");
        m.SetTexture("_BaseMap", Picture(picture, cutOut: true, repeat: false));
        m.SetColor("_BaseColor", tint);
        m.SetFloat("_Sway", sway);
        m.SetFloat("_Through", through);
        m.SetFloat("_FadeEnd", fadeEnd);
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        return m;
    }

    /// <summary>Upright cards through a common axis, seen from all sides; left..right is the part of the picture used.</summary>
    static Mesh Cards(string path, int count, float width, float height, float left, float right, float top)
    {
        var at = new Vector3[4 * count];
        var up = new Vector3[4 * count];
        var uv = new Vector2[4 * count];
        var triangles = new int[6 * count];
        for (int k = 0; k < count; k++)
        {
            Quaternion turn = Quaternion.Euler(0f, 180f * k / count, 0f);
            for (int c = 0; c < 4; c++)
            {
                float side = c % 2 - 0.5f, y = c / 2;
                at[4 * k + c] = turn * new Vector3(side * width, y * height, 0f);
                up[4 * k + c] = (Vector3.up + turn * new Vector3(side * 1.2f, 0f, 0f)).normalized;   // lit like a round crown
                uv[4 * k + c] = new Vector2(c % 2 == 0 ? left : right, y * top);
            }
            int v = 4 * k, t = 6 * k;
            triangles[t] = v; triangles[t + 1] = v + 2; triangles[t + 2] = v + 1;
            triangles[t + 3] = v + 1; triangles[t + 4] = v + 2; triangles[t + 5] = v + 3;
        }
        var mesh = new Mesh { name = Path.GetFileNameWithoutExtension(path), vertices = at, normals = up, uv = uv, triangles = triangles };
        mesh.RecalculateBounds();
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(mesh, path);
        return mesh;
    }
}
