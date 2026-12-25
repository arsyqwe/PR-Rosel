"""Check the simulation against known physics. Run:  py tests/test_validation.py

A digital twin is only as good as its validation. These tests compare the
nonlinear model with closed-form results where those are exact.
"""
import math
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))

from car_twin import VehicleParams, simulate, G  # noqa: E402

P = VehicleParams.from_json(ROOT / "cars" / "example_fs_car.json")


def test_straight_line_stays_straight():
    res = simulate(P, lambda t, s: (0.0, 0.3, 0.0), [0, 0, 0, 10, 0, 0], t_end=3.0)
    assert abs(res["Y"][-1]) < 1e-9 and abs(res["r"][-1]) < 1e-9


def test_coastdown_matches_drag_and_rolling_resistance():
    """With no inputs, initial deceleration = (drag + rolling resistance) / m."""
    v = 25.0
    res = simulate(P, lambda t, s: (0.0, 0.0, 0.0), [0, 0, 0, v, 0, 0], t_end=0.0)
    q = 0.5 * P.rho_air * v * v
    expected = -(q * P.CdA + P.crr * (P.mass * G + q * P.ClA)) / P.mass
    assert math.isclose(res["ax"][0], expected, rel_tol=1e-6), (res["ax"][0], expected)


def test_linear_steady_state_yaw_gain():
    """Small steer, constant speed: yaw rate must match the linear bicycle model
    r = v*delta / (L + K*v^2), with understeer gradient K = m/L * (b/Cf - a/Cr)."""
    v, delta = 15.0, math.radians(0.3)

    def driver(t, s):  # simple speed-hold so the car does not slow down
        return delta, max(0.0, min(1.0, 0.2 + 2.0 * (v - s[3]))), 0.0

    res = simulate(P, driver, [0, 0, 0, v, 0, 0], t_end=4.0)
    v_end = res["vx"][-1]
    q = 0.5 * P.rho_air * v_end ** 2
    dFz = q * P.CdA * P.cg_height / P.wheelbase  # thrust at the road vs drag at CG height
    Fz_f = (P.mass * G * P.b / P.wheelbase + q * P.ClA * P.aero_balance_front - dFz) / 2
    Fz_r = (P.mass * G * P.a / P.wheelbase + q * P.ClA * (1 - P.aero_balance_front) + dFz) / 2
    Cf = 2 * P.tire_front.cornering_stiffness(Fz_f)
    Cr = 2 * P.tire_rear.cornering_stiffness(Fz_r)
    K = P.mass / P.wheelbase * (P.b / Cf - P.a / Cr)
    r_expected = v_end * delta / (P.wheelbase + K * v_end ** 2)
    err = abs(res["r"][-1] - r_expected) / r_expected
    print(f"   yaw rate sim {res['r'][-1]:.5f} vs theory {r_expected:.5f} rad/s  (error {err:.2%})")
    assert err < 0.005


def test_launch_load_transfer_matches_actual_acceleration():
    """The rear axle load must follow from the acceleration the tires really deliver,
    also when the engine demands far more than the tires can transmit."""
    p = VehicleParams.from_json(ROOT / "cars" / "c63s_w205.json")
    res = simulate(p, lambda t, s: (0.0, 1.0, 0.0), [0, 0, 0, 5, 0, 0], t_end=0.0)
    assert res["F_drive_demand"][0] > 1.5 * res["Fx_r"][0]  # really is traction-limited
    Fx = p.mass * res["ax"][0] + res["F_drag"][0]
    expected = p.mass * G * p.a / p.wheelbase + Fx * p.cg_height / p.wheelbase
    assert math.isclose(res["Fz_RL"][0] + res["Fz_RR"][0], expected, rel_tol=1e-4)


if __name__ == "__main__":
    tests = [v for k, v in dict(globals()).items() if k.startswith("test_")]
    for fn in tests:
        fn()
        print(f"PASS {fn.__name__}")
    print(f"{len(tests)} tests passed")
