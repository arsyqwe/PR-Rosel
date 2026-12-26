using System;

namespace Rosel.VehicleDynamics
{
    /// <summary>Everything outside the car: air, wind and road (environment.py).</summary>
    public sealed class RoadEnvironment
    {
        public double T_air = 20.0;       // degC
        public double altitude;           // m
        public double wind_x, wind_y;     // m/s, where the air moves to, world axes
        public double road_grip = 1.0;    // 1 dry, about 0.6-0.7 wet, 0.2-0.3 snow
        public double slope_x, slope_y;   // rise/run of the road plane along world X and Y
        public double load_factor = 1.0;  // weight pressing on the road: > 1 in a dip, < 1 over a crest
        public double? rho_air;           // fixed density, or null: from T_air and altitude
        /// <summary>Bumps relative to the road plane: height (m) at world X, Y. May be null.</summary>
        public Func<double, double, double> road_height;

        /// <summary>Hills: slopes along world X and Y at a place, added to slope_x and slope_y. May be null.
        /// Called 12 times per ms. The model works out crests and dips itself.</summary>
        public Func<double, double, (double x, double y)> terrain;

        public (double x, double y) Slope(double X, double Y)
        {
            if (terrain == null) return (slope_x, slope_y);
            (double a, double b) = terrain(X, Y);
            return (slope_x + a, slope_y + b);
        }

        /// <summary>Guard rails: how far a point is past the rail (m, 0 or less = clear) and the direction back
        /// to the road. May be null. Called 16 times per ms.</summary>
        public Func<double, double, (double depth, double nx, double ny)> barrier;

        // environment.py says where the values come from
        public const double RailStiffness = 100000.0, RailTight = 1.3, RailFriction = 0.3, RailSpringBack = 0.1;

        /// <summary>Surface under a wheel at world X, Y: grip relative to dry asphalt and extra rolling
        /// resistance coefficient. May be null. Called 16 times per ms: keep it fast.</summary>
        public Func<double, double, (double grip, double rolling)> ground;

        /// <summary>Short dry grass on firm ground (environment.py says where the values come from).</summary>
        public static readonly (double grip, double rolling) Grass = (0.38, 0.05);

        public double Density => rho_air ??
            101325.0 * Math.Pow(1.0 - 2.25577e-5 * altitude, 5.25588) / (287.05 * (T_air + 273.15));

        /// <summary>Random ISO 8608 road, class 'A' (very good) to 'H'. Same seed, same road as in Python.</summary>
        public static Func<double, double, double> RoughRoad(char isoClass = 'B', int seed = 0, int waves = 60)
        {
            double gd0 = 16e-6 * Math.Pow(4, isoClass - 'A');
            long x = seed * 7919L + 1;
            double Phase() { x = x * 48271 % 2147483647; return x / 2147483647.0 * 2 * Math.PI; }
            for (int i = 0; i < 5; i++) Phase();
            double lo = 1 / 50.0, hi = 1 / 0.4;
            double[] k = new double[waves], amp = new double[waves], p1 = new double[waves], p2 = new double[waves];
            for (int i = 0; i < waves; i++)
            {
                double n1 = lo * Math.Pow(hi / lo, i / (double)waves), n2 = lo * Math.Pow(hi / lo, (i + 1) / (double)waves);
                double n = Math.Sqrt(n1 * n2);
                k[i] = 2 * Math.PI * n;
                amp[i] = Math.Sqrt(2 * gd0 * Math.Pow(n / 0.1, -2) * (n2 - n1));
                p1[i] = Phase();
                p2[i] = Phase();
            }
            return (X, Y) =>
            {
                double c = Math.Cos(Math.PI * Y / 3), s = Math.Sin(Math.PI * Y / 3), h = 0;
                for (int i = 0; i < waves; i++)
                    h += amp[i] * (c * Math.Cos(k[i] * X + p1[i]) + s * Math.Cos(k[i] * X + p2[i]));
                return h;
            };
        }
    }
}
