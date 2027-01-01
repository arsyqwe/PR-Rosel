using Rosel.VehicleDynamics.DriveDemo;
using UnityEngine;

/// <summary>Large halls and stores: steel frame, trapezoidal sheet on a concrete foot, sliding doors, rooflights. Ground plan from the map, the rest estimated.</summary>
public static partial class DriveDemoScene
{
    static readonly Color[] sheetColours = { new Color(0.66f, 0.67f, 0.67f), new Color(0.80f, 0.77f, 0.68f), new Color(0.40f, 0.50f, 0.56f) };

    static void Hall(HouseParts to, Vector3 middle, Vector3 u, Vector3 v, float l, float w, float low, float floor, float tall, Vector3 toRoad, System.Func<Vector3, float> room)
    {
        System.Random random = At(middle);
        float R(float a, float b) => a + (b - a) * (float)random.NextDouble();
        if (Vector3.Dot(v, toRoad) < 0f) { v = -v; u = -u; }                                     // side 0 looks at the road
        tall = Mathf.Max(tall, Mathf.Min(6.5f, 3.6f + 0.12f * w));
        Faces3 wall = to.Halls[random.Next(10) switch { < 6 => 0, < 9 => 1, _ => 2 }];
        float foot = floor + 0.7f, eaves = floor + tall, pitch = 0.16f, ridge = eaves + pitch * w;
        Vector3 P(float a, float b, float y) { Vector3 p = middle + u * a + v * b; p.y = y; return p; }
        Vector3 inside = P(0f, 0f, floor + 1f);
        void On(Faces3 f, int side, float t, float half, float bottom, float top, float from, float outTo, float size = 1f)
        {
            float mid = (from + outTo) / 2f, thick = (outTo - from) / 2f, sign = side % 2 == 0 ? 1f : -1f;
            if (side < 2) f.Box(P(t, sign * (w + mid), 0f), u, v, half, thick, bottom, top, size);
            else f.Box(P(sign * (l + mid), t, 0f), u, v, thick, half, bottom, top, size);
        }
        to.Concrete.Box(P(0f, 0f, 0f), u, v, l + 0.06f, w + 0.06f, low - 0.8f, foot, 3f);
        foreach (int s in new[] { -1, 1 })
        {
            wall.Outward(inside, 3f, u, P(-l, s * w, foot), P(l, s * w, foot), P(l, s * w, eaves), P(-l, s * w, eaves));
            wall.Outward(inside, 3f, v, P(s * l, -w, foot), P(s * l, w, foot), P(s * l, w, eaves), P(s * l, 0f, ridge), P(s * l, -w, eaves));
            foreach (int e in new[] { -1, 1 }) to.Gutters.Box(P(s * l, e * w, 0f), u, v, 0.14f, 0.14f, foot, eaves, 1f);         // corner flashing
        }
        // --- roof: two slopes with thickness, flashing on the gables, ridge cap, rooflights, vents
        const float over = 0.45f, thick = 0.12f;
        float edge = eaves - pitch * over;
        foreach (int s in new[] { -1, 1 })
        {
            Vector3 a = P(-l - over, s * (w + over), edge + thick), b = P(l + over, s * (w + over), edge + thick), c = P(l + over, 0f, ridge + thick), d = P(-l - over, 0f, ridge + thick);
            to.Sheet.Outward(P(0f, 0f, eaves - 3f), 3f, u, a, b, c, d);
            Vector3 down = Vector3.down * thick;
            to.Sheet.Outward(P(0f, 0f, ridge + 5f), 3f, u, a + down, b + down, c + down, d + down);
            to.Gutters.Box(P(0f, s * (w + over + 0.07f), 0f), u, v, l + over, 0.08f, edge - 0.06f, edge + 0.12f, 1f);
            foreach (int e in new[] { -1, 1 })
            {
                Vector3 o = u * (e * 0.02f), g = P(e * (l + over), s * (w + over), edge - 0.1f) + o, h = P(e * (l + over), 0f, ridge - 0.1f) + o, up = Vector3.up * (thick + 0.13f);
                to.Gutters.Outward(P(0f, 0f, eaves), 1f, v, g, h, h + up, g + up);
            }
            for (float t = -l + 4.5f; t < l - 3f; t += 6f)                                            // light comes through some of the sheets
            {
                if (random.NextDouble() < 0.12) continue;
                Vector3 Q(float a_, float share) => P(a_, s * w * share, ridge - pitch * w * share + thick + 0.035f);
                to.Lights.Outward(P(0f, 0f, eaves - 3f), 3f, u, Q(t - 0.5f, 0.86f), Q(t + 0.5f, 0.86f), Q(t + 0.5f, 0.25f), Q(t - 0.5f, 0.25f));
            }
        }
        to.Gutters.Box(P(0f, 0f, 0f), u, v, l + over, 0.22f, ridge + thick - 0.06f, ridge + thick + 0.05f, 1f);
        for (float t = -l + 6f; t < l - 5f; t += 12f)
        {
            to.Gutters.Box(P(t, 0f, 0f), u, v, 0.3f, 0.3f, ridge, ridge + 0.55f, 1f);
            to.Gutters.Box(P(t, 0f, 0f), u, v, 0.45f, 0.45f, ridge + 0.68f, ridge + 0.74f, 1f);
        }
        // --- sides: a bay every 6 m with a window band, rain pipes, doors
        void Door(int side, float t, float half, float height)
        {
            On(to.HallDoors, side, t, half, floor, floor + height, -0.05f, 0.09f, 3f);
            On(to.Gutters, side, t, half * 1.9f, floor + height, floor + height + 0.16f, 0f, 0.2f);          // the rail it slides on
            foreach (int e in new[] { -1, 0, 1 }) On(to.Gutters, side, t + e * half, 0.05f, floor, floor + height, 0f, 0.12f);
            On(to.Gutters, side, t, half, floor + 1.1f, floor + 1.2f, 0f, 0.11f);
            float sign = side % 2 == 0 ? 1f : -1f, free = 3.2f;
            foreach (float e in new[] { -half - 0.8f, 0f, half + 0.8f })
                for (; free > 0.3f && room(side < 2 ? P(t + e, sign * (w + free), 0f) : P(sign * (l + free), t + e, 0f)) < 2.6f; free -= 0.4f) { }
            if (free > 0.8f) On(to.Concrete, side, t, half + 0.8f, low - 0.8f, floor - 0.02f, 0f, free, 3f);     // slab before it, not on the footway
            On(to.Gutters, side, t, half + 0.5f, floor + height + 0.55f, floor + height + 0.62f, 0f, 1.5f);   // small roof
        }
        for (int side = 0; side < 4; side++)
        {
            float reach = side < 2 ? l : w;
            int bays = Mathf.Max(1, Mathf.RoundToInt(2f * reach / 6f)), every = random.Next(3, 6);
            for (int k = 0; k < bays; k++)
            {
                float t = -reach + 2f * reach * (k + 0.5f) / bays;
                if (side < 2 && k > 0) On(to.Gutters, side, t - reach / bays, 0.05f, floor + 0.1f, eaves - 0.2f, 0.02f, 0.13f);      // rain pipe
                bool door = side < 2 ? side == 0 && k % every == every / 2 : k == bays / 2;
                float height = Mathf.Min(side < 2 ? 3.6f : 4.2f, tall - 0.5f);
                if (door) { Door(side, t, side < 2 ? 1.7f : 2.1f, height); continue; }
                if (tall < 3.4f || side > 1 && k % 2 == 0) continue;
                float top = eaves - 0.55f, bottom = top - 0.95f;
                On(to.Glass, side, t, 1.9f, bottom, top, -0.05f, 0.03f);
                for (int e = 0; e < 5; e++) On(to.Gutters, side, t + (e - 2) * 0.95f, 0.035f, bottom, top, 0f, 0.07f);
                On(to.Gutters, side, t, 1.95f, top, top + 0.07f, 0f, 0.09f);
                On(to.Gutters, side, t, 1.95f, bottom - 0.07f, bottom, 0f, 0.12f);
            }
        }
        if (R(0f, 1f) < 0.5f)                                                                    // a small office built on
        {
            On(to.Walls[0], 0, l - 4f, 3f, floor - 0.6f, floor + 2.9f, 0f, 3.4f);
            On(to.Gutters, 0, l - 4f, 3.2f, floor + 2.9f, floor + 3.05f, 0f, 3.7f);
        }
    }

