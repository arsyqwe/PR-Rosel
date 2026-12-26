"""Check the four-wheel model against known physics. Run:  py tests/test_fourwheel.py

Every expected value is worked out independently of the model: closed-form results,
conservation of energy, symmetry, and the simpler bicycle model.
"""
import dataclasses
import math
import sys
from pathlib import Path

import numpy as np

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))

from car_twin import DriverAids, Environment, VehicleParams, FourWheelModel, simulate, G  # noqa: E402
from car_twin.environment import GRASS  # noqa: E402
from car_twin.fourwheel import SX, T_DISC, T_OIL, T_SURF, T_TIRE, VX, W, WHEELS  # noqa: E402
from car_twin.tire import lateral_force, slip_force  # noqa: E402

CARS = [VehicleParams.from_json(ROOT / "cars" / f) for f in ("c63s_w205.json", "example_fs_car.json")]
C63 = CARS[0]
COUPE = VehicleParams.from_json(ROOT / "cars" / "c63s_coupe_c205.json")


def close(a, b, rel, what=""):
    print(f"   {what}: sim {a:.5g}, expected {b:.5g}")
    assert math.isclose(a, b, rel_tol=rel), (what, a, b)


def plain(p):
    """The same car without wheel angles from suspension geometry, for closed-form checks."""
    names = [f"{n}_{e}" for n in ("camber", "camber_gain", "toe", "bump_steer") for e in ("front", "rear")]
    return dataclasses.replace(p, **dict.fromkeys(names, 0.0))


def speed_hold(v, steer):
    return lambda t, s: (steer(t) if callable(steer) else steer,
                         max(0.0, min(1.0, 0.1 + 1.0 * (v - s[VX]))), 0.0)


def test_parked_car_stays_put():
    for p in CARS:
        m = FourWheelModel(p, gear=0)
        r = m.simulate(lambda t, s: (0, 0, 0), m.initial_state(0.0), 2.0)
        assert abs(r["X"][-1]) < 1e-3 and abs(r["z"][-1]) < 1e-6
        close(sum(r["Fz_" + w][-1] for w in WHEELS), p.mass * G, 1e-6, "total load (N)")


def test_coastdown_includes_wheel_inertia():
    """Neutral coasting: (m + 4J/R^2) * dv/dt = -(drag + rolling resistance)."""
    for p in map(plain, CARS):
        m = FourWheelModel(p, gear=0)
        r = m.simulate(lambda t, s: (0, 0, 0), m.initial_state(30.0), 3.0)
        i = -500
        v = r["vx"][i]
        q = 0.5 * p.rho_air * v * v
        J = 2 * p.wheel_inertia * (1 / p.tire_front.radius ** 2 + 1 / p.tire_rear.radius ** 2)
        F = q * p.CdA + p.crr * (p.mass * G + q * p.ClA)
        close(r["ax"][i], -F / (p.mass + J), 0.005, "coastdown (m/s^2)")


def test_load_transfer_in_steady_braking_and_cornering():
    for p in CARS:
        m = FourWheelModel(p, gear=0)
        r = m.simulate(lambda t, s: (0, 0, 0.3), m.initial_state(35.0), 1.5)
        Fx = p.mass * r["ax"][-1] + r["F_drag"][-1]
        F_down = 0.5 * p.rho_air * p.ClA * r["vx"][-1] ** 2
        front = r["Fz_FL"][-1] + r["Fz_FR"][-1]
        close(front, p.mass * G * p.b / p.wheelbase + F_down * p.aero_balance_front
              - Fx * p.cg_height / p.wheelbase, 0.01, "front load, braking (N)")

        m = FourWheelModel(p)
        r = m.simulate(speed_hold(20.0, lambda t: 0.03 * min(t, 1)), m.initial_state(20.0), 5.0)
        # Per axle: link part (roll centre) + spring part; tires flex too, so three unknowns:
        # body roll and the load moved on each axle, from three linear equations.
        Fy = [sum(r[f"F{c}_{w}"][-1] * k for w in ws for c, k in (("y", cs), ("x", sn)))
              for ws, cs, sn in ((WHEELS[:2], math.cos(0.03), math.sin(0.03)), (WHEELS[2:], 1, 0))]
        K = (p.roll_stiffness * p.roll_stiff_front, p.roll_stiffness * (1 - p.roll_stiff_front))
        tw, hrc = (p.track_front, p.track_rear), (p.roll_centre_front, p.roll_centre_rear)
        kt = (p.tire_front.vertical_stiffness, p.tire_rear.vertical_stiffness)
        A, rhs = np.zeros((3, 3)), np.zeros(3)
        for i in (0, 1):  # dF*t = K*(phi - 2 dF/(kt t)) + Fy*h_rc
            A[i, 0], A[i, 1 + i], rhs[i] = -K[i], tw[i] + 2 * K[i] / (kt[i] * tw[i]), Fy[i] * hrc[i]
        A[2, 1:], rhs[2] = tw, sum(Fy) * p.cg_height
        phi, dF, dR = np.linalg.solve(A, rhs)
        close((r["Fz_FR"][-1] - r["Fz_FL"][-1]) / 2, dF, 0.01, "lateral transfer front (N)")
        close((r["Fz_RR"][-1] - r["Fz_RL"][-1]) / 2, dR, 0.01, "lateral transfer rear (N)")
        close(r["phi"][-1], phi, 0.01, "roll angle (rad)")


