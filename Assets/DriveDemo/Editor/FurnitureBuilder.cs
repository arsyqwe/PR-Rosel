using System.Collections.Generic;
using Rosel.VehicleDynamics.DriveDemo;
using UnityEditor;
using UnityEngine;

/// <summary>Kerbs, concrete barriers, stone wall, lamps, boards, traffic lights, shelters and marker posts of the D-100.
/// Kinds and places noted by eye (see Tools/d100/observed.py), good to about 30 m; sizes are estimates. All shapes are made here.</summary>
public static partial class DriveDemoScene
{
    static readonly Vector2[] BarrierShape =                       // towards the traffic, height (m)
        { new Vector2(0.30f, -0.3f), new Vector2(0.30f, 0.08f), new Vector2(0.14f, 0.33f), new Vector2(0.09f, 0.85f), new Vector2(-0.09f, 0.85f), new Vector2(-0.14f, 0.33f), new Vector2(-0.30f, 0.08f), new Vector2(-0.30f, -0.3f) };

    static readonly Vector2[] KerbShape =                          // with a rounded edge
        { new Vector2(0.12f, -0.1f), new Vector2(0.11f, 0.10f), new Vector2(0.095f, 0.135f), new Vector2(0.06f, 0.155f), new Vector2(-0.12f, 0.16f), new Vector2(-0.12f, -0.1f) };

    static int StationAt(HillRoad road, float x)
    {
        int i = 0;
        while (i < road.Count - 2 && road.Middle(i).x < x) i++;
        return i;
    }

    static bool Closed(HillRoad road, int i, int side, bool outer) =>
        !road.RailOpen(i, 0f, side, outer) && !road.RailOpen(i, 0.5f, side, outer) && !road.RailOpen(i, 0.99f, side, outer);

