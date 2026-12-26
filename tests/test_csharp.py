"""Check the C# port against this Python model. Run:  py tests/test_csharp.py   (needs the .NET SDK)

Records manoeuvres that reach every part of the model, replays the same steering and pedals
in C# (csharp/ParityCheck) and compares all 41 states at every 1 ms step. The driver aids run
independently in both, so they are compared too.
"""
import math
import re
import subprocess
import sys
import tempfile
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

import numpy as np

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))

from car_twin import VehicleParams, FourWheelModel, DriverAids, Environment, rough_road  # noqa: E402
from car_twin.environment import GRASS  # noqa: E402
from car_twin.fourwheel import N_STATES  # noqa: E402

COUPE, SEDAN, FS, CORVETTE = "c63s_coupe_c205", "c63s_w205", "example_fs_car", "corvette_grand_sport_1963"


def swerve(t):
    a = 2 * math.pi * 0.7 * (t - 0.5)
    return 0.2 * math.sin(a) if 0 < a < 2 * math.pi else 0.0


# name: (car, seconds, aids, start speed, pedals and steering, settings)
CASES = {
    "launch_with_tcs": (COUPE, 10, 1, 0, lambda t: (0, 1, 0), {}),
    "burnout_no_aids": (COUPE, 5, 0, 0, lambda t: (0.02, 1, 0), {}),
    "abs_brake_and_steer": (COUPE, 4, 1, 40, lambda t: (0.05 if t > 0.5 else 0, 0, 1), {}),
    "locked_wheels": (SEDAN, 4, 0, 25, lambda t: (0.05 if t > 0.5 else 0, 0, 1), {}),
    "esp_swerve": (COUPE, 5, 1, 25, lambda t: (swerve(t), 0.2, 0), {}),
    "spin_no_aids": (COUPE, 5, 0, 22, lambda t: (swerve(t), 0.3, 0), {}),
    "fs_car_slalom": (FS, 6, 1, 15, lambda t: (0.12 * math.sin(3 * t), 0.6, 0), {}),
    "rough_hill_and_wind": (COUPE, 5, 1, 20, lambda t: (0.03 * math.sin(t), 0.7, 0), dict(
        T_air=5.0, altitude=1200.0, wind_x=-8.0, wind_y=6.0, road_grip=0.7, slope_x=0.06, slope_y=0.02, load_factor=1.15, road="C", seed=4)),
    "cold_tires_hot_oil": (COUPE, 5, 1, 30, lambda t: (0.04, 0.8, 0), dict(T_tire=10.0, T_oil=145.0)),
    "corvette_power_slide": (CORVETTE, 6, 0, 0, lambda t: (0.06 * math.sin(2 * t) if t > 2 else 0, 0.8 if t < 5 else 0, 0), {}),
    "reverse_and_stop": (COUPE, 6, 1, 0, lambda t: (0.2 if t > 1 else 0, 0.5 if t < 3 else 0, 0 if t < 3 else 0.6), dict(gear=-1)),
    "reverse_and_back_to_drive": (COUPE, 5, 1, 0, lambda t: (0.1, 0.4, 0), dict(reverse_at=0.8, drive_at=2.6)),
    "cruise_then_kickdown": (COUPE, 8, 1, 25, lambda t: (0, 0.12 if t < 3 else 1 if t < 5 else 0, 0 if t < 5 else 0.4), {}),
    "sport_mode": (COUPE, 6, 1, 0, lambda t: (0.08 if t > 3 else 0, 1, 0), dict(sport=1)),
    "off_the_road_with_aids": (COUPE, 6, 1, 25, lambda t: (0.03 if t < 2 else -0.05, 0.3 if t < 4 else 0, 0 if t < 4 else 1), dict(grass_beyond=2.0)),
    "split_brake_no_aids": (COUPE, 4, 0, 25, lambda t: (0, 0, 0.6), dict(grass_beyond=0.0)),
    "hilly_road_with_aids": (COUPE, 8, 1, 25, lambda t: (0.03 * math.sin(t), 0.8 if t < 5 else 0, 0 if t < 5 else 0.7), dict(hills=0.08)),
    "into_the_rail_with_aids": (COUPE, 5, 1, 25, lambda t: (0.04, 0.3, 0) if t < 2.5 else (-0.05, 0, 0.5), dict(rail_at=4.0)),
    "parked_on_a_hill": (SEDAN, 3, 0, 0, lambda t: (0, 0, 0.5), dict(gear=0, slope_x=0.12)),
}


