using System.Collections.Generic;
using System.IO;
using Rosel.VehicleDynamics.DriveDemo;
using UnityEditor;
using UnityEngine;

/// <summary>D-100 state road from Yeniçağa towards Gerede: 6.8 km built from open map data (see Tools/d100).
/// Real: road line, carriageway spacing, terrain, satellite colours, what stands beside the road (RoadsideBuilder).
/// Noted by eye from street level pictures: rails, walls, kerbs, lamps, boards, planting (Tools/d100/observed.py). Estimated: lane and shoulder widths, markings, banking.</summary>
public static partial class DriveDemoScene
{
    const string D100Data = "Assets/D100/Data", D100Generated = "Assets/D100/Generated";
    public const string D100Path = "Assets/D100/D100.unity";
    const float StartX = -3250f;                                  // before the crossroads with the D750
    static readonly Rect Near = new Rect(-3700f, -1500f, 6800f, 3400f), FarArea = new Rect(-13000f, -9000f, 26000f, 18000f);

    [MenuItem("Rosel/Build D-100 Scene")]
    public static void BuildD100()
    {
        Directory.CreateDirectory(D100Generated);
        Build(D100Path, D100, 14000f);
    }

    static void PlaceOnRoad(Transform car, HillRoad road)
    {
        int i = 0;
        while (road.Middle(i).x < StartX) i++;
        Vector2 a = road.Ahead(i);
        car.SetPositionAndRotation(road.Beside(i, road.HalfGap(i) + HillRoad.Lane / 2f), Quaternion.LookRotation(new Vector3(a.x, 0f, a.y)));
    }

    static void D100()
    {
        var road = new GameObject("D-100").AddComponent<HillRoad>();
        Set(road, ("data", AssetDatabase.LoadAssetAtPath<TextAsset>(D100Data + "/d100.bytes")),
            ("joining", AssetDatabase.LoadAssetAtPath<TextAsset>(D100Data + "/sideroads.bytes")));
        Transform root = road.transform;

        using var file = new BinaryReader(File.OpenRead(D100Data + "/scenery.bytes"));
        Material far = FarLand(root, file);
        NearLand(root, road);
        Skirt(root, road, far);
        Carriageways(root, road);
        Roadside(root, road);
        Rails(root, road);
        Kerbs(root, road);
        Furniture(root, road);
        Set(root.gameObject.AddComponent<RoadsideGrass>(), ("road", road), ("tuft", Cards(D100Generated + "/Tuft.asset", 3, 1f, 1f, 0f, 1f, 1f)),
            ("material", Leafy(D100Generated, "DryGrass", "Grass.png", new Color(0.52f, 0.67f, 0.42f), 0.05f, 0.6f, 150f)));
    }

