"""Shape of a road tire's force curve, from measurements.  Run:  py examples/road_tire_shape.py

VTI's test truck measured two 225/45 R17 and 215/55 R16 road tires on dry asphalt at 4 kN and 70 km/h
(J. Svendenius, "Validation of the Brush Model towards VTI-measurement data recorded at Hallered 2005",
Lund University, TFRT-7616, 2007). The numbers below are averages read from the curves in figures 5, 7,
12 and 13: one test sequence each. Cornering is the mean of growing and shrinking slip angle, because
the rig showed a lag between the two. A fully locked wheel is left out: it wears and heats one spot.

One curve shape is fitted to braking and cornering together. The C 63 S uses the shape C and
slip_stiffness_x of the summer tire. Grip and stiffness are not taken over: that is another tire.
"""
import math
import sys
from pathlib import Path

import numpy as np
from scipy.optimize import least_squares

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from car_twin.identify import lateral_force_array  # noqa: E402

E = 0.2   # as in the car files
MEASURED = {   # braking: (slip, force / load); cornering: (slip angle in degrees, force / load)
    "ContiSportContact 225/45 R17 (summer)": (
        [(0.0148, 0.406), (0.0235, 0.655), (0.0351, 0.905), (0.0496, 1.068), (0.0737, 1.187),
         (0.1094, 1.202), (0.1576, 1.16), (0.2668, 1.073), (0.4715, 1.019), (0.7889, 0.966)],
        [(0.75, 0.282), (1.25, 0.458), (1.75, 0.61), (2.5, 0.755), (3.5, 0.908), (4.5, 0.978),
         (5.5, 1.012), (7, 1.043), (9.5, 1.058), (13, 1.04), (17, 1.021)]),
    "ContiWinterContact TS810 215/55 R16": (
        [(0.0141, 0.303), (0.0247, 0.547), (0.0347, 0.706), (0.0501, 0.914), (0.0733, 1.083),
         (0.1085, 1.17), (0.1618, 1.176), (0.2654, 1.101), (0.4587, 1.021), (0.782, 0.963)],
        [(0.75, 0.246), (1.25, 0.383), (1.75, 0.515), (2.5, 0.678), (3.5, 0.844), (4.5, 0.959),
         (5.5, 1.012), (7, 1.068), (9.5, 1.072), (13, 1.094), (17, 1.074)]),
}


def fit(braking, cornering):
    """Return B, C, cornering grip, braking grip, slip_stiffness_x and the rms error."""
    x, y = np.array(braking), np.array(cornering)
    curve = lambda s, B, C, mu: lateral_force_array(s, 1.0, B, C, E, mu, 0.0, 1.0)

    def error(q):
        B, C, mu_y, mu_x, k = q
        return np.concatenate([curve(k * x[:, 0], B, C, mu_x) - x[:, 1],
                               curve(np.tan(np.radians(y[:, 0])), B, C, mu_y) - y[:, 1]])

    r = least_squares(error, [14, 1.4, 1.05, 1.2, 1.3], bounds=([3, 1, .5, .5, .5], [60, 2.2, 2, 2, 4]))
    return (*r.x, math.sqrt(np.mean(r.fun ** 2)))


if __name__ == "__main__":
    for name, data in MEASURED.items():
        B, C, mu_y, mu_x, k, rms = fit(*data)
        print(f"{name}\n   C {C:.2f}, slip_stiffness_x {k:.2f}, B {B:.1f}, grip {mu_y:.2f} cornering / {mu_x:.2f} braking, "
              f"cornering stiffness / load {B * C * mu_y:.1f}, error {rms:.3f}")
