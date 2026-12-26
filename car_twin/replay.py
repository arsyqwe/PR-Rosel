"""Drive the four-wheel model with the inputs of a real log and compare the results.

The model gets the measured steering, gear, road banking and
grade, and the vertical acceleration (dips press the car onto the road, crests lift it). A simple speed controller
makes it follow the measured speed, because engine and brake force were not logged.
Yaw rate, lateral acceleration, sideslip and roll are the model's own answer.
"""
import math

import numpy as np

from .fourwheel import FourWheelModel, VX, VY, R, PSI, PHI
from .params import G
from .revs import DT, lowpass

SIGNALS = {"r": "yaw rate (deg/s)", "ay": "lateral acceleration (g)", "beta": "sideslip (deg)", "phi": "body roll (deg)"}


def logged_gear(p, log):
    """Gear the real driver used, from engine speed / wheel speed. While neither fits
    (clutch pressed, wheels slipping) the last gear is kept."""
    axle = np.maximum(log["vx"], 1.0) / p.tire_rear.radius * 60 / (2 * math.pi) * p.final_drive
    error = np.abs(np.asarray(log["rpm"])[:, None] / axle[:, None] / np.array(p.gear_ratios) - 1)
    best, fits = error.argmin(axis=1) + 1, error.min(axis=1) < 0.08
    if not fits.any():
        raise ValueError("engine speed fits none of the gears")
    last = np.maximum.accumulate(np.where(fits, np.arange(len(best)), -1))
    return best[np.where(last < 0, np.argmax(fits), last)]


def replay(p, log, t0, t1, dt=1e-3, offset_front=0.0, offset_rear=0.0, assist=0.0):
    """Return (time, measured, model): dicts with the SIGNALS, 100 per second.
    offset_*: slip angle zero errors found by identify.fit.
    assist: a virtual driver adds assist * (yaw rate error) to the steering (rad per rad/s).
    0 = recorded steering only. With assist the yaw rate is pulled towards the measurement,
    so judge the model by the size of the correction, model["assist"] (deg), as well."""
    from .environment import Environment
    pick = slice(np.searchsorted(log["t"], t0), np.searchsorted(log["t"], t1))
    t = log["t"][pick] - log["t"][pick][0]
    f = {k: log[k][pick] for k in ("vx", "vy", "r", "ax", "ay", "az", "steer", "bank", "grade", "phi", "rpm")}
    gears = logged_gear(p, f)
    env = Environment(T_air=p.T_air, rho_air=p.rho_air)
    m = FourWheelModel(p, gear=int(gears[0]), env=env)
    s0 = m.initial_state(f["vx"][0])
    s0[VY], s0[R], s0[PHI] = f["vy"][0], f["r"][0], f["phi"][0]
    # Sensor zero errors: same slip at both axles = sideslip, the rest = steering
    beta0 = -offset_rear
    steer = f["steer"] + offset_front - offset_rear
    corrected = lambda now, s, at: at(steer) + assist * (at(f["r"]) - s[R])
    ax, az = lowpass(f["ax"], 3.0), lowpass(f["az"], 3.0)

    def driver(now, s):
        i = min(now / DT, len(t) - 1.001)
        j, w = int(i), i - int(i)
        at = lambda x: x[j] * (1 - w) + x[j + 1] * w
        m.gear = m.fixed_gear = int(gears[j])   # both: changes at once, as the log says
        # Road tilt is measured in car axes; the model wants world axes
        up_x, up_y = -math.tan(at(f["grade"])), math.tan(at(f["bank"]))
        c, sn = math.cos(s[PSI]), math.sin(s[PSI])
        env.slope_x, env.slope_y = up_x * c - up_y * sn, up_x * sn + up_y * c
        env.load_factor = at(az) / G * math.sqrt(1 + up_x ** 2 + up_y ** 2)
        v = max(s[VX], 1.0)
        force = p.mass * (at(ax) + 3.0 * (at(f["vx"]) - s[VX])) + 0.5 * p.rho_air * p.CdA * v * v + p.crr * p.mass * G
        # Closing the throttle already slows the car, at the rear wheels only; the brakes do the rest
        drag = p.engine_drag_nm * p.gear_ratios[m.gear - 1] * p.final_drive / p.tire_rear.radius / p.drivetrain_eff
        if force < -drag:
            return corrected(now, s, at), 0.0, -(force + drag) / p.max_brake_force
        full = m._gear_force(m.gear, v) / p.tire_rear.radius * p.drivetrain_eff   # it returns torque
        return corrected(now, s, at), min(1.0, (force + drag) / max(full + drag, 1.0)), 0.0

    out = m.simulate(driver, s0, t[-1], dt)
    step = int(round(DT / dt))
    model = {k: out[k][::step] for k in ("r", "ay", "beta", "phi", "vx", "steer")}
    n = min(len(t), len(model["r"]))
    model = {k: v[:n] for k, v in model.items()}
    model["ay"] = model["ay"] + G * np.sin(f["bank"][:n])   # a sensor also feels gravity on the banking
    measured = {"r": f["r"], "ay": f["ay"], "beta": np.arctan2(f["vy"], f["vx"]) + beta0, "phi": f["phi"], "vx": f["vx"]}
    measured = {k: v[:n] for k, v in measured.items()}
    model["assist"] = np.degrees(model.pop("steer") - steer[:n])
    measured["steer"] = np.degrees(steer[:n])
    unit = {"r": 180 / math.pi, "ay": 1 / G, "beta": 180 / math.pi, "phi": 180 / math.pi, "vx": 3.6, "assist": 1.0, "steer": 1.0}
    return t[:n] + t0, {k: v * unit[k] for k, v in measured.items()}, {k: v * unit[k] for k, v in model.items()}


def segments(log, length=15.0, v_min=12.0):
    """Start/end times of pieces of about `length` seconds or more. Pieces start while the car
    runs straight, because the slip state of the tires in mid-corner is not known."""
    ay = lowpass(log["ay"], 3.0)
    calm = np.convolve(np.abs(ay) < 1.0, np.ones(31), "same") > 30.5
    good = np.concatenate([[False], log["ok"] & (log["vx"] > v_min), [False]])
    edges = np.flatnonzero(np.diff(good.astype(int)))
    out = []
    for a, b in zip(edges[::2], edges[1::2]):
        starts = a + np.flatnonzero(calm[a:b])
        while len(starts):
            i = starts[0]
            later = starts[starts > i + length / DT]
            j = later[0] if len(later) else b - 1
            if (j - i) * DT > 5:
                out.append((log["t"][i], log["t"][j]))
            starts = later
    return out


def spin_time(measured, model, limit=8.0):
    """Index where the model has lost the real car (sideslip more than 8 deg off), or None.
    Recorded steering cannot catch a slide, so everything after that is meaningless."""
    lost = np.flatnonzero(np.abs(model["beta"] - measured["beta"]) > limit)
    return int(lost[0]) if len(lost) else None


def score(measured, model, skip=1.0):
    """For each signal: typical error (rms), size of the signal (rms) and explained share (R2).
    The first second is left out: the model starts with relaxed tires and suspension."""
    result = {}
    for k in SIGNALS:
        a, b = (lowpass(x, 5.0)[int(skip / DT):] for x in (measured[k], model[k]))
        result[k] = (np.sum((a - b) ** 2), np.sum((a - a.mean()) ** 2), len(a))
    return result
