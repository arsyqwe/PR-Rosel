using System.Collections.Generic;
using System.IO;
using Rosel.VehicleDynamics.DriveDemo;
using UnityEditor;
using UnityEngine;

/// <summary>The race track: 2.4 km, clockwise, flat (the car model drives on a flat plane).</summary>
public static partial class DriveDemoScene
{
    const float HalfWidth = 6f, Step = 2f;

    // Centre line (x, z); the start is at (0, 0), heading +z. Tightest corner about 59 m radius.
    static readonly Vector2[] Corners =
    {
        new Vector2(0, -150), new Vector2(0, 0), new Vector2(0, 200), new Vector2(0, 390), new Vector2(35, 500),
        new Vector2(130, 555), new Vector2(235, 520), new Vector2(275, 425), new Vector2(245, 325), new Vector2(265, 235),
        new Vector2(345, 190), new Vector2(440, 205), new Vector2(525, 165), new Vector2(545, 70), new Vector2(485, -10),
        new Vector2(385, -35), new Vector2(310, -90), new Vector2(285, -185), new Vector2(215, -265), new Vector2(110, -285),
        new Vector2(25, -240),
    };

    static void Track()
    {
        Transform root = new GameObject("Track").transform;
        List<Vector3> line = CentreLine();
        int n = line.Count;
        var right = new Vector3[n];
        var curve = new float[n];                                // 1/m, positive = right-hand corner
        for (int i = 0; i < n; i++)
        {
            Vector3 ahead = (line[(i + 3) % n] - line[(i + n - 3) % n]).normalized;
            right[i] = Vector3.Cross(Vector3.up, ahead);
            Vector3 before = line[i] - line[(i + n - 6) % n], after = line[(i + 6) % n] - line[i];
            curve[i] = Vector3.SignedAngle(before, after, Vector3.up) * Mathf.Deg2Rad / (6f * Step);
        }

        Material grass = Scanned(Generated, "Grass", "Meadow.jpg", "MeadowNormal.png", 0.02f);
        grass.color = new Color(0.52f, 0.60f, 0.42f);
        grass.mainTextureScale = Vector2.one * (GroundSize / 8f);
        GameObject field = Shape(PrimitiveType.Quad, "Grass", root, new Vector3(0f, -0.06f, 0f), new Vector3(GroundSize, GroundSize, 1f), grass);
        field.transform.rotation = Quaternion.Euler(90f, 0f, 0f);

        // Across: 12 m of road in 512 pixels. Along: 12 m, dashed centre line
        Material road = Textured("Road", 512, 512, 0.12f, (x, y, noise) =>
        {
            float across = Mathf.Abs(x - 255.5f) / 256f * HalfWidth;
            bool edge = across > 5.6f && across < 5.8f, dash = across < 0.08f && y < 170;
            float rubber = 0.03f * Mathf.Exp(-Mathf.Pow((across - 1.2f) / 0.9f, 2f));
            float g = edge || dash ? 0.75f : 0.19f - rubber + 0.05f * noise;
            return new Color(g, g, g * 1.02f);
        });
        road.SetTexture("_BumpMap", Picture("RoadNormal.png", normal: true));
        road.EnableKeyword("_NORMALMAP");
        Strip("Road", root, road, line, right, -HalfWidth, HalfWidth, 0f, 12f, i => true);

        Material kerb = Textured("Kerb", 8, 64, 0.2f, (x, y, noise) => y < 32 ? new Color(0.75f, 0.05f, 0.04f) : new Color(0.85f, 0.85f, 0.85f));
        bool Corner(int i)
        {
            for (int k = -8; k <= 8; k++) if (Mathf.Abs(curve[(i + k + n) % n]) > 1f / 140f) return true;
            return false;
        }
        Strip("Kerb left", root, kerb, line, right, -HalfWidth - 1.2f, -HalfWidth, 0.015f, 3f, Corner);
        Strip("Kerb right", root, kerb, line, right, HalfWidth, HalfWidth + 1.2f, 0.015f, 3f, Corner);

        var middle = new Vector2[n];
        var paved = new float[n];
        for (int i = 0; i < n; i++)
        {
            middle[i] = new Vector2(line[i].x, line[i].z);
            paved[i] = Corner(i) ? HalfWidth + 1.2f : HalfWidth;   // kerbs grip like the road
        }
        root.gameObject.AddComponent<TrackSurface>().SetTrack(middle, paved);

        Material white = Paint("Board", Color.white, 0.1f), dark = Paint("Rubber", new Color(0.03f, 0.03f, 0.03f), 0.15f);
        Fence(root, line, right, white);

        // Start: gantry and chequered line
        foreach (float x in new[] { -8.5f, 8.5f })
            Shape(PrimitiveType.Cube, "Gantry", root, new Vector3(x, 3f, 12f), new Vector3(0.4f, 6f, 0.4f), dark);
        Shape(PrimitiveType.Cube, "Gantry", root, new Vector3(0f, 6f, 12f), new Vector3(17.4f, 1f, 0.5f), dark);
        for (int row = 0; row < 2; row++)
            for (int c = 0; c < 12; c++)
                Shape(PrimitiveType.Cube, "Start line", root, new Vector3(c - 5.5f, 0.005f, 12f + row), new Vector3(1f, 0.01f, 1f), (row + c) % 2 == 0 ? white : dark);

        // Braking boards: 150, 100 and 50 m before the first corner after the straight
        int turn = 0;
        for (int i = 0; i < n; i++)
            if (line[i].z > 100f && Mathf.Abs(line[i].x) < 30f && Mathf.Abs(curve[i]) > 1f / 200f) { turn = i; break; }
        for (int d = 50; d <= 150; d += 50)
        {
            int i = turn - (int)(d / Step);
            for (int bar = 0; bar < d / 50; bar++)               // one bar per 50 m
                Shape(PrimitiveType.Cube, d + " m", root, line[i] - right[i] * 9f + Vector3.up * (0.6f + 0.5f * bar), new Vector3(1.4f, 0.35f, 0.1f), white);
        }
        foreach (Transform t in root.GetComponentsInChildren<Transform>()) t.gameObject.isStatic = true;
        Trees(root, line);                                       // not static: they sway
    }

