"""Check ABS, TCS, ESP and the environment. Run:  py tests/test_controls.py"""
import dataclasses
import math
import sys
from pathlib import Path

import numpy as np

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))

from car_twin import VehicleParams, FourWheelModel, DriverAids, Environment, G  # noqa: E402
from car_twin.environment import GRASS, RAIL_STIFFNESS  # noqa: E402
from car_twin.fourwheel import VX  # noqa: E402
from car_twin.tire import slip_force  # noqa: E402

P = VehicleParams.from_json(ROOT / "cars" / "c63s_w205.json")
COUPE = VehicleParams.from_json(ROOT / "cars" / "c63s_coupe_c205.json")


def drive(driver, v, t_end, aids=True, env=None, stop=None, gear=None, p=P):
    m = FourWheelModel(p, gear=gear, env=env)
    d = DriverAids(m, abs=aids, tcs=aids, esp=aids)(driver)
    return m.simulate(d, m.initial_state(v), t_end, stop=stop)


def test_abs_stops_shorter_without_locking():
    slam = lambda t, s: (0, 0, 1)
    halt = lambda t, s: s[VX] < 0.2
    off, on = (drive(slam, 100 / 3.6, 6, a, stop=halt, gear=0) for a in (False, True))
    print(f"   100-0 km/h: {off['X'][-1]:.1f} m locked, {on['X'][-1]:.1f} m with ABS")
    assert on["X"][-1] < 0.95 * off["X"][-1]
    moving = on["vx"] > 5
    assert min(on["sx_" + w][moving].min() for w in ("FL", "FR", "RL", "RR")) > -0.35


def test_slip_control_stays_below_the_peak_of_the_tire():
    """More slip than at the peak only makes heat: no shorter stop, less steering."""
    for car in ("c63s_w205", "c63s_coupe_c205", "example_fs_car"):
        p = VehicleParams.from_json(ROOT / "cars" / f"{car}.json")
        peak = max((i / 1000 for i in range(10, 400)), key=lambda x: slip_force(x, 0.0, p.tire_front.Fz0, p.tire_front)[0])
        r = drive(lambda t, s: (0, 0, 1), 100 / 3.6, 1.5, gear=0, p=p)
        slip = -r["sx_FL"][500:].mean()
        print(f"   {car}: ABS holds {slip:.3f} slip, the tire peaks at {peak:.3f}")
        assert 0.6 * peak < slip < 0.95 * peak


def test_abs_on_snow_uses_the_available_grip():
    env = Environment(road_grip=0.3)
    r = drive(lambda t, s: (0, 0, 1), 50 / 3.6, 8, env=env, stop=lambda t, s: s[VX] < 0.2, gear=0)
    ideal = (50 / 3.6) ** 2 / (2 * 0.3 * P.tire_front.mu0 * P.tire_front.mu_x_scale * G)
    print(f"   50-0 km/h on snow: {r['X'][-1]:.1f} m, theoretical best {ideal:.1f} m")
    assert ideal * 0.97 < r["X"][-1] < ideal * 1.12


def test_abs_keeps_the_car_steerable():
    swerve = lambda t, s: (0.08 if t > 0.3 else 0, 0, 1)
    off, on = (drive(swerve, 100 / 3.6, 2.0, a, gear=0) for a in (False, True))
    print(f"   sideways after 2 s of braking and steering: {off['Y'][-1]:.1f} m locked, {on['Y'][-1]:.1f} m ABS")
    assert on["Y"][-1] > 3 * abs(off["Y"][-1]) and on["Y"][-1] > 3


def test_tcs_limits_wheelspin():
    floor = lambda t, s: (0, 1, 0)
    fast = lambda t, s: s[VX] > 60 / 3.6
    off, on = (drive(floor, 0, 8, a, stop=fast) for a in (False, True))
    print(f"   0-60 km/h: {off['t'][-1]:.2f} s wheelspin, {on['t'][-1]:.2f} s with TCS")
    assert on["t"][-1] < off["t"][-1] and off["sx_RL"].max() > 0.6
    assert on["sx_RL"].max() < 0.4 and on["sx_RL"][1000:].max() < 0.2


def test_full_throttle_in_a_corner():
    """The classic powerful rear-drive mistake: must spin without aids, must not with them."""
    d = lambda t, s: (0.10, 1.0 if t > 1 else 0.15, 0)
    off, on = (drive(d, 14.0, 4.0, a) for a in (False, True))
    print(f"   largest sideslip: {math.degrees(abs(off['beta']).max()):.0f} deg without, "
          f"{math.degrees(abs(on['beta']).max()):.0f} deg with aids")
    assert abs(off["beta"]).max() > math.radians(30) and abs(on["beta"]).max() < math.radians(10)


