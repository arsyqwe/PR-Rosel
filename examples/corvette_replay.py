"""Corvette Grand Sport: replay real laps with the four-wheel model.

Run:  py examples/corvette_replay.py          (L1-L3: Laguna Seca, another track, never used for fitting)
      py examples/corvette_replay.py 3 5      (Palm Beach, not used for fitting)
      py examples/corvette_replay.py 1 2 4    (Palm Beach, used for fitting)
Needs the logs (py examples/get_corvette_data.py), scipy and matplotlib. Takes about 4 minutes.
"""
import os
import sys
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

import numpy as np

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))
from car_twin import VehicleParams  # noqa: E402
from car_twin.replay import SIGNALS, replay, score, segments, spin_time  # noqa: E402
from car_twin.revs import load, lowpass  # noqa: E402

LOGS = {str(i + 1): f for i, f in enumerate(sorted((ROOT / "data" / "corvette_1963").glob("*.mat")))}
LOGS |= {f"L{i + 1}": f for i, f in enumerate(sorted((ROOT / "data" / "corvette_laguna_seca_2013").glob("*.mat")))}
CAR = VehicleParams.from_json(ROOT / "cars" / "corvette_grand_sport_1963.json")
OFFSETS = dict(offset_front=0.0012, offset_rear=-0.0008)   # rad, from the fit
ASSIST = 0.15   # virtual driver: 0.15 deg of steering per deg/s of yaw rate error


def one(job):
    run, assist, t0, t1, log = job
    return (run, assist, *replay(CAR, log, t0, t1, assist=assist, **OFFSETS))


def report(pieces):
    kept = [(a, b) for r, g, t, a, b in pieces if spin_time(a, b) is None]
    print(f"    {len(pieces) - len(kept)} of {len(pieces)} pieces end in a spin the real car did not have; the others:")
    if not kept:
        return
    scores = [score(a, b) for a, b in kept]
    for k, label in SIGNALS.items():
        err, var, n = np.sum([s[k] for s in scores], axis=0)
        print(f"    {label:26} error {np.sqrt(err / n):6.3f}   signal {np.sqrt(var / n):6.3f}"
              f"   explained {100 * (1 - err / var):5.1f}%")
    rms = lambda i, k: np.sqrt(np.mean(np.concatenate([x[i][k] for x in kept]) ** 2))
    print(f"    steering (deg at the wheels)  recorded {rms(0, 'steer'):.2f}   added by virtual driver {rms(1, 'assist'):.2f}")


if __name__ == "__main__":
    runs = sys.argv[1:] or ["L1", "L2", "L3"]
    if any(run not in LOGS for run in runs):
        sys.exit("Logs missing. Run: py examples/get_corvette_data.py")
    jobs = []
    for run in runs:
        log = load(LOGS[run])
        for t0, t1 in segments(log):
            i = slice(max(np.searchsorted(log["t"], t0) - 1, 0), np.searchsorted(log["t"], t1) + 1)
            jobs += [(run, g, t0, t1, {k: v[i] for k, v in log.items()}) for g in (0.0, ASSIST)]
    with ProcessPoolExecutor(min(12, os.cpu_count())) as pool:
        done = list(pool.map(one, jobs))

    for run in runs:
        for g, label in ((0.0, "recorded steering only"), (ASSIST, "with virtual driver")):
            mine = [x for x in done if x[0] == run and x[1] == g]
            print(f"\nrun {run}, {label}: {sum(x[2][-1] - x[2][0] for x in mine):.0f} s of driving")
            report(mine)

    import matplotlib
    matplotlib.use("Agg")
    import matplotlib.pyplot as plt
    # Of the pieces with real cornering and no spin: the one with the middle score, not the best
    def quality(x):
        err, var, n = score(x[3], x[4])["ay"]
        return err / var

    corners = [x for x in done if x[1] == ASSIST and spin_time(x[3], x[4]) is None
               and np.std(lowpass(x[3]["ay"], 5.0)) > 0.4]
    run, _, t, a, b = sorted(corners, key=quality)[len(corners) // 2]
    t = t - t[0]
    fig, axes = plt.subplots(4, 1, figsize=(10, 9), sharex=True, layout="constrained")
    for ax, (k, label) in zip(axes, SIGNALS.items()):
        ax.plot(t, lowpass(a[k], 5.0), color="#8a8f98", lw=2.4, label="measured")
        ax.plot(t, lowpass(b[k], 5.0), color="#c8102e", lw=1.2, label="model")
        ax.set_ylabel(label)
        ax.grid(alpha=0.25)
        ax.spines[["top", "right"]].set_visible(False)
    axes[0].legend(loc="upper right", ncols=2, frameon=False)
    axes[0].set_title(f"1963 Corvette Grand Sport, run {run}: "
                      + ("not used for fitting" if run not in ("1", "2", "4") else "used for fitting") + ", with virtual driver", loc="left")
    axes[-1].set_xlabel("time (s)")
    out = ROOT / "output" / ("corvette_replay.png" if runs == ["L1", "L2", "L3"] else f"corvette_replay_{'_'.join(runs)}.png")
    fig.savefig(out, dpi=130)
    print("\nchart:", out.relative_to(ROOT))
