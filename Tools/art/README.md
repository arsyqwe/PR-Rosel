# Pictures and car model of the drive demo

`py build_art.py <raw folder> ../../Assets/DriveDemo/Art` downloads the raw material and writes sky, road, land and wall pictures
(needs numpy and opencv-python). `py build_plants.py <raw folder> ../../Assets/DriveDemo/Art` writes trees, bushes, grass and stones
(needs numpy, scipy and opencv-python; about 4 minutes and 500 MB of raw files). `py build_car.py ../../Assets/DriveDemo/Art/Car.bytes` writes the car (needs numpy and scipy).
The menu *Rosel* in Unity then builds the scenes from them.

| Source | Used for | Licence |
|---|---|---|
| Poly Haven, sunflowers_puresky | sky, light and reflections | CC0 |
| Poly Haven, belfast_sunset_puresky | the same for the early morning | CC0 |
| Poly Haven, qwantani_moon_noon_puresky | the same for the night | CC0 |
| Poly Haven, asphalt_02, asphalt_track (wear, cracks, repairs and paint are drawn by the shader Rosel/Worn, their places are invented), forrest_ground_01, leafy_grass, grass_path_2, gravelly_sand | road, fields, meadow, road edge | CC0 |
| Poly Haven, roof_tiles, clay_roof_tiles_02, weathered_brown_planks, painted_plaster_wall | roofs and walls of the houses | CC0 |
| Poly Haven, rock_wall_12, concrete_wall_008 | stone wall (stones made paler, mortar darker), concrete | CC0 |
| Poly Haven, models fir_sapling_medium, tree_small_02, jacaranda_tree, searsia_lucida | trees and bushes: models nearby, pictures far away | CC0 |
| Poly Haven, models grass_medium_01, namaqualand_stones_01 | grass, stones | CC0 |
| Barlow Condensed, © 2017 The Barlow Project Authors | letters of the display | SIL Open Font License 1.1, see `Assets/DriveDemo/Art/Fonts/OFL.txt` |

The trees stand in for the kinds seen along the road; they are not the same species. Field rows and road markings are drawn by the script.

The car is made from formulas and outlines in `build_car.py`. Length, width, height, wheelbase, track and wheel sizes follow the published
figures of the Mercedes-AMG C 63 S Coupe (C205); all other lines were drawn by eye and are not factory data. It carries no badges.
The look of the car has no effect on the physics.

The sound of the car is worked out while driving (`CarSynth`), from engine speed, load, boost and slip; no recording is used. It is the pattern of a V8 in general, set by level and not
compared with a recording of the real car.