    static void Kerbs(Transform root, HillRoad road)
    {
        Faces3 yellow = new Faces3(), white = new Faces3(), plain = new Faces3(), concrete = new Faces3(), stone = new Faces3(), bank = new Faces3(), layby = new Faces3();
        for (int i = 0; i < road.Count - 1; i++)
            foreach (int side in new[] { -1, 1 })
            {
                HillRoad.Edge middle = road.EdgeAt(i, side, false), outside = road.EdgeAt(i, side, true);
                Vector3 On(float t, float off, float up)
                {
                    Vector3 a = road.Beside(i, side * (road.HalfGap(i) + off)), b = road.Beside(i + 1, side * (road.HalfGap(i + 1) + off));
                    return Vector3.Lerp(a, b, t) + Vector3.up * up;
                }
                float along = (float)(i * road.Spacing), step = (float)road.Spacing;
                // A shape pulled along one station; points go from the traffic side over the top
                void Pull(Faces3 to, float t0, float t1, float off, float towards, Vector2[] shape, float size)
                {
                    Vector3 inside = (On(t0, off, 0.05f) + On(t1, off, 0.05f)) / 2f;
                    float run = 0f;
                    for (int k = 0; k + 1 < shape.Length; k++)
                    {
                        float next = run + (shape[k + 1] - shape[k]).magnitude;
                        Vector3 P(float t, Vector2 q) => On(t, off + towards * q.x, q.y);
                        Vector2 T(float t, float r) => new Vector2(along + t * step, r) / size;
                        var corners = new[] { P(t0, shape[k]), P(t1, shape[k]), P(t1, shape[k + 1]), P(t0, shape[k + 1]) };
                        var uv = new[] { T(t0, run), T(t1, run), T(t1, next), T(t0, next) };
                        Vector3 normal = Vector3.Cross(corners[1] - corners[0], corners[2] - corners[0]);
                        if (Vector3.Dot(normal, corners[0] - inside) < 0f) { System.Array.Reverse(corners); System.Array.Reverse(uv); }
                        to.Add(corners, uv);
                        run = next;
                    }
                }
                if ((middle == HillRoad.Edge.Kerb || middle == HillRoad.Edge.PaintedKerb) && Closed(road, i, side, false))
                {
                    const float off = -HillRoad.Lane - HillRoad.InnerShoulder - 0.12f;
                    var shape = KerbShape;
                    if (middle == HillRoad.Edge.Kerb) Pull(plain, 0f, 1f, off, 1f, shape, 2f);
                    else for (int k = 0; k < 4; k++) Pull(k % 2 == 0 ? yellow : white, k / 4f, (k + 1) / 4f, off, 1f, shape, 2f);
                }
                if (!Closed(road, i, side, true)) continue;
                if (outside == HillRoad.Edge.PaintedKerb)
                    for (int k = 0; k < 4; k++)
                        Pull(k % 2 == 0 ? yellow : white, k / 4f, (k + 1) / 4f, HillRoad.Lane + HillRoad.OuterShoulder + 0.12f, -1f,
                            KerbShape, 2f);
                if (outside == HillRoad.Edge.Concrete)
                    for (int k = 0; k < 2; k++) Pull(concrete, k / 2f + 0.001f, k / 2f + 0.499f, HillRoad.OuterRail + 0.25f, -1f, BarrierShape, 3f);
                if (outside != HillRoad.Edge.Wall) continue;
                const float face = HillRoad.OuterRail + HillRoad.Layby + 0.2f;
                bool Walled(int j) => j >= 0 && j < road.Count - 1 && road.EdgeAt(j, side, true) == HillRoad.Edge.Wall && Closed(road, j, side, true);
                bool Mouth(int j) => j >= 0 && j < road.Count - 1 && !Closed(road, j, side, true);
                float High(int j)                                  // of the wall at a station: runs down into the ground at its ends, stops upright at a side road
                {
                    int k = 0;
                    while (k < 4 && (Walled(j + k) || Mouth(j + k)) && (Walled(j - 1 - k) || Mouth(j - 1 - k))) k++;
                    return Mathf.Min(2.6f, 0.65f * k);
                }
                float[] high = { High(i), High(i + 1) };
                var front = new Vector3[2];
                var top = new Vector3[2];
                var crest = new Vector3[2];
                var land = new Vector3[2];
                for (int k = 0; k < 2; k++)
                {
                    front[k] = On(k, face - 0.2f, -0.4f);
                    top[k] = On(k, face, high[k]);
                    crest[k] = On(k, face + 0.5f, high[k]);
                    land[k] = On(k, face + 15f, 0f);
                    land[k].y = Ground(road, land[k].x, land[k].z) - 0.1f;
                }
                Vector3 run1 = (front[1] - front[0]).normalized, within = On(0.5f, face + 3f, -20f);
                int first = stone.Uv.Count;
                stone.Outward(within, 4f, run1, front[0], front[1], top[1], top[0]);
                stone.Outward(within, 4f, run1, top[0], top[1], crest[1], crest[0]);
                int faces = stone.Uv.Count;
                for (int k = 0; k < 2; k++)
                    if (Mouth(k == 0 ? i - 1 : i + 1))               // its end beside the side road, with the bank behind
                        stone.Outward(On(0.5f, face + 3f, 0f), 2.3f, crest[k] - top[k], front[k], land[k] - Vector3.up * 0.5f, land[k], crest[k], top[k]);
                for (int k = first; k < faces; k++)                 // the picture runs on from station to station
                {
                    Vector3 q = stone.At[k];
                    float t = (q - front[0]).sqrMagnitude < (q - front[1]).sqrMagnitude ? 0f : step;
                    bool below = q == front[0] || q == front[1];
                    stone.Uv[k] = new Vector2(along + t, below ? -0.4f : q.y - On(t / step, face, 0f).y) / 2.3f;
                }
                bank.Outward(within, 5f, run1, crest[0], crest[1], land[1], land[0]);
                const float inner = HillRoad.Lane + HillRoad.OuterShoulder - 0.05f, outer = HillRoad.OuterRail + HillRoad.Layby + 0.05f;
                for (int k = 0; k < 3; k++)
                {
                    float p = Mathf.Lerp(inner, outer, k / 3f), q = Mathf.Lerp(inner, outer, (k + 1) / 3f);
                    var strip = new[] { On(0f, p, 0.02f), On(1f, p, 0.02f), On(1f, q, 0.02f), On(0f, q, 0.02f) };
                    var uv = new[] { new Vector2(0.5f + 0.08f * k, along / 12f), new Vector2(0.5f + 0.08f * k, (along + step) / 12f), new Vector2(0.58f + 0.08f * k, (along + step) / 12f), new Vector2(0.58f + 0.08f * k, along / 12f) };
                    if (Vector3.Cross(strip[1] - strip[0], strip[2] - strip[0]).y < 0f) { System.Array.Reverse(strip); System.Array.Reverse(uv); }
                    layby.Add(strip, uv);
                }
            }
        var stained = new Color(0.36f, 0.35f, 0.32f);
        yellow.Save("Kerb yellow", root, Worn("KerbYellow", 0, stained, Vector2.one * 2f, 0.12f, 0.1f, 1f, new Color(0.72f, 0.50f, 0.09f, 1f)));
        white.Save("Kerb white", root, Worn("KerbWhite", 0, stained, Vector2.one * 2f, 0.12f, 0.1f, 1f, new Color(0.70f, 0.69f, 0.65f, 1f)));
        plain.Save("Kerb plain", root, Worn("KerbPlain", 0, new Color(0.50f, 0.48f, 0.44f), Vector2.one * 2f, 0.08f, 0.1f));
        concrete.Save("Concrete barrier", root, Worn("Barrier", 0, new Color(0.58f, 0.57f, 0.54f), Vector2.one * 3f, 0.08f, 0.38f, 50f));
        Material rock = Scanned(D100Generated, "StoneWall", "StoneWall.jpg", "StoneWallNormal.png", 0.05f, 1.5f);
        rock.color = new Color(0.74f, 0.71f, 0.67f);
        stone.Save("Stone wall", root, rock);
        Material grass = Scanned(D100Generated, "Bank", "Meadow.jpg", "MeadowNormal.png", 0.03f);
        grass.color = new Color(0.50f, 0.50f, 0.38f);
        bank.Save("Bank", root, grass);
        layby.Save("Layby", root, AssetDatabase.LoadAssetAtPath<Material>(D100Generated + "/SideRoad.mat"));
    }

