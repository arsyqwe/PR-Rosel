using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Rosel.VehicleDynamics.DriveDemo
{
    /// <summary>
    /// Keyboard and gamepad driver. W/S or arrows: throttle and brake, A/D: steer, Space: full brake,
    /// M: automatic or manual, E/Q: gear up or down, R: reverse on or off (standing still),
    /// Backspace: back to the start.
    /// Gamepad: left stick, triggers, right/left shoulder for the gears.
    /// </summary>
    [RequireComponent(typeof(VehicleBridge))]
    public sealed class DriverInput : MonoBehaviour
    {
        const float SteerRate = 3f, ReturnRate = 5f, PedalRate = 5f;   // full strokes per second, keys only

        VehicleBridge bridge;
        float steer, throttle, brake;

        void Awake() => bridge = GetComponent<VehicleBridge>();

        void Update()
        {
            VehicleSimulation sim = bridge.Simulation;
            if (sim == null) return;
            Keyboard k = Keyboard.current;
            if (Pressed(k, Key.Backspace))
            {
                steer = throttle = brake = 0f;
                bridge.ResetCar();
                return;
            }
            Gamepad pad = Gamepad.current;

            float keySteer = Axis(k, Key.D, Key.RightArrow) - Axis(k, Key.A, Key.LeftArrow);
            steer = Mathf.MoveTowards(steer, keySteer, (keySteer == 0f ? ReturnRate : SteerRate) * Time.deltaTime);
            throttle = Mathf.MoveTowards(throttle, Axis(k, Key.W, Key.UpArrow), PedalRate * Time.deltaTime);
            brake = Mathf.MoveTowards(brake, Axis(k, Key.S, Key.DownArrow), PedalRate * Time.deltaTime);

            float s = steer, gas = throttle, stop = brake;
            if (pad != null)
            {
                float stick = pad.leftStick.x.ReadValue();
                if (Mathf.Abs(stick) > Mathf.Abs(s)) s = stick;
                gas = Mathf.Max(gas, pad.rightTrigger.ReadValue());
                stop = Mathf.Max(stop, pad.leftTrigger.ReadValue());
            }
            if (k != null && k.spaceKey.isPressed) stop = 1f;

            double speed = sim.State[FourWheelModel.VX];
            bridge.Steer = -s * MaxSteer(sim.Model.P, speed);
            bridge.Throttle = gas;
            bridge.Brake = stop;

            FourWheelModel m = sim.Model;
            if (Pressed(k, Key.M)) m.SelectGear(m.FixedGear == null ? Math.Max(1, m.Gear) : (int?)null, speed);
            if (Pressed(k, Key.R) && Math.Abs(speed) < 1.0) m.SelectGear(m.Gear < 0 ? (int?)null : -1, speed);
            bool up = Pressed(k, Key.E) || (pad != null && pad.rightShoulder.wasPressedThisFrame);
            bool down = Pressed(k, Key.Q) || (pad != null && pad.leftShoulder.wasPressedThisFrame);
            if (m.FixedGear != null && m.Gear > 0 && up != down)
                m.SelectGear(Math.Max(1, Math.Min(m.P.gear_ratios.Length, m.Gear + (up ? 1 : -1))), speed);
        }

        /// <summary>Largest road-wheel angle (rad) a key press asks for. Full lock when parking; at speed
        /// about what a 1 g corner needs plus the slip angle, because a key cannot be pressed halfway.</summary>
        public static double MaxSteer(VehicleParams p, double speed)
        {
            double corner = p.wheelbase * VehicleParams.G / Math.Max(speed * speed, 1.0);
            return Math.Min(p.max_steer_deg * Math.PI / 180.0, corner + 0.10);
        }

        static float Axis(Keyboard k, Key a, Key b) => k != null && (k[a].isPressed || k[b].isPressed) ? 1f : 0f;
        static bool Pressed(Keyboard k, Key key) => k != null && k[key].wasPressedThisFrame;
    }
}
