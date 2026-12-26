using System;

namespace Rosel.VehicleDynamics
{
    /// <summary>
    /// 14-DOF vehicle model: a line-by-line port of car_twin/fourwheel.py, which explains the
    /// physics and its simplifications. Change both together and run tests/test_csharp.py.
    /// Axes: x forward, y left, z up (ISO 8855). Wheels: FL, FR, RL, RR. Rear-wheel drive.
    /// </summary>
    public sealed class FourWheelModel
    {
        // State vector layout
        public const int X = 0, Y = 1, PSI = 2, VX = 3, VY = 4, R = 5, Z = 6, PHI = 7, THETA = 8,
            DZ = 9, DPHI = 10, DTHETA = 11, W = 12, SX = 16, SY = 20, T_TIRE = 24, T_OIL = 28,
            BZ = 29, ZU = 33, DZU = 37, T_SURF = 41, BOOST = 45, T_DISC = 46, StateCount = 50;

        const double VLow = 2.5, KvLow = 3000.0, BrakeWindup = 0.02, TreadEase = 0.02, RadToRpm = 60.0 / (2.0 * Math.PI);
        const double G = VehicleParams.G;

        public readonly VehicleParams P;
        public RoadEnvironment Env;
        /// <summary>Selected gear: null = automatic, 0 = neutral, -1 = reverse, 1.. = fixed.</summary>
        public int? FixedGear { get; private set; }
        public int Gear { get; private set; }
        /// <summary>Share of the engine torque that reaches the gearbox: below 1 during a gear change.</summary>
        public double Clutch { get; private set; } = 1.0;

        public readonly double[] WheelX, WheelY, StaticLoad;
        public readonly double[] BrakeTorque;   // per wheel at full pedal: front, rear (Nm)
        public readonly TireParams[] Tires;

        readonly double[] k, c, mu, track, hRc, arb;
        readonly double mSprung;
        readonly double[] peakSlip = new double[4];
        double shiftStart = double.NaN, nextShiftOk, opening, rest, closing;
        int nextGear;

        // Scratch buffers: no allocation while driving
        readonly double[] dtravel = new double[4], fSusp = new double[4], loadTorque = new double[4],
            link = new double[4], fyAxle = new double[2];
        readonly double[] k1 = new double[StateCount], k2 = new double[StateCount], k3 = new double[StateCount],
            k4 = new double[StateCount], tmp = new double[StateCount];
        readonly Telemetry unused = new Telemetry();

        public FourWheelModel(VehicleParams p, int? gear = null, RoadEnvironment env = null)
        {
            P = p;
            Env = env ?? new RoadEnvironment { T_air = p.T_air, rho_air = p.rho_air };
            FixedGear = gear;
            Gear = gear ?? 1;
            WheelX = new[] { p.a, p.a, -p.b, -p.b };
            double tf = p.track_front / 2, tr = p.track_rear / 2;
            WheelY = new[] { tf, -tf, tr, -tr };
            Tires = new[] { p.tire_front, p.tire_front, p.tire_rear, p.tire_rear };
            for (int i = 0; i < 4; i++) peakSlip[i] = Tires[i].PeakSlip();
            double ff = p.mass * G * p.b / p.wheelbase / 2, fr = p.mass * G * p.a / p.wheelbase / 2;
            StaticLoad = new[] { ff, ff, fr, fr };
            k = new[] { p.spring_front, p.spring_front, p.spring_rear, p.spring_rear };
            c = new[] { p.damper_front, p.damper_front, p.damper_rear, p.damper_rear };
            mu = new[] { p.unsprung_front, p.unsprung_front, p.unsprung_rear, p.unsprung_rear };
            mSprung = p.mass - (mu[0] + mu[1] + mu[2] + mu[3]);
            track = new[] { p.track_front, p.track_rear };
            hRc = new[] { p.roll_centre_front, p.roll_centre_rear };
            arb = new[]
            {
                p.roll_stiffness * p.roll_stiff_front - p.spring_front * p.track_front * p.track_front / 2,
                p.roll_stiffness * (1 - p.roll_stiff_front) - p.spring_rear * p.track_rear * p.track_rear / 2
            };
            if (Math.Min(arb[0], arb[1]) < 0)
                throw new ArgumentException($"{p.name}: springs alone exceed roll_stiffness * roll_stiff_front share");
            BrakeTorque = new[]
            {
                p.max_brake_force * p.brake_bias_front * p.tire_front.radius / 2,
                p.max_brake_force * (1 - p.brake_bias_front) * p.tire_rear.radius / 2
            };
        }

