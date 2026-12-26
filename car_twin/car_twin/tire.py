"""Tire model: Pacejka "Magic Formula" (simplified) with a friction ellipse.

The tire is where almost all of a car's behaviour comes from: every force that
accelerates, brakes or turns the car is produced in four small contact patches.

Sign convention: positive slip angle alpha -> positive lateral force (to the left).
"""
from dataclasses import dataclass
import math

P_ATM = 101.325  # kPa


@dataclass
class TireParams:
    B: float              # stiffness factor  (1/rad)
    C: float              # shape factor      (-)
    E: float              # curvature factor  (-)
    mu0: float            # peak friction coefficient at nominal load Fz0
    mu_load_sens: float   # change in mu per unit relative load change (usually negative)
    Fz0: float            # nominal load (N)
    radius: float         # loaded radius (m)

    # --- Used by the four-wheel model only ---
    mu_x_scale: float = 1.0        # braking/driving grip relative to cornering grip
    slip_stiffness_x: float = 1.0  # braking/driving slip counts this much more than cornering slip;
                                   # above 1 if B includes the flex of steering and suspension
    vertical_stiffness: float = None  # (N/m)
    trail: float = 0.0             # pneumatic trail at zero slip (m): self-aligning torque
    camber_thrust: float = 0.0     # lateral slip equivalent to 1 rad of lean (-)
    camber_loss: float = 0.0       # grip lost per rad^2 of lean
    relax_length: float = 0.3      # distance rolled before lengthwise slip/force builds up (m)
    relax_length_y: float = 0.3    # same for cornering (m)
    # Thermal model. mu0 is the peak at T_opt / p_opt; zero losses = no temperature effect.
    T_opt: float = 80.0            # best compound temperature (degC)
    grip_loss_temp: float = 0.0    # fraction of grip lost 50 K away from T_opt; hotter than that costs no more
    p_cold: float = 240.0          # gauge pressure at 20 degC (kPa)
    p_opt: float = 300.0           # best hot gauge pressure (kPa)
    grip_loss_press: float = 0.0   # fraction of grip lost 50 kPa away from p_opt
    # Two temperatures: a thin surface (sets the grip) and the body with the air inside (sets the
    # pressure). Values: a 235/40 R19 road tire, see examples/tire_warmup.py.
    heat_capacity: float = 14400.0  # of the body (J/K)
    surface_capacity: float = 780.0  # of the surface (J/K)
    surface_to_body: float = 113.0  # heat flow between the two (W/K)
    slip_heat_fraction: float = 0.61  # share of sliding power heating the surface (rest: road)
    cool_base: float = 14.4        # surface cooling at standstill (W/K)
    cool_speed: float = 1.44       # extra cooling per m/s of the car or the tread (W/K per m/s)
    roll_temp: float = 0.0         # rolling resistance gained per K below 45 degC (1/K)

    def mu(self, Fz: float) -> float:
        """Load sensitivity: a tire gets *relatively* less grippy as load rises.
        This is why load transfer reduces total axle grip."""
        return max(self.mu0 * (1.0 + self.mu_load_sens * (Fz - self.Fz0) / self.Fz0), 0.1)

    def cornering_stiffness(self, Fz: float) -> float:
        """dFy/dalpha at alpha = 0 (N/rad): B * C * D."""
        return self.B * self.C * self.mu(Fz) * Fz

    def pressure(self, T: float) -> float:
        """Hot gauge pressure (kPa) at T (degC). Ideal gas at constant volume: p/T is
        constant, but only with ABSOLUTE pressure and temperature (kelvin)."""
        return (self.p_cold + P_ATM) * (T + 273.15) / 293.15 - P_ATM

    def pneumatic_trail(self, slip: float) -> float:
        """Distance (m) the side force acts behind the wheel centre; fades as the tire slides."""
        return self.trail / math.sqrt(1.0 + (self.B * slip) ** 2)

    def rolling_factor(self, T: float) -> float:
        """Rolling resistance relative to the warm tire. Held constant outside 24..45 degC,
        the range it was measured in (examples/tire_warmup.py)."""
        return math.exp(self.roll_temp * (45.0 - min(max(T, 24.0), 45.0)))

    def peak_slip(self) -> float:
        """Total slip (cornering scale) with the most force; infinite if the curve never drops."""
        if self.C <= 1.0:
            return math.inf
        top, lo, hi = math.tan(math.pi / (2.0 * self.C)), 0.0, 1e3
        for _ in range(60):
            x = 0.5 * (lo + hi)
            if x - self.E * (x - math.atan(x)) < top:
                lo = x
            else:
                hi = x
        return hi / self.B

    def thermal_grip(self, T: float, T_body: float = None) -> float:
        """Grip multiplier (0.5..1) from surface temperature and pressure (T_body; None = T)."""
        # The measured force curve already holds the heat of its own slide, so the loss stops growing 50 K above (judgement)
        g_T = 1.0 - self.grip_loss_temp * (min(T - self.T_opt, 50.0) / 50.0) ** 2
        g_p = 1.0 - self.grip_loss_press * ((self.pressure(T if T_body is None else T_body) - self.p_opt) / 50.0) ** 2
        return max(0.5, max(0.0, g_T) * max(0.0, g_p))


def lateral_force(alpha: float, Fz: float, p: TireParams) -> float:
    """Pure lateral force (N) for slip angle alpha (rad) and vertical load Fz (N)."""
    if Fz <= 0.0:
        return 0.0
    D = p.mu(Fz) * Fz
    Ba = p.B * alpha
    return D * math.sin(p.C * math.atan(Ba - p.E * (Ba - math.atan(Ba))))


def combined_force(alpha: float, Fz: float, Fx_demand: float, p: TireParams):
    """Longitudinal + lateral force with a friction ellipse.

    The tire has a fixed 'grip budget' mu*Fz. Longitudinal force (drive/brake)
    uses part of it and leaves less for cornering:  (Fx/Fmax)^2 + (Fy/Fymax)^2 <= 1.
    Returns (Fx, Fy) in the wheel frame.
    """
    if Fz <= 0.0:
        return 0.0, 0.0
    F_max = p.mu(Fz) * Fz
    Fx = max(-F_max, min(F_max, Fx_demand))
    Fy_pure = lateral_force(alpha, Fz, p)
    Fy = Fy_pure * math.sqrt(max(0.0, 1.0 - (Fx / F_max) ** 2))
    return Fx, Fy


def slip_force(sx: float, sy: float, Fz: float, p: TireParams, grip: float = 1.0):
    """Tire force (Fx, Fy) from longitudinal slip sx and lateral slip sy (combined slip).

    One Magic Formula curve is evaluated at the total slip, and the force points along
    the slip direction (stretched by mu_x_scale lengthwise, giving a friction ellipse).
    Grip drops past the peak, so wheelspin or a locked wheel costs traction and steering.
    """
    sx *= p.slip_stiffness_x
    s = math.hypot(sx, sy)
    if Fz <= 0.0 or s < 1e-12:
        return 0.0, 0.0
    F = lateral_force(s, Fz, p) * grip
    return p.mu_x_scale * F * sx / s, F * sy / s