    static Texture2D Drawn(string file, bool repeat)
    {
        string path = $"{D100Data}/{file}";
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.anisoLevel = 16;
        importer.wrapMode = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.textureCompression = TextureImporterCompression.CompressedHQ;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    /// <summary>A square bar between two points.</summary>
    static void Bar(Faces3 to, Vector3 a, Vector3 b, float half, float halfEnd)
    {
        Vector3 d = (b - a).normalized, u = Vector3.Cross(d, Mathf.Abs(d.y) > 0.9f ? Vector3.right : Vector3.up).normalized, v = Vector3.Cross(d, u);
        Vector3 inside = (a + b) / 2f;
        for (int k = 0; k < 4; k++)
        {
            Vector3 p = Quaternion.AngleAxis(90f * k, d) * (u + v), q = Quaternion.AngleAxis(90f, d) * p;
            to.Outward(inside, 1f, d, a + p * half, a + q * half, b + q * halfEnd, b + p * halfEnd);
        }
    }

    static void Furniture(Transform root, HillRoad road)
    {
        Faces3 steel = new Faces3(), boards = new Faces3(), black = new Faces3(), mast = new Faces3(), green = new Faces3(), lens = new Faces3(), wood = new Faces3(), white = new Faces3(),
            red = new Faces3(), paint = new Faces3(), heap = new Faces3();

        // Place beside a station: foot on the ground, direction of travel, right of it
        (Vector3 foot, Vector3 ahead, Vector3 right) Spot(int i, int side, float off)
        {
            Vector2 a = road.Ahead(i) * side;
            return (road.Beside(i, side * (road.HalfGap(i) + off)), new Vector3(a.x, 0f, a.y), new Vector3(a.y, 0f, -a.x));
        }
        bool Free(Vector3 p, float room) => road.ToSideRoad(p.x, p.z, out _) > room;
        int FreeNear(int i, int side, float off, float room)
        {
            for (int k = 0; k < 40; k++)
                foreach (int j in new[] { i + k, i - k })
                    if (j > 0 && j < road.Count - 1 && Free(Spot(j, side, off).foot, room)) return j;
            return i;
        }
        // Part of boards.png in pixels from the top left, on a plate standing across the road
        void Plate(Vector3 middle, Vector3 right, float w, float h, Rect px)
        {
            Vector3 P(float x, float y) => middle + right * (x * w / 2f) + Vector3.up * (y * h / 2f);
            Vector2 T(float x, float y) => new Vector2(x / 2048f, 1f - y / 1024f);
            boards.Add(new[] { P(-1, -1), P(-1, 1), P(1, 1), P(1, -1) }, new[] { T(px.xMin, px.yMax), T(px.xMin, px.yMin), T(px.xMax, px.yMin), T(px.xMax, px.yMax) });
            Vector3 back = Vector3.Cross(right, Vector3.up) * 0.03f;
            steel.Outward(middle, 1f, right, P(-1, -1) + back, P(1, -1) + back, P(1, 1) + back, P(-1, 1) + back);
        }
        void Triangle(int i, int side, float off, float cell)
        {
            (Vector3 foot, Vector3 ahead, Vector3 right) = Spot(i, side, off);
            Vector3 c = foot + Vector3.up * 1.9f;
            Vector2 T(float x, float y) => new Vector2((cell + x) / 2048f, 1f - y / 1024f);
            boards.Add(new[] { c - right * 0.6f, c + Vector3.up * 1.04f, c + right * 0.6f }, new[] { T(10f, 978f), T(256f, 530f), T(502f, 978f) });
            Vector3 b = ahead * 0.03f;
            steel.Outward(c, 1f, right, c - right * 0.6f + b, c + right * 0.6f + b, c + Vector3.up * 1.04f + b);
            Bar(steel, foot + b * 2f - Vector3.up, foot + b * 2f + Vector3.up * 2.7f, 0.035f, 0.035f);
        }

        // Lamps: two arms on the median up to the climb, one arm on the right where the lorries park
        for (int i = 6; road.Middle(i).x < -2400f; i += 8)
        {
            Vector3 foot = road.Beside(i, 0f);
            Vector2 a = road.Ahead(i);
            var right = new Vector3(a.y, 0f, -a.x);
            if (Free(foot, 2f)) Lamp(foot, right, -1f, 1f);
            if (road.Middle(i).x > -3150f) continue;
            (foot, _, right) = Spot(i, 1, HillRoad.OuterRail + 2f);
            if (Free(foot, 2f)) Lamp(foot, right, -1f);
        }
        void Lamp(Vector3 foot, Vector3 right, params float[] arms)
        {
            Vector3 top = foot + Vector3.up * 10.5f;
            Bar(steel, foot - Vector3.up, top, 0.10f, 0.05f);
            foreach (float s in arms)
            {
                Vector3 end = top + right * (1.7f * s) + Vector3.up * 0.45f;
                Bar(steel, top, end, 0.035f, 0.03f);
                Bar(black, end - right * (0.1f * s), end + right * (0.75f * s) + Vector3.up * 0.08f, 0.10f, 0.07f);
            }
        }

        // Board bridge before the crossroads
        {
            int i = StationAt(road, -2930f);
            const float left = HillRoad.InnerRail - 0.5f, end = HillRoad.OuterRail + 1f;
            (Vector3 a, Vector3 ahead, Vector3 right) = Spot(i, 1, left);
            Vector3 b = Spot(i, 1, end).foot;
            float low = Mathf.Max(a.y, b.y) + 5.6f;
            foreach (Vector3 foot in new[] { a, b })
                foreach (float s in new[] { 0f, 0.7f })
                    Bar(steel, foot + ahead * s - Vector3.up, new Vector3(foot.x, low + 2.3f, foot.z) + ahead * s, 0.10f, 0.10f);
            Vector3 Up(Vector3 p, float y) => new Vector3(p.x, y, p.z);
            int bays = 8;
            foreach (float s in new[] { 0f, 0.7f })
                for (int k = 0; k < bays; k++)
                {
                    Vector3 p = Vector3.Lerp(a, b, (float)k / bays) + ahead * s, q = Vector3.Lerp(a, b, (k + 1f) / bays) + ahead * s;
                    Bar(steel, Up(p, low + 0.9f), Up(q, low + 0.9f), 0.05f, 0.05f);
                    Bar(steel, Up(p, low + 2.2f), Up(q, low + 2.2f), 0.05f, 0.05f);
                    Bar(steel, Up(p, low + (k % 2 == 0 ? 0.9f : 2.2f)), Up(q, low + (k % 2 == 0 ? 2.2f : 0.9f)), 0.03f, 0.03f);
                }
            const float h = 2.35f, w = h * 1792f / 512f;
            Plate(Up(a, low + h / 2f) + right * (w / 2f + 0.3f) - ahead * 0.15f, right, w, h, new Rect(0f, 0f, 1792f, 512f));
        }

        // Dörtdivan board on its arm, arrows for the nose of the side road
        {
            int want = StationAt(road, -2792f), i = want;           // the free spot nearest to where it stands, slip roads are only mapped roughly
            float off = HillRoad.OuterRail + 1f, best = 1000f;
            for (int k = -16; k <= 16; k++)
                for (float o = HillRoad.OuterRail + 1f; o < 16f; o += 1f)
                {
                    float cost = Mathf.Abs(k) * 5f + 4f * o;
                    if (cost < best && Free(Spot(want + k, 1, o).foot, 0.7f)) (best, i, off) = (cost, want + k, o);
                }
            (Vector3 foot, Vector3 ahead, Vector3 right) = Spot(i, 1, off);
            Bar(steel, foot - Vector3.up, foot + Vector3.up * 7.4f, 0.14f, 0.11f);
            Bar(steel, foot + Vector3.up * 7.2f, foot + Vector3.up * 7.2f - right * 3.6f, 0.09f, 0.07f);
            Plate(foot + Vector3.up * 6.6f - right * 2.4f - ahead * 0.15f, right, 3.0f, 2.4f, new Rect(0f, 512f, 640f, 512f));
            Plate(foot + Vector3.up * 1.1f - ahead * 0.35f - right * 0.2f, right, 0.9f, 1.2f, new Rect(1664f, 512f, 384f, 512f));
        }

        Triangle(StationAt(road, -3140f), 1, HillRoad.OuterRail + 1f, 1152f);
        Triangle(StationAt(road, -3150f), 1, HillRoad.InnerRail - 0.9f, 1152f);
        foreach (float x in new[] { -2380f, 1330f })
        {
            int i = StationAt(road, x);
            Triangle(i, 1, HillRoad.OuterRail + 0.8f, 640f);
            Triangle(i, 1, HillRoad.InnerRail - 0.6f, 640f);
        }

        // Traffic lights at the crossroads with the D750: a head on both sides of each carriageway, green for the main road
        foreach (int side in new[] { 1, -1 })
            foreach (float off in new[] { HillRoad.InnerRail - 0.6f, HillRoad.OuterRail + 0.7f })
            {
                int i = FreeNear(StationAt(road, side > 0 ? -2850f : -2745f), side, off, 1f);
                (Vector3 foot, Vector3 ahead, Vector3 right) = Spot(i, side, off);
                float y = foot.y;
                Bar(steel, foot - Vector3.up, foot + Vector3.up * 3.6f, 0.06f, 0.06f);
                Vector3 box = foot - ahead * 0.22f;
                black.Box(box, right, ahead, 0.17f, 0.13f, y + 2.4f, y + 3.5f, 1f);
                for (int k = 0; k < 3; k++)
                {
                    Vector3 c = box - ahead * 0.14f;
                    c.y = y + 2.6f + 0.35f * k;
                    var ring = new Vector3[12];
                    for (int j = 0; j < 12; j++) ring[j] = c + (right * Mathf.Cos(-j * Mathf.PI / 6f) + Vector3.up * Mathf.Sin(-j * Mathf.PI / 6f)) * 0.115f;
                    (k == 0 ? green : lens).Add(ring, new Vector2[12]);
                    black.Box(c - ahead * 0.09f, right, ahead, 0.13f, 0.09f, c.y + 0.12f, c.y + 0.14f, 1f);
                }
            }

        // Rumble bars before the crossroads
        foreach (float x in new[] { -3145f, -2985f })
        {
            int first = StationAt(road, x);
            for (int k = 0; k < 6; k++)
            {
                float t = k * 1.5f / (float)road.Spacing;
                int i = first + (int)t;
                Vector3 On(float along, float off) => Vector3.Lerp(road.Beside(i, road.HalfGap(i) + off), road.Beside(i + 1, road.HalfGap(i + 1) + off), along) + Vector3.up * 0.012f;
                float u = t - (int)t, v = u + 0.09f;
                for (int part = 0; part < 4; part++)
                {
                    float p = Mathf.Lerp(-3.4f, 3.4f, part / 4f), q = Mathf.Lerp(-3.4f, 3.4f, (part + 1) / 4f);
                    paint.Add(new[] { On(u, p), On(v, p), On(v, q), On(u, q) }, new Vector2[4]);
                }
            }
        }

        // Shelters at the stops
        foreach ((float x, float off) in new[] { (-3480f, 9f), (-852f, 8.6f), (2290f, 8.0f) })
        {
            int i = FreeNear(StationAt(road, x), 1, off, 2.6f);
            (Vector3 foot, Vector3 ahead, Vector3 right) = Spot(i, 1, off);
            float y = foot.y;
            wood.Box(foot + right * 0.8f, ahead, right, 2.1f, 0.05f, y - 0.6f, y + 2.2f, 1f);
            foreach (float s in new[] { -2.1f, 2.1f }) wood.Box(foot + ahead * s, ahead, right, 0.05f, 0.8f, y - 0.6f, y + 2.2f, 1f);
            wood.Box(foot + right * 0.5f, ahead, right, 1.9f, 0.2f, y + 0.42f, y + 0.48f, 1f);
            black.Box(foot, ahead, right, 2.4f, 1.1f, y + 2.2f, y + 2.32f, 1f);
        }

        // Concrete works south of the road
        {
            (Vector3 foot, Vector3 ahead, Vector3 right) = Spot(StationAt(road, -795f), 1, 66f);
            float y = foot.y = Ground(road, foot.x, foot.z);
            void Turned(Faces3 to, Vector3 at, params Vector2[] line)
            {
                for (int k = 0; k + 1 < line.Length; k++)
                    for (int j = 0; j < 16; j++)
                    {
                        Vector3 P(int n, Vector2 q) => at + Quaternion.Euler(0f, 22.5f * n, 0f) * new Vector3(q.x, 0f, 0f) + Vector3.up * q.y;
                        to.Outward(at + Vector3.up * (Mathf.Min(line[k].y, line[k + 1].y) - 0.01f), 1f, Vector3.right, P(j, line[k]), P(j + 1, line[k]), P(j + 1, line[k + 1]), P(j, line[k + 1]));
                    }
            }
            foreach (float s in new[] { -5.4f, 0f, 5.4f })
            {
                Vector3 at = foot + ahead * s;
                foreach (float p in new[] { -1.4f, 1.4f }) foreach (float q in new[] { -1.4f, 1.4f }) red.Box(at + ahead * p + right * q, ahead, right, 0.15f, 0.15f, y - 2f, y + 9f, 1f);
                Turned(white, at, new Vector2(0.4f, 6f), new Vector2(2.6f, 9f), new Vector2(2.6f, 24f), new Vector2(0.05f, 25.5f));
                Turned(red, at, new Vector2(2.64f, 21.5f), new Vector2(2.64f, 23.5f));
            }
            Turned(heap, foot + ahead * 28f + right * 6f, new Vector2(15f, -2f), new Vector2(7f, 4.2f), new Vector2(0.05f, 7.5f));
            Turned(heap, foot + ahead * 46f + right * 12f, new Vector2(12f, -2f), new Vector2(5f, 3.4f), new Vector2(0.05f, 5.8f));
        }

        // Marker posts where no rail stands
        for (int i = 5; i < road.Count - 1; i += 10)
            foreach (int side in new[] { -1, 1 })
            {
                if (road.EdgeAt(i, side, true) != HillRoad.Edge.None) continue;
                (Vector3 foot, Vector3 ahead, Vector3 right) = Spot(i, side, HillRoad.OuterRail + 0.3f);
                if (!Free(foot, 1f)) continue;
                white.Box(foot, right, ahead, 0.06f, 0.04f, foot.y - 0.3f, foot.y + 0.95f, 1f);
                black.Box(foot, right, ahead, 0.063f, 0.043f, foot.y + 0.68f, foot.y + 0.82f, 1f);
            }

        // Power line on concrete poles beside the westbound lane, at the junction (seen); its spacing is an estimate
        {
            Vector3[] before = null;
            for (float x = 1960f; x < 2620f; x += 48f)
            {
                (Vector3 foot, Vector3 ahead, Vector3 right) = Spot(FreeNear(StationAt(road, x), -1, 15f, 2f), -1, 15f);
                Vector3 top = foot + Vector3.up * 9.6f;
                Bar(mast, foot - Vector3.up, top + Vector3.up * 0.3f, 0.17f, 0.10f);
                Bar(black, top - right * 1.05f, top + right * 1.05f, 0.05f, 0.05f);
                var held = new Vector3[3];
                for (int k = 0; k < 3; k++)
                {
                    Vector3 on = top + right * (k - 1) * 0.95f + Vector3.up * (k == 1 ? 0.3f : 0.05f);
                    held[k] = on + Vector3.up * 0.22f;
                    Bar(red, on, held[k], 0.045f, 0.03f);
                }
                if (before != null)
                    for (int k = 0; k < 3; k++)
                    {
                        // The lane bends, and the pole turns with it: the order of the wires stays the same
                        Vector3 a = before[k], b = held[k];
                        const int parts = 8;
                        for (int j = 0; j < parts; j++)
                        {
                            Vector3 W(float t) => Vector3.Lerp(a, b, t) + Vector3.down * (4f * 0.75f * t * (1f - t));
                            Bar(black, W((float)j / parts), W((j + 1f) / parts), 0.009f, 0.009f);
                        }
                    }
                before = held;
            }
            mast.Save("Power poles", root, PaintIn(D100Generated, "PoleConcrete", new Color(0.47f, 0.46f, 0.43f), 0.08f));
        }

        steel.Save("Masts", root, PaintIn(D100Generated, "Galvanized", new Color(0.62f, 0.63f, 0.62f), 0.25f));
        black.Save("Lamp heads", root, PaintIn(D100Generated, "DarkMetal", new Color(0.06f, 0.06f, 0.065f), 0.3f));
        lens.Save("Lights off", root, PaintIn(D100Generated, "LensOff", new Color(0.10f, 0.03f, 0.02f), 0.6f));
        Material lit = PaintIn(D100Generated, "LensGreen", new Color(0.05f, 0.7f, 0.35f), 0.6f);
        lit.EnableKeyword("_EMISSION");
        lit.SetColor("_EmissionColor", new Color(0.1f, 2.2f, 1.1f));
        lit.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        green.Save("Lights green", root, lit);
        wood.Save("Shelters", root, PaintIn(D100Generated, "OldWood", new Color(0.42f, 0.30f, 0.20f), 0.15f));
        white.Save("White parts", root, PaintIn(D100Generated, "WhiteParts", new Color(0.72f, 0.71f, 0.68f), 0.25f));
        red.Save("Red parts", root, PaintIn(D100Generated, "RedParts", new Color(0.52f, 0.12f, 0.05f), 0.25f));
        Material gravel = Scanned(D100Generated, "Heap", "Gravel.jpg", "GravelNormal.png", 0.03f);
        gravel.color = new Color(0.95f, 0.85f, 0.70f);
        heap.Save("Gravel heaps", root, gravel);
        paint.Save("Rumble bars", root, AssetDatabase.LoadAssetAtPath<Material>(D100Generated + "/RoadPaint.mat"));
        Material signs = PaintIn(D100Generated, "Boards", Color.white, 0.3f);
        signs.mainTexture = Drawn("boards.png", false);
        boards.Save("Boards", root, signs);
    }
}
