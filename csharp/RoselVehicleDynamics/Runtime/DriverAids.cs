using System;

namespace Rosel.VehicleDynamics
{
    /// <summary>ABS, traction control and stability control: port of car_twin/controls.py.</summary>
    public sealed class DriverAids
    {
        const double PeakShare = 0.8, MaxSlip = 0.15, Kp = 4.0, Ki = 25.0, MinSpeed = 1.5;
        const double YawDeadband = 0.06, YawGain = 12.0, BetaLimit = 0.07, BetaGain = 40.0;
        const double SportSlip = 2.8, SportYaw = 3.0;   // room given in sport mode, relative to normal
        const double TauBrake = 0.015, TauEngine = 0.03;
        const double G = VehicleParams.G;

        public bool Abs = true, Tcs = true, Esp = true;
        /// <summary>Like AMG's ESP Sport Handling: ESP and TCS allow some wheelspin and a slide.</summary>
        public bool Sport;
        public bool AbsActive { get; private set; }
        public bool TcsActive { get; private set; }
        public bool EspActive { get; private set; }

        /// <summary>Results of the last step: what actually reaches the car.</summary>
        public double Throttle { get; private set; }
        public readonly double[] Brake = new double[4];

        readonly FourWheelModel m;
        readonly double understeer, grip;
        readonly double[] brakeLimit = { 1, 1, 1, 1 }, wheelSpeed = new double[4], demand = new double[4];
        readonly double[] slipLimit = new double[4];
        double throttleLimit = 1.0, yawRef;

        public DriverAids(FourWheelModel model)
        {
            m = model;
            VehicleParams p = m.P;
            for (int i = 0; i < 4; i++)
                slipLimit[i] = Math.Min(PeakShare * m.Tires[i].PeakSlip(), MaxSlip * m.Tires[i].slip_stiffness_x);
            double cf = 2 * p.tire_front.CorneringStiffness(m.StaticLoad[0]);
            double cr = 2 * p.tire_rear.CorneringStiffness(m.StaticLoad[2]);
            understeer = Math.Max(0.0, p.mass / p.wheelbase * (p.b / cf - p.a / cr));
            grip = Math.Min(p.tire_front.Mu(m.StaticLoad[0]), p.tire_rear.Mu(m.StaticLoad[2]));
        }

        public void Reset()
        {
            for (int i = 0; i < 4; i++) { brakeLimit[i] = 1.0; Brake[i] = 0.0; }
            throttleLimit = 1.0;
            Throttle = yawRef = 0.0;
            AbsActive = TcsActive = EspActive = false;
        }

        static double Clamp(double x, double lo, double hi) => Math.Max(lo, Math.Min(hi, x));

        static double Dead(double x, double d)
        {
            double y = Math.Max(0.0, Math.Abs(x) - d);
            return x < 0 ? -y : y;
        }

        double SlipTarget(int i, double sy, double room = 1.0) =>
            Math.Max(0.04, Math.Sqrt(Math.Max(0.0, room * slipLimit[i] * (room * slipLimit[i]) - sy * sy)) / m.Tires[i].slip_stiffness_x);

        double YawMoment(double[] s, double steer, double dt)
        {
            VehicleParams p = m.P;
            double v = Math.Max(s[FourWheelModel.VX], 0.1), r = s[FourWheelModel.R];
            double max = 0.9 * grip * m.RoadGrip(s) * G / v;
            double wanted = Clamp(v * steer / (p.wheelbase + understeer * v * v), -max, max);
            yawRef += (wanted - yawRef) * Math.Min(1.0, dt / 0.08);
            if (v < 5.0) return 0.0;
            double betaRear = Math.Atan2(s[FourWheelModel.VY] - p.b * r, v);
            double room = Sport ? SportYaw : 1.0;
            return p.yaw_inertia * (-YawGain * Dead(r - yawRef, room * YawDeadband) + BetaGain * Dead(betaRear, room * BetaLimit));
        }

        /// <summary>dt = time since the previous call (0 on the first one).</summary>
        public void Step(double[] s, double steer, double throttle, double brake, double dt)
        {
            const int VX = FourWheelModel.VX, VY = FourWheelModel.VY, R = FourWheelModel.R,
                W = FourWheelModel.W, SY = FourWheelModel.SY;
            VehicleParams p = m.P;
            throttle = Clamp(throttle, 0, 1);
            brake = Clamp(brake, 0, 1);
            for (int i = 0; i < 4; i++)
            {
                wheelSpeed[i] = s[W + i] * m.Tires[i].radius;
                demand[i] = brake;
            }

            EspActive = false;
            if (Esp)
            {
                double mz = YawMoment(s, steer, dt), scale = p.mass * G * p.wheelbase / 2;
                if (Math.Abs(mz) > 0.02 * scale)
                {
                    EspActive = true;
                    bool tooMuchYaw = mz * s[R] < 0, left = mz > 0;
                    int i = tooMuchYaw ? (left ? 0 : 1) : (left ? 2 : 3);
                    demand[i] += Math.Abs(mz) / Math.Abs(m.WheelY[i]) * m.Tires[i].radius / m.BrakeTorque[i / 2];
                    throttle *= Math.Max(0.0, 1.0 - 3.0 * Math.Abs(mz) / scale);
                }
            }

            AbsActive = false;
            for (int i = 0; i < 4; i++)
            {
                double want = Math.Min(1.0, demand[i]);
                if (Abs && s[VX] > MinSpeed)
                {
                    double c = i < 2 ? Math.Cos(steer) : 1.0, sn = i < 2 ? Math.Sin(steer) : 0.0;
                    double hub = (s[VX] - m.WheelY[i] * s[R]) * c + (s[VY] + m.WheelX[i] * s[R]) * sn;
                    double error = SlipTarget(i, s[SY + i]) - (hub - wheelSpeed[i]) / Math.Max(Math.Abs(hub), 1.0);
                    brakeLimit[i] = Math.Max(0.0, Math.Min(want + 0.05, brakeLimit[i] + Ki * error * dt));
                    double allowed = Math.Max(0.0, brakeLimit[i] + Kp * error);
                    if (allowed < want) { want = allowed; AbsActive = true; }
                }
                Brake[i] += (want - Brake[i]) * Math.Min(1.0, dt / TauBrake);
            }

            TcsActive = false;
            if (Tcs)
            {
                double way = m.Gear < 0 ? -1.0 : 1.0;
                int i = way * wheelSpeed[2] > way * wheelSpeed[3] ? 2 : 3;
                double hub = s[VX] - m.WheelY[i] * s[R];
                double error = SlipTarget(i, s[SY + i], Sport ? SportSlip : 1.0) - way * (wheelSpeed[i] - hub) / Math.Max(Math.Abs(wheelSpeed[i]), 3.0);
                throttleLimit = Math.Max(0.0, Math.Min(throttle + 0.05, throttleLimit + Ki * 0.4 * error * dt));
                double allowed = Math.Max(0.0, throttleLimit + Kp * error);
                if (allowed < throttle) { throttle = allowed; TcsActive = true; }
            }
            Throttle += (throttle - Throttle) * Math.Min(1.0, dt / TauEngine);
        }
    }
}
