using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Rosel.VehicleDynamics.DriveDemo
{
    /// <summary>A divided road through real terrain, read from a file made from map data.
    /// The road surface follows stations along the middle; next to it the ground blends into a height grid.
    /// Sideways distances are measured from the middle of the road, right positive.</summary>
    public sealed class HillRoad : GroundSurface
    {
        public const float Lane = 3.5f, InnerShoulder = 1f, OuterShoulder = 2f;   // m, estimated
        public const float OuterRail = Lane + OuterShoulder + 0.5f, InnerRail = -Lane - InnerShoulder - 0.4f;   // m from the middle of the carriageway
        const double RailReach = 3.0;                                             // m; past this the car is through
        const double Verge = 1.0, VergeFall = 0.06, Blend = 20.0;                 // m beside the tarmac, slope, m until natural ground

        [Tooltip("Stations and height grid (d100.bytes)")]
        [SerializeField] TextAsset data;
        [Tooltip("Roads that join or cross this one (sideroads.bytes); may be empty")]
        [SerializeField] TextAsset joining;

        /// <summary>A road that joins or crosses the main road.</summary>
        public sealed class SideRoad
        {
            public bool Tarmac, OneWay;
            public bool Closed;       // only to be seen: barriers stand where it meets a road that is open
            public Vector2[] At;
            public float[] Half;      // half width at each point (m)
        }

        /// <summary>What stands along an edge of the road.</summary>
        public enum Edge : byte { None, Steel, Concrete, Wall, Kerb, PaintedKerb }
        public const float Layby = 3.5f;                          // m of extra tarmac in front of a stone wall, estimated

        static readonly (double, double) Gravel = (0.6, 0.02);   // grip, extra rolling resistance of a village track: a judgement
        const float Cell = 10f, Reach = 9f;                      // m; side roads are found up to Reach beyond their edge
        const double Opening = 1.5;                              // m of guard rail left out beside a side road
        SideRoad[] sideRoads;
        byte[] edges;                                            // per station: right side, left side, median; empty = steel everywhere
        List<(int road, int point)>[] near;                      // pieces of side road per cell of the height grid's area
        int nearColumns, nearRows;
        enum Zone { Eastbound, Westbound, Median, Outside }
        Zone zone;

        float[] stations;   // per station: x, z, height, grade, half distance between the carriageways, crossfall right and left side
        const int Fields = 7;
        float[] ground;
        int columns, rows, last;
        double x0, z0, cell, seaLevel;

        public int Count { get; private set; }
        public double Spacing { get; private set; }
        public override bool Hilly => true;
        public override double SeaLevelOffset { get { Load(); return seaLevel; } }

        void Load()
        {
            if (stations != null) return;
            using var r = new BinaryReader(new MemoryStream(data.bytes));
            Count = r.ReadInt32();
            Spacing = r.ReadSingle();
            seaLevel = r.ReadSingle();
            stations = new float[Count * Fields];
            for (int i = 0; i < stations.Length; i++) stations[i] = r.ReadSingle();
            columns = r.ReadInt32();
            rows = r.ReadInt32();
            x0 = r.ReadSingle();
            z0 = r.ReadSingle();
            cell = r.ReadSingle();
            ground = new float[columns * rows];
            for (int i = 0; i < ground.Length; i++) ground[i] = r.ReadSingle();
            LoadSideRoads();
        }

        void LoadSideRoads()
        {
            nearColumns = (int)(columns * cell / Cell) + 1;
            nearRows = (int)(rows * cell / Cell) + 1;
            near = new List<(int, int)>[nearColumns * nearRows];
            edges = new byte[0];
            if (joining == null) { sideRoads = new SideRoad[0]; return; }
            using var r = new BinaryReader(new MemoryStream(joining.bytes));
            sideRoads = new SideRoad[r.ReadInt32()];
            for (int k = 0; k < sideRoads.Length; k++)
            {
                var road = sideRoads[k] = new SideRoad { Tarmac = r.ReadInt32() == 1 };
                int flags = r.ReadInt32();
                road.OneWay = (flags & 1) != 0;
                road.Closed = (flags & 2) != 0;
                int n = r.ReadInt32();
                road.At = new Vector2[n];
                road.Half = new float[n];
                for (int i = 0; i < n; i++)
                {
                    road.At[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
                    road.Half[i] = r.ReadSingle();
                }
                for (int i = 0; i + 1 < n; i++)
                {
                    Vector2 a = Vector2.Min(road.At[i], road.At[i + 1]), b = Vector2.Max(road.At[i], road.At[i + 1]);
                    float far = Math.Max(road.Half[i], road.Half[i + 1]) + Reach;
                    for (int z = Column(a.y - far, z0, nearRows); z <= Column(b.y + far, z0, nearRows); z++)
                        for (int x = Column(a.x - far, x0, nearColumns); x <= Column(b.x + far, x0, nearColumns); x++)
                            (near[z * nearColumns + x] ??= new List<(int, int)>()).Add((k, i));
                }
            }
            edges = r.ReadBytes(3 * Count);
            FindBarriers();
        }

        /// <summary>A barrier across a closed road. Out: the way back to the open road.</summary>
        public struct Barrier { public Vector2 At, Out; public float Half; }
        /// <summary>Here the car stays near the open roads; the rest of the town is only to be seen.</summary>
        public Rect Town => town;
        [SerializeField] Rect town = new Rect(-6750f, -1500f, 2050f, 1100f);      // Yeniçağa
        const double BesideMain = 15.0, BesideOpen = 5.0;         // m the car may leave the main road or an open side road in the town, a judgement
        readonly List<Barrier> barriers = new List<Barrier>();
        readonly Dictionary<(int, int), List<Barrier>> barriersNear = new Dictionary<(int, int), List<Barrier>>();     // by cells of 20 m
        static (int, int) Place(double x, double z) => ((int)Math.Floor(x / 20.0), (int)Math.Floor(z / 20.0));
        public IReadOnlyList<Barrier> Barriers { get { Load(); return barriers; } }

        double FromMain(double x, double z)
        {
            Locate(x, z, out int i, out double t, out double d);
            return t < 0 || t > 1 ? double.PositiveInfinity : Math.Abs(d) - Mix(i, t, 4) - Lane - OuterShoulder;
        }

        void FindBarriers()
        {
            barriers.Clear();
            barriersNear.Clear();
            foreach (SideRoad s in sideRoads)
            {
                if (!s.Closed) continue;
                bool Free(int i) => Math.Min(ToSideRoad(s.At[i].x, s.At[i].y, out _, true) - 2.4, FromMain(s.At[i].x, s.At[i].y) - 3.0) < 0;
                bool before = Free(0);
                for (int i = 1; i < s.At.Length; i++)
                {
                    bool now = Free(i);
                    if (now == before) continue;
                    before = now;
                    int at = now ? i - 1 : i;
                    Vector2 ahead = (s.At[Math.Min(at + 1, s.At.Length - 1)] - s.At[Math.Max(at - 1, 0)]).normalized;
                    if (!barriers.Exists(b => (b.At - s.At[at]).sqrMagnitude < 25f))
                        barriers.Add(new Barrier { At = s.At[at], Out = now ? ahead : -ahead, Half = s.Half[at] + 1.6f });
                }
            }
            foreach (Barrier b in barriers)
            {
                (int x, int z) = Place(b.At.x, b.At.y);
                for (int i = -1; i <= 1; i++)
                    for (int j = -1; j <= 1; j++)
                    {
                        if (!barriersNear.TryGetValue((x + i, z + j), out List<Barrier> here)) barriersNear[(x + i, z + j)] = here = new List<Barrier>();
                        here.Add(b);
                    }
            }
        }

        /// <summary>How far a place in the town is from where the car may be.</summary>
        double Astray(double x, double z) => Math.Min(FromMain(x, z) - BesideMain, ToSideRoad(x, z, out _, true) - BesideOpen);

        (double depth, double x, double z) Closing(double x, double z)
        {
            if (barriersNear.TryGetValue(Place(x, z), out List<Barrier> close)) foreach (Barrier b in close)
            {
                double dx = x - b.At.x, dz = z - b.At.y, past = -(dx * b.Out.x + dz * b.Out.y);
                if (past > 0 && past < RailReach && Math.Abs(dx * b.Out.y - dz * b.Out.x) < b.Half) return (past, b.Out.x, b.Out.y);
            }
            if (!Town.Contains(new Vector2((float)x, (float)z))) return (0.0, 0.0, 0.0);
            double depth = Astray(x, z);
            if (depth <= 0 || depth > RailReach) return (0.0, 0.0, 0.0);
            const double e = 0.2;
            double gx = Astray(x + e, z) - Astray(x - e, z), gz = Astray(x, z + e) - Astray(x, z - e), g = Math.Sqrt(gx * gx + gz * gz);
            return g < 1e-6 || double.IsNaN(g) || double.IsInfinity(g) ? (0.0, 0.0, 0.0) : (depth, -gx / g, -gz / g);
        }

        /// <summary>What stands at the outer edge or along the median; side: -1 or 1.</summary>
        public Edge EdgeAt(int i, int side, bool outer)
        {
            Load();
            int k = 3 * i + (outer ? (side > 0 ? 0 : 1) : 2);
            return k < edges.Length ? (Edge)edges[k] : Edge.Steel;
        }

        /// <summary>Metres from the middle of the carriageway to the outer rail or wall.</summary>
        public float OuterEdge(int i, int side) => OuterRail + (EdgeAt(i, side, true) == Edge.Wall ? Layby : 0f);

        /// <summary>Can a car leave the carriageway here: no rail or wall, or an opening for a side road?</summary>
        bool Passable(int i, double t, double d, bool outer)
        {
            Edge e = EdgeAt(i, d < 0 ? -1 : 1, outer);
            return e == Edge.None || e == Edge.Kerb || e == Edge.PaintedKerb || Open(i, t, d, outer);
        }

        static int Column(double v, double from, int count) => Math.Max(0, Math.Min(count - 1, (int)((v - from) / Cell)));

        public SideRoad[] SideRoads { get { Load(); return sideRoads; } }

        /// <summary>Metres to the edge of the nearest side road, negative on it; infinite where none is near.</summary>
        public double ToSideRoad(double x, double z, out SideRoad road, bool openOnly = false)
        {
            Load();
            road = null;
            double best = double.PositiveInfinity;
            List<(int road, int point)> pieces = near[Column(z, z0, nearRows) * nearColumns + Column(x, x0, nearColumns)];
            if (pieces == null) return best;
            foreach ((int k, int i) in pieces)
            {
                SideRoad s = sideRoads[k];
                if (openOnly && s.Closed) continue;
                double ax = s.At[i].x, az = s.At[i].y, dx = s.At[i + 1].x - ax, dz = s.At[i + 1].y - az;
                double t = Math.Max(0, Math.Min(1, ((x - ax) * dx + (z - az) * dz) / Math.Max(1e-9, dx * dx + dz * dz)));
                double ex = x - ax - t * dx, ez = z - az - t * dz;
                double edge = Math.Sqrt(ex * ex + ez * ez) - s.Half[i] - t * (s.Half[i + 1] - s.Half[i]);
                // Where two overlap, tarmac wins over gravel
                if (road != null && edge < 0 && best < 0 ? s.Tarmac && !road.Tarmac : edge < best) (best, road) = (edge, s);
            }
            return best;
        }

        double Get(int i, int field) => stations[i * Fields + field];
        double Mix(int i, double t, int field) => Get(i, field) + t * (Get(i + 1, field) - Get(i, field));

        /// <summary>Middle of the road at a station.</summary>
        public Vector2 Middle(int i) { Load(); return new Vector2((float)Get(i, 0), (float)Get(i, 1)); }
        public Vector2 Ahead(int i) { Load(); return (Middle(Math.Min(i + 1, Count - 1)) - Middle(Math.Max(i - 1, 0))).normalized; }
        /// <summary>Distance from the middle of the road to the middle of each carriageway.</summary>
        public float HalfGap(int i) { Load(); return (float)Get(i, 4); }
        /// <summary>World position beside a station.</summary>
        public Vector3 Beside(int i, float sideways)
        {
            Vector2 a = Ahead(i), p = Middle(i) + new Vector2(a.y, -a.x) * sideways;
            return new Vector3(p.x, (float)Height(p.x, p.y), p.y);
        }

        double Far2(int i, double x, double z) { double a = Get(i, 0) - x, b = Get(i, 1) - z; return a * a + b * b; }

        int Walk(int i, double x, double z)
        {
            double d = Far2(i, x, z);
            while (i + 1 < Count && Far2(i + 1, x, z) < d) d = Far2(++i, x, z);
            while (i > 0 && Far2(i - 1, x, z) < d) d = Far2(--i, x, z);
            return i;
        }

        /// <summary>Place relative to the road: piece i, share t of it (outside 0..1 only beyond the ends), metres sideways.</summary>
        public void Locate(double x, double z, out int i, out double t, out double sideways)
        {
            Load();
            i = Walk(last, x, z);
            if (Far2(i, x, z) > 40.0 * 40.0)
            {
                for (int k = 0; k < Count; k += 8) if (Far2(k, x, z) < Far2(i, x, z)) i = k;
                i = Walk(i, x, z);
            }
            last = i;
            i = Math.Min(i, Count - 2);
            for (int tries = 0; ; tries++)
            {
                double ax = Get(i + 1, 0) - Get(i, 0), az = Get(i + 1, 1) - Get(i, 1), l2 = ax * ax + az * az;
                double px = x - Get(i, 0), pz = z - Get(i, 1);
                t = (px * ax + pz * az) / l2;
                sideways = (px * az - pz * ax) / Math.Sqrt(l2);
                if (t < 0 && i > 0 && tries == 0) i--;
                else break;
            }
            if (i > 0 && t < 0) t = 0;
            if (i < Count - 2 && t > 1) t = 1;
        }

        double Natural(double x, double z)
        {
            double c = Math.Max(0, Math.Min(columns - 1.001, (x - x0) / cell)), r = Math.Max(0, Math.Min(rows - 1.001, (z - z0) / cell));
            int i = (int)c, j = (int)r;
            double a = c - i, b = r - j;
            double Row(int k)
            {
                int o = Math.Max(0, Math.Min(rows - 1, k)) * columns;
                return Cubic(ground[o + Math.Max(0, i - 1)], ground[o + i], ground[o + i + 1], ground[o + Math.Min(columns - 1, i + 2)], a);
            }
            return Cubic(Row(j - 1), Row(j), Row(j + 1), Row(j + 2), b);
        }

        static double Cubic(double a, double b, double c, double d, double t) =>
            b + 0.5 * t * (c - a + t * (2 * a - 5 * b + 4 * c - d + t * (3 * (b - c) + d - a)));

        public override double Height(double x, double z)
        {
            Locate(x, z, out int i, out double t, out double d);
            double u = Math.Max(0, Math.Min(1, t)), gap = Mix(i, u, 4);
            double edge = gap + Lane + OuterShoulder, median = gap - Lane - InnerShoulder, out_ = Math.Abs(d);
            double beyond = Math.Max(0, Math.Max(out_ - edge - Verge, Math.Abs(t - u) * Spacing));
            if (beyond >= Blend) return Natural(x, z);

            // Hermite curve through heights and grades, so the slope has no steps
            double h0 = Get(i, 2), h1 = Get(i + 1, 2), g0 = Get(i, 3) * Spacing, g1 = Get(i + 1, 3) * Spacing, u2 = u * u, u3 = u2 * u;
            double road = (2 * u3 - 3 * u2 + 1) * h0 + (u3 - 2 * u2 + u) * g0 + (3 * u2 - 2 * u3) * h1 + (u3 - u2) * g1;
            double across = Math.Max(0, Math.Min(out_, edge) - median);
            road += d > 0 ? across * Mix(i, u, 5) : -across * Mix(i, u, 6);
            road -= VergeFall * Math.Max(0, out_ - edge);
            if (beyond <= 0) return road;
            double w = beyond / Blend;
            w = w * w * (3 - 2 * w);
            return road + w * (Natural(x, z) - road);
        }

        public override (double grip, double rolling) At(float x, float z)
        {
            Locate(x, z, out int i, out double t, out double d);
            double gap = Mix(i, Math.Max(0, Math.Min(1, t)), 4), off = Math.Abs(d) - gap;
            if (t >= 0 && t <= 1 && off > -Lane - InnerShoulder && off < OuterEdge(i, d < 0 ? -1 : 1) - 0.5) return (1.0, 0.0);
            return ToSideRoad(x, z, out SideRoad side) > 0 ? RoadEnvironment.Grass : side.Tarmac ? (1.0, 0.0) : Gravel;
        }

        public override bool HasRails => true;

        public override (double depth, double x, double z) Rail(double x, double z)
        {
            var closed = Closing(x, z);
            if (closed.depth > 0) return closed;
            Locate(x, z, out int i, out double t, out double d);
            if (t < 0 || t > 1) return (0.0, 0.0, 0.0);
            double gap = Mix(i, t, 4), off = zone == Zone.Eastbound ? d - gap : zone == Zone.Westbound ? -d - gap : Math.Abs(d) - gap;
            bool outer = zone == Zone.Outside || zone != Zone.Median && off > 0;
            // Past the rail is away from the side the car is on
            double wall = OuterEdge(i, d < 0 ? -1 : 1);
            double depth = zone == Zone.Outside ? wall - off : zone == Zone.Median ? off - InnerRail : outer ? off - wall : InnerRail - off;
            if (depth <= 0 || depth > RailReach || Passable(i, t, d, outer)) return (0.0, 0.0, 0.0);
            double ax = Get(i + 1, 0) - Get(i, 0), az = Get(i + 1, 1) - Get(i, 1), length = Math.Sqrt(ax * ax + az * az);
            bool towardsMiddle = zone == Zone.Median || zone != Zone.Outside && outer;
            double way = (towardsMiddle ? -1.0 : 1.0) * Side(d) / length;
            return (depth, way * az, -way * ax);
        }

        /// <summary>Which way out from the middle; on a carriageway fixed, so that a wide slide does not flip it.</summary>
        double Side(double d) => zone == Zone.Eastbound ? 1.0 : zone == Zone.Westbound ? -1.0 : d < 0 ? -1.0 : 1.0;

        /// <summary>True where a side road goes through the guard rail.</summary>
        bool Open(int i, double t, double d, bool outer)
        {
            double ax = Get(i + 1, 0) - Get(i, 0), az = Get(i + 1, 1) - Get(i, 1), length = Math.Sqrt(ax * ax + az * az);
            // Just behind the rail: a side road that ends on the carriageway does not open the median
            double at = (d < 0 ? -1.0 : 1.0) * (Mix(i, t, 4) + (outer ? OuterRail + 1.5 : InnerRail - 1.5)) / length;
            return ToSideRoad(Get(i, 0) + t * ax + az * at, Get(i, 1) + t * az - ax * at, out _) < Opening;
        }

        /// <summary>Is the guard rail left out here? side: -1 or 1, share: 0..1 between two stations.</summary>
        public bool RailOpen(int i, float share, int side, bool outer) { Load(); return Open(Math.Min(i, Count - 2), share, side, outer); }

        public override void Follow(double x, double z, bool placed = false)
        {
            Locate(x, z, out int i, out double t, out double d);
            double u = Math.Max(0, Math.Min(1, t)), off = Math.Abs(d) - Mix(i, u, 4), wall = OuterEdge(i, d < 0 ? -1 : 1);
            Zone now = off > wall ? Zone.Outside : off < InnerRail ? Zone.Median : d > 0 ? Zone.Eastbound : Zone.Westbound;
            if (now == zone) return;
            // Through an opening, or so far past the rail that it has given way
            double past = Math.Min(Math.Abs(off - wall), Math.Abs(off - InnerRail));
            if (placed || t != u || past > RailReach || Passable(i, u, d, off > 0)) zone = now;
        }

        /// <summary>Height above the untouched ground: positive on an embankment.</summary>
        public double Fill(double x, double z) { Load(); return Height(x, z) - Natural(x, z); }
    }
}
