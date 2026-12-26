using System;

namespace Rosel.VehicleDynamics
{
    /// <summary>One car. Field names match the JSON files in cars/ and params.py, where every
    /// value is explained. SI units; NaN marks a required value that was not provided.</summary>
    [Serializable]
    public sealed class VehicleParams
    {
        public const double G = 9.81;

        public string name = "";
        public double mass = double.NaN, wheelbase = double.NaN, weight_front = double.NaN, cg_height = double.NaN;
        public double yaw_inertia = double.NaN, track_front = double.NaN, track_rear = double.NaN;
        public double roll_stiff_front = double.NaN;

        public double rho_air = double.NaN, CdA = double.NaN, ClA = double.NaN;
        public double aero_balance_front = double.NaN, crr = double.NaN;
        public double CyA, aero_side_x;

        public double[] torque_curve_rpm, torque_curve_nm, gear_ratios;
        public double redline_rpm = double.NaN, final_drive = double.NaN, drivetrain_eff = double.NaN;
        public double launch_rpm, reverse_ratio = 3.0, engine_inertia, engine_drag_nm, shift_time, diff_lock;
        public double diff_lock_coast = -1.0;     // when the engine brakes the car; -1 = like diff_lock
        public double diff_slip_speed = 3.0;      // rad/s between the wheels that calls up most of the lock

        public double max_brake_force = double.NaN, brake_bias_front = double.NaN, max_steer_deg = double.NaN;

        public TireParams tire_front, tire_rear;

        public double overhang_front, overhang_rear, body_width;   // m, for guard rails; width 0 = touches nothing
        public double roll_inertia = double.NaN, pitch_inertia = double.NaN;
        public double spring_front = double.NaN, spring_rear = double.NaN;
        public double damper_front = double.NaN, damper_rear = double.NaN, roll_stiffness = double.NaN;
        public double unsprung_front = double.NaN, unsprung_rear = double.NaN, bump_travel = 0.08;

        public double roll_centre_front, roll_centre_rear, anti_dive, anti_lift, anti_squat;
        public double camber_front, camber_rear, camber_gain_front, camber_gain_rear;
        public double toe_front, toe_rear, bump_steer_front, bump_steer_rear;
        public double ackermann, mechanical_trail, steering_ratio = 15.0;

        public double wheel_inertia = double.NaN;

        public double T_air = 20.0;
        public double disc_capacity_front, disc_capacity_rear, disc_area_front, disc_area_rear;   // J/K and m^2 per disc
        public double fade_temp = 400.0, fade_rate = 0.0013;
        public double kickdown_delay;                 // s before each downshift of the automatic
        public double downshift_step = 9;             // most gears it changes down at once
        public double turbo_lag, na_torque_nm;        // s at 2000 rpm (0 = no turbo), Nm before the turbos help
        public double oil_heat_fraction = 0.10, oil_friction_share, oil_heat_capacity = 40000.0;
        public double oil_cool_base = 40.0, oil_cool_speed = 4.4, oil_limit = 130.0;
        public double oil_thermostat = 85.0, oil_thermostat_range = 20.0, oil_leak = 0.05;
        public double idle_rpm = 700.0, cruise_rpm;   // cruise_rpm 0 = always sporty

        /// <summary>Distance CG to front axle (m).</summary>
        public double a => wheelbase * (1.0 - weight_front);
        /// <summary>Distance CG to rear axle (m).</summary>
        public double b => wheelbase * weight_front;

        /// <summary>Read a car file. Keys starting with "_" are comments; unknown keys are errors.</summary>
        public static VehicleParams FromJson(string json)
        {
            var p = new VehicleParams();
            CarJson.Fill(p, json);
            foreach (var f in typeof(VehicleParams).GetFields())
            {
                object v = f.IsStatic ? 0.0 : f.GetValue(p);
                if (v == null || (v is double d && double.IsNaN(d)))
                    throw new FormatException($"{p.name}: car file is missing '{f.Name}'");
            }
            if (!(p.tire_front.vertical_stiffness > 0) || !(p.tire_rear.vertical_stiffness > 0))
                throw new FormatException($"{p.name}: car file is missing 'vertical_stiffness' of a tire");
            return p;
        }
    }
}
