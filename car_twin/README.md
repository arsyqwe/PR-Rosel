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
py examples/road_tire_shape.py     # tire curve shape from a published road tire measurement
py examples/tire_warmup.py         # tire warm-up and cooling from a published measurement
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
`sport=True` works like AMG's ESP Sport Handling: about 30% wheelspin at launch and a slide of 10 - 15 degrees before
the aids step in. How much it allows is a judgement, not AMG data. 0-100 km/h from idle: 4.08 s normal, 4.20 s sport, 4.39 s all off.
`car_twin/environment.py`: air density, wind, road grip, sloped road plane,
bumps (ISO 8608 random roads or any height function), hills (`terrain`: slope at every place; the car gets
light over a crest and heavy in a dip, checked against v^2 / R), guard rails
(`barrier`: in the EN 1317 crash at 110 km/h and 20 degrees the car leaves along the rail at 82 km/h).

Simplifications: small roll and pitch angles, linear geometry curves, two temperatures
per tire, drag at CG height, rear-wheel drive. The driver aids read true speed and sideslip.

### Validation: `cars/c63s_coupe_c205.json`

Three grip values were fitted to three road-test figures (0.98 g lateral, 34.4 m from
100 km/h, 4.1 s to 100 km/h). Not fitted, used as blind checks (all of the coupe):

| | Model | Measured |
|---|---|---|
| 0-200 km/h | 12.77 s | 12.8 s (auto motor und sport) |
| 100-200 km/h | 8.71 s | 8.7 s (same test) |
| 0-60 mph | 3.47 s | 3.8 s (Car and Driver); known deviation, see below |
| 0-100 mph | 8.23 s | 8.3 s (same test) |
| 0-150 mph | 19.36 s | 19.6 s (same test) |
| quarter mile | 11.74 s at 121 mph | 12.0 s at 121 mph (same test) |
| 70-0 mph | 43.6 m | 46.0 m (same test; the two magazines differ by 5%) |

0-60 mph is 9% too quick. The model changes from 2nd to 3rd gear at exactly 60 mph, so a shift 0.04 s earlier
or later moves this figure by 0.13 s; at 58 and 62 mph the change of tire shape made no difference.
The likely cause is the launch surface. The rear grip was fitted to auto motor und sport's 4.1 s; with 10% less of it
(`launch_grip.py`) 0-60 mph takes 3.79 s, the quarter mile 12.01 s and 0-150 mph 19.73 s, all within 1% of Car and Driver,
and 0-100 mph 8.57 s (3% slow). One set of tires cannot match both magazines, so the car file keeps the first.

**Severe lane change, no result yet.** auto motor und sport drove the coupe through a double lane change at 144.0 km/h. In
`lane_change_c63s.py` (ISO 3888-1 course) the simulated driver still reaches 19 - 21 cm past the cones at 144 km/h, and 6 - 7 cm at
120 km/h. The magazine's course and timing are not published and the simulated driver is far from perfect, so this
neither supports nor refutes the handling of the car.

Inertia and CG height come from the measured ratios of 104 passenger cars in NHTSA's database
(SAE 1999-01-1336). Rolling resistance and tire radius come from EPA road-load data for the C 63
coupe. Not found in any public source, so still estimates: springs, dampers,
suspension geometry, clamp forces and most tire coefficients. The shape of the tire curve is measured, but
on another road tire (see below).
The springs follow the closest rival: owners of the BMW M4 (F82) report its factory spring rates, and the C 63 S
gets the same ride frequencies (about 1.4 Hz in front, 1.7 Hz at the rear). That replaced a guess of 1.8 and 2.0 Hz.
Roll stiffness and its split between front and rear are still guesses, and the split matters most for power slides.

How much the estimates matter: 48 versions of the car with the uncertain values varied
(springs and roll stiffness 25%, dampers 40%, tire stiffness 20%, lift from none to 78 kg, ...; ranges are judgement).