def test_steady_cornering_matches_linear_theory_and_bicycle_model():
    for p in map(plain, CARS):
        v, delta = 15.0, math.radians(0.3)
        m = FourWheelModel(p)
        r = m.simulate(speed_hold(v, delta), m.initial_state(v), 4.0)
        ve = r["vx"][-1]
        Fz = [r["Fz_" + w][-1] for w in WHEELS]
        Cf = sum(p.tire_front.cornering_stiffness(f) for f in Fz[:2])
        Cr = sum(p.tire_rear.cornering_stiffness(f) for f in Fz[2:])
        # Pneumatic trail: the side force acts behind the wheel centre
        a, b = p.a - p.tire_front.trail, p.b + p.tire_rear.trail
        K = p.mass / p.wheelbase * (b / Cf - a / Cr)
        close(r["r"][-1], ve * delta / (p.wheelbase + K * ve ** 2), 0.01, "yaw rate, linear theory (rad/s)")

        delta = 0.05  # clearly nonlinear, still below the limit
        # The bicycle model has no pneumatic trail, so compare without it
        p = dataclasses.replace(p, tire_front=dataclasses.replace(p.tire_front, trail=0.0),
                                tire_rear=dataclasses.replace(p.tire_rear, trail=0.0))
        m = FourWheelModel(p)
        a = m.simulate(speed_hold(v, delta), m.initial_state(v), 5.0)
        b = simulate(p, speed_hold(v, delta), [0, 0, 0, v, 0, 0], 5.0)
        close(a["ay"][-1] / G, b["ay"][-1] / G, 0.03, "lateral g, vs bicycle model")


def test_tire_force_limits_and_direction():
    t, Fz = C63.tire_rear, 5000.0
    rng = np.random.default_rng(1)
    for sx, sy in rng.uniform(-1, 1, (2000, 2)):
        fx, fy = slip_force(sx, sy, Fz, t)
        fx /= t.mu_x_scale
        assert math.hypot(fx, fy) <= t.mu(Fz) * Fz * (1 + 1e-12)
        assert abs(fx * sy - fy * sx) < 1e-6 * Fz and fx * sx + fy * sy > 0
    assert slip_force(0, 0.1, Fz, t)[1] == lateral_force(0.1, Fz, t)
    # Longitudinal slip costs cornering force, and grip falls beyond the peak
    assert slip_force(0.2, 0.05, Fz, t)[1] < 0.5 * slip_force(0, 0.05, Fz, t)[1]
    peak = max(slip_force(k, 0, Fz, t)[0] for k in np.linspace(0, 1, 500))
    close(peak, t.mu_x_scale * t.mu(Fz) * Fz, 1e-3, "peak force (N)")
    assert slip_force(1.0, 0, Fz, t)[0] < 0.9 * peak


def test_locked_wheels():
    """Full brakes with no ABS on ample brakes: wheels lock, deceleration = sliding friction."""
    p = dataclasses.replace(plain(C63), max_brake_force=40000.0)
    m = FourWheelModel(p, gear=0)
    # Steering while the front wheels are locked must hardly turn the car
    r = m.simulate(lambda t, s: (0.1 if t > 0.5 else 0.0, 0, 1.0), m.initial_state(30.0), 1.5)
    assert max(r["sx_" + w][-1] for w in WHEELS) < -0.95
    F = 0.0
    for i, w in enumerate(WHEELS):
        t = m.tires[i]
        F += t.mu_x_scale * lateral_force(1.0, r["Fz_" + w][499], t) * t.thermal_grip(r["Ts_" + w][499], r["T_" + w][499])
    close(p.mass * r["ax"][499] + r["F_drag"][499], -F, 0.01, "locked braking force (N)")
    grip = p.mass * G * 1.1
    assert abs(p.mass * r["ay"][-1]) < 0.15 * grip


