using Rosel.VehicleDynamics.DriveDemo;
using UnityEditor;
using UnityEngine;

/// <summary>Markings, signs, the lorry park and the concrete works, as seen in street level pictures of this road (notes only, see
/// Tools/d100/observed.py). Places are good to about 30 m; sizes of the plant, the lorries and their number are estimates.</summary>
public static partial class DriveDemoScene
{
    static void Details(Transform root, HillRoad road)
    {
        Faces3 white = new Faces3(), yellow = new Faces3(), boards = new Faces3(), steel = new Faces3();
        double Along(float x) => StationAt(road, x) * road.Spacing;
        // Point on the eastbound carriageway: metres along, metres right of the line between the lanes
        Vector3 On(double s, float off, float up)
        {
            int i = Mathf.Clamp((int)(s / road.Spacing), 0, road.Count - 2);
            return Vector3.Lerp(road.Beside(i, road.HalfGap(i) + off), road.Beside(i + 1, road.HalfGap(i + 1) + off), (float)(s / road.Spacing - i)) + Vector3.up * up;
        }
        // A painted four-sided shape, given as (along, off), cut into pieces so that it follows the road
        void Paint(Faces3 to, double s, Vector2 a, Vector2 b, Vector2 c, Vector2 d, float up = 0.013f)
        {
            int n = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(Mathf.Abs(d.x - a.x), Mathf.Abs(b.x - a.x)) / 2f)), m = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(Mathf.Abs(d.y - a.y), Mathf.Abs(b.y - a.y)) / 1.8f));
            Vector3 P(float u, float v) { Vector2 q = Vector2.Lerp(Vector2.Lerp(a, b, u), Vector2.Lerp(d, c, u), v); return On(s + q.x, q.y, up); }
            int parts = Mathf.Max(n, m);
            for (int i = 0; i < parts; i++)
                for (int j = 0; j < parts; j++)
                {
                    float u0 = (float)i / parts, u1 = (i + 1f) / parts, v0 = (float)j / parts, v1 = (j + 1f) / parts;
                    var q = new[] { P(u0, v0), P(u1, v0), P(u1, v1), P(u0, v1) };
                    if (Vector3.Cross(q[1] - q[0], q[2] - q[0]).y < 0f) System.Array.Reverse(q);
                    to.Add(q, new Vector2[4]);
                }
        }
        // Arrow for going straight on, with a branch to one side (turn -1 left, 1 right, 0 none); 7.5 m long
        void Arrow(Faces3 to, float x, float off, int turn)
        {
            double s = Along(x);
            Vector2 V(float a, float o) => new Vector2(a, off + o);
            Paint(to, s, V(0f, -0.09f), V(5.3f, -0.09f), V(5.3f, 0.09f), V(0f, 0.09f));
            Paint(to, s, V(5.2f, -0.42f), V(7.5f, -0.01f), V(7.5f, 0.01f), V(5.2f, 0.42f));
            if (turn == 0) return;
            Paint(to, s, V(1.6f, 0f), V(2.5f, 0f), V(3.7f, 0.62f * turn), V(3.1f, 0.62f * turn));
            Paint(to, s, V(2.5f, 0.55f * turn), V(4.5f, 0.55f * turn), V(3.9f, 1.15f * turn), V(3.8f, 1.15f * turn));
        }
        void Bars(Faces3 to, float x, int count, float every, float wide)     // across both lanes, to be felt and seen
        {
            for (int k = 0; k < count; k++) Paint(to, Along(x) + k * every, new Vector2(0f, -3.4f), new Vector2(wide, -3.4f), new Vector2(wide, 3.4f), new Vector2(0f, 3.4f));
        }

        // Before the crossroads with the D750
        Bars(yellow, -2962f, 1, 0f, 0.5f);
        Bars(white, -2960f, 1, 0f, 0.4f);
        Bars(yellow, -2935f, 1, 0f, 0.5f);
        foreach (float x in new[] { -2950f, -2905f }) { Arrow(white, x, -1.75f, -1); Arrow(white, x, 1.75f, 0); }
        // Before the junction at the stone wall
        foreach (float x in new[] { 1985f, 2035f }) { Arrow(yellow, x, -1.75f, -1); Arrow(yellow, x, 1.75f, 1); }
        foreach (float x in new[] { 2142f, 2166f, 2190f }) Bars(yellow, x, 1, 0f, 0.6f);
        const float from = HillRoad.Lane + 0.55f, to_ = HillRoad.OuterRail + HillRoad.Layby - 0.4f;
        for (double s = Along(2062f); s < Along(2212f); s += 5.0)             // closed area beside the wall
        {
            if (road.RailOpen((int)(s / road.Spacing), 0f, 1, true)) continue;
            Paint(white, s, new Vector2(0f, from), new Vector2(0.9f, from), new Vector2(3.3f, to_), new Vector2(2.4f, to_), 0.055f);
        }

        // ---- signs: cells of boards.png in pixels from the top left, 2048 x 1536
        (Vector3 foot, Vector3 ahead, Vector3 right) Beside(float x, float off)
        {
            int i = StationAt(road, x);
            for (int k = 0; k < 30; k++)
                foreach (int j in new[] { i + k, i - k })
                {
                    if (j < 1 || j > road.Count - 2) continue;
                    Vector3 p = road.Beside(j, road.HalfGap(j) + off);
                    if (road.ToSideRoad(p.x, p.z, out _) < 0.8) continue;
                    Vector2 a = road.Ahead(j);
                    return (p, new Vector3(a.x, 0f, a.y), new Vector3(a.y, 0f, -a.x));
                }
            Vector2 d = road.Ahead(i);
            return (road.Beside(i, road.HalfGap(i) + off), new Vector3(d.x, 0f, d.y), new Vector3(d.y, 0f, -d.x));
        }
        void Board(Vector3 c, Vector3 ahead, Vector3 right, float w, float h, Rect px, bool round = false)
        {
            int n = round ? 20 : 4;
            var at = new Vector3[n];
            var uv = new Vector2[n];
            for (int k = 0; k < n; k++)
            {
                float a = -2f * Mathf.PI * (k + 0.5f) / n, grow = round ? 0.5f : 0.7071f, x = Mathf.Cos(a) * grow, y = Mathf.Sin(a) * grow;
                at[k] = c + right * (x * w) + Vector3.up * (y * h);
                uv[k] = new Vector2((px.center.x + x * px.width * 0.99f) / 2048f, 1f - (px.center.y - y * px.height * 0.99f) / 1536f);
            }
            boards.Add(at, uv);
            var back = new Vector3[n];
            for (int k = 0; k < n; k++) back[k] = at[n - 1 - k] + ahead * 0.03f;
            steel.Add(back, new Vector2[n]);
        }
        void Post(Vector3 foot, Vector3 ahead, float high) => Bar(steel, foot + ahead * 0.07f - Vector3.up, foot + ahead * 0.07f + Vector3.up * high, 0.035f, 0.035f);
        Rect mengen = new Rect(0f, 1024f, 640f, 512f), bend = new Rect(640f, 1024f, 512f, 512f), chains = new Rect(1152f, 1024f, 512f, 512f), keep = new Rect(1664f, 1024f, 384f, 384f), nose = new Rect(1664f, 512f, 384f, 512f);

        foreach ((float x, float off) in new[] { (-2942f, 6.6f), (-846f, 6.6f), (-826f, 6.6f), (2222f, 7.6f), (2330f, 7.6f), (2350f, 7.6f) })
        {
            (Vector3 foot, Vector3 ahead, Vector3 right) = Beside(x, off);
            Post(foot, ahead, 2.1f);
            Board(foot + Vector3.up * 1.75f, ahead, right, 0.75f, 0.75f, bend);
        }
        foreach (float off in new[] { -HillRoad.Lane - 2.2f, HillRoad.OuterRail + 0.8f })
        {
            (Vector3 foot, Vector3 ahead, Vector3 right) = Beside(-2600f, off);
            Post(foot, ahead, 2.7f);
            Board(foot + Vector3.up * 2.3f, ahead, right, 0.8f, 0.8f, chains, true);
        }
        {
            (Vector3 foot, Vector3 ahead, Vector3 right) = Beside(-2705f, -HillRoad.Lane - 2.6f);      // on an arm over the median
            Bar(steel, foot - Vector3.up, foot + Vector3.up * 7.2f, 0.14f, 0.11f);
            Bar(steel, foot + Vector3.up * 7f, foot + Vector3.up * 7f + right * 3.4f, 0.09f, 0.07f);
            Board(foot + Vector3.up * 6.3f + right * 2.2f - ahead * 0.15f, ahead, right, 3f, 2.4f, mengen);
            Board(foot + Vector3.up * 1.1f - ahead * 0.35f, ahead, right, 0.9f, 1.2f, nose);
        }
        {
            (Vector3 foot, Vector3 ahead, Vector3 right) = Beside(2290f, -HillRoad.Lane - 1.7f);       // where the median begins again
            Post(foot, ahead, 2.8f);
            Board(foot + Vector3.up * 0.95f, ahead, right, 0.85f, 1.1f, nose);
            Board(foot + Vector3.up * 2.2f, ahead, right, 0.7f, 0.7f, keep, true);
        }

        LorryPark(root, road, steel);
        ConcreteWorks(root, road);

        white.Save("Markings white", root, AssetDatabase.LoadAssetAtPath<Material>(D100Generated + "/RoadPaint.mat"));
        yellow.Save("Markings yellow", root, PaintIn(D100Generated, "RoadPaintYellow", new Color(0.66f, 0.45f, 0.10f), 0.15f));
        steel.Save("Detail steel", root, AssetDatabase.LoadAssetAtPath<Material>(D100Generated + "/Galvanized.mat"));
        Material signs = PaintIn(D100Generated, "Boards", Color.white, 0.3f);
        signs.mainTexture = Drawn("boards.png", false);
        boards.Save("Detail boards", root, signs);
    }

    /// <summary>A round body: line = (radius, height) from below, turned about an upright axis.</summary>
    static void Turned(Faces3 to, Vector3 at, params Vector2[] line)
    {
        const int sides = 24;
        for (int k = 0; k + 1 < line.Length; k++)
            for (int j = 0; j < sides; j++)
            {
                Vector3 P(int n, Vector2 q) => at + Quaternion.Euler(0f, 360f / sides * n, 0f) * new Vector3(q.x, 0f, 0f) + Vector3.up * q.y;
                float mid = (line[k].y + line[k + 1].y) / 2f - (line[k].x - line[k + 1].x) * 0.5f;
                to.Outward(at + Vector3.up * mid, 1f, Vector3.right, P(j, line[k]), P(j + 1, line[k]), P(j + 1, line[k + 1]), P(j, line[k + 1]));
            }
    }

    /// <summary>Paved ground south of the road where lorries stand. Only to be seen: the car still finds grass there.</summary>
    static void LorryPark(Transform root, HillRoad road, Faces3 steel)
    {
        Faces3 lot = new Faces3(), cab = new Faces3(), dark = new Faces3(), glass = new Faces3(), rim = new Faces3();
        Faces3[] tarps = { new Faces3(), new Faces3(), new Faces3() };
        int first = StationAt(road, -3330f), last = StationAt(road, -3185f);
        const float near = HillRoad.OuterRail + 3f, deep = 34f;
        Vector3 Spot(float i, float off)
        {
            int k = (int)i;
            Vector3 p = Vector3.Lerp(road.Beside(k, road.HalfGap(k) + off), road.Beside(k + 1, road.HalfGap(k + 1) + off), i - k);
            p.y = Ground(road, p.x, p.z);
            return p;
        }
        for (float i = first; i < last; i += 0.5f)
            for (float o = near; o < near + deep; o += 2f)
            {
                Vector3 up = Vector3.up * 0.09f;
                Vector3[] q = { Spot(i, o) + up, Spot(i + 0.5f, o) + up, Spot(i + 0.5f, o + 2f) + up, Spot(i, o + 2f) + up };
                float s = i * (float)road.Spacing, t = s + 0.5f * (float)road.Spacing;
                Vector2[] uv = { new Vector2(o, s), new Vector2(o, t), new Vector2(o + 2f, t), new Vector2(o + 2f, s) };
                if (Vector3.Cross(q[1] - q[0], q[2] - q[0]).y < 0f) { System.Array.Reverse(q); System.Array.Reverse(uv); }
                lot.Add(q, uv);
            }
        int n = 0;
        foreach ((float along, float off) in new[] { (4f, 14f), (8f, 19f), (12.5f, 14.5f), (17.5f, 25f), (21.5f, 17.5f), (25f, 27f) })
        {
            if (first + along + 2 > last) continue;
            Vector3 foot = Spot(first + along, off), front = Spot(first + along + 1.5f, off), ahead = (front - foot).normalized;
            Lorry(foot + Vector3.up * 0.09f, ahead, tarps[n++ % 3], cab, dark, glass, rim);
        }
        lot.Save("Lorry park", root, Worn("Lot", 2, new Color(0.40f, 0.39f, 0.37f), Vector2.one, 0.1f));
        Color[] colours = { new Color(0.48f, 0.075f, 0.035f), new Color(0.62f, 0.62f, 0.60f), new Color(0.05f, 0.13f, 0.32f) };
        for (int k = 0; k < 3; k++) tarps[k].Save("Lorry tarps " + k, root, PaintIn(D100Generated, "Tarp" + k, colours[k], 0.3f));
        cab.Save("Lorry cabs", root, PaintIn(D100Generated, "LorryCab", new Color(0.70f, 0.70f, 0.69f), 0.6f));
        dark.Save("Lorry dark", root, PaintIn(D100Generated, "LorryDark", new Color(0.025f, 0.025f, 0.027f), 0.25f));
        glass.Save("Lorry glass", root, PaintIn(D100Generated, "LorryGlass", new Color(0.02f, 0.025f, 0.03f), 0.92f));
        rim.Save("Lorry rims", root, PaintIn(D100Generated, "LorryRim", new Color(0.45f, 0.45f, 0.45f), 0.5f));
    }

    /// <summary>Tractor with a three-axle trailer: 16.5 m long, 2.55 m wide, 4 m high (the common European limits).</summary>
    static void Lorry(Vector3 foot, Vector3 ahead, Faces3 tarp, Faces3 cab, Faces3 dark, Faces3 glass, Faces3 rim)
    {
        Vector3 right = Vector3.Cross(Vector3.up, ahead).normalized, up = Vector3.Cross(ahead, right).normalized;
        Vector3 P(float x, float side, float y) => foot + ahead * x + right * side + up * y;
        void Block(Faces3 to, float x0, float x1, float half, float y0, float y1, float side = 0f)
        {
            Vector3 c = P((x0 + x1) / 2f, side, (y0 + y1) / 2f);
            Vector3 Q(int a, int b, int d) => P(a < 0 ? x0 : x1, side + b * half, d < 0 ? y0 : y1);
            to.Outward(c, 1f, ahead, Q(-1, -1, -1), Q(1, -1, -1), Q(1, -1, 1), Q(-1, -1, 1));
            to.Outward(c, 1f, ahead, Q(-1, 1, -1), Q(1, 1, -1), Q(1, 1, 1), Q(-1, 1, 1));
            to.Outward(c, 1f, right, Q(-1, -1, -1), Q(-1, 1, -1), Q(-1, 1, 1), Q(-1, -1, 1));
            to.Outward(c, 1f, right, Q(1, -1, -1), Q(1, 1, -1), Q(1, 1, 1), Q(1, -1, 1));
            to.Outward(c, 1f, ahead, Q(-1, -1, 1), Q(1, -1, 1), Q(1, 1, 1), Q(-1, 1, 1));
            to.Outward(c, 1f, ahead, Q(-1, -1, -1), Q(1, -1, -1), Q(1, 1, -1), Q(-1, 1, -1));
        }
        void Wheel(float x, float side)
        {
            const float r = 0.5f;
            const int sides = 18;
            float o = side * 1.24f, i = side * 0.9f;
            Vector3 hub = P(x, (o + i) / 2f, r);
            Vector3 R(int k, float s, float q) => P(x + q * Mathf.Cos(2f * Mathf.PI * k / sides), s, r + q * Mathf.Sin(2f * Mathf.PI * k / sides));
            for (int k = 0; k < sides; k++)
            {
                dark.Outward(hub, 1f, right, R(k, i, r), R(k + 1, i, r), R(k + 1, o, r), R(k, o, r));
                dark.Outward(hub, 1f, up, R(k, o, 0.29f), R(k + 1, o, 0.29f), R(k + 1, o, r), R(k, o, r));
                rim.Outward(hub, 1f, up, P(x, o - side * 0.08f, r), R(k, o - side * 0.02f, 0.29f), R(k + 1, o - side * 0.02f, 0.29f));
            }
        }
        // Trailer
        Block(tarp, -12.85f, 0.75f, 1.275f, 1.25f, 4f);
        Block(rim, -12.87f, 0.77f, 1.285f, 1.12f, 1.25f);
        Block(dark, -12.7f, 1.2f, 0.45f, 0.85f, 1.12f);
        foreach (float s in new[] { -1f, 1f })
        {
            for (float x = -12.75f; x < 0.75f; x += 2.7f) Block(rim, x - 0.03f, x + 0.03f, 0.012f, 1.25f, 4f, s * 1.28f);
            Block(rim, -9.4f, -3.4f, 0.02f, 0.55f, 0.68f, s * 1.22f);
            Block(rim, -9.4f, -3.4f, 0.02f, 0.85f, 0.98f, s * 1.22f);
            foreach (float x in new[] { -12.2f, -10.9f, -9.6f, -0.9f, 2.75f }) Wheel(x, s);
            Block(dark, -0.2f, 0f, 0.35f, 0.6f, 0.9f, s * 0.8f);
        }
        // Tractor: tall cab with a slanting windscreen and a wind shield on the roof
        Block(dark, -1.9f, 3.9f, 0.5f, 0.55f, 0.95f);
        Block(dark, 1.7f, 3.95f, 1.2f, 0.35f, 1.15f);
        Block(cab, 1.65f, 3.7f, 1.24f, 1.1f, 2.1f);
        Vector3 inside = P(2.6f, 0f, 2.6f);
        Vector3[] low = { P(1.65f, -1.24f, 2.1f), P(3.7f, -1.24f, 2.1f), P(3.7f, 1.24f, 2.1f), P(1.65f, 1.24f, 2.1f) }, high = { P(1.65f, -1.2f, 3.25f), P(3.45f, -1.2f, 3.25f), P(3.45f, 1.2f, 3.25f), P(1.65f, 1.2f, 3.25f) };
        Vector3[] roof = { P(1.7f, -1.15f, 3.9f), P(2.3f, -1.1f, 3.85f), P(2.3f, 1.1f, 3.85f), P(1.7f, 1.15f, 3.9f) };
        for (int k = 0; k < 4; k++)
        {
            int j = (k + 1) % 4;
            cab.Outward(inside, 1f, k % 2 == 0 ? ahead : right, low[k], low[j], high[j], high[k]);
            cab.Outward(inside, 1f, k % 2 == 0 ? ahead : right, high[k], high[j], roof[j], roof[k]);
        }
        cab.Outward(inside, 1f, ahead, roof);
        Vector3 Pane(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float u, float v, Vector3 lift) => Vector3.Lerp(Vector3.Lerp(a, b, u), Vector3.Lerp(d, c, u), v) + lift;
        Vector3[] Window(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float u0, float u1, float v0, float v1, Vector3 lift) => new[] { Pane(a, b, c, d, u0, v0, lift), Pane(a, b, c, d, u1, v0, lift), Pane(a, b, c, d, u1, v1, lift), Pane(a, b, c, d, u0, v1, lift) };
        glass.Outward(inside, 1f, right, Window(low[1], low[2], high[2], high[1], 0.05f, 0.95f, 0.02f, 0.80f, ahead * 0.015f));
        glass.Outward(inside, 1f, ahead, Window(low[1], low[0], high[0], high[1], 0.10f, 0.52f, 0.05f, 0.75f, -right * 0.015f));
        glass.Outward(inside, 1f, ahead, Window(low[2], low[3], high[3], high[2], 0.10f, 0.52f, 0.05f, 0.75f, right * 0.015f));
        Block(dark, 3.70f, 3.74f, 0.95f, 1.25f, 2.0f);                        // grille
        foreach (float s in new[] { -1f, 1f })
        {
            Block(rim, 3.94f, 3.97f, 0.22f, 0.62f, 0.85f, s * 0.92f);         // lamps
            Block(dark, 3.6f, 3.75f, 0.1f, 2.15f, 2.95f, s * 1.42f);          // mirrors
        }
    }

    /// <summary>Silos on red legs, conveyor, sheds and gravel south of the road; the size is judged from a picture.</summary>
    static void ConcreteWorks(Transform root, HillRoad road)
    {
        Faces3 white = new Faces3(), red = new Faces3(), steel = new Faces3(), blue = new Faces3(), heap = new Faces3(), sheet = new Faces3();
        int i = StationAt(road, -826f);
        Vector2 a = road.Ahead(i);
        Vector3 ahead = new Vector3(a.x, 0f, a.y), right = new Vector3(a.y, 0f, -a.x), foot = road.Beside(i, road.HalfGap(i) + 58f);
        float y = foot.y = Ground(road, foot.x, foot.z);
        Vector3 At(float x, float side, float up) => foot + ahead * x + right * side + Vector3.up * up;
        for (int k = 0; k < 4; k++)
        {
            Vector3 at = At(5f * (k % 2) - 2.5f, 5f * (k / 2) - 2.5f, 0f);
            foreach (float p in new[] { -1.7f, 1.7f }) foreach (float q in new[] { -1.7f, 1.7f }) red.Box(at + ahead * p + right * q, ahead, right, 0.16f, 0.16f, y - 3f, y + 10f, 1f);
            foreach (float up in new[] { 3.4f, 6.8f })
                foreach (float s in new[] { -1.7f, 1.7f })
                {
                    Bar(red, at + ahead * s - right * 1.7f + Vector3.up * up, at + ahead * s + right * 1.7f + Vector3.up * up, 0.08f, 0.08f);
                    Bar(red, at + right * s - ahead * 1.7f + Vector3.up * up, at + right * s + ahead * 1.7f + Vector3.up * up, 0.08f, 0.08f);
                    Bar(red, at + right * s - ahead * 1.7f + Vector3.up * (up - 3.4f), at + right * s + ahead * 1.7f + Vector3.up * up, 0.06f, 0.06f);
                }
            Turned(white, at, new Vector2(0.4f, 6.6f), new Vector2(2.4f, 10f), new Vector2(2.4f, 25f), new Vector2(0.4f, 26.2f));
            for (float up = 12.5f; up < 25f; up += 2.5f) Turned(white, at, new Vector2(2.4f, up), new Vector2(2.46f, up + 0.05f), new Vector2(2.46f, up + 0.13f), new Vector2(2.4f, up + 0.18f));
            Turned(red, at, new Vector2(2.43f, 10f), new Vector2(2.43f, 11.6f));
            Turned(red, at, new Vector2(2.43f, 23.6f), new Vector2(2.43f, 24.9f));
        }
        // Walkway with a rail round the top, ladder
        foreach (float s in new[] { -5.2f, 5.2f })
        {
            foreach (float up in new[] { 26.3f, 26.9f, 27.5f })
            {
                Bar(steel, At(-5.2f, s, up), At(5.2f, s, up), 0.04f, 0.04f);
                Bar(steel, At(s, -5.2f, up), At(s, 5.2f, up), 0.04f, 0.04f);
            }
            for (float t = -5.2f; t <= 5.3f; t += 1.3f) { Bar(steel, At(t, s, 26.2f), At(t, s, 27.5f), 0.03f, 0.03f); Bar(steel, At(s, t, 26.2f), At(s, t, 27.5f), 0.03f, 0.03f); }
        }
        steel.Box(At(0f, 0f, 0f), ahead, right, 5.2f, 5.2f, y + 26.15f, y + 26.25f, 1f);
        foreach (float s in new[] { -0.25f, 0.25f }) Bar(steel, At(s, -5.2f, 0f), At(s, -5.2f, 27.5f), 0.04f, 0.04f);
        for (float up = 0.5f; up < 27f; up += 0.5f) Bar(steel, At(-0.25f, -5.2f, up), At(0.25f, -5.2f, up), 0.02f, 0.02f);
        // Mixing house below, conveyor up to it
        blue.Box(At(0f, 8f, 0f), ahead, right, 5f, 3.2f, y - 2f, y + 9f, 3f);
        Vector3 low = At(34f, 4f, 0f), high = At(3f, 6f, 11f);
        low.y = Ground(road, low.x, low.z) + 1.5f;
        foreach (float s in new[] { -0.8f, 0.8f })
        {
            foreach (float up in new[] { 0f, 1.1f }) Bar(red, low + right * s + Vector3.up * up, high + right * s + Vector3.up * up, 0.09f, 0.09f);
            for (int k = 0; k < 14; k++) Bar(red, Vector3.Lerp(low, high, k / 14f) + right * s + Vector3.up * (k % 2 * 1.1f), Vector3.Lerp(low, high, (k + 1) / 14f) + right * s + Vector3.up * ((k + 1) % 2 * 1.1f), 0.05f, 0.05f);
        }
        Bar(steel, low + Vector3.up * 0.7f, high + Vector3.up * 0.7f, 0.7f, 0.7f);
        foreach (float t in new[] { 0.35f, 0.7f }) foreach (float s in new[] { -0.8f, 0.8f }) { Vector3 p = Vector3.Lerp(low, high, t) + right * s; Bar(red, p, new Vector3(p.x, Ground(road, p.x, p.z) - 1f, p.z), 0.1f, 0.1f); }
        void Shed(float x, float side, float l, float w, float high_)
        {
            Vector3 c = At(x, side, 0f);
            float g = Ground(road, c.x, c.z);
            blue.Box(c, ahead, right, l, w, g - 3f, g + high_, 3f);
            sheet.Box(c, ahead, right, l + 0.4f, w + 0.4f, g + high_, g + high_ + 0.25f, 3f);
        }
        Shed(-15f, 14f, 8f, 5f, 5f);
        Shed(26f, 22f, 11f, 6f, 6.5f);
        foreach ((float x, float side, float r, float h) in new[] { (44f, 10f, 13f, 6.5f), (62f, 26f, 22f, 11f), (88f, 30f, 19f, 9f), (74f, 6f, 9f, 4.2f) })
        {
            Vector3 c = At(x, side, 0f);
            c.y = Ground(road, c.x, c.z);
            Turned(heap, c, new Vector2(r * 1.25f, -3f), new Vector2(r * 0.93f, 0.06f * h), new Vector2(r * 0.5f, 0.52f * h), new Vector2(r * 0.2f, 0.88f * h), new Vector2(0.05f, h));
        }
        white.Save("Silos", root, PaintIn(D100Generated, "SiloWhite", new Color(0.60f, 0.59f, 0.56f), 0.3f));
        red.Save("Silo legs", root, PaintIn(D100Generated, "SiloRed", new Color(0.42f, 0.10f, 0.045f), 0.25f));
        steel.Save("Silo steel", root, AssetDatabase.LoadAssetAtPath<Material>(D100Generated + "/Galvanized.mat"));
        blue.Save("Works walls", root, PaintIn(D100Generated, "SheetBlue", new Color(0.30f, 0.40f, 0.50f), 0.35f));
        sheet.Save("Works roofs", root, PaintIn(D100Generated, "SheetGrey", new Color(0.52f, 0.53f, 0.54f), 0.35f));
        Material gravel = Scanned(D100Generated, "Heap", "Gravel.jpg", "GravelNormal.png", 0.03f);
        gravel.color = new Color(0.95f, 0.85f, 0.70f);
        heap.Save("Gravel heaps", root, gravel);
    }
}
