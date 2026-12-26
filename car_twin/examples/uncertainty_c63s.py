"""C 63 S: how much do the estimated values matter?  Run:  py examples/uncertainty_c63s.py [cars]

Simulates many versions of the car with the uncertain values varied at random and prints
where 90% of the results land. The ranges in vary() are engineering judgement, so this
shows how sensitive the model is; it is not a guaranteed error. Errors in the physics
itself are not covered. 48 cars take about 2 minutes on 12 cores.
"""
import dataclasses
import math
import os
import sys
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

import numpy as np

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))
from car_twin import VehicleParams, FourWheelModel, DriverAids, G  # noqa: E402
from car_twin.fourwheel import VX  # noqa: E402

CAR = VehicleParams.from_json(ROOT / "cars" / "c63s_coupe_c205.json")
SCALED = dict(spring_front=.25, spring_rear=.25, roll_stiffness=.25, damper_front=.4, damper_rear=.4,
              yaw_inertia=.10, roll_inertia=.12, cg_height=.05, CdA=.06, crr=.10, drivetrain_eff=.03,
              bump_steer_front=1.0, bump_steer_rear=1.0, roll_centre_front=.5, roll_centre_rear=.5)
TIRE_SCALED = dict(B=.20, C=.05, slip_stiffness_x=.10, mu0=.02, mu_x_scale=.04, relax_length_y=.25)
RESULTS = ("0-100 km/h (s)", "0-200 km/h (s)", "100-0 km/h (m)", "lateral g, 0.02 rad steer at 100 km/h",
           "roll (deg/g)", "yaw rate 90% rise time (ms)", "yaw rate overshoot (%)", "max lateral (g)")


def vary(rng):
    """One random version of the car: every value within +- its range."""
    scale = lambda obj, ranges: {k: getattr(obj, k) * (1 + rng.uniform(-r, r)) for k, r in ranges.items()}
    while True:
        grip = 1 + rng.uniform(-.04, .04)   # shared by all tires (road, temperature)
        tires = {}
        for name in ("tire_front", "tire_rear"):
            new = scale(getattr(CAR, name), TIRE_SCALED)
            new["mu0"] *= grip
            tires[name] = dataclasses.replace(getattr(CAR, name), **new)
        p = dataclasses.replace(CAR, **scale(CAR, SCALED), **tires,
                                roll_stiff_front=CAR.roll_stiff_front + rng.uniform(-.05, .05),
                                ClA=rng.uniform(-.42, 0.0), aero_balance_front=rng.uniform(.4, .95))  # range of the rivals
        try:
            FourWheelModel(p)
            return p
        except ValueError:   # springs alone stiffer than the roll stiffness: not a real car
            pass


def results(seed):
    """All results for one car. Seed 0 is the car as in the file."""
    p = CAR if seed == 0 else vary(np.random.default_rng(seed))
    m = FourWheelModel(p)
    r = m.simulate(DriverAids(m)(lambda t, s: (0, 1, 0)), m.initial_state(), 16.0, stop=lambda t, s: s[VX] >= 200 / 3.6)
    out = [r["t"][np.argmax(r["vx"] >= 100 / 3.6)], r["t"][-1]]

    m = FourWheelModel(p, gear=0)
    r = m.simulate(DriverAids(m)(lambda t, s: (0, 0, 1)), m.initial_state(100 / 3.6), 6.0, stop=lambda t, s: s[VX] < 0.3)
    out.append(r["X"][-1])

    v = 100 / 3.6   # steering step at 0.5 s, held for 3.4 s
    m = FourWheelModel(p)
    r = m.simulate(lambda t, s: (0.02 * min(max(t - 0.5, 0) / 0.1, 1), 0.15 + 0.5 * (v - s[VX]), 0), m.initial_state(v), 4.0)
    steady = lambda name: r[name][-300:].mean()
    ay, yaw = steady("ay") / G, steady("r")
    out += [ay, math.degrees(steady("phi")) / ay,
            (r["t"][np.argmax(r["r"] >= 0.9 * yaw)] - 0.5) * 1000, (r["r"].max() / yaw - 1) * 100]

    m = FourWheelModel(p)
    r = m.simulate(lambda t, s: (math.radians(min(1.25 * t, 10)), 0.2 + 0.5 * (22 - s[VX]), 0), m.initial_state(22.0), 8.0)
    return out + [r["ay"].max() / G]


if __name__ == "__main__":
    n = int(sys.argv[1]) if len(sys.argv) > 1 else 48
    with ProcessPoolExecutor(min(12, os.cpu_count())) as pool:
        table = np.array(list(pool.map(results, range(n + 1))))
    print(f"{n} versions of the car\n{'':40}{'file':>8}{'90% of versions':>20}")
    for name, base, x in zip(RESULTS, table[0], table[1:].T):
        lo, hi = np.percentile(x, [5, 95])
        print(f"{name:40}{base:8.2f}{lo:11.2f} ..{hi:7.2f}")