def test_wheelspin_makes_launch_slower():
    """Full throttle lights up the rear tires; feeding the throttle in is quicker."""
    stop = lambda t, s: s[VX] >= 60 / 3.6
    m = FourWheelModel(C63)
    full = m.simulate(lambda t, s: (0, 1, 0), m.initial_state(), 8.0, stop=stop)
    m = FourWheelModel(C63)

    def careful(t, s):
        wR = s[W + 2] * C63.tire_rear.radius
        slip = (wR - s[VX]) / max(wR, 3.0)
        return 0.0, 0.5 + 5.0 * (0.12 - slip), 0.0

    good = m.simulate(careful, m.initial_state(), 8.0, stop=stop)
    print(f"   0-60 km/h: full throttle {full['t'][-1]:.2f} s, slip-controlled {good['t'][-1]:.2f} s")
    assert full["sx_RL"].max() > 0.5 and good["t"][-1] < full["t"][-1]


def test_gearbox_upshifts_despite_wheelspin():
    """Engine must not sit on the limiter because road speed lags the spinning wheels."""
    m = FourWheelModel(C63)
    r = m.simulate(lambda t, s: (0, 0.7, 0), m.initial_state(8.0), 3.0)
    assert r["gear"][-1] >= 2
    print(f"   time on limiter {np.sum(r['rpm'] > C63.redline_rpm) * 1e-3:.3f} s")
    assert np.sum(r["rpm"] > C63.redline_rpm) * 1e-3 < 0.05


def test_differential_locks_on_power_and_opens_on_overrun():
    """A locker: rear wheels turn at one speed under power, freely when the engine brakes."""
    base = dataclasses.replace(C63, diff_lock=1.0, diff_slip_speed=1.0)
    for name, p, throttle, locked in (("on power", dataclasses.replace(base, diff_lock_coast=0.0), 0.5, True),
                                      ("overrun, locker", dataclasses.replace(base, diff_lock_coast=0.0), 0.0, False),
                                      ("on power, open", dataclasses.replace(C63, diff_lock=0.0), 0.15, False)):
        m = FourWheelModel(p, gear=3)
        r = m.simulate(lambda t, s: (0.06, throttle, 0.0), m.initial_state(15.0), 2.0)
        apart = abs(r["w_RR"][-1] - r["w_RL"][-1])                     # rad/s
        free = r["r"][-1] * p.track_rear / p.tire_rear.radius          # rolling without slip in this turn
        print(f"   {name:18} wheels {apart:.2f} rad/s apart, rolling freely {free:.2f}")
        assert free > 0.8 and (apart < 0.35 * free if locked else apart > 0.7 * free), name
    # Without the new values nothing changes: the coast side follows diff_lock
    same = dataclasses.replace(C63, diff_lock_coast=C63.diff_lock)
    a, b = (FourWheelModel(p, gear=3).simulate(lambda t, s: (0.06, 0.0, 0.0), FourWheelModel(p).initial_state(15.0), 0.5)
            for p in (C63, same))
    assert np.array_equal(a["w_RL"], b["w_RL"])


def test_reverse_gear():
    """Reverses, steers the right way (left lock swings the nose right) and stops again."""
    m = FourWheelModel(C63, gear=-1)
    d = lambda t, s: (0.1 if t > 1 else 0, 0.2 if t < 3 else 0, 0 if t < 3 else 0.5)
    r = m.simulate(d, m.initial_state(), 6.0)
    print(f"   reversed {-r['X'].min():.1f} m, top speed {-r['vx'].min():.1f} m/s, heading {math.degrees(r['psi'][-1]):.0f} deg")
    assert r["vx"].min() < -2 and r["psi"][2900] < -0.02 and abs(r["vx"][-1]) < 0.01
    i = 1400  # slow: kinematic yaw rate v * steer / wheelbase
    close(r["r"][i], r["vx"][i] * math.tan(0.1) / C63.wheelbase, 0.15, "yaw rate in reverse (rad/s)")


