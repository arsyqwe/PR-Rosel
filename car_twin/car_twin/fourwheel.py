"""Four-wheel vehicle model with wheel spin, suspension, drivetrain and heat.

Degrees of freedom (14): body in 6 directions, vertical motion of each wheel, spin of
each wheel. On top of that: slip build-up per tire (relaxation length), two temperatures
per tire, one oil temperature and the brake wind-up (stiction).

Axes (ISO 8855): x forward, y left, z up. Roll > 0: right side down. Pitch > 0: nose down.
Wheel order everywhere: FL, FR, RL, RR. The driven axle is the rear.
Heights and travels are measured from the parked car.

Suspension links also push the body up or down when the tire is loaded sideways (roll
centre height) or lengthwise (anti-dive etc.). The same geometry makes the contact patch
move as the wheel travels; both sides are modelled, so no energy appears or vanishes.

Known simplifications: small roll and pitch angles, linear geometry curves, point
contact with the road, no force from the slope of a bump, drag at CG height.
"""
import math
import numpy as np

from .environment import Environment, RAIL_FRICTION, RAIL_SPRING_BACK, RAIL_STIFFNESS, RAIL_TIGHT, SOFT_GROUND_HEAT
from .params import VehicleParams, G
from .tire import slip_force

# State vector layout
X, Y, PSI, VX, VY, R, Z, PHI, THETA, DZ, DPHI, DTHETA = range(12)
W, SX, SY, T_TIRE, T_OIL, BZ, ZU, DZU, T_SURF, BOOST, T_DISC = 12, 16, 20, 24, 28, 29, 33, 37, 41, 45, 46   # first index of each block
N_STATES = 50
WHEELS = ("FL", "FR", "RL", "RR")

V_LOW = 2.5      # m/s, below this the tire gets extra damping (it is a pure spring at rest)
KV_LOW = 3000.0  # N s/m, that damping at standstill
DISC_SHARE = 0.95  # of the brake heat; the rest goes into the pads (judgement)
DISC_H, DISC_H_SPEED = 8.0, 2.2  # W/m^2/K at rest and per m/s; fins of a ventilated disc: 78 at 1025 rpm (McPhee and Johnson, 2007)
DISC_RADIATION = 0.3 * 5.67e-8   # W/m^2/K^4 of the cooled area: only the two faces radiate
DEMAND_FADE = 4.0  # s, how long the automatic remembers a hard driven car (judgement)
TREAD_EASE = 0.02  # s, how fast a tire that is almost at rest loses deflection beyond its peak (numerical)
SELECT_OPEN, SELECT_REST, SELECT_CLOSE = 0.1, 0.2, 0.3  # s, clutch between forward, neutral and reverse (judgement)
BRAKE_WINDUP = 0.02  # rad, elastic wind-up before a brake slides; lets it hold a stopped car
RAD_S_TO_RPM = 60.0 / (2.0 * math.pi)

REQUIRED = ("roll_inertia", "pitch_inertia", "spring_front", "spring_rear",
            "damper_front", "damper_rear", "roll_stiffness", "wheel_inertia",
            "unsprung_front", "unsprung_rear")