    static Texture2D Satellite(string name)
    {
        string path = $"{D100Data}/{name}.jpg";
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.maxTextureSize = 4096;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.wrapMode = TextureWrapMode.Repeat;              // the terrain shader uses the first layer's setting for all layers
        importer.anisoLevel = 8;
        importer.isReadable = true;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    /// <summary>Hills around the detailed area, up to 13 km away, from the same height data.</summary>
    static Material FarLand(Transform root, BinaryReader file)
    {
        int columns = file.ReadInt32(), rows = file.ReadInt32();
        float x0 = file.ReadSingle(), z0 = file.ReadSingle(), cell = file.ReadSingle();
        (farX, farZ, farCell, farHeight) = (x0, z0, cell, new float[rows, columns]);
        var vertices = new Vector3[columns * rows];
        var uv = new Vector2[columns * rows];
        for (int j = 0; j < rows; j++)
            for (int i = 0; i < columns; i++)
            {
                var p = new Vector2(x0 + i * cell, z0 + j * cell);
                float h = farHeight[j, i] = file.ReadSingle();
                bool hidden = Inside(p, 101f);                    // the rim stays level with the detailed terrain
                vertices[j * columns + i] = new Vector3(p.x, hidden ? h - 30f : h - 1f, p.y);
                uv[j * columns + i] = new Vector2((p.x - FarArea.x) / FarArea.width, (p.y - FarArea.y) / FarArea.height);
            }
        bool Inside(Vector2 v, float rim) => v.x > Near.xMin + rim && v.x < Near.xMax - rim && v.y > Near.yMin + rim && v.y < Near.yMax - rim;
        Vector2 Flat(Vector3 v) => new Vector2(v.x, v.z);
        var triangles = new List<int>();
        for (int j = 0; j + 1 < rows; j++)
            for (int i = 0; i + 1 < columns; i++)
            {
                int v = j * columns + i;
                if (Inside(Flat(vertices[v]), 205f) && Inside(Flat(vertices[v + columns + 1]), 205f)) continue;
                triangles.AddRange(new[] { v, v + columns, v + 1, v + 1, v + columns, v + columns + 1 });
            }
        Material m = PaintIn(D100Generated, "FarLand", new Color(0.60f, 0.80f, 0.47f), 0f);
        m.mainTexture = Satellite("far");
        SaveMesh("Far land", root, m, vertices, uv, triangles, false);
        return m;
    }

    /// <summary>A wall down from the rim of the detailed terrain: closes the gaps to the coarser land outside.</summary>
    static void Skirt(Transform root, HillRoad road, Material m)
    {
        var at = new List<Vector3>();
        var triangles = new List<int>();
        var corners = new[] { new Vector2(Near.xMin, Near.yMin), new Vector2(Near.xMin, Near.yMax), new Vector2(Near.xMax, Near.yMax), new Vector2(Near.xMax, Near.yMin) };
        for (int side = 0; side < 4; side++)
            for (int i = 0; i < 200; i++)
            {
                Vector2 a = Vector2.Lerp(corners[side], corners[(side + 1) % 4], i / 200f), b = Vector2.Lerp(corners[side], corners[(side + 1) % 4], (i + 1) / 200f);
                var p = new Vector3(a.x, (float)road.Height(a.x, a.y) + 0.1f, a.y);
                var q = new Vector3(b.x, (float)road.Height(b.x, b.y) + 0.1f, b.y);
                Quad((at, triangles), p + Vector3.down * 40f, q + Vector3.down * 40f, p, q);
                Quad((at, triangles), q + Vector3.down * 40f, p + Vector3.down * 40f, q, p);
            }
        var uv = at.ConvertAll(v => new Vector2((v.x - FarArea.x) / FarArea.width, (v.z - FarArea.y) / FarArea.height));
        SaveMesh("Skirt", root, m, at.ToArray(), uv.ToArray(), triangles, false);
    }

    static void NearLand(Transform root, HillRoad road)
    {
        const int n = 2049, a = 1024;
        var metres = new float[n, n];
        float low = float.MaxValue, high = float.MinValue;
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                double x = Near.x + Near.width * i / (n - 1), z = Near.y + Near.height * j / (n - 1);
                road.Locate(x, z, out int k, out double t, out double d);
                float over = Mathf.Abs((float)d) - road.HalfGap(k) - HillRoad.Lane - HillRoad.OuterShoulder;
                // Under the road strips the terrain dips, so that it never pokes through
                float dip = t < -1 || t > 2 ? 0f : 0.35f * Mathf.Clamp01((6f - over) / 2f);
                dip = Mathf.Max(dip, 0.35f * Mathf.Clamp01(1f - (float)road.ToSideRoad(x, z, out _) / 2.5f));
                float h = (float)road.Height(x, z) - dip;
                metres[j, i] = h;
                low = Mathf.Min(low, h);
                high = Mathf.Max(high, h);
            }
        for (int j = 0; j < n; j++) for (int i = 0; i < n; i++) metres[j, i] = (metres[j, i] - low) / (high - low);

        string path = D100Generated + "/NearLand.asset";
        AssetDatabase.DeleteAsset(path);
        var ground = new TerrainData { heightmapResolution = n, alphamapResolution = a, baseMapResolution = 1024 };
        ground.size = new Vector3(Near.width, high - low, Near.height);
        AssetDatabase.CreateAsset(ground, path);
        ground.SetHeights(0, 0, metres);

        // The satellite picture gives the colour (10 m per pixel), two fine textures mixed in give the detail near the car
        Texture2D picture = Satellite("near");
        ground.terrainLayers = new[]
        {
            Layer("Satellite", picture, new Vector2(Near.width, Near.height), new Color(0.47f, 0.67f, 0.34f)),
            Layer("Soil", Picture("Field.jpg"), Vector2.one * 3.1f, new Color(0.46f, 0.58f, 0.36f), Picture("FieldNormal.png", normal: true)),
            Layer("Grass", Picture("Meadow.jpg"), Vector2.one * 7f, new Color(0.54f, 0.68f, 0.44f), Picture("MeadowNormal.png", normal: true)),
            Layer("Stubble", Picture("Stubble.jpg"), Vector2.one * 41f, new Color(0.50f, 0.68f, 0.37f), Picture("StubbleNormal.png", normal: true))
        };
        var mix = new float[a, a, 4];
        for (int j = 0; j < a; j++)
            for (int i = 0; i < a; i++)
            {
                Color c = picture.GetPixelBilinear((i + 0.5f) / a, (j + 0.5f) / a);
                float green = Mathf.Clamp01(0.5f + 12f * (c.g - c.r));
                mix[j, i, 0] = 0.40f;
                mix[j, i, 1] = 0.28f * (1f - green);
                mix[j, i, 2] = 0.28f * green;
                mix[j, i, 3] = 0.32f;
            }
        ground.SetAlphamaps(0, 0, mix);

        GameObject o = Terrain.CreateTerrainGameObject(ground);
        o.name = "Near land";
        Object.DestroyImmediate(o.GetComponent<TerrainCollider>());
        o.transform.SetParent(root, false);
        o.transform.position = new Vector3(Near.x, low, Near.y);
        var terrain = o.GetComponent<Terrain>();
        terrain.materialTemplate = new Material(Shader.Find("Universal Render Pipeline/Terrain/Lit"));
        AssetDatabase.DeleteAsset(D100Generated + "/Land.mat");
        AssetDatabase.CreateAsset(terrain.materialTemplate, D100Generated + "/Land.mat");
        terrain.drawInstanced = true;
        terrain.heightmapPixelError = 4f;
        terrain.basemapDistance = 20000f;                         // the simplified far material shows up white
        land = terrain;
        EditorUtility.SetDirty(ground);
    }