def test_energy_is_conserved():
    """Power at the axle = change of kinetic energy + drag + rolling + tire sliding losses.
    Includes cornering on the full suspension geometry, so it also catches errors in the
    coupling terms, plus springs and dampers."""
    for p in (dataclasses.replace(c, ClA=0.0) for c in CARS):
        m = FourWheelModel(p, gear=2)
        r = m.simulate(lambda t, s: (0.03 * math.sin(3 * t), 0.8, 0.0), m.initial_state(20.0), 2.5, dt=5e-4)
        assert r["J_engine_axle"].min() > 0  # clutch closed throughout

        def E(i):
            e = 0.5 * p.mass * (r["vx"][i] ** 2 + r["vy"][i] ** 2) + 0.5 * p.yaw_inertia * r["r"][i] ** 2
            e += sum(0.5 * p.wheel_inertia * r["w_" + w][i] ** 2 for w in WHEELS)
            e += 0.5 * (m.m_sprung * r["dz"][i] ** 2 + p.roll_inertia * r["dphi"][i] ** 2 + p.pitch_inertia * r["dtheta"][i] ** 2)
            e += sum(0.5 * mu * r["dzu_" + w][i] ** 2 for mu, w in zip(m.mu, WHEELS)) + r["E_spring"][i]
            return e + 0.5 * r["J_engine_axle"][i] * ((r["w_RL"][i] + r["w_RR"][i]) / 2) ** 2

        integ = lambda y: float(np.sum((y[1:] + y[:-1]) / 2 * np.diff(r["t"])))
        lost = integ(r["F_drag"] * r["vx"] + r["P_roll"] + r["P_slip"] + r["P_lock"]
                     + r["P_damp"] - r["F_side"] * (r["vy"] + p.aero_side_x * r["r"]))
        close(E(-1) - E(0) + lost, integ(r["P_axle"]), 0.001, "energy (J)")


def test_left_right_symmetry():
    out = []
    for sign in (1, -1):
        m = FourWheelModel(C63)
        out.append(m.simulate(lambda t, s: (sign * 0.06, 0.4, 0), m.initial_state(20.0), 2.0))
    a, b = out
    assert np.allclose(a["Y"], -b["Y"], atol=1e-9) and np.allclose(a["Fz_FL"], b["Fz_FR"], atol=1e-6)


def test_time_step_is_small_enough():
    for p in CARS:
        res = []
        for dt in (1e-3, 2.5e-4):
            m = FourWheelModel(p, gear=2)
            r = m.simulate(lambda t, s: (0.05 if t > 0.5 else 0, 1.0, 0), m.initial_state(3.0), 2.0, dt=dt)
            res.append((r["vx"][-1], r["Y"][-1]))
        close(res[0][0], res[1][0], 0.005, "speed, dt 1 ms vs 0.25 ms")
        close(res[0][1], res[1][1], 0.01, "path, dt 1 ms vs 0.25 ms")


def test_tire_pressure_and_temperature():
    t = C63.tire_front
    # 240 kPa gauge at 20 degC -> (240+101.325) * 353.15/293.15 - 101.325 at 80 degC
    close(t.pressure(80.0), 309.86, 1e-3, "hot pressure (kPa)")
    assert t.thermal_grip(20.0) < t.thermal_grip(75.0) > t.thermal_grip(140.0)
    # Heating rate at speed, checked from the power balance
    m = FourWheelModel(plain(C63), gear=0)  # camber and toe would add scrub heat
    s = m.initial_state(30.0, T_tire=60.0)
    d, _ = m.derivatives(s, (0, 0, 0))
    heat = C63.crr * m.Fz0[0] * 30.0
    cool = (t.cool_base + t.cool_speed * 30.0) * (60.0 - C63.T_air)
    close(d[T_TIRE], heat / t.heat_capacity, 1e-6, "flexing heats the body (K/s)")
    close(d[T_SURF], -cool / t.surface_capacity, 1e-6, "air cools the surface (K/s)")
    s[T_SURF] = 80.0  # a hot surface passes heat on; none may get lost on the way
    d, _ = m.derivatives(s, (0, 0, 0))
    total = d[T_TIRE] * t.heat_capacity + d[T_SURF] * t.surface_capacity
    close(total, heat - (t.cool_base + t.cool_speed * 30.0) * (80.0 - C63.T_air), 1e-6, "heat balance (W)")
    # Sliding heats the driven tires more than the free-rolling ones
    m = FourWheelModel(C63)
    r = m.simulate(lambda t, s: (0, 1, 0), m.initial_state(0, T_tire=40.0), 3.0)
    assert r["Ts_RL"][-1] > r["Ts_FL"][-1] + 1


