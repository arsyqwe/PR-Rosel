"""Vehicle model: nonlinear single-track ("bicycle") model with 4-wheel loads.

Degrees of freedom (planar, 3 DOF): longitudinal, lateral and yaw.
State vector:  [X, Y, psi, vx, vy, r]
    X, Y   position in the world frame (m)
    psi    heading (rad)
    vx, vy velocity in the car (body) frame (m/s)
    r      yaw rate (rad/s)

Each axle's force is the sum of a left and a right tire evaluated at its own
vertical load, so longitudinal/lateral load transfer, aero downforce and tire
load sensitivity all affect handling.
"""
import math
import numpy as np

from .params import VehicleParams, G
from .tire import combined_force

V_MIN = 0.5  # m/s, avoids dividing by ~0 in slip angles at standstill


def drive_force(vx: float, throttle: float, p: VehicleParams):
    """Tractive force at the rear wheels (N), choosing the best gear (ideal shifting)."""
    best_F, best_gear, best_rpm = 0.0, 1, 0.0
    wheel_rpm = max(vx, 0.0) / p.tire_rear.radius * 60.0 / (2.0 * math.pi)
    for i, ratio in enumerate(p.gear_ratios, start=1):
        rpm = wheel_rpm * ratio * p.final_drive
        if rpm > p.redline_rpm:
            continue
        # Below launch_rpm the clutch slips and the engine runs at launch_rpm
        rpm_eval = max(rpm, p.launch_rpm, p.torque_curve_rpm[0])
        torque = float(np.interp(rpm_eval, p.torque_curve_rpm, p.torque_curve_nm))
        F = torque * ratio * p.final_drive * p.drivetrain_eff / p.tire_rear.radius
        if F > best_F:
            best_F, best_gear, best_rpm = F, i, rpm
    return throttle * best_F, best_gear, best_rpm


def derivatives(state, inputs, p: VehicleParams):
    """Return d(state)/dt and a dict of internal signals for plotting."""
    X, Y, psi, vx, vy, r = state
    steer, throttle, brake = inputs
    m, a, b, L, h = p.mass, p.a, p.b, p.wheelbase, p.cg_height
    v_safe = max(vx, V_MIN)

    # --- Aero and resistance -------------------------------------------------
    q = 0.5 * p.rho_air * vx * vx
    F_drag = q * p.CdA
    F_down = q * p.ClA

    # --- Longitudinal force demands ---------------------------------------------
    F_drive, gear, rpm = drive_force(vx, throttle, p)
    F_brake = brake * p.max_brake_force if vx > 0.1 else 0.0
    Fx_dem_f = -F_brake * p.brake_bias_front
    Fx_dem_r = F_drive - F_brake * (1.0 - p.brake_bias_front)

    # --- Slip angles (rad) -------------------------------------------------------
    alpha_f = steer - math.atan2(vy + a * r, v_safe)
    alpha_r = -math.atan2(vy - b * r, v_safe)
    cs, sn = math.cos(steer), math.sin(steer)

    Fz_total = m * G + F_down
    F_roll = p.crr * Fz_total if vx > 0.1 else 0.0

    # --- Vertical loads and tire forces ----------------------------------------
    # Load transfer depends on the tire forces, which depend on the loads. Iterate
    # until both agree. (Using the *demanded* force instead overestimates the
    # transfer whenever the tires cannot deliver it.) Converges fast: each pass
    # shrinks the error by about mu*h/L.
    Fx_tires, Fy_tires = 0.0, m * vx * r
    for _ in range(30):
        # Drag is assumed to act at CG height, so only tire forces transfer load.
        dFz_long = Fx_tires * h / L                 # + when accelerating -> rear gains load
        Fz_f = m * G * b / L + F_down * p.aero_balance_front - dFz_long
        Fz_f = max(0.0, min(Fz_total, Fz_f))
        Fz_r = Fz_total - Fz_f
        # Left turn (Fy > 0) moves load to the right-hand tires; at most all of it.
        dFz_f = Fy_tires * h * p.roll_stiff_front / p.track_front
        dFz_r = Fy_tires * h * (1.0 - p.roll_stiff_front) / p.track_rear
        dFz_f = max(-Fz_f / 2, min(Fz_f / 2, dFz_f))
        dFz_r = max(-Fz_r / 2, min(Fz_r / 2, dFz_r))
        Fz = {"FL": Fz_f / 2 - dFz_f, "FR": Fz_f / 2 + dFz_f,
              "RL": Fz_r / 2 - dFz_r, "RR": Fz_r / 2 + dFz_r}

        # Tire forces (wheel frame), summed per axle
        Fx_f = Fy_f = Fx_r = Fy_r = 0.0
        for corner in ("FL", "FR"):
            fx, fy = combined_force(alpha_f, Fz[corner], Fx_dem_f / 2, p.tire_front)
            Fx_f += fx
            Fy_f += fy
        for corner in ("RL", "RR"):
            fx, fy = combined_force(alpha_r, Fz[corner], Fx_dem_r / 2, p.tire_rear)
            Fx_r += fx
            Fy_r += fy

        # Front forces rotated into the body frame by the steer angle
        Fxb_f = Fx_f * cs - Fy_f * sn
        Fyb_f = Fx_f * sn + Fy_f * cs
        Fx_new, Fy_new = Fxb_f + Fx_r - F_roll, Fyb_f + Fy_r
        done = abs(Fx_new - Fx_tires) + abs(Fy_new - Fy_tires) < 1e-6 * m * G
        Fx_tires, Fy_tires = Fx_new, Fy_new
        if done:
            break

    # --- Equations of motion (Newton-Euler in a rotating body frame) -------------
    Fx_body = Fxb_f + Fx_r - F_drag - F_roll
    Fy_body = Fyb_f + Fy_r
    Mz = a * Fyb_f - b * Fy_r

    dvx = Fx_body / m + vy * r
    dvy = Fy_body / m - vx * r
    dr = Mz / p.yaw_inertia
    dX = vx * math.cos(psi) - vy * math.sin(psi)
    dY = vx * math.sin(psi) + vy * math.cos(psi)

    info = {
        "ax": Fx_body / m, "ay": Fy_body / m,
        "alpha_f": alpha_f, "alpha_r": alpha_r,
        "beta": math.atan2(vy, v_safe),
        "Fy_f": Fy_f, "Fy_r": Fy_r, "Fx_f": Fx_f, "Fx_r": Fx_r,
        "Fz_FL": Fz["FL"], "Fz_FR": Fz["FR"], "Fz_RL": Fz["RL"], "Fz_RR": Fz["RR"],
        "F_drive_demand": F_drive, "gear": gear, "rpm": rpm, "F_drag": F_drag,
    }
    return np.array([dX, dY, r, dvx, dvy, dr]), info
