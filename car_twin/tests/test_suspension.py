"""Check suspension, bumps, geometry and steering torque. Run:  py tests/test_suspension.py"""
import dataclasses
import math
import sys
from pathlib import Path

import numpy as np

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))

from car_twin import VehicleParams, FourWheelModel, Environment, rough_road, G  # noqa: E402
from car_twin.fourwheel import DZU, PHI, VX, WHEELS, ZU  # noqa: E402

P = VehicleParams.from_json(ROOT / "cars" / "c63s_w205.json")
COAST = lambda t, s: (0, 0, 0)


def test_car_follows_the_road_height():
    m = FourWheelModel(P, gear=0, env=Environment(road_height=lambda X, Y: 0.05))
    r = m.simulate(COAST, m.initial_state(0.0), 4.0)
    assert abs(r["z"][-1] - 0.05) < 1e-4 and abs(r["theta"][-1]) < 1e-4


def test_bumps_match_quarter_car_theory():
    """Sine road with wavelength = wheelbase, so all wheels move together: a front/rear
    symmetric car is then exactly the textbook quarter car, solvable by hand."""
    p = dataclasses.replace(
        P, weight_front=0.5, spring_rear=P.spring_front, damper_rear=P.damper_front,
        unsprung_rear=P.unsprung_front, CdA=0.0, crr=0.0, tire_rear=P.tire_front,
        **dict.fromkeys(("camber_front", "camber_rear", "camber_gain_front", "camber_gain_rear", "toe_front",
                         "toe_rear", "bump_steer_front", "bump_steer_rear"), 0.0))
    amp, lam = 0.002, p.wheelbase
    k, c, kt, mu = p.spring_front, p.damper_front, p.tire_front.vertical_stiffness, p.unsprung_front
    ms = p.mass / 4 - mu
    for f in (1.5, 4.0, 11.0):  # below, between and near the wheel-hop resonance
        env = Environment(road_height=lambda X, Y: amp * math.sin(2 * math.pi * X / lam))
        m = FourWheelModel(p, gear=0, env=env)
        r = m.simulate(COAST, m.initial_state(f * lam), 4.0)
        w = 2j * math.pi * f
        A = np.array([[ms * w ** 2 + c * w + k, -(c * w + k)], [-(c * w + k), mu * w ** 2 + c * w + k + kt]])
        zs, zu = np.linalg.solve(A, [0, kt * amp])
        last = slice(-int(2000 / f), None)
        half = lambda y: (y[last].max() - y[last].min()) / 2
        for name, sim, exact in (("body", half(r["z"]), abs(zs)), ("wheel", half(r["zu_FL"]), abs(zu)),
                                 ("load", half(r["Fz_FL"]), abs(kt * (amp - zu)))):
            print(f"   {f} Hz {name}: sim {sim:.5g}, theory {exact:.5g}")
            assert math.isclose(sim, exact, rel_tol=0.02)


def test_rough_road_has_the_standard_roughness():
    """ISO 8608 class B: PSD = 64e-6 m^3 at 0.1 cycles/m, falling with n^-2."""
    h = rough_road("B", seed=3)
    x = np.arange(0, 2000, 0.05)
    for y in (0.0, 0.8):
        z = np.array([h(X, y) for X in x])
        exact = math.sqrt(64e-6 * 0.1 ** 2 * (50 - 0.4))  # integral of the PSD over the band
        print(f"   RMS height {z.std() * 1000:.2f} mm, standard {exact * 1000:.2f} mm")
        assert math.isclose(z.std(), exact, rel_tol=0.25)


def test_rough_road_shakes_wheel_loads_but_not_the_mean():
    out = {}
    for cls in ("A", "C"):
        m = FourWheelModel(P, env=Environment(road_height=rough_road(cls, seed=1)))
        r = m.simulate(lambda t, s: (0, 0.1 + 0.5 * (25 - s[VX]), 0), m.initial_state(25.0), 5.0)
        total = sum(r["Fz_" + w] for w in WHEELS)
        out[cls] = r["Fz_FL"].std()
        assert math.isclose(total[1000:].mean(), P.mass * G, rel_tol=0.02)
    print(f"   front wheel load variation: class A {out['A']:.0f} N, class C {out['C']:.0f} N")
    assert 3 < out["C"] / out["A"] < 5  # C is 4x rougher in height


def corner(p, steer=0.04, v=20.0, t=4.0):
    m = FourWheelModel(p)
    return m.simulate(lambda t, s: (steer * min(t, 1), 0.1 + 0.5 * (v - s[VX]), 0), m.initial_state(v), t)


def test_roll_centre_reduces_roll_not_load_transfer():
    low, high = (corner(dataclasses.replace(P, roll_centre_front=h, roll_centre_rear=h)) for h in (0.0, P.cg_height))
    tr = lambda r: (r["Fz_FR"] + r["Fz_RR"] - r["Fz_FL"] - r["Fz_RL"])[-1] / r["ay"][-1]
    print(f"   roll {math.degrees(low['phi'][-1]):.2f} deg with roll centre on the ground, "
          f"{math.degrees(high['phi'][-1]):.2f} deg at CG height")
    assert math.isclose(tr(low), tr(high), rel_tol=0.02)
    assert high["phi"][-1] < 0.35 * low["phi"][-1]  # what is left is tire flex