        /// <summary>Straight running at speed v (m/s); tires at their best temperature by default.</summary>
        public double[] InitialState(double v = 0.0, double? tireTemp = null, double oilTemp = 90.0, double boost = 1.0)
        {
            var s = new double[StateCount];
            s[VX] = v;
            for (int i = 0; i < 4; i++)
            {
                s[W + i] = v / Tires[i].radius;
                s[T_TIRE + i] = s[T_SURF + i] = tireTemp ?? Tires[i].T_opt;
            }
            s[T_OIL] = oilTemp;
            s[BOOST] = boost;   // 1 = turbos already spinning, as with launch control
            for (int i = 0; i < 4; i++) s[T_DISC + i] = Env.T_air;
            Gear = FixedGear ?? BestGear(v);
            Clutch = 1.0;
            shiftStart = double.NaN;
            nextShiftOk = 0.0;
            demand = 0.0;
            demandTime = double.NaN;
            downshiftAt = double.NaN;
            return s;
        }

        /// <summary>Move the selector while driving: null = automatic, 0 = neutral, -1 = reverse. The gear changes
        /// a moment later, when the clutch has opened.</summary>
        public void SelectGear(int? gear)
        {
            if (gear < -1 || gear > P.gear_ratios.Length) throw new ArgumentOutOfRangeException(nameof(gear));
            FixedGear = gear;
        }

        // ------------------------------------------------------------ drivetrain
        static double Clamp01(double x) => Math.Max(0.0, Math.Min(1.0, x));

        double FullTorque(double rpm)
        {
            double limiter = Clamp01(1.0 - (rpm - P.redline_rpm) / 100.0);
            double[] xs = P.torque_curve_rpm, ys = P.torque_curve_nm;
            int n = xs.Length;
            if (rpm <= xs[0]) return limiter * ys[0];
            if (rpm >= xs[n - 1]) return limiter * ys[n - 1];
            int i = 0;
            while (rpm >= xs[i + 1]) i++;
            return limiter * ((ys[i + 1] - ys[i]) / (xs[i + 1] - xs[i]) * (rpm - xs[i]) + ys[i]);
        }

        double GearForce(int gear, double v)
        {
            double ratio = P.gear_ratios[gear - 1] * P.final_drive;
            double rpm = Math.Max(v, 0.0) / P.tire_rear.radius * ratio * RadToRpm;
            return rpm <= P.redline_rpm ? FullTorque(Math.Max(rpm, P.launch_rpm)) * ratio : 0.0;
        }

        int BestGear(double v)
        {
            int best = 1;
            double force = GearForce(1, v);
            for (int g = 2; g <= P.gear_ratios.Length; g++)
            {
                double f = GearForce(g, v);
                if (f > force) { force = f; best = g; }
            }
            return best;
        }

        // Brake discs: share of the heat, cooling at rest and per m/s (W/m^2/K), radiation (W/m^2/K^4)
        const double DiscShare = 0.95, DiscH = 8.0, DiscHSpeed = 2.2, DiscRadiation = 0.3 * 5.67e-8;
        const double SoftGroundHeat = 0.25;   // share of the sliding heat that reaches the tire on soft ground (judgement)
        const double DemandFade = 4.0;   // s, how long the automatic remembers a hard driven car
        double demand, demandTime = double.NaN;
        double downshiftAt = double.NaN;   // when the downshift asked for will start

