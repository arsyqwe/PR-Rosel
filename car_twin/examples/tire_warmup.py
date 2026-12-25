"""Warm-up and cooling of a road tire, from measurements.  Run:  py examples/tire_warmup.py

A. A. Kolekar and V. Madhuravasal Narasimhan, "Tire Warmup Relation to Rolling Resistance", master's
thesis, Chalmers University of Technology, 2024. Tire A40 (235/40 R19, 5400 N), inner liner temperature
from an infrared sensor, 23 degC air. The numbers below are read from figures 4.7, 4.8 and 4.21.

FITTED: warm-up from cold at 80 km/h on a drum, and two pauses at standstill between drives.
BLIND CHECK: temperatures reached at constant 80 and 105 km/h with the tire on a car on a dynamometer.
The C 63 S uses the four fitted values. It has other tires, so its own temperatures are still estimates.
"""
import math

import numpy as np
from scipy.optimize import least_squares

T_AIR, LOAD, V80 = 23.0, 5400.0, 80 / 3.6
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
    """Tire temperature after each time in `duration` (s)."""
    out, t = [], 0.0
    for end in duration:
        while t < end - 1e-9:
            T += dt * (rolling(T, k) * LOAD * v - (base + speed * v) * (T - T_AIR)) / capacity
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
    for name, q in (("fitted values", (capacity, base, speed, k)), ("earlier estimates", (18000.0, 10.0, 1.2, 0.0))):
        for kmh, measured in STEADY:
            T = simulate(35.0, kmh / 3.6, [6000.0], *q)[0]
            print(f"blind check, {name}: {kmh} km/h  measured {measured:.1f} degC, model {T:.1f}")