| | Car file | 90% of versions |
|---|---|---|
| 0-100 km/h | 4.06 s | 3.87 - 4.24 s |
| 0-200 km/h | 12.8 s | 12.4 - 13.1 s |
| 100-0 km/h | 34.4 m | 32.9 - 35.9 m |
| max lateral | 0.98 g | 0.94 - 1.02 g |
| roll | 3.2 deg/g | 2.6 - 3.9 deg/g |
| lateral g, same steering step at 100 km/h | 0.39 g | 0.31 - 0.54 g |
| yaw response time (90%) | 0.26 s | 0.21 - 0.40 s |
| yaw overshoot | 5% | 2 - 11% |

Straight-line results are solid; steering response needs driving data from a real car.

**Turbo lag.** The throttle acts at once on the torque a 4.0 litre engine makes without boost (350 Nm, estimated); the rest
waits for the turbos. The delay comes from another engine, GM's 2.7 litre turbo (90% of peak torque after 1.93 s at 1500 rpm),
and was not fitted to the C 63. In-gear times of a C 63 S estate (listing at auto.ae, test not named) from 60 to 100 km/h:

| | With lag | Without | Measured |
|---|---|---|---|
| 4th gear | 3.54 s | 3.19 s | 3.5 s |
| 5th gear | 4.95 s | 4.50 s | 5.4 s |

The automatic gearbox waits 0.45 s before a downshift and drops two gears at a time. Both are estimates from a patent and from
owners of the previous C 63, not fitted. Rolling starts then come out closer to Car and Driver's figures (read second-hand,
model year not stated): 30-50 mph 1.87 s (1.71 s with an instant gearbox, 1.9 s measured), 50-70 mph 2.64 s (2.16 s, 2.9 s measured).
Another second-hand reading of the same magazine's coupe test gives 2.3 s and 2.6 s instead, so these two figures are not settled.
From 5 to 60 mph there is no downshift, and the model is still 10% too quick: 3.89 s against 4.3 s.

**Gear changes and standing still.** The clutch opens and closes smoothly: a change loses as much push as a full break of
0.1 s. A sudden break made the freed wheels ring against the tires, and the car braked with 0.8 g for an instant. Between forward
and reverse the automatic takes 0.6 s (a judgement). A tire that slides holds no more deflection than at its peak force; without
that limit a car stopping with locked wheels was thrown back at up to 1.3 m/s, now 0.8, within what the tires can store.

**Brake heat.** Each disc has a temperature: 95% of the brake heat goes in, air and radiation take it out. Mass and surface are
estimated from the disc sizes. Above 400 degC the pads lose friction (judgement, no measurement of these pads was found). Ten full
stops from 200 to 80 km/h within 133 s bring the front discs to 770 degC. The stopping distance hardly changes until then,
because the brakes are about twice as strong as the tires need.

**Grass.** Each wheel feels the ground under it (`Environment.ground`). Grip on short dry grass is 38% of dry asphalt, fitted to
measured stops with ABS (0.43 - 0.50 g, Bartlett and Wright, ARJ 18(3), 2008, read in a forum summary); the model gives 0.46 g.
Not used in the fit: locked wheels from 40 km/h on short dry rye-grass, 16.7 m in the model against 17 m measured (Cenek et al.,
New Zealand; another car). Rolling resistance on grass (0.05 extra) is a judgement. Wet or long grass is not modelled.

**Lift.** No lift figure for the C 63 S coupe was found, so it gets the mean of close relatives measured by sport auto /
auto motor und sport at 200 km/h: 32 kg of lift in front and 16 kg at the rear (older C 63 AMG 35/42, BMW M2 16/12,
M2 Competition 37/12, Audi RS5 40/3, BMW M4 F82 rear 12). It makes the car understeer a little more when fast: 0.40 g
instead of 0.41 g for the same steering at 200 km/h.