def test_anti_dive_reduces_nose_dip():
    none = dataclasses.replace(P, anti_dive=0.0, anti_lift=0.0)
    dip = []
    for p in (none, P):
        m = FourWheelModel(p, gear=0)
        r = m.simulate(lambda t, s: (0, 0, 0.3), m.initial_state(30.0), 1.5)
        dip.append(r["theta"][-1])
        front = r["Fz_FL"][-1] + r["Fz_FR"][-1]
        Fx = p.mass * r["ax"][-1] + r["F_drag"][-1]
        assert math.isclose(front, p.mass * G * p.b / p.wheelbase - Fx * p.cg_height / p.wheelbase, rel_tol=0.01)
    print(f"   nose dip {math.degrees(dip[0]):.2f} deg without, {math.degrees(dip[1]):.2f} deg with")
    assert 0 < dip[1] < 0.8 * dip[0]


def test_wheel_angles_have_the_right_sign():
    m = FourWheelModel(P, gear=0)
    s = m.initial_state(20.0)
    # Bump on both front wheels: more negative camber
    s[ZU:ZU + 2] = 0.03
    _, i = m.derivatives(s, (0, 0, 0))
    assert math.isclose(i["camber_FL"], P.camber_front + 0.03 * P.camber_gain_front)
    # Body rolling right (left turn): right wheel loses negative camber relative to the road
    s = m.initial_state(20.0)
    s[PHI] = 0.03
    _, i = m.derivatives(s, (0, 0, 0))
    assert i["camber_FR"] > P.camber_front > i["camber_FL"]
    # Straight ahead, left and right camber and toe forces cancel
    r = m.simulate(COAST, m.initial_state(20.0), 3.0)
    assert abs(r["Y"][-1]) < 1e-9


def test_negative_camber_helps_the_outer_wheel():
    def max_ay(c):
        p = dataclasses.replace(P, camber_front=c, camber_rear=c)
        m = FourWheelModel(p)
        r = m.simulate(lambda t, s: (0.03 * t, 0.2 + 0.5 * (20 - s[VX]), 0), m.initial_state(20.0), 5.5)
        return r["ay"].max() / G
    pos, neg = max_ay(math.radians(2)), max_ay(math.radians(-2))
    print(f"   max lateral: +2 deg {pos:.3f} g, -2 deg {neg:.3f} g")
    assert neg > pos


def test_ackermann_points_both_front_wheels_at_one_centre():
    """At walking pace the tires roll without fighting each other: the car turns on the
    circle R = L / tan(steer) and full Ackermann scrubs less than parallel wheels."""
    drag = []
    for ack in (0.0, 1.0):
        p = dataclasses.replace(P, ackermann=ack, crr=0.0, toe_front=0.0, toe_rear=0.0)
        m = FourWheelModel(p, gear=0)
        s = m.initial_state(3.0)
        r = m.simulate(lambda t, s: (0.5 * min(t, 1), 0, 0), s, 2.0)
        drag.append(3.0 - r["vx"][-1])
        if ack:
            assert math.isclose(r["r"][-1] / r["vx"][-1], math.tan(0.5) / p.wheelbase, rel_tol=0.03)
    print(f"   speed lost to scrub: parallel {drag[0]:.2f} m/s, Ackermann {drag[1]:.2f} m/s")
    assert drag[1] < drag[0]


def test_steering_torque_builds_then_fades():
    """The self-aligning torque drops before the front tires reach their limit: the
    'light steering' that warns a driver. Fixed gear: a shift would jolt the car at the limit."""
    m = FourWheelModel(P, gear=2)
    r = m.simulate(lambda t, s: (0.03 * t, 0.2 + 0.5 * (20 - s[VX]), 0), m.initial_state(20.0), 5.0)
    i, j = int(np.argmax(r["steer_torque"])), int(np.argmax(r["ay"]))
    print(f"   torque peaks at {r['ay'][i] / G:.2f} g ({r['steer_torque'][i]:.0f} Nm before power assist), grip at {r['ay'][j] / G:.2f} g")
    assert i < j and r["steer_torque"][j] < 0.95 * r["steer_torque"][i]


def test_crosswind_turns_the_car_downwind():
    m = FourWheelModel(P, gear=0, env=Environment(wind_y=15.0))
    d, i = m.derivatives(m.initial_state(35.0), (0, 0, 0))
    assert i["F_side"] > 0 and math.isclose(d[5], P.aero_side_x * i["F_side"] / P.yaw_inertia, rel_tol=1e-6)


def test_time_step_on_a_rough_road():
    res = []
    for dt in (1e-3, 2.5e-4):
        m = FourWheelModel(P, gear=0, env=Environment(road_height=rough_road("C", seed=2)))
        r = m.simulate(COAST, m.initial_state(25.0), 1.5, dt=dt)
        res.append(r["Fz_FL"].std())
    print(f"   wheel load variation {res[0]:.1f} N at 1 ms, {res[1]:.1f} N at 0.25 ms")
    assert math.isclose(*res, rel_tol=0.01)


if __name__ == "__main__":
    tests = [v for k, v in dict(globals()).items() if k.startswith("test_")]
    failed = 0
    for fn in tests:
        try:
            fn()
            print(f"PASS {fn.__name__}")
        except AssertionError as e:
            failed += 1
            print(f"FAIL {fn.__name__}: {e}")
    print(f"{len(tests) - failed} of {len(tests)} tests passed")
    sys.exit(1 if failed else 0)
