"""Compare the C 63 S Coupe with road tests. Run:  py tests/test_measured.py

Only figures that were NOT used to set up the car are checked here. Sources: auto motor
und sport 05/2016 (same body and tires); Car and Driver 2019 (sedan with the later 9-speed
gearbox, so a looser comparison; times start after a 1 ft rollout, as US magazines do).
"""
import sys
from pathlib import Path

import numpy as np

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))

from car_twin import VehicleParams, FourWheelModel, DriverAids  # noqa: E402
from car_twin.fourwheel import VX, X  # noqa: E402

QUARTER_MILE, FOOT = 402.336, 0.3048


def blind_checks():
    """Return {name: (model, measured)}."""
    p = VehicleParams.from_json(ROOT / "cars" / "c63s_coupe_c205.json")
    m = FourWheelModel(p)
    r = m.simulate(DriverAids(m)(lambda t, s: (0, 1, 0)), m.initial_state(), 17.0,
                   stop=lambda t, s: s[VX] > 200 / 3.6 and s[X] > QUARTER_MILE)
    v = r["vx"] * 3.6
    at_speed = lambda kmh: r["t"][np.argmax(v >= kmh)]
    rollout, q = r["t"][np.argmax(r["X"] >= FOOT)], np.argmax(r["X"] >= QUARTER_MILE)
    return {"0-200 km/h (s)": (at_speed(200), 12.8),
            "100-200 km/h (s)": (at_speed(200) - at_speed(100), 8.7),
            "0-60 mph (s)": (at_speed(96.56) - rollout, 3.7),
            "quarter mile (s)": (r["t"][q] - rollout, 11.9),
            "quarter mile (km/h)": (v[q], 196.3)}


def test_blind_checks_within_3_percent():
    for name, (sim, real) in blind_checks().items():
        print(f"   {name:20} model {sim:6.2f}  measured {real:6.2f}  ({sim / real - 1:+.1%})")
        assert abs(sim / real - 1) < 0.03, name


if __name__ == "__main__":
    test_blind_checks_within_3_percent()
    print("PASS test_blind_checks_within_3_percent\n1 of 1 tests passed")
