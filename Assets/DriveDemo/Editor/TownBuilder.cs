using System.Collections.Generic;
using System.IO;
using Rosel.VehicleDynamics.DriveDemo;
using UnityEditor;
using UnityEngine;

/// <summary>What fills the town of Yeniçağa between its houses: shops, footways, yards, garden walls, poles with wires, parked cars.
/// Real: streets and buildings, name and place of the shops and offices in Tools/d100/town.py. Everything else is an estimate:
/// no picture of the inside of the town was at hand. Only to be seen: the car drives through walls and parked cars.</summary>
public static partial class DriveDemoScene
{
    struct Standing { public Vector3 Middle, U, V; public float L, W; public bool Shop, Timber; }

    static readonly Rect TownArea = new Rect(-6750f, -1500f, 2050f, 1100f);
    static readonly List<Standing> standing = new List<Standing>();
    static readonly Dictionary<Vector2Int, List<(Vector3 middle, Vector3 u, float l, float w)>> plots = new Dictionary<Vector2Int, List<(Vector3, Vector3, float, float)>>();
    static readonly Dictionary<Vector3, int> named = new Dictionary<Vector3, int>();       // building -> its sign
    static Faces3 shopSigns, awnings;
    static int signRows, signKinds;

    // Buildings and lamps with the looks of the real ones: made in SeenTown.cs, which only the local copy has (Street View, see Tools/d100/README.md)
    static partial void SeenPlan(ref (Vector3 middle, float l, float w, Vector3 u, float tall, int kind)[] all);
    static partial void SeenHouse(HillRoad road, Vector3 middle, Vector3 u, float l, float w, float low, float floor, int kind, Dictionary<Vector2Int, HouseParts> full, ref bool done);
    static partial void SeenPaint(Vector3 middle, ref Faces3 wall);
    static partial void SeenLamp(Vector3 foot, Vector3 along, Vector3 inward, ref bool done);
    static partial void SeenTrees(HillRoad road, List<Vector4> trees);
    static partial void SeenFootway(Vector3 middle, ref bool paved);
    static partial void SeenTown(Transform root, HillRoad road);

    static bool InTown(Vector3 p) => TownArea.Contains(new Vector2(p.x, p.z));
    static Vector2Int Plot(Vector3 p) => new Vector2Int(Mathf.FloorToInt(p.x / 60f), Mathf.FloorToInt(p.z / 60f));

    static void PlanTown((Vector3 middle, float l, float w, Vector3 u, float tall, int kind)[] all)
    {
        standing.Clear(); plots.Clear(); named.Clear();
        (shopSigns, awnings) = (new Faces3(), new Faces3());
        foreach (var b in all)
        {
            if (!InTown(b.middle)) continue;
            if (!plots.TryGetValue(Plot(b.middle), out var list)) plots[Plot(b.middle)] = list = new List<(Vector3, Vector3, float, float)>();
            list.Add((b.middle, b.u, b.l, b.w));
        }
        using var file = new BinaryReader(File.OpenRead(D100Data + "/places.bytes"));
        signRows = file.ReadInt32();
        int count = file.ReadInt32();
        signKinds = file.ReadInt32();
        for (int k = 0; k < count; k++)
        {
            var at = new Vector3(file.ReadSingle(), 0f, file.ReadSingle());
            float best = 40f;
            Vector3 which = default;
            foreach (var b in all)
                if (b.kind != Mosque && 4f * b.l * b.w > 60f && 4f * b.l * b.w < 900f && !named.ContainsKey(b.middle) && ToPlot(at, b.middle, b.u, b.l, b.w) is var d && d < best) (best, which) = (d, b.middle);
            if (best < 40f) named[which] = k;
        }
    }

    /// <summary>Metres from a point to the walls of a building; 0 inside.</summary>
    static float ToPlot(Vector3 p, Vector3 middle, Vector3 u, float l, float w)
    {
        Vector3 q = p - middle;
        float a = Mathf.Max(0f, Mathf.Abs(q.x * u.x + q.z * u.z) - l), b = Mathf.Max(0f, Mathf.Abs(-q.x * u.z + q.z * u.x) - w);
        return Mathf.Sqrt(a * a + b * b);
    }

    /// <summary>The building closest to a point, up to about 60 m away.</summary>
    static float Closest(Vector3 p, out Vector3 which)
    {
        float best = 60f;
        which = default;
        Vector2Int c = Plot(p);
        for (int i = -1; i <= 1; i++)
            for (int j = -1; j <= 1; j++)
                if (plots.TryGetValue(c + new Vector2Int(i, j), out var list))
                    foreach (var b in list)
                        if (ToPlot(p, b.middle, b.u, b.l, b.w) is var d && d < best) (best, which) = (d, b.middle);
        return best;
    }

