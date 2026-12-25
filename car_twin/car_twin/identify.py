"""Parameter identification: find tire values that explain a driving log.

Uses measured slip angles, wheel speeds, accelerations and yaw rate, so no simulation is needed:
the forces on the front and rear axle follow from Newton's laws, and the tire curves are fitted
to them. Works on any log with the channels listed in revs.py. Needs scipy.
"""
import dataclasses

import numpy as np

from .params import VehicleParams, G
from .revs import DT, lowpass

# name: (start, low, high)
UNKNOWNS = {
    "B_front": (15.0, 3.0, 60.0), "mu_front": (1.2, 0.6, 2.5),
    "B_rear": (15.0, 3.0, 60.0), "mu_rear": (1.2, 0.6, 2.5),
    "mu_x_rear": (1.0, 0.5, 3.0),     # rear driving/braking grip relative to cornering grip
    "slip_x_rear": (1.0, 0.3, 4.0),   # rear driving/braking stiffness relative to cornering stiffness
    "cg_height": (0.45, 0.2, 0.9),    # seen through load transfer: rear grip when slowing or driving
    "yaw_inertia": (1500.0, 500.0, 6000.0),
    "offset_front": (0.0, -0.03, 0.03), "offset_rear": (0.0, -0.03, 0.03),  # sensor zero errors (rad)
    # Rolling radius against the car file, its growth at 30 m/s, and how much of the tire's
    # squash under load shortens it. Slip is a few percent, so these small effects matter.
    "radius_RL": (1.0, 0.8, 1.2), "radius_RR": (1.0, 0.8, 1.2),
    "radius_growth": (0.0, -0.05, 0.05), "radius_load": (0.3, -2.0, 3.0),
}


def lateral_force_array(alpha, Fz, B, C, E, mu0, mu_load_sens, Fz0):
    """tire.lateral_force for whole arrays."""
    Fz = np.maximum(Fz, 0.0)
    D = np.maximum(mu0 * (1 + mu_load_sens * (Fz - Fz0) / Fz0), 0.1) * Fz
    x = B * alpha
    return D * np.sin(C * np.arctan(x - E * (x - np.arctan(x))))


def prepare(log, p: VehicleParams, cutoff_hz=3.0, v_min=15.0):
    """Slip angles, axle loads and accelerations at the useful moments of one log (10 per second).
    The axle loads use the measured vertical acceleration (dips and crests)."""
    # Moments near a gap in the data are left out: the filter smears them
    gap = ~log["ok"] | ~np.isfinite(log["w_RL"]) | ~np.isfinite(log["w_RR"])
    ok = np.convolve(gap, np.ones(51), "same") < 0.5
    filled = {k: np.interp(log["t"], log["t"][np.isfinite(log[k])], log[k][np.isfinite(log[k])])
              for k in ("vx", "vy", "r", "ax", "ay", "az", "steer", "brake", "phi", "w_RL", "w_RR")}
    f = {k: lowpass(v, cutoff_hz) for k, v in filled.items()}
    vx = np.maximum(f["vx"], 1.0)
    keep = np.flatnonzero(ok & (f["vx"] > v_min))[::10]
    # Tire force lags behind the slip angle by the relaxation length
    lagged = lambda slip, tire: slip - tire.relax_length_y / vx * np.gradient(slip, DT)
    roll_slip = np.gradient(f["phi"], DT) / vx            # times the CG height: rolling drags the tires sideways
    d = {"alpha_f": lagged(f["steer"] - np.arctan((f["vy"] + p.a * f["r"]) / vx), p.tire_front),
         "alpha_r": lagged(-np.arctan((f["vy"] - p.b * f["r"]) / vx), p.tire_rear),
         "roll_slip_f": lagged(roll_slip, p.tire_front), "roll_slip_r": lagged(roll_slip, p.tire_rear),
         "Fx": p.mass * f["ax"] + 0.5 * p.rho_air * p.CdA * vx ** 2, "rdot": np.gradient(f["r"], DT), **f}
    return {k: v[keep] for k, v in d.items()}