    static TerrainLayer Layer(string name, Texture2D texture, Vector2 size, Color tint, Texture2D normal = null)
    {
        string path = $"{D100Generated}/{name}.terrainlayer";
        AssetDatabase.DeleteAsset(path);
        var layer = new TerrainLayer { diffuseTexture = texture, normalMapTexture = normal, tileSize = size,
            smoothness = 0f, smoothnessSource = TerrainLayerSmoothnessSource.Constant,       // else opaque pictures shine like a mirror
            diffuseRemapMax = new Vector4(tint.r, tint.g, tint.b, 1f) };
        AssetDatabase.CreateAsset(layer, path);
        return layer;
    }

    // Columns of Trees.png: fir, fir, pine, broad-leaved, broad-leaved, bush, poplar. Share of the column used, and height of the tree in m
    static readonly (float wide, float high, float metres)[] Kinds =
        { (0.68f, 0.988f, 15f), (0.895f, 0.988f, 13f), (0.748f, 0.988f, 11f), (0.953f, 0.511f, 7.5f), (0.953f, 0.318f, 6.5f), (0.953f, 0.316f, 2.4f), (0.594f, 0.988f, 14f) };

    static GameObject Tree(int kind, string folder)
    {
        (float wide, float high, float metres) = Kinds[kind];
        float middle = (kind + 0.5f) / Kinds.Length, half = 0.5f * wide / Kinds.Length;
        string name = "Tree " + kind;
        Mesh mesh = Cards($"{folder}/{name}.asset", 3, metres * 0.5f * wide / high, metres, middle - half, middle + half, high);
        var o = new GameObject(name);
        o.AddComponent<MeshFilter>().sharedMesh = mesh;
        o.AddComponent<MeshRenderer>().sharedMaterial = Leafy(folder, "Trees", "Trees.png", new Color(0.72f, 0.80f, 0.70f), 0.006f, 0.5f, 0f);
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(o, $"{folder}/{name}.prefab");
        Object.DestroyImmediate(o);
        return prefab;
    }

