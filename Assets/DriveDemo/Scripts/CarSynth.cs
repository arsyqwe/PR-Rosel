using System;
using UnityEngine;

namespace Rosel.VehicleDynamics.DriveDemo
{
    /// <summary>Makes the sound of the car from the model's signals, without recordings: eight cylinders that fire one after the other into two
    /// exhaust pipes, turbochargers, tires and wind. Engine speed, pedal and boost are the model's; levels and tone are by ear and taste,
    /// not measured on a C 63. Runs on the audio thread, so it only reads a few plain numbers.</summary>
    public sealed class CarSynth
    {
        const float IdleRpm = 750f;
        // Any V8 with a crankshaft of four crank pins at 90 degrees: the banks do not fire in turn, which gives the burble
        static readonly int[] Bank = { 0, 1, 1, 0, 1, 0, 0, 1 };

        public int SampleRate = 48000;
        public volatile float Rpm = IdleRpm, Load, Boost, Squeal, Speed, Inside;
        public volatile float Volume = 0.6f, EngineLevel = 1f, TurboLevel = 1f, TireLevel = 1f, WindLevel = 0.12f;
        public volatile bool Sport;
        volatile int lifts, shifts;
        volatile float liftBoost;

        uint seed = 2463534242;
        double phase;                                   // in cylinders: 0..8 are two turns of the crankshaft
        float rpm = IdleRpm, load, boost, squeal, speed, volume, inside;
        readonly float[] age = new float[8], force = new float[8];
        readonly Pipe[] header = { new Pipe(), new Pipe() }, tail = { new Pipe(), new Pipe() };
        readonly float[] soft = new float[2], softer = new float[2], low = new float[2], cabin = new float[2], cabin2 = new float[2];
        readonly Band whoosh = new Band(), valve = new Band();
        double whistleA, whistleB, flutter, chirp;
        float spool, release, cut, pops, wind, hiss, rumble;
        int seenLifts, seenShifts;
        float held;                                     // pedal a moment ago
        int gear;

        /// <summary>A pipe with an open end: what runs along it comes back upside down, later and duller.</summary>
        sealed class Pipe
        {
            readonly float[] line = new float[4096];
            int at;
            float dull;
            public float Through(float x, int delay, float back)
            {
                float y = line[(at - delay) & 4095];
                dull += (y - dull) * 0.35f;
                line[at] = x - back * dull;
                at = (at + 1) & 4095;
                return line[(at - 1) & 4095];
            }
        }

        /// <summary>Lets through what lies around one frequency.</summary>
        sealed class Band
        {
            float low, band;
            public float Pass(float x, float hertz, float narrow, float dt)
            {
                float f = 2f * Mathf.Sin(Mathf.PI * Mathf.Min(hertz * dt, 0.16f));
                low += f * band;
                float high = x - low - narrow * band;
                band += f * high;
                return band;
            }
        }

        float Noise()
        {
            seed ^= seed << 13;
            seed ^= seed >> 17;
            seed ^= seed << 5;
            return seed * (2f / uint.MaxValue) - 1f;
        }

        /// <summary>Engine speed to show and hear. In neutral the model has no engine speed: rev with the pedal.</summary>
        public static float EngineRpm(VehicleSimulation sim, double throttle)
        {
            VehicleParams p = sim.Model.P;
            if (sim.Telemetry.gear != 0) return Mathf.Max(IdleRpm, (float)sim.Telemetry.rpm);
            return Mathf.Lerp(IdleRpm, (float)p.launch_rpm, 3f * (float)throttle);
        }