    /// <summary>Metres past the edge of the D-100 or of the nearest street.</summary>
    static float ToAnyRoad(HillRoad road, Vector3 p)
    {
        road.Locate(p.x, p.z, out int i, out _, out double d);
        return Mathf.Min(Mathf.Abs((float)d) - road.HalfGap(i) - HillRoad.Lane - HillRoad.OuterShoulder, (float)road.ToSideRoad(p.x, p.z, out _));
    }

    /// <summary>Way from a building to the middle of the closest street, or of the D-100.</summary>
    static Vector3 ToStreet(HillRoad road, Vector3 middle)
    {
        road.Locate(middle.x, middle.z, out int i, out _, out double off);
        Vector3 main = road.Beside(i, Mathf.Sign((float)off) * road.HalfGap(i)) - middle;
        main.y = 0f;
        float best = main.sqrMagnitude;
        Vector3 way = main;
        foreach (HillRoad.SideRoad s in road.SideRoads)
            for (int k = 0; k < s.At.Length; k += 2)
            {
                var q = new Vector3(s.At[k].x - middle.x, 0f, s.At[k].y - middle.z);
                if (q.sqrMagnitude < best) (best, way) = (q.sqrMagnitude, q);
            }
        facesMain = way == main;
        return way.sqrMagnitude < 0.01f ? Vector3.forward : way;
    }

    static bool facesMain;                                        // set by ToStreet for the building in hand

    static bool IsShop(Home kind, Vector3 middle, Vector3 toStreet, float w)
    {
        if (named.ContainsKey(middle)) return true;
        if (kind != Home.Two && kind != Home.Block || toStreet.magnitude - w > (facesMain ? 45f : 17f)) return false;
        bool centre = middle.x > -6050f && middle.x < -5420f && middle.z > -1180f && middle.z < -780f;
        return At(middle + Vector3.one * 9f).NextDouble() < (centre ? 0.80 : facesMain ? 0.60 : 0.22);
    }

    static void ShopFront(HouseParts to, Vector3 middle, Vector3 u, Vector3 v, float l, float w, float floor, float low)
    {
        System.Random random = At(middle + Vector3.one * 5f);
        Vector3 P(float a, float b, float y) { Vector3 p = middle + u * a + v * b; p.y = y; return p; }
        void Block(Faces3 f, float a, float b, float halfA, float halfB, float bottom, float top) => f.Box(P(a, b, 0f), u, v, halfA, halfB, bottom, top, 1f);
        int units = named.ContainsKey(middle) ? 1 : Mathf.Max(1, Mathf.RoundToInt(2f * l / 6.5f));
        float half = l / units;
        for (int k = 0; k < units; k++)
        {
            float a = -l + half * (2 * k + 1), h = half - 0.25f, door = a + (random.Next(3) - 1) * h * 0.55f;
            Block(to.Glass, a, w + 0.02f, h, 0.03f, floor + 1.25f, floor + 2.30f);
            Block(random.NextDouble() < 0.6 ? to.Curtains : to.Frames, a, w + 0.02f, h, 0.03f, floor + 0.35f, floor + 1.25f);     // goods and posters behind the lower half
            Block(to.Plinth, a, w + 0.05f, h, 0.06f, low - 0.3f, floor + 0.35f);
            int panes = Mathf.Max(2, Mathf.RoundToInt(2f * h / 1.5f));
            for (int j = 0; j <= panes; j++) Block(to.Iron, Mathf.Lerp(a - h, a + h, (float)j / panes), w + 0.05f, 0.035f, 0.05f, floor + 0.35f, floor + 2.30f);
            Block(to.Iron, a, w + 0.05f, h, 0.05f, floor + 0.35f, floor + 0.42f);
            Block(to.Glass, door, w + 0.09f, 0.48f, 0.03f, floor + 0.02f, floor + 2.10f);
            foreach (int side in new[] { -1, 1 }) Block(to.Iron, door + side * 0.5f, w + 0.10f, 0.04f, 0.05f, floor, floor + 2.14f);
            Block(to.Plinth, door, w + 0.55f, 0.9f, 0.5f, low - 0.3f, floor);
            // the name over it
            int cell = named.TryGetValue(middle, out int own) ? own : named.Count == 0 && signKinds == 0 ? 0 : FirstKind + random.Next(signKinds);
            float bottom = floor + 2.34f, top = floor + 2.92f, wide = Mathf.Min(h, 3.4f);
            Block(to.Iron, a, w + 0.10f, wide, 0.10f, bottom, top);
            float x0 = 0.5f * (cell % 2) + 0.004f, x1 = x0 + 0.492f, y1 = 1f - (float)(cell / 2) / signRows - 0.002f, y0 = y1 - 1f / signRows + 0.004f;
            Vector3[] q = { P(a - wide, w + 0.215f, bottom), P(a - wide, w + 0.215f, top), P(a + wide, w + 0.215f, top), P(a + wide, w + 0.215f, bottom) };
            Vector2[] uv = { new Vector2(x1, y0), new Vector2(x1, y1), new Vector2(x0, y1), new Vector2(x0, y0) };
            if (Vector3.Dot(Vector3.Cross(q[1] - q[0], q[2] - q[0]), v) < 0f) { System.Array.Reverse(q); System.Array.Reverse(uv); }
            if (Vector3.Dot(Vector3.Cross(v, Vector3.up), u) > 0f) for (int j = 0; j < 4; j++) uv[j].x = x0 + x1 - uv[j].x;
            shopSigns.Add(q, uv);
            if (random.NextDouble() < 0.35)                       // awning; its colour is picked by the texture coordinate
            {
                float y = floor + 2.30f, stripe = (random.Next(4) + 0.5f) / 4f;
                Vector3[] c = { P(a - h, w + 0.2f, y), P(a + h, w + 0.2f, y), P(a + h, w + 1.5f, y - 0.45f), P(a - h, w + 1.5f, y - 0.45f) };
                var one = new[] { new Vector2(stripe, 0.5f), new Vector2(stripe, 0.5f), new Vector2(stripe, 0.5f), new Vector2(stripe, 0.5f) };
                awnings.Add(c, one);
                System.Array.Reverse(c);
                awnings.Add(c, one);
            }
        }
    }