def axle_forces(d, p, q):
    """Modelled sideways force (body axes) of the front and rear axle, the driving force,
    and the yaw moment of unequal driving forces left and right."""
    # The tires push at road level, so pushing against the air shifts load to the rear as well
    shift_x, weight = d["Fx"] * q["cg_height"] / p.wheelbase, p.mass * d["az"] / p.wheelbase
    lift = 0.5 * p.rho_air * p.ClA * d["vx"] ** 2
    Fz_f = weight * p.b + lift * p.aero_balance_front - shift_x
    Fz_r = weight * p.a + lift * (1 - p.aero_balance_front) + shift_x
    roll = p.mass * d["ay"] * q["cg_height"]

    # Rear: each wheel has its own load and measured slip
    t, Fy_r, Fx_r, turning = p.tire_rear, 0.0, 0.0, 0.0
    static = p.mass * G * p.a / p.wheelbase / 2
    for wheel, y in (("RL", p.track_rear / 2), ("RR", -p.track_rear / 2)):
        Fz = Fz_r / 2 - np.sign(y) * roll * (1 - p.roll_stiff_front) / p.track_rear
        radius = (t.radius * q["radius_" + wheel] * (1 + q["radius_growth"] * (d["vx"] / 30.0) ** 2)
                  - q["radius_load"] * (Fz - static) / t.vertical_stiffness)
        # The model divides by the faster of the two speeds; so does this
        rim, ground = d["w_" + wheel] * radius, d["vx"] - y * d["r"]
        sx = q["slip_x_rear"] * (rim - ground) / np.maximum(rim, ground)
        # In a turn the inner wheel is slower, so the same sideways motion is more slip
        sy = (d["alpha_r"] + q["offset_rear"] - q["cg_height"] * d["roll_slip_r"]) * d["vx"] / np.maximum(rim, ground)
        s = np.hypot(sx, sy) + 1e-9
        F = lateral_force_array(s, Fz, q["B_rear"], t.C, t.E, q["mu_rear"], t.mu_load_sens, t.Fz0)
        push = q["mu_x_rear"] * F * sx / s
        Fy_r, Fx_r, turning = Fy_r + F * sy / s, Fx_r + push, turning - y * push

    # Front: the brakes there supply what the rear wheels do not
    t = p.tire_front
    Fx_f = np.where(d["brake"] > 0.01, np.minimum(d["Fx"] - Fx_r, 0.0), 0.0)
    shift = roll * p.roll_stiff_front / p.track_front
    alpha = d["alpha_f"] + q["offset_front"] - q["cg_height"] * d["roll_slip_f"]
    slower = lambda side: d["vx"] / (d["vx"] + side * p.track_front / 2 * d["r"])
    left, right = (lateral_force_array(alpha * slower(side), Fz_f / 2 + side * shift, q["B_front"], t.C, t.E,
                                       q["mu_front"], t.mu_load_sens, t.Fz0) for side in (-1, 1))
    used = Fx_f / (t.mu_x_scale * q["mu_front"] * np.maximum(Fz_f, 1.0))
    left_over = np.sqrt(np.clip(1 - used ** 2, 0.05, 1))
    Fy = (left + right) * left_over
    turning = turning + (left - right) * left_over * np.sin(d["steer"]) * p.track_front / 2
    # The front wheels also slow the car: rolling drag, spinning them up, part of the side force when steered
    spin_up = 2 * (p.wheel_inertia or 0.0) / t.radius ** 2 * d["ax"]
    return (Fy * np.cos(d["steer"]) + Fx_f * np.sin(d["steer"]), Fy_r,
            Fx_r - p.crr * Fz_f - spin_up - Fy * np.sin(d["steer"]), turning)


def residuals(d, p, q):
    """Errors in lateral acceleration, in yaw acceleration (as m/s^2 at the axles) and, off the
    brakes, in forward acceleration."""
    Ff, Fr, Fx, turning = axle_forces(d, p, q)
    return ((Ff + Fr) / p.mass - d["ay"],
            (p.a * Ff - p.b * Fr + turning - q["yaw_inertia"] * d["rdot"]) / (p.mass * p.wheelbase / 2),
            np.where(d["brake"] > 0.01, 0.0, (Fx - d["Fx"]) / p.mass))


def fit(datasets, p: VehicleParams, fixed=None):
    """Fit UNKNOWNS to one or more prepared logs. Returns (values, info)."""
    from scipy.optimize import least_squares
    fixed = fixed or {}
    names = [n for n in UNKNOWNS if n not in fixed]
    d = {k: np.concatenate([x[k] for x in datasets]) for k in datasets[0]}
    start, low, high = np.array([UNKNOWNS[n] for n in names]).T
    size = np.maximum(np.abs(start), 0.01)
    # soft_l1: kerbs and other odd moments count less
    sol = least_squares(lambda x: np.concatenate(residuals(d, p, {**fixed, **dict(zip(names, x * size))})),
                        start / size, bounds=(low / size, high / size), loss="soft_l1", f_scale=0.5)
    q = {**fixed, **dict(zip(names, sol.x * size))}
    rms = [float(np.sqrt(np.mean(e ** 2))) for e in residuals(d, p, q)]
    return q, {"rms_ay": rms[0], "rms_yaw": rms[1], "rms_ax": rms[2],
               "at_limit": [n for n, x, lo, hi in zip(names, sol.x * size, low, high)
                            if min(x - lo, hi - x) < 1e-3 * (hi - lo)], "points": len(d["ay"])}


def apply(p: VehicleParams, q) -> VehicleParams:
    """The car with the fitted values filled in."""
    return dataclasses.replace(
        p, yaw_inertia=q["yaw_inertia"], cg_height=q["cg_height"],
        tire_front=dataclasses.replace(p.tire_front, B=q["B_front"], mu0=q["mu_front"]),
        tire_rear=dataclasses.replace(p.tire_rear, B=q["B_rear"], mu0=q["mu_rear"],
                                      mu_x_scale=q["mu_x_rear"], slip_stiffness_x=q["slip_x_rear"],
                                      radius=p.tire_rear.radius * (q["radius_RL"] + q["radius_RR"]) / 2))
