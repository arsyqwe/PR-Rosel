using System;
using UnityEngine;

namespace Rosel.VehicleDynamics.DriveDemo
{
    /// <summary>Engine, tire and wind sound made from the model's signals, without recordings.
    /// A sketch of a V8, not the sound of the real car.</summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class CarSound : MonoBehaviour
    {
        [SerializeField] VehicleBridge car;
        [SerializeField, Range(0f, 1f)] float volume = 0.6f;
        [SerializeField, Range(0f, 1f)] float engine = 1f, tires = 1f, wind = 0.12f;

        readonly CarSynth synth = new CarSynth();
        volatile bool ready;

        void Start()
        {
            synth.SampleRate = AudioSettings.outputSampleRate;
            var source = GetComponent<AudioSource>();
            source.clip = AudioClip.Create("silence", synth.SampleRate, 1, synth.SampleRate, false);   // keeps the filter below running
            source.loop = true;
            source.spatialBlend = 0f;
            source.Play();
            ready = true;
        }

        void Update()
        {
            if (car != null && car.Simulation != null) synth.Listen(car.Simulation, car.Throttle);
            synth.EngineLevel = engine;
            synth.TireLevel = tires;
            synth.WindLevel = wind;
            synth.Volume = Time.timeScale > 0f ? volume : 0f;
        }

        void OnAudioFilterRead(float[] data, int channels)
        {
            if (ready) synth.Fill(data, channels);
        }
    }

    /// <summary>Makes the samples. Runs on the audio thread, so it only reads a few plain numbers.</summary>
    public sealed class CarSynth
    {
        const float IdleRpm = 750f;
        // Loudness of each half order of the crankshaft: order 4 is the firing rate of a V8,
        // the uneven ones below it give the burble.
        static readonly float[] Orders = { 0.10f, 0.16f, 0.26f, 0.42f, 0.22f, 0.34f, 0.16f, 1.00f, 0.12f, 0.20f, 0.10f, 0.30f, 0f, 0.10f, 0f, 0.32f };

        public int SampleRate = 48000;
        public volatile float Rpm = IdleRpm, Load, Squeal, Speed, Volume = 0.6f, EngineLevel = 1f, TireLevel = 1f, WindLevel = 0.12f;

        readonly System.Random random = new System.Random(1);
        double crank, chirp;
        float rpm = IdleRpm, load, squeal, speed, volume, wind, hiss;

        /// <summary>Engine speed to show and hear. While the clutch slips the model holds the engine at launch
        /// rpm, also with no throttle; a real engine then follows the wheels or idles.</summary>
        public static float EngineRpm(VehicleSimulation sim, double throttle)
        {
            VehicleParams p = sim.Model.P;
            float rpm = (float)sim.Telemetry.rpm, launch = (float)p.launch_rpm;
            if (rpm > launch) return rpm;
            int gear = sim.Telemetry.gear;
            double ratio = gear == 0 ? 0.0 : (gear < 0 ? p.reverse_ratio : p.gear_ratios[gear - 1]) * p.final_drive;
            float wheels = (float)(Math.Abs(sim.State[FourWheelModel.VX]) / p.tire_rear.radius * ratio * 60.0 / (2.0 * Math.PI));
            return Mathf.Max(Mathf.Lerp(IdleRpm, launch, 3f * (float)throttle), Mathf.Min(wheels, launch));
        }

        public void Listen(VehicleSimulation sim, double throttle)
        {
            Rpm = EngineRpm(sim, throttle);
            Load = (float)throttle;
            Speed = (float)Math.Abs(sim.State[FourWheelModel.VX]);
            float worst = 0f;
            for (int i = 0; i < 4; i++)
            {
                double slip = Math.Sqrt(Math.Pow(sim.State[FourWheelModel.SX + i], 2) + Math.Pow(sim.State[FourWheelModel.SY + i], 2));
                float loaded = Mathf.Clamp01((float)sim.Telemetry.Fz[i] / 2500f);
                worst = Mathf.Max(worst, loaded * Mathf.InverseLerp(0.07f, 0.20f, (float)slip));   // grip peaks near 0.1
            }
            Squeal = worst * Mathf.InverseLerp(2f, 8f, Speed);
        }

        public void Fill(float[] data, int channels)
        {
            float dt = 1f / SampleRate, follow = 1f - Mathf.Exp(-dt / 0.03f),   // 30 ms: no clicks
                rev = 1f - Mathf.Exp(-dt / 0.08f);                              // the engine has inertia
            for (int n = 0; n < data.Length; n += channels)
            {
                rpm += (Rpm - rpm) * rev;
                load += (Load - load) * follow;
                squeal += (Squeal - squeal) * follow;
                speed += (Speed - speed) * follow;
                volume += (Volume - volume) * follow;

                crank += rpm / 60.0 * dt;
                if (crank >= 2.0) crank -= 2.0;                 // half orders repeat every two turns
                float engine = 0f;
                for (int k = 0; k < Orders.Length; k++)
                {
                    float bright = k < 8 ? 1f : 0.25f + 0.75f * load;
                    engine += Orders[k] * bright * (float)Math.Sin(Math.PI * (k + 1) * crank + k * k * 0.7);
                }
                engine = (float)Math.Tanh(engine * (0.5f + 0.9f * load)) * (0.22f + 0.33f * load + 0.10f * rpm / 7000f);

                float noise = (float)(random.NextDouble() * 2.0 - 1.0);
                wind += (noise - wind) * 0.06f;
                float air = wind * Mathf.Min(1f, speed * speed / 3600f) * 1.2f * WindLevel;

                hiss += (noise - hiss) * 0.25f;
                chirp += (720.0 + 140.0 * squeal + 500.0 * hiss) * dt;   // a rough, wavering tone
                if (chirp >= 1.0) chirp -= 1.0;
                float tires = squeal * (0.16f * (float)Math.Sin(2.0 * Math.PI * chirp) + 0.10f * hiss);

                float sample = (float)Math.Tanh(engine * EngineLevel + air + tires * TireLevel) * volume;
                for (int c = 0; c < channels; c++) data[n + c] += sample;
            }
        }
    }
}