    static void HallMaterials(Transform root, HouseParts p, string at)
    {
        for (int k = 0; k < p.Halls.Length; k++)
        {
            if (p.Halls[k].At.Count == 0) continue;
            Material m = PaintIn(D100Generated, "HallSheet" + k, sheetColours[k] * 1.25f, k == 0 ? 0.32f : 0.24f);
            Sheeting(m);
            p.Halls[k].Save($"House hall {k}{at}", root, m);
        }
        Material doors = PaintIn(D100Generated, "HallDoors", new Color(0.34f, 0.42f, 0.46f), 0.25f), concrete = Scanned(D100Generated, "HallFoot", "Concrete.jpg", "ConcreteNormal.png", 0.08f);
        Sheeting(doors);
        concrete.color = new Color(0.72f, 0.70f, 0.67f);
        p.HallDoors.Save("House hall doors" + at, root, doors);
        p.Concrete.Save("House hall foot" + at, root, concrete);
        p.Gutters.Save("House hall gutters" + at, root, PaintIn(D100Generated, "HallGutters", new Color(0.40f, 0.41f, 0.42f), 0.35f));
        Material light = PaintIn(D100Generated, "HallLights", new Color(0.80f, 0.86f, 0.80f), 0.40f);
        p.Lights.Save("House hall lights" + at, root, light);
    }
}