        public void Listen(VehicleSimulation sim, double throttle, float seconds)
        {
            Rpm = EngineRpm(sim, throttle);
            Speed = (float)Math.Abs(sim.State[FourWheelModel.VX]);
            float worst = 0f;
            for (int i = 0; i < 4; i++)
            {
                if (sim.Telemetry.groundGrip[i] < 0.7) continue;   // tires do not squeal on grass
                double slip = Math.Sqrt(Math.Pow(sim.State[FourWheelModel.SX + i], 2) + Math.Pow(sim.State[FourWheelModel.SY + i], 2));
                float loaded = Mathf.Clamp01((float)sim.Telemetry.Fz[i] / 2500f);
                worst = Mathf.Max(worst, loaded * Mathf.InverseLerp(0.07f, 0.20f, (float)slip));   // grip peaks near 0.1
            }
            Squeal = worst * Mathf.InverseLerp(2f, 8f, Speed);
            Sport = sim.Aids != null && sim.Aids.Sport;
            Signals(throttle, sim.Model.P.turbo_lag > 0.0 ? (float)sim.State[FourWheelModel.BOOST] : 0f, sim.Telemetry.gear, seconds);
        }

        /// <summary>Pedal, boost and gear: lifting the foot opens the bypass valves, changing up cuts the ignition for a moment.</summary>
        public void Signals(double throttle, float pressure, int nowGear, float seconds)
        {
            Load = (float)throttle;
            held = Mathf.Max((float)throttle, held - 2f * seconds);
            if (throttle < 0.12 && held > 0.35f)
            {
                held = 0f;
                if (pressure > 0.25f) { liftBoost = pressure; lifts++; }
            }
            if (nowGear > gear && gear > 0 && throttle > 0.25) shifts++;
            gear = nowGear;
            Boost = pressure;
        }

