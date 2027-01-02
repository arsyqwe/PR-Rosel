# Project Rosel

[![physics](https://github.com/arsyqwe/PR-Rosel/actions/workflows/tests.yml/badge.svg)](https://github.com/arsyqwe/PR-Rosel/actions/workflows/tests.yml)

A drive on the real D-100 road between Yeniçağa and Gerede (Bolu, Turkey) in Unity 6, built from open map data and driven by a 14 degree of freedom vehicle model instead of Unity physics.

[![Driving between Yeniçağa and Gerede](docs/drive.webp)](https://github.com/arsyqwe/car_twin/releases/download/v1.0/drive.mp4)

*Click for the whole film with sound (48 s). A simple path follower steers; every movement of the car comes from the model.
The film shows a local version: its car model and some houses of Yeniçağa are not in this repository. With the files here it looks like this:*

![Measured values, entrance of Gerede, menu, night](docs/views.jpg)

## What is in it

- **Physics:** the model is [car_twin](https://github.com/arsyqwe/car_twin), a Python model checked against road tests and real track logs. Its C# port runs here 1000 times
  per simulated second, at 3 microseconds per step. On every push GitHub checks it against the Python original in 19 manoeuvres.
- **Road and land:** 10.4 km from Yeniçağa and 6.5 km to Gerede. Road line, heights, forests, lakes, streets and the ground plans of the buildings come from
  map and satellite data. Looks and storeys of the houses, kerbs and road markings are mostly estimates.
- **Driving:** ABS, TCS and ESP, tires and brakes that heat up, turbo lag, automatic or manual gears, engine sound worked out from the model while driving,
  four camera views, a mini map, and day, early morning and night.
- **Speed:** 71 to 156 frames per second at 1920 x 1080 over eleven views of the joined map (RTX 4060 Laptop, built game); the slowest is Gerede at night.

What is real, what was noted by eye and what is estimated, place by place: [Tools/d100/README.md](Tools/d100/README.md).

## Install and run

Needs [Unity](https://unity.com/releases/editor/archive) 6000.3.10f1. The download is about 1.3 GB, and the first start takes a while because Unity imports everything.

```
git clone https://github.com/arsyqwe/PR-Rosel.git
```

1. Add the folder in Unity Hub and open it.
2. Open `Assets/D100/D100.unity` and press Play. This is the piece around Yeniçağa.
3. For both towns on one map, run the menu *Rosel > Build Gerede Scene* and then *Rosel > Join Yeniçağa and Gerede* (about 8 minutes together, 2 GB).
   Then open `Assets/Whole/Whole.unity`.

For a game of its own, add the open scene under *File > Build Profiles > Scene List* and build for Windows.
Without a road: `Assets/DriveDemo/Track.unity` and `Assets/DriveDemo/DriveDemo.unity` (test ground).

## Keys

| | |
|---|---|
| W A S D or arrows | throttle, brake, steering; the throttle opens over one second |
| Space | full brake |
| V, B, right mouse button | next camera, look back, look around |
| M, E / Q, R | manual gears, up / down, reverse (standing still) |
| 1, 2, 3 | ESP, TCS, ABS |
| N, T, G | time of day, air temperature, the other town (joined map) |
| Tab, H, Esc | measured values, all keys, menu |

A gamepad works too: left stick, triggers, shoulder buttons for the gears.

## Known faults

- The red and white barriers of two closed streets in Yeniçağa reach about 1 m into the right lane.
- The car drives through houses, trees and parked cars; only rails, walls and barriers stop it.
- The car here is drawn from formulas and has no interior, so the driver's view shows only the road.
- The engine sound was not compared with a recording of the real car.

## Where things are

| | |
|---|---|
| `car_twin/` | copy of the vehicle model; the package in `csharp/` is what Unity uses |
| `Assets/DriveDemo/` | scripts, shaders and the code that builds the scenes |
| `Assets/D100/`, `Assets/Gerede/` | data and scenes of the two pieces of road |
| `Tools/d100/`, `Tools/art/` | Python scripts that make the data, pictures and plants |

## Sources

Map data and Street View imagery © 2026 Google (only looked at, for notes on the road; no picture from it is in this repository). © OpenStreetMap contributors (ODbL).
Microsoft Global ML Building Footprints (ODbL). High Resolution Canopy Height Maps, Meta and World Resources Institute (CC BY 4.0). Copernicus DEM GLO-30, © DLR e.V. 2010-2014 and
© Airbus Defence and Space GmbH 2014-2018, provided under COPERNICUS by the European Union and ESA. Sentinel-2 cloudless 2016 by EOX (CC BY 4.0). Poly Haven (CC0). Barlow Condensed (SIL OFL 1.1).
Details: [Tools/d100/README.md](Tools/d100/README.md) and [Tools/art/README.md](Tools/art/README.md).

Only in the film: car model ["Mercedes-AMG C 63 Coupe S (W205)"](https://sketchfab.com/3d-models/mercedes-amg-c-63-coupe-s-w205-c8f54d07a4ca451ebc4a15f27a4230c3) by GT Cars: Hyperspeed ([CC BY 4.0](http://creativecommons.org/licenses/by/4.0/), changed).

A non-commercial, educational project without any connection to Google or to any car maker.