    /// <summary>Catmull-Rom curve through the corners, one point every 2 m, starting nearest the start line.</summary>
    static List<Vector3> CentreLine()
    {
        var fine = new List<Vector3>();
        int n = Corners.Length;
        for (int i = 0; i < n; i++)
        {
            Vector2 a = Corners[(i + n - 1) % n], b = Corners[i], c = Corners[(i + 1) % n], d = Corners[(i + 2) % n];
            for (int k = 0; k < 200; k++)
            {
                float t = k / 200f;
                Vector2 p = 0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * t * t + (3f * b - a - 3f * c + d) * t * t * t);
                fine.Add(new Vector3(p.x, 0f, p.y));
            }
        }
        float length = 0f;
        for (int i = 0; i < fine.Count; i++) length += Vector3.Distance(fine[i], fine[(i + 1) % fine.Count]);
        int count = Mathf.RoundToInt(length / Step);
        var line = new List<Vector3>(count);
        float walked = 0f;
        for (int i = 0; i < fine.Count && line.Count < count; i++)
        {
            Vector3 from = fine[i], to = fine[(i + 1) % fine.Count];
            float piece = Vector3.Distance(from, to);
            while (line.Count < count && line.Count * length / count < walked + piece)
                line.Add(Vector3.Lerp(from, to, (line.Count * length / count - walked) / piece));
            walked += piece;
        }
        return line;
    }

    /// <summary>A band along the track between two sideways offsets; tile = metres per texture repeat.</summary>
    static void Strip(string name, Transform parent, Material material, List<Vector3> line, Vector3[] right,
        float from, float to, float height, float tile, System.Func<int, bool> wanted)
    {
        int n = line.Count;
        var vertices = new List<Vector3>();
        var uv = new List<Vector2>();
        var triangles = new List<int>();
        float repeats = Mathf.Round(n * Step / tile);            // whole number: no seam at the start
        for (int i = 0; i <= n; i++)
        {
            foreach (float side in new[] { from, to })
            {
                vertices.Add(line[i % n] + right[i % n] * side + Vector3.up * height);
                uv.Add(new Vector2(side == from ? 0f : 1f, i * repeats / n));
            }
            if (i == n || !wanted(i)) continue;
            int v = 2 * i;
            triangles.AddRange(new[] { v, v + 2, v + 1, v + 1, v + 2, v + 3 });
        }
        var mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uv);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        string path = $"{Generated}/{name}.asset";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(mesh, path);
        var o = new GameObject(name);
        o.transform.SetParent(parent, false);
        o.AddComponent<MeshFilter>().sharedMesh = mesh;
        o.AddComponent<MeshRenderer>().sharedMaterial = material;
    }

    /// <summary>White posts along both sides: they show speed better than anything else.</summary>
    static void Fence(Transform root, List<Vector3> line, Vector3[] right, Material m)
    {
        for (int i = 0; i < line.Count; i += 10)
            foreach (float side in new[] { -11f, 11f })
                Shape(PrimitiveType.Cube, "Post", root, line[i] + right[i] * side + Vector3.up * 0.45f, new Vector3(0.12f, 0.9f, 0.12f), m);
    }

    static void Trees(Transform root, List<Vector3> line)
    {
        GameObject[] kinds = System.Array.ConvertAll(new[] { 0, 1, 2, 3, 4 }, k => Tree(k, Generated));
        var random = new System.Random(3);
        for (int tries = 0, placed = 0; tries < 4000 && placed < 350; tries++)
        {
            Vector3 at = line[random.Next(line.Count)] + Quaternion.Euler(0f, random.Next(360), 0f) * Vector3.forward * (18f + 45f * (float)random.NextDouble());
            bool clear = true;
            foreach (Vector3 p in line) if ((p - at).sqrMagnitude < 18f * 18f) { clear = false; break; }
            if (!clear) continue;
            Transform tree = ((GameObject)PrefabUtility.InstantiatePrefab(kinds[random.Next(kinds.Length)], root)).transform;
            tree.SetPositionAndRotation(at + Vector3.down * 0.1f, Quaternion.Euler(0f, random.Next(360), 0f));
            tree.localScale = Vector3.one * (0.8f + 0.5f * (float)random.NextDouble());
            placed++;
        }
    }

    static Material Textured(string name, int width, int height, float smoothness, System.Func<int, int, float, Color> pixel)
    {
        var random = new System.Random(1);
        var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++) tex.SetPixel(x, y, pixel(x, y, (float)random.NextDouble()));
        string path = $"{Generated}/{name}.png";
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.anisoLevel = 16;
        importer.wrapMode = TextureWrapMode.Repeat;
        importer.SaveAndReimport();
        Material m = Paint(name, Color.white, smoothness);
        m.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        return m;
    }
}
