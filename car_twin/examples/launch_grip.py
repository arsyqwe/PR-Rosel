"""Does a less grippy launch explain why Car and Driver was slower to 60 mph than the model?
Run:  py examples/launch_grip.py

The driving grip of the rear tires was fitted to auto motor und sport's 4.1 s to 100 km/h. This scales it down and
shows every other figure. It is a diagnosis only: nothing from here goes into the car file.
"""
import dataclasses
import sys
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

import numpy as np

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))
from car_twin import VehicleParams, FourWheelModel, DriverAids  # noqa: E402
from car_twin.fourwheel import VX  # noqa: E402

MPH, FOOT, QUARTER_MILE = 0.44704, 0.3048, 402.336
NAMES = ("0-100 km/h", "0-200 km/h", "0-60 mph", "0-100 mph", "0-150 mph", "quarter mile")
MEASURED = (4.1, 12.8, 3.8, 8.3, 19.6, 12.0)   # the first two: auto motor und sport, the rest: Car and Driver


def run(share):
    p = VehicleParams.from_json(ROOT / "cars" / "c63s_coupe_c205.json")
    rear = dataclasses.replace(p.tire_rear, mu_x_scale=share * p.tire_rear.mu_x_scale)
    m = FourWheelModel(dataclasses.replace(p, tire_rear=rear))
    r = m.simulate(DriverAids(m)(lambda t, s: (0, 1, 0)), m.initial_state(), 22.0, stop=lambda t, s: s[VX] > 150 * MPH)
    at = lambda v: float(np.interp(v, r["vx"], r["t"]))
    rollout = float(np.interp(FOOT, r["X"], r["t"]))      # US magazines start the clock after one foot
    return (at(100 / 3.6), at(200 / 3.6), at(60 * MPH) - rollout, at(100 * MPH) - rollout, at(150 * MPH) - rollout,
            float(np.interp(QUARTER_MILE, r["X"], r["t"])) - rollout)


if __name__ == "__main__":
    shares = (1.0, 0.95, 0.9, 0.85)
    print(f"{'rear driving grip':20}" + "".join(f"{n:>14}" for n in NAMES))
    with ProcessPoolExecutor(4) as pool:
        for share, times in zip(shares, pool.map(run, shares)):
            print(f"{share:<20.0%}" + "".join(f"{t:14.2f}" for t in times))
    print(f"{'measured':20}" + "".join(f"{t:14.1f}" for t in MEASURED))
