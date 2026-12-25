"""Step-steer (ISO 7401 style): constant speed, sudden steering input.
Shows the transient handling response: yaw rate overshoot, settling, slip angles.
Run:  py examples/step_steer.py [path/to/car.json]
"""
import math
import sys
from pathlib import Path

import matplotlib.pyplot as plt
import numpy as np

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))
from car_twin import VehicleParams, simulate, G  # noqa: E402

car_file = sys.argv[1] if len(sys.argv) > 1 else ROOT / "cars" / "example_fs_car.json"
p = VehicleParams.from_json(car_file)

V, STEER_DEG, T_STEP = 15.0, 4.0, 0.5


def driver(t, s):
    steer = math.radians(STEER_DEG) if t >= T_STEP else 0.0
    throttle = max(0.0, min(1.0, 0.25 + 2.0 * (V - s[3])))  # simple speed hold
    return steer, throttle, 0.0


res = simulate(p, driver, [0, 0, 0, V, 0, 0], t_end=3.0)
r = np.degrees(res["r"])
ss = r[-1]
print(f"steady-state yaw rate {ss:.1f} deg/s, peak {r.max():.1f} deg/s "
      f"(overshoot {(r.max() / ss - 1):.1%}), lateral accel {res['ay'][-1] / G:.2f} g")

fig, ax = plt.subplots(2, 2, figsize=(11, 7))
ax[0, 0].plot(res["t"], r); ax[0, 0].set_ylabel("yaw rate (deg/s)")
ax[0, 1].plot(res["t"], res["ay"] / G); ax[0, 1].set_ylabel("lateral accel (g)")
ax[1, 0].plot(res["t"], np.degrees(res["alpha_f"]), label="front")
ax[1, 0].plot(res["t"], np.degrees(res["alpha_r"]), label="rear")
ax[1, 0].set_ylabel("slip angle (deg)"); ax[1, 0].legend()
for c in ("FL", "FR", "RL", "RR"):
    ax[1, 1].plot(res["t"], res[f"Fz_{c}"], label=c)
ax[1, 1].set_ylabel("wheel load (N)"); ax[1, 1].legend()
for a in ax.flat:
    a.set_xlabel("time (s)"); a.grid(alpha=0.3)
fig.suptitle(f"Step steer {STEER_DEG} deg at {V * 3.6:.0f} km/h")
out = ROOT / "output"; out.mkdir(exist_ok=True)
fig.tight_layout(); fig.savefig(out / "step_steer.png", dpi=120)
print(f"plot saved to {out / 'step_steer.png'}")
