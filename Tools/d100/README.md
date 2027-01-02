# D-100, Yeniçağa towards Gerede

10.4 km of the divided state road, from west of the town of Yeniçağa, made from open data. `py build_d100.py <raw folder> ../../Assets/D100/Data --download`
fetches the data and writes the input files; the menu *Rosel > Build D-100 Scene* in Unity builds the scene from them.

Map data and Street View imagery © 2026 Google. Street View was only looked at, for the notes in `observed.py` and some colours; no picture from it is in this
repository. The project is non-commercial and educational. The key K shows all sources in the running scene, and so does the menu (Esc).

| Source | Used for | Licence |
|---|---|---|
| © OpenStreetMap contributors | road line, distance between the carriageways, side roads, villages, mosques, filling station | ODbL, openstreetmap.org/copyright |
| Microsoft Global ML Building Footprints | place, size and direction of 7000 buildings | ODbL |
| High Resolution Canopy Height Maps by Meta and World Resources Institute (2024) | place and height of trees | CC BY 4.0 |
| Copernicus DEM GLO-30 (© DLR e.V. 2010-2014 and © Airbus Defence and Space GmbH 2014-2018, provided under COPERNICUS by the European Union and ESA) | height of land, road and lakes | free licence with this notice |
| NASA SRTM | check of the heights | public domain |
| Sentinel-2 cloudless 2016 by EOX (s2maps.eu), contains modified Copernicus Sentinel data | parcels, brightness and forest of the land; `landcover.py` puts early summer colours on them (estimated) and plants the forest that can be seen from the road | CC BY 4.0 |

Look of the road: `observed.py` lists where steel rails, concrete barriers, the stone wall, kerbs and planting stand; `FurnitureBuilder.cs` places lamps,
the board bridge, boards, warning signs, traffic lights, shelters, the concrete works and marker posts. All of this was noted by eye from street level
pictures of 2014 to 2026 (Google Street View, eastbound lane; places good to about 30 m) and the cover picture of "Gerede-Yeniçağa-Bolu Yolu, Temmuz 2016"
by Mustafa Kemal Dalman (youtube.com/watch?v=uE3gLhMxUyE). No picture, texture or measurement from either is part of this project: boards and the wall
picture are drawn by `observed.py`. The westbound edge was only seen from across the road. Season: early summer, green.

Rails, barriers and the wall stop the car; kerbs are drawn only and the car drives over them without a bump. The traffic lights always show green.
Missing: the weigh station west of the crossroads, separate turning lanes, moving traffic.

`DetailsBuilder.cs` adds what the pictures show of markings (arrows, bars, the closed area beside the stone wall), signs, paved ground and the concrete
works. Places are good to about 30 m. Estimated: the size of the works. The paved
ground is where the satellite picture shows it; it is only drawn: the tyres still find grass there, and nothing stops the car at a silo.

Heights were checked against a second source: the first version used SRTM of 2000, smoothed over 200 m, and the road was up to 3.5 m (1.7 m rms) away from the
Copernicus data. Both sources lie in the same place (no shift). Now the road follows Copernicus within 0.5 m rms. The data sees roofs and trees too.

Yeniçağa: place, size and direction of the buildings, streets, mosques, filling stations, outline of the lake and the towers of the high voltage lines are
real. Estimated: kind and storeys of the buildings, kerbs along the road through the town, the narrow median, ground between the houses. No pictures of the
inside of the town were at hand, so the look of single buildings and their colours are not those of the real place.

Fitted: in the town (x from -6400 to -4800) the footprints are moved 6.0 m east and 1.5 m south (`TOWN_SHIFT` in `scenery.py`), because the picture they were
traced from lies off there. The shift is the one that takes the fewest buildings off the mapped streets (overlap 7662 before, about 1980 after, same direction in
every 200 m of the town); the villages before and after the town need none and are not moved.

Between the houses (`TownBuilder.cs`, `town.py`): which ground is paved or trodden comes from the satellite picture (grey or brown instead of green, 10 m per
pixel). Fourteen shops and offices carry their real name near their real place (OpenStreetMap), in plain letters without logos. Estimated: all other shops and
their signs, footways, yards, garden walls, sheds, poles with wires, parked cars (no particular make). Pines in front of the works east of the town were seen in
street level pictures. All of it is only drawn: the car drives through walls and parked cars.

Houses (`HouseBuilder.cs`): about 1560 of the 8817 buildings lie within 650 m of the road and are modelled, the others are simple. Place, size and direction come
from the map. The kinds follow what stands along this road (long whitewashed houses of one storey, white houses of two storeys with balconies and wide
eaves, orange tiles, chimneys, solar water heaters) and descriptions of old houses in Bolu province (stone ground floor with a plastered timber frame
above). Three houses beside the junction at x = 2200 were matched to the pictures in kind and colour; for all others the kind is a guess from the size of the building
and the number of neighbours. The power line at the junction was seen; the spacing of its poles is an estimate.

