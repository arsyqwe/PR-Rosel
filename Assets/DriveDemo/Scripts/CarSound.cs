using UnityEngine;

namespace Rosel.VehicleDynamics.DriveDemo
{
    /// <summary>Plays what CarSynth makes from the model's signals: engine, turbochargers, tires and wind.
    /// A V8 with two turbochargers, not the recorded sound of the real car.</summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class CarSound : MonoBehaviour
    {
        [SerializeField] VehicleBridge car;
        [SerializeField, Range(0f, 1f)] float volume = 0.6f;
        [SerializeField, Range(0f, 1f)] float engine = 1f, turbo = 1f, tires = 1f, wind = 0.12f;

        readonly CarSynth synth = new CarSynth();
        volatile bool ready;

        /// <summary>0 to 1, set by the menu.</summary>
        public float Volume { get => volume; set => volume = Mathf.Clamp01(value); }
        /// <summary>Heard from the driver's seat, not from behind the car.</summary>
        public bool Inside { get; set; }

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
            if (car != null && car.Simulation != null) synth.Listen(car.Simulation, car.Throttle, Time.deltaTime);
            synth.EngineLevel = engine;
            synth.TurboLevel = turbo;
            synth.Inside = Inside ? 1f : 0f;
            synth.TireLevel = tires;
            synth.WindLevel = wind;
            synth.Volume = Time.timeScale > 0f ? volume : 0f;
        }

        void OnAudioFilterRead(float[] data, int channels)
        {
            if (ready) synth.Fill(data, channels);
        }
    }
}
