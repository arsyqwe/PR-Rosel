using System.IO;
using System.Linq;
using Rosel.VehicleDynamics.DriveDemo;
using UnityEditor;
using UnityEngine;

/// <summary>The second piece of the D-100, from the crossing where the first one ends to the roundabout of Gerede, with the town. A scene of its own in the
/// same coordinates and heights (values in Tools/d100/gerede.py). Real: road, streets, buildings, forests, lake, names. Seen in street level pictures up to the
/// first crossroads: lamps, boards, sports centre, hostel. Estimated: everything else, above all storeys, shop fronts and the road beyond that crossroads.</summary>
public static partial class DriveDemoScene
{
    public const string GeredePath = "Assets/Gerede/Gerede.unity";
    const int Flats = 4;                                           // kind of building, beside those of RoadsideBuilder
    static readonly Rect GeredeTown = new Rect(6900f, 300f, 3090f, 2600f);      // TOWN in gerede.py

    [MenuItem("Rosel/Build Gerede Scene")]
    public static void BuildGerede()
    {
        var first = (D100Data, D100Generated, Near, FarArea, StartX);
        (D100Data, D100Generated, Near, FarArea, StartX) =
            ("Assets/Gerede/Data", "Assets/Gerede/Generated", new Rect(2400f, -400f, 7600f, 4000f), new Rect(-7000f, -7500f, 26000f, 18000f), 2560f);
        second = true;
        driven.Clear();
        (glassHall, whiteHall, colourHall, hostel, hostelRed) = (new Faces3(), new Faces3(), new Faces3(), new Faces3(), new Faces3());
        try
        {
            Directory.CreateDirectory(D100Generated);
            Build(GeredePath, D100, 14000f);
        }
        finally
        {
            (D100Data, D100Generated, Near, FarArea, StartX) = first;
            second = false;
        }
    }

    static readonly System.Collections.Generic.Dictionary<Vector2Int, System.Collections.Generic.List<Vector2>> driven = new System.Collections.Generic.Dictionary<Vector2Int, System.Collections.Generic.List<Vector2>>();

    /// <summary>Metres to the closest road that can be driven, and the way there; 300 if none is near. What stands further away needs no details.
    /// Yeniçağa is small: there everything counts as near.</summary>
    static float ToDriven(HillRoad road, Vector3 p, out Vector3 way)
    {
        way = default;
        if (!second) return 0f;
        const float size = 150f;
        Vector2Int Cell(Vector2 q) => new Vector2Int(Mathf.FloorToInt(q.x / size), Mathf.FloorToInt(q.y / size));
        if (driven.Count == 0)
        {
            void Put(Vector2 q) { if (!driven.TryGetValue(Cell(q), out var list)) driven[Cell(q)] = list = new System.Collections.Generic.List<Vector2>(); list.Add(q); }
            for (int i = 0; i < road.Count; i++) Put(road.Middle(i));
            foreach (HillRoad.SideRoad s in road.SideRoads) if (!s.Closed) for (int k = 0; k < s.At.Length; k += 3) Put(s.At[k]);
        }
        var at = new Vector2(p.x, p.z);
        Vector2Int c = Cell(at);
        float best = 300f;
        for (int i = -2; i <= 2; i++)
            for (int j = -2; j <= 2; j++)
                if (driven.TryGetValue(c + new Vector2Int(i, j), out var list))
                    foreach (Vector2 q in list)
                        if ((q - at).magnitude is var d && d < best) (best, way) = (d, new Vector3(q.x - at.x, 0f, q.y - at.y));
        return best;
    }

    static Faces3 glassHall, whiteHall, colourHall, hostel, hostelRed;
    static (Vector3 at, Vector3 right, float wide, float high, Rect px)[] names = new (Vector3, Vector3, float, float, Rect)[2];

