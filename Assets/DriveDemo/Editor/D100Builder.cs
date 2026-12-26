using System.Collections.Generic;
using System.IO;
using Rosel.VehicleDynamics.DriveDemo;
using UnityEditor;
using UnityEngine;

/// <summary>D-100 state road from Yeniçağa towards Gerede: 6.8 km built from open map data (see Tools/d100).
/// Real: road line, carriageway spacing, terrain, satellite colours, building outlines.
/// From summer 2016 footage: guard rails, ripe fields, bushes. Estimated: lane and shoulder widths, markings, banking, trees.</summary>
public static partial class DriveDemoScene
{
    const string D100Data = "Assets/D100/Data", D100Generated = "Assets/D100/Generated";
    public const string D100Path = "Assets/D100/D100.unity";
    const float StartX = -2550f;                                  // east of the junction with the Çaycuma road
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
        Set(road, ("data", AssetDatabase.LoadAssetAtPath<TextAsset>(D100Data + "/d100.bytes")));
        Transform root = road.transform;

        using var file = new BinaryReader(File.OpenRead(D100Data + "/scenery.bytes"));
        Material far = FarLand(root, file);
        int count = file.ReadInt32();
        var trees = new Vector3[count];                           // x, z, size
        for (int i = 0; i < count; i++) trees[i] = new Vector3(file.ReadSingle(), file.ReadSingle(), file.ReadSingle());
        NearLand(root, road, trees);
        Skirt(root, road, far);
        Houses(root, road, file);
        Carriageways(root, road);
        Rails(root, road);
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
        var vertices = new Vector3[columns * rows];
        var uv = new Vector2[columns * rows];
        for (int j = 0; j < rows; j++)
            for (int i = 0; i < columns; i++)
            {
                var p = new Vector2(x0 + i * cell, z0 + j * cell);
                float h = file.ReadSingle();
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
        Material m = PaintIn(D100Generated, "FarLand", new Color(1.5f, 1.5f, 1.5f), 0f);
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

    /// <summary>Repeating noise with large and small patches, 0..1.</summary>
    static float Patches(int x, int y, int size)
    {
        float sum = 0f, weight = 0f;
        for (int cells = 4, k = 0; cells <= 64; cells *= 2, k++)
        {
            float u = (float)x / size * cells, v = (float)y / size * cells, a = u / cells, b = v / cells, w = 1f / (1f + 0.5f * k);
            // Four shifted copies blended across the tile: no seams
            float n10 = Mathf.PerlinNoise(u + 109f - cells, v + 109f), n01 = Mathf.PerlinNoise(u + 109f, v + 109f - cells), n11 = Mathf.PerlinNoise(u + 109f - cells, v + 109f - cells),
                n00 = Mathf.PerlinNoise(u + 109f, v + 109f);
            float n = Mathf.Lerp(Mathf.Lerp(n00, n10, a), Mathf.Lerp(n01, n11, a), b);
            sum += w * n;
            weight += w;
        }
        return Mathf.Clamp01(0.5f + 3.5f * (sum / weight - 0.5f));
    }

    static void NearLand(Transform root, HillRoad road, Vector3[] trees)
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
                float h = (float)road.Height(x, z) - dip;
                metres[j, i] = h;
                low = Mathf.Min(low, h);
                high = Mathf.Max(high, h);
            }
        for (int j = 0; j < n; j++) for (int i = 0; i < n; i++) metres[j, i] = (metres[j, i] - low) / (high - low);

        string path = D100Generated + "/NearLand.asset";
        AssetDatabase.DeleteAsset(path);
        var land = new TerrainData { heightmapResolution = n, alphamapResolution = a, baseMapResolution = 1024 };
        land.size = new Vector3(Near.width, high - low, Near.height);
        AssetDatabase.CreateAsset(land, path);
        land.SetHeights(0, 0, metres);

        // The satellite picture gives the colour (10 m per pixel), two fine textures mixed in give the detail near the car
        Texture2D picture = Satellite("near");
        Material soil = Textured("D100Soil", 512, 512, 0f, (x, y, noise) => new Color(0.66f, 0.53f, 0.29f) * (0.5f + 0.6f * Patches(x, y, 512) + 0.35f * noise));
        Material grass = Textured("D100Grass", 512, 512, 0f, (x, y, noise) => new Color(0.27f, 0.31f, 0.15f) * (0.3f + Patches(x, y, 512) + 0.4f * noise));
        land.terrainLayers = new[]
        {
            Layer("Satellite", picture, new Vector2(Near.width, Near.height), 1.6f),
            Layer("Soil", (Texture2D)soil.mainTexture, Vector2.one * 23f, 1f), Layer("Grass", (Texture2D)grass.mainTexture, Vector2.one * 17f, 1f)
        };
        var mix = new float[a, a, 3];
        for (int j = 0; j < a; j++)
            for (int i = 0; i < a; i++)
            {
                Color c = picture.GetPixelBilinear((i + 0.5f) / a, (j + 0.5f) / a);
                float green = Mathf.Clamp01(0.5f + 12f * (c.g - c.r));
                mix[j, i, 0] = 0.55f;
                mix[j, i, 1] = 0.45f * (1f - green);
                mix[j, i, 2] = 0.45f * green;
            }
        land.SetAlphamaps(0, 0, mix);

