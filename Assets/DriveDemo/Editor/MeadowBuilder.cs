using System.Collections.Generic;
using System.IO;
using Rosel.VehicleDynamics.DriveDemo;
using UnityEditor;
using UnityEngine;

/// <summary>Grass away from the main road, the shore of the lake and its reeds. Where reeds stand is an estimate; the outline of the lake is from the map.</summary>
public static partial class DriveDemoScene
{
    static readonly List<(float level, Vector2[] line)> shores = new List<(float, Vector2[])>();
    static readonly List<(Vector2 middle, Vector2 along, float l, float w)> standsOn = new List<(Vector2, Vector2, float, float)>();

    static float ToShore(Vector2[] line, Vector2 p, out bool inside)
    {
        float best = float.MaxValue;
        inside = false;
        for (int i = 0, j = line.Length - 1; i < line.Length; j = i++)
        {
            Vector2 a = line[j], d = line[i] - a;
            best = Mathf.Min(best, (a + d * Mathf.Clamp01(Vector2.Dot(p - a, d) / Mathf.Max(d.sqrMagnitude, 1e-4f)) - p).sqrMagnitude);
            if (line[i].y > p.y != line[j].y > p.y && p.x < (line[j].x - line[i].x) * (p.y - line[i].y) / (line[j].y - line[i].y) + line[i].x) inside = !inside;
        }
        return Mathf.Sqrt(best);
    }

    /// <summary>Water of one lake, with a map of the way to its shore.</summary>
    static Material Lake(int number, Vector2[] line)
    {
        string path = $"{D100Generated}/Water {number}.mat";
        AssetDatabase.DeleteAsset(path);
        var m = new Material(Shader.Find("Rosel/Water"));
        AssetDatabase.CreateAsset(m, path);
        m.SetTexture("_Waves", Picture("GravelNormal.png", normal: true));
        Vector2 low = line[0], high = line[0];
        foreach (Vector2 p in line) { low = Vector2.Min(low, p); high = Vector2.Max(high, p); }
        const int size = 256;
        var map = new Texture2D(size, size, TextureFormat.R8, true, true) { name = "Shore " + number, wrapMode = TextureWrapMode.Clamp };
        var data = new Color32[size * size];
        for (int j = 0; j < size; j++)
            for (int i = 0; i < size; i++)
            {
                float d = ToShore(line, new Vector2(Mathf.Lerp(low.x, high.x, (i + 0.5f) / size), Mathf.Lerp(low.y, high.y, (j + 0.5f) / size)), out bool inside);
                data[j * size + i].r = (byte)(255f * (inside ? Mathf.Clamp01(d / 60f) : 0f));
            }
        map.SetPixels32(data);
        map.Apply(true);
        AssetDatabase.AddObjectToAsset(map, m);
        m.SetTexture("_Shore", map);
        m.SetVector("_Area", new Vector4(low.x, low.y, high.x - low.x, high.y - low.y));
        EditorUtility.SetDirty(m);
        return m;
    }

    static void Sheeting(Material m)
    {
        m.mainTexture = Picture("RoofMetal.jpg");
        m.SetTexture("_BumpMap", Picture("RoofMetalNormal.png", normal: true));
        m.SetFloat("_BumpScale", 0.8f);
        m.EnableKeyword("_NORMALMAP");
    }

    static TextAsset Stored(string name, byte[] bytes)
    {
        string path = $"{D100Generated}/{name}.bytes";
        File.WriteAllBytes(path, bytes);
        AssetDatabase.ImportAsset(path);
        return AssetDatabase.LoadAssetAtPath<TextAsset>(path);
    }

