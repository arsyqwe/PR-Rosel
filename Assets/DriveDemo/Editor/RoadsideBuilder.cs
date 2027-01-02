using System.Collections.Generic;
using System.IO;
using Rosel.VehicleDynamics.DriveDemo;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Villages, trees, side roads, filling station and signs of the D-100, from roadside.bytes (see Tools/d100/scenery.py).
/// Place, size and direction of buildings and place and height of trees are real; walls, roofs and kinds of tree are not.</summary>
public static partial class DriveDemoScene
{
    const float Storey = 2.9f, Bay = 3.2f;
    const int House = 0, Shed = 1, Mosque = 2, Barn = 3, BushKind = 5;

    static Terrain[] land;

    /// <summary>Height of the ground: drawn terrain near the road, the coarse land outside.</summary>
    static float Ground(HillRoad road, float x, float z)
    {
        if (Near.Contains(new Vector2(x, z))) 
        {
            Terrain tile = land[Mathf.Clamp((int)((x - Near.x) / Near.width * land.Length), 0, land.Length - 1)];
            return tile.SampleHeight(new Vector3(x, 0f, z)) + tile.transform.position.y;
        }
        float i = (x - farX) / farCell, j = (z - farZ) / farCell;
        int a = Mathf.Clamp((int)i, 0, farHeight.GetLength(1) - 2), b = Mathf.Clamp((int)j, 0, farHeight.GetLength(0) - 2);
        return Mathf.Lerp(Mathf.Lerp(farHeight[b, a], farHeight[b, a + 1], i - a), Mathf.Lerp(farHeight[b + 1, a], farHeight[b + 1, a + 1], i - a), j - b) - 1f;
    }

    static float[,] farHeight;
    static float farX, farZ, farCell;

    static void Roadside(Transform root, HillRoad road)
    {
        using var file = new BinaryReader(File.OpenRead(D100Data + "/roadside.bytes"));
        Trees(root, road, file);
        Buildings(root, road, file);
        for (int n = file.ReadInt32(); n > 0; n--) FillingStation(root, road, new Vector2(file.ReadSingle(), file.ReadSingle()));
        Signs(root, road, file);
    }

    // ---- trees -------------------------------------------------------------------------------------------------------

    sealed class Leaves
    {
        public readonly List<Vector3> At = new List<Vector3>(), Up = new List<Vector3>();
        public readonly List<Vector2> Uv = new List<Vector2>(), Sway = new List<Vector2>();   // sway: shade, height above the root
        public readonly List<int> Triangles = new List<int>();
    }

