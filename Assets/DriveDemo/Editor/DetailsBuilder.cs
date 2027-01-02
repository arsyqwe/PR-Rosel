using Rosel.VehicleDynamics.DriveDemo;
using UnityEditor;
using UnityEngine;

/// <summary>Markings, signs, paved ground, high voltage lines and the concrete works, as seen in street level pictures of this road (notes only, see
/// Tools/d100/observed.py). Places are good to about 30 m; the size of the plant is an estimate.</summary>
public static partial class DriveDemoScene
{
    static void Details(Transform root, HillRoad road)
    {
        if (second) { PowerLines(root, road); return; }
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
            Paint(white, s, new Vector2(0f, from), new Vector2(0.35f, from), new Vector2(2.75f, to_), new Vector2(2.4f, to_), 0.03f);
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

        PavedGround(root, road);
        PowerLines(root, road);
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

    /// <summary>Paved ground on both sides of the road where lorries stop, where the satellite picture shows bright strips.
    /// Only to be seen: the car still finds grass there.</summary>
    static void PavedGround(Transform root, HillRoad road)
    {
        var lot = new Faces3();
        foreach ((float from, float to, int side, float deep) in new[] { (-3235f, -3085f, 1, 30f), (-3350f, -3215f, -1, 28f) })
        {
            Vector3 Spot(float i, float off)
            {
                int k = (int)i;
                Vector3 p = Vector3.Lerp(road.Beside(k, side * (road.HalfGap(k) + off)), road.Beside(k + 1, side * (road.HalfGap(k + 1) + off)), i - k);
                p.y = Ground(road, p.x, p.z) + 0.17f;
                return p;
            }
            for (float i = StationAt(road, from); i < StationAt(road, to); i += 0.5f)
                for (float o = HillRoad.OuterRail + 2f; o < HillRoad.OuterRail + 2f + deep; o += 2f)
                {
                    Vector3[] q = { Spot(i, o), Spot(i + 0.5f, o), Spot(i + 0.5f, o + 2f), Spot(i, o + 2f) };
                    float s = i * (float)road.Spacing, t = s + 0.5f * (float)road.Spacing;
                    Vector2[] uv = { new Vector2(o, s), new Vector2(o, t), new Vector2(o + 2f, t), new Vector2(o + 2f, s) };
                    if (Vector3.Cross(q[1] - q[0], q[2] - q[0]).y < 0f) { System.Array.Reverse(q); System.Array.Reverse(uv); }
                    lot.Add(q, uv);
                }
        }
        lot.Save("Paved ground", root, OwnLand("Lot", new Color(0.40f, 0.36f, 0.29f, 1f)));
    }

    /// <summary>Lattice towers and wires of the high voltage lines. Real: place of every tower, voltage. Estimated: height and shape.</summary>
    static void PowerLines(Transform root, HillRoad road)
    {
        using var file = new System.IO.BinaryReader(System.IO.File.OpenRead(D100Data + "/powerlines.bytes"));
        for (int line = file.ReadInt32(); line > 0; line--)
        {
            Faces3 steel = new Faces3(), wires = new Faces3();
            float kv = file.ReadSingle(), high = kv > 300f ? 42f : 30f, arm = kv > 300f ? 9.5f : 5f;
            var at = new Vector3[file.ReadInt32()];
            for (int k = 0; k < at.Length; k++)
            {
                float x = file.ReadSingle(), z = file.ReadSingle();
                at[k] = new Vector3(x, Ground(road, x, z), z);
            }
            Vector3[] before = null;
            for (int k = 0; k < at.Length; k++)
            {
                Vector3 d = (at[Mathf.Min(k + 1, at.Length - 1)] - at[Mathf.Max(k - 1, 0)]);
                d.y = 0f;
                d.Normalize();
                Vector3 r = new Vector3(d.z, 0f, -d.x), foot = at[k];
                bool near = Near.Contains(new Vector2(foot.x, foot.z));
                float Half(float y) => Mathf.Lerp(0.09f * high, 0.022f * high, Mathf.Min(1f, y / (0.72f * high)));
                Vector3 Leg(int c, float y) => foot + Vector3.up * y + (d * (c < 2 ? 1f : -1f) + r * (c % 3 == 0 ? 1f : -1f)) * Half(y);
                const int steps = 8;
                for (int c = 0; c < 4; c++)
                    for (int s = 0; s < steps; s++)
                    {
                        float y0 = high * s / steps, y1 = high * (s + 1) / steps;
                        Bar(steel, Leg(c, s == 0 ? -2f : y0), Leg(c, y1), 0.10f, 0.10f);
                        if (!near) continue;
                        Bar(steel, Leg(c, y0), Leg((c + 1) % 4, y1), 0.045f, 0.045f);
                        Bar(steel, Leg((c + 1) % 4, y0), Leg(c, y1), 0.045f, 0.045f);
                    }
                var held = new Vector3[8];
                for (int j = 0; j < 3; j++)                          // three cross-arms, a wire hangs at each end; one earth wire on top
                    foreach (int side in new[] { 0, 1 })
                    {
                        float y = high * (0.72f + 0.12f * j), out_ = arm * (j == 1 ? 1f : 0.8f) * (side == 0 ? 1f : -1f);
                        Vector3 tip = foot + Vector3.up * y + r * out_;
                        Bar(steel, foot + Vector3.up * (y + 0.05f * high), tip, 0.08f, 0.05f);
                        Bar(steel, foot + Vector3.up * (y - 0.01f * high), tip, 0.08f, 0.05f);
                        held[2 * j + side] = tip - Vector3.up * (kv > 300f ? 3.2f : 1.6f);
                        Bar(wires, tip, held[2 * j + side], 0.08f, 0.08f);
                    }
                held[6] = held[7] = foot + Vector3.up * (high + 0.5f);
                float span = k > 0 ? (at[k] - at[k - 1]).magnitude : 0f;
                if (before != null && span < 900f)
                    for (int j = 0; j < 7; j++)
                        for (int p = 0; p < 16; p++)
                        {
                            Vector3 W(float t) => Vector3.Lerp(before[j], held[j], t) + Vector3.down * (4f * span * span / 13000f * t * (1f - t));
                            Bar(wires, W(p / 16f), W((p + 1) / 16f), 0.022f, 0.022f);
                        }
                before = held;
            }
            steel.Save($"Towers {kv:0} kV {line}", root, AssetDatabase.LoadAssetAtPath<Material>(D100Generated + "/Galvanized.mat"));
            wires.Save($"Wires {kv:0} kV {line}", root, AssetDatabase.LoadAssetAtPath<Material>(D100Generated + "/DarkMetal.mat"));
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
        Shed(-20f, 32f, 11f, 6f, 6.5f);
        foreach ((float x, float side, float r, float h) in new[] { (18f, 62f, 20f, 10f), (-22f, 78f, 23f, 11f), (-58f, 58f, 16f, 7.5f), (30f, 34f, 9f, 4.2f) })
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
