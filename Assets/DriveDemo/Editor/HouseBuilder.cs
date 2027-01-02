using System.Collections.Generic;
using Rosel.VehicleDynamics.DriveDemo;
using UnityEditor;
using UnityEngine;

/// <summary>Houses of the villages beside the D-100, in the kinds that stand there.
/// Real: place, size and direction of every building (map). Seen in street level pictures of this road: long whitewashed houses of one
/// storey, white houses of two storeys with balconies and wide eaves, orange tiles, several chimneys, solar water heaters.
/// From descriptions of old houses in Bolu province: stone ground floor, plastered timber frame that juts out above it.
/// Estimated: which building is of which kind, storeys, colours, doors and windows.</summary>
public static partial class DriveDemoScene
{
    enum Home { Long, Two, Timber, Block, Stable }

    /// <summary>The faces of one part of the country, by material.</summary>
    sealed class HouseParts
    {
        public readonly Faces3[] Walls = { new Faces3(), new Faces3(), new Faces3(), new Faces3() };    // white, cream, ochre, pale green
        public readonly Faces3 Brick = new Faces3(), Stone = new Faces3(), Plinth = new Faces3(), Planks = new Faces3(), Beams = new Faces3(), Tiles = new Faces3(), OldTiles = new Faces3(),
            Sheet = new Faces3(), Frames = new Faces3(), Glass = new Faces3(), Curtains = new Faces3(), Doors = new Faces3(), Iron = new Faces3(), Panels = new Faces3(),
            Concrete = new Faces3(), Gutters = new Faces3(), Lights = new Faces3(), HallDoors = new Faces3();
        public readonly Faces3[] Halls = { new Faces3(), new Faces3(), new Faces3() };                  // plain, cream, blue-grey sheet
    }

    /// <summary>Hash of a place, 0..1: the same building looks the same after every build.</summary>
    static System.Random At(Vector3 p) => new System.Random(Mathf.RoundToInt(p.x * 7f) * 73856093 ^ Mathf.RoundToInt(p.z * 7f) * 19349663);