    static void Trees(Transform root, HillRoad road, BinaryReader file)
    {
        var random = new System.Random(8);
        var trees = new List<Vector4>();                          // x, z, height, kind
        for (int n = file.ReadInt32(); n > 0; n--) trees.Add(new Vector4(file.ReadSingle(), file.ReadSingle(), file.ReadSingle(), file.ReadSingle()));
        for (int i = 2; i + 2 < road.Count; i++)                  // low bushes behind the rail, which the tree map does not show
            foreach (int side in new[] { -1, 1 })
                if (random.NextDouble() < 0.45)
                {
                    Vector3 p = road.Beside(i, side * (road.HalfGap(i) + 9f + 9f * (float)random.NextDouble()));
                    if (road.ToSideRoad(p.x, p.z, out _) < 2.0 || side > 0 && p.x > -3245f && p.x < -3075f || side < 0 && p.x > -3360f && p.x < -3205f) continue;   // paved there
                    trees.Add(new Vector4(p.x, p.z, 0.8f + 1.5f * (float)random.NextDouble(), BushKind));
                }

        SeenTrees(road, trees);
        int real = trees.Count;
        using (var hills = new BinaryReader(File.OpenRead(D100Data + "/farforest.bytes")))      // forest on the hills around, as far as it can be seen
            for (int n = hills.ReadInt32(); n > 0; n--) trees.Add(new Vector4(hills.ReadSingle(), hills.ReadSingle(), hills.ReadSingle(), hills.ReadSingle()));

        var chunks = new Dictionary<Vector2Int, Leaves>();
        int index = 0;
        var close = new List<float>();                            // for the TreeField; the others become cards in fixed meshes
        foreach (Vector4 t in trees)
        {
            bool hill = index++ >= real;
            road.Locate(t.x, t.y, out _, out _, out double aside);
            if (!hill && Mathf.Abs((float)aside) < 260f)
            {
                close.AddRange(new[] { t.x, Ground(road, t.x, t.y) - 0.02f * t.z, t.y, t.z * (0.9f + 0.2f * (float)random.NextDouble()), t.w, 360f * (float)random.NextDouble() });
                continue;
            }
            float cell = hill ? 2500f : 500f;
            var key = new Vector2Int(Mathf.FloorToInt(t.x / cell) + (hill ? 1000 : 0), Mathf.FloorToInt(t.y / cell));
            if (!chunks.TryGetValue(key, out Leaves m)) chunks[key] = m = new Leaves();
            int kind = (int)t.w;
            (float wide, float high, _) = Kinds[kind];
            float middle = (kind + 0.5f) / Kinds.Length, half = 0.5f * wide / Kinds.Length;
            float width = t.z * CardShape * wide / high * (0.9f + 0.3f * (float)random.NextDouble()), turn = 180f * (float)random.NextDouble();
            var foot = new Vector3(t.x, Ground(road, t.x, t.y) - 0.1f, t.y);
            road.Locate(t.x, t.y, out _, out _, out double off);
            int cards = hill ? 1 : Mathf.Abs((float)off) < 250f ? 3 : 2;
            if (hill) turn = Mathf.Atan2(t.x - Mathf.Clamp(t.x, Near.xMin, Near.xMax), t.y - 200f) * Mathf.Rad2Deg + 30f * (float)random.NextDouble() - 15f;     // seen only from the road
            if (hill) width *= 1.5f;
            float shade = 0.78f + 0.40f * (float)random.NextDouble();
            for (int k = 0; k < cards; k++)
            {
                Quaternion q = Quaternion.Euler(0f, turn + 180f * k / cards, 0f);
                int v = m.At.Count;
                for (int c = 0; c < 4; c++)
                {
                    float side = c % 2 - 0.5f, y = c / 2;
                    m.At.Add(foot + q * new Vector3(side * width, y * t.z, 0f));
                    m.Up.Add((Vector3.up + q * new Vector3(side * 1.2f, 0f, 0f)).normalized);
                    m.Uv.Add(new Vector2(c % 2 == 0 ? middle - half : middle + half, y * high));
                    m.Sway.Add(new Vector2(shade, y * t.z));
                }
                m.Triangles.AddRange(new[] { v, v + 2, v + 1, v + 1, v + 2, v + 3 });
            }
        }
        Material leaves = Crowns("Trees");
        leaves.SetFloat("_Baked", 1f);
        PlantTrees(root, close);
        foreach (var (key, m) in chunks)
        {
            var mesh = new Mesh { name = $"Trees {key.x} {key.y}", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(m.At);
            mesh.SetNormals(m.Up);
            mesh.SetUVs(0, m.Uv);
            mesh.SetUVs(1, m.Sway);
            mesh.SetTriangles(m.Triangles, 0);
            Place(mesh, root, leaves, false).isStatic = false;           // farther than shadows reach
        }
    }

    /// <summary>Save a finished mesh and put it into the scene.</summary>
    static GameObject Place(Mesh mesh, Transform root, Material material, bool shadows)
    {
        string path = $"{D100Generated}/{mesh.name}.asset";
        mesh.RecalculateBounds();
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(mesh, path);
        var o = new GameObject(mesh.name);
        o.transform.SetParent(root, false);
        o.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = o.AddComponent<MeshRenderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        o.isStatic = true;
        return o;
    }

    // ---- buildings ---------------------------------------------------------------------------------------------------

    /// <summary>Flat-shaded faces of one material.</summary>
    sealed class Faces3
    {
        public readonly List<Vector3> At = new List<Vector3>();
        public readonly List<Vector2> Uv = new List<Vector2>();
        public readonly List<int> Triangles = new List<int>();

        /// <summary>Corners clockwise seen from outside.</summary>
        public void Add(Vector3[] corners, Vector2[] uv)
        {
            int v = At.Count;
            At.AddRange(corners);
            Uv.AddRange(uv);
            for (int k = 2; k < corners.Length; k++) Triangles.AddRange(new[] { v, v + k - 1, v + k });
        }

        /// <summary>Turned so that it faces away from a point inside; texture coordinates in metres / size.</summary>
        public void Outward(Vector3 inside, float size, Vector3 along, params Vector3[] corners)
        {
            Vector3 n = Vector3.Cross(corners[1] - corners[0], corners[2] - corners[0]);
            if (Vector3.Dot(n, corners[0] - inside) < 0f) { System.Array.Reverse(corners); n = -n; }
            Vector3 up = Vector3.Cross(along, n).normalized;
            if (up.y < 0f) up = -up;
            Add(corners, System.Array.ConvertAll(corners, c => new Vector2(Vector3.Dot(c - inside, along), Vector3.Dot(c - inside, up)) / size));
        }

        public void Box(Vector3 middle, Vector3 u, Vector3 v, float halfU, float halfV, float bottom, float top, float size)
        {
            Vector3 P(int a, int b, float y) { Vector3 p = middle + u * (a * halfU) + v * (b * halfV); p.y = y; return p; }
            Vector3 inside = middle;
            inside.y = (bottom + top) / 2f;
            Outward(inside, size, u, P(-1, -1, bottom), P(1, -1, bottom), P(1, -1, top), P(-1, -1, top));
            Outward(inside, size, u, P(-1, 1, bottom), P(1, 1, bottom), P(1, 1, top), P(-1, 1, top));
            Outward(inside, size, v, P(-1, -1, bottom), P(-1, 1, bottom), P(-1, 1, top), P(-1, -1, top));
            Outward(inside, size, v, P(1, -1, bottom), P(1, 1, bottom), P(1, 1, top), P(1, -1, top));
            Outward(inside, size, u, P(-1, -1, top), P(1, -1, top), P(1, 1, top), P(-1, 1, top));
        }

        public void Save(string name, Transform root, Material m)
        {
            if (At.Count > 0) SaveMesh(name, root, m, At.ToArray(), Uv.ToArray(), Triangles, true, true);
        }
    }

    /// <summary>The two maps (buildings, roads) disagree by some metres here and there.</summary>
    static bool OnRoad(HillRoad road, Vector3 middle, Vector3 u, float l, float w)
    {
        if (!Near.Contains(new Vector2(middle.x, middle.z))) return false;
        int hit = 0;
        for (int i = -2; i <= 2; i++)
            for (int j = -2; j <= 2; j++)
            {
                Vector3 p = middle + u * (0.45f * i * l) + new Vector3(-u.z, 0f, u.x) * (0.45f * j * w);
                if (road.ToSideRoad(p.x, p.z, out _) < -0.3) hit++;
            }
        return hit > 2;
    }

    static void Buildings(Transform root, HillRoad road, BinaryReader file)
    {
        // Paint of the houses (estimated): white, cream, yellow, salmon, pale green
        Color[] paints = { new Color(0.90f, 0.89f, 0.86f), new Color(0.88f, 0.80f, 0.64f), new Color(0.88f, 0.74f, 0.46f), new Color(0.84f, 0.60f, 0.48f), new Color(0.66f, 0.74f, 0.62f) };
        var walls = System.Array.ConvertAll(paints, _ => new Faces3());
        Faces3 bare = new Faces3(), tiles = new Faces3(), oldTiles = new Faces3(), metal = new Faces3(), lead = new Faces3();
        var random = new System.Random(5);
        float R(float a, float b) => a + (b - a) * (float)random.NextDouble();

        var all = new (Vector3 middle, float l, float w, Vector3 u, float tall, int kind)[file.ReadInt32()];
        for (int k = 0; k < all.Length; k++)
        {
            float x = file.ReadSingle(), z = file.ReadSingle(), half = file.ReadSingle(), other = file.ReadSingle(), ux = file.ReadSingle(), uz = file.ReadSingle();
            all[k] = (new Vector3(x, 0f, z), Mathf.Max(1.2f, half), Mathf.Max(1.2f, other), new Vector3(ux, 0f, uz), file.ReadSingle(), (int)file.ReadSingle());
        }
        int before = all.Length;
        all = System.Array.FindAll(all, h => h.kind == Mosque || !OnRoad(road, h.middle, h.u, h.l, h.w));
        Debug.Log($"Buildings left out because a road of the map runs through them: {before - all.Length}");
        SeenPlan(ref all);
        PlanTown(all);
        var full = new Dictionary<Vector2Int, HouseParts>();
        yardHeight = p => Ground(road, p.x, p.z);
        int modelled = 0;
        standsOn.Clear();

        foreach (var (middle, l, w, u, tall, kind) in all)
        {
            var v = new Vector3(-u.z, 0f, u.x);

            float low = float.MaxValue, mean = 0f;
            foreach (int a in new[] { -1, 1 })
                foreach (int b in new[] { -1, 1 })
                {
                    Vector3 c = middle + u * (a * l) + v * (b * w);
                    float y = Ground(road, c.x, c.z);
                    low = Mathf.Min(low, y);
                    mean += y / 4f;
                }
            float floor = mean + 0.15f, eaves = floor + tall;
            standsOn.Add((new Vector2(middle.x, middle.z), new Vector2(u.x, u.z), l, w));
            bool done = false;
            SeenHouse(road, middle, u, l, w, low, floor, kind, full, ref done);
            done |= second && KnownHouse(road, middle, u, l, w, low, floor);
            if (done) continue;
            var place = new Vector2Int(Mathf.FloorToInt(middle.x / 500f), Mathf.FloorToInt(middle.z / 500f));
            if ((kind == Barn || kind == Shed) && 4f * l * w >= 900f && Near.Contains(new Vector2(middle.x, middle.z)))
            {
                if (!full.TryGetValue(place, out HouseParts store)) full[place] = store = new HouseParts();
                road.Locate(middle.x, middle.z, out int beside, out _, out _);
                Vector2 way = road.Middle(beside) - new Vector2(middle.x, middle.z);
                Hall(store, middle, l >= w ? u : v, l >= w ? v : -u, Mathf.Max(l, w), Mathf.Min(l, w), low, floor, tall, new Vector3(way.x, 0f, way.y), p => ToAnyRoad(road, p));
                continue;
            }
            if (kind != Mosque && (4f * l * w < 900f || kind == Flats) && Near.Contains(new Vector2(middle.x, middle.z)))
            {
                road.Locate(middle.x, middle.z, out int station, out _, out double off);
                Vector3 near = default;
                if (second ? ToDriven(road, middle, out near) < 130f : System.Math.Abs(off) < 650.0)
                {
                    int neighbours = 0;
                    var close = new List<(Vector3 middle, float l, float w, Vector3 u)>();
                    foreach (var o in all)
                    {
                        float far = (o.middle - middle).sqrMagnitude;
                        if (far < 90f * 90f) neighbours++;
                        if (far > 1f && far < 60f * 60f) close.Add((o.middle, o.l, o.w, o.u));
                    }
                    bool Free(Vector3 p)
                    {
                        if (road.ToSideRoad(p.x, p.z, out _) < 1.0) return false;
                        road.Locate(p.x, p.z, out int k, out _, out double d);
                        if (System.Math.Abs(d) < road.HalfGap(k) + HillRoad.OuterRail + 3f) return false;
                        foreach (var o in close)
                        {
                            Vector3 q = p - o.middle;
                            if (Mathf.Abs(q.x * o.u.x + q.z * o.u.z) < o.l + 0.8f && Mathf.Abs(-q.x * o.u.z + q.z * o.u.x) < o.w + 0.8f) return false;
                        }
                        return true;
                    }
                    var key = new Vector2Int(Mathf.FloorToInt(middle.x / 500f), Mathf.FloorToInt(middle.z / 500f));
                    if (!full.TryGetValue(key, out HouseParts parts)) full[key] = parts = new HouseParts();
                    Dwelling(parts, kind == Flats ? Home.Block : kind == Barn && 4f * l * w > 420f && !BuiltUp(middle) ? Home.Stable : KindOf(middle, l, w, neighbours), middle, u, v, l, w, low, floor, second ? near : road.Middle(station) is var m ? new Vector3(m.x, 0f, m.y) - middle : default, Free, InTown(middle) ? ToStreet(road, middle) : default);
                    modelled++;
                    continue;
                }
            }
            bool detailed = Near.Contains(new Vector2(middle.x, middle.z)), industrial = kind == Barn || kind == Shed;
            bool unplastered = kind == House && R(0f, 1f) < 0.13f;
            Faces3 wall = unplastered || industrial ? bare : walls[kind == Mosque ? 0 : random.Next(20) switch { < 7 => 0, < 12 => 1, < 15 => 2, < 18 => 3, _ => 4 }];
            Vector3 inside = middle;
            inside.y = floor + 1f;
            Vector3 P(float a, float b, float y) { Vector3 p = middle + u * a + v * b; p.y = y; return p; }

            for (int side = 0; side < 4; side++)
            {
                bool longSide = side < 2;
                int sign = side % 2 == 0 ? 1 : -1;
                float reach = longSide ? l : w, off = longSide ? w : l;
                Vector3 Q(float t, float y) => longSide ? P(t, sign * off, y) : P(sign * off, t, y);
                int bays = detailed ? Mathf.Max(1, Mathf.RoundToInt(2f * reach / Bay)) : Mathf.Clamp(Mathf.RoundToInt(2f * reach / Bay), 1, 3);
                int storeys = industrial ? 1 : Mathf.Max(1, Mathf.RoundToInt(tall / Storey));
                int door = longSide && sign > 0 && kind != Mosque ? random.Next(bays) : -1;
                for (int s = 0; s < storeys; s++)
                    for (int b = 0; b < bays; b++)
                    {
                        float roll = R(0f, 1f);
                        int cell = kind == Barn ? (longSide ? 5 : b == bays / 2 ? 6 : 4) : kind == Shed ? (b == door ? 6 : 4)
                            : s == 0 && b == door ? 3 : roll < (longSide ? 0.62f : 0.40f) ? 1 : roll < (longSide ? 0.78f : 0.48f) ? 2 : unplastered ? 7 : 0;
                        Cell(wall, inside, cell, Q(-reach + 2f * reach * b / bays, 0f), Q(-reach + 2f * reach * (b + 1) / bays, 0f),
                            floor + tall * s / storeys, floor + tall * (s + 1) / storeys);
                    }
                Cell(wall, inside, industrial ? 4 : unplastered ? 7 : 0, Q(-reach, 0f), Q(reach, 0f), low - 0.6f, floor);       // plinth down to the ground
            }

            // Roof with 0.45 m of overhang: gable, or sloping on all four sides
            float over = kind == Shed ? 0.2f : 0.45f, pitch = industrial ? 0.22f : R(0.38f, 0.55f), rise = pitch * (w + over);
            bool hipped = kind == Mosque || kind == House && l > w * 1.05f && R(0f, 1f) < 0.55f;
            float ridge = hipped ? Mathf.Max(0.1f, l - w * 0.95f) : l + over, eave = eaves - pitch * over + 0.05f, top = eave + rise;
            Faces3 roof = industrial ? metal : R(0f, 1f) < 0.12f ? metal : R(0f, 1f) < 0.5f ? oldTiles : tiles;
            Vector3 under = P(0f, 0f, eave - 3f);
            float cover = 3f;
            Vector3 A = P(-l - over, -w - over, eave), B = P(l + over, -w - over, eave), C = P(l + over, w + over, eave), D = P(-l - over, w + over, eave),
                E = P(-ridge, 0f, top), F = P(ridge, 0f, top);
            roof.Outward(under, cover, u, A, B, F, E);
            roof.Outward(under, cover, u, D, C, F, E);
            if (hipped)
            {
                roof.Outward(under, cover, v, A, D, E);
                roof.Outward(under, cover, v, B, C, F);
            }
            else
                foreach (int sign in new[] { -1, 1 })
                {
                    Vector3 a = P(sign * l, -w, eaves), b = P(sign * l, w, eaves), c = P(sign * l, 0f, eaves + pitch * w);
                    if (Vector3.Dot(Vector3.Cross(b - a, c - a), a - inside) < 0f) (a, b) = (b, a);
                    float x0 = industrial ? 0.02f : 0.02f, y0 = industrial ? 0.02f : 0.52f;
                    wall.Add(new[] { a, b, c }, new[] { new Vector2(x0, y0), new Vector2(x0 + 0.2f, y0), new Vector2(x0 + 0.1f, y0 + 0.2f) });
                }
            if (!detailed) continue;
            Vector3 above = P(0f, 0f, top + 3f);                      // boards below the overhang
            wall.Outward(above, 40f, u, A, B, C, D);
            if (kind == House)
            {
                Vector3 c = P(R(-0.5f, 0.5f) * l, R(0.2f, 0.45f) * w, 0f);
                bare.Box(c, u, v, 0.28f, 0.28f, eaves, top + 0.7f, 60f);
            }
            if (kind == Mosque) DomeAndMinaret(lead, walls[0], middle, u, v, l, w, floor, top);
        }

        HouseMaterials(root, full);
        Debug.Log($"Buildings: {all.Length}, of these modelled near the road: {modelled}");
        Texture2D facade = Picture("Facade.png");
        Material Wall(string name, Color c)
        {
            Material m = PaintIn(D100Generated, name, c, 0.12f);
            m.mainTexture = facade;
            return m;
        }
        for (int k = 0; k < walls.Length; k++) walls[k].Save("House walls " + k, root, Wall("Wall" + k, paints[k]));
        bare.Save("House walls bare", root, Wall("WallBare", new Color(0.85f, 0.85f, 0.85f)));
        Material tile = AssetDatabase.LoadAssetAtPath<Material>(D100Generated + "/RoofTile.mat"), old = AssetDatabase.LoadAssetAtPath<Material>(D100Generated + "/RoofTileOld.mat");
        tiles.Save("Roofs", root, tile);
        oldTiles.Save("Roofs old", root, old);
        Material sheet = PaintIn(D100Generated, "RoofMetal", new Color(0.62f, 0.63f, 0.64f), 0.35f);
        Sheeting(sheet);
        metal.Save("Roofs metal", root, sheet);
        lead.Save("Domes", root, PaintIn(D100Generated, "Lead", new Color(0.36f, 0.39f, 0.42f), 0.45f));
    }

    /// <summary>One wall piece of the facade picture (four in a row, two rows) between two points of the ground line.</summary>
    static void Cell(Faces3 wall, Vector3 inside, int cell, Vector3 a, Vector3 b, float bottom, float top)
    {
        a.y = b.y = bottom;
        Vector3 c = b, d = a;
        c.y = d.y = top;
        if (Vector3.Dot(Vector3.Cross(d - a, c - a), new Vector3(a.x + b.x, 0f, a.z + b.z) / 2f - new Vector3(inside.x, 0f, inside.z)) < 0f) { (a, b) = (b, a); (c, d) = (d, c); }
        float x0 = (cell % 4 + 0.004f) / 4f, x1 = (cell % 4 + 0.996f) / 4f, y0 = (1 - cell / 4 + 0.004f) / 2f, y1 = (1 - cell / 4 + 0.996f) / 2f;
        wall.Add(new[] { a, d, c, b }, new[] { new Vector2(x0, y0), new Vector2(x0, y1), new Vector2(x1, y1), new Vector2(x1, y0) });
    }

    static void DomeAndMinaret(Faces3 lead, Faces3 stone, Vector3 middle, Vector3 u, Vector3 v, float l, float w, float floor, float top)
    {
        void Turned(Faces3 to, Vector3 foot, params Vector2[] line)   // radius, height
        {
            const int n = 20;
            for (int k = 0; k + 1 < line.Length; k++)
                for (int i = 0; i < n; i++)
                {
                    Vector3 P(int j, Vector2 q) => foot + Quaternion.Euler(0f, 360f * j / n, 0f) * new Vector3(q.x, 0f, 0f) + Vector3.up * q.y;
                    Vector2 plain = to == stone ? new Vector2(0.05f, 0.55f) : Vector2.zero;
                    Vector3 axis = foot + Vector3.up * (line[k].y - 0.01f);
                    Vector3 a = P(i, line[k]), b = P(i + 1, line[k]), c = P(i + 1, line[k + 1]), d = P(i, line[k + 1]);
                    var quad = line[k + 1].x < 0.02f ? new[] { a, b, d } : new[] { a, b, c, d };
                    Vector3 normal = Vector3.Cross(quad[1] - quad[0], quad[2] - quad[0]);
                    if (Vector3.Dot(normal, quad[0] - axis) < 0f) System.Array.Reverse(quad);
                    to.Add(quad, System.Array.ConvertAll(quad, _ => plain));
                }
        }
        float r = Mathf.Min(l, w) * 0.62f;
        var dome = new Vector2[9];
        for (int k = 0; k < 9; k++) dome[k] = new Vector2(r * Mathf.Cos(k * Mathf.PI / 16f), 1.2f + r * 0.85f * Mathf.Sin(k * Mathf.PI / 16f));
        dome[8].x = 0.01f;
        Vector3 at = middle;
        at.y = top - 0.9f - 0.25f * r;
        Turned(stone, at, new Vector2(r, 0f), new Vector2(r, 1.2f));
        Turned(lead, at, dome);
        at = middle + u * (l + 1.4f) + v * (w - 1f);
        at.y = floor - 1f;
        Turned(stone, at, new Vector2(1.3f, 0f), new Vector2(1.3f, 6f), new Vector2(0.9f, 7.5f), new Vector2(0.85f, 17f), new Vector2(1.55f, 18f), new Vector2(1.55f, 19f), new Vector2(0.75f, 19.01f), new Vector2(0.7f, 23f));
        Turned(lead, at, new Vector2(0.95f, 23f), new Vector2(0.01f, 28.5f));
    }

    // ---- side roads, filling station, signs --------------------------------------------------------------------------

    /// <summary>Side roads as mapped, joined to the main road: tarmac or gravel, verges, markings and stop signs.
    /// Place and shape are real; widths, surface, markings and signs are estimates.</summary>
    static void SideRoads(Transform root, HillRoad road, Faces3 plates, Faces3 steel, Rect stop)
    {
        Faces3 tarmac = new Faces3(), gravel = new Faces3(), verge = new Faces3(), grown = new Faces3(), paint = new Faces3();
        int number = 0;
        foreach (HillRoad.SideRoad s in road.SideRoads)
        {
            int n = s.At.Length;
            var past = new float[n];                              // metres past the outer edge of the main road; negative on it
            var main = new bool[n];
            var along = new float[n];
            for (int i = 0; i < n; i++)
            {
                road.Locate(s.At[i].x, s.At[i].y, out int k, out double t, out double d);
                float off = Mathf.Abs((float)d) - road.HalfGap(k);
                past[i] = t < 0 || t > 1 ? 1000f : off - HillRoad.Lane - HillRoad.OuterShoulder;
                main[i] = past[i] < -1.2f && off > -HillRoad.Lane - HillRoad.InnerShoulder + 0.6f;
                if (i > 0) along[i] = along[i - 1] + (s.At[i] - s.At[i - 1]).magnitude;
            }
            Vector2 Ahead(int i) => (s.At[Mathf.Min(i + 1, n - 1)] - s.At[Mathf.Max(i - 1, 0)]).normalized;
            Vector3 On(int i, float off, float lift)
            {
                Vector2 a = Ahead(i), q = s.At[i] + new Vector2(a.y, -a.x) * off;
                return new Vector3(q.x, (float)road.Height(q.x, q.y) + lift, q.y);
            }
            float above = 0.02f + 0.003f * (number++ % 5);        // where two overlap they must not flicker
            Faces3 to = s.Tarmac ? tarmac : gravel;
            void Strip(Faces3 f, System.Func<int, float> from, System.Func<int, float> until, int pieces, float liftFrom, float liftUntil, System.Func<float, float, Vector2> uv, System.Func<int, bool> skip)
            {
                for (int i = 0; i + 1 < n; i++)
                {
                    if (skip(i) || skip(i + 1)) continue;
                    int v = f.At.Count;
                    foreach (int j in new[] { i, i + 1 })
                        for (int k = 0; k <= pieces; k++)
                        {
                            float share = (float)k / pieces;
                            f.At.Add(On(j, Mathf.Lerp(from(j), until(j), share), Mathf.Lerp(liftFrom, liftUntil, share)));
                            f.Uv.Add(uv(share, along[j]));
                        }
                    for (int k = 0; k < pieces; k++)
                        f.Triangles.AddRange(new[] { v + k, v + pieces + 1 + k, v + k + 1, v + k + 1, v + pieces + 1 + k, v + pieces + 2 + k });
                }
            }
            // The piece of the road picture between the lane markings, mirrored in the middle
            Vector2 Worn(float share, float a) => new Vector2(0.475f + 0.30f * (1f - Mathf.Abs(2f * share - 1f)), a / 12f);
            Vector2 Stones(float share, float a) => new Vector2(share * 2f, a / 3f);
            bool distant = Mathf.Min(past) > 300f;                 // never close to the road: simpler
            Strip(to, i => -s.Half[i], i => s.Half[i], distant ? 2 : 6, above, above, s.Tarmac ? Worn : Stones, i => main[i]);
            bool NearMain(int i) => past[i] < 0.5f;
            bool Covered(int i, float side)                        // by another side road
            {
                Vector3 p = On(i, side * (s.Half[i] + 0.8f), 0f);
                return road.ToSideRoad(p.x, p.z, out _) < 0.3;
            }
            // A narrow shoulder of gravel, then the land itself over the dip of the terrain
            Faces3 shoulder = InTown(On(n / 2, 0f, 0f)) ? grown : verge;      // between the houses the ground is trodden up to the asphalt
            Strip(shoulder, i => s.Half[i] - 0.1f, i => s.Half[i] + 0.5f, 1, 0.008f, 0f, Stones, i => distant || NearMain(i) || Covered(i, 1f));
            Strip(shoulder, i => -s.Half[i] - 0.5f, i => 0.1f - s.Half[i], 1, 0f, 0.008f, Stones, i => distant || NearMain(i) || Covered(i, -1f));
            Strip(grown, i => s.Half[i] + 0.45f, i => s.Half[i] + 3.2f, 2, 0f, -0.15f, Stones, i => distant || NearMain(i) || Covered(i, 1f));
            Strip(grown, i => -s.Half[i] - 3.2f, i => -s.Half[i] - 0.45f, 2, -0.15f, 0f, Stones, i => distant || NearMain(i) || Covered(i, -1f));
            float line = above + 0.022f;
            Vector2 White(float share, float a) => Vector2.zero;
            if (s.Tarmac && s.OneWay)
                foreach (float side in new[] { -1f, 1f })
                    Strip(paint, i => side * (s.Half[i] - 0.35f) - 0.06f, i => side * (s.Half[i] - 0.35f) + 0.06f, 1, line, line, White, i => past[i] < 1f || Covered(i, side));
            else if (s.Tarmac)
                Strip(paint, i => -0.06f, i => 0.06f, 1, line, line, White, i => past[i] < 9f || along[i] % 9f > 3.2f);
            if (s.OneWay) continue;
            foreach (bool first in new[] { true, false })          // give way where it meets the main road
            {
                int end = first ? 0 : n - 1, step = first ? 1 : -1, at = end;
                if (past[end] > 1f) continue;
                while (at != n - 1 - end && past[at] < 2.2f) at += step;
                if (past[at] < 2.2f || past[at] > 100f) continue;
                Vector2 a = first ? -Ahead(at) : Ahead(at);        // towards the main road
                var towards = new Vector3(a.x, 0f, a.y);
                var aside = new Vector3(a.y, 0f, -a.x);
                if (s.Tarmac)
                {
                    int v = paint.At.Count;
                    for (int k = 0; k <= 4; k++)
                        foreach (float deep in new[] { 0f, 0.4f })
                        {
                            Vector3 q = On(at, 0f, 0f) + aside * Mathf.Lerp(0.2f, s.Half[at] - 0.8f, k / 4f) + towards * deep;
                            q.y = (float)road.Height(q.x, q.z) + line;
                            paint.At.Add(q);
                            paint.Uv.Add(Vector2.zero);
                            if (k == 0 || deep > 0f) continue;
                            int b = v + 2 * k;
                            paint.Triangles.AddRange(new[] { b - 2, b - 1, b, b, b - 1, b + 1 });
                        }
                }
                Vector3 foot = On(at, 0f, 0f) + aside * (s.Half[at] + 0.9f);
                foot.y = (float)road.Height(foot.x, foot.z);
                StopSign(plates, steel, foot, towards, aside, stop);
            }
        }
        Material m = Worn("SideRoad", 2, new Color(0.32f, 0.31f, 0.305f), new Vector2(10f, 12f), 0.15f), g = Scanned(D100Generated, "Track", "Gravel.jpg", "GravelNormal.png", 0.03f);
        g.color = new Color(0.86f, 0.88f, 0.90f);
        Material edge = AssetDatabase.LoadAssetAtPath<Material>(D100Generated + "/Verge.mat");
        void Save(string name, Faces3 f, Material with) { if (f.At.Count > 0) SaveTiles(name, root, with, f, false); }
        Save("Side roads", tarmac, m);
        Save("Tracks", gravel, g);
        Save("Side road verges", verge, edge);
        Save("Side road grass", grown, Land());
        Save("Side road markings", paint, PaintIn(D100Generated, "RoadPaint", new Color(0.62f, 0.61f, 0.58f), 0.15f));
    }

    /// <summary>Red octagon with DUR, on a post, facing a driver who comes along towards.</summary>
    static void StopSign(Faces3 plates, Faces3 steel, Vector3 foot, Vector3 towards, Vector3 right, Rect picture)
    {
        const float r = 0.40f;
        Vector3 middle = foot + Vector3.up * 2.3f;
        var corners = new Vector3[8];
        var uv = new Vector2[8];
        for (int k = 0; k < 8; k++)
        {
            float a = (22.5f - 45f * k) * Mathf.Deg2Rad;          // clockwise for the driver
            float x = Mathf.Cos(a), y = Mathf.Sin(a);
            corners[k] = middle + right * (x * r) + Vector3.up * (y * r);
            // The cell is twice as wide as high: the letters keep their shape
            uv[k] = new Vector2(picture.center.x + 0.33f * x * picture.width, picture.center.y + 0.62f * y * picture.height * 0.78f);
        }
        plates.Add(corners, uv);
        steel.Box(foot + towards * 0.05f, right, towards, 0.035f, 0.035f, foot.y - 0.5f, foot.y + 2.6f, 1f);
        steel.Box(foot + towards * 0.02f, right, towards, 0.28f, 0.01f, middle.y - 0.28f, middle.y + 0.28f, 1f);
    }

    /// <summary>A strip that follows the ground.</summary>
    static void Drape(Faces3 to, HillRoad road, Vector2[] p, float width, float above)
    {
        const int across = 4;
        int first = to.At.Count;
        float along = 0f;
        for (int i = 0; i < p.Length; i++)
        {
            Vector2 d = (p[Mathf.Min(i + 1, p.Length - 1)] - p[Mathf.Max(i - 1, 0)]).normalized;
            if (i > 0) along += (p[i] - p[i - 1]).magnitude;
            for (int k = 0; k <= across; k++)
            {
                float off = width * ((float)k / across - 0.5f);
                Vector2 q = p[i] + new Vector2(d.y, -d.x) * off;
                to.At.Add(new Vector3(q.x, Ground(road, q.x, q.y) + above, q.y));
                to.Uv.Add(new Vector2(off, along) / 3f);
                if (i == 0 || k == 0) continue;
                int v = first + i * (across + 1) + k, b = v - across - 1;
                to.Triangles.AddRange(new[] { b - 1, v - 1, b, b, v - 1, v });
            }
        }
    }

    static void FillingStation(Transform root, HillRoad road, Vector2 at)
    {
        road.Locate(at.x, at.y, out int station, out _, out double off);
        Vector2 a = road.Ahead(station);
        float side = off > 0 ? 1f : -1f;
        // Kept clear of the road, whatever the map point says
        Vector2 p = Mathf.Abs((float)off) < 42f ? road.Middle(station) + new Vector2(a.y, -a.x) * side * 42f : at;
        Vector3 u = new Vector3(a.x, 0f, a.y), v = new Vector3(a.y, 0f, -a.x) * side, middle = new Vector3(p.x, Ground(road, p.x, p.y) + 0.12f, p.y);
        Faces3 apron = new Faces3(), white = new Faces3(), red = new Faces3(), dark = new Faces3();
        var strip = new Vector2[19];
        for (int i = 0; i < strip.Length; i++) strip[i] = p + a * (4f * (i - 9));
        Drape(apron, road, strip, 42f, 0.14f);
        Vector3 At(float x, float z) => middle + u * x + v * z;
        float y = middle.y;
        white.Box(At(0f, 0f), u, v, 13f, 7f, y + 5.2f, y + 6.0f, 10f);
        red.Box(At(0f, 0f), u, v, 13.05f, 7.05f, y + 5.45f, y + 5.75f, 10f);
        foreach (float x in new[] { -8f, 0f, 8f })
        {
            white.Box(At(x, 0f), u, v, 0.22f, 0.22f, y - 1f, y + 5.3f, 10f);
            red.Box(At(x + 1.6f, 0f), u, v, 0.45f, 0.28f, y - 0.5f, y + 1.7f, 10f);
            dark.Box(At(x + 1.6f, 0f), u, v, 0.40f, 0.30f, y + 1.0f, y + 1.45f, 10f);
        }
        white.Box(At(0f, 16f), u, v, 9f, 4f, y - 1f, y + 3.8f, 10f);
        dark.Box(At(0f, 15.95f), u, v, 7.5f, 4f, y + 0.4f, y + 2.7f, 10f);
        red.Box(At(-28f, -14f), u, v, 1.3f, 0.2f, y + 5.5f, y + 8f, 10f);
        white.Box(At(-28f, -14f), u, v, 1.2f, 0.15f, y - 1f, y + 5.5f, 10f);
        Material concrete = Scanned(D100Generated, "Apron", "Gravel.jpg", "GravelNormal.png", 0.08f);
        concrete.color = new Color(0.44f, 0.45f, 0.47f);
        SaveMesh("Station apron", root, concrete, apron.At.ToArray(), apron.Uv.ToArray(), apron.Triangles, false);
        white.Save("Station white", root, PaintIn(D100Generated, "StationWhite", new Color(0.82f, 0.82f, 0.80f), 0.4f));
        red.Save("Station red", root, PaintIn(D100Generated, "StationRed", new Color(0.62f, 0.05f, 0.05f), 0.5f));
        dark.Save("Station glass", root, PaintIn(D100Generated, "StationGlass", new Color(0.03f, 0.04f, 0.05f), 0.9f));
    }

    static void Signs(Transform root, HillRoad road, BinaryReader file)
    {
        int count = file.ReadInt32(), rows = (count + 3) / 4;
        Faces3 plates = new Faces3(), steel = new Faces3();
        for (int i = 0; i < count; i++)
        {
            int station = file.ReadInt32(), side = file.ReadInt32();
            int kind = file.ReadInt32();
            if (kind == 2)
            {
                SideRoads(root, road, plates, steel, new Rect(i % 4 / 4f, 1f - (i / 4 + 1f) / rows, 0.25f, 1f / rows));
                continue;
            }
            bool town = kind == 1;
            float w = town ? 1.9f : 1.25f, h = w / 2f, bottom = town ? 2.2f : 1.8f;
            while (station > 3 && station < road.Count - 4 && (road.RailOpen(station, 0f, side, true) || road.RailOpen(station - 1, 0f, side, true))) station -= side;
            Vector3 foot = road.Beside(station, side * (road.HalfGap(station) + HillRoad.OuterRail + 0.9f + w));
            Vector2 a = road.Ahead(station) * side;                  // direction of travel
            Vector3 ahead = new Vector3(a.x, 0f, a.y), right = new Vector3(a.y, 0f, -a.x);
            float y = foot.y + bottom, x0 = i % 4 / 4f, y1 = 1f - (float)(i / 4) / rows, y0 = y1 - 1f / rows;
            Vector3 P(float x, float up) { Vector3 p = foot + right * x; p.y = y + up; return p; }
            plates.Add(new[] { P(-w, 0f), P(-w, 2f * h), P(w, 2f * h), P(w, 0f) }, new[] { new Vector2(x0, y0), new Vector2(x0, y1), new Vector2(x0 + 0.25f, y1), new Vector2(x0 + 0.25f, y0) });
            Vector3 back = foot + ahead * 0.05f;
            steel.Box(back, right, ahead, w, 0.02f, y, y + 2f * h, 1f);
            foreach (float x in new[] { -0.6f, 0.6f }) steel.Box(back + ahead * 0.06f + right * (x * w), right, ahead, 0.05f, 0.05f, foot.y - 2f, y + 2f * h, 1f);
        }
        string path = D100Data + "/signs.png";
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.maxTextureSize = 4096;
        importer.anisoLevel = 16;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.textureCompression = TextureImporterCompression.CompressedHQ;
        importer.SaveAndReimport();
        Material m = PaintIn(D100Generated, "Signs", Color.white, 0.3f);
        m.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        SaveMesh("Signs", root, m, plates.At.ToArray(), plates.Uv.ToArray(), plates.Triangles, true);
        steel.Save("Sign posts", root, PaintIn(D100Generated, "SignSteel", new Color(0.35f, 0.36f, 0.37f), 0.35f));
    }
}