        int Highest(double perRatio, double rpm, int other)
        {
            for (int g = P.gear_ratios.Length; g >= 1; g--)
                if (perRatio * P.gear_ratios[g - 1] >= rpm) return g;
            return other;
        }

        /// <summary>From the highest gear that keeps cruise_rpm (light throttle) to the strongest one.</summary>
        int CruiseGear(double v, int best)
        {
            double perRatio = Math.Max(v, 0.0) / P.tire_rear.radius * P.final_drive * RadToRpm;
            double share = Clamp01((demand - 0.1) / 0.8);
            double wanted = P.cruise_rpm + share * (perRatio * P.gear_ratios[best - 1] - P.cruise_rpm);
            return Math.Max(Math.Min(Gear, Highest(perRatio, 0.9 * wanted, best)), Highest(perRatio, 1.1 * wanted, best));
        }

        void UpdateGearbox(double t, double[] s, double pedal)
        {
            bool first = double.IsNaN(demandTime);
            demand = Math.Max(pedal, demand * (1.0 - (first ? 0.0 : (t - demandTime) / DemandFade)));
            demandTime = t;
            if (!double.IsNaN(shiftStart))
            {
                MoveClutch(t);
                return;
            }
            if (FixedGear != null || Gear < 1)   // the driver moved the selector
            {
                int wanted = FixedGear ?? BestGear(s[VX]);
                if (wanted != Gear) ChangeGear(t, wanted);
                return;
            }
            if (t < nextShiftOk) return;
            double v = Math.Min((s[W + 2] + s[W + 3]) / 2 * P.tire_rear.radius, 1.25 * s[VX] + 2.0);
            int best = BestGear(v);
            bool stronger = GearForce(best, v) > 1.03 * GearForce(Gear, v);
            int next = stronger ? best : Gear;
            if (P.cruise_rpm > 0.0 && demand < 0.9)
            {
                next = CruiseGear(v, best);
                if (stronger && best > Gear) next = Math.Max(next, best);
            }
            if (next < Gear && !first)
            {
                if (double.IsNaN(downshiftAt)) downshiftAt = t + P.kickdown_delay;
                if (t < downshiftAt) return;
                next = Math.Max(next, Gear - (int)P.downshift_step);
            }
            downshiftAt = double.NaN;
            if (next != Gear)
            {
                if (first) Gear = next;   // a run may start in the right gear
                else ChangeGear(t, next);
            }
        }

        /// <summary>Open the clutch, change, close it again. The torque falls and rises smoothly, as a sudden step would
        /// make the wheels ring against the tires; a change loses as much push as a full break of shift_time.</summary>
        void ChangeGear(double t, int gear)
        {
            bool betweenForward = Gear > 0 && gear > 0;
            opening = betweenForward ? P.shift_time : 0.1;      // s; forward, neutral, reverse: a judgement
            rest = betweenForward ? 0.0 : 0.2;
            closing = betweenForward ? P.shift_time : 0.3;
            shiftStart = t;
            nextGear = gear;
            downshiftAt = double.NaN;
            MoveClutch(t);
        }

        void MoveClutch(double t)
        {
            double x = t - shiftStart;
            if (x < opening)
            {
                Clutch = 0.5 * (1.0 + Math.Cos(Math.PI * x / opening));
                return;
            }
            Gear = nextGear;
            x -= opening + rest;
            if (x < closing)
            {
                Clutch = 0.5 * (1.0 - Math.Cos(Math.PI * Math.Max(x, 0.0) / closing));
                return;
            }
            Clutch = 1.0;
            shiftStart = double.NaN;
            nextShiftOk = t + 0.2;
        }