def test_oil_temperature_and_ram_air_cooling():
    """Equal engine power: the oil settles at T_air + heat / cooling(v), so speed cools."""
    m = FourWheelModel(C63, gear=4)
    rate = {}
    for v in (40.0, 60.0):
        s = m.initial_state(v, T_oil=110.0)
        d, info = m.derivatives(s, (0, 1, 0))
        hA = C63.oil_cool_base + C63.oil_cool_speed * v
        friction = C63.oil_friction_share * C63.engine_drag_nm * info["rpm"] * 2 * math.pi / 60
        close(d[T_OIL], (C63.oil_heat_fraction * info["P_engine"] + friction - hA * 90.0) / C63.oil_heat_capacity,
              1e-9, f"oil heating at {v * 3.6:.0f} km/h (K/s)")
        rate[v] = hA
    assert rate[60.0] > rate[40.0]
    hot, cold = (m.derivatives(m.initial_state(50, T_oil=T), (0, 1, 0))[1]["P_engine"] for T in (140.0, 100.0))
    assert hot < cold


def test_cruising_oil_stays_in_the_range_owners_report():
    """W205 C 63 owners read 78 to 100 degC on the road (forums.mbclub.co.uk, thread 301610)."""
    env = Environment(T_air=15.0)
    for kmh, throttle in ((50, 0.05), (120, 0.15), (200, 0.4)):
        rate = {}
        for T in (78.0, 100.0):
            m = FourWheelModel(COUPE, env=env)
            r = m.simulate(lambda t, s: (0, throttle + 0.3 * (kmh / 3.6 - s[VX]), 0), m.initial_state(kmh / 3.6, T_oil=T), 3.0)
            rate[T] = r["T_oil"][-1] - r["T_oil"][-1001]
        assert rate[78.0] > 0 > rate[100.0], f"{kmh} km/h: {rate}"


def test_tire_warm_up_matches_a_measured_tire():
    """235/40 R19, 5400 N, 23 degC air (Chalmers 2024, see examples/tire_warmup.py)."""
    car = dataclasses.replace(plain(COUPE), mass=4 * 5400 / 9.81, weight_front=0.5, crr=5.95e-3)
    m = FourWheelModel(car, env=Environment(T_air=23.0), gear=0)

    def rate(T, kmh):
        """Heating of the body once the thin surface has settled (its rate is linear in its temperature)."""
        s = m.initial_state(kmh / 3.6, T_tire=T)
        a = m.derivatives(s, (0, 0, 0))[0][T_SURF]
        s[T_SURF] += 1.0
        b = m.derivatives(s, (0, 0, 0))[0][T_SURF]
        s[T_SURF] += a / (a - b) - 1.0
        return m.derivatives(s, (0, 0, 0))[0][T_TIRE]

    # Drum at 80 km/h: 29.5 to 34.0 degC in 100 s, 38.8 to 40.5 degC in 100 s
    close(rate(31.8, 80), 0.045, 0.10, "warming at 32 degC (K/s)")
    close(rate(39.7, 80), 0.017, 0.20, "warming at 40 degC (K/s)")
    # On a car at constant speed the tire settled at 42.7 and 46.6 degC: not used in the fit
    for kmh, T in ((80, 42.7), (105, 46.6)):
        assert rate(T - 3, kmh) > 0 > rate(T + 3, kmh), f"{kmh} km/h"


def hold(kmh):
    return lambda t, s: (0, max(0.0, min(1.0, 0.1 + 0.3 * (kmh / 3.6 - s[VX]))), 0)


def oil_minutes(kmh, start, end=80.0):
    """Minutes to warm the oil at a steady speed, from the heating rate at a few oil temperatures."""
    temps = np.linspace(start, end, 5)
    rate = []
    for T in temps:
        m = FourWheelModel(COUPE, env=Environment(T_air=start))
        r = m.simulate(hold(kmh), m.initial_state(kmh / 3.6, T_oil=T), 2.0)
        rate.append((r["T_oil"][-1] - r["T_oil"][1000]) / (r["t"][-1] - r["t"][1000]))
    assert min(rate) > 0, rate
    return float(np.trapezoid(1 / np.array(rate), temps)) / 60


def test_oil_warms_up_in_minutes():
    """City traffic, another petrol car: oil warm after about 10 min in summer and 14 min in winter
    (SAE 2005-01-3896, read second-hand). oil_friction_share is fitted to the summer figure only."""
    summer, winter = oil_minutes(50, 20.0), oil_minutes(50, 0.0)
    print(f"   oil to 80 degC at 50 km/h: {summer:.1f} min from 20 degC (measured about 10), {winter:.1f} min from 0 degC (about 14)")
    assert 8 < summer < 12 and 11 < winter < 17