    static int FirstKind => 15;                                   // signs 0..14 belong to real places

    // ---- everything between the houses ---------------------------------------------------------------------------------

    static void Town(Transform root, HillRoad road)
    {
        int columns = (int)TownArea.width, rows = (int)TownArea.height;
        var bare = new byte[(columns * rows + 7) / 8];
        void Bare(Vector3 p)
        {
            for (int i = 0; i < 2; i++)
                for (int j = 0; j < 2; j++)
                {
                    int x = Mathf.FloorToInt(p.x - TownArea.x - 0.5f) + i, z = Mathf.FloorToInt(p.z - TownArea.y - 0.5f) + j;
                    if (x >= 0 && z >= 0 && x < columns && z < rows) bare[(z * columns + x) >> 3] |= (byte)(1 << ((z * columns + x) & 7));
                }
        }
        Faces3 paving = new Faces3(), kerb = new Faces3(), yard = new Faces3(), poles = new Faces3(), wires = new Faces3(), lamps = new Faces3();
        var chunks = new Dictionary<Vector2Int, HouseParts>();
        HouseParts Part(Vector3 p)
        {
            var key = new Vector2Int(Mathf.FloorToInt(p.x / 500f), Mathf.FloorToInt(p.z / 500f));
            if (!chunks.TryGetValue(key, out HouseParts h)) chunks[key] = h = new HouseParts();
            return h;
        }
        Vector3 Land(Vector3 p, float up) { p.y = Mathf.Max(Ground(road, p.x, p.z), (float)road.Height(p.x, p.z)) + up; return p; }
        void Flat(Faces3 f, Vector3 a, Vector3 b, Vector3 c, Vector3 d, float metres)
        {
            Vector3[] q = { a, b, c, d };
            if (Vector3.Cross(q[1] - q[0], q[2] - q[0]).y < 0f) System.Array.Reverse(q);
            f.Add(q, System.Array.ConvertAll(q, p => new Vector2(p.x, p.z) / metres));
        }

        // --- footways: beside the D-100 where the houses stand close, and along the streets
        int from = StationAt(road, -6450f), until = StationAt(road, -5060f);
        foreach (int side in new[] { -1, 1 })
            for (float i = from; i < until; i += 0.5f)
            {
                Vector3 On(float at, float off)
                {
                    int k = (int)at;
                    Vector3 p = Vector3.Lerp(road.Beside(k, side * (road.HalfGap(k) + off)), road.Beside(k + 1, side * (road.HalfGap(k + 1) + off)), at - k);
                    p.y = (float)road.Height(p.x, p.z) + 0.15f;
                    return p;
                }
                float near = HillRoad.OuterRail + 0.05f;
                Vector3 mid = On(i + 0.25f, near + 1.6f);
                if (road.ToSideRoad(mid.x, mid.z, out _) < 1.6) continue;
                bool paved = true;
                SeenFootway(mid, ref paved);
                if (!paved)                                        // concrete up to the shoulder
                {
                    Vector3 Low(float at, float off) => On(at, off) + Vector3.down * 0.13f;
                    float edge = HillRoad.Lane + HillRoad.OuterShoulder - 0.1f;
                    Flat(yard, Low(i, edge), Low(i + 0.5f, edge), On(i + 0.5f, near), On(i, near), 1f);
                    for (float s = 0f; s < 0.5f; s += 0.12f) { Bare(On(i + s, edge + 0.3f)); Bare(On(i + s, near)); }
                }
                for (float o = 0f; o < 3f; o += 1.5f)
                {
                    Flat(paved ? paving : yard, On(i, near + o), On(i + 0.5f, near + o), On(i + 0.5f, near + o + 1.5f), On(i, near + o + 1.5f), paved ? 1.6f : 1f);
                    for (float s = 0f; s < 0.5f; s += 0.12f) { Bare(On(i + s, near + o)); Bare(On(i + s, near + o + 0.8f)); Bare(On(i + s, near + o + 1.5f)); }
                }
            }
        int poleCount = 0, cars = 0;
        var paints = new Faces3[5];
        for (int k = 0; k < 5; k++) paints[k] = new Faces3();
        Faces3 windows = new Faces3(), rubber = new Faces3(), bright = new Faces3(), redLamp = new Faces3();
        float FromMain(Vector2 p) { road.Locate(p.x, p.y, out int i, out _, out double d); return Mathf.Abs((float)d) - road.HalfGap(i) - HillRoad.Lane - HillRoad.OuterShoulder; }
        int number = 0;
        foreach (HillRoad.SideRoad s in road.SideRoads)
        {
            number++;
            if (!s.Tarmac || s.OneWay) continue;
            var random = new System.Random(number * 31 + 7);
            int n = s.At.Length;
            Vector2 Ahead(int i) => (s.At[Mathf.Min(i + 1, n - 1)] - s.At[Mathf.Max(i - 1, 0)]).normalized;
            Vector3 On(int i, float off) { Vector2 a = Ahead(i), q = s.At[i] + new Vector2(a.y, -a.x) * off; return new Vector3(q.x, (float)road.Height(q.x, q.y), q.y); }
            foreach (int side in new[] { -1, 1 })
            {
                bool Clear(int i, float off, float room)
                {
                    Vector3 p = On(i, side * off);
                    return road.ToSideRoad(p.x, p.z, out _) > room && FromMain(new Vector2(p.x, p.z)) > 3.4f;
                }
                for (int i = 0; i + 1 < n; i++)
                {
                    if (!TownArea.Contains(s.At[i]) || FromMain(s.At[i]) > 300f || !Clear(i, s.Half[i] + 1.4f, 1.0f) || !Clear(i + 1, s.Half[i + 1] + 1.4f, 1.0f)) continue;
                    Vector3 up = Vector3.up * 0.16f, a = On(i, side * s.Half[i]) + up, b = On(i + 1, side * s.Half[i + 1]) + up;
                    Vector3 c = On(i + 1, side * (s.Half[i + 1] + 1.6f)) + up, d = On(i, side * (s.Half[i] + 1.6f)) + up;
                    Flat(paving, a, b, c, d, 1.6f);
                    kerb.Outward((c + d) / 2f, 1f, (b - a).normalized, a - up, b - up, b, a);
                    Bare((a + d) / 2f); Bare(d);
                }
            }
            // poles with a lamp and wires on one side of the street
            float hang = number % 2 == 0 ? 1f : -1f;
            Vector3? last = null;
            for (int i = 6; i < n - 3; i++)
            {
                if (i % 22 != 6) continue;
                float off = hang * (s.Half[i] + 1.35f);
                Vector3 foot = On(i, off);
                if (!InTown(foot) || FromMain(s.At[i]) > 420f || FromMain(new Vector2(foot.x, foot.z)) < 4f || road.ToSideRoad(foot.x, foot.z, out _) < 1.0 || Closest(foot, out _) < 0.5f) { last = null; continue; }
                Vector2 a = Ahead(i);
                Vector3 inward = new Vector3(a.y, 0f, -a.x) * -hang, along = new Vector3(a.x, 0f, a.y), head = foot + Vector3.up * 8.4f;
                bool lit = false;
                SeenLamp(foot, along, inward, ref lit);
                if (lit) { last = null; continue; }
                Bar(poles, foot - Vector3.up * 0.3f, head, 0.14f, 0.085f);
                Bar(poles, head - inward * 0.55f - Vector3.up * 0.25f, head + inward * 0.55f - Vector3.up * 0.25f, 0.04f, 0.04f);
                Bar(poles, foot + Vector3.up * 6.9f, foot + Vector3.up * 7.3f + inward * 1.3f, 0.025f, 0.025f);
                lamps.Box(foot + inward * 1.5f, along, inward, 0.09f, 0.26f, foot.y + 7.24f, foot.y + 7.33f, 1f);
                if (last is Vector3 before && (before - head).magnitude < 45f)
                    foreach (float w in new[] { -0.5f, 0f, 0.5f })
                        for (int k = 0; k < 6; k++)
                        {
                            Vector3 W(float t) => Vector3.Lerp(before, head, t) + inward * w + Vector3.down * (0.2f + 2.2f * t * (1f - t));
                            Bar(wires, W(k / 6f), W((k + 1) / 6f), 0.011f, 0.011f);
                        }
                last = head;
                poleCount++;
            }
            // parked cars, half on the footway
            for (int i = 8; i < n - 6; i += 4 + random.Next(9))
            {
                float side = random.Next(2) == 0 ? 1f : -1f;
                Vector3 at = On(i, side * (s.Half[i] - 0.55f));
                float main = FromMain(s.At[i]);
                if (!InTown(at) || main > 260f || main < 14f || random.NextDouble() > (main < 200f ? 0.42 : 0.25) || Closest(at, out _) < 1.3f) continue;
                bool crossing = false;
                foreach (int k in new[] { -5, 5 }) { Vector3 q = On(Mathf.Clamp(i + k, 0, n - 1), side * (s.Half[i] + 1.6f)); crossing |= road.ToSideRoad(q.x, q.z, out _) < 0.8; }
                if (crossing) continue;
                Vector2 a = Ahead(i) * side;                       // keeps to the right
                ParkedCar(paints[random.Next(8) switch { < 3 => 0, < 5 => 1, 5 => 2, 6 => 3, _ => 4 }], windows, rubber, bright, redLamp, at + Vector3.up * 0.04f, new Vector3(a.x, 0f, a.y), random.Next(3));
                cars++;
            }
        }

        // --- yards: concrete round every building, up to the street in front of a shop; walls and fences round the gardens
        int walls = 0;
        foreach (Standing b in standing)
        {
            if (ToAnyRoad(road, b.Middle) < -1f) continue;
            var random = At(b.Middle + Vector3.one * 11f);
            float R(float x, float y) => x + (y - x) * (float)random.NextDouble();
            Vector3 P(float x, float y) => b.Middle + b.U * x + b.V * y;
            float front = b.Shop ? 9f : R(2.5f, 4.5f), rest = b.Shop ? 2.5f : 1.3f;
            int nx = Mathf.CeilToInt((2f * (b.L + rest)) / 1.8f), ny = Mathf.CeilToInt((2f * b.W + rest + front) / 1.8f);
            float X(int i) => Mathf.Lerp(-b.L - rest, b.L + rest, (float)i / nx);
            float Y(int j) => Mathf.Lerp(-b.W - rest, b.W + front, (float)j / ny);
            for (int i = 0; i < nx; i++)
                for (int j = 0; j < ny; j++)
                {
                    Vector3 mid = P((X(i) + X(i + 1)) / 2f, (Y(j) + Y(j + 1)) / 2f);
                    if (Mathf.Abs((X(i) + X(i + 1)) / 2f) < b.L - 1.8f && Mathf.Abs((Y(j) + Y(j + 1)) / 2f) < b.W - 1.8f) continue;       // under the house
                    if (ToAnyRoad(road, mid) < (b.Shop ? 1.2f : 2.4f) || Closest(mid, out Vector3 whose) < 60f && whose != b.Middle) continue;
                    Flat(yard, Land(P(X(i), Y(j)), 0.12f), Land(P(X(i + 1), Y(j)), 0.12f), Land(P(X(i + 1), Y(j + 1)), 0.12f), Land(P(X(i), Y(j + 1)), 0.12f), 1f);
                    Bare(mid);
                }
            if (b.Shop)                                            // customers' cars
            {
                for (float x = -b.L + 1.5f; x < b.L - 1f; x += 2.9f)
                {
                    Vector3 at = P(x, b.W + 5.2f);
                    if (random.NextDouble() > 0.28 || ToAnyRoad(road, at) < 3.2f || Closest(at, out Vector3 whose) < 3f || whose != b.Middle) continue;
                    ParkedCar(paints[random.Next(5)], windows, rubber, bright, redLamp, Land(at, 0.13f), random.Next(2) == 0 ? b.V : -b.V, random.Next(3));
                    cars++;
                }
                continue;
            }
            HouseParts part = Part(b.Middle);
            int kind = random.Next(10);                            // plastered, stone, planks, iron on a low wall
            Faces3 bound = kind < 5 ? part.Walls[0] : kind < 7 ? part.Stone : kind < 8 ? part.Planks : part.Plinth;
            float high = kind < 5 ? R(1.1f, 1.7f) : kind < 7 ? 1.0f : kind < 8 ? 1.5f : 0.45f, aside = R(3f, 6f), ahead = R(4f, 8f), behind = R(3f, 8f);
            const float piece = 2.4f;
            void Fence(Vector3 a, Vector3 to, float gate)
            {
                Vector3 along = (to - a).normalized, out_ = new Vector3(along.z, 0f, -along.x);
                float length = (to - a).magnitude;
                int parts = Mathf.Max(1, Mathf.RoundToInt(length / piece));
                float half = length / parts / 2f;
                for (int k = 0; k < parts; k++)
                {
                    float at = (2 * k + 1) * half;
                    if (Mathf.Abs(at - gate) < 1.9f) continue;
                    Vector3 c = a + along * at;
                    if (ToAnyRoad(road, c - along * half) < 1.9f || ToAnyRoad(road, c + along * half) < 1.9f || ToAnyRoad(road, c) < 1.9f) continue;
                    if (Closest(c, out Vector3 whose) < 0.8f || whose != b.Middle) continue;       // the neighbour's ground
                    float low = Mathf.Min(yardHeight(c - along * half), yardHeight(c + along * half)), top = Mathf.Max(yardHeight(c - along * half), yardHeight(c + along * half)) + high;
                    bound.Box(c, along, out_, half, 0.09f, low - 0.3f, top, kind >= 5 && kind < 7 ? 3f : kind == 7 ? 2f : 1f);
                    if (kind != 7 && kind < 8) part.Plinth.Box(c, along, out_, half, 0.13f, top, top + 0.05f, 1f);
                    if (kind >= 8)
                    {
                        part.Iron.Box(c, along, out_, half, 0.02f, top + 0.75f, top + 0.79f, 1f);
                        for (int bar = 0; bar < 6; bar++) part.Iron.Box(c + along * (half * ((2 * bar + 1) / 6f - 1f)), along, out_, 0.014f, 0.014f, top, top + 0.75f, 1f);
                    }
                    walls++;
                }
            }
            float left = -b.L - aside, right = b.L + aside, back = -b.W - behind, face = b.W + ahead;
            Fence(P(left, face), P(right, face), -left + R(-1f, 1f) * b.L * 0.5f);
            Fence(P(left, back), P(right, back), -9f);
            Fence(P(left, back), P(left, face), -9f);
            Fence(P(right, back), P(right, face), -9f);
            // a shed or a stack of firewood behind the house
            Vector3 spot = P(R(-0.7f, 0.7f) * b.L, back + 1.7f);
            if (random.NextDouble() < 0.5 && ToAnyRoad(road, spot) > 3.5f && Closest(spot, out Vector3 near) > 2.4f && near == b.Middle)
            {
                float g = yardHeight(spot);
                if (random.NextDouble() < 0.6)
                {
                    part.Planks.Box(spot, b.U, b.V, 1.6f, 1.1f, g - 0.3f, g + 2.0f, 2f);
                    part.Sheet.Box(spot, b.U, b.V, 1.8f, 1.3f, g + 2.0f, g + 2.07f, 3f);
                }
                else part.Beams.Box(spot, b.U, b.V, 1.9f, 0.45f, g - 0.1f, g + 1.3f, 0.7f);
            }
        }

        // no blades where the satellite shows bare ground
        var cover = new Texture2D(2, 2);
        cover.LoadImage(File.ReadAllBytes(D100Data + "/near_cover.png"));
        Color32[] pixels = cover.GetPixels32();
        for (int z = 0; z < rows; z++)
            for (int x = 0; x < columns; x++)
            {
                int px = (int)((TownArea.x + x + 0.5f - Near.x) / Near.width * cover.width), pz = (int)((TownArea.y + z + 0.5f - Near.y) / Near.height * cover.height);
                if (pixels[pz * cover.width + px].a < 150) bare[(z * columns + x) >> 3] |= (byte)(1 << ((z * columns + x) & 7));
            }
        Object.DestroyImmediate(cover);
        var grass = root.GetComponent<RoadsideGrass>();
        grass.KeepBare(TownArea.position, columns, bare);
        EditorUtility.SetDirty(grass);
        Material Coloured(string name, Color c, float smooth, float metal = 0f) { Material m = PaintIn(D100Generated, name, c, smooth); m.SetFloat("_Metallic", metal); return m; }
        Material blocks = PaintIn(D100Generated, "Paving", new Color(0.72f, 0.71f, 0.69f), 0.10f), names = PaintIn(D100Generated, "ShopSigns", new Color(0.85f, 0.85f, 0.85f), 0.35f);
        blocks.mainTexture = Drawn("paving.png", true);
        names.mainTexture = Drawn("shopsigns.png", false);
        void Keep(string name, Faces3 f, Material m, bool shadows) { if (f.At.Count > 0) SaveTiles(name, root, m, f, shadows, 300f); }
        Keep("Town paving", paving, blocks, false);
        Keep("Town kerbs", kerb, Worn("TownKerb", 0, new Color(0.45f, 0.44f, 0.42f), Vector2.one, 0.08f), false);
        Keep("Town yards", yard, Worn("Yard", 2, new Color(0.43f, 0.415f, 0.39f), Vector2.one, 0.08f), false);
        Keep("Town poles", poles, Worn("TownPole", 0, new Color(0.47f, 0.46f, 0.44f), Vector2.one, 0.08f), true);
        Keep("Town wires", wires, Coloured("Wire", new Color(0.05f, 0.05f, 0.05f), 0.2f), false);
        Keep("Town lamps", lamps, Coloured("TownLamp", new Color(0.55f, 0.56f, 0.57f), 0.4f), false);
        Keep("Shop signs", shopSigns, names, false);
        Keep("Awnings", awnings, Coloured("Awning", new Color(0.42f, 0.09f, 0.07f), 0.1f), true);
        Color[] colours = { new Color(0.80f, 0.80f, 0.79f), new Color(0.42f, 0.43f, 0.45f), new Color(0.04f, 0.04f, 0.045f), new Color(0.05f, 0.11f, 0.26f), new Color(0.36f, 0.035f, 0.03f) };
        for (int k = 0; k < 5; k++) Keep("Parked cars " + k, paints[k], Coloured("ParkedPaint" + k, colours[k], 0.82f, k == 1 ? 0.5f : 0f), true);
        Keep("Parked windows", windows, Coloured("ParkedGlass", new Color(0.035f, 0.045f, 0.05f), 0.93f, 0.2f), true);
        Keep("Parked tyres", rubber, Coloured("ParkedTyre", new Color(0.03f, 0.03f, 0.03f), 0.12f), true);
        Keep("Parked bright parts", bright, Coloured("ParkedBright", new Color(0.62f, 0.63f, 0.64f), 0.75f, 0.4f), false);
        Keep("Parked rear lamps", redLamp, Coloured("ParkedRed", new Color(0.35f, 0.02f, 0.02f), 0.8f), false);
        TownWalls(root, chunks);
        SeenTown(root, road);
        int shops = 0;
        foreach (Standing b in standing) if (b.Shop) shops++;
        Debug.Log($"Town: {standing.Count} buildings, {shops} with shops ({named.Count} real names), {walls} pieces of garden wall, {poleCount} poles, {cars} parked cars");
    }