    static void HouseMaterials(Transform root, Dictionary<Vector2Int, HouseParts> all)
    {
        Color[] paints = { new Color(0.74f, 0.73f, 0.70f), new Color(0.70f, 0.64f, 0.52f), new Color(0.66f, 0.56f, 0.40f), new Color(0.55f, 0.60f, 0.50f) };
        var walls = new Material[4];
        for (int k = 0; k < 4; k++)
        {
            walls[k] = Worn("Plaster" + k, 3, paints[k], Vector2.one, 0.10f, -1.15f);
            walls[k].SetTexture("_Base", Picture("Plaster.jpg"));
            walls[k].SetTexture("_BaseNormal", Picture("PlasterNormal.png", normal: true));
        }
        Material Pictured(string name, string file, Color c, float smooth, float bumps = 1f)
        {
            Material m = Scanned(D100Generated, name, file + ".jpg", file + "Normal.png", smooth, bumps);
            m.color = c;
            return m;
        }
        Material brick = PaintIn(D100Generated, "Brick", Color.white, 0.05f);
        brick.mainTexture = Picture("Brick.jpg");
        Material sheet = PaintIn(D100Generated, "RoofMetal", new Color(0.62f, 0.63f, 0.64f), 0.35f);
        Sheeting(sheet);
        var glass = PaintIn(D100Generated, "Glass", new Color(0.16f, 0.19f, 0.21f), 0.93f);
        var curtain = PaintIn(D100Generated, "GlassCurtain", new Color(0.42f, 0.42f, 0.41f), 0.85f);
        glass.SetFloat("_Metallic", 0.35f);                       // stands for the sky in the two panes
        curtain.SetFloat("_Metallic", 0.20f);
        curtain.EnableKeyword("_EMISSION");                        // black by day, lit by Night
        curtain.SetColor("_EmissionColor", Color.black);
        curtain.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        Material stone = Pictured("HouseStone", "StoneWall", new Color(0.72f, 0.69f, 0.64f), 0.05f), planks = Pictured("Planks", "Planks", new Color(0.46f, 0.47f, 0.47f), 0.06f), beams = Pictured("Beams", "Planks", new Color(0.30f, 0.21f, 0.15f), 0.10f);
        Material tiles = Pictured("RoofTile", "RoofTile", new Color(0.70f, 0.52f, 0.46f), 0.10f, 1.4f), old = Pictured("RoofTileOld", "RoofTileOld", new Color(0.72f, 0.66f, 0.62f), 0.06f, 1.3f);
        Material plinth = Worn("Plinth", 0, new Color(0.40f, 0.39f, 0.37f), Vector2.one, 0.06f, -1.15f, 50f);
        foreach (var (key, p) in all)
        {
            string at = $" {key.x} {key.y}";
            for (int k = 0; k < 4; k++) p.Walls[k].Save($"Houses {k}{at}", root, walls[k]);
            p.Brick.Save("House brick" + at, root, brick);
            p.Stone.Save("House stone" + at, root, stone);
            p.Plinth.Save("House plinth" + at, root, plinth);
            p.Planks.Save("House planks" + at, root, planks);
            p.Beams.Save("House beams" + at, root, beams);
            p.Tiles.Save("House tiles" + at, root, tiles);
            p.OldTiles.Save("House old tiles" + at, root, old);
            p.Sheet.Save("House sheet" + at, root, sheet);
            HallMaterials(root, p, at.ToString());
            p.Frames.Save("House frames" + at, root, PaintIn(D100Generated, "WindowFrame", new Color(0.72f, 0.72f, 0.71f), 0.35f));
            p.Glass.Save("House glass" + at, root, glass);
            p.Curtains.Save("House curtains" + at, root, curtain);
            p.Doors.Save("House doors" + at, root, PaintIn(D100Generated, "Door", new Color(0.17f, 0.085f, 0.045f), 0.30f));
            p.Iron.Save("House iron" + at, root, PaintIn(D100Generated, "Iron", new Color(0.09f, 0.09f, 0.095f), 0.35f));
            p.Panels.Save("House panels" + at, root, PaintIn(D100Generated, "SolarPanel", new Color(0.02f, 0.03f, 0.06f), 0.90f));
        }
    }

