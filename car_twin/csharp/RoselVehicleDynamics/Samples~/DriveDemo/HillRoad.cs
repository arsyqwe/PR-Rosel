using System;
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
            return t >= 0 && t <= 1 && off > -Lane - InnerShoulder && off < Lane + OuterShoulder ? (1.0, 0.0) : RoadEnvironment.Grass;
        }

        public override bool HasRails => true;

        public override (double depth, double x, double z) Rail(double x, double z)
        {
            Locate(x, z, out int i, out double t, out double d);
            if (t < 0 || t > 1) return (0.0, 0.0, 0.0);
            double off = Math.Abs(d) - Mix(i, t, 4), depth = Math.Max(off - OuterRail, InnerRail - off);
            if (depth <= 0 || depth > RailReach) return (0.0, 0.0, 0.0);
            double ax = Get(i + 1, 0) - Get(i, 0), az = Get(i + 1, 1) - Get(i, 1), length = Math.Sqrt(ax * ax + az * az);
            double way = (off > 0 ? -1.0 : 1.0) * (d < 0 ? -1.0 : 1.0) / length;   // outer rail: towards the middle, inner rail: away from it
            return (depth, way * az, -way * ax);
        }

        /// <summary>Height above the untouched ground: positive on an embankment.</summary>
        public double Fill(double x, double z) { Load(); return Height(x, z) - Natural(x, z); }
    }
}
