using System.Text;
using TMPro;
using UnityEngine;

namespace Rosel.VehicleDynamics.DriveDemo
{
    /// <summary>Text dashboard: speed, gear, g-forces and tires. Leave out any text you do not need.</summary>
    public sealed class Dashboard : MonoBehaviour
    {
        static readonly string[] WheelNames = { "FL", "FR", "RL", "RR" };

        [SerializeField] VehicleBridge car;
        [SerializeField] TMP_Text speedText, gForceText, tireText;
        [Tooltip("Seconds between updates")]
        [SerializeField] float interval = 0.1f;

        readonly StringBuilder text = new StringBuilder(256);
        float nextUpdate;

        void Update()
        {
            if (car == null || car.Simulation == null || Time.unscaledTime < nextUpdate) return;
            nextUpdate = Time.unscaledTime + interval;
            if (speedText != null) speedText.SetText(Speed(text, car.Simulation));
            if (gForceText != null) gForceText.SetText(GForce(text, car.Simulation));
            if (tireText != null) tireText.SetText(Tires(text, car.Simulation));
        }

        public static StringBuilder Speed(StringBuilder b, VehicleSimulation sim)
        {
            Telemetry o = sim.Telemetry;
            string gear = o.gear < 0 ? "R" : o.gear == 0 ? "N" : o.gear.ToString();
            b.Clear().AppendFormat("HIZ: {0:0} km/h | VİTES: {1}{2}\n", System.Math.Abs(sim.State[FourWheelModel.VX]) * 3.6,
                gear, sim.Model.FixedGear == null ? " (oto)" : "");
            b.AppendFormat("DEVİR: {0:0} RPM", o.rpm);
            if (sim.Aids != null)
                b.Append(sim.Aids.AbsActive ? "  ABS" : "").Append(sim.Aids.TcsActive ? "  TCS" : "")
                    .Append(sim.Aids.EspActive ? "  ESP" : "");
            return b;
        }

        public static StringBuilder GForce(StringBuilder b, VehicleSimulation sim) =>
            b.Clear().AppendFormat("Yanal G: {0:0.00} (sol +)\nİleri/Fren G: {1:0.00}",
                sim.Telemetry.ay / VehicleParams.G, sim.Telemetry.ax / VehicleParams.G);

        public static StringBuilder Tires(StringBuilder b, VehicleSimulation sim)
        {
            b.Clear().Append("LASTİK (ısı | basınç | tutunma)");
            for (int i = 0; i < 4; i++)
            {
                TireParams t = sim.Model.Tires[i];
                double T = sim.State[FourWheelModel.T_TIRE + i];
                b.AppendFormat("{0}{1}: {2:0}°C | {3:0} kPa | {4:0.00}x", i % 2 == 0 ? "\n" : "   ",
                    WheelNames[i], T, t.Pressure(T), t.ThermalGrip(T));
            }
            return b;
        }
    }
}
