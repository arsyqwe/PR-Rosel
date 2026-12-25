"""Warm-up and cooling of a road tire, from measurements.  Run:  py examples/tire_warmup.py

A. A. Kolekar and V. Madhuravasal Narasimhan, "Tire Warmup Relation to Rolling Resistance", master's
thesis, Chalmers University of Technology, 2024. Tire A40 (235/40 R19, 5400 N), inner liner temperature
from an infrared sensor, 23 degC air. The numbers below are read from figures 4.7, 4.8 and 4.21.

FITTED: warm-up from cold at 80 km/h on a drum, and two pauses at standstill between drives.
BLIND CHECK: temperatures reached at constant 80 and 105 km/h with the tire on a car on a dynamometer.

The model has a thin surface and a body. Three of its values are not fitted here. They come from a Formula
One tire model that was fitted to track data (W. J. West, "Optimal tyre management for a Formula One car",
University of Pretoria, tables B.1 and 3): tread 0.5 kg * 2.4 kJ/kg K, heat flow from body to tread
228 W/m^2 K and 61% of the friction power into the tread (means of four tires), scaled by tread area.
The air cooling formula of that model is printed as an independent check of the fitted cooling.

All cars use these values by default. They have other tires, so their temperatures are still estimates.
"""
import math

import numpy as np
from scipy.optimize import least_squares

T_AIR, LOAD, V80 = 23.0, 5400.0, 80 / 3.6
TREAD_AREA = math.pi * 0.6706 * 0.235                 # m^2
SURFACE_TO_BODY = 228.0 * TREAD_AREA                  # W/K
SURFACE_CAPACITY = 1200.0 / (math.pi * 0.66 * 0.3675) * TREAD_AREA   # J/K
RR_WARM = 5.95e-3                   # rolling resistance / load, warm, the same at 80 and 120 km/h
WARMUP = np.array([                 # time (s), liner temperature (degC), rolling resistance / load (N/kN)
    (110, 24.2, 8.45), (200, 29.5, 7.60), (300, 34.0, 7.08), (400, 36.8, 6.67), (500, 38.8, 6.48),
    (600, 40.5, 6.33), (800, 42.4, 6.13), (1000, 43.4, 6.04), (1200, 44.3, 5.95), (1500, 44.7, 5.90)])
PAUSES = [(594.0, 42.6, 35.5), (648.0, 43.0, 33.4)]   # duration (s), temperature before and after
STEADY = [(80, 42.7), (105, 46.6)]                    # speed (km/h), temperature


def rolling(T, k):
    """Rolling resistance / load; same formula as TireParams.rolling_factor."""
    return RR_WARM * math.exp(k * (45.0 - min(max(T, 24.0), 45.0)))


def simulate(T, v, duration, capacity, base, speed, k, dt=2.0):
    """Body temperature after each time in `duration` (s). Rolling freely heats only the body, so the
    thin surface follows it within seconds and is taken as settled."""
    out, t, cooling = [], 0.0, base + speed * v
    to_air = SURFACE_TO_BODY * cooling / (SURFACE_TO_BODY + cooling)   # the two in series
    for end in duration:
        while t < end - 1e-9:
            T += dt * (rolling(T, k) * LOAD * v - to_air * (T - T_AIR)) / capacity
            t += dt
        out.append(T)
    return np.array(out)


def fit():
    k = float(np.polyfit(45.0 - WARMUP[:, 1], np.log(WARMUP[:, 2] / 5.95), 1)[0])

    def error(q):
        capacity, base, speed = q[0] * 1e4, q[1] * 10, q[2]
        warm = simulate(WARMUP[0, 1], V80, WARMUP[1:, 0] - WARMUP[0, 0], capacity, base, speed, k)
        rest = [simulate(a, 0.0, [t], capacity, base, speed, k)[0] - b for t, a, b in PAUSES]
        return np.concatenate([warm - WARMUP[1:, 1], rest])

    r = least_squares(error, [1.8, 1.0, 1.2])
    return r.x[0] * 1e4, r.x[1] * 10, r.x[2], k, r.fun


if __name__ == "__main__":
    capacity, base, speed, k, err = fit()
    print(f"fitted: heat_capacity {capacity:.0f} J/K, cool_base {base:.1f} W/K, cool_speed {speed:.2f} W/K per m/s, "
          f"roll_temp {k:.4f} /K")
    print("   error of the fit (K): warm-up", np.round(err[:-2], 1), " pauses", np.round(err[-2:], 1))
    print(f"not fitted: surface_to_body {SURFACE_TO_BODY:.0f} W/K, surface_capacity {SURFACE_CAPACITY:.0f} J/K")
    for kmh, measured in STEADY:
        T = simulate(35.0, kmh / 3.6, [6000.0], capacity, base, speed, k)[0]
        print(f"blind check: {kmh} km/h  measured {measured:.1f} degC, model {T:.1f}")
    L = 1.0 / (1.0 / 0.6706 + 1.0 / 0.235)
    for v in (V80, 40.0):
        formula = 0.026 / L * 0.0239 * (v * L / 1.6e-5) ** 0.805 * TREAD_AREA
        print(f"surface cooling at {v * 3.6:.0f} km/h: fitted {base + speed * v:.0f} W/K, published formula {formula:.0f} (air only)")
