"""Formula Student Acceleration event: 75 m from a standing start.
Run:  py examples/acceleration.py [path/to/car.json]
"""
import sys
from pathlib import Path

import matplotlib.pyplot as plt
import numpy as np

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))
from car_twin import VehicleParams, simulate  # noqa: E402

car_file = sys.argv[1] if len(sys.argv) > 1 else ROOT / "cars" / "example_fs_car.json"
p = VehicleParams.from_json(car_file)

res = simulate(p, driver=lambda t, s: (0.0, 1.0, 0.0),
               state0=[0, 0, 0, 0.0, 0, 0], t_end=10.0,
               stop=lambda t, s: s[0] >= 75.0)

t75 = res["t"][-1]
print(f"{p.name}: 75 m in {t75:.3f} s, exit speed {res['vx'][-1] * 3.6:.1f} km/h")

# Where is the car limited: rear grip (traction) or engine power?
traction_limited = res["F_drive_demand"] > res["Fx_r"] + 1.0
print(f"traction-limited for the first {res['X'][traction_limited].max() if traction_limited.any() else 0:.1f} m")

fig, ax = plt.subplots(3, 1, figsize=(8, 8), sharex=True)
ax[0].plot(res["X"], res["vx"] * 3.6); ax[0].set_ylabel("speed (km/h)")
ax[1].plot(res["X"], res["F_drive_demand"], label="engine can give")
ax[1].plot(res["X"], res["Fx_r"], label="tires can transmit")
ax[1].set_ylabel("drive force (N)"); ax[1].legend()
ax[2].plot(res["X"], res["gear"], drawstyle="steps-post"); ax[2].set_ylabel("gear")
ax[2].set_xlabel("distance (m)")
fig.suptitle(f"Acceleration: {t75:.3f} s")
out = ROOT / "output"; out.mkdir(exist_ok=True)
fig.tight_layout(); fig.savefig(out / "acceleration.png", dpi=120)
print(f"plot saved to {out / 'acceleration.png'}")