    static void Meadows(Transform root, HillRoad road)
    {
        const int cell = MeadowGrass.Cell;
        int columns = (int)(Near.width / cell), rows = (int)(Near.height / cell);
        var map = new byte[columns * rows];
        var beside = root.GetComponent<RoadsideGrass>();
        var cover = new Texture2D(2, 2);
        cover.LoadImage(File.ReadAllBytes(D100Data + "/near_cover.png"));
        Color32[] seen = cover.GetPixels32();
        int wide = cover.width, high = cover.height;
        Object.DestroyImmediate(cover);
        for (int j = 0; j < rows; j++)
            for (int i = 0; i < columns; i++)
            {
                var p = new Vector2(Near.x + (i + 0.5f) * cell, Near.y + (j + 0.5f) * cell);
                Color32 c = seen[(int)((j + 0.5f) / rows * high) * wide + (int)((i + 0.5f) / columns * wide)];
                if (c.r > 110 || c.g > 128 || c.a < 70 || beside.Bare(p)) continue;                       // wood, field, yard
                map[j * columns + i] = (byte)(255f * Mathf.Clamp01((c.a - 70f) / 90f));
            }
        // RoadsideGrass stands beside the main road: thin out towards it
        var share = new float[map.Length];
        System.Array.Fill(share, 1f);
        for (int s = 0; s < road.Count; s++)
        {
            Vector2 m = road.Middle(s);
            float near = road.HalfGap(s) + 16f, far = near + 25f;
            for (int j = Mathf.Max(0, (int)((m.y - far - Near.y) / cell)); j <= Mathf.Min(rows - 1, (int)((m.y + far - Near.y) / cell)); j++)
                for (int i = Mathf.Max(0, (int)((m.x - far - Near.x) / cell)); i <= Mathf.Min(columns - 1, (int)((m.x + far - Near.x) / cell)); i++)
                    share[j * columns + i] = Mathf.Min(share[j * columns + i], Mathf.Clamp01((Vector2.Distance(m, new Vector2(Near.x + (i + 0.5f) * cell, Near.y + (j + 0.5f) * cell)) - near) / 25f));
        }
        for (int k = 0; k < map.Length; k++) map[k] = (byte)(map[k] * share[k]);
        void Clear(Vector2 low, Vector2 top, System.Func<Vector2, bool> gone)
        {
            for (int j = Mathf.Max(0, (int)((low.y - Near.y) / cell)); j <= Mathf.Min(rows - 1, (int)((top.y - Near.y) / cell)); j++)
                for (int i = Mathf.Max(0, (int)((low.x - Near.x) / cell)); i <= Mathf.Min(columns - 1, (int)((top.x - Near.x) / cell)); i++)
                    if (gone(new Vector2(Near.x + (i + 0.5f) * cell, Near.y + (j + 0.5f) * cell))) map[j * columns + i] = 0;
        }
        foreach ((Vector2 middle, Vector2 along, float l, float w) in standsOn)
        {
            Vector2 r = Vector2.one * (l + w + 3f);
            Clear(middle - r, middle + r, p => Mathf.Abs(Vector2.Dot(p - middle, along)) < l + 2.5f && Mathf.Abs(Vector2.Dot(p - middle, new Vector2(-along.y, along.x))) < w + 2.5f);
        }
        var reeds = new List<float>();
        var random = new System.Random(11);
        float R(float a, float b) => a + (b - a) * (float)random.NextDouble();
        foreach ((float level, Vector2[] line) in shores)
        {
            Vector2 low = line[0], top = line[0];
            foreach (Vector2 p in line) { low = Vector2.Min(low, p); top = Vector2.Max(top, p); }
            Clear(low, top, p => { float d = ToShore(line, p, out bool inside); return inside || d < 1f; });
            for (int k = 0; k < line.Length; k++)
            {
                Vector2 a = line[k], b = line[(k + 1) % line.Length], way = (b - a).normalized, side = new Vector2(way.y, -way.x);
                for (int n = (int)((b - a).magnitude * 5f); n > 0; n--)
                {
                    float t = R(0f, 1f), across = R(-1f, 1f) * R(0.3f, 1f);
                    Vector2 p = Vector2.Lerp(a, b, t);
                    float belt = Mathf.PerlinNoise(p.x / 45f + 300f, p.y / 45f + 300f);                // stands with gaps between them
                    if (belt < 0.42f) continue;
                    p += side * (across * Mathf.Lerp(2f, 8f, (belt - 0.42f) * 2.5f));
                    if (ToAnyRoad(road, new Vector3(p.x, 0f, p.y)) < 1.5f || !Near.Contains(p)) continue;
                    float ground = (float)road.Height(p.x, p.y);
                    if (ground > level + 1.2f || beside.Bare(p)) continue;
                    reeds.AddRange(new[] { p.x, Mathf.Max(ground, level) - 0.15f, p.y, R(1.1f, 2.1f) * (1f - 0.35f * Mathf.Abs(across)), R(0f, 360f) });
                }
            }
        }
        var tall = new byte[4 * reeds.Count];
        System.Buffer.BlockCopy(reeds.ToArray(), 0, tall, 0, tall.Length);
        var from = new SerializedObject(beside);
        Object Of(string field) => from.FindProperty(field).objectReferenceValue;
        var patches = new Mesh[from.FindProperty("patches").arraySize];
        for (int k = 0; k < patches.Length; k++) patches[k] = (Mesh)from.FindProperty("patches").GetArrayElementAtIndex(k).objectReferenceValue;
        Material reed = Leafy(D100Generated, "Reeds", "Grass.png", new Color(0.86f, 0.92f, 0.62f), 0.035f, 0.6f, 420f);
        reed.SetFloat("_Dry", 0.55f);
        var made = root.gameObject.AddComponent<MeadowGrass>();
        Set(made, ("road", road), ("cells", Stored("Meadow", map)), ("tuft", Of("tuft")), ("material", Of("material")), ("patches", patches), ("blades", Of("blades")),
            ("reeds", Stored("Reeds", tall)), ("reed", Cards(D100Generated + "/Reed.asset", 3, 1f, 1f, 0f, 1f, 1f)), ("reedMaterial", reed));
        var o = new SerializedObject(made);
        o.FindProperty("from").vector2Value = Near.position;
        o.FindProperty("columns").intValue = columns;
        o.ApplyModifiedPropertiesWithoutUndo();
        Debug.Log($"Meadow: {System.Array.FindAll(map, v => v > 0).Length} cells of grass, {reeds.Count / 5} tufts of reeds");
    }
}
