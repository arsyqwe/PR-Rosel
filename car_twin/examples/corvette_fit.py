"""Corvette Grand Sport: find tire, inertia and roll values from runs 1, 2 and 4.

Run:  py examples/corvette_fit.py      (after get_corvette_data.py; needs scipy)
Runs 3 and 5 and all Laguna Seca runs are kept for checks (here and in corvette_replay.py). The values printed here are the
ones in cars/corvette_grand_sport_1963.json.
"""
import sys
from pathlib import Path

import numpy as np

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))
from car_twin import VehicleParams  # noqa: E402
from car_twin.identify import UNKNOWNS, axle_forces, fit, prepare, residuals  # noqa: E402
from car_twin.revs import DT, load, lowpass  # noqa: E402

LOGS = sorted((ROOT / "data" / "corvette_1963").glob("*.mat"))
LAGUNA = sorted((ROOT / "data" / "corvette_laguna_seca_2013").glob("*.mat"))
CAR = VehicleParams.from_json(ROOT / "cars" / "corvette_grand_sport_1963.json")
RUNS = (1, 2, 4)


def roll(log, height):
    """Roll stiffness (Nm/rad) and damping per wheel (N s/m): m h ay = K phi + C dphi/dt."""
    f = {k: lowpass(log[k], 4.0) for k in ("ay", "phi")}
    ok = log["ok"] & (log["vx"] > 12)
    x = np.c_[f["phi"], np.gradient(f["phi"], DT)][ok]
    k, c = np.linalg.lstsq(x, (CAR.mass * height * f["ay"])[ok], rcond=None)[0]
    return k, c / (CAR.track_front ** 2 / 2 + CAR.track_rear ** 2 / 2)


if __name__ == "__main__":
    if len(LOGS) < 5:
        sys.exit("Logs missing. Run: py examples/get_corvette_data.py")
    logs = [load(LOGS[r - 1]) for r in RUNS]
    data = [prepare(log, CAR) for log in logs]
    everything, info = fit(data, CAR)
    single = [fit([d], CAR)[0] for d in data]
    print(f"{'':22}{'together':>10}" + "".join(f"{'run ' + str(r):>10}" for r in RUNS))
    for n in UNKNOWNS:
        print(f"{n:22}{everything[n]:10.4g}" + "".join(f"{q[n]:10.4g}" for q in single))
    rolls = np.array([roll(log, everything["cg_height"]) for log in logs])
    for i, n in enumerate(("roll_stiffness", "damper (each wheel)")):
        print(f"{n:22}{rolls[:, i].mean():10.4g}" + "".join(f"{v:10.4g}" for v in rolls[:, i]))
    free = [(log["vx"] - CAR.track_front / 2 * log["r"])[k] / log["w_FL"][k] for log in logs
            for k in [log["ok"] & (log["brake"] < 0.01) & (log["vx"] > 15) & np.isfinite(log["w_FL"])]]
    print(f"{'front radius (m)':22}{np.mean([np.median(x) for x in free]):10.4g}" + "".join(f"{np.median(x):10.4g}" for x in free))
    print(f"error: {info['rms_ay']:.2f} m/s^2 sideways, {info['points']} points; at a limit: {info['at_limit'] or 'none'}")

    print("\nruns the fit never saw (tire forces only, no simulation):")
    checks = [(f"Palm Beach run {r}", LOGS[r - 1]) for r in (3, 5)]
    checks += [(f"Laguna Seca run L{i + 1}", f) for i, f in enumerate(LAGUNA)]
    for name, file in checks:
        d = prepare(load(file), CAR)
        error, _, error_ax = residuals(d, CAR, everything)
        front, rear, _, _ = axle_forces(d, CAR, everything)
        limit = np.abs(d["ay"]) > 9.5
        ratio = np.mean(((front + rear) / CAR.mass / d["ay"])[limit])
        print(f"  {name:20} {100 * (1 - np.mean(error ** 2) / d['ay'].var()):5.1f}% of lateral acceleration explained; "
              f"above 0.97 g: {100 * ratio:5.1f}% of the measured force; driving: {error_ax.std():.2f} m/s^2 error")
