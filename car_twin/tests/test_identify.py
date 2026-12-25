"""The fitting tool must find known values again in a simulated log."""
import dataclasses
import math
import sys
from pathlib import Path

import numpy as np

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))
from car_twin import VehicleParams, FourWheelModel  # noqa: E402
from car_twin.fourwheel import VX  # noqa: E402
from car_twin.identify import fit, prepare  # noqa: E402

CAR = VehicleParams.from_json(ROOT / "cars" / "corvette_grand_sport_1963.json")
TRUE = {"B_front": 14.0, "mu_front": 1.05, "B_rear": 19.0, "mu_rear": 1.25, "yaw_inertia": 1700.0, "cg_height": 0.45,
        "mu_x_rear": 1.1, "slip_x_rear": 1.6}


def simulated_log(p, seconds=30.0, noise=0.0):
    """Slalom with growing steering, on and off the throttle without spinning, written like a real log."""
    m = FourWheelModel(p, gear=2)
    speed = lambda t: 28 + 6 * math.sin(0.7 * t)
    steer = lambda t: 0.05 * min(1, 0.3 + t / 20) * (math.sin(1.7 * t) + 0.5 * math.sin(0.6 * t))

    def driver(t, s):
        e = speed(t) - s[VX]
        return steer(t), max(0.0, 0.1 + 0.3 * e), max(0.0, -0.1 * e - 0.05)
    o = {k: v[::10] for k, v in m.simulate(driver, m.initial_state(28.0), seconds).items()}
    rng = np.random.default_rng(1)
    sd = dict(vx=0.03, vy=0.03, ax=0.2, ay=0.2, r=0.003, steer=0.0005, w_RL=0.1, w_RR=0.1)
    log = {k: o[k] + noise * rng.normal(0, sd[k], len(o["t"])) for k in sd}
    log["az"] = o["az"] + 9.81                         # a sensor at rest reads 1 g
    log["brake"], log["phi"] = o["brake"], o["phi"]
    assert np.abs(np.degrees(o["beta"])).max() < 10, "the test drive must not spin"
    return {**log, "t": o["t"], "ok": np.ones(len(o["t"]), bool)}


def test_finds_known_values():
    p = dataclasses.replace(CAR, yaw_inertia=TRUE["yaw_inertia"], cg_height=TRUE["cg_height"],
                            tire_front=dataclasses.replace(CAR.tire_front, B=TRUE["B_front"], mu0=TRUE["mu_front"]),
                            tire_rear=dataclasses.replace(CAR.tire_rear, B=TRUE["B_rear"], mu0=TRUE["mu_rear"],
                                                         mu_x_scale=TRUE["mu_x_rear"], slip_stiffness_x=TRUE["slip_x_rear"]))
    log = simulated_log(p, noise=1.0)
    q, info = fit([prepare(log, CAR)], CAR)            # CAR holds different values
    for name, true in TRUE.items():
        print(f"{name:12} true {true:8.2f}  found {q[name]:8.2f}  ({(q[name] / true - 1) * 100:+.1f}%)")
    assert not info["at_limit"]
    for name, true in TRUE.items():
        limit = 0.05 if name.startswith("mu") else 0.10
        assert abs(q[name] / true - 1) < limit, name


if __name__ == "__main__":
    test_finds_known_values()
    print("ok")