    /// <summary>Buildings at the entrance that were seen: the two halls of the sports centre and the hostel. Ground plan from the map, heights estimated.</summary>
    static bool KnownHouse(HillRoad road, Vector3 middle, Vector3 u, float l, float w, float low, float floor)
    {
        bool Near(float x, float z) => Mathf.Abs(middle.x - x) + Mathf.Abs(middle.z - z) < 6f;
        bool pool = Near(6885f, 2203f), hall = Near(6953f, 2205f), home = Near(7168f, 2207f);
        if (!pool && !hall && !home) return false;
        road.Locate(middle.x, middle.z, out int i, out _, out _);
        var v = new Vector3(-u.z, 0f, u.x);
        Vector2 m = road.Middle(i);
        if (Vector3.Dot(v, new Vector3(m.x - middle.x, 0f, m.y - middle.z)) < 0f) { u = -u; v = -v; }      // v looks at the road
        Vector3 P(float a, float b) => middle + u * a + v * b;
        void Block(Faces3 f, float a, float b, float halfA, float halfB, float bottom, float top) => f.Box(P(a, b), u, v, halfA, halfB, bottom, top, 2f);
        if (home)
        {
            const int storeys = 5;
            float top = floor + storeys * 3f;
            Block(hostel, 0f, 0f, l, w, low - 1f, top);
            Block(hostelRed, -0.25f * l, 0f, 0.24f * l, w + 0.25f, floor + 3f, top + 0.5f);
            Block(hostelRed, 0f, 0f, l + 0.5f, w + 0.5f, top, top + 0.35f);
            for (int s = 0; s < storeys; s++)
                foreach (float a in new[] { -0.78f, -0.25f, 0.25f, 0.72f })
                    foreach (float b in new[] { w + 0.27f, -w - 0.27f }) Block(glassHall, a * l, b, 0.85f, 0.03f, floor + 3f * s + 0.9f, floor + 3f * s + 2.3f);
            names[1] = (P(0.5f * l, w + 0.3f) + Vector3.up * (top - 0.75f), -u, 0.9f * l, 0.14f * l, new Rect(768f, 1024f, 1024f, 160f));
            return true;
        }
        float high = floor + (pool ? 8f : 11f);
        Block(whiteHall, 0f, 0f, l, w, low - 1f, high);
        Block(whiteHall, 0f, 0f, l + 0.4f, w + 0.4f, high, high + 0.6f);
        int bays = Mathf.RoundToInt(2f * l / 4f);
        for (int k = 0; k < bays; k++)                             // glass between slats, a green or turquoise panel in every third bay
        {
            float a = -l + 2f * l * (k + 0.5f) / bays;
            Block(k % 3 == 1 ? colourHall : glassHall, a, w + 0.05f, l / bays - 0.18f, 0.05f, floor + 0.6f, high - 1.2f);
            Block(whiteHall, a, w + 0.12f, l / bays, 0.06f, floor + 3.9f, floor + 4.3f);
        }
        if (pool) names[0] = (P(0f, w + 0.5f) + Vector3.up * (high - 0.1f), -u, 15f, 15f * 160f / 1024f, new Rect(768f, 1184f, 1024f, 160f));
        return true;
    }

