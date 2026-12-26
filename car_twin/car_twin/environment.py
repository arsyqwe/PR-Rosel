"""Everything outside the car: air, wind and road."""
from dataclasses import dataclass
import math
from typing import Callable, Optional


# (grip relative to dry asphalt, extra rolling resistance coefficient) of short dry grass on firm ground.
# Grip is fitted to stops with ABS (tests/test_controls.py); the rolling resistance is a judgement
GRASS = (0.38, 0.05)
# Soft ground (extra rolling resistance > 0) shears itself under a sliding tire. Share of the usual sliding heat that still
# reaches the tire; a judgement, no measurement found
SOFT_GROUND_HEAT = 0.25


# Steel guard rail, per body corner touching it. Stiffness: all sideways energy of the EN 1317 TB32 crash (1500 kg,
# 110 km/h, 20 deg) in one spring, stretched 1.3 m like one tested N2 product. In the model the car also turns along the
# rail, which then moves 0.93 m: stiffer than that product. Friction and spring-back are estimates
RAIL_STIFFNESS = 100000.0  # (N/m)
RAIL_TIGHT = 1.3           # beyond this the rail pulls tight like a rope (m)
RAIL_FRICTION = 0.3
RAIL_SPRING_BACK = 0.1     # share of the force left when the car moves away again


@dataclass
class Environment:
    T_air: float = 20.0        # (degC)
    altitude: float = 0.0      # above sea level (m)
    wind_x: float = 0.0        # where the air moves TO, world axes (m/s); a car heading
    wind_y: float = 0.0        # along +X has a headwind when wind_x < 0
    road_grip: float = 1.0     # 1 = dry asphalt, about 0.6-0.7 wet, 0.2-0.3 snow
    slope_x: float = 0.0       # rise/run of the road plane along world X (0.05 = 5% uphill)
    slope_y: float = 0.0       # rise/run along world Y (banking / crossfall)
    load_factor: float = 1.0   # weight pressing on the road: > 1 in a dip, < 1 over a crest
    # Hills: f(X, Y) -> (slope_x, slope_y), added to the two slopes above. The model works out crests and dips itself
    terrain: Optional[Callable[[float, float], tuple]] = None
    road_height: Optional[Callable[[float, float], float]] = None  # bumps: f(X, Y) in m
    ground: Optional[Callable[[float, float], tuple]] = None  # surface under a wheel: f(X, Y) -> (grip, extra crr)
    # Guard rails: f(X, Y) -> (how far a point is past the rail in m, direction back to the road x, y); <= 0 = clear
    barrier: Optional[Callable[[float, float], tuple]] = None
    rho_air: float = None      # fixed air density (kg/m^3); None = from T_air and altitude

    def slope(self, X, Y):
        """Rise/run of the road along world X and Y at a place."""
        if self.terrain is None:
            return self.slope_x, self.slope_y
        a, b = self.terrain(X, Y)
        return self.slope_x + a, self.slope_y + b

    @property
    def density(self) -> float:
        """Ideal gas with the standard-atmosphere pressure at this altitude."""
        if self.rho_air is not None:
            return self.rho_air
        pressure = 101325.0 * (1.0 - 2.25577e-5 * self.altitude) ** 5.25588
        return pressure / (287.05 * (self.T_air + 273.15))


def rough_road(iso_class: str = "B", seed: int = 0, n_waves: int = 60):
    """Random road following ISO 8608 (A = very good ... D = poor), as f(X, Y) for
    Environment.road_height. X is the driving direction. Wavelengths 0.4 to 50 m: longer
    ones are hills, shorter ones are swallowed by the tire contact patch.
    The left and right wheel tracks see different, practically unrelated bumps."""
    Gd0 = 16e-6 * 4 ** "ABCDEFGH".index(iso_class)   # roughness at 0.1 cycles/m (m^3)
    x = seed * 7919 + 1

    def phase():  # small portable generator, so C# builds the identical road
        nonlocal x
        x = x * 48271 % 2147483647
        return x / 2147483647 * 2 * math.pi

    for _ in range(5):
        phase()
    lo, hi = 1 / 50, 1 / 0.4
    waves = []
    for i in range(n_waves):
        n1, n2 = (lo * (hi / lo) ** ((i + k) / n_waves) for k in (0, 1))
        n = math.sqrt(n1 * n2)
        amp = math.sqrt(2 * Gd0 * (n / 0.1) ** -2 * (n2 - n1))
        waves.append((2 * math.pi * n, amp, phase(), phase()))

    def height(X, Y):
        c, s = math.cos(math.pi * Y / 3), math.sin(math.pi * Y / 3)
        return sum(a * (c * math.cos(k * X + p1) + s * math.cos(k * X + p2)) for k, a, p1, p2 in waves)
    return height