def test_cruising_uses_a_high_gear():
    """EPA road-load data: 29.6 engine rpm per mph in 7th gear, on 285/30 R19 tires. Ours are 285/30 R20,
    one inch (25.4 mm) larger in diameter, so they turn slower by the ratio of the unloaded sizes."""
    r = FourWheelModel(COUPE).simulate(hold(120), FourWheelModel(COUPE).initial_state(120 / 3.6), 4.0)
    assert r["gear"][-1] == 7
    size = (19 * 25.4 + 2 * 85.5) / (20 * 25.4 + 2 * 85.5)
    close(r["rpm"][-1], 29.6 * size * r["vx"][-1] * 3.6 / 1.609344, 0.02, "engine speed at 120 km/h (rpm)")
    for kmh in (30, 50, 80, 100, 160):
        m = FourWheelModel(COUPE)
        r = m.simulate(hold(kmh), m.initial_state(kmh / 3.6), 6.0)
        shifts = np.count_nonzero(np.diff(r["gear"][1000:]))
        print(f"   {kmh} km/h: gear {r['gear'][-1]:.0f}, {r['rpm'][-1]:.0f} rpm")
        assert shifts <= 1 and r["rpm"][-1] > 1000 and (r["rpm"][-1] < 2600 or r["gear"][-1] == 7)   # 7 is the top gear


def test_turbo_lag_in_one_gear():
    """The lag comes from another engine (GM 2.7 turbo: 90% of peak torque after 1.93 s at 1500 rpm), nothing is
    fitted to this car. Measured, C 63 S estate, 60-100 km/h: 3.5 s in 4th, 5.4 s in 5th gear (auto.ae listing)."""
    def sprint(gear, car):
        m = FourWheelModel(car, gear=gear)
        go = hold(60)
        r = m.simulate(DriverAids(m)(lambda t, s: go(t, s) if t < 3 else (0, 1, 0)), m.initial_state(60 / 3.6, boost=0.0), 12.0,
                       stop=lambda t, s: t > 3.05 and s[VX] >= 100 / 3.6)
        return r["t"][-1] - 3.0
    no_lag = dataclasses.replace(COUPE, turbo_lag=0.0)
    for gear, real, tol in ((4, 3.5, 0.05), (5, 5.4, 0.10)):
        t, instant = sprint(gear, COUPE), sprint(gear, no_lag)
        print(f"   gear {gear}, 60-100 km/h: {t:.2f} s with lag, {instant:.2f} s without, measured {real}")
        assert abs(t / real - 1) < tol and abs(t - real) < abs(instant - real)


def test_brake_heat_and_fade():
    """What the car loses in kinetic energy arrives in the discs (plus tires, air and pads); hot discs brake less."""
    m = FourWheelModel(COUPE, gear=0)
    s0 = m.initial_state(150 / 3.6)
    r = m.simulate(lambda t, s: (0, 0, 0.25), s0, 12.0, stop=lambda t, s: s[VX] < 1.0)
    heat = sum(c * (r["Td_" + w][-1] - r["Td_" + w][0]) for w, c in
               zip(WHEELS, (COUPE.disc_capacity_front,) * 2 + (COUPE.disc_capacity_rear,) * 2))
    motion = 0.5 * COUPE.mass * (150 / 3.6) ** 2
    print(f"   150-0 km/h: discs {r['Td_FL'][-1]:.0f} / {r['Td_RL'][-1]:.0f} degC, {100 * heat / motion:.0f}% of the kinetic energy")
    assert 0.75 < heat / motion < 0.95
    slow = {}
    for T in (300.0, 700.0):
        s = m.initial_state(100 / 3.6)
        s[T_DISC:T_DISC + 4] = T
        q = m.simulate(lambda t, s: (0, 0, 0.25), s, 1.0)
        slow[T] = s[VX] - q["vx"][-1]
        assert m.derivatives(s, (0, 0, 0))[0][T_DISC] < 0     # air cools it
    assert slow[700.0] < 0.75 * slow[300.0]


def test_pedal_beyond_its_stop_is_full_throttle():
    """A speed controller may ask for more than 1; the gearbox must treat that as 1."""
    gears = []
    for full in (1.0, 7.0):
        m = FourWheelModel(COUPE)
        gears.append(m.simulate(lambda t, s: (0, full if t < 1 else 0.1, 0), m.initial_state(15.0), 6.0)["gear"])
    assert np.array_equal(*gears)


