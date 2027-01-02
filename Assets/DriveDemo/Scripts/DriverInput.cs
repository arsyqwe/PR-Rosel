using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Rosel.VehicleDynamics.DriveDemo
{
    /// <summary>
    /// Keyboard and gamepad driver. W/S or arrows: throttle and brake, A/D: steer, Space: full brake,
    /// M: automatic or manual, E/Q: gear up or down, R: reverse on or off (standing still),
    /// Backspace: back to the start, C: the same with cold oil and tires, 1: ESP on, sport or off, 2/3: TCS, ABS on or off,
    /// T: air 10 degrees warmer, from 40 back to -10 degC.
    /// Gamepad: left stick, triggers, right/left shoulder for the gears.
    /// </summary>
    [RequireComponent(typeof(VehicleBridge))]
    public sealed class DriverInput : MonoBehaviour
    {
        const float BrakeRate = 5f;   // full strokes per second, keys only

        [Tooltip("Keys: how fast the wheel turns in (full strokes per second)")]
        [SerializeField, Range(1f, 20f)] float steerRate = 5f;
        [Tooltip("Keys: how fast it comes back to straight, also when changing direction")]
        [SerializeField, Range(1f, 20f)] float returnRate = 10f;

        [Tooltip("Keys: how fast the throttle opens while the key is held (full strokes per second); short presses hold it part open")]
        [SerializeField, Range(0.5f, 5f)] float throttleRate = 1f;
        [Tooltip("Keys: seconds in which it closes to about a third; faster from wide open than from a little, so that the rhythm of short presses sets how far it is open")]
        [SerializeField, Range(0.05f, 1f)] float liftTime = 0.2f;

        VehicleBridge bridge;
        float steer, throttle, brake;

        void Awake() => bridge = GetComponent<VehicleBridge>();

        void Update()
        {
            VehicleSimulation sim = bridge.Simulation;
            if (sim == null || Time.timeScale == 0f) return;             // the menu is open
            Keyboard k = Keyboard.current;
            if (Pressed(k, Key.Backspace) || Pressed(k, Key.C))
            {
                steer = throttle = brake = 0f;
                bridge.ResetCar(Pressed(k, Key.C));
                return;
            }
            if (Pressed(k, Key.T)) bridge.AirTemperature = NextAirTemperature(bridge.AirTemperature);
            Gamepad pad = Gamepad.current;

            float keySteer = Axis(k, Key.D, Key.RightArrow) - Axis(k, Key.A, Key.LeftArrow);
            bool turningBack = steer * keySteer < 0f || keySteer == 0f;
            steer = Mathf.MoveTowards(steer, turningBack ? 0f : keySteer, (turningBack ? returnRate : steerRate) * Time.deltaTime);
            float keyGas = Axis(k, Key.W, Key.UpArrow);
            throttle = Mathf.MoveTowards(throttle, keyGas, (keyGas > 0f ? throttleRate : Mathf.Max(0.5f, throttle / liftTime)) * Time.deltaTime);
            brake = Mathf.MoveTowards(brake, Axis(k, Key.S, Key.DownArrow), BrakeRate * Time.deltaTime);

            double speed = sim.State[FourWheelModel.VX];
            float s = steer, gas = throttle, stop = brake * LastMetres(speed);
            if (pad != null)
            {
                float stick = pad.leftStick.x.ReadValue();
                if (Mathf.Abs(stick) > Mathf.Abs(s)) s = stick;
                gas = Mathf.Max(gas, pad.rightTrigger.ReadValue());
                stop = Mathf.Max(stop, pad.leftTrigger.ReadValue());
            }
            if (k != null && k.spaceKey.isPressed) stop = 1f;

            bridge.Steer = -s * MaxSteer(sim.Model.P, speed);
            bridge.Throttle = gas;
            bridge.Brake = stop;

            if (sim.Aids != null)
            {
                if (Pressed(k, Key.Digit1)) NextEspMode(sim.Aids);
                if (Pressed(k, Key.Digit2)) sim.Aids.Tcs = !sim.Aids.Tcs;
                if (Pressed(k, Key.Digit3)) sim.Aids.Abs = !sim.Aids.Abs;
            }

            FourWheelModel m = sim.Model;
            if (Pressed(k, Key.M)) m.SelectGear(m.FixedGear == null ? Math.Max(1, m.Gear) : (int?)null);
            if (Pressed(k, Key.R) && Math.Abs(speed) < 1.0) m.SelectGear(m.FixedGear < 0 ? (int?)null : -1);
            bool up = Pressed(k, Key.E) || (pad != null && pad.rightShoulder.wasPressedThisFrame);
            bool down = Pressed(k, Key.Q) || (pad != null && pad.leftShoulder.wasPressedThisFrame);
            if (m.FixedGear > 0 && up != down)
                m.SelectGear(Math.Max(1, Math.Min(m.P.gear_ratios.Length, m.FixedGear.Value + (up ? 1 : -1))));
        }

        /// <summary>Largest road-wheel angle (rad) a key press asks for. Full lock when parking; at speed
        /// about what a 1 g corner needs plus the slip angle, because a key cannot be pressed halfway.</summary>
        public static double MaxSteer(VehicleParams p, double speed)
        {
            double corner = p.wheelbase * VehicleParams.G / Math.Max(speed * speed, 1.0);
            return Math.Min(p.max_steer_deg * Math.PI / 180.0, corner + 0.10);
        }

        /// <summary>Share of the brake a key gives. Drivers ease the pedal just before the car stands, which a key cannot do;
        /// at full brake the car would rock on its tires. Space and the gamepad are not eased.</summary>
        public static float LastMetres(double speed) => Mathf.Lerp(0.25f, 1f, (float)Math.Abs(speed) / 3f);

        /// <summary>On, sport, off, on. Sport also gives the traction control more room.</summary>
        public static void NextEspMode(DriverAids a)
        {
            if (!a.Esp) { a.Esp = true; a.Sport = false; }
            else if (!a.Sport) a.Sport = true;
            else a.Esp = false;   // the traction control keeps its sport setting
        }

        public static double NextAirTemperature(double now) => now >= 40.0 ? -10.0 : Math.Floor(now / 10.0 + 1.0) * 10.0;

        static float Axis(Keyboard k, Key a, Key b) => k != null && (k[a].isPressed || k[b].isPressed) ? 1f : 0f;
        static bool Pressed(Keyboard k, Key key) => k != null && k[key].wasPressedThisFrame;
    }
}
