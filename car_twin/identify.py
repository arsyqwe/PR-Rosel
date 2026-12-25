"""Parameter identification: find tire values that explain a driving log.

Uses measured slip angles, accelerations and yaw rate, so no simulation is needed:
the sideways forces of the front and rear axle follow from Newton's laws, and the tire
curves are fitted to them. Works on any log with the channels listed in revs.py.
Needs scipy.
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
    "yaw_inertia": (1500.0, 500.0, 6000.0),
    "offset_front": (0.0, -0.03, 0.03), "offset_rear": (0.0, -0.03, 0.03),  # sensor zero errors (rad)
}


def lateral_force_array(alpha, Fz, B, C, E, mu0, mu_load_sens, Fz0):
    """tire.lateral_force for whole arrays."""
    Fz = np.maximum(Fz, 0.0)
    D = np.maximum(mu0 * (1 + mu_load_sens * (Fz - Fz0) / Fz0), 0.1) * Fz
    x = B * alpha
    return D * np.sin(C * np.arctan(x - E * (x - np.arctan(x))))


def prepare(log, p: VehicleParams, cutoff_hz=3.0, v_min=12.0):
    """Slip angles, wheel loads and accelerations at the useful moments of one log (10 per second)."""
    f = {k: lowpass(v, cutoff_hz) for k, v in log.items() if k not in ("t", "ok")}
    vx = np.maximum(f["vx"], 1.0)
    Fx = p.mass * f["ax"] + 0.5 * p.rho_air * p.CdA * vx ** 2
    front = np.where(Fx < 0, p.brake_bias_front, 0.0)     # brakes on both axles, drive at the rear
    lift = 0.5 * p.rho_air * p.ClA * vx ** 2
    shift = p.mass * f["ax"] * p.cg_height / p.wheelbase
    down = (p.mass * G * p.b / p.wheelbase - shift + lift * p.aero_balance_front,
            p.mass * G * p.a / p.wheelbase + shift + lift * (1 - p.aero_balance_front))
    roll_moment = p.mass * f["ay"] * p.cg_height
    transfer = (roll_moment * p.roll_stiff_front / p.track_front,
                roll_moment * (1 - p.roll_stiff_front) / p.track_rear)
    # Moments near a gap in the data are left out: the filter smears them
    ok = np.convolve(~log["ok"], np.ones(101), "same") == 0
    keep = np.flatnonzero(ok & (f["vx"] > v_min))[::10]
    d = {"alpha_f": f["steer"] - np.arctan((f["vy"] + p.a * f["r"]) / vx),
         "alpha_r": -np.arctan((f["vy"] - p.b * f["r"]) / vx),
         "Fzl_f": down[0] / 2 - transfer[0], "Fzr_f": down[0] / 2 + transfer[0],
         "Fzl_r": down[1] / 2 - transfer[1], "Fzr_r": down[1] / 2 + transfer[1],
         "Fx_f": Fx * front, "Fx_r": Fx * (1 - front), "steer": f["steer"],
         "ay": f["ay"], "rdot": np.gradient(f["r"], DT), "vx": f["vx"]}
    return {k: v[keep] for k, v in d.items()}


def axle_forces(d, p, q):
    """Modelled sideways force (body axes) of the front and rear axle."""
    out = []
    for axle, tire in (("front", p.tire_front), ("rear", p.tire_rear)):
        a = axle[0]
        alpha = d["alpha_" + a] + q["offset_" + axle]
        Fz = d[f"Fzl_{a}"] + d[f"Fzr_{a}"]
        Fy = sum(lateral_force_array(alpha, d[f"Fz{side}_{a}"], q["B_" + axle], tire.C, tire.E,
                                     q["mu_" + axle], tire.mu_load_sens, tire.Fz0) for side in "lr")
        # Braking or driving uses up part of the grip (friction ellipse)
        mu_x = q["mu_x_rear"] if a == "r" else tire.mu_x_scale
        used = d["Fx_" + a] / (mu_x * q["mu_" + axle] * np.maximum(Fz, 1.0))
        out.append(Fy * np.sqrt(np.clip(1 - used ** 2, 0.05, 1)))
    out[0] = out[0] * np.cos(d["steer"]) + d["Fx_f"] * np.sin(d["steer"])
    return out


def residuals(d, p, q):
    """Errors in lateral acceleration and in yaw acceleration (as m/s^2 at the axles)."""
    Ff, Fr = axle_forces(d, p, q)
    return ((Ff + Fr) / p.mass - d["ay"],
            (p.a * Ff - p.b * Fr - q["yaw_inertia"] * d["rdot"]) / (p.mass * p.wheelbase / 2))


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
    e_ay, e_yaw = residuals(d, p, q)
    return q, {"rms_ay": float(np.sqrt(np.mean(e_ay ** 2))), "rms_yaw": float(np.sqrt(np.mean(e_yaw ** 2))),
               "at_limit": [n for n, x, lo, hi in zip(names, sol.x * size, low, high)
                            if min(x - lo, hi - x) < 1e-3 * (hi - lo)], "points": len(d["ay"])}


def apply(p: VehicleParams, q) -> VehicleParams:
    """The car with the fitted values filled in."""
    return dataclasses.replace(
        p, yaw_inertia=q["yaw_inertia"],
        tire_front=dataclasses.replace(p.tire_front, B=q["B_front"], mu0=q["mu_front"]),
        tire_rear=dataclasses.replace(p.tire_rear, B=q["B_rear"], mu0=q["mu_rear"],
                                      mu_x_scale=q["mu_x_rear"]))