    /// <summary>Lamps, boards and traffic lights. Places are good to about 30 m.</summary>
    static void GeredeThings(Transform root, HillRoad road)
    {
        Faces3 steel = new Faces3(), boards = new Faces3(), black = new Faces3(), green = new Faces3(), wall = new Faces3();
        (Vector3 foot, Vector3 ahead, Vector3 right) Spot(int i, int side, float off)
        {
            Vector2 a = road.Ahead(i) * side;
            return (road.Beside(i, side * (road.HalfGap(i) + off)), new Vector3(a.x, 0f, a.y), new Vector3(a.y, 0f, -a.x));
        }
        bool Free(Vector3 p, float room) => road.ToSideRoad(p.x, p.z, out _) > room;
        int FreeNear(float x, int side, float off, float room)
        {
            int i = StationAt(road, x);
            for (int k = 0; k < 30; k++)
                foreach (int j in new[] { i + k, i - k })
                    if (j > 0 && j < road.Count - 1 && Free(Spot(j, side, off).foot, room)) return j;
            return i;
        }
        // Part of boards.png in pixels from the top left; right = to the right for the reader
        void Plate(Vector3 middle, Vector3 right, float w, float h, Rect px)
        {
            Vector3 P(float x, float y) => middle + right * (x * w / 2f) + Vector3.up * (y * h / 2f);
            Vector2 T(float x, float y) => new Vector2(x / 2048f, 1f - y / 1536f);
            boards.Add(new[] { P(-1, -1), P(-1, 1), P(1, 1), P(1, -1) }, new[] { T(px.xMin, px.yMax), T(px.xMin, px.yMin), T(px.xMax, px.yMin), T(px.xMax, px.yMax) });
            Vector3 back = Vector3.Cross(right, Vector3.up) * 0.04f;
            steel.Add(new[] { P(-1, -1) + back, P(1, -1) + back, P(1, 1) + back, P(-1, 1) + back }, new Vector2[4]);
        }
        void Board(float x, int side, float off, float w, float h, float bottom, Rect px, float leg = 0.07f)      // on two posts
        {
            (Vector3 foot, Vector3 ahead, Vector3 right) = Spot(FreeNear(x, side, off, 0.5f * w + 0.3f), side, off);
            Plate(foot + Vector3.up * (bottom + h / 2f), right, w, h, px);
            foreach (float s in new[] { -0.32f, 0.32f }) Bar(steel, foot + right * (s * w) + ahead * 0.1f - Vector3.up, foot + right * (s * w) + ahead * 0.1f + Vector3.up * (bottom + h), leg, leg);
        }
        void Lamp(Vector3 foot, Vector3 right, params float[] arms)
        {
            Vector3 top = foot + Vector3.up * 10.5f;
            Bar(steel, foot - Vector3.up, top, 0.10f, 0.05f);
            foreach (float s in arms)
            {
                Vector3 end = top + right * (1.7f * s) + Vector3.up * 0.45f;
                Bar(steel, top, end, 0.035f, 0.03f);
                Shine(end + right * (0.35f * s) - Vector3.up * 0.12f, 0);
                Bar(black, end - right * (0.1f * s), end + right * (0.75f * s) + Vector3.up * 0.08f, 0.10f, 0.07f);
            }
        }

        for (int i = StationAt(road, 4410f); i < road.Count - 4; i += 8)
        {
            if (road.HalfGap(i) < 8.5f)
            {
                (Vector3 foot, _, Vector3 right) = Spot(i, 1, -road.HalfGap(i));
                if (Free(foot, 2f)) Lamp(foot, right, -1f, 1f);
            }
            else
                foreach (int side in new[] { -1, 1 })              // the median is wide: one row for each carriageway
                {
                    (Vector3 foot, _, Vector3 right) = Spot(i, side, -HillRoad.Lane - 2.2f);
                    if (Free(foot, 1.5f)) Lamp(foot, right, 1f);
                }
        }

        Board(4830f, 1, 17f, 7f, 2.8f, 2.6f, new Rect(640f, 768f, 640f, 256f), 0.12f);
        Board(6240f, 1, HillRoad.OuterRail + 3f, 3.6f, 1.45f, 2.2f, new Rect(640f, 512f, 640f, 256f));
        Board(6560f, 1, HillRoad.OuterRail + 3.2f, 3.8f, 3.1f, 2.2f, new Rect(0f, 512f, 640f, 512f), 0.1f);
        Board(6905f, 1, -HillRoad.Lane - 2f, 0.9f, 1.2f, 0.9f, new Rect(1280f, 512f, 384f, 512f), 0.03f);
        Board(7135f, 1, -HillRoad.Lane - 2f, 0.9f, 1.2f, 0.5f, new Rect(1664f, 512f, 384f, 512f), 0.03f);
        Board(7040f, -1, HillRoad.OuterRail + 4f, 4.2f, 2.8f, 9f, new Rect(0f, 1024f, 768f, 512f), 0.16f);       // the tall board of the filling station

        // A beam over the eastbound lanes with three boards, before the crossroads
        {
            int i = StationAt(road, 6990f);
            const float left = HillRoad.InnerRail - 0.9f, end = HillRoad.OuterRail + 1.2f;
            (Vector3 a, Vector3 ahead, Vector3 right) = Spot(i, 1, left);
            Vector3 b = Spot(i, 1, end).foot;
            float low = Mathf.Max(a.y, b.y) + 5.6f, wide = end - left;
            foreach (Vector3 foot in new[] { a, b }) Bar(steel, foot - Vector3.up, new Vector3(foot.x, low + 1.7f, foot.z), 0.16f, 0.16f);
            Vector3 A = new Vector3(a.x, low + 1.55f, a.z), B = new Vector3(b.x, low + 1.55f, b.z);
            Bar(steel, A, B, 0.14f, 0.14f);
            float scale = (wide - 0.6f) / 2048f, x = 0.3f;
            foreach (Rect px in new[] { new Rect(0f, 0f, 640f, 512f), new Rect(640f, 0f, 768f, 512f), new Rect(1408f, 0f, 640f, 512f) })
            {
                float w = px.width * scale;
                Plate(new Vector3(a.x, low + 1.45f, a.z) + right * (x + w / 2f) - ahead * 0.2f, right, w - 0.1f, px.height * scale, px);
                x += w;
            }
        }
        // Lattice beam with cameras over both carriageways
        {
            int i = StationAt(road, 6030f);
            Vector3 a = Spot(i, -1, HillRoad.OuterRail + 1.2f).foot, b = Spot(i, 1, HillRoad.OuterRail + 1.2f).foot;
            float low = Mathf.Max(a.y, b.y) + 6f;
            Vector3 At(float t, float y) { Vector3 p = Vector3.Lerp(a, b, t); p.y = low + y; return p; }
            foreach (Vector3 foot in new[] { a, b }) Bar(steel, foot - Vector3.up, new Vector3(foot.x, low + 0.9f, foot.z), 0.17f, 0.17f);
            const int bays = 20;
            for (int k = 0; k < bays; k++)
            {
                float s = (float)k / bays, t = (k + 1f) / bays;
                Bar(steel, At(s, 0f), At(t, 0f), 0.06f, 0.06f);
                Bar(steel, At(s, 0.9f), At(t, 0.9f), 0.06f, 0.06f);
                Bar(steel, At(s, k % 2 == 0 ? 0f : 0.9f), At(t, k % 2 == 0 ? 0.9f : 0f), 0.035f, 0.035f);
                if (k % 4 == 2) Bar(black, At(s, 0.25f), At(s, 0.25f) + Spot(i, 1, 0f).ahead * 0.5f, 0.11f, 0.11f);
            }
        }

        // Traffic lights at the crossroads
        foreach (int side in new[] { 1, -1 })
            foreach (float off in new[] { HillRoad.InnerRail - 0.6f, HillRoad.OuterRail + 0.7f })
            {
                (Vector3 foot, Vector3 ahead, Vector3 right) = Spot(FreeNear(side > 0 ? 7150f : 7215f, side, off, 1f), side, off);
                Bar(steel, foot - Vector3.up, foot + Vector3.up * 3.6f, 0.06f, 0.06f);
                Vector3 box = foot - ahead * 0.22f;
                black.Box(box, right, ahead, 0.17f, 0.13f, foot.y + 2.4f, foot.y + 3.5f, 1f);
                Vector3 c = box - ahead * 0.14f;
                c.y = foot.y + 2.6f;
                var ring = new Vector3[12];
                for (int j = 0; j < 12; j++) ring[j] = c + (right * Mathf.Cos(-j * Mathf.PI / 6f) + Vector3.up * Mathf.Sin(-j * Mathf.PI / 6f)) * 0.115f;
                green.Add(ring, new Vector2[12]);
            }

        // Low stone wall in front of the sports centre
        for (float x = 6850f; x < 6985f; x += 5f)
        {
            int i = StationAt(road, x);
            const float off = HillRoad.OuterRail + 9f;
            Vector3 a = Spot(i, -1, off).foot, b = Spot(i + 1, -1, off).foot, mid = (a + b) / 2f, along = (b - a).normalized;
            if (!Free(mid, 3f)) continue;
            float y = Ground(road, mid.x, mid.z);
            wall.Box(mid, along, new Vector3(along.z, 0f, -along.x), (b - a).magnitude / 2f, 0.25f, y - 0.8f, y + 1f, 2.3f);
        }

        // Small roundabouts: a round stone bed with earth in the middle, where the car may not go (HillRoad: 5 m from the edge of an open street)
        var earth = new Faces3();
        foreach (HillRoad.SideRoad s in road.SideRoads)
        {
            int n = s.At.Length;
            if (s.Closed || n < 9 || (s.At[0] - s.At[n - 1]).magnitude > 1.5f || !road.Town.Contains(s.At[0])) continue;
            Vector2 middle = Vector2.zero;
            for (int k = 0; k < n - 1; k++) middle += s.At[k] / (n - 1);
            float radius = Enumerable.Range(0, n).Min(k => (s.At[k] - middle).magnitude - s.Half[k]) - 5f;
            if (radius < 0.5f) continue;
            const int parts = 32;
            Vector3 c = new Vector3(middle.x, Ground(road, middle.x, middle.y), middle.y);
            Vector3 At(int k, float r, float y) => c + new Vector3(Mathf.Cos(k * 2f * Mathf.PI / parts) * r, y, Mathf.Sin(k * 2f * Mathf.PI / parts) * r);
            float inner = radius - 0.3f;
            for (int k = 0; k < parts; k++)
            {
                Vector3 along = (At(k + 1, 1f, 0f) - At(k, 1f, 0f)).normalized;
                wall.Outward(c, 2.3f, along, At(k, radius, -1f), At(k + 1, radius, -1f), At(k + 1, radius, 0.65f), At(k, radius, 0.65f));
                wall.Outward(c, 2.3f, along, At(k, radius, 0.65f), At(k + 1, radius, 0.65f), At(k + 1, inner, 0.65f), At(k, inner, 0.65f));
                earth.Outward(c, 1f, along, At(k, inner, 0.60f), At(k + 1, inner, 0.60f), c + Vector3.up * (0.60f + 0.05f * inner));
            }
        }
        if (earth.At.Count > 0) earth.Save("Gerede flower beds", root, AssetDatabase.LoadAssetAtPath<Material>(D100Generated + "/Land.mat"));

        foreach (var (at, right, wide, high, px) in names) if (wide > 0f) Plate(at, right, wide, high, px);

        Material signs = PaintIn(D100Generated, "Boards", Color.white, 0.3f), rock = Scanned(D100Generated, "StoneWall", "StoneWall.jpg", "StoneWallNormal.png", 0.05f, 1.5f);
        signs.mainTexture = Drawn("boards.png", false);
        boards.Save("Gerede boards", root, signs);
        steel.Save("Gerede masts", root, AssetDatabase.LoadAssetAtPath<Material>(D100Generated + "/Galvanized.mat"));
        black.Save("Gerede lamp heads", root, AssetDatabase.LoadAssetAtPath<Material>(D100Generated + "/DarkMetal.mat"));
        wall.Save("Gerede stone wall", root, rock);
        Material lit = PaintIn(D100Generated, "LensGreen", new Color(0.05f, 0.7f, 0.35f), 0.6f);
        lit.EnableKeyword("_EMISSION");
        lit.SetColor("_EmissionColor", new Color(0.1f, 2.2f, 1.1f));
        green.Save("Gerede lights", root, lit);
        whiteHall.Save("Sports centre", root, Worn("HallWhite", 0, new Color(0.80f, 0.80f, 0.79f), Vector2.one * 2f, 0.06f));
        glassHall.Save("Sports centre glass", root, PaintIn(D100Generated, "HallGlass", new Color(0.05f, 0.10f, 0.12f), 0.92f));
        colourHall.Save("Sports centre panels", root, PaintIn(D100Generated, "HallPanels", new Color(0.05f, 0.45f, 0.42f), 0.4f));
        hostel.Save("Hostel", root, Worn("HostelCream", 0, new Color(0.74f, 0.66f, 0.48f), Vector2.one * 2f, 0.06f));
        hostelRed.Save("Hostel red", root, Worn("HostelRed", 0, new Color(0.52f, 0.13f, 0.09f), Vector2.one * 2f, 0.06f));
    }
}