class FourWheelModel:
    """Holds the car, precomputed constants and the discrete gearbox state."""

    def __init__(self, p: VehicleParams, gear: int = None, env: Environment = None):
        """gear: fix the gear (1-based), 0 = neutral, -1 = reverse, None = automatic shifting."""
        missing = [k for k in REQUIRED if getattr(p, k) is None]
        missing += [f"{n}.vertical_stiffness" for n in ("tire_front", "tire_rear")
                    if getattr(p, n).vertical_stiffness is None]
        if missing:
            raise ValueError(f"{p.name}: four-wheel model needs {', '.join(missing)}")
        self.p = p
        self.env = env or Environment(T_air=p.T_air, rho_air=p.rho_air)
        self.fixed_gear = gear
        self.gear = gear if gear is not None else 1
        self.clutch = 1.0          # share of the engine torque that reaches the gearbox
        self.shift_start, self.next_gear, self.shift_phases = None, None, None
        self.next_shift_ok = 0.0
        self.demand, self.demand_t = 0.0, None   # what the automatic remembers of the throttle pedal
        self.pedal = None
        self.downshift_at = None   # when the downshift asked for will start

        self.x = (p.a, p.a, -p.b, -p.b)
        tf, tr = p.track_front / 2, p.track_rear / 2
        self.y = (tf, -tf, tr, -tr)
        self.tires = (p.tire_front, p.tire_front, p.tire_rear, p.tire_rear)
        ff, fr = p.mass * G * p.b / p.wheelbase / 2, p.mass * G * p.a / p.wheelbase / 2
        self.Fz0 = (ff, ff, fr, fr)
        self.k = (p.spring_front, p.spring_front, p.spring_rear, p.spring_rear)
        self.c = (p.damper_front, p.damper_front, p.damper_rear, p.damper_rear)
        self.mu = (p.unsprung_front, p.unsprung_front, p.unsprung_rear, p.unsprung_rear)
        self.m_sprung = p.mass - sum(self.mu)
        self.track = (p.track_front, p.track_rear)
        self.h_rc = (p.roll_centre_front, p.roll_centre_rear)
        # Anti-roll bars supply whatever roll stiffness the springs do not
        self.arb_f = p.roll_stiffness * p.roll_stiff_front - p.spring_front * p.track_front ** 2 / 2
        self.arb_r = p.roll_stiffness * (1 - p.roll_stiff_front) - p.spring_rear * p.track_rear ** 2 / 2
        if min(self.arb_f, self.arb_r) < 0:
            raise ValueError(f"{p.name}: springs alone exceed roll_stiffness * roll_stiff_front share")
        self.peak_slip = [t.peak_slip() for t in self.tires]
        self.brake_torque = (
            p.max_brake_force * p.brake_bias_front * p.tire_front.radius / 2,
            p.max_brake_force * (1 - p.brake_bias_front) * p.tire_rear.radius / 2)

    # ------------------------------------------------------------------ set-up
    def initial_state(self, v=0.0, T_tire=None, T_oil=90.0, boost=1.0):
        """Straight running at speed v (m/s), wheels rolling freely, tires at T_opt by default.
        boost: 1 = turbos already spinning, as in a start with launch control; 0 = asleep."""
        s = np.zeros(N_STATES)
        s[VX] = v
        for i, t in enumerate(self.tires):
            s[W + i] = v / t.radius
            s[T_TIRE + i] = s[T_SURF + i] = t.T_opt if T_tire is None else T_tire
        s[T_OIL] = T_oil
        s[BOOST] = boost
        s[T_DISC:T_DISC + 4] = self.env.T_air
        self.gear = self._best_gear(v) if self.fixed_gear is None else self.fixed_gear
        self.clutch, self.shift_start, self.next_shift_ok = 1.0, None, 0.0
        self.demand, self.demand_t, self.downshift_at = 0.0, None, None
        return s

    def _wheel_place(self, i, s):
        """World X, Y of wheel i."""
        cp, sp = math.cos(s[PSI]), math.sin(s[PSI])
        return s[X] + self.x[i] * cp - self.y[i] * sp, s[Y] + self.x[i] * sp + self.y[i] * cp

    def road_grip(self, s):
        """Grip of the ground relative to dry asphalt, mean of the four wheels."""
        if self.env.ground is None:
            return self.env.road_grip
        return self.env.road_grip * sum(self.env.ground(*self._wheel_place(i, s))[0] for i in range(4)) / 4

    # -------------------------------------------------------------- drivetrain
    def _rail_forces(self, s, cp, sp):
        """Push and friction of a guard rail on the four corners of the body: Fx, Fy, Mz in body axes."""
        p = self.p
        front, rear, half = p.a + p.overhang_front, -p.b - p.overhang_rear, p.body_width / 2
        Fx = Fy = M = 0.0
        for cx, cy in ((front, half), (front, -half), (rear, half), (rear, -half)):
            depth, nx, ny = self.env.barrier(s[X] + cx * cp - cy * sp, s[Y] + cx * sp + cy * cp)
            if depth <= 0.0:
                continue
            nx, ny = nx * cp + ny * sp, -nx * sp + ny * cp
            ux, uy = s[VX] - cy * s[R], s[VY] + cx * s[R]
            closing, along = -(ux * nx + uy * ny), -ux * ny + uy * nx
            # The steel is bent for good: full force on the way in, little on the way back
            share = 0.5 * (1 + RAIL_SPRING_BACK) + 0.5 * (1 - RAIL_SPRING_BACK) * math.tanh(closing / 0.2)
            push = RAIL_STIFFNESS * depth * (1 + (depth / RAIL_TIGHT) ** 4) * share
            drag = -RAIL_FRICTION * push * math.tanh(along / 0.3)
            fx, fy = push * nx - drag * ny, push * ny + drag * nx
            Fx, Fy, M = Fx + fx, Fy + fy, M + cx * fy - cy * fx
        return Fx, Fy, M

    def _full_torque(self, rpm):
        """Wide-open-throttle torque (Nm); the rev limiter fades it out over 100 rpm."""
        p = self.p
        limiter = max(0.0, min(1.0, 1.0 - (rpm - p.redline_rpm) / 100.0))
        return limiter * float(np.interp(rpm, p.torque_curve_rpm, p.torque_curve_nm))

    def _gear_force(self, gear, v):
        p = self.p
        ratio = p.gear_ratios[gear - 1] * p.final_drive
        rpm = max(v, 0.0) / p.tire_rear.radius * ratio * RAD_S_TO_RPM
        return self._full_torque(max(rpm, p.launch_rpm)) * ratio if rpm <= p.redline_rpm else 0.0

    def _best_gear(self, v):
        return max(range(1, len(self.p.gear_ratios) + 1), key=lambda g: self._gear_force(g, v))

    def _cruise_gear(self, v, best):
        """Gear for the present demand: from the highest one that keeps cruise_rpm (light throttle) to
        the strongest one (nearly full throttle). The 10% bands keep it from changing back and forth."""
        p = self.p
        per_ratio = max(v, 0.0) / p.tire_rear.radius * p.final_drive * RAD_S_TO_RPM
        share = max(0.0, min(1.0, (self.demand - 0.1) / 0.8))
        wanted = p.cruise_rpm + share * (per_ratio * p.gear_ratios[best - 1] - p.cruise_rpm)
        highest = lambda rpm: max([g + 1 for g, x in enumerate(p.gear_ratios) if per_ratio * x >= rpm], default=best)
        return max(min(self.gear, highest(0.9 * wanted)), highest(1.1 * wanted))

    def _update_gearbox(self, t, s, pedal=1.0):
        """Change when another gear pulls 3% harder; at part throttle also to save revs. Uses driven-wheel
        speed (what the engine sees), capped so a burnout does not run up through the gears."""
        pedal = max(0.0, min(1.0, pedal))
        first = self.demand_t is None
        # Rises with the pedal, fades slowly: the gear is held while braking for a corner
        fade = 0.0 if first else (t - self.demand_t) / DEMAND_FADE
        self.demand, self.demand_t = max(pedal, self.demand * (1.0 - fade)), t
        if self.shift_start is not None:
            self._move_clutch(t)
            return
        if self.fixed_gear is not None or self.gear < 1:   # the driver moved the selector
            wanted = self._best_gear(s[VX]) if self.fixed_gear is None else self.fixed_gear
            if wanted != self.gear:
                self._change_gear(t, wanted)
            return
        if t < self.next_shift_ok:
            return
        v = min((s[W + 2] + s[W + 3]) / 2 * self.p.tire_rear.radius, 1.25 * s[VX] + 2.0)
        best = self._best_gear(v)
        if self.p.cruise_rpm > 0.0 and self.demand < 0.9:
            stronger = best > self.gear and self._gear_force(best, v) > 1.03 * self._gear_force(self.gear, v)
            new = self._cruise_gear(v, best)
            new = max(new, best) if stronger else new
        else:
            new = best if self._gear_force(best, v) > 1.03 * self._gear_force(self.gear, v) else self.gear
        if new < self.gear and not first:
            if self.downshift_at is None:
                self.downshift_at = t + self.p.kickdown_delay
            if t < self.downshift_at:
                return
            new = max(new, self.gear - self.p.downshift_step)
        self.downshift_at = None
        if new != self.gear:
            if first:   # a run may start in the right gear
                self.gear = new
            else:
                self._change_gear(t, new)

    def _change_gear(self, t, gear):
        """Open the clutch, change, close it again. The torque falls and rises smoothly, as a sudden step would make
        the wheels ring against the tires; a change loses as much push as a full break of shift_time."""
        between_forward = self.gear > 0 and gear > 0
        self.shift_phases = (self.p.shift_time, 0.0, self.p.shift_time) if between_forward else (SELECT_OPEN, SELECT_REST, SELECT_CLOSE)
        self.shift_start, self.next_gear, self.downshift_at = t, gear, None
        self._move_clutch(t)

    def _move_clutch(self, t):
        opening, rest, closing = self.shift_phases
        x = t - self.shift_start
        if x < opening:
            self.clutch = 0.5 * (1.0 + math.cos(math.pi * x / opening))
            return
        self.gear = self.next_gear
        x -= opening + rest
        if x < closing:
            self.clutch = 0.5 * (1.0 - math.cos(math.pi * max(x, 0.0) / closing))
        else:
            self.clutch, self.shift_start, self.next_shift_ok = 1.0, None, t + 0.2

    def _engine(self, w_axle, throttle, T_oil, boost=1.0):
        """Return (axle torque, engine inertia seen at the axle, rpm, engine power)."""
        p = self.p
        if self.gear == 0:
            return 0.0, 0.0, 0.0, 0.0
        way = -1.0 if self.gear < 0 else 1.0
        ratio = (p.reverse_ratio if self.gear < 0 else p.gear_ratios[self.gear - 1]) * p.final_drive
        rpm = max(way * w_axle, 0.0) * ratio * RAD_S_TO_RPM
        if self.clutch <= 0.0:
            return 0.0, 0.0, rpm, 0.0
        # First and reverse pull away on a slipping clutch; higher gears only keep the engine from stalling
        idle = min(p.idle_rpm, p.launch_rpm)
        hold = idle + (throttle * (p.launch_rpm - idle) if self.gear <= 1 else 0.0)
        clutch_slips = rpm < hold
        rpm_e = max(rpm, hold)
        derate = max(0.5, 1.0 - max(0.0, T_oil - p.oil_limit) / 40.0)
        torque = throttle * self._full_torque(rpm_e)
        if p.turbo_lag > 0.0:   # the throttle acts at once, the part above na_torque_nm waits for boost
            base = min(self._full_torque(rpm_e), p.na_torque_nm)
            torque = throttle * base + min(throttle, boost) * (self._full_torque(rpm_e) - base)
        torque *= derate
        if not clutch_slips:
            torque -= (1.0 - throttle) * p.engine_drag_nm
        power = max(torque, 0.0) * rpm_e / RAD_S_TO_RPM
        torque, power = torque * self.clutch, power * self.clutch
        # Losses reduce drive torque but add to engine braking
        eff = p.drivetrain_eff if torque >= 0 else 1.0 / p.drivetrain_eff
        inertia = 0.0 if clutch_slips else p.engine_inertia * ratio ** 2 * self.clutch
        return way * torque * ratio * eff, inertia, rpm_e, power

    # ---------------------------------------------------------------- dynamics
    def derivatives(self, s, inputs):
        """Return d(state)/dt and a dict of internal signals.

        inputs: (steer_rad, throttle, brake). brake is one pedal position 0..1, or four
        values (FL, FR, RL, RR) when driver aids brake the wheels individually."""
        p, env = self.p, self.env
        s = s.tolist()
        steer, throttle, brake = inputs
        lim = math.radians(p.max_steer_deg)
        steer = max(-lim, min(lim, steer))
        throttle = max(0.0, min(1.0, throttle))
        brakes = [max(0.0, min(1.0, b)) for b in (brake if hasattr(brake, "__len__") else (brake,) * 4)]
        tan_steer = math.tan(steer)
        vx, vy, r = s[VX], s[VY], s[R]
        d = [0.0] * N_STATES

        # Air speed relative to the car, in body axes
        cp, sp = math.cos(s[PSI]), math.sin(s[PSI])
        air_x = vx - (env.wind_x * cp + env.wind_y * sp)
        air_y = vy - (-env.wind_x * sp + env.wind_y * cp)
        q = 0.5 * env.density * math.hypot(air_x, air_y)
        F_drag, F_side = q * p.CdA * air_x, -q * p.CyA * air_y
        F_down = 0.5 * env.density * p.ClA * air_x * air_x
        # Gravity on a sloped road plane: part pulls along the road, the rest presses on it
        slope_x, slope_y = env.slope(s[X], s[Y])
        n = 1.0 / math.sqrt(1.0 + slope_x ** 2 + slope_y ** 2)
        g_x = -G * n * (slope_x * cp + slope_y * sp)
        g_y = -G * n * (-slope_x * sp + slope_y * cp)
        g_z = G * n * env.load_factor
        if env.terrain is not None:   # following a crest or dip takes v^2 * curvature of the road
            go_x, go_y = vx * cp - vy * sp, vx * sp + vy * cp
            speed = math.hypot(go_x, go_y)
            if speed > 0.1:
                go_x, go_y = go_x / speed, go_y / speed
                ahead = env.slope(s[X] + go_x, s[Y] + go_y)
                behind = env.slope(s[X] - go_x, s[Y] - go_y)
                bend = 0.5 * ((ahead[0] - behind[0]) * go_x + (ahead[1] - behind[1]) * go_y)
                g_z += speed * speed * bend * n ** 3

        # --- Suspension: wheel travel, spring/damper/anti-roll bar forces, tire loads ---
        travel, dtravel, F_susp, Fz = [0.0] * 4, [0.0] * 4, [0.0] * 4, [0.0] * 4
        E_spring = P_damp = 0.0
        for i in range(4):
            travel[i] = s[ZU + i] - (s[Z] + self.y[i] * s[PHI] - self.x[i] * s[THETA])
            dtravel[i] = s[DZU + i] - (s[DZ] + self.y[i] * s[DPHI] - self.x[i] * s[DTHETA])
            road = 0.0
            if env.road_height is not None:
                road = env.road_height(*self._wheel_place(i, s))
            kt, defl = self.tires[i].vertical_stiffness, road - s[ZU + i]
            Fz[i] = max(0.0, self.Fz0[i] + kt * defl)
            stop = 10.0 * self.k[i] * max(0.0, travel[i] - p.bump_travel)
            F_susp[i] = (self.Fz0[i] - self.mu[i] * G + self.k[i] * travel[i]
                         + self.c[i] * dtravel[i] + stop)
            E_spring += 0.5 * self.k[i] * travel[i] ** 2 + 0.5 * kt * defl ** 2
            P_damp += self.c[i] * dtravel[i] ** 2
        for axle, arb in enumerate((self.arb_f, self.arb_r)):
            twist = (travel[2 * axle + 1] - travel[2 * axle]) / self.track[axle]
            F_susp[2 * axle + 1] += arb * twist / self.track[axle]
            F_susp[2 * axle] -= arb * twist / self.track[axle]
            E_spring += 0.5 * arb * twist ** 2

        # --- Tires ------------------------------------------------------------------
        Fx_sum = Fy_sum = Mz = Mz_front = P_slip = P_roll = 0.0
        Fxw, Fyw, load_torque, link, camber = [0.0] * 4, [0.0] * 4, [0.0] * 4, [0.0] * 4, [0.0] * 4
        Fy_axle = [0.0, 0.0]
        for i in range(4):
            t, w, axle = self.tires[i], s[W + i], i // 2
            side = 1.0 if i % 2 == 0 else -1.0               # +1 left, -1 right
            # Wheel angles from geometry
            if axle == 0:
                toe = p.toe_front + p.bump_steer_front * travel[i]
                camber[i] = p.camber_front + p.camber_gain_front * travel[i] - side * s[PHI]
                slope = -p.anti_dive if s[SX + i] < 0 else 0.0
            else:
                toe = p.toe_rear + p.bump_steer_rear * travel[i]
                camber[i] = p.camber_rear + p.camber_gain_rear * travel[i] - side * s[PHI]
                slope = p.anti_lift if s[SX + i] < 0 else p.anti_squat
            angle = -side * toe
            if axle == 0:  # Ackermann: the inner wheel runs on a smaller circle
                ideal = math.atan(tan_steer / (1.0 - self.y[i] / p.wheelbase * tan_steer))
                angle += steer + p.ackermann * (ideal - steer)
            c_, s_ = math.cos(angle), math.sin(angle)
            # Contact patch velocity: car motion + body roll/pitch about the CG height
            # + movement forced by the suspension links
            scrub = self.h_rc[axle] / self.track[axle] * (dtravel[2 * axle] - dtravel[2 * axle + 1])
            ux = vx - self.y[i] * r - p.cg_height * s[DTHETA] - slope * dtravel[i]
            uy = vy + self.x[i] * r + p.cg_height * s[DPHI] + scrub
            u, v = ux * c_ + uy * s_, -ux * s_ + uy * c_     # wheel frame
            wR = w * t.radius
            slide_x, slide_y = wR - u, -v                    # tire pushes this way
            V = max(abs(u), abs(wR))
            # Slip builds up over the relaxation length; steady state = slide / V
            d[SX + i] = (slide_x - V * s[SX + i]) / t.relax_length
            d[SY + i] = (slide_y - V * s[SY + i]) / t.relax_length_y

            sx, sy = s[SX + i], s[SY + i]
            if V < V_LOW and Fz[i] > 0.0:
                slow = 0.5 * (1.0 + math.cos(math.pi * V / V_LOW))
                # A sliding tire holds no more deflection than at its peak force; without this limit a car
                # that stops with locked wheels is thrown back
                total = math.hypot(sx * t.slip_stiffness_x, sy)
                if total > self.peak_slip[i]:
                    ease = slow * (1.0 - self.peak_slip[i] / total) / TREAD_EASE
                    d[SX + i] -= ease * sx
                    d[SY + i] -= ease * sy
                kv = KV_LOW * slow / t.cornering_stiffness(Fz[i])
                sx, sy = sx + kv * slide_x / t.slip_stiffness_x, sy + kv * slide_y
            T, T_surf = s[T_TIRE + i], s[T_SURF + i]
            lean = side * camber[i]                          # + = top towards +y
            ground_grip, ground_crr = (1.0, 0.0) if env.ground is None else env.ground(*self._wheel_place(i, s))
            grip = t.thermal_grip(T_surf, T) * env.road_grip * ground_grip * max(0.5, 1.0 - t.camber_loss * lean * lean)
            fx, fy = slip_force(sx, sy + t.camber_thrust * lean, Fz[i], t, grip)
            Fxw[i], Fyw[i] = fx, fy

            bx, by = fx * c_ - fy * s_, fx * s_ + fy * c_    # body frame
            Fx_sum += bx
            Fy_sum += by
            Fy_axle[axle] += by
            link[i] = slope * bx
            Mz_tire = -t.pneumatic_trail(math.hypot(sx, sy)) * math.tanh(2.0 * u) * fy  # flips in reverse
            Mz += self.x[i] * by - self.y[i] * bx + Mz_tire
            if axle == 0:
                Mz_front += Mz_tire - p.mechanical_trail * fy

            M_tire = p.crr * t.rolling_factor(T) * Fz[i] * t.radius * math.tanh(wR / 0.1)
            M_roll = M_tire + ground_crr * Fz[i] * t.radius * math.tanh(wR / 0.1)   # soft ground takes up this part
            # Brake friction with stiction (bristle model): the pads wind up by z, then slide
            z = s[BZ + i] / BRAKE_WINDUP
            dz = (w - abs(w) * z) * min(1.0, 10.0 / max(abs(w), 1e-9))
            d[BZ + i] = dz
            T_disc = s[T_DISC + i]
            fade = 1.0 - min(0.5, p.fade_rate * max(0.0, T_disc - p.fade_temp))
            T_b = brakes[i] * self.brake_torque[i // 2] * fade
            M_brake = T_b * z + math.sqrt(T_b / BRAKE_WINDUP * p.wheel_inertia) * dz
            load_torque[i] = fx * t.radius + M_roll + M_brake

            capacity, area = ((p.disc_capacity_front, p.disc_area_front) if axle == 0 else
                              (p.disc_capacity_rear, p.disc_area_rear))
            if capacity > 0.0:
                lost = area * ((DISC_H + DISC_H_SPEED * abs(vx)) * (T_disc - env.T_air)
                               + DISC_RADIATION * ((T_disc + 273.15) ** 4 - (env.T_air + 273.15) ** 4))
                d[T_DISC + i] = (DISC_SHARE * max(0.0, M_brake * w) - lost) / capacity

            q_slip, q_roll = max(0.0, fx * slide_x + fy * slide_y), M_tire * w
            P_slip += fx * slide_x + fy * slide_y - Mz_tire * r
            P_roll += M_roll * w
            if ground_crr > 0.0:
                q_slip *= SOFT_GROUND_HEAT
            # Air passes a turning tire even when the car stands still (the cooling was measured on a drum)
            cooling = (t.cool_base + t.cool_speed * max(abs(vx), abs(wR))) * (T_surf - env.T_air)
            inward = t.surface_to_body * (T_surf - T)
            d[T_SURF + i] = (t.slip_heat_fraction * q_slip - cooling - inward) / t.surface_capacity
            d[T_TIRE + i] = (q_roll + inward) / t.heat_capacity

        # Sideways link forces: load the outer wheel, unload the inner one
        for axle in (0, 1):
            jack = Fy_axle[axle] * self.h_rc[axle] / self.track[axle]
            link[2 * axle] -= jack
            link[2 * axle + 1] += jack

        # --- Wheel spin ----------------------------------------------------------------
        Jw = p.wheel_inertia
        d[W], d[W + 1] = -load_torque[0] / Jw, -load_torque[1] / Jw
        wl, wr = s[W + 2], s[W + 3]
        T_axle, J_eng, rpm, P_engine = self._engine((wl + wr) / 2, throttle, s[T_OIL], s[BOOST])
        # The differential shares the engine: its inertia acts on the mean speed only,
        # and the limited-slip torque only on the speed difference.
        driving = T_axle <= 0.0 if self.gear < 0 else T_axle >= 0.0
        lock = p.diff_lock if driving or p.diff_lock_coast < 0.0 else p.diff_lock_coast
        T_lock = lock * abs(T_axle) * math.tanh((wl - wr) / p.diff_slip_speed)
        mean = (T_axle - load_torque[2] - load_torque[3]) / (2 * Jw + J_eng)
        half_diff = (load_torque[3] - load_torque[2] - T_lock) / (2 * Jw)
        d[W + 2], d[W + 3] = mean + half_diff, mean - half_diff

        # --- Body ------------------------------------------------------------------------
        ax, ay = (Fx_sum - F_drag) / p.mass + g_x, (Fy_sum + F_side) / p.mass + g_y
        Mz += p.aero_side_x * F_side
        if env.barrier is not None and p.body_width > 0.0:
            Fx, Fy, M = self._rail_forces(s, cp, sp)
            ax, ay, Mz = ax + Fx / p.mass, ay + Fy / p.mass, Mz + M
        d[X] = vx * cp - vy * sp
        d[Y] = vx * sp + vy * cp
        d[PSI] = r
        d[VX], d[VY], d[R] = ax + vy * r, ay - vx * r, Mz / p.yaw_inertia
        d[Z], d[PHI], d[THETA] = s[DZ], s[DPHI], s[DTHETA]
        up = [F_susp[i] + link[i] for i in range(4)]         # on the body at each corner
        d[DZ] = (sum(up) - F_down) / self.m_sprung - g_z
        # Tire forces act at the road, cg_height below the CG
        d[DPHI] = (sum(self.y[i] * up[i] for i in range(4)) + p.cg_height * Fy_sum) / p.roll_inertia
        M_aero = F_down * (p.aero_balance_front * p.a - (1 - p.aero_balance_front) * p.b)
        # The body alone is balanced around its own CG, not the CG of the whole car
        M_body = -g_z * sum(self.mu[i] * self.x[i] for i in range(4))
        d[DTHETA] = (M_aero + M_body - sum(self.x[i] * up[i] for i in range(4))
                     - p.cg_height * Fx_sum) / p.pitch_inertia
        for i in range(4):
            d[ZU + i] = s[DZU + i]
            d[DZU + i] = (Fz[i] - up[i]) / self.mu[i] - g_z

        if p.turbo_lag > 0.0:   # exhaust flow, and so the push on the turbine, grows with engine speed
            d[BOOST] = (throttle - s[BOOST]) * max(rpm, 1000.0) / (2000.0 * p.turbo_lag)

        # --- Oil ---------------------------------------------------------------------------
        cooler = max(p.oil_leak, min(1.0, (s[T_OIL] - p.oil_thermostat) / p.oil_thermostat_range))
        cooling = cooler * (p.oil_cool_base + p.oil_cool_speed * abs(vx)) * (s[T_OIL] - env.T_air)
        friction = p.engine_drag_nm * rpm / RAD_S_TO_RPM
        d[T_OIL] = (p.oil_heat_fraction * P_engine + p.oil_friction_share * friction - cooling) / p.oil_heat_capacity

        info = {"ax": ax, "ay": ay, "beta": math.atan2(vy, max(vx, 0.5)),
                "gear": self.gear, "rpm": rpm, "F_drag": F_drag, "J_engine_axle": J_eng,
                "P_engine": P_engine, "P_axle": T_axle * (wl + wr) / 2,
                "F_side": F_side, "P_slip": P_slip, "P_roll": P_roll, "P_lock": T_lock * (wl - wr) / 2,
                "P_damp": P_damp, "E_spring": E_spring, "az": d[DZ],
                "steer_torque": -Mz_front / p.steering_ratio}
        for i, name in enumerate(WHEELS):
            info["Fz_" + name], info["Fx_" + name], info["Fy_" + name] = Fz[i], Fxw[i], Fyw[i]
            info["brake_" + name], info["camber_" + name] = brakes[i], camber[i]
            info["travel_" + name] = travel[i]
            info["p_" + name] = self.tires[i].pressure(s[T_TIRE + i])
        return np.array(d), info

    def simulate(self, driver, state0, t_end, dt=1e-3, stop=None):
        """Fixed-step RK4. driver(t, state) -> (steer_rad, throttle, brake); held for one step."""
        names = ["X", "Y", "psi", "vx", "vy", "r", "z", "phi", "theta", "dz", "dphi", "dtheta"]
        names += [f"{k}_{w}" for k in ("w", "sx", "sy", "T") for w in WHEELS] + ["T_oil"]
        names += [f"{k}_{w}" for k in ("brake_windup", "zu", "dzu", "Ts") for w in WHEELS] + ["boost"]
        names += [f"Td_{w}" for w in WHEELS]
        s = np.array(state0, dtype=float)
        states, log = [], {k: [] for k in ("t", "steer", "throttle", "brake")}
        for n in range(int(round(t_end / dt)) + 1):
            t = n * dt
            self.pedal = None
            u = driver(t, s)   # driver aids leave the untouched pedal position in self.pedal
            self._update_gearbox(t, s, u[1] if self.pedal is None else self.pedal)
            k1, info = self.derivatives(s, u)
            states.append(s)
            for k, v in zip(("t", "steer", "throttle", "brake"), (t, u[0], u[1], np.mean(u[2]))):
                log[k].append(v)
            for k, v in info.items():
                log.setdefault(k, []).append(v)
            if stop is not None and stop(t, s):
                break
            k2, _ = self.derivatives(s + 0.5 * dt * k1, u)
            k3, _ = self.derivatives(s + 0.5 * dt * k2, u)
            k4, _ = self.derivatives(s + dt * k3, u)
            s = s + dt / 6.0 * (k1 + 2 * k2 + 2 * k3 + k4)
        out = {k: np.array(v) for k, v in log.items()}
        out.update(zip(names, np.array(states).T))
        return out