Estimated, not measured: lane and shoulder widths, road markings, crossfall and banking, size of kerbs, barriers, wall, lamps and boards; storeys, kind, colours, windows and roofs
of the houses (see below); kind of the trees; text and place of the road signs (villages from the map, look by hand); the filling
station, which is moved clear of the road. The road height is smoothed over 80 m: long climbs are right, small bumps
and dips are missing. Side roads join as mapped (shape and place real; widths, wider mouths, markings, stop signs and the way into the filling station
estimated). The underpass at the middle of the section is missing: its road ends at the slope. No overpass crosses this section on the map.

The first download of the tree heights needs `rasterio`; everything else needs numpy, opencv-python and Pillow.

Colours of the asphalt, rails, kerbs, stone wall, grass, leaves and sky were set by eye against street level pictures taken in June (14 places along the
road, side by side). They are not measured, and no picture or texture from there is used. Parts of the road that were only seen in winter pictures look
greener here than in those.

Light: the sun gives level ground about five times the light of the sky, as on a clear day (estimate; it was 1.7 times before, which washed the shadows
out). Shadows reach 320 m.

Streets of Yeniçağa and the roads on the south shore of its lake have asphalt at least 5.5 m wide (`pave` in `scenery.py`): an estimate, the map does not say
what they are made of. Buildings of the one map that stand on a road of the other are left out. The parked cars are bodies without a make, drawn by
`cars3d.py`; `py parked.py ../../Assets/D100/Data` writes them.

## Ground, lake and halls

Grass away from the main road (`MeadowGrass`) stands where the satellite picture shows neither wood, field nor yard. The outline of the lakes is from the map; where
reeds stand along the shore, how high they are, and the depth the colour of the water suggests are estimates. Large halls and stores have the ground plan of the
map; sheeting, doors, windows, rooflights and small offices are estimated (`HallBuilder`). The pattern of the sheeting is drawn by `Tools/art/build_art.py`. Ground
the map calls paved is shown as earth and gravel, because that is the colour the satellite sees.

## Closed streets, the lake and the night

Most streets of the town are only to be seen: red and white barriers close them, and in the town the car stays within 5 m of an open street or 15 m of the main
road (`streets.py`, `HillRoad`). The barriers do not exist in the real town. Open are the way through the gate, the street behind the mosque, the street before it
and the way to the lake. The map also has a road along the lake; it is left out because somebody who knows the place says that it is not there. Only 75 m on
either side of the way to the lake stay, an estimate.

The lake mirrors the scene: `LakeMirror` draws it once more from below the water, within 240 m of the shore. Key N goes from day to early morning to night (`Night`). The headlights throw a low beam for driving on the right; its shape is an estimate, not measured. Colour,
brightness and range of street lamps and headlights, the moon and the lit windows are estimates set by eye; only the 56 nearest lamps give real light.

## Second piece: to Gerede, and one map out of both

`py build_d100.py <raw folder> ../../Assets/Gerede/Data --gerede --download`, then *Rosel > Build Gerede Scene* (about 7 minutes). 6.5 km of the D-100 from the
crossing where the first piece ends to the roundabout of Gerede, with the town, as a scene of its own in the same coordinates. The built files
(`Assets/Gerede/Generated`, `Gerede.unity`, 1.7 GB) are not in git. The values that differ from the first piece stand in `gerede.py`; sources and licences as above.

*Rosel > Join Yeniçağa and Gerede* (about 2 minutes, after both scenes are built) makes `Assets/Whole/Whole.unity`, also not in git: everything west of
x = 2600 m from the first piece, everything east of it from the second. Both follow the same data there; their roads differ by 4 mm in height.
It uses the built files of both pieces, so build it again after either of them. In the game, G takes the car to Gerede and back to Yeniçağa.

Real: road line, height, forests (canopy height), lake, streets, which of them are main streets, 10,000 footprints (OpenStreetMap, and Microsoft's where
OpenStreetMap has none), the works of the leather industry, mosques, power lines, and the names of twenty shops and offices.
Noted by eye from a screen recording of street level pictures, up to the first crossroads of the town (x = 7150): guard rails, kerbs, lamps, planting,
boards, the beam with cameras, sports centre, hostel. Estimated: everything else, above all storeys and looks of the houses, shop fronts, kerbs and planting
east of that crossroads.

Only the main streets can be driven; barriers close the rest. Buildings more than 130 m from a road that can be driven are plain.
Simplified: the cross street below the bridge of the D-100 at x = 8608 ends at the slope on both sides.