        public void Fill(float[] data, int channels)
        {
            float dt = 1f / SampleRate, follow = 1f - Mathf.Exp(-dt / 0.03f),   // 30 ms: no clicks
                rev = 1f - Mathf.Exp(-dt / 0.06f), slow = 1f - Mathf.Exp(-dt / 0.15f);      // the engine and the turbines have inertia
            if (seenLifts != lifts)
            {
                seenLifts = lifts;
                release = liftBoost;
                pops = Mathf.Max(0f, rpm - 2500f) / 3500f * (Sport ? 1.5f : 0.6f);
            }
            if (seenShifts != shifts)
            {
                seenShifts = shifts;
                cut = 1f;
            }
            int first = (int)(0.0042f * SampleRate), second = (int)(0.0131f * SampleRate);
            for (int n = 0; n < data.Length; n += channels)
            {
                rpm += (Rpm - rpm) * rev;
                load += (Load - load) * follow;
                boost += (Boost - boost) * follow;
                squeal += (Squeal - squeal) * follow;
                speed += (Speed - speed) * follow;
                volume += (Volume - volume) * follow;
                inside += (Inside - inside) * slow;
                float noise = Noise(), turns = rpm / 60f * dt;

                // Cylinders: the valve opens, pressure shoots into the pipe and runs out
                int before = (int)phase;
                phase += 4f * turns;
                if (phase >= 8.0) phase -= 8.0;
                int now = (int)phase;
                if (now != before)
                {
                    float strong = 0.34f + 0.66f * load;
                    if (cut > 0.25f) strong *= 0.12f;
                    else if (load < 0.1f && pops > 0.02f && 0.5f + 0.5f * Noise() < 0.22f * pops) strong = 1.0f + 0.9f * pops;      // unburnt fuel bangs in the pipe
                    age[now] = 0f;
                    force[now] = strong * (1f + 0.09f * Noise());
                }
                float left = 0f, right = 0f;
                for (int k = 0; k < 8; k++)
                {
                    float x = age[k] * 21f;                       // the pulse is highest after 17 degrees of the crankshaft
                    age[k] += turns;
                    if (x > 11f) continue;
                    float pulse = force[k] * x * Mathf.Exp(1f - x) * (1f + (0.25f + 0.45f * load) * noise);
                    if (Bank[k] == 0) left += pulse; else right += pulse;
                }
                cut = Mathf.Max(0f, cut - dt / 0.085f);
                pops = Mathf.Max(0f, pops - dt / 1.6f);

                left = tail[0].Through(header[0].Through(left, first, 0.38f), second, 0.52f);
                right = tail[1].Through(header[1].Through(right, first + 17, 0.38f), second + 190, 0.52f);
                float open = 1f - Mathf.Exp(-2f * Mathf.PI * dt * (750f + 2000f * load + 0.16f * rpm + 900f * Mathf.Min(1f, pops)));    // the silencers let more through at full load
                float loud = (0.95f + 0.45f * load + 0.25f * Mathf.Min(1f, pops)) * (0.75f + rpm / 9000f) * (Sport ? 1.1f : 0.95f);
                float Silenced(int side, float x)
                {
                    soft[side] += (x - soft[side]) * open;
                    softer[side] += (soft[side] - softer[side]) * open;
                    low[side] += (softer[side] - low[side]) * (2f * Mathf.PI * 28f * dt);      // no standing pressure, nothing below hearing
                    return (float)Math.Tanh((softer[side] - low[side]) * loud * 1.3f) * 0.78f;
                }
                float a = Silenced(0, left + 0.12f * right), b = Silenced(1, 0.72f * right + 0.12f * left);      // the longer pipe is the quieter one

                // Turbochargers: whistle of 1.2 to 4.5 kHz, as in papers on the noise of car turbochargers, and the rush of the air
                float want = boost * (0.30f + 0.70f * Mathf.Min(1f, rpm / 6000f));
                spool += (want - spool) * slow;
                float pitch = 1200f + 3300f * spool;
                whistleA += pitch * dt;
                whistleB += pitch * 1.017f * dt;
                if (whistleA >= 1.0) whistleA -= 1.0;
                if (whistleB >= 1.0) whistleB -= 1.0;
                float turbo = spool * spool * 0.058f * ((float)Math.Sin(2.0 * Math.PI * whistleA) + 0.7f * (float)Math.Sin(2.0 * Math.PI * whistleB));
                turbo += whoosh.Pass(noise, 1300f + 1900f * spool, 0.55f, dt) * 0.075f * spool * (0.25f + 0.75f * load);
                // Foot off: the air behind the throttle blows off in beats
                release = Mathf.Max(0f, release - release * dt / 0.24f);
                flutter += (16f + 12f * release) * dt;
                if (flutter >= 1.0) flutter -= 1.0;
                float beat = 0.55f + 0.45f * (float)Math.Sin(2.0 * Math.PI * flutter);
                turbo += valve.Pass(noise, 1500f + 2300f * release, 0.45f, dt) * 0.62f * release * beat;

                wind += (noise - wind) * 0.06f;
                float air = wind * Mathf.Min(1f, speed * speed / 3600f) * 1.2f * WindLevel;
                rumble += (noise - rumble) * 0.016f;
                air += rumble * Mathf.Min(1f, speed / 40f) * 0.35f * TireLevel;              // tires rolling on tarmac

                hiss += (noise - hiss) * 0.25f;
                chirp += (720.0 + 140.0 * squeal + 500.0 * hiss) * dt;   // a rough, wavering tone
                if (chirp >= 1.0) chirp -= 1.0;
                float tires = squeal * (0.16f * (float)Math.Sin(2.0 * Math.PI * chirp) + 0.10f * hiss);

                // Behind glass: the high notes stay outside
                float rest = turbo * TurboLevel * (1f - 0.45f * inside) + air * (1f - 0.35f * inside) + tires * TireLevel * (1f - 0.5f * inside);
                float Heard(int side, float x)
                {
                    cabin[side] += (x - cabin[side]) * (2f * Mathf.PI * 650f * dt);
                    cabin2[side] += (cabin[side] - cabin2[side]) * (2f * Mathf.PI * 1400f * dt);
                    return (float)Math.Tanh(Mathf.Lerp(x, 1.05f * cabin2[side], inside) * EngineLevel + rest) * volume;
                }
                float l = Heard(0, 0.72f * a + 0.28f * b), r = Heard(1, 0.28f * a + 0.72f * b);
                if (channels == 1) { data[n] += 0.5f * (l + r); continue; }
                data[n] += l;
                data[n + 1] += r;
            }
        }
    }
}