def sine_with_dwell(amplitude):
    def driver(t, s):
        f, t1 = 0.7, t - 0.5
        if t1 < 0 or t1 > 1 / f + 0.5:
            return 0, 0, 0
        if t1 >= 0.75 / f:
            t1 = max(0.75 / f, t1 - 0.5)
        return amplitude * math.sin(2 * math.pi * f * t1), 0, 0
    return driver, 0.5 + 1 / 0.7 + 0.5


def test_esp_sine_with_dwell():
    """Manoeuvre and limits of the legal ESP test (FMVSS 126 / UN R140): 80 km/h; yaw rate
    at most 35% of its peak 1 s after steering ends and 20% after 1.75 s; at least 1.83 m
    sideways 1.07 s after steering starts."""
    for deg in (6, 10, 15):
        d, end = sine_with_dwell(math.radians(deg))
        res = []
        for aids in (False, True):
            r = drive(d, 80 / 3.6, end + 1.8, aids, gear=0)
            peak = abs(r["r"][1500:int(end * 1000)]).max()
            late = [abs(r["r"][int((end + x) * 1000)]) / peak for x in (1.0, 1.75)]
            res.append((late[0] <= 0.35 and late[1] <= 0.20, late, abs(r["Y"][1570])))
        (ok_off, late_off, _), (ok_on, late_on, y) = res
        print(f"   {deg} deg: yaw left after 1 s {late_off[0]:.0%} without ESP, {late_on[0]:.0%} with; moved {y:.2f} m")
        assert ok_on and y >= 1.83
        assert not ok_off or deg < 10  # the test must be hard enough to need ESP


def test_aids_stay_out_of_normal_driving():
    d = lambda t, s: (0.03 * min(t, 1), 0.1 + 0.5 * (20 - s[VX]), 0)
    off, on = (drive(d, 20.0, 4.0, a) for a in (False, True))
    print(f"   steady corner at {on['ay'][-1] / G:.2f} g")
    assert on["brake"].max() == 0 and abs(on["r"][-1] - off["r"][-1]) < 1e-3


def test_air_density():
    # International Standard Atmosphere table values
    for h, T, rho in ((0, 15.0, 1.2250), (1000, 8.5, 1.1116), (2000, 2.0, 1.0065)):
        assert math.isclose(Environment(T_air=T, altitude=h).density, rho, rel_tol=1e-3)


def test_wind():
    def ax(v, **wind):
        m = FourWheelModel(P, gear=0, env=Environment(**wind))
        return m.derivatives(m.initial_state(v), (0, 0, 0))[1]
    assert math.isclose(ax(20, wind_x=-10)["F_drag"], ax(30)["F_drag"], rel_tol=1e-9)  # headwind
    assert math.isclose(ax(30, wind_x=10)["F_drag"], ax(20)["F_drag"], rel_tol=1e-9)   # tailwind
    assert ax(30, wind_y=10)["F_side"] > 0  # air moving left pushes the car left


def test_slopes():
    # Coasting uphill: gravity along the road, wheels included as extra inertia
    grade, v = 0.06, 25.0
    m = FourWheelModel(P, gear=0, env=Environment(slope_x=grade))
    r = m.simulate(lambda t, s: (0, 0, 0), m.initial_state(v), 2.0)
    v = r["vx"][-1]
    ang = math.atan(grade)
    J = 2 * P.wheel_inertia * (1 / P.tire_front.radius ** 2 + 1 / P.tire_rear.radius ** 2)
    F = P.mass * G * (math.sin(ang) + P.crr * math.cos(ang)) + 0.5 * m.env.density * P.CdA * v * v
    assert math.isclose(r["ax"][-1], -F / (P.mass + J), rel_tol=0.005), (r["ax"][-1], -F / (P.mass + J))


def test_terrain_with_a_constant_slope_is_a_sloped_plane():
    drive = lambda t, s: (0.03, 0.5, 0)  # noqa: E731
    plane = Environment(slope_x=0.06, slope_y=0.02)
    hill = Environment(terrain=lambda X, Y: (0.06, 0.02))
    a, b = (FourWheelModel(P, env=e).simulate(drive, FourWheelModel(P).initial_state(20.0), 3.0) for e in (plane, hill))
    assert abs(a["X"][-1] - b["X"][-1]) < 1e-9 and abs(a["Fz_FL"][-1] - b["Fz_FL"][-1]) < 1e-6