        void Engine(double wAxle, double throttle, double oilTemp, double boost, out double torque, out double inertia,
            out double rpm, out double power)
        {
            torque = inertia = rpm = power = 0.0;
            if (Gear == 0) return;
            double way = Gear < 0 ? -1.0 : 1.0;
            double ratio = (Gear < 0 ? P.reverse_ratio : P.gear_ratios[Gear - 1]) * P.final_drive;
            rpm = Math.Max(way * wAxle, 0.0) * ratio * RadToRpm;
            if (Clutch <= 0.0) return;
            // First and reverse pull away on a slipping clutch; higher gears only keep the engine from stalling
            double idle = Math.Min(P.idle_rpm, P.launch_rpm);
            double hold = idle + (Gear <= 1 ? throttle * (P.launch_rpm - idle) : 0.0);
            bool clutchSlips = rpm < hold;
            rpm = Math.Max(rpm, hold);
            double derate = Math.Max(0.5, 1.0 - Math.Max(0.0, oilTemp - P.oil_limit) / 40.0);
            double full = FullTorque(rpm), T = throttle * full;
            if (P.turbo_lag > 0.0)   // the throttle acts at once, the part above na_torque_nm waits for boost
            {
                double basic = Math.Min(full, P.na_torque_nm);
                T = throttle * basic + Math.Min(throttle, boost) * (full - basic);
            }
            T *= derate;
            if (!clutchSlips) T -= (1.0 - throttle) * P.engine_drag_nm;
            T *= Clutch;
            power = Math.Max(T, 0.0) * rpm / RadToRpm;
            double eff = T >= 0 ? P.drivetrain_eff : 1.0 / P.drivetrain_eff;
            inertia = clutchSlips ? 0.0 : P.engine_inertia * ratio * ratio * Clutch;
            torque = way * T * ratio * eff;
        }

        void WheelPlace(int i, double[] s, double cp, double sp, out double x, out double y)
        {
            x = s[X] + WheelX[i] * cp - WheelY[i] * sp;
            y = s[Y] + WheelX[i] * sp + WheelY[i] * cp;
        }

        /// <summary>Grip of the ground relative to dry asphalt, mean of the four wheels.</summary>
        public double RoadGrip(double[] s)
        {
            if (Env.ground == null) return Env.road_grip;
            double cp = Math.Cos(s[PSI]), sp = Math.Sin(s[PSI]), sum = 0.0;
            for (int i = 0; i < 4; i++)
            {
                WheelPlace(i, s, cp, sp, out double px, out double py);
                sum += Env.ground(px, py).grip;
            }
            return Env.road_grip * sum / 4;
        }