    static void Quad((List<Vector3> at, List<int> triangles) m, Vector3 a, Vector3 b, Vector3 aTop, Vector3 bTop)
    {
        int v = m.at.Count;
        m.at.AddRange(new[] { a, b, aTop, bTop });
        m.triangles.AddRange(new[] { v, v + 1, v + 2, v + 1, v + 3, v + 2 });
    }

    static void Carriageways(Transform root, HillRoad road)
    {
        const float wide = 2f * HillRoad.Lane + HillRoad.InnerShoulder + HillRoad.OuterShoulder;
        Material tarmac = Scanned(D100Generated, "Road", "Road.png", "RoadNormal.png", -1f);     // 10 m across, 12 m along
        Material verge = Scanned(D100Generated, "Verge", "Gravel.jpg", "GravelNormal.png", 0.05f);
        Material median = Scanned(D100Generated, "Median", "Meadow.jpg", "MeadowNormal.png", 0.05f);
        tarmac.color = new Color(0.74f, 0.74f, 0.75f);
        verge.color = new Color(0.78f, 0.78f, 0.76f);
        median.color = new Color(0.58f, 0.68f, 0.46f);
        Material sand = Scanned(D100Generated, "Sand", "Gravel.jpg", "GravelNormal.png", 0.05f);
        sand.color = new Color(0.86f, 0.83f, 0.78f);
        for (int from = 0, to; from < road.Count - 1; from = to)      // soil and grass between kerbs, sand between rails
        {
            HillRoad.Edge kind = road.EdgeAt(from, 1, false);
            for (to = from + 1; to < road.Count - 1 && to < from + 100 && road.EdgeAt(to, 1, false) == kind; to++) { }
            foreach (int side in new[] { -1, 1 })
                Ribbon("Median", root, kind == HillRoad.Edge.Steel ? sand : median, road, from, to, side, i => 0f, 0f, 0f, 0f, 1f, 2f);
        }

        for (int from = 0; from < road.Count - 1; from += 100)
        {
            int to = Mathf.Min(from + 100, road.Count - 1);
            foreach (int side in new[] { -1, 1 })
            {
                Ribbon("Road", root, tarmac, road, from, to, side, i => road.HalfGap(i) - HillRoad.Lane - HillRoad.InnerShoulder, wide, 0f, 0f, 1f, 12f);
                Ribbon("Verge", root, verge, road, from, to, side, i => road.HalfGap(i) + HillRoad.Lane + HillRoad.OuterShoulder, 6.5f, 0f, -0.45f, 3f, 2.2f, 5);     // in pieces, or it hangs above hollow ground
            }
        }
    }

    /// <summary>A band beside the middle of the road, starting at a sideways distance; width 0 = as far as the tarmac.</summary>
    static void Ribbon(string name, Transform root, Material m, HillRoad road, int from, int to, int side,
        System.Func<int, float> start, float width, float liftIn, float liftOut, float across, float tile, int pieces = 1)
    {
        var vertices = new List<Vector3>();
        var uv = new List<Vector2>();
        var triangles = new List<int>();
        for (int i = from; i <= to; i++)
        {
            float near = start(i), far = width > 0f ? near + width : road.HalfGap(i) - HillRoad.Lane - HillRoad.InnerShoulder;
            float along = (float)(i * road.Spacing) / tile;
            for (int k = 0; k <= pieces; k++)
            {
                float share = (float)k / pieces;
                vertices.Add(road.Beside(i, side * Mathf.Lerp(near, far, share)) + Vector3.up * Mathf.Lerp(liftIn, liftOut, share));
                uv.Add(new Vector2(across * share, along));
                if (i == to || k == pieces) continue;
                int v = (pieces + 1) * (i - from) + k, w = v + pieces + 1;
                triangles.AddRange(side > 0 ? new[] { v, w, v + 1, v + 1, w, w + 1 } : new[] { v, v + 1, w, v + 1, w + 1, w });
            }
        }
        SaveMesh($"{name} {(side > 0 ? "east" : "west")}bound {from}", root, m, vertices.ToArray(), uv.ToArray(), triangles, false);
    }

