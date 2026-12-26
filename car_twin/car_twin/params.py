"""Vehicle parameters, loaded from a JSON file so the model is separate from the car."""
from dataclasses import dataclass
import json
from pathlib import Path

from .tire import TireParams

G = 9.81


@dataclass
class VehicleParams:
    name: str
    mass: float            # total mass incl. driver (kg)
    wheelbase: float       # L (m)
    weight_front: float    # static front weight fraction (0..1)
    cg_height: float       # h (m)
    yaw_inertia: float     # Iz (kg m^2)
    track_front: float     # (m)
    track_rear: float      # (m)
    roll_stiff_front: float  # share of lateral load transfer taken by the front axle (0..1)

    rho_air: float         # air density (kg/m^3)
    CdA: float             # drag coefficient * frontal area (m^2)
    ClA: float             # downforce coefficient * area (m^2), positive = downforce
    aero_balance_front: float  # share of downforce on the front axle (0..1)
    crr: float             # rolling resistance coefficient

    torque_curve_rpm: list   # engine/motor speed points (rpm)
    torque_curve_nm: list    # torque at those points (Nm)
    redline_rpm: float
    gear_ratios: list        # one entry for a single-speed EV
    final_drive: float
    drivetrain_eff: float

    max_brake_force: float   # total brake force at full pedal (N)
    brake_bias_front: float  # share of brake force on the front axle (0..1)
    max_steer_deg: float     # road-wheel steer limit (deg)

    tire_front: TireParams
    tire_rear: TireParams
    idle_rpm: float = 700.0        # (never above launch_rpm)
    cruise_rpm: float = 0.0        # automatic changes up to stay near this at light throttle; 0 = always sporty
    launch_rpm: float = 0.0  # engine held here by clutch slip at low speed (0 = EV / no clutch)

    # --- Used by the four-wheel model only -------------------------------------
    # Suspension values are per wheel, measured at the wheel. None = not provided.
    overhang_front: float = 0.0    # body beyond the axles, for contact with guard rails (m)
    overhang_rear: float = 0.0
    body_width: float = 0.0        # 0 = the body touches nothing
    roll_inertia: float = None     # Ixx (kg m^2)
    pitch_inertia: float = None    # Iyy (kg m^2)
    spring_front: float = None     # (N/m)
    spring_rear: float = None
    damper_front: float = None     # (N s/m)
    damper_rear: float = None
    roll_stiffness: float = None   # total, springs + anti-roll bars (N m/rad)
    unsprung_front: float = None   # mass moving with one wheel (kg)
    unsprung_rear: float = None
    bump_travel: float = 0.08      # wheel travel to the bump stop (m)

    # Suspension geometry as linear curves against wheel travel. This describes any
    # layout (double wishbone, multi-link, strut) by what it does to the wheel.
    # Bump travel is positive; negative camber = top leaning inwards; toe-in positive.
    roll_centre_front: float = 0.0   # height (m)
    roll_centre_rear: float = 0.0
    anti_dive: float = 0.0         # front: link lift per N of braking force (side-view slope)
    anti_lift: float = 0.0         # rear, braking
    anti_squat: float = 0.0        # rear, driving
    camber_front: float = 0.0      # static (rad)
    camber_rear: float = 0.0
    camber_gain_front: float = 0.0  # (rad per m of bump)
    camber_gain_rear: float = 0.0
    toe_front: float = 0.0         # static, per wheel (rad)
    toe_rear: float = 0.0
    bump_steer_front: float = 0.0  # toe-in per m of bump (rad/m)
    bump_steer_rear: float = 0.0
    ackermann: float = 0.0         # 0 = both front wheels parallel, 1 = both aim at the turn centre
    mechanical_trail: float = 0.0  # front (m)
    steering_ratio: float = 15.0   # steering wheel angle / road wheel angle
    aero_side_x: float = 0.0       # side wind force acts this far ahead of the CG (m)

    wheel_inertia: float = None    # one wheel + tire + disc (kg m^2)
    reverse_ratio: float = 3.0     # reverse gear
    engine_inertia: float = 0.0    # crankshaft side (kg m^2)
    engine_drag_nm: float = 0.0    # engine braking torque at closed throttle (Nm)
    shift_time: float = 0.0        # push lost per shift, as seconds without any (s); the clutch opens and closes in this time each
    diff_lock: float = 0.0         # limited-slip: max locking torque / axle torque (0 = open)
    diff_lock_coast: float = -1.0  # same when the engine brakes the car; -1 = like diff_lock
    diff_slip_speed: float = 3.0   # wheel speed difference that calls up most of it (rad/s)

    CyA: float = 0.0               # side force coefficient * area, per rad of airflow angle (m^2)
    T_air: float = 20.0            # (degC), when no Environment is given
    disc_capacity_front: float = 0.0  # heat to warm one front brake disc (J/K); 0 = brakes without temperature
    disc_capacity_rear: float = 0.0
    disc_area_front: float = 0.0   # surface of one disc that air cools, ventilation ducts included (m^2)
    disc_area_rear: float = 0.0
    fade_temp: float = 400.0       # above this the pads lose friction (degC)
    fade_rate: float = 0.0013      # share lost per K above it, at most half
    kickdown_delay: float = 0.0    # the automatic waits this long before each downshift (s)
    downshift_step: int = 9        # and changes down by at most this many gears at once
    turbo_lag: float = 0.0         # time constant of boost pressure at 2000 rpm (s), shorter at higher revs; 0 = no turbo
    na_torque_nm: float = 0.0      # torque the engine makes before the turbos help (Nm)
    oil_heat_fraction: float = 0.10  # share of engine power that ends up in the oil
    oil_friction_share: float = 0.0  # share of the engine drag power (engine_drag_nm) that heats the oil
    oil_heat_capacity: float = 40000.0  # oil + metal it heats (J/K)
    oil_cool_base: float = 40.0    # (W/K)
    oil_cool_speed: float = 4.4    # ram-air cooling (W/K per m/s)
    oil_thermostat: float = 85.0   # the cooler starts to open here (degC)
    oil_thermostat_range: float = 20.0  # and is fully open this much higher (K)
    oil_leak: float = 0.05         # share of the cooling that is left with the cooler closed
    oil_limit: float = 130.0       # engine torque is reduced above this (degC)

    # Derived geometry
    @property
    def a(self) -> float:
        """Distance CG -> front axle (m)."""
        return self.wheelbase * (1.0 - self.weight_front)

    @property
    def b(self) -> float:
        """Distance CG -> rear axle (m)."""
        return self.wheelbase * self.weight_front

    @classmethod
    def from_json(cls, path) -> "VehicleParams":
        data = json.loads(Path(path).read_text(encoding="utf-8"))
        data = {k: v for k, v in data.items() if not k.startswith("_")}
        data["tire_front"] = TireParams(**data["tire_front"])
        data["tire_rear"] = TireParams(**data["tire_rear"])
        return cls(**data)