        // -------------------------------------------------------------- dynamics
        /// <summary>Write d(state)/dt into d and the internal signals into o.
        /// brake holds four values 0..1 (FL, FR, RL, RR).</summary>
        public void Derivatives(double[] s, double steer, double throttle, double[] brake, double[] d, Telemetry o)
        {
            VehicleParams p = P;
            RoadEnvironment env = Env;
            double lim = p.max_steer_deg * Math.PI / 180.0;
            steer = Math.Max(-lim, Math.Min(lim, steer));
            throttle = Clamp01(throttle);
            double tanSteer = Math.Tan(steer);
            double vx = s[VX], vy = s[VY], r = s[R];

            // Air, relative to the car
            double cp = Math.Cos(s[PSI]), sp = Math.Sin(s[PSI]);
            double airX = vx - (env.wind_x * cp + env.wind_y * sp);
            double airY = vy - (-env.wind_x * sp + env.wind_y * cp);
            double density = env.Density;
            double q = 0.5 * density * Math.Sqrt(airX * airX + airY * airY);
            double fDrag = q * p.CdA * airX, fSide = -q * p.CyA * airY;
            double fDown = 0.5 * density * p.ClA * airX * airX;
            // Gravity on a sloped road plane
            (double slopeX, double slopeY) = env.Slope(s[X], s[Y]);
            double n = 1.0 / Math.Sqrt(1.0 + slopeX * slopeX + slopeY * slopeY);
            double gx = -G * n * (slopeX * cp + slopeY * sp);
            double gy = -G * n * (-slopeX * sp + slopeY * cp);
            double gz = G * n * env.load_factor;
            if (env.terrain != null)   // following a crest or dip takes v^2 * curvature of the road
            {
                double goX = vx * cp - vy * sp, goY = vx * sp + vy * cp, speed = Math.Sqrt(goX * goX + goY * goY);
                if (speed > 0.1)
                {
                    goX /= speed;
                    goY /= speed;
                    (double x, double y) ahead = env.Slope(s[X] + goX, s[Y] + goY), behind = env.Slope(s[X] - goX, s[Y] - goY);
                    double bend = 0.5 * ((ahead.x - behind.x) * goX + (ahead.y - behind.y) * goY);
                    gz += speed * speed * bend * n * n * n;
                }
            }

            // Suspension
            double[] travel = o.travel, Fz = o.Fz, camber = o.camber;
            for (int i = 0; i < 4; i++)
            {
                travel[i] = s[ZU + i] - (s[Z] + WheelY[i] * s[PHI] - WheelX[i] * s[THETA]);
                dtravel[i] = s[DZU + i] - (s[DZ] + WheelY[i] * s[DPHI] - WheelX[i] * s[DTHETA]);
                double road = 0.0;
                if (env.road_height != null)
                {
                    WheelPlace(i, s, cp, sp, out double px, out double py);
                    road = env.road_height(px, py);
                }
                Fz[i] = Math.Max(0.0, StaticLoad[i] + Tires[i].vertical_stiffness * (road - s[ZU + i]));
                double stop = 10.0 * k[i] * Math.Max(0.0, travel[i] - p.bump_travel);
                fSusp[i] = StaticLoad[i] - mu[i] * G + k[i] * travel[i] + c[i] * dtravel[i] + stop;
            }
            for (int axle = 0; axle < 2; axle++)
            {
                double f = arb[axle] * ((travel[2 * axle + 1] - travel[2 * axle]) / track[axle]) / track[axle];
                fSusp[2 * axle + 1] += f;
                fSusp[2 * axle] -= f;
            }

            // Tires
            double fxSum = 0, fySum = 0, mz = 0, mzFront = 0;
            fyAxle[0] = fyAxle[1] = 0.0;
            for (int i = 0; i < 4; i++)
            {
                TireParams t = Tires[i];
                int axle = i / 2;
                double w = s[W + i], side = i % 2 == 0 ? 1.0 : -1.0;
                double toe, slope;
                if (axle == 0)
                {
                    toe = p.toe_front + p.bump_steer_front * travel[i];
                    camber[i] = p.camber_front + p.camber_gain_front * travel[i] - side * s[PHI];
                    slope = s[SX + i] < 0 ? -p.anti_dive : 0.0;
                }
                else
                {
                    toe = p.toe_rear + p.bump_steer_rear * travel[i];
                    camber[i] = p.camber_rear + p.camber_gain_rear * travel[i] - side * s[PHI];
                    slope = s[SX + i] < 0 ? p.anti_lift : p.anti_squat;
                }
                double angle = -side * toe;
                if (axle == 0)  // Ackermann: the inner wheel runs on a smaller circle
                {
                    double ideal = Math.Atan(tanSteer / (1.0 - WheelY[i] / p.wheelbase * tanSteer));
                    angle += steer + p.ackermann * (ideal - steer);
                }
                double ca = Math.Cos(angle), sa = Math.Sin(angle);
                // Contact patch velocity
                double scrub = hRc[axle] / track[axle] * (dtravel[2 * axle] - dtravel[2 * axle + 1]);
                double ux = vx - WheelY[i] * r - p.cg_height * s[DTHETA] - slope * dtravel[i];
                double uy = vy + WheelX[i] * r + p.cg_height * s[DPHI] + scrub;
                double u = ux * ca + uy * sa, v = -ux * sa + uy * ca;
                double wR = w * t.radius;
                double slideX = wR - u, slideY = -v;
                double V = Math.Max(Math.Abs(u), Math.Abs(wR));
                d[SX + i] = (slideX - V * s[SX + i]) / t.relax_length;
                d[SY + i] = (slideY - V * s[SY + i]) / t.relax_length_y;

                double sx = s[SX + i], sy = s[SY + i];
                if (V < VLow && Fz[i] > 0.0)
                {
                    double slow = 0.5 * (1.0 + Math.Cos(Math.PI * V / VLow));
                    // A sliding tire holds no more deflection than at its peak force; without this limit a car
                    // that stops with locked wheels is thrown back
                    double stretched = sx * t.slip_stiffness_x, total = Math.Sqrt(stretched * stretched + sy * sy);
                    if (total > peakSlip[i])
                    {
                        double ease = slow * (1.0 - peakSlip[i] / total) / TreadEase;
                        d[SX + i] -= ease * sx;
                        d[SY + i] -= ease * sy;
                    }
                    double kv = KvLow * slow / t.CorneringStiffness(Fz[i]);
                    sx += kv * slideX / t.slip_stiffness_x;
                    sy += kv * slideY;
                }
                double T = s[T_TIRE + i], surface = s[T_SURF + i], lean = side * camber[i];
                double groundGrip = 1.0, groundRolling = 0.0;
                if (env.ground != null)
                {
                    WheelPlace(i, s, cp, sp, out double px, out double py);
                    (groundGrip, groundRolling) = env.ground(px, py);
                }
                o.groundGrip[i] = groundGrip;
                double grip = t.ThermalGrip(surface, T) * env.road_grip * groundGrip * Math.Max(0.5, 1.0 - t.camber_loss * lean * lean);
                t.SlipForce(sx, sy + t.camber_thrust * lean, Fz[i], grip, out double fx, out double fy);

                double bx = fx * ca - fy * sa, by = fx * sa + fy * ca;
                fxSum += bx;
                fySum += by;
                fyAxle[axle] += by;
                link[i] = slope * bx;
                double mzTire = -t.PneumaticTrail(Math.Sqrt(sx * sx + sy * sy)) * Math.Tanh(2.0 * u) * fy;
                mz += WheelX[i] * by - WheelY[i] * bx + mzTire;
                if (axle == 0) mzFront += mzTire - p.mechanical_trail * fy;

                double mTire = p.crr * t.RollingFactor(T) * Fz[i] * t.radius * Math.Tanh(wR / 0.1);
                double mRoll = mTire + groundRolling * Fz[i] * t.radius * Math.Tanh(wR / 0.1);   // the ground takes up this part
                double z = s[BZ + i] / BrakeWindup;
                double dz = (w - Math.Abs(w) * z) * Math.Min(1.0, 10.0 / Math.Max(Math.Abs(w), 1e-9));
                d[BZ + i] = dz;
                double disc = s[T_DISC + i];
                double fade = 1.0 - Math.Min(0.5, p.fade_rate * Math.Max(0.0, disc - p.fade_temp));
                double tb = Clamp01(brake[i]) * BrakeTorque[axle] * fade;
                double mBrake = tb * z + Math.Sqrt(tb / BrakeWindup * p.wheel_inertia) * dz;
                loadTorque[i] = fx * t.radius + mRoll + mBrake;

                double capacity = axle == 0 ? p.disc_capacity_front : p.disc_capacity_rear;
                double area = axle == 0 ? p.disc_area_front : p.disc_area_rear;
                if (capacity > 0.0)
                {
                    double hot = (disc + 273.15) * (disc + 273.15), cold = (env.T_air + 273.15) * (env.T_air + 273.15);
                    double lost = area * ((DiscH + DiscHSpeed * Math.Abs(vx)) * (disc - env.T_air) + DiscRadiation * (hot * hot - cold * cold));
                    d[T_DISC + i] = (DiscShare * Math.Max(0.0, mBrake * w) - lost) / capacity;
                }

                double qSlip = Math.Max(0.0, fx * slideX + fy * slideY);
                if (groundRolling > 0.0) qSlip *= SoftGroundHeat;
                // Air passes a turning tire even when the car stands still (the cooling was measured on a drum)
                double cooling = (t.cool_base + t.cool_speed * Math.Max(Math.Abs(vx), Math.Abs(wR))) * (surface - env.T_air);
                double inward = t.surface_to_body * (surface - T);
                d[T_SURF + i] = (t.slip_heat_fraction * qSlip - cooling - inward) / t.surface_capacity;
                d[T_TIRE + i] = (mTire * w + inward) / t.heat_capacity;

                o.Fx[i] = fx;
                o.Fy[i] = fy;
                o.steerAngle[i] = angle;
                o.brake[i] = Clamp01(brake[i]);
            }
            for (int axle = 0; axle < 2; axle++)
            {
                double jack = fyAxle[axle] * hRc[axle] / track[axle];
                link[2 * axle] -= jack;
                link[2 * axle + 1] += jack;
            }

            // Wheel spin
            double Jw = p.wheel_inertia, wl = s[W + 2], wr = s[W + 3];
            d[W] = -loadTorque[0] / Jw;
            d[W + 1] = -loadTorque[1] / Jw;
            Engine((wl + wr) / 2, throttle, s[T_OIL], s[BOOST], out double tAxle, out double jEng, out double rpm, out double power);
            bool driving = Gear < 0 ? tAxle <= 0.0 : tAxle >= 0.0;
            double locking = driving || p.diff_lock_coast < 0.0 ? p.diff_lock : p.diff_lock_coast;
            double tLock = locking * Math.Abs(tAxle) * Math.Tanh((wl - wr) / p.diff_slip_speed);
            double mean = (tAxle - loadTorque[2] - loadTorque[3]) / (2 * Jw + jEng);
            double halfDiff = (loadTorque[3] - loadTorque[2] - tLock) / (2 * Jw);
            d[W + 2] = mean + halfDiff;
            d[W + 3] = mean - halfDiff;

            // Body
            double ax = (fxSum - fDrag) / p.mass + gx, ay = (fySum + fSide) / p.mass + gy;
            mz += p.aero_side_x * fSide;
            o.railForce = 0.0;
            if (env.barrier != null && p.body_width > 0.0)
            {
                (double Fx, double Fy, double M) rail = RailForces(s, cp, sp);
                ax += rail.Fx / p.mass;
                ay += rail.Fy / p.mass;
                mz += rail.M;
                o.railForce = Math.Sqrt(rail.Fx * rail.Fx + rail.Fy * rail.Fy);
            }
            d[X] = vx * cp - vy * sp;
            d[Y] = vx * sp + vy * cp;
            d[PSI] = r;
            d[VX] = ax + vy * r;
            d[VY] = ay - vx * r;
            d[R] = mz / p.yaw_inertia;
            d[Z] = s[DZ];
            d[PHI] = s[DPHI];
            d[THETA] = s[DTHETA];
            double up = 0, rollM = 0, pitchM = 0, mBody = 0;
            for (int i = 0; i < 4; i++)
            {
                double f = fSusp[i] + link[i];
                up += f;
                rollM += WheelY[i] * f;
                pitchM += WheelX[i] * f;
                mBody += mu[i] * WheelX[i];
                d[ZU + i] = s[DZU + i];
                d[DZU + i] = (Fz[i] - f) / mu[i] - gz;
            }
            d[DZ] = (up - fDown) / mSprung - gz;
            d[DPHI] = (rollM + p.cg_height * fySum) / p.roll_inertia;
            double mAero = fDown * (p.aero_balance_front * p.a - (1 - p.aero_balance_front) * p.b);
            d[DTHETA] = (mAero - gz * mBody - pitchM - p.cg_height * fxSum) / p.pitch_inertia;

            // Oil
            double cooler = Math.Max(p.oil_leak, Math.Min(1.0, (s[T_OIL] - p.oil_thermostat) / p.oil_thermostat_range));
            double oilCooling = cooler * (p.oil_cool_base + p.oil_cool_speed * Math.Abs(vx)) * (s[T_OIL] - env.T_air);
            if (p.turbo_lag > 0.0) d[BOOST] = (throttle - s[BOOST]) * Math.Max(rpm, 1000.0) / (2000.0 * p.turbo_lag);
            double friction = p.engine_drag_nm * rpm / RadToRpm;
            d[T_OIL] = (p.oil_heat_fraction * power + p.oil_friction_share * friction - oilCooling) / p.oil_heat_capacity;

            o.ax = ax;
            o.ay = ay;
            o.az = d[DZ];
            o.beta = Math.Atan2(vy, Math.Max(vx, 0.5));
            o.rpm = rpm;
            o.enginePower = power;
            o.gear = Gear;
            o.drag = fDrag;
            o.sideForce = fSide;
            o.steerTorque = -mzFront / p.steering_ratio;
        }