        land.treePrototypes = new[] { new TreePrototype { prefab = Tree(0) }, new TreePrototype { prefab = Tree(1) }, new TreePrototype { prefab = Tree(2) } };
        var bushes = new System.Random(8);                        // beside the road, 3 to 9 m behind the rail
        var all = new List<Vector3>(trees);
        for (int i = 2; i + 2 < road.Count; i++)
            foreach (int side in new[] { -1, 1 })
                if (bushes.NextDouble() < 0.35)
                {
                    Vector3 p = road.Beside(i, side * (road.HalfGap(i) + 9f + 6f * (float)bushes.NextDouble()));
                    all.Add(                                      // negative size: a bush
                        new Vector3(p.x, p.z, -0.5f - 0.7f * (float)bushes.NextDouble()));
                }
        trees = all.ToArray();
        var stand = new TreeInstance[trees.Length];
        for (int i = 0; i < trees.Length; i++)
        {
            float shade = 0.8f + 0.2f * Mathf.Repeat(trees[i].z * 37f, 1f);
            stand[i] = new TreeInstance
            {
                position = new Vector3((trees[i].x - Near.x) / Near.width, 0f, (trees[i].y - Near.y) / Near.height), prototypeIndex = trees[i].z < 0f ? 2 : i % 3 == 0 ? 1 : 0,
                widthScale = Mathf.Abs(trees[i].z), heightScale = Mathf.Abs(trees[i].z), rotation = trees[i].z * 50f, color = Color.white * shade, lightmapColor = Color.white
            };
        }
        land.SetTreeInstances(stand, true);