def test_car_gets_light_over_a_crest_and_heavy_in_a_dip():
    """On a parabola z = -x^2 / 2R the road pushes with m (g - v^2 / R) at the top."""
    radius, v = 400.0, 30.0
    total = {}
    for name, bend in (("flat", 0.0), ("crest", -1 / radius), ("dip", 1 / radius)):
        m = FourWheelModel(P, gear=0, env=Environment(terrain=lambda X, Y: (bend * X, 0.0)))
        s = m.initial_state(v)
        s[0] = -90.0
        r = m.simulate(lambda t, s: (0, 0, 0), s, 6.0, stop=lambda t, s: s[0] > 0)
        total[name] = sum(r[f"Fz_{w}"][-1] for w in ("FL", "FR", "RL", "RR")), r["vx"][-1]
    for name, sign in (("crest", -1), ("dip", 1)):
        load, speed = total[name]
        change, theory = load - total["flat"][0], sign * P.mass * speed ** 2 / radius
        print(f"   {name}: load changes {change / P.mass / G:+.3f} of the weight, theory {theory / P.mass / G:+.3f}")
        assert math.isclose(change, theory, rel_tol=0.03)


def test_height_is_paid_for_with_speed():
    """Rolling over a hill without air or rolling drag: v^2 / 2 + g h stays the same."""
    car = dataclasses.replace(P, CdA=0.0, ClA=0.0, crr=0.0)
    height, length = 8.0, 300.0
    k = 2 * math.pi / length
    m = FourWheelModel(car, gear=0, env=Environment(terrain=lambda X, Y: (height / 2 * k * math.sin(k * X), 0.0)))
    r = m.simulate(lambda t, s: (0, 0, 0), m.initial_state(25.0), 30.0, stop=lambda t, s: s[0] > length)
    J = 2 * P.wheel_inertia * (1 / P.tire_front.radius ** 2 + 1 / P.tire_rear.radius ** 2)
    top = int(np.argmin(r["vx"]))
    lost = 0.5 * (P.mass + J) * (25.0 ** 2 - r["vx"][top] ** 2)
    print(f"   top at {r['X'][top]:.0f} m: lost {lost / (P.mass * G * height):.3f} of m g h; back down at {r['vx'][-1]:.2f} m/s")
    assert abs(r["X"][top] - length / 2) < 3 and math.isclose(lost, P.mass * G * height, rel_tol=0.02)
    assert abs(r["vx"][-1] - 25.0) < 0.1


def crash(speed, angle, seconds, distance=3.0, car=COUPE):
    """Roll into a rail along X at Y = distance, at an angle (deg), hands off."""
    m = FourWheelModel(car, gear=0, env=Environment(barrier=lambda X, Y: (Y - distance, 0.0, -1.0)))
    s = m.initial_state(speed)
    s[2] = math.radians(angle)
    return m.simulate(lambda t, s: (0, 0, 0), s, seconds)


def test_rail_stops_a_car_head_on():
    v = 5.0
    r = crash(v, 90, 3.0, distance=10.0)
    front = r["Y"] + COUPE.a + COUPE.overhang_front - 10.0
    theory = v * math.sqrt(COUPE.mass / (2 * RAIL_STIFFNESS))      # a spring at each front corner
    print(f"   head-on at {v * 3.6:.0f} km/h: rail gives {front.max():.2f} m, theory {theory:.2f} m; bounces back at {-r['vx'][-1] * 3.6:.1f} km/h")
    assert math.isclose(front.max(), theory, rel_tol=0.08)
    assert 0.2 * v < -r["vx"][-1] < 0.45 * v                       # most of the energy stays in the steel


def test_rail_turns_the_car_along_the_road():
    """The standard barrier test: 1500 kg, 110 km/h, 20 deg (EN 1317 TB32). A tested N2 rail gave way by 1.3 m."""
    car = dataclasses.replace(COUPE, mass=1500.0)
    r = crash(110 / 3.6, 20, 1.2, car=car)
    speed = np.hypot(r["vx"], r["vy"])
    course = np.degrees(r["psi"] + np.arctan2(r["vy"], r["vx"]))
    corner = r["Y"] + (car.a + car.overhang_front) * np.sin(r["psi"]) + car.body_width / 2 * np.cos(r["psi"]) - 3.0
    print(f"   110 km/h at 20 deg: rail gives {corner.max():.2f} m, leaves at {course[-1]:.0f} deg with {speed[-1] * 3.6:.0f} km/h")
    assert 0.7 < corner.max() < 1.6 and -20 < course[-1] < 1 and 0.5 < speed[-1] / speed[0] < 0.95
    energy = 0.5 * car.mass * speed ** 2 + 0.5 * car.yaw_inertia * r["r"] ** 2
    assert (np.diff(energy[::50]) < 0.002 * energy[0]).all()       # a rail never adds energy to speak of


