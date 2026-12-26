// Replays manoeuvres recorded by tests/test_csharp.py and compares every state at every step.
// Usage: ParityCheck <folder>. Each manoeuvre is a name.txt (settings) and a name.bin (doubles:
// steer, throttle, brake, 50 states, rpm, gear, steering torque per row).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using Rosel.VehicleDynamics;

static class Program
{
    const int Columns = 3 + FourWheelModel.StateCount + 3;

    static int Main(string[] args)
    {
        foreach (string file in Directory.GetFiles(args[0], "*.txt").OrderBy(f => f)) Compare(file);
        Speed(Directory.GetFiles(args[0], "*.txt").OrderBy(f => f).First());
        return 0;
    }

    static Dictionary<string, string> Settings(string file) => File.ReadAllLines(file)
        .Where(l => l.Contains('=')).Select(l => l.Split('=', 2)).ToDictionary(a => a[0], a => a[1]);

    static VehicleSimulation Create(Dictionary<string, string> cfg)
    {
        double D(string key, double other) => cfg.TryGetValue(key, out string v) ? double.Parse(v, CultureInfo.InvariantCulture) : other;
        VehicleParams p = VehicleParams.FromJson(File.ReadAllText(cfg["car"]));
        RoadEnvironment env = null;
        if (cfg.ContainsKey("env"))
        {
            env = new RoadEnvironment
            {
                T_air = D("T_air", 20), altitude = D("altitude", 0), wind_x = D("wind_x", 0), wind_y = D("wind_y", 0),
                road_grip = D("road_grip", 1), slope_x = D("slope_x", 0), slope_y = D("slope_y", 0), load_factor = D("load_factor", 1)
            };
            if (cfg.TryGetValue("road", out string c)) env.road_height = RoadEnvironment.RoughRoad(c[0], (int)D("seed", 0));
            if (cfg.ContainsKey("rail_at"))
            {
                double at = D("rail_at", 0);
                env.barrier = (X, Y) => (Y - at, 0.0, -1.0);
            }
            if (cfg.ContainsKey("hills"))
            {
                double a = D("hills", 0);
                env.terrain = (X, Y) => (a * Math.Sin(X / 20), 0.5 * a * Math.Cos(Y / 9));
            }
            if (cfg.ContainsKey("grass_beyond"))
            {
                double edge = D("grass_beyond", 0);
                env.ground = (X, Y) => Y > edge ? RoadEnvironment.Grass : (1.0, 0.0);
            }
        }
        int? gear = cfg.ContainsKey("gear") ? (int)D("gear", 0) : (int?)null;
        double? tire = cfg.ContainsKey("T_tire") ? D("T_tire", 0) : (double?)null;
        var sim = new VehicleSimulation(new FourWheelModel(p, gear, env), cfg["aids"] == "1", D("v0", 0), tire, D("T_oil", 90));
        if (sim.Aids != null) sim.Aids.Sport = D("sport", 0) == 1;
        return sim;
    }

    static void Compare(string file)
    {
        byte[] raw = File.ReadAllBytes(Path.ChangeExtension(file, ".bin"));
        var data = new double[raw.Length / 8];
        Buffer.BlockCopy(raw, 0, data, 0, raw.Length);
        int rows = data.Length / Columns, n = FourWheelModel.StateCount;
        Dictionary<string, string> cfg = Settings(file);
        VehicleSimulation sim = Create(cfg);
        double reverse = Second(cfg, "reverse_at"), drive = Second(cfg, "drive_at");
        double worst = 0, largest = 0, signals = 0;
        int where = 0, gearErrors = 0;
        for (int row = 0; row < rows; row++)
        {
            int o = row * Columns;
            for (int i = 0; i < n; i++)
            {
                double real = data[o + 3 + i], e = Math.Abs(sim.State[i] - real) / (1.0 + Math.Abs(real));
                if (!(e <= worst)) { worst = e; where = i; }
                largest = Math.Max(largest, Math.Abs(real));
            }
            if (sim.Time >= reverse) sim.Model.SelectGear(sim.Time >= drive ? (int?)null : -1);
            sim.Step(data[o], data[o + 1], data[o + 2]);
            signals = Math.Max(signals, Math.Abs(sim.Telemetry.rpm - data[o + 3 + n]) / 1000.0);
            signals = Math.Max(signals, Math.Abs(sim.Telemetry.steerTorque - data[o + 5 + n]));
            if (sim.Telemetry.gear != (int)data[o + 4 + n]) gearErrors++;
        }
        Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "RESULT {0} rows={1} state={2:E2} index={3} signals={4:E2} gear={5}",
            Path.GetFileNameWithoutExtension(file), rows, worst, where, signals, gearErrors));
    }

    static double Second(Dictionary<string, string> cfg, string key) =>
        cfg.TryGetValue(key, out string v) ? double.Parse(v, CultureInfo.InvariantCulture) : double.PositiveInfinity;

    static void Speed(string file)
    {
        VehicleSimulation sim = Create(Settings(file));
        for (int i = 0; i < 20000; i++) sim.Step(0.02, 0.4, 0);   // warm-up
        var clock = new Stopwatch();
        long before = GC.GetAllocatedBytesForCurrentThread();
        clock.Start();
        const int steps = 100000;
        for (int i = 0; i < steps; i++) sim.Step(0.02, 0.4, 0);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        double us = clock.Elapsed.TotalMilliseconds * 1000 / steps;
        Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "SPEED us_per_step={0:F2} bytes_allocated={1}",
            us, allocated));
    }
}
