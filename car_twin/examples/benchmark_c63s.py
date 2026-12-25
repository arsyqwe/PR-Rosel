"""C 63 S: four-wheel model against published test figures, plus a heat check.
Run:  py examples/benchmark_c63s.py

Uses the coupe, the body that auto motor und sport tested. Rows marked "fit" were used
to set the tire grip, so they agree by construction; the others are the real check.
More checks: tests/test_measured.py.
"""
import math
import sys
from pathlib import Path

import matplotlib.pyplot as plt
import numpy as np

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))
from car_twin import VehicleParams, FourWheelModel, DriverAids, G  # noqa: E402
from car_twin.fourwheel import VX  # noqa: E402

p = VehicleParams.from_json(ROOT / "cars" / "c63s_coupe_c205.json")
def ramp_steer(t, s):
    return math.radians(min(1.0 * t, 10.0)), 0.2 + 0.5 * (22.0 - s[VX]), 0.0


m = FourWheelModel(p)
acc = m.simulate(DriverAids(m)(lambda t, s: (0, 1, 0)), m.initial_state(), 20.0, stop=lambda t, s: s[VX] >= 200 / 3.6)
when = lambda kmh: acc["t"][np.argmax(acc["vx"] * 3.6 >= kmh - 1e-6)]
m = FourWheelModel(p, gear=0)
brk = m.simulate(DriverAids(m)(lambda t, s: (0, 0, 1)), m.initial_state(100 / 3.6), 6.0, stop=lambda t, s: s[VX] < 0.3)
m = FourWheelModel(p)
cor = m.simulate(ramp_steer, m.initial_state(22.0), 10.0)
i = int(np.argmax(cor["ay"]))
print(f"{'':22}{'model':>8}{'published':>11}")
for name, val, ref in (("0-100 km/h (s) fit", when(100), "4.1"), ("0-200 km/h (s)", acc["t"][-1], "12.8"),
                       ("100-200 km/h (s)", acc["t"][-1] - when(100), "8.7"),
                       ("100-0 km/h (m) fit", brk["X"][-1], "34.4"), ("max lateral (g) fit", cor["ay"][i] / G, "1.02")):
    print(f"{name:22}{val:8.2f}{ref:>11}")
print("published: auto motor und sport; lateral g: fastestlaps.com")
print(f"at max lateral g: slip angle front {math.degrees(cor['sy_FL'][i]):.1f}, "
      f"rear {math.degrees(cor['sy_RL'][i]):.1f} deg, roll {math.degrees(cor['phi'][i]):.1f} deg")
print(f"tires after the cornering run: FL {cor['T_FL'][-1]:.0f}, FR {cor['T_FR'][-1]:.0f} degC, "
      f"FR pressure {cor['p_FR'][-1]:.0f} kPa")

fig, ax = plt.subplots(3, 2, figsize=(12, 10))
ax[0, 0].plot(acc["t"], acc["vx"] * 3.6); ax[0, 0].set_ylabel("speed (km/h)")
ax[0, 0].set_title("Acceleration")
ax[1, 0].plot(acc["t"], acc["sx_RL"]); ax[1, 0].set_ylabel("rear slip ratio (-)")
ax[2, 0].plot(acc["t"], acc["gear"], drawstyle="steps-post"); ax[2, 0].set_ylabel("gear")
ax[0, 1].plot(cor["t"], cor["ay"] / G); ax[0, 1].set_ylabel("lateral accel (g)")
ax[0, 1].set_title("Slowly increasing steer, 80 km/h")
for w in ("FL", "FR", "RL", "RR"):
    ax[1, 1].plot(cor["t"], cor["Fz_" + w], label=w)
    ax[2, 1].plot(cor["t"], cor["T_" + w], label=w)
ax[1, 1].set_ylabel("wheel load (N)"); ax[2, 1].set_ylabel("tire temperature (degC)")
ax[1, 1].legend(); ax[2, 1].legend()
for a in ax.flat:
    a.set_xlabel("time (s)"); a.grid(alpha=0.3)
out = ROOT / "output"; out.mkdir(exist_ok=True)
fig.tight_layout(); fig.savefig(out / "benchmark_c63s.png", dpi=110)
print(f"plot saved to {out / 'benchmark_c63s.png'}")