        GameObject o = Terrain.CreateTerrainGameObject(land);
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
        terrain.treeDistance = 3000f;
        terrain.treeBillboardDistance = 3000f;
        EditorUtility.SetDirty(land);
    }

    static TerrainLayer Layer(string name, Texture2D texture, Vector2 size, float brighter)
    {
        string path = $"{D100Generated}/{name}.terrainlayer";
        AssetDatabase.DeleteAsset(path);
        var layer = new TerrainLayer { diffuseTexture = texture, tileSize = size, smoothness = 0f, diffuseRemapMax = new Vector4(brighter, brighter, brighter, 1f) };
        AssetDatabase.CreateAsset(layer, path);
        return layer;
    }

    /// <summary>Kind 0: broad-leaved, kind 1: pine, about 8 m tall. Kind 2: bush, 1.5 m.</summary>
    static GameObject Tree(int kind)
    {
        var vertices = new List<Vector3>();
        var wood = new List<int>();
        var leaves = new List<int>();
        var random = new System.Random(5 + kind);
        void Blob(Vector3 at, Vector3 size, int around, int up, float rough, List<int> into, bool cone)
        {
            int first = vertices.Count;
            for (int j = 0; j <= up; j++)
                for (int i = 0; i <= around; i++)
                {
                    float v = (float)j / up, w = i % around * 2f * Mathf.PI / around, r = cone ? 1f - v : Mathf.Sin(Mathf.PI * v);
                    float bump = i == around ? 0f : rough * ((float)random.NextDouble() - 0.5f);
                    var p = new Vector3(Mathf.Cos(w) * (r + bump * r), cone ? v * 2f - 1f : -Mathf.Cos(Mathf.PI * v), Mathf.Sin(w) * (r + bump * r));
                    vertices.Add(i == around ? vertices[first + j * (around + 1)] : at + Vector3.Scale(p, size));
                }
            for (int j = 0; j < up; j++)
                for (int i = 0; i < around; i++)
                {
                    int q = first + j * (around + 1) + i;
                    into.AddRange(new[] { q, q + around + 1, q + 1, q + 1, q + around + 1, q + around + 2 });
                }
        }
        Blob(new Vector3(0f, kind == 2 ? 0f : 1.5f, 0f), kind == 2 ? Vector3.one * 0.1f : new Vector3(0.18f, 2.2f, 0.18f), 5, 1, 0f, wood, true);
        if (kind == 2)
        {
            Blob(new Vector3(0f, 0.6f, 0f), new Vector3(1.0f, 0.9f, 0.9f), 8, 5, 0.6f, leaves, false);
            Blob(new Vector3(0.8f, 0.4f, 0.3f), new Vector3(0.7f, 0.7f, 0.8f), 7, 4, 0.6f, leaves, false);
            Blob(new Vector3(-0.6f, 0.4f, -0.5f), new Vector3(0.8f, 0.6f, 0.7f), 7, 4, 0.6f, leaves, false);
        }
        else if (kind == 0)
        {
            Blob(new Vector3(0f, 4.8f, 0f), new Vector3(2.0f, 2.6f, 2.0f), 9, 6, 0.4f, leaves, false);
            Blob(new Vector3(1.1f, 3.9f, 0.5f), new Vector3(1.4f, 1.5f, 1.4f), 7, 5, 0.4f, leaves, false);
            Blob(new Vector3(-0.9f, 4.1f, -0.8f), new Vector3(1.5f, 1.6f, 1.4f), 7, 5, 0.4f, leaves, false);
        }
        else
            for (int k = 0; k < 4; k++)
                Blob(new Vector3(0f, 2.6f + 1.5f * k, 0f), new Vector3(2.0f - 0.42f * k, 1.4f, 2.0f - 0.42f * k), 9, 1, 0.35f, leaves, true);

        string name = kind == 0 ? "Broadleaf" : kind == 1 ? "Pine" : "Bush";
        var mesh = new Mesh { name = name, subMeshCount = 2 };
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, vertices.ConvertAll(v => new Vector2(v.x, v.y)));
        mesh.SetTriangles(wood, 0);
        mesh.SetTriangles(leaves, 1);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        AssetDatabase.DeleteAsset($"{D100Generated}/{name}.asset");
        AssetDatabase.CreateAsset(mesh, $"{D100Generated}/{name}.asset");
        Material bark = PaintIn(D100Generated, "Bark", new Color(0.22f, 0.17f, 0.12f), 0f),
            green = PaintIn(D100Generated, name + "Leaves", kind == 0 ? new Color(0.17f, 0.25f, 0.09f) : kind == 1 ? new Color(0.08f, 0.17f, 0.09f) : new Color(0.24f, 0.29f, 0.12f), 0f);
        bark.enableInstancing = green.enableInstancing = true;
        var o = new GameObject(name);
        o.AddComponent<MeshFilter>().sharedMesh = mesh;
        o.AddComponent<MeshRenderer>().sharedMaterials = new[] { bark, green };
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(o, $"{D100Generated}/{name}.prefab");
        Object.DestroyImmediate(o);
        return prefab;
    }

    /// <summary>Real outlines; walls and a low red roof are stand-ins.</summary>
    static void Houses(Transform root, HillRoad road, BinaryReader file)
    {
        var wall = (new List<Vector3>(), new List<int>());
        var roof = (new List<Vector3>(), new List<int>());
        int count = file.ReadInt32();
        for (int h = 0; h < count; h++)
        {
            float tall = file.ReadSingle();
            var p = new Vector2[file.ReadInt32()];
            Vector2 middle = Vector2.zero;
            float area = 0f, floor = float.MaxValue, top = float.MinValue;
            for (int i = 0; i < p.Length; i++) p[i] = new Vector2(file.ReadSingle(), file.ReadSingle());
            for (int i = 0; i < p.Length; i++)
            {
                Vector2 q = p[(i + 1) % p.Length];
                middle += p[i] / p.Length;
                area += p[i].x * q.y - q.x * p[i].y;
                float y = (float)road.Height(p[i].x, p[i].y);
                floor = Mathf.Min(floor, y - 0.5f);
                top = Mathf.Max(top, y + tall);
            }
            if (area > 0f) System.Array.Reverse(p);               // clockwise from above
            for (int i = 0; i < p.Length; i++)
            {
                Vector2 b = p[i], c = p[(i + 1) % p.Length];
                Quad(wall, new Vector3(b.x, floor, b.y), new Vector3(c.x, floor, c.y), new Vector3(b.x, top, b.y), new Vector3(c.x, top, c.y));
                int v = roof.Item1.Count;
                roof.Item1.AddRange(new[] { new Vector3(b.x, top, b.y), new Vector3(c.x, top, c.y), new Vector3(middle.x, top + 1.6f, middle.y) });
                roof.Item2.AddRange(new[] { v, v + 1, v + 2 });
            }
        }
        SaveMesh("House walls", root, PaintIn(D100Generated, "Wall", new Color(0.78f, 0.74f, 0.66f), 0.05f), wall.Item1.ToArray(), null, wall.Item2, true);
        SaveMesh("House roofs", root, PaintIn(D100Generated, "Roof", new Color(0.50f, 0.20f, 0.13f), 0.05f), roof.Item1.ToArray(), null, roof.Item2, true);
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
        // Across: 10 m from the inner to the outer edge. Along: 12 m with one 3 m dash
        Material tarmac = Textured("D100Road", 1024, 1024, 0.1f, (x, y, noise) =>
        {
            float at = (x + 0.5f) / 1024f * wide;
            bool Line(float where) => Mathf.Abs(at - where) < 0.075f;
            bool white = Line(HillRoad.InnerShoulder) || Line(HillRoad.InnerShoulder + 2f * HillRoad.Lane)
                || Line(HillRoad.InnerShoulder + HillRoad.Lane) && y < 256;
            float worn = 0f;                                      // wheel tracks are a little darker and smoother
            foreach (float lane in new[] { 0.5f, 1.5f })
                foreach (float wheel in new[] { -0.8f, 0.8f })
                    worn += Mathf.Exp(-Mathf.Pow((at - HillRoad.InnerShoulder - lane * HillRoad.Lane - wheel) / 0.35f, 2f));
            float patch = Mathf.PerlinNoise(x / 90f, 40f + 8f * Mathf.Cos(y * Mathf.PI / 512f)) - 0.5f;
            float g = white ? 0.66f + 0.12f * noise : 0.30f + 0.10f * (noise - 0.5f) + 0.05f * patch - 0.035f * worn;
            return new Color(g, g, g * 0.985f);
        });
        Material verge = Textured("D100Verge", 256, 256, 0f, (x, y, noise) => new Color(0.40f, 0.36f, 0.29f) * (0.6f + 0.8f * noise));
        Material median = Textured("D100Median", 256, 256, 0f, (x, y, noise) => new Color(0.40f, 0.36f, 0.22f) * (0.55f + 0.9f * noise));

        for (int from = 0; from < road.Count - 1; from += 100)
        {
            int to = Mathf.Min(from + 100, road.Count - 1);
            foreach (int side in new[] { -1, 1 })
            {
                Ribbon("Road", root, tarmac, road, from, to, side, i => road.HalfGap(i) - HillRoad.Lane - HillRoad.InnerShoulder, wide, 0f, 0f, 1f, 12f);
                Ribbon("Verge", root, verge, road, from, to, side, i => road.HalfGap(i) + HillRoad.Lane + HillRoad.OuterShoulder, 6.5f, 0f, -0.45f, 2f, 3f);
                Ribbon("Median", root, median, road, from, to, side, i => 0f, 0f, 0f, 0f, 1f, 3f);
            }
        }
    }

    /// <summary>A band beside the middle of the road, starting at a sideways distance; width 0 = as far as the tarmac.</summary>
    static void Ribbon(string name, Transform root, Material m, HillRoad road, int from, int to, int side,
        System.Func<int, float> start, float width, float liftIn, float liftOut, float across, float tile)
    {
        var vertices = new List<Vector3>();
        var uv = new List<Vector2>();
        var triangles = new List<int>();
        for (int i = from; i <= to; i++)
        {
            float near = start(i), far = width > 0f ? near + width : road.HalfGap(i) - HillRoad.Lane - HillRoad.InnerShoulder;
            vertices.Add(road.Beside(i, side * near) + Vector3.up * liftIn);
            vertices.Add(road.Beside(i, side * far) + Vector3.up * liftOut);
            float along = (float)(i * road.Spacing) / tile;
            uv.Add(new Vector2(0f, along));
            uv.Add(new Vector2(across, along));
            if (i == to) break;
            int v = 2 * (i - from);
            triangles.AddRange(side > 0 ? new[] { v, v + 2, v + 1, v + 1, v + 2, v + 3 } : new[] { v, v + 1, v + 2, v + 1, v + 3, v + 2 });
        }
        SaveMesh($"{name} {(side > 0 ? "east" : "west")}bound {from}", root, m, vertices.ToArray(), uv.ToArray(), triangles, false);
    }

    /// <summary>Steel guard rails along the outside and on both sides of the median, as on summer 2016 footage of this road.
    /// Assumed to run without gaps; heights and post spacing are estimates.</summary>
    static void Rails(Transform root, HillRoad road)
    {
        Material metal = PaintIn(D100Generated, "Steel", new Color(0.52f, 0.54f, 0.55f), 0.35f);
        metal.SetFloat("_Cull", 0f);                              // the rail is a single sheet, seen from both sides
        metal.doubleSidedGI = true;
        const int piece = 100;                                    // stations per mesh, so that hidden ones are not drawn
        for (int from = 0; from + 1 < road.Count; from += piece)
        {
            var steel = (new List<Vector3>(), new List<int>());
            foreach (int side in new[] { -1, 1 })
                foreach (bool outer in new[] { false, true })
                {
                    float Edge(int k) => side * (road.HalfGap(k) + (outer ? HillRoad.Lane + HillRoad.OuterShoulder + 0.5f : -HillRoad.Lane - HillRoad.InnerShoulder - 0.4f));
                    for (int i = from; i < Mathf.Min(from + piece, road.Count - 1); i++)
                    {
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
