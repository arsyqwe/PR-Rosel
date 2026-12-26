using System;

namespace Rosel.VehicleDynamics
{
    /// <summary>Tire data and equations. Field names match the car JSON files and tire.py.</summary>
    [Serializable]
    public sealed class TireParams
    {
        public double B, C, E;                    // Magic Formula shape
        public double mu0;                        // peak grip at nominal load Fz0
        public double mu_load_sens;               // change in grip per unit relative load change
        public double Fz0;                        // N
        public double radius;                     // m, loaded
        public double vertical_stiffness;         // N/m
        public double trail;                      // m, pneumatic trail at zero slip
        public double camber_thrust;              // lateral slip equivalent to 1 rad of lean
        public double camber_loss;                // grip lost per rad^2 of lean
        public double mu_x_scale = 1.0;           // braking/driving grip relative to cornering
        public double slip_stiffness_x = 1.0;     // weight of braking/driving slip against cornering slip
        public double relax_length = 0.3;         // m, lengthwise
        public double relax_length_y = 0.3;       // m, cornering
        public double T_opt = 80.0;               // degC
        public double grip_loss_temp;             // fraction lost 50 K away from T_opt
        public double p_cold = 240.0;             // kPa gauge at 20 degC
        public double p_opt = 300.0;              // kPa gauge, hot
        public double grip_loss_press;            // fraction lost 50 kPa away from p_opt
        public double heat_capacity = 14400.0;    // J/K, tire body
        public double surface_capacity = 780.0;   // J/K
        public double surface_to_body = 113.0;    // W/K
        public double slip_heat_fraction = 0.61;
        public double cool_base = 14.4;           // W/K, surface to air and road
        public double cool_speed = 1.44;          // W/K per m/s
        public double roll_temp;                  // 1/K, rolling resistance gained below 45 degC

        const double AtmosphereKPa = 101.325;

        public double Mu(double Fz) => Math.Max(mu0 * (1.0 + mu_load_sens * (Fz - Fz0) / Fz0), 0.1);

        public double CorneringStiffness(double Fz) => B * C * Mu(Fz) * Fz;

        public double PneumaticTrail(double slip) => trail / Math.Sqrt(1.0 + (B * slip) * (B * slip));

        /// <summary>Hot gauge pressure (kPa): ideal gas at constant volume, absolute units.</summary>
        public double Pressure(double T) => (p_cold + AtmosphereKPa) * (T + 273.15) / 293.15 - AtmosphereKPa;

        /// <summary>Rolling resistance relative to the warm tire, measured from 24 to 45 degC.</summary>
        public double RollingFactor(double T) => Math.Exp(roll_temp * (45.0 - Math.Min(Math.Max(T, 24.0), 45.0)));

        /// <summary>Total slip (cornering scale) with the most force; infinite if the curve never drops.</summary>
        public double PeakSlip()
        {
            if (C <= 1.0) return double.PositiveInfinity;
            double top = Math.Tan(Math.PI / (2.0 * C)), lo = 0.0, hi = 1e3;
            for (int i = 0; i < 60; i++)
            {
                double x = 0.5 * (lo + hi);
                if (x - E * (x - Math.Atan(x)) < top) lo = x; else hi = x;
            }
            return hi / B;
        }

        /// <summary>Grip multiplier (0.5..1): the surface temperature sets the rubber, the body temperature the pressure.</summary>
        public double ThermalGrip(double surface, double body)
        {
            // The measured force curve already holds the heat of its own slide, so the loss stops growing 50 K above (judgement)
            double a = Math.Min(surface - T_opt, 50.0) / 50.0, b = (Pressure(body) - p_opt) / 50.0;
            double gT = 1.0 - grip_loss_temp * a * a, gP = 1.0 - grip_loss_press * b * b;
            return Math.Max(0.5, Math.Max(0.0, gT) * Math.Max(0.0, gP));
        }

        /// <summary>Pacejka Magic Formula: force (N) at one slip value.</summary>
        public double MagicFormula(double slip, double Fz)
        {
            if (Fz <= 0.0) return 0.0;
            double Bs = B * slip;
            return Mu(Fz) * Fz * Math.Sin(C * Math.Atan(Bs - E * (Bs - Math.Atan(Bs))));
        }

        /// <summary>Combined slip: one curve at the total slip, force along the slip direction.</summary>
        public void SlipForce(double sx, double sy, double Fz, double grip, out double fx, out double fy)
        {
            sx *= slip_stiffness_x;
            double s = Math.Sqrt(sx * sx + sy * sy);
            if (Fz <= 0.0 || s < 1e-12) { fx = fy = 0.0; return; }
            double F = MagicFormula(s, Fz) * grip;
            fx = mu_x_scale * F * sx / s;
            fy = F * sy / s;
        }
    }
}