**Temperatures.** Tire warm-up is fitted to a measured 235/40 R19 road tire (Chalmers University, 2024,
`tire_warmup.py`): warming on a drum at 80 km/h and cooling at standstill. Checked on data left out of the fit,
the same tire on a car at constant speed: 44.8 degC against 42.7 measured at 80 km/h, 47.9 against 46.6 at 105 km/h.
Cold tires also roll up to 44% harder, as measured. Engine oil has a thermostat and stays inside the 78 - 100 degC
that W205 C 63 owners report on the road; before, it cooled to 34 degC at a steady 120 km/h. The oil is heated by engine
power and by engine friction. The share of friction is fitted to one figure for another petrol car, about 10 minutes to
warm oil in summer city traffic (SAE 2005-01-3896, read second-hand); the model then needs 13.4 minutes from 0 degC, against
about 14 measured in winter, which was not used in the fit. "Warm" is taken as 80 degC.

**Automatic gearbox.** The C 63 S now changes up at light throttle (6th gear and 1600 rpm at 80 km/h, before 5500 rpm), kicks
down with the pedal and holds its gear while braking for a corner. The shift points are estimates; engine speed at 120 km/h
in 7th gear agrees with EPA data. At full throttle nothing changed.

Settled oil temperature is 94 - 99 degC from 50 to 250 km/h.
Each tire has two temperatures: a thin surface that sets the grip, and the body that sets the pressure. The surface heats
by about 13 K in a five second corner and cools again on the straight, while the body moves by 1 K; a published track test
shows the same pattern (Vehicles 2024, 6, 1637). Surface mass, heat flow to the body and the share of sliding heat are
scaled from a Formula One tire model that was fitted to track data (W. J. West, University of Pretoria).
A spinning wheel is cooled by its own speed, as on the drum of the measurement, and on soft ground only a quarter of the
sliding heat reaches the tire (a judgement). The loss of grip stops growing 50 K above the best temperature (a judgement): the force curve was
measured on a sliding tire and already holds the heat of that slide. Before, a locked wheel lost half its grip, and 130-0 km/h without
ABS took 100 m; now 75 m, 77% of the braking with ABS (the measured tire kept 80% at 79% slip). With ABS nothing changed.
Ten seconds of power slide without aids now bring the surface to about 350 degC, which cannot be checked: no
measurement was found. It does not run away: a burnout on the spot in first gear settles near 380 degC after 30 s. Tread rubber (SBR)
breaks down between about 290 and 480 degC in the laboratory, so such a tire should smoke, but the model has no loss of rubber.
The Unity demo starts with tires as warm as in steady driving (22 K above the air), not at their best temperature of 75 degC:
0-100 km/h then takes 4.21 s instead of 4.08 s. The figures in the tables are for tires at 75 degC.
Known weakness: in a made-up lap at over 200 kW mean power the front tires settle near 100 degC and the rear near 115 degC,
or 100 - 125 degC if every stop is a full one. ABS and traction control now aim at 80% of the slip where the tire's own
curve peaks (a judgement: the peak is at 13.5% slip, and NHTSA report DOT HS 809 747 gives 10 - 20% for dry asphalt and
15% for one measured tire, but its slip tables are for stops without ABS); a fixed 15% had been past the peak of the new curve and made 8 - 11 K more heat. Michelin quotes 70 - 105 degC for its Cup track tire, so this is probably still
too hot. No temperature log of a real C 63 S was found.

**Cornering, checked against real driving.** Stanford's Revs database has logs of a 1963 Corvette
Grand Sport driven at the limit. `car_twin/identify.py` fits tire grip and stiffness, centre of gravity
height, yaw inertia and roll values to three runs at Palm Beach (1, 2 and 4). It uses the measured slip
of each rear wheel, taken from the wheel sensor pulses. Laguna Seca is a different, hilly track. No value was
fitted to the runs below, but L1 was used to find out what the model did wrong. Runs 3, 5, L2 and L3 were only
simulated after all values were frozen.

Tire forces from measured slip (`corvette_fit.py`, axle loads from measured vertical acceleration):

| | Lateral acceleration explained | Grip above 0.97 g, model / measured |
|---|---|---|
| Palm Beach, runs 3 and 5 | 98.8%, 99.1% | 96.4%, 97.2% |
| Laguna Seca, L1, L2, L3 | 97.0%, 96.0%, 97.5% | 100.3%, 101.4%, 103.1% |

