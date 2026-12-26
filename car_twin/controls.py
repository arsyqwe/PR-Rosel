"""Driver aids: ABS, traction control (TCS) and stability control (ESP).

DriverAids wraps a driver function and returns a new one, so the car model itself
stays pure physics:

    aids = DriverAids(model)
    model.simulate(aids(driver), ...)

Idealised sensing: true vehicle speed and sideslip are used, where a real ECU has to
estimate them. Actuators do have a delay (first-order lag).
"""
import math

from .params import G
from .fourwheel import R, SY, VX, VY, W


class DriverAids:
    # Slip control (ABS and TCS). Slip targets sit a little below the tire's peak.
    PEAK_SHARE = 0.8        # judgement: 98% of the grip with much less sliding heat
    MAX_SLIP = 0.15         # lengthwise, for tires whose force curve has no clear peak
    KP, KI = 4.0, 25.0
    MIN_SPEED = 1.5         # m/s, ABS lets the wheels stop below this
    # Stability control
    YAW_DEADBAND = 0.06     # rad/s of yaw-rate error tolerated before stepping in
    YAW_GAIN = 12.0         # 1/s, yaw acceleration asked for per rad/s of error
    BETA_LIMIT = 0.07       # rad of rear-axle slide tolerated
    BETA_GAIN = 40.0        # 1/s^2
    # Sport mode (like AMG's ESP Sport Handling; the amounts are a judgement)
    SPORT_SLIP = 2.8        # wheelspin allowed, relative to normal: about 30%
    SPORT_YAW = 3.0         # yaw-rate error and rear slide tolerated, relative to normal
    # Actuator delays
    TAU_BRAKE, TAU_ENGINE = 0.015, 0.03   # s

    def __init__(self, model, abs=True, tcs=True, esp=True, sport=False):
        self.m, self.abs, self.tcs, self.esp, self.sport = model, abs, tcs, esp, sport
        p = model.p
        self.tire_radius = [t.radius for t in model.tires]
        self.slip_scale = [t.slip_stiffness_x for t in model.tires]
        self.slip_limit = [min(self.PEAK_SHARE * t.peak_slip(), self.MAX_SLIP * t.slip_stiffness_x) for t in model.tires]
        cf = 2 * p.tire_front.cornering_stiffness(model.Fz0[0])
        cr = 2 * p.tire_rear.cornering_stiffness(model.Fz0[2])
        self.understeer = max(0.0, p.mass / p.wheelbase * (p.b / cf - p.a / cr))
        self.mu = min(p.tire_front.mu(model.Fz0[0]), p.tire_rear.mu(model.Fz0[2]))
        self.reset()

    def reset(self):
        self.t = None
        self.brake_limit, self.brake_out = [1.0] * 4, [0.0] * 4
        self.throttle_limit, self.throttle_out = 1.0, 0.0
        self.r_ref = 0.0
        self.active = {"abs": False, "tcs": False, "esp": False}

    def __call__(self, driver):
        self.reset()
        return lambda t, s: self._step(t, s, *driver(t, s))

    def _slip_target(self, i, sy, room=1.0):
        """Leave room for cornering: total slip, not just lengthwise slip, is limited."""
        return max(0.04, math.sqrt(max(0.0, (room * self.slip_limit[i]) ** 2 - sy * sy)) / self.slip_scale[i])

    def _yaw_moment(self, s, steer, dt):
        """Corrective yaw moment (N m) that brings the car back to the driver's intent."""
        p, v = self.m.p, max(s[VX], 0.1)
        # What a neutral-handling car would do, but never more than the road allows
        r_ref = v * steer / (p.wheelbase + self.understeer * v * v)
        r_max = 0.9 * self.mu * self.m.road_grip(s) * G / v
        r_ref = max(-r_max, min(r_max, r_ref))
        self.r_ref += (r_ref - self.r_ref) * min(1.0, dt / 0.08)
        if v < 5.0:
            return 0.0
        dead = lambda x, d: math.copysign(max(0.0, abs(x) - d), x)
        beta_rear = math.atan2(s[VY] - p.b * s[R], v)
        # Rear sliding out to the right (beta_rear < 0) means the car is rotating too far left
        room = self.SPORT_YAW if self.sport else 1.0
        return p.yaw_inertia * (-self.YAW_GAIN * dead(s[R] - self.r_ref, room * self.YAW_DEADBAND)
                                + self.BETA_GAIN * dead(beta_rear, room * self.BETA_LIMIT))

    def _step(self, t, s, steer, throttle, brake):
        dt = 0.0 if self.t is None else max(0.0, t - self.t)
        self.t = t
        m, p = self.m, self.m.p
        s = s.tolist()
        throttle, brake = max(0.0, min(1.0, throttle)), max(0.0, min(1.0, brake))
        m.pedal = throttle
        wheel_speed = [s[W + i] * self.tire_radius[i] for i in range(4)]
        demand = [brake] * 4

        # --- ESP: brake one side, ease the throttle -------------------------------
        self.active["esp"] = False
        if self.esp:
            Mz = self._yaw_moment(s, steer, dt)
            if abs(Mz) > 0.02 * p.mass * G * p.wheelbase / 2:
                self.active["esp"] = True
                too_much_yaw = Mz * s[R] < 0        # oversteer: outer front, else inner rear
                left = Mz > 0                       # braking the left side turns the car left
                i = (0 if left else 1) if too_much_yaw else (2 if left else 3)
                force = abs(Mz) / abs(m.y[i])
                demand[i] += force * self.tire_radius[i] / m.brake_torque[i // 2]
                throttle *= max(0.0, 1.0 - 3.0 * abs(Mz) / (p.mass * G * p.wheelbase / 2))

        # --- ABS: limit brake pressure per wheel -----------------------------------
        self.active["abs"] = False
        for i in range(4):
            want = min(1.0, demand[i])
            if self.abs and s[VX] > self.MIN_SPEED:
                c, sn = (math.cos(steer), math.sin(steer)) if i < 2 else (1.0, 0.0)
                hub = (s[VX] - m.y[i] * s[R]) * c + (s[VY] + m.x[i] * s[R]) * sn
                slip = (hub - wheel_speed[i]) / max(abs(hub), 1.0)
                error = self._slip_target(i, s[SY + i]) - slip
                lim = self.brake_limit[i] + self.KI * error * dt
                self.brake_limit[i] = max(0.0, min(want + 0.05, lim))
                allowed = max(0.0, self.brake_limit[i] + self.KP * error)
                if allowed < want:
                    want = allowed
                    self.active["abs"] = True
            self.brake_out[i] += (want - self.brake_out[i]) * min(1.0, dt / self.TAU_BRAKE)

        # --- TCS: limit engine torque --------------------------------------------------
        self.active["tcs"] = False
        if self.tcs:
            way = -1.0 if m.gear < 0 else 1.0
            i = 2 if way * wheel_speed[2] > way * wheel_speed[3] else 3
            hub = s[VX] - m.y[i] * s[R]
            slip = way * (wheel_speed[i] - hub) / max(abs(wheel_speed[i]), 3.0)
            error = self._slip_target(i, s[SY + i], self.SPORT_SLIP if self.sport else 1.0) - slip
            lim = self.throttle_limit + self.KI * 0.4 * error * dt
            self.throttle_limit = max(0.0, min(throttle + 0.05, lim))
            allowed = max(0.0, self.throttle_limit + self.KP * error)
            if allowed < throttle:
                throttle = allowed
                self.active["tcs"] = True
        self.throttle_out += (throttle - self.throttle_out) * min(1.0, dt / self.TAU_ENGINE)
        return steer, self.throttle_out, tuple(self.brake_out)