def test_brakes_hold_on_a_hill():
    m = FourWheelModel(P, gear=0, env=Environment(slope_x=0.15))
    r = m.simulate(lambda t, s: (0, 0, 0.5), m.initial_state(0.0), 6.0)
    print(f"   15% hill: settles {r['X'][-1] * 1000:.1f} mm, creep {abs(r['X'][-1] - r['X'][-2000]) * 1000:.3f} mm in 2 s")
    assert abs(r["X"][-1]) < 0.02 and abs(r["X"][-1] - r["X"][-2000]) < 1e-4
    r = m.simulate(lambda t, s: (0, 0, 0), m.initial_state(0.0), 2.0)
    assert r["X"][-1] < -1  # and rolls away without brakes


def test_sport_mode_allows_wheelspin_and_a_slide():
    """ESP Sport Handling: more slip than normal, less than with everything off."""
    spin, slide = {}, {}
    for mode in ("on", "sport", "off"):
        m = FourWheelModel(COUPE)
        aids = DriverAids(m, tcs=mode != "off", esp=mode != "off", sport=mode == "sport")
        r = m.simulate(aids(lambda t, s: (0, 1, 0)), m.initial_state(boost=0.0), 1.5)
        spin[mode] = r["sx_RL"][500:].max()
        m = FourWheelModel(COUPE, gear=2)
        aids = DriverAids(m, tcs=mode != "off", esp=mode != "off", sport=mode == "sport")
        r = m.simulate(aids(lambda t, s: (0.08, 0.2 if t < 1 else 1.0, 0)), m.initial_state(14.0), 3.0)
        slide[mode] = abs(np.degrees(r["beta"])).max()
    print("   wheelspin at launch: " + ", ".join(f"{k} {v:.2f}" for k, v in spin.items())
          + "; slide angle out of a corner: " + ", ".join(f"{k} {v:.0f} deg" for k, v in slide.items()))
    assert spin["on"] < 0.17 < 0.22 < spin["sport"] < 0.45 < spin["off"]
    assert slide["on"] < slide["sport"] - 2 and slide["sport"] < slide["off"]


def grass_stop(aids, kmh):
    """Mean deceleration (g) and stopping distance (m) on dry grass."""
    v = kmh / 3.6
    r = drive(lambda t, s: (0, 0, 1), v, 12, aids, env=Environment(ground=lambda X, Y: GRASS), gear=0,
              stop=lambda t, s: s[VX] < 0.2, p=COUPE)
    return v * v / (2 * G * r["X"][-1]), r["X"][-1]


def test_braking_on_grass_matches_measurements():
    """ABS on grass: 0.43 - 0.50 g (Bartlett & Wright, ARJ 18(3), 2008); GRASS is fitted to the middle.
    Not used in the fit: locked wheels from 40 km/h on short dry rye-grass, 17 m and 0.38 g (Cenek et al., Table 4)."""
    on, _ = grass_stop(True, 60)
    locked, metres = grass_stop(False, 40)
    print(f"   dry grass: ABS {on:.2f} g (measured 0.43 - 0.50), locked wheels {locked:.2f} g and {metres:.1f} m (0.38 g, 17 m)")
    assert 0.43 < on < 0.50 and 0.33 < locked < 0.43


def test_two_wheels_on_grass_pull_the_car_towards_the_road():
    """Each wheel feels the ground under it: braking with the left wheels on grass turns the car right."""
    split = Environment(ground=lambda X, Y: GRASS if Y > 0 else (1.0, 0.0))
    r = drive(lambda t, s: (0, 0, 0.6), 80 / 3.6, 0.5, False, env=split, gear=0, p=COUPE)
    assert r["r"][-1] < -0.05
    rolling = lambda env: drive(lambda t, s: (0, 0, 0), 20.0, 2.0, False, env=env, gear=0, p=COUPE)["vx"][-1]
    assert rolling(Environment(ground=lambda X, Y: GRASS)) < rolling(None) - 0.5   # grass also slows a rolling car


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
