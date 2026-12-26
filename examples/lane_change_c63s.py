"""How fast does the C 63 S get through a severe double lane change (ISO 3888-1) without touching a cone?
Run:  py examples/lane_change_c63s.py

auto motor und sport measured 144.0 km/h for the coupe (test of 18 November 2016). No value of the car file was
fitted to that figure. Track: ISO 3888-1:1999. Assumptions: the 3.5 m offset is taken between the lane centres, the
speed is held through the course, and the magazine's course and way of timing are not published, so this is a rough check.
Result so far: the driver, not only the car, sets the limit, so no conclusion about the car can be drawn.
The driver knows the course. For each speed a search looks for the line and the steering gains that leave most room.
"""
import math
import sys
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

import numpy as np

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))
from car_twin import VehicleParams, FourWheelModel, DriverAids  # noqa: E402
from car_twin.fourwheel import PSI, VX, X, Y  # noqa: E402

P = VehicleParams.from_json(ROOT / "cars" / "c63s_coupe_c205.json")
OFFSET, MEASURED = 3.5, 144.0
LANES = ((0.0, 15.0, 0.0, 1.1), (45.0, 70.0, OFFSET, 1.2), (95.0, 125.0, 0.0, 1.3))   # from, to, centre, share of car width
START = -20.0
MAX_STEER_RATE = math.radians(800.0) / P.steering_ratio   # at the road wheels; a fast driver (judgement)
# Line and driver: start and length of both swerves, how far over, preview time, gain, damping by heading
FIRST = np.array([14.0, 34.0, 68.0, 34.0, 3.4, 0.25, 0.05, 0.6])
SPREAD = np.array([4.0, 5.0, 4.0, 5.0, 0.25, 0.08, 0.02, 0.2])


def line(x, q):
    """Wanted Y and curvature at x."""
    y = bend = 0.0
    for begin, length, side in ((q[0], q[1], q[4]), (q[2], q[3], -q[4])):
        u = min(max((x - begin) / length, 0.0), 1.0)
        y += side * u ** 3 * (10 - 15 * u + 6 * u * u)
        bend += side * (60 * u - 180 * u * u + 120 * u ** 3) / length ** 2
    return y, bend


def overlap(r):
    """How far (m) the body reaches past the cones at worst; negative = room left."""
    front, rear, half = P.a + P.overhang_front, -P.b - P.overhang_rear, P.body_width / 2
    c, s, worst = np.cos(r["psi"]), np.sin(r["psi"]), -9.0
    for cx in (front, 0.0, rear):
        for cy in (half, -half):
            x, y = r["X"] + cx * c - cy * s, r["Y"] + cx * s + cy * c
            for begin, end, centre, share in LANES:
                on = (x >= begin) & (x <= end)
                if not on.any():
                    return 9.0
                worst = max(worst, float(np.max(np.abs(y[on] - centre))) - (share * P.body_width + 0.25) / 2)
    return worst


def drive(job):
    kmh, sport, q = job
    v, dt = kmh / 3.6, 2e-3
    m = FourWheelModel(P)
    aids = DriverAids(m, sport=sport)
    keep = [0.0]

    def driver(t, s):
        ahead = s[X] + s[VX] * q[5]
        y, bend = line(ahead, q)
        want = bend * (P.wheelbase + aids.understeer * s[VX] ** 2)
        want += q[6] * (y - s[Y] - s[VX] * q[5] * math.sin(s[PSI])) * q[7] / 0.6
        keep[0] += min(max(want - keep[0], -MAX_STEER_RATE * dt), MAX_STEER_RATE * dt)
        return keep[0], min(max(0.25 + 0.5 * (v - s[VX]), 0.0), 1.0), 0.0
    s = m.initial_state(v)
    s[X] = START
    r = m.simulate(aids(driver), s, 160.0 / v + 1.5, dt, stop=lambda t, s: s[X] > 130.0 or abs(s[Y]) > 12.0)
    return overlap(r), float(np.max(np.abs(r["ay"]))) / 9.81, float(np.degrees(np.max(np.abs(r["beta"])))), 3.6 * float(r["vx"][-1])


def best_line(pool, kmh, sport, rounds=9, size=18):
    rng, mean, spread, best = np.random.default_rng(1), FIRST.copy(), SPREAD.copy(), None
    for _ in range(rounds):
        tries = [mean] + [np.maximum(mean + spread * rng.standard_normal(len(mean)), 0.01) for _ in range(size - 1)]
        done = sorted(zip(pool.map(drive, [(kmh, sport, q) for q in tries]), range(size)))
        if best is None or done[0][0][0] < best[0]:
            best = done[0][0]
        if best[0] < -0.02:
            break
        good = np.array([tries[i] for _, i in done[:5]])
        mean, spread = good.mean(0), 0.5 * spread + 0.5 * (good.std(0) + 0.02 * SPREAD)
    return best


if __name__ == "__main__":
    modes = {"ESP": False, "ESP sport": True}
    speeds = [float(x) for x in sys.argv[1:]] or [120, 144]
    print(f"measured: {MEASURED:.0f} km/h")
    with ProcessPoolExecutor(8) as pool:
        for name, sport in modes.items():
            for kmh in speeds:
                over, ay, beta, end = best_line(pool, kmh, sport)
                print(f"{name:10} {kmh:4.0f} km/h: {'clean' if over <= 0 else f'{100 * over:.0f} cm into the cones':22}"
                      f" {ay:.2f} g, sideslip {beta:.1f} deg, leaves at {end:.0f} km/h", flush=True)