Full 14-DOF simulation (`corvette_replay.py`) with recorded steering plus small corrections by a virtual
driver (0.2-0.3 deg rms on top of 2-2.5 deg):

| | Run 3 | Run 5 | L1 (development) | L2 | L3 |
|---|---|---|---|---|---|
| Yaw rate explained * | 99.5% | 99.3% | 98.7% | 98.4% | 98.8% |
| Lateral acceleration explained * | 99.3% | 99.1% | 98.3% | 97.7% | 98.3% |
| Body roll explained * | 95.6% | 94.4% | 93.2% | 92.6% | 94.4% |
| Sideslip explained * | 82.9% | 80.4% | 79.0% | 73.1% | 74.1% |
| Pieces ending in a spin the real car did not have | 0 of 23 | 0 of 24 | 0 of 25 | 1 of 58 | 0 of 48 |
| The same in the previous version | 0 | 1 | 7 | 19 | 9 |

\* only pieces without a spin, which include easy straights. More pieces now survive, so the first four
rows cover harder driving than earlier versions of this table.

What fixed the spins:

- **Grip past the peak.** The model lost grip once a tire slipped more than about 10%. The measured rear grip
  still rises up to 17% slip, the highest in the logs. Tire shape `C` is now 1.0, chosen by comparing four
  curve shapes. Where the real grip drops is unknown, so bigger slides may be too forgiving. The front tires
  use the same shape, which is an assumption.
- **Differential.** Under power both rear wheels turn at almost one speed. On the overrun the locking torque is 0.30
  of the axle torque (`diff_lock_coast`).
- **Engine braking.** The virtual driver now counts it before using the brakes.
- Before that: rear tires that were too soft under power (`slip_stiffness_x`) and rolled 4-5% larger than listed.

**Still open:** sideslip is the weakest signal. With recorded steering only, without the virtual driver, 18 of 58
pieces of L2 and 7 of 48 of L3 still end in a spin. The suspension sensors show aerodynamic lift at the front
(about 0.7 m^2 of lift area), which is not in the model because the rear is unclear. Centre of gravity height is
poorly known from single runs (0.20 to 0.49 m; all three together give 0.41 m). These logs are not fully fresh:
earlier versions were checked against them too.

**What this means for the C 63 S.** The shared physics is better supported, but the Corvette's vintage racing
tires say nothing about modern road tires, so none of their values were taken over. The C 63 S uses the curve
shape of a ContiSportContact 225/45 R17 instead, measured on dry asphalt up to 95% braking slip and 20 degrees of slip
angle (`road_tire_shape.py`): `C` 1.49 and `slip_stiffness_x` 1.31. A winter tire from the same test gives 1.50 and
1.23. Its own grip was fitted again to the same three road tests. Leaving a corner in second gear without driver
aids, the car now slides 4.5 degrees at 70% throttle and spins after 1.3 s at full throttle. It is still another
tire than the one on the C 63 S, and no slide of a real C 63 S was available to check against.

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
`tests/test_csharp.py` replays 19 manoeuvres and compares every state at every step.

The package sample **Drive Demo** (Package Manager > Samples > Import) drives a car object:
`VehicleBridge` moves body and wheels, `DriverInput` reads keyboard and gamepad (1 switches ESP between
on, sport and off, 2/3 switch TCS and ABS; it starts in sport), `Dashboard` shows speed, gear, g-forces and tires, `CarSound` makes engine and tire sound,
`TireEffects` draws smoke and skid marks, `CarDetails` holds the brake calipers still and lights the brake lamps, `RoadsideGrass` grows grass and strews stones beside a `HillRoad`,
`TreeField` draws trees as models near the camera and as pictures farther away,
`TrackSurface` says where the tarmac ends. T changes the air temperature, C starts with cold oil and tires. `HillRoad` is a
divided road through real terrain, made from map data, with side roads that open the guard rails. Each edge
is open, a kerb, a steel rail, a concrete barrier or a stone wall; the car hits the last three (`barrier`), nothing else. The S key eases the brake over the last 3 m/s, as a driver does; Space does not.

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
