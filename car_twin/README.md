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
py examples/get_corvette_data.py   # real track logs of a 1963 Corvette Grand Sport (1.6 GB)
py examples/corvette_fit.py        # find its tire values from three runs
py examples/corvette_replay.py     # drive the model with the inputs of laps at Laguna Seca (4 min)
py examples/uncertainty_c63s.py    # how much the estimated values matter (2 min)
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

Three grip values were fitted to three road-test figures (0.98 g lateral, 34.4 m from
100 km/h, 4.1 s to 100 km/h). Not fitted, used as blind checks (all of the coupe):

| | Model | Measured |
|---|---|---|
| 0-200 km/h | 12.90 s | 12.8 s (auto motor und sport) |
| 100-200 km/h | 8.80 s | 8.7 s (same test) |
| 0-60 mph | 3.62 s | 3.8 s (Car and Driver) |
| 0-100 mph | 8.32 s | 8.3 s (same test) |
| 0-150 mph | 19.54 s | 19.6 s (same test) |
| quarter mile | 11.78 s at 120 mph | 12.0 s at 121 mph (same test) |
| 70-0 mph | 43.5 m | 46.0 m (same test; the two magazines differ by 5%) |

Inertia and CG height come from the measured ratios of 104 passenger cars in NHTSA's database
(SAE 1999-01-1336). Rolling resistance and tire radius come from EPA road-load data for the C 63
coupe. Not found in any public source, so still estimates: springs, dampers,
suspension geometry, clamp forces and most tire coefficients.

How much the estimates matter: 48 versions of the car with the uncertain values varied
(springs and roll stiffness 25%, dampers 40%, tire stiffness 20%, ...; ranges are judgement).

| | Car file | 90% of versions |
|---|---|---|
| 0-100 km/h | 4.10 s | 3.95 - 4.31 s |
| 0-200 km/h | 12.9 s | 12.5 - 13.4 s |
| 100-0 km/h | 34.4 m | 33.0 - 36.0 m |
| max lateral | 0.98 g | 0.94 - 1.02 g |
| roll | 3.2 deg/g | 2.6 - 3.8 deg/g |
| lateral g, same steering step at 100 km/h | 0.39 g | 0.32 - 0.52 g |
| yaw response time (90%) | 0.26 s | 0.21 - 0.36 s |
| yaw overshoot | 5% | 1 - 9% |

Straight-line results are solid; steering response needs driving data from a real car.

**Cornering, checked against real driving.** Stanford's Revs database has logs of a 1963 Corvette
Grand Sport driven at the limit. `car_twin/identify.py` fits tire grip and stiffness, centre of gravity
height, yaw inertia and roll values to three runs at Palm Beach (1, 2 and 4). It uses the measured slip
of each rear wheel, taken from the wheel sensor pulses. Everything below was not used for fitting;
Laguna Seca is a different, hilly track.

Tire forces from measured slip (`corvette_fit.py`, axle loads from measured vertical acceleration):

| | Lateral acceleration explained | Grip above 0.97 g, model / measured |
|---|---|---|
| Palm Beach, runs 3 and 5 | 98.8%, 99.0% | 95.9%, 96.7% |
| Laguna Seca, L1, L2, L3 | 97.1%, 96.1%, 97.7% | 99.3%, 99.8%, 102.0% |

Full 14-DOF simulation (`corvette_replay.py`) with recorded steering plus small corrections by a virtual
driver (0.2-0.3 deg rms on top of 2-2.5 deg):

| | Run 3 | Run 5 | L1 | L2 | L3 |
|---|---|---|---|---|---|
| Yaw rate explained * | 99.3% | 99.0% | 98.8% | 97.6% | 98.3% |
| Lateral acceleration explained * | 99.3% | 99.3% | 98.5% | 97.6% | 98.0% |
| Body roll explained * | 95.0% | 94.5% | 91.6% | 91.8% | 93.4% |
| Sideslip explained * | 81.1% | 80.2% | 79.0% | 65.9% | 69.8% |
| Pieces ending in a spin the real car did not have | 0 of 23 | 1 of 24 | 7 of 25 | 19 of 58 | 9 of 48 |
| The same before the wheel slip was used | 5 | 13 | 10 | 30 | 17 |

\* only pieces without a spin, which include easy straights. More pieces now survive, so the first four
rows cover harder driving than earlier versions of this table.

What fixed half of the spins: the simulated rear tires were too soft under power, so they span up when
leaving corners. The wheel sensors show that braking and driving stiffness is about 1.5 times the cornering
stiffness in the fit (`slip_stiffness_x`; the cornering value includes steering and suspension flex), and that the tires roll
4-5% larger than listed. In a simulated test the fitting tool now finds grip, stiffness, inertia and centre of
gravity height within 5%.

**Open problem:** 36 of 178 pieces still end in a spin, most of them at Laguna Seca, and sideslip is the
weakest signal. Body roll is 0.6-2.4 points worse than before on all five runs. These logs are no longer fully fresh:
earlier versions were checked against them too. No car value was fitted to any of them.
The C 63 S does not use `slip_stiffness_x` yet (no measurement for it), so all this supports the physics, not
the estimated C 63 S values.

![Corvette replay](output/corvette_replay.png)

Data: J. C. Kegelman and J. C. Gerdes, *2013 Targa 66* (https://purl.stanford.edu/yf219gg2055) and
*2013 Monterey Motorsports Reunion* (https://purl.stanford.edu/tt103jr6546), Revs Vehicle Dynamics
Database, Stanford Digital Repository (ODC-By 1.0).

**Validated: straight-line acceleration.** Not validated for lack of measurements:
cornering behaviour below and at the limit, suspension motion, temperatures. The car file
lists which values are published and which are estimates.

### C# port: `csharp/RoselVehicleDynamics`

The level 2 model, driver aids and environment as a Unity package without any engine
dependency (`Package Manager > Add package from disk > package.json`). It reads the same
car files. Entry point: `VehicleSimulation.Step()`, 1000 times per simulated second.
`tests/test_csharp.py` replays 12 manoeuvres and compares every state at every step.

The package sample **Drive Demo** (Package Manager > Samples > Import) drives a car object:
`VehicleBridge` moves body and wheels, `DriverInput` reads keyboard and gamepad (1/2/3 switch ESP, TCS
and ABS), `Dashboard` shows speed, gear, g-forces and tires, `CarSound` makes engine and tire sound. Flat road, no collisions yet.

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
7. **Fuel mass and ride-height aero.** Fuel load moves mass and CG; drag and downforce change
   with ride height. Both need data for the car first.

Reading: *Race Car Vehicle Dynamics* (Milliken), *Tire and Vehicle Dynamics*
(Pacejka), *Vehicle Dynamics* (Schramm, Hiller, Bardini: German university standard).