def record(job):
    name, folder = job
    car, seconds, aids, v0, drive, cfg = CASES[name]
    path = ROOT / "cars" / f"{car}.json"
    cfg = dict(cfg)
    lines = [f"car={path}", f"aids={aids}", f"v0={v0}"] + [f"{k}={v}" for k, v in cfg.items()]
    sport = bool(cfg.pop("sport", 0))
    gear, start = cfg.pop("gear", None), {k: cfg.pop(k) for k in ("T_tire", "T_oil") if k in cfg}
    reverse_at, drive_at = cfg.pop("reverse_at", math.inf), cfg.pop("drive_at", math.inf)
    env = None
    if cfg:
        lines.append("env=1")
        if "road" in cfg:
            cfg["road_height"] = rough_road(cfg.pop("road"), seed=cfg.pop("seed"))
        if "grass_beyond" in cfg:
            edge = cfg.pop("grass_beyond")
            cfg["ground"] = lambda X, Y: GRASS if Y > edge else (1.0, 0.0)
        if "rail_at" in cfg:
            at = cfg.pop("rail_at")
            cfg["barrier"] = lambda X, Y: (Y - at, 0.0, -1.0)
        if "hills" in cfg:
            a = cfg.pop("hills")
            cfg["terrain"] = lambda X, Y: (a * math.sin(X / 20), 0.5 * a * math.cos(Y / 9))
        env = Environment(**cfg)
    m = FourWheelModel(VehicleParams.from_json(path), gear=gear, env=env)
    states = []

    def driver(t, s):
        states.append(s)
        if t >= reverse_at:
            m.fixed_gear = None if t >= drive_at else -1
        return drive(t)

    # DriverAids passes the unmodified state on, so this records what C# must reproduce
    r = m.simulate(DriverAids(m, sport=sport)(driver) if aids else driver, m.initial_state(v0, **start), seconds)
    raw = np.array([drive(t) for t in r["t"]], dtype=float)
    table = np.column_stack([raw, np.array(states), r["rpm"], r["gear"], r["steer_torque"]])
    assert table.shape[1] == N_STATES + 6 and np.isfinite(table).all()
    table.astype("<f8").tofile(Path(folder) / f"{name}.bin")
    (Path(folder) / f"{name}.txt").write_text("\n".join(lines), encoding="utf-8")


def test_csharp_matches_python():
    with tempfile.TemporaryDirectory() as folder:
        with ProcessPoolExecutor(6) as pool:
            list(pool.map(record, [(n, folder) for n in CASES]))
        run = subprocess.run(["dotnet", "run", "-c", "Release", "--project", str(ROOT / "csharp" / "ParityCheck"),
                              "--", folder], capture_output=True, text=True)
    assert run.returncode == 0, run.stdout + run.stderr
    found = re.findall(r"RESULT (\S+) rows=(\d+) state=(\S+) index=(\d+) signals=(\S+) gear=(\d+)", run.stdout)
    assert len(found) == len(CASES), run.stdout
    bad = []
    for name, rows, state, index, signals, gear in found:
        ok = float(state) < 1e-6 and float(signals) < 1e-5 and gear == "0"
        print(f"   {name:22} {rows:>6} steps  largest state difference {state} {'' if ok else f'<-- state {index}, signals {signals}, gear {gear}'}")
        if not ok:
            bad.append(name)
    print("   " + run.stdout.strip().splitlines()[-1])
    assert not bad, bad
    assert "bytes_allocated=0" in run.stdout


if __name__ == "__main__":
    test_csharp_matches_python()
    print("PASS test_csharp_matches_python\n1 of 1 tests passed")
