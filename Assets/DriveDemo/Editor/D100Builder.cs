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
    // Which piece of the road is being built: the values of the first one, changed by BuildGerede
    static string D100Data = "Assets/D100/Data", D100Generated = "Assets/D100/Generated";
    static bool second;
    public const string D100Path = "Assets/D100/D100.unity";
    static float StartX = -6900f;                                 // west of Yeniçağa, towards the town
    static Rect Near = new Rect(-7300f, -2100f, 10400f, 4000f), FarArea = new Rect(-13000f, -9000f, 26000f, 18000f);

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
        if (second) Set(road, ("town", GeredeTown));
        TownArea = road.Town;
        Transform root = road.transform;
        shining.Clear();

        using var file = new BinaryReader(File.OpenRead(D100Data + "/scenery.bytes"));
        var watch = System.Diagnostics.Stopwatch.StartNew();
        void Lap(string part) { Debug.Log($"Built {part} in {watch.Elapsed.TotalSeconds:0.0} s"); watch.Restart(); }
        Material far = FarLand(root, file);
        Lap("FarLand");
        NearLand(root, road);
        Lap("NearLand");
        Skirt(root, road, far);
        Lap("Skirt");
        Water(root);
        Lap("Water");
        Carriageways(root, road);
        Lap("Carriageways");
        Roadside(root, road);
        Lap("Roadside");
        Rails(root, road);
        Lap("Rails");
        Kerbs(root, road);
        Lap("Kerbs");
        Furniture(root, road);
        Lap("Furniture");
        Lawn(root, road);
        Lap("Lawn");
        Town(root, road);
        Lap("Town");
        Meadows(root, road);
        Lap("Meadows");
        Barriers(root, road);
        Mirror(root);
        Lap("Barriers");
    }

    static Texture2D Satellite(string file, bool colour)
    {
        string path = $"{D100Data}/{file}";
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        string before = EditorJsonUtility.ToJson(importer);
        importer.maxTextureSize = 4096;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.sRGBTexture = colour;
        importer.anisoLevel = 8;
        if (EditorJsonUtility.ToJson(importer) != before) importer.SaveAndReimport();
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
        Material m = Land();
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
        const int n = 2049, tiles = 2;                            // side by side from west to east
        var metres = new float[tiles][,];
        float low = float.MaxValue, high = float.MinValue;
        for (int tile = 0; tile < tiles; tile++)
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                metres[tile] ??= new float[n, n];
                double x = Near.x + Near.width / tiles * (tile + i / (n - 1.0)), z = Near.y + Near.height * j / (n - 1);
                road.Locate(x, z, out int k, out double t, out double d);
                float over = Mathf.Abs((float)d) - road.HalfGap(k) - HillRoad.Lane - HillRoad.OuterShoulder;
                // Under the road strips the terrain dips, so that it never pokes through
                float dip = t < -1 || t > 2 ? 0f : 0.35f * Mathf.Clamp01((6f - over) / 2f);
                dip = Mathf.Max(dip, 0.35f * Mathf.Clamp01(1f - (float)road.ToSideRoad(x, z, out _) / 2.5f));
                float h = (float)road.Height(x, z) - dip;
                metres[tile][j, i] = h;
                low = Mathf.Min(low, h);
                high = Mathf.Max(high, h);
            }
        land = new Terrain[tiles];
        AssetDatabase.DeleteAsset(D100Generated + "/NearLand.asset");
        for (int tile = 0; tile < tiles; tile++)
        {
            for (int j = 0; j < n; j++) for (int i = 0; i < n; i++) metres[tile][j, i] = (metres[tile][j, i] - low) / (high - low);
            string path = $"{D100Generated}/NearLand {tile}.asset";
            AssetDatabase.DeleteAsset(path);
            var ground = new TerrainData { heightmapResolution = n, alphamapResolution = 16, baseMapResolution = 16 };
            ground.size = new Vector3(Near.width / tiles, high - low, Near.height);
            AssetDatabase.CreateAsset(ground, path);
            ground.SetHeights(0, 0, metres[tile]);

            GameObject o = Terrain.CreateTerrainGameObject(ground);
            o.name = "Near land " + tile;
            Object.DestroyImmediate(o.GetComponent<TerrainCollider>());
            o.transform.SetParent(root, false);
            o.transform.position = new Vector3(Near.x + tile * Near.width / tiles, low, Near.y);
            var terrain = land[tile] = o.GetComponent<Terrain>();
            terrain.materialTemplate = Land();
            terrain.drawInstanced = false;                        // Rosel/Land is a plain shader
            terrain.heightmapPixelError = 4f;
            terrain.basemapDistance = 20000f;                     // the simplified far material shows up white
            terrain.allowAutoConnect = true;                      // no cracks between the tiles
            EditorUtility.SetDirty(ground);
        }
    }

    /// <summary>Lakes: outline from the map, level from the height data.</summary>
    static void Water(Transform root)
    {
        using var file = new BinaryReader(File.OpenRead(D100Data + "/water.bytes"));
        AssetDatabase.DeleteAsset(D100Generated + "/Water.mat");
        shores.Clear();
        for (int n = file.ReadInt32(); n > 0; n--)
        {
            float level = file.ReadSingle();
            var at = new Vector3[file.ReadInt32()];
            var triangles = new List<int>(new int[file.ReadInt32()]);
            var uv = new Vector2[at.Length];
            for (int k = 0; k < at.Length; k++)
            {
                float x = file.ReadSingle(), z = file.ReadSingle();
                at[k] = new Vector3(x, level, z);
                uv[k] = new Vector2(x, z) / 9f;
            }
            for (int k = 0; k < triangles.Count; k++) triangles[k] = file.ReadInt32();
            for (int k = 0; k < triangles.Count; k += 3)                                // seen from above
                if (Vector3.Cross(at[triangles[k + 1]] - at[triangles[k]], at[triangles[k + 2]] - at[triangles[k]]).y < 0f)
                    (triangles[k], triangles[k + 1]) = (triangles[k + 1], triangles[k]);
            shores.Add((level, System.Array.ConvertAll(at, p => new Vector2(p.x, p.z))));
            SaveMesh("Water " + n, root, Lake(n, shores[^1].line), at, uv, triangles, false);
        }
    }

    /// <summary>One material for the terrain and the hills around it.</summary>
    static Material Land()
    {
        string path = D100Generated + "/Land.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) AssetDatabase.CreateAsset(m = new Material(Shader.Find("Rosel/Land")), path);
        m.shader = Shader.Find("Rosel/Land");
        foreach (var (name, area) in new[] { ("Near", Near), ("Far", FarArea) })
        {
            m.SetTexture($"_{name}Map", Satellite(name.ToLowerInvariant() + ".jpg", true));
            m.SetTexture($"_{name}Cover", Satellite(name.ToLowerInvariant() + "_cover.png", false));
            m.SetVector($"_{name}Area", new Vector4(area.x, area.y, area.width, area.height));
        }
        m.SetColor("_Tint", new Color(0.70f, 0.735f, 0.60f))   /* the pictures of the road are from June, greener than the map */;
        m.SetTexture("_Grass", Picture("Meadow.jpg"));
        m.SetTexture("_GrassNormal", Picture("MeadowNormal.png", normal: true));
        m.SetTexture("_Soil", Picture("Field.jpg"));
        m.SetTexture("_Gravel", Picture("Gravel.jpg"));
        EditorUtility.SetDirty(m);
        return m;
    }

    /// <summary>Ground with the detail of the terrain, but a colour of its own: on the median the satellite only sees road.</summary>
    static Material OwnLand(string name, Color colour)
    {
        string path = $"{D100Generated}/{name}.mat";
        AssetDatabase.DeleteAsset(path);
        var m = new Material(Land());
        m.SetColor("_Own", colour);
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    // Columns of Trees.png (see Tools/art/build_plants.py): fir, fir, fir, broad-leaved, broad-leaved, bush, poplar. Share of the column used, and height of the tree in m
    static readonly (float wide, float high, float metres)[] Kinds =
        { (0.98f, 0.89f, 13f), (0.98f, 0.96f, 14f), (0.98f, 0.71f, 11f), (0.98f, 0.60f, 7.5f), (0.98f, 0.39f, 6.5f), (0.98f, 0.61f, 2.4f), (0.83f, 0.99f, 14f) };

    static GameObject Tree(int kind, string folder)
    {
        (float wide, float high, float metres) = Kinds[kind];
        float middle = (kind + 0.5f) / Kinds.Length, half = 0.5f * wide / Kinds.Length;
        string name = "Tree " + kind;
        Mesh mesh = Cards($"{folder}/{name}.asset", 3, metres * CardShape * wide / high, metres, middle - half, middle + half, high);
        var o = new GameObject(name);
        o.AddComponent<MeshFilter>().sharedMesh = mesh;
        o.AddComponent<MeshRenderer>().sharedMaterial = Leafy(folder, "Trees", "Trees.png", LeafTint, 0.006f, 0.5f, 0f);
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
        Material tarmac = Worn("Road", 1, new Color(0.285f, 0.275f, 0.272f), new Vector2(wide, 12f), 0.22f);
        Material verge = Scanned(D100Generated, "Verge", "Gravel.jpg", "GravelNormal.png", 0.05f);
        Material median = OwnLand("Median", new Color(0.225f, 0.245f, 0.105f, 0.5f));
        verge.color = new Color(0.86f, 0.82f, 0.76f);
        Material sand = OwnLand("Sand", new Color(0.36f, 0.30f, 0.215f, 1f));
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
        Material metal = PaintIn(D100Generated, "Steel", new Color(0.50f, 0.50f, 0.48f), 0.32f);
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

    /// <summary>Large things cut into square tiles, so that only those in view are drawn.</summary>
    static void SaveTiles(string name, Transform root, Material material, Faces3 f, bool shadows, float size = 400f)
    {
        AssetDatabase.DeleteAsset($"{D100Generated}/{name}.asset");
        var tiles = new SortedDictionary<(int, int), (Faces3 part, Dictionary<int, int> moved)>();
        for (int t = 0; t < f.Triangles.Count; t += 3)
        {
            Vector3 c = (f.At[f.Triangles[t]] + f.At[f.Triangles[t + 1]] + f.At[f.Triangles[t + 2]]) / 3f;
            var key = (Mathf.FloorToInt(c.x / size), Mathf.FloorToInt(c.z / size));
            if (!tiles.TryGetValue(key, out var tile)) tiles[key] = tile = (new Faces3(), new Dictionary<int, int>());
            for (int k = 0; k < 3; k++)
            {
                int old = f.Triangles[t + k];
                if (!tile.moved.TryGetValue(old, out int now))
                {
                    tile.moved[old] = now = tile.part.At.Count;
                    tile.part.At.Add(f.At[old]);
                    tile.part.Uv.Add(f.Uv[old]);
                }
                tile.part.Triangles.Add(now);
            }
        }
        foreach (var (key, tile) in tiles)
            SaveMesh($"{name} {key.Item1} {key.Item2}", root, material, tile.part.At.ToArray(), tile.part.Uv.ToArray(), tile.part.Triangles, shadows);
    }

    static void SaveMesh(string name, Transform root, Material material, Vector3[] vertices, Vector2[] uv, List<int> triangles, bool shadows, bool compress = false)
    {
        var mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32, vertices = vertices };
        if (uv != null) mesh.uv = uv;
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        if (compress) MeshUtility.SetMeshCompression(mesh, ModelImporterMeshCompression.Low);   // Medium moves corners by 3 cm: panes sink into walls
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
