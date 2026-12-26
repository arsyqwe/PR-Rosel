using System.Text;
using TMPro;
using UnityEngine;

namespace Rosel.VehicleDynamics.DriveDemo
{
    /// <summary>Text dashboard: speed, gear, g-forces and tires. Leave out any text you do not need.</summary>
    public sealed class Dashboard : MonoBehaviour
    {
        static readonly string[] WheelNames = { "Ön sol", "Ön sağ", "Arka sol", "Arka sağ" };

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
            if (speedText != null) speedText.SetText(Speed(text, car.Simulation, car.Throttle));
            if (gForceText != null) gForceText.SetText(GForce(text, car.Simulation));
            if (tireText != null) tireText.SetText(Tires(text, car.Simulation));
        }

        public static StringBuilder Speed(StringBuilder b, VehicleSimulation sim, double throttle)
        {
            int gear = sim.Telemetry.gear;
            b.Clear().AppendFormat("<size=260%><b>{0:0}</b></size> km/h   <size=180%><b>{1}</b></size> {2}",
                System.Math.Abs(sim.State[FourWheelModel.VX]) * 3.6,
                gear < 0 ? "R" : gear == 0 ? "N" : gear.ToString(), sim.Model.FixedGear == null ? "otomatik" : "manuel");
            if (sim.Model.P.turbo_lag > 0.0)
                b.AppendFormat("<size=82%><pos=76%>Turbo %{0:0}</size>", 100.0 * sim.State[FourWheelModel.BOOST]);
            b.AppendFormat("\n{0:0} devir/dk", Mathf.Round(CarSynth.EngineRpm(sim, throttle) / 50f) * 50f);
            b.AppendFormat("<size=82%><pos=40%>Yağ {0:0}°C<pos=68%>[T] Hava {1:0}°C</size>",
                sim.State[FourWheelModel.T_OIL], sim.Model.Env.T_air);
            DriverAids a = sim.Aids;
            if (a != null)
            {
                Aid(b, "\n<size=82%>[1] ESP ", a.Esp, a.EspActive, a.Sport);
                Aid(b, "<pos=34%>[2] TCS ", a.Tcs, a.TcsActive, a.Sport);
                Aid(b, "<pos=68%>[3] ABS ", a.Abs, a.AbsActive, false);
            }
            return b;
        }

        /// <summary>Green: on. Yellow: working right now. Blue: sport mode. Red: switched off.</summary>
        static void Aid(StringBuilder b, string name, bool on, bool working, bool sport) =>
            b.Append(name).Append(!on ? "<color=#FF6050>kapalı</color>" : working ? "<color=#FFD040>devrede</color>" : sport ? "<color=#60C0FF>sport</color>" : "<color=#70E080>açık</color>");

        public static StringBuilder GForce(StringBuilder b, VehicleSimulation sim)
        {
            double side = sim.Telemetry.ay / VehicleParams.G, along = sim.Telemetry.ax / VehicleParams.G;
            return b.Clear().AppendFormat("Yanal<pos=42%>{0:0.0} g {1}\n{2}<pos=42%>{3:0.0} g", System.Math.Abs(side),
                side > 0.05 ? "sol" : side < -0.05 ? "sağ" : "", along < -0.05 ? "Fren" : "Hızlanma", System.Math.Abs(along));
        }

        public static StringBuilder Tires(StringBuilder b, VehicleSimulation sim)
        {
            b.Clear().Append("<color=#A8B4C0>Lastik<pos=24%>Yüzey<pos=40%>İç<pos=53%>Basınç<pos=71%>Tutuş<pos=86%>Fren</color>");
            for (int i = 0; i < 4; i++)
            {
                TireParams t = sim.Model.Tires[i];
                double T = sim.State[FourWheelModel.T_SURF + i], body = sim.State[FourWheelModel.T_TIRE + i];
                b.AppendFormat("\n{0}<pos=24%>{1:0}°C<pos=40%>{5:0}°C<pos=53%>{2:0.0} bar<pos=71%>%{3:0}<pos=86%>{4:0}°C", WheelNames[i], T,
                    t.Pressure(body) / 100.0, 100.0 * t.ThermalGrip(T, body) * sim.Telemetry.groundGrip[i], sim.State[FourWheelModel.T_DISC + i], body);
            }
            return b;
        }
    }
}