def test_rolling_starts_with_the_automatic():
    """Car and Driver figures for the C 63 S, read second-hand (0-60-time.com). Nothing is fitted to them: the reaction
    time is the middle of 0.3 - 0.6 s (US patent 10641683), two gears at a time as W204 C 63 owners report."""
    def sprint(v0, v1, car):
        m, go = FourWheelModel(car), hold(v0 * 1.609344)
        r = m.simulate(DriverAids(m)(lambda t, s: go(t, s) if t < 3 else (0, 1, 0)), m.initial_state(v0 * 0.44704, boost=0.0),
                       12.0, stop=lambda t, s: t > 3.05 and s[VX] >= v1 * 0.44704)
        return r["t"][-1] - 3.0, [int(g) for g in dict.fromkeys(r["gear"][2900:])]
    instant = dataclasses.replace(COUPE, kickdown_delay=0.0, downshift_step=9)
    for v0, v1, real in ((30, 50, 1.9), (50, 70, 2.9)):
        (t, gears), (t0, _) = sprint(v0, v1, COUPE), sprint(v0, v1, instant)
        print(f"   {v0}-{v1} mph: {t:.2f} s through gears {gears}, {t0:.2f} s with an instant gearbox, measured {real}")
        assert abs(t / real - 1) < 0.12 and abs(t - real) < abs(t0 - real)


def test_full_throttle_kicks_down_and_braking_holds_the_gear():
    cruise = hold(80)
    m = FourWheelModel(COUPE)
    r = m.simulate(lambda t, s: cruise(t, s) if t < 2 else (0, 1, 0), m.initial_state(80 / 3.6), 5.0)
    best = FourWheelModel(COUPE)
    q = best.simulate(lambda t, s: (0, 1, 0), best.initial_state(80 / 3.6), 3.0)
    lost = (np.argmax(q["vx"] > 110 / 3.6) - (np.argmax(r["vx"] > 110 / 3.6) - 2000)) / -1000
    print(f"   80-110 km/h from cruising: gear {r['gear'][1990]:.0f} -> {r['gear'][3500]:.0f}, {lost:.2f} s later than in the right gear")
    assert r["gear"][2700] < r["gear"][1990] and 0 < lost < 1.0
    # Braking for a corner after full throttle must not change up
    m = FourWheelModel(COUPE)
    r = m.simulate(lambda t, s: (0, 1, 0) if t < 3 else (0, 0, 0.3), m.initial_state(20.0), 5.0)
    assert r["gear"][3000:].max() <= r["gear"][2999]


def test_car_does_not_spring_back_after_a_hard_stop():
    """A tire can store no more than its deflection at the peak force: sliding on does not wind it up further."""
    t = COUPE.tire_front
    room = t.peak_slip() / t.slip_stiffness_x * t.relax_length           # m
    for v, gear, aids in ((-6.0, -1, True), (8.0, 1, True), (15.0, 1, False)):
        m = FourWheelModel(COUPE, gear=gear)
        driver = lambda t, s: (0, 0, min(1.0, 4 * t))
        r = m.simulate(DriverAids(m)(driver) if aids else driver, m.initial_state(v), abs(v) / 9 + 2.0)
        forward = r["vx"] * np.sign(v)
        stop = int(np.argmax(forward <= 0))
        back, limit = -forward[stop:].min(), math.sqrt(2 * np.abs(r["ax"][:stop]).max() * room)
        moving = np.nonzero(np.abs(r["vx"]) > 0.05)[0][-1]
        print(f"   {v * 3.6:.0f} km/h, aids {aids}: springs back at {back:.2f} m/s (limit {limit:.2f}), at rest after {r['t'][moving] - r['t'][stop]:.2f} s")
        assert back < limit
        assert r["t"][moving] - r["t"][stop] < 1.0


def test_gear_change_does_not_brake_the_car():
    """While the clutch is open the car rolls: only drag and rolling resistance slow it down."""
    m = FourWheelModel(COUPE)
    r = m.simulate(DriverAids(m)(lambda t, s: (0, min(1.0, 4 * t), 0)), m.initial_state(0.0, boost=0.0), 5.0)
    change = np.nonzero(np.diff(r["gear"]))[0]
    assert len(change) >= 2
    for k in change:
        coasting = (r["F_drag"][k] + COUPE.crr * COUPE.mass * G) / COUPE.mass
        low = r["ax"][k - 150:k + 400].min()
        print(f"   {r['gear'][k]:.0f} -> {r['gear'][k + 1]:.0f}: {r['ax'][k - 150]:.1f} m/s^2 before, lowest {low:.1f}, rolling free {-coasting:.1f}")
        assert low > -coasting - 1.0   # the freed wheels spring back against their tires once, for 0.02 s