    /// <summary>One building in full. toRoad: which way the road lies; free: whether a point is clear of roads and other buildings.</summary>
    static void Dwelling(HouseParts to, Home kind, Vector3 middle, Vector3 u, Vector3 v, float l, float w, float low, float floor, Vector3 toRoad, System.Func<Vector3, bool> free, Vector3 toStreet = default)
    {
        System.Random random = At(middle);
        float R(float a, float b) => a + (b - a) * (float)random.NextDouble();
        bool Chance(float share) => random.NextDouble() < share;
        if (Vector3.Dot(v, toStreet == default ? toRoad : toStreet) < 0f) { v = -v; u = -u; }             // the front looks at the street
        bool shop = toStreet != default && IsShop(kind, middle, toStreet, w);
        int storeys = kind == Home.Block ? (Chance(0.6f) ? 3 : 4) : kind == Home.Two || kind == Home.Timber ? 2 : 1;
        const float storey = 2.85f;
        float eaves = floor + storeys * storey + (kind == Home.Long ? 0.15f : 0f);
        Faces3 wall = to.Walls[IsSeen(middle, out _) ? 0 : kind == Home.Long ? (Chance(0.85f) ? 0 : 1) : random.Next(40) switch { < 25 => 0, < 36 => 1, < 38 => 2, _ => 3 }];
        bool raw = kind == Home.Two && !IsSeen(middle, out _) && Chance(0.10f);                      // never plastered
        if (raw) wall = to.Brick;
        else if (toStreet != default && kind != Home.Stable) SeenPaint(middle, ref wall);
        Vector3 inside = middle;
        inside.y = floor + 1f;
        Vector3 P(float a, float b, float y) { Vector3 p = middle + u * a + v * b; p.y = y; return p; }
        void Block(Faces3 f, float a, float b, float halfA, float halfB, float bottom, float top, float size = 1f) => f.Box(P(a, b, 0f), u, v, halfA, halfB, bottom, top, size);
        void Under(Faces3 f, float a0, float a1, float b0, float b1, float y) => f.Outward(P((a0 + a1) / 2f, (b0 + b1) / 2f, y + 1f), 1f, u, P(a0, b0, y), P(a1, b0, y), P(a1, b1, y), P(a0, b1, y));
        void Walls(Faces3 f, float a, float b0, float b1, float bottom, float top, float size)
        {
            Vector3 within = P(0f, (b0 + b1) / 2f, floor + 1f);
            f.Outward(within, size, u, P(-a, b0, bottom), P(a, b0, bottom), P(a, b0, top), P(-a, b0, top));
            f.Outward(within, size, u, P(-a, b1, bottom), P(a, b1, bottom), P(a, b1, top), P(-a, b1, top));
            f.Outward(within, size, v, P(-a, b0, bottom), P(-a, b1, bottom), P(-a, b1, top), P(-a, b0, top));
            f.Outward(within, size, v, P(a, b0, bottom), P(a, b1, bottom), P(a, b1, top), P(a, b0, top));
        }
        // Something flat on a wall: side 0 front, 1 back, 2 and 3 the ends; t along the wall, out = metres in front of it
        float front = w;                                                    // of the upper storey, which may jut out
        void On(Faces3 f, int side, float t, float half, float bottom, float top, float from, float outTo, bool upper = true)
        {
            float mid = (from + outTo) / 2f, thick = (outTo - from) / 2f;
            if (side < 2) Block(f, t, side == 0 ? (upper ? front : w) + mid : -w - mid, half, thick, bottom, top);
            else Block(f, side == 2 ? l + mid : -l - mid, t, thick, half, bottom, top);
        }
        void Window(int side, float t, float half, float bottom, float top, bool upper)
        {
            Faces3 pane = Chance(0.55f) ? to.Curtains : to.Glass, frame = kind == Home.Timber ? to.Beams : to.Frames;
            On(pane, side, t, half, bottom, top, -0.05f, 0.03f, upper);         // the stored mesh is only good to 1 cm
            if (toRoad.sqrMagnitude > 300f * 300f) return;                     // the frame is thinner than a pixel from the road
            const float bar = 0.045f;
            On(frame, side, t - half, bar, bottom - bar, top + bar, 0f, 0.06f, upper);
            On(frame, side, t + half, bar, bottom - bar, top + bar, 0f, 0.06f, upper);
            On(frame, side, t, bar, bottom, top, 0f, 0.055f, upper);
            On(frame, side, t, half + bar, top - bar, top + bar, 0f, 0.06f, upper);
            On(frame, side, t, half + bar, bottom - bar, bottom + bar, 0f, 0.06f, upper);
            On(kind == Home.Timber ? to.Beams : to.Plinth, side, t, half + 0.14f, bottom - 0.12f, bottom - 0.05f, 0f, 0.10f, upper);
        }
        void Fence(float a0, float a1, float b, bool along, float y, Faces3 f, float high)   // posts between two rails
        {
            float length = Mathf.Abs(a1 - a0), mid = (a0 + a1) / 2f;
            void Piece(float t, float half, float bottom, float top, float thick)
            {
                if (along) Block(f, t, b, half, thick, bottom, top); else Block(f, b, t, thick, half, bottom, top);
            }
            Piece(mid, length / 2f, y + high - 0.07f, y + high, 0.045f);
            Piece(mid, length / 2f, y + 0.08f, y + 0.12f, 0.03f);
            int n = Mathf.Max(2, Mathf.RoundToInt(length / (toRoad.sqrMagnitude > 150f * 150f ? 1.2f : 0.24f)));   // fewer posts far from the road
            for (int k = 0; k <= n; k++) Piece(Mathf.Lerp(a0, a1, (float)k / n), f == to.Iron ? 0.012f : 0.032f, y, y + high, f == to.Iron ? 0.012f : 0.032f);
        }

        // --- walls
        bool stable = kind == Home.Stable, timber = kind == Home.Timber;
        if (stable)
        {
            Walls(to.Stone, l, -w, w, low - 0.6f, floor + 0.9f, 3f);
            Walls(to.Planks, l - 0.05f, -w + 0.05f, w - 0.05f, floor + 0.9f, eaves, 2f);
            wall = to.Planks;
        }
        else if (timber)
        {
            front = w + (free(P(0f, w + 2f, 0f)) ? 0.5f : 0f);
            Walls(to.Stone, l, -w, w, low - 0.6f, floor + storey, 3f);
            Walls(wall, l, -w, front, floor + storey, eaves, 1f);
            Under(to.Beams, -l, l, w - 0.1f, front, floor + storey);
        }
        else
        {
            Walls(wall, l, -w, w, floor, eaves, raw ? 3.2f : 1f);
            Walls(to.Plinth, l + 0.03f, -w - 0.03f, w + 0.03f, low - 0.6f, floor + 0.12f, 1f);
        }

        // --- doors and windows
        bool flats = second && kind == Home.Block;                         // the blocks of Gerede are large: more windows, none left out
        int bays = Mathf.Max(1, Mathf.RoundToInt(2f * l / (flats ? 2.7f : 3.3f))), doorBay = bays / 2;
        if (!stable)
            for (int s = 0; s < storeys; s++)
                for (int side = 0; side < 4; side++)
                {
                    float reach = side < 2 ? l : w, y = floor + s * storey;
                    int n = side < 2 ? bays : Mathf.Max(1, Mathf.RoundToInt(2f * w / (flats ? 3f : 4.2f)));
                    float wide = side < 2 && !timber ? 0.72f : 0.50f;
                    for (int b = 0; b < n; b++)
                    {
                        float t = -reach + 2f * reach * (b + 0.5f) / n;
                        if (shop && side == 0 && s == 0) continue;
                        if (side == 0 && s == 0 && b == doorBay)
                        {
                            On(to.Doors, 0, t, 0.52f, floor, floor + 2.1f, 0f, 0.05f, false);
                            On(to.Frames, 0, t, 0.60f, floor + 2.1f, floor + 2.2f, 0f, 0.06f, false);
                            if (!timber) On(to.Plinth, 0, t, 1.1f, floor + 2.45f, floor + 2.55f, 0f, 0.95f, false);
                            for (int step = 0; step < 4 && floor - 0.17f * step > low - 0.1f; step++)
                                On(to.Plinth, 0, t, 0.85f, low - 0.4f, floor - 0.17f * step - 0.02f, 0.3f * step, 0.3f * step + 0.9f, false);
                            continue;
                        }
                        if (!flats && side > 1 && Chance(0.35f) || side == 1 && Chance(0.2f) || timber && s == 0 && Chance(0.6f)) continue;
                        if (timber && s == 0) { Window(side, t, 0.32f, y + 1.35f, y + 2.0f, false); continue; }
                        Window(side, t, timber ? 0.45f : wide, y + (timber ? 0.75f : 0.92f), y + 2.18f, true);
                        if (timber && side < 2 && 2f * reach / n > 2.6f) { Window(side, t + 1.15f, 0.45f, y + 0.75f, y + 2.18f, true); }
                    }
                }
        else
        {
            On(to.Doors, 0, 0f, Mathf.Min(1.3f, 0.6f * l), floor, floor + 2.2f, 0f, 0.04f);
            On(to.Glass, 0, 0.7f * l, 0.25f, floor + 1.5f, floor + 1.9f, 0f, 0.02f);
        }

        if (shop) ShopFront(to, middle, u, v, l, w, floor, low);
        if (toStreet != default) standing.Add(new Standing { Middle = middle, U = u, V = v, L = l, W = w, Shop = shop, Timber = timber });

        // --- timber frame: posts, rails and slanting braces, flush with the plaster
        if (timber)
            for (int side = 0; side < 4; side++)
            {
                float reach = side < 2 ? l : w, y = floor + storey;
                int n = Mathf.Max(2, Mathf.RoundToInt(2f * reach / 1.7f));
                for (int b = 0; b <= n; b++) On(to.Beams, side, Mathf.Clamp(-reach + 2f * reach * b / n, -reach + 0.09f, reach - 0.09f), 0.075f, y, eaves, 0f, 0.022f);
                foreach (float up in new[] { 0.10f, 0.62f, storey - 0.12f }) On(to.Beams, side, 0f, reach, y + up - 0.07f, y + up + 0.07f, 0f, 0.025f);
            }

        // --- balconies: a slab with a railing in front of the upper storeys; the long house has a terrace
        bool iron = Chance(0.45f);
        if ((kind == Home.Two || kind == Home.Block) && free(P(0f, w + 3f, 0f)))
            for (int s = 1; s < storeys; s++)
            {
                float half = Mathf.Min(l - 0.2f, bays > 3 ? 0.32f * l + 1f : 1.9f), at = kind == Home.Block && bays > 4 ? 0.48f * l : (doorBay % 2 == 0 ? -1f : 1f) * Mathf.Max(0f, l - half - 0.4f), y = floor + s * storey;
                foreach (float side in kind == Home.Block && bays > 4 ? new[] { -1f, 1f } : new[] { 1f })
                {
                    float a = side * at;
                    Block(to.Plinth, a, w + 0.7f, half, 0.7f, y - 0.16f, y);
                    Under(wall, a - half, a + half, w, w + 1.4f, y - 0.165f);
                    Faces3 rail = iron ? to.Iron : to.Frames;
                    Fence(a - half, a + half, w + 1.35f, true, y, rail, 0.95f);
                    Fence(w, w + 1.35f, a - half + 0.04f, false, y, rail, 0.95f);
                    Fence(w, w + 1.35f, a + half - 0.04f, false, y, rail, 0.95f);
                    On(to.Glass, 0, a, 0.45f, y + 0.05f, y + 2.15f, -0.05f, 0.05f);       // the door to it
                    On(to.Frames, 0, a, 0.52f, y + 2.12f, y + 2.22f, 0f, 0.07f);
                }
            }
        if (kind == Home.Long && Chance(0.55f) && free(P(0f, w + 3.5f, 0f)))
        {
            float a = -l + 2f * l * (doorBay + 0.5f) / bays, half = Mathf.Min(3.2f, l - Mathf.Abs(a));
            Block(to.Plinth, a, w + 1f, half, 1f, low - 0.6f, floor - 0.03f);
            if (half > 1.4f)
            {
                Fence(a - half, a - 0.8f, w + 1.95f, true, floor, to.Frames, 0.8f);
                Fence(a + 0.8f, a + half, w + 1.95f, true, floor, to.Frames, 0.8f);
                Fence(w, w + 1.95f, a - half + 0.05f, false, floor, to.Frames, 0.8f);
                Fence(w, w + 1.95f, a + half - 0.05f, false, floor, to.Frames, 0.8f);
            }
        }

        // --- roof with thickness, boards below the overhang, ridge
        float over = stable ? 0.35f : timber ? 0.85f : kind == Home.Two ? R(0.6f, 0.9f) : 0.5f, pitch = R(0.36f, 0.46f), back = -w - over, fore = front + over;
        float mid0 = (back + fore) / 2f, halfW = (fore - back) / 2f, top = eaves + pitch * (halfW - over), eave = eaves - pitch * over;
        bool hipped = timber || !stable && l > w * 1.12f && Chance(kind == Home.Long ? 0.55f : 0.75f);
        float ridge = hipped ? Mathf.Max(0.1f, l + over - halfW) : l + over;
        Faces3 roof = stable ? (Chance(0.5f) ? to.Sheet : to.OldTiles) : timber || Chance(0.22f) ? to.OldTiles : to.Tiles;
        const float thick = 0.16f;
        float cover = roof == to.Sheet ? 3f : roof == to.Tiles ? 4.6f : 3.4f;
        Vector3 under = P(0f, mid0, eave - 4f);
        Vector3 A = P(-l - over, back, eave + thick), B = P(l + over, back, eave + thick), C = P(l + over, fore, eave + thick), D = P(-l - over, fore, eave + thick), E = P(-ridge, mid0, top + thick), F = P(ridge, mid0, top + thick);
        roof.Outward(under, cover, u, A, B, F, E);
        roof.Outward(under, cover, u, D, C, F, E);
        if (hipped) { roof.Outward(under, cover, v, A, D, E); roof.Outward(under, cover, v, B, C, F); }
        else
            foreach (int sign in new[] { -1, 1 })
                wall.Outward(inside, raw ? 3.2f : 1f, v, P(sign * l, -w, eaves), P(sign * l, front, eaves), P(sign * l, mid0, top));
        Faces3 board = timber || stable || Chance(0.5f) ? to.Beams : to.Frames;
        float drop = eave - 0.06f;
        void Edge(Vector3 a, Vector3 b)                                     // from the board's lower edge up to the tiles
        {
            Vector3 down = Vector3.down * (thick + 0.06f);
            board.Outward(P(0f, mid0, eave), 2f, (b - a).normalized, a + down, b + down, b, a);
        }
        Edge(A, B);
        Edge(D, C);
        if (hipped)
        {
            Edge(A, D);
            Edge(B, C);
            Under(board, -l - over, l + over, back, fore, drop);
        }
        else
        {
            Edge(A, E); Edge(D, E); Edge(B, F); Edge(C, F);
            foreach (int sign in new[] { -1, 1 })                          // boards that follow the slope
            {
                float e = sign < 0 ? back : fore;
                board.Outward(P(0f, mid0, top + 5f), 2f, u, P(-l - over, e, drop), P(l + over, e, drop), P(l + over, mid0, top - 0.06f), P(-l - over, mid0, top - 0.06f));
            }
        }
        if (roof != to.Sheet) Block(roof, 0f, mid0, ridge, 0.10f, top + thick - 0.08f, top + thick + 0.07f, cover);
        float Roof(float b) => top + thick - pitch * Mathf.Abs(b - mid0);
        if (stable) return;

        // --- chimneys, water heater, downpipe
        for (int k = 0, n = kind == Home.Long ? random.Next(2, 4) : random.Next(1, 3); k < n; k++)
        {
            float a = (n == 1 ? R(-0.4f, 0.4f) : Mathf.Lerp(-0.75f, 0.75f, (k + 0.5f) / n) + R(-0.1f, 0.1f)) * ridge, b = mid0 + R(-0.35f, -0.12f) * halfW, high = top + thick + R(0.35f, 0.7f);
            Block(raw ? to.Brick : wall, a, b, 0.27f, 0.24f, Roof(b) - 0.4f, high, 1f);
            foreach (float c in new[] { -0.2f, 0.2f }) Block(to.Plinth, a + c, b, 0.05f, 0.22f, high, high + 0.18f);
            Block(to.Plinth, a, b, 0.36f, 0.33f, high + 0.18f, high + 0.25f);
        }
        if (Chance(0.42f))
        {
            float way = v.z < 0f ? 1f : -1f, b = mid0 + way * 0.45f * halfW, a = R(-0.4f, 0.4f) * ridge, y = Roof(b);      // on the slope that looks south
            for (int k = 0; k < 2; k++)
            {
                float a0 = a + k * 1.02f - 1f, a1 = a0 + 0.95f;
                to.Panels.Outward(P(a, b, y - 3f), 1f, u, P(a0, b + way * 0.75f, y - 0.05f), P(a1, b + way * 0.75f, y - 0.05f), P(a1, b - way * 0.75f, y + 0.95f), P(a0, b - way * 0.75f, y + 0.95f));
                foreach (float leg in new[] { a0, a1 }) Block(to.Frames, leg, b - way * 0.75f, 0.025f, 0.025f, y - 0.1f, y + 0.95f);
            }
            const int round = 10;                                          // the tank, lying behind the panels
            Vector3 left = P(a - 0.75f, b - way * 0.95f, y + 1.15f), right = P(a + 0.75f, b - way * 0.95f, y + 1.15f);
            Vector3 Rim(Vector3 c, int k) => c + (v * Mathf.Cos(2f * Mathf.PI * k / round) + Vector3.up * Mathf.Sin(2f * Mathf.PI * k / round)) * 0.27f;
            for (int k = 0; k < round; k++) to.Frames.Outward((left + right) / 2f, 1f, u, Rim(left, k), Rim(right, k), Rim(right, k + 1), Rim(left, k + 1));
            foreach (Vector3 c in new[] { left, right })
                for (int k = 0; k < round; k++) to.Frames.Outward((left + right) / 2f, 1f, v, c, Rim(c, k), Rim(c, k + 1));
        }
        foreach (int sign in new[] { -1, 1 }) if (!timber) Block(to.Frames, sign * (l - 0.12f), w + 0.06f, 0.045f, 0.045f, low, eaves - 0.1f);

        // --- garden wall towards the road
        if (toStreet != default || kind == Home.Block || Chance(0.4f)) return;     // the town has its own
        Faces3 bound = Chance(0.5f) ? to.Stone : to.Plinth;
        float yard = w + R(4.5f, 7f), gate = -l + 2f * l * (doorBay + 0.5f) / bays;
        for (float a = -l - 2f; a < l + 2f; a += 1.6f)
        {
            if (Mathf.Abs(a + 0.8f - gate) < 1.5f || !free(P(a, yard, 0f)) || !free(P(a + 1.6f, yard, 0f))) continue;
            Vector3 c = P(a + 0.8f, yard, 0f);
            float ground = Mathf.Min(yardHeight(P(a, yard, 0f)), yardHeight(P(a + 1.6f, yard, 0f)));
            bound.Box(c, u, v, 0.8f, 0.12f, ground - 0.4f, ground + 0.85f, bound == to.Stone ? 3f : 1f);
        }
    }