    /// <summary>Steel guard rails along the outside and on both sides of the median, where they stand on the real road.
    /// Open where a side road joins; heights and post spacing are estimates.</summary>
    static void Rails(Transform root, HillRoad road)
    {
        Material metal = PaintIn(D100Generated, "Steel", new Color(0.20f, 0.19f, 0.17f), 0.12f);
        metal.SetFloat("_Metallic", 0.2f);
        metal.SetFloat("_Cull", 0f);                              // the rail is a single sheet, seen from both sides
        metal.doubleSidedGI = true;
        const int piece = 100;                                    // stations per mesh, so that hidden ones are not drawn
        for (int from = 0; from + 1 < road.Count; from += piece)
        {
            var steel = (new List<Vector3>(), new List<int>());
            foreach (int side in new[] { -1, 1 })
                foreach (bool outer in new[] { false, true })
                {
                    float Edge(int k) => side * (road.HalfGap(k) + (outer ? HillRoad.OuterRail : HillRoad.InnerRail));
                    for (int i = from; i < Mathf.Min(from + piece, road.Count - 1); i++)
                    {
                        if (road.EdgeAt(i, side, outer) != HillRoad.Edge.Steel) continue;
                        if (road.RailOpen(i, 0f, side, outer) || road.RailOpen(i, 0.5f, side, outer) || road.RailOpen(i, 0.99f, side, outer)) continue;
                        Vector3 a = road.Beside(i, Edge(i)), b = road.Beside(i + 1, Edge(i + 1)), ahead = (b - a).normalized;
                        Vector3 away = Vector3.Cross(Vector3.up, ahead) * (outer ? side : -side) * 0.06f;   // from the traffic
                        float[] y = { 0.45f, 0.53f, 0.60f, 0.67f, 0.75f }, push = { 0f, -1f, 0f, -1f, 0f }; // W shape towards the traffic
                        for (int k = 0; k < 4; k++)
                        {
                            Vector3 low = Vector3.up * y[k] + away * push[k], high = Vector3.up * y[k + 1] + away * push[k + 1];
                            Quad(steel, a + low, b + low, a + high, b + high);
                        }
                        foreach (float t in new[] { 0f, 0.5f })
                        {
                            Vector3 at = Vector3.Lerp(a, b, t) - Vector3.up * 0.3f + away * 1.5f;
                            Vector3 r = Vector3.Cross(Vector3.up, ahead) * 0.05f, f = ahead * 0.05f, up = Vector3.up;
                            Vector3[] c = { at - r - f, at - r + f, at + r + f, at + r - f };
                            for (int k = 0; k < 4; k++) Quad(steel, c[(k + 1) % 4], c[k], c[(k + 1) % 4] + up, c[k] + up);
                        }
                    }
                }
            SaveMesh($"Guard rails {from}", root, metal, steel.Item1.ToArray(), null, steel.Item2, true, true);
        }
    }

    static Material PaintIn(string folder, string name, Color color, float smoothness)
    {
        string path = $"{folder}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) AssetDatabase.CreateAsset(m = new Material(Shader.Find("Universal Render Pipeline/Lit")), path);
        m.color = color;
        m.SetFloat("_Smoothness", smoothness);
        EditorUtility.SetDirty(m);
        return m;
    }

    static void SaveMesh(string name, Transform root, Material material, Vector3[] vertices, Vector2[] uv, List<int> triangles, bool shadows, bool compress = false)
    {
        var mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32, vertices = vertices };
        if (uv != null) mesh.uv = uv;
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        if (compress) MeshUtility.SetMeshCompression(mesh, ModelImporterMeshCompression.Medium);   // within about 1 cm
        string path = $"{D100Generated}/{name}.asset";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(mesh, path);
        var o = new GameObject(name);
        o.transform.SetParent(root, false);
        o.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer r = o.AddComponent<MeshRenderer>();
        r.sharedMaterial = material;
        if (!shadows) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        o.isStatic = true;
    }
}
