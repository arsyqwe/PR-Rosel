using System.Linq;
using Rosel.VehicleDynamics.DriveDemo;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>What belongs to the driver: camera views, sound and display.</summary>
public static partial class DriveDemoScene
{
    /// <summary>A font for the display with all letters it needs, so that the built game draws none itself.</summary>
    static TMP_FontAsset Letters(string name)
    {
        string path = $"{Generated}/{name}.asset";
        var made = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
        if (made != null) return made;
        var font = AssetDatabase.LoadAssetAtPath<Font>($"{Art}/Fonts/{name}.ttf");
        made = TMP_FontAsset.CreateFontAsset(font, 90, 9, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, false);
        made.name = name;
        string all = new string(Enumerable.Range(32, 95).Select(c => (char)c).ToArray()) + "çğıöşüÇĞİÖŞÜâ°·©—…'’“”";
        if (!made.TryAddCharacters(all, out string missing)) Debug.Log($"{name} has no {missing}");
        made.atlasPopulationMode = AtlasPopulationMode.Static;
        AssetDatabase.CreateAsset(made, path);
        made.material.name = name + " Material";
        made.atlasTexture.name = name + " Atlas";
        AssetDatabase.AddObjectToAsset(made.material, made);
        AssetDatabase.AddObjectToAsset(made.atlasTexture, made);
        AssetDatabase.SaveAssets();
        return made;
    }

    /// <summary>Camera, sound and display for the car of the open scene; what was there before goes.</summary>
    static void Driver(VehicleBridge car)
    {
        foreach (string name in new[] { "Dashboard", "Display" })
            if (GameObject.Find(name) is GameObject old) Object.DestroyImmediate(old);
        CarSound sound = Object.FindFirstObjectByType<CarSound>();
        if (sound == null)
        {
            var speaker = new GameObject("Sound");
            speaker.transform.SetParent(car.transform, false);
            speaker.AddComponent<AudioSource>().playOnAwake = false;
            Set(sound = speaker.AddComponent<CarSound>(), ("car", car));
        }
        var eye = Object.FindFirstObjectByType<FollowCamera>();
        Set(eye, ("target", car.transform), ("body", car.transform.Find("Body")), ("sound", sound));

        var canvas = new GameObject("Display").AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1 | AdditionalCanvasShaderChannels.Normal | AdditionalCanvasShaderChannels.Tangent;
        var scaler = canvas.gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;                      // stays readable in a narrow or flat window
        var hud = canvas.gameObject.AddComponent<Hud>();
        Set(hud, ("car", car), ("eye", eye), ("sound", sound), ("plain", Letters("BarlowCondensed-Medium")), ("bold", Letters("BarlowCondensed-SemiBold")));
        Put(hud, "sources", p => p.stringValue = CreditText());
        if (Object.FindFirstObjectByType<HillRoad>() == null) return;
        var towns = new[] { ("Yeniçağa", new Vector2(-5880f, -1030f), 950f), ("Gerede", new Vector2(8300f, 2200f), 1300f) };
        Put(hud, "towns", p =>
        {
            p.arraySize = towns.Length;
            for (int k = 0; k < towns.Length; k++)
            {
                SerializedProperty t = p.GetArrayElementAtIndex(k);
                t.FindPropertyRelative("name").stringValue = towns[k].Item1;
                t.FindPropertyRelative("middle").vector2Value = towns[k].Item2;
                t.FindPropertyRelative("reach").floatValue = towns[k].Item3;
            }
        });
    }

    [MenuItem("Rosel/Renew Camera and Display")]
    public static void Renew()
    {
        var car = Object.FindFirstObjectByType<VehicleBridge>();
        Driver(car);
        EditorSceneManager.MarkSceneDirty(car.gameObject.scene);
    }
}