def test_selector_from_reverse_to_drive_with_the_throttle_held():
    """The automatic needs a moment to let go and take up again, and the push then grows smoothly."""
    m = FourWheelModel(COUPE, gear=-1)
    def driver(t, s):
        if t >= 1.0:
            m.fixed_gear = None
        return 0, 0.2 * min(1.0, 4 * t), 0
    r = m.simulate(DriverAids(m)(driver), m.initial_state(0.0, boost=0.0), 3.0)
    ax, jerk = r["ax"], np.abs(r["ax"][20:] - r["ax"][:-20]) / 0.02
    print(f"   {ax[990]:.1f} -> {ax[1900]:.1f} m/s^2, at most {jerk[990:].max():.0f} m/s^3")
    assert r["gear"][990] == -1 and r["gear"][-1] == 1
    assert ax[990] < -0.5 and ax[1900] > 0.5
    assert 0.3 < r["t"][1000 + np.argmax(ax[1000:] > 0.5)] - 1.0 < 0.8
    assert jerk[990:].max() < 60


def test_sliding_tire_keeps_its_grip_when_hot():
    """A summer tire braked at 70 km/h kept 80% of its peak force at 79% slip (examples/road_tire_shape.py), with all the
    heat of that slide in it. A longer slide may cost a little more, but the grip must not collapse."""
    def braking(v, abs_on):
        m = FourWheelModel(COUPE)
        r = m.simulate(DriverAids(m, abs=abs_on, tcs=False, esp=False)(lambda t, s: (0, 0, 1)), m.initial_state(v), 9.0,
                       stop=lambda t, s: s[VX] < 0.3)
        return v * v / (2 * r["X"][-1]), r["Ts_FL"].max()
    for v in (100 / 3.6, 130 / 3.6):
        (locked, hot), (best, _) = braking(v, False), braking(v, True)
        print(f"   {v * 3.6:.0f}-0 km/h: locked wheels brake {100 * locked / best:.0f}% as hard as ABS, surface up to {hot:.0f} degC")
        assert 0.70 < locked / best < 0.85


def test_spinning_wheel_is_cooled_by_its_own_speed():
    """The cooling was measured on a drum: the tire turned and the car stood still."""
    def lost(vx, wheel_speed):
        m = FourWheelModel(plain(C63), gear=0)
        rate = []
        for T_air in (20.0, 0.0):                    # same sliding heat, only the air differs
            m.env.T_air = T_air
            s = m.initial_state(vx, T_tire=80.0)
            s[W + 2] = wheel_speed / C63.tire_rear.radius
            rate.append(m.derivatives(s, (0, 0, 0))[0][T_SURF + 2] * C63.tire_rear.surface_capacity)
        return (rate[0] - rate[1]) / 20.0
    rolling = lost(25.0, 25.0)
    close(rolling, 14.4 + 1.44 * 25.0, 1e-6, "cooling while rolling at 90 km/h (W/K)")
    close(lost(0.0, 25.0), rolling, 1e-6, "cooling while spinning on the spot (W/K)")
    close(lost(25.0, 0.0), rolling, 1e-6, "cooling of a locked wheel (W/K)")


def test_wheelspin_on_grass_does_not_cook_the_tire():
    """Soft ground shears itself, so most of the heat stays there: far less than the lower grip alone would explain."""
    def heating(ground):
        m = FourWheelModel(COUPE)
        if ground:
            m.env.ground = lambda X, Y: ground
        s = m.initial_state(10.0, T_tire=m.env.T_air)   # no cooling at air temperature
        s[W + 2] = s[W + 3] = 20.0 / COUPE.tire_rear.radius
        s[SX + 2] = s[SX + 3] = 0.5
        d, info = m.derivatives(s, (0, 0, 0))
        return d[T_SURF + 2] / info["Fx_RL"]            # per newton
    road, grass = heating(None), heating(GRASS)
    print(f"   surface heating per kN: road {1000 * road:.2f}, grass {1000 * grass:.2f} K/s")
    assert 0 < grass < 0.5 * road


def test_corner_heats_the_surface_long_before_the_body():
    """On a track car the surface swings by 15 to 25 K from corner to corner, while the inner liner
    drifts by a few K per km (Stefanelli et al., Vehicles 2024, 6, 1637-1647, figure 9)."""
    m = FourWheelModel(COUPE, gear=3)
    r = m.simulate(speed_hold(25.0, lambda t: 0.055 * min(t, 1.0) if t < 5 else 0.0), m.initial_state(25.0, T_tire=65.0), 11.0)
    surface, body = r["Ts_FR"], r["T_FR"]
    print(f"   surface {surface[0]:.0f} -> {surface[5000]:.0f} -> {surface[-1]:.0f} degC, body {body[0]:.0f} -> {body[-1]:.0f}")
    assert 8 < surface[5000] - surface[0] < 40      # heats up in the corner ...
    assert surface[-1] < surface[5000] - 5          # ... and cools down on the straight
    assert abs(body[-1] - body[0]) < 3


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
