# car_twin: vehicle dynamics digital twin

A vehicle dynamics model in Python, built step by step to learn the field.
"Exact" physics doesn't exist. Every model makes choices about what to leave out.
The real skill, and what FS teams and OEMs look for, is picking the right
fidelity for a question and **validating it against measured data**.

## Run

```
py -m pip install numpy scipy matplotlib
py tests/test_validation.py        # physics checks
py tests/test_fourwheel.py         # physics checks, four-wheel model
py tests/test_controls.py          # ABS, TCS, ESP, wind, slopes
py tests/test_suspension.py        # bumps, geometry, steering torque
py tests/test_measured.py          # C 63 S Coupe against road tests
py tests/test_csharp.py            # C# port against this model (needs the .NET SDK)
py examples/benchmark_c63s.py      # C 63 S against published figures
py examples/acceleration.py        # FS acceleration event (75 m)
py examples/step_steer.py          # transient handling response
```

Pass your own car file: `py examples/acceleration.py cars/my_car.json`.
Plots go to `output/`.

## What is modelled now

Two models share the same car files. **Level 2** (`FourWheelModel`) is the main one.
**Level 1** (`simulate`) is a simple bicycle model, kept as an independent cross-check.

### Level 2: `car_twin/fourwheel.py`

14 degrees of freedom: body in 6 directions, vertical motion and spin of each wheel.
Slip ratio and slip angle with relaxation length, combined slip, springs, dampers,
anti-roll bars, engine and wheel inertia, launch clutch, automatic shifting, rev
limiter, limited-slip differential, tire temperature and pressure, oil temperature,
brakes with stiction. Suspension geometry as curves against wheel travel: roll
centres, anti-dive/lift/squat, camber, toe and bump steer. Self-aligning torque at the
steering wheel.

`car_twin/controls.py`: `DriverAids` wraps a driver function with ABS, TCS and ESP.
`car_twin/environment.py`: air density, wind, road grip, sloped road plane,
bumps (ISO 8608 random roads or any height function).

Simplifications: small roll and pitch angles, linear geometry curves, one temperature
per tire, drag at CG height, rear-wheel drive. The driver aids read true speed and sideslip.

### Validation: `cars/c63s_coupe_c205.json`

Three grip values were fitted to three road-test figures (1.02 g lateral, 34.4 m from
100 km/h, 4.1 s to 100 km/h). Not fitted, used as blind checks:

| | Model | Measured |
|---|---|---|
| 0-200 km/h | 12.9 s | 12.8 s (auto motor und sport) |
| 100-200 km/h | 8.8 s | 8.7 s (same test) |
| 0-60 mph | 3.62 s | 3.7 s (Car and Driver, sedan) |
| quarter mile | 11.8 s at 194 km/h | 11.9 s at 196 km/h (same test) |

**Validated: straight-line acceleration.** Not validated for lack of measurements:
cornering behaviour below and at the limit, suspension motion, temperatures. The car file
lists which values are published and which are estimates.

### C# port: `csharp/RoselVehicleDynamics`

The level 2 model, driver aids and environment as a Unity package without any engine
dependency (`Package Manager > Add package from disk > package.json`). It reads the same
car files. Entry point: `VehicleSimulation.Step()`, 1000 times per simulated second.
`tests/test_csharp.py` replays 11 manoeuvres and compares every state at every step.

### Level 1

| File | Content |
|---|---|
| `car_twin/tire.py` | Pacejka Magic Formula lateral force, load sensitivity, friction ellipse |
| `car_twin/vehicle.py` | 3-DOF nonlinear bicycle model, 4 wheel loads (long. + lat. load transfer), aero drag/downforce, rolling resistance, engine + gearbox, brakes |
| `car_twin/sim.py` | RK4 integrator |
| `cars/example_fs_car.json` | Placeholder data for a combustion FS car. **Replace with your car.** |

Level 1 simplifications: no wheel spin dynamics (slip
ratio), no roll/pitch motion, equal left/right drive force (open diff), load
transfer without suspension delay, simplified combined slip.

## Roadmap

1. *(done in level 2)* **Wheel rotational dynamics and slip ratio.** Each wheel gets its own spin
   state, longitudinal Magic Formula. Needed for traction control and ABS.
2. **Full Pacejka MF 6.x combined slip**, fitted to TTC (FSAE Tire Test
   Consortium) data. Most FS teams have access to it.
3. *(done in level 2: 14 DOF)* **7/14-DOF model.** Four wheels, roll and pitch, springs and dampers,
   anti-roll bars.
4. **Quasi-steady-state lap time simulation.** g-g-V diagram and the four FS
   dynamic events (skidpad, acceleration, autocross, endurance). This is the
   main tool of most FS vehicle dynamics teams.
5. **Validation against logged data** (IMU, wheel speeds, steering angle), then
   parameter identification to fit the model.
6. **Real time.** Port the core to C++ and add torque vectoring (TCS, ABS and ESP are done). Learn
   MATLAB/Simulink in parallel, the standard at German OEMs and suppliers,
   along with IPG CarMaker.

Reading: *Race Car Vehicle Dynamics* (Milliken), *Tire and Vehicle Dynamics*
(Pacejka), *Vehicle Dynamics* (Schramm, Hiller, Bardini: German university standard).