    /// <summary>The garden walls use the materials of the houses.</summary>
    static void TownWalls(Transform root, Dictionary<Vector2Int, HouseParts> chunks)
    {
        foreach (var (key, p) in chunks)
        {
            string at = $" {key.x} {key.y}";
            foreach (var (name, faces, material) in new[] { ("plaster", p.Walls[0], "Plaster0"), ("stone", p.Stone, "HouseStone"), ("planks", p.Planks, "Planks"), ("plinth", p.Plinth, "Plinth"), ("iron", p.Iron, "Iron"), ("sheet", p.Sheet, "RoofMetal"), ("wood", p.Beams, "Beams") })
                faces.Save($"Garden {name}{at}", root, AssetDatabase.LoadAssetAtPath<Material>($"{D100Generated}/{material}.mat"));
        }
    }

    /// <summary>A plain small car, no particular make. shape 0 hatchback, 1 saloon, 2 van.</summary>
    static void ParkedCar(Faces3 paint, Faces3 glass, Faces3 black, Faces3 bright, Faces3 red, Vector3 at, Vector3 ahead, int shape)
    {
        Vector3 right = new Vector3(ahead.z, 0f, -ahead.x);
        Vector3 P(float x, float y, float z) => at + ahead * x + Vector3.up * y + right * z;
        // Skin through cross sections, each given as one half from the bottom to the middle; shared corners make it round
        void Skin(Faces3 f, Vector2[][] half, float[] x)
        {
            int m = half[0].Length, ring = 2 * m, v = f.At.Count;
            for (int k = 0; k < x.Length; k++)
                for (int j = 0; j < ring; j++)
                {
                    Vector2 q = j < m ? half[k][j] : half[k][ring - 1 - j];
                    f.At.Add(P(x[k], q.y, j < m ? q.x : -q.x));
                    f.Uv.Add(Vector2.zero);
                }
            for (int k = 0; k + 1 < x.Length; k++)
                for (int j = 0; j + 1 < ring; j++)
                {
                    int a = v + k * ring + j, b = a + ring;         // x falls from the front to the rear
                    f.Triangles.AddRange(new[] { a, b, a + 1, b, b + 1, a + 1 });
                }
            foreach (int end in new[] { 0, x.Length - 1 })
                for (int j = 1; j + 1 < ring; j++)
                {
                    int a = v + end * ring;
                    f.Triangles.AddRange(end == 0 ? new[] { a, a + j, a + j + 1 } : new[] { a, a + j + 1, a + j });
                }
        }
        Vector2[] Body(float w, float low, float belt) => new[] { new Vector2(0.90f * w, low), new Vector2(w, low + 0.16f), new Vector2(w, belt - 0.20f), new Vector2(0.965f * w, belt - 0.05f), new Vector2(0.88f * w, belt), new Vector2(0f, belt + 0.035f) };
        bool saloon = shape == 1, van = shape == 2;
        float rear = saloon ? -2.25f : -2.02f, boot = van ? 1.02f : 0.98f;
        Skin(paint, new[] { Body(0.66f, 0.32f, 0.62f), Body(0.80f, 0.22f, 0.70f), Body(0.855f, 0.19f, 0.83f), Body(0.87f, 0.19f, 0.94f), Body(0.875f, 0.19f, 0.96f), Body(0.86f, 0.20f, boot), Body(0.82f, 0.25f, boot - 0.03f), Body(0.74f, 0.34f, 0.80f) },
            new[] { 2.08f, 1.94f, 1.45f, 0.85f, -0.6f, rear + 0.40f, rear + 0.10f, rear });
        float height = van ? 1.80f : saloon ? 1.43f : 1.48f, screen = van ? 1.25f : 0.95f, roof0 = van ? 0.75f : 0.22f, roof1 = van ? rear + 0.18f : saloon ? -1.02f : -1.30f, tail = van ? rear + 0.06f : saloon ? -1.72f : rear + 0.12f;
        Vector2[] Cabin(float w, float top, float topW) => new[] { new Vector2(w, 0.90f), new Vector2(Mathf.Lerp(w, topW, 0.5f) + 0.02f, Mathf.Lerp(0.90f, top, 0.5f)), new Vector2(topW, top), new Vector2(0f, top + 0.012f) };
        Skin(glass, new[] { Cabin(0.74f, 0.93f, 0.70f), Cabin(0.80f, height - 0.055f, 0.61f), Cabin(0.80f, height - 0.055f, 0.61f), Cabin(0.76f, 0.95f, 0.70f) }, new[] { screen, roof0, roof1, tail });
        Vector2[] Top(float w, float y) => new[] { new Vector2(w, y - 0.075f), new Vector2(w - 0.03f, y - 0.02f), new Vector2(w - 0.14f, y + 0.005f), new Vector2(0f, y + 0.02f) };
        Skin(paint, new[] { Top(0.61f, height - 0.035f), Top(0.655f, height), Top(0.655f, height), Top(0.61f, height - 0.035f) }, new[] { roof0 + 0.10f, roof0 - 0.08f, roof1 + 0.10f, roof1 - 0.08f });
        foreach (int side in new[] { -1, 1 })
        {
            Bar(paint, P(screen, 0.93f, side * 0.775f), P(roof0, height - 0.06f, side * 0.62f), 0.035f, 0.03f);
            Bar(paint, P(tail, 0.93f, side * 0.77f), P(roof1, height - 0.06f, side * 0.62f), van ? 0.05f : 0.07f, 0.045f);
            Bar(paint, P(-0.32f, 0.93f, side * 0.80f), P(-0.36f, height - 0.06f, side * 0.625f), 0.035f, 0.03f);
            black.Box(P(0.78f, 0f, side * 0.93f), ahead, right, 0.06f, 0.09f, at.y + 0.95f, at.y + 1.08f, 1f);
            bright.Box(P(1.93f, 0f, side * 0.58f), ahead, right, 0.085f, 0.17f, at.y + 0.56f, at.y + 0.68f, 1f);
            red.Box(P(rear + 0.07f, 0f, side * 0.63f), ahead, right, 0.075f, 0.12f, at.y + 0.66f, at.y + 0.86f, 1f);
            foreach (float axle in new[] { 1.30f, rear + 0.72f })
            {
                const int round = 16;
                Vector3 c = P(axle, 0.30f, side * 0.80f);
                Vector3 Rim(float r, float z, int k) => c + right * (side * z) + (ahead * Mathf.Cos(2f * Mathf.PI * k / round) + Vector3.up * Mathf.Sin(2f * Mathf.PI * k / round)) * r;
                for (int k = 0; k < round; k++)
                {
                    black.Outward(c - right * (side * 0.3f), 1f, ahead, Rim(0.37f, 0.077f, k), Rim(0.37f, 0.077f, k + 1), c + right * (side * 0.077f));        // the dark arch
                    black.Outward(c, 1f, right, Rim(0.30f, 0f, k), Rim(0.30f, 0f, k + 1), Rim(0.30f, 0.095f, k + 1), Rim(0.30f, 0.095f, k));
                    black.Outward(c, 1f, ahead, Rim(0.30f, 0.095f, k), Rim(0.30f, 0.095f, k + 1), Rim(0.19f, 0.098f, k + 1), Rim(0.19f, 0.098f, k));
                    bright.Outward(c, 1f, ahead, Rim(0.19f, 0.098f, k), Rim(0.19f, 0.098f, k + 1), Rim(0.05f, 0.085f, k + 1), Rim(0.05f, 0.085f, k));
                }
            }
        }
        black.Box(P(2.03f, 0f, 0f), ahead, right, 0.05f, 0.42f, at.y + 0.34f, at.y + 0.47f, 1f);
        bright.Box(P(2.07f, 0f, 0f), ahead, right, 0.025f, 0.26f, at.y + 0.36f, at.y + 0.46f, 1f);
        bright.Box(P(rear - 0.01f, 0f, 0f), ahead, right, 0.02f, 0.26f, at.y + 0.60f, at.y + 0.70f, 1f);
    }
}