        /// <summary>Push and friction of a guard rail on the four corners of the body, in body axes.</summary>
        (double, double, double) RailForces(double[] s, double cp, double sp)
        {
            double front = P.a + P.overhang_front, rear = -P.b - P.overhang_rear, half = P.body_width / 2;
            double sumX = 0, sumY = 0, moment = 0;
            for (int i = 0; i < 4; i++)
            {
                double cx = i < 2 ? front : rear, cy = i % 2 == 0 ? half : -half;
                (double depth, double wx, double wy) = Env.barrier(s[X] + cx * cp - cy * sp, s[Y] + cx * sp + cy * cp);
                if (depth <= 0.0) continue;
                double nx = wx * cp + wy * sp, ny = -wx * sp + wy * cp;
                double ux = s[VX] - cy * s[R], uy = s[VY] + cx * s[R];
                double closing = -(ux * nx + uy * ny), along = -ux * ny + uy * nx;
                double share = 0.5 * (1 + RoadEnvironment.RailSpringBack) + 0.5 * (1 - RoadEnvironment.RailSpringBack) * Math.Tanh(closing / 0.2);
                double push = RoadEnvironment.RailStiffness * depth * (1 + Math.Pow(depth / RoadEnvironment.RailTight, 4)) * share;
                double drag = -RoadEnvironment.RailFriction * push * Math.Tanh(along / 0.3);
                double fx = push * nx - drag * ny, fy = push * ny + drag * nx;
                sumX += fx;
                sumY += fy;
                moment += cx * fy - cy * fx;
            }
            return (sumX, sumY, moment);
        }

        /// <summary>Call once per step before the driver aids: picks the gear. pedal: the driver's throttle 0..1.</summary>
        public void BeginStep(double t, double[] s, double pedal) => UpdateGearbox(t, s, pedal);

        /// <summary>Advance s by one Runge-Kutta (RK4) step. o describes the start of the step.</summary>
        public void Integrate(double[] s, double steer, double throttle, double[] brake, double dt, Telemetry o)
        {
            Derivatives(s, steer, throttle, brake, k1, o);
            Offset(s, k1, 0.5 * dt);
            Derivatives(tmp, steer, throttle, brake, k2, unused);
            Offset(s, k2, 0.5 * dt);
            Derivatives(tmp, steer, throttle, brake, k3, unused);
            Offset(s, k3, dt);
            Derivatives(tmp, steer, throttle, brake, k4, unused);
            for (int i = 0; i < StateCount; i++) s[i] += dt / 6.0 * (k1[i] + 2 * k2[i] + 2 * k3[i] + k4[i]);
        }

        void Offset(double[] s, double[] slope, double h)
        {
            for (int i = 0; i < StateCount; i++) tmp[i] = s[i] + h * slope[i];
        }
    }
}