    static System.Func<Vector3, float> yardHeight;

    // Houses that can be told in the pictures of this road: place on the map, kind (always white)
    static readonly (float x, float z, Home kind)[] Seen = { (2205f, 941f, Home.Long), (2273f, 971f, Home.Two), (2141f, 941f, Home.Two) };

    static bool IsSeen(Vector3 p, out Home kind)
    {
        foreach (var s in Seen)
            if (Mathf.Abs(p.x - s.x) + Mathf.Abs(p.z - s.z) < 4f) { kind = s.kind; return true; }
        kind = default;
        return false;
    }

    /// <summary>Which kind stands on a footprint: from its size and from how close the neighbours are.</summary>
    static Home KindOf(Vector3 middle, float l, float w, int neighbours)
    {
        if (IsSeen(middle, out Home seen)) return seen;
        float area = 4f * l * w, roll = (float)At(middle + Vector3.one * 3f).NextDouble();
        if (BuiltUp(middle))                                             // a town: no barns, more blocks of flats
            return area < 58f ? Home.Long : area > 260f ? Home.Block : area > 130f ? (roll < 0.6f ? Home.Block : Home.Two) : roll < 0.66f ? Home.Two : roll < 0.90f ? Home.Long : Home.Timber;
        if (area < 58f) return roll < 0.6f ? Home.Stable : Home.Long;
        if (area > 150f && neighbours > 14) return roll < 0.45f ? Home.Block : Home.Two;
        if (l > 1.75f * w) return roll < 0.76f ? Home.Long : roll < 0.82f ? Home.Stable : Home.Two;
        return roll < 0.50f ? Home.Two : roll < 0.84f ? Home.Long : Home.Timber;
    }
}
