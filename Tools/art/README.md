# Pictures and car model of the drive demo

`py build_art.py <raw folder> ../../Assets/DriveDemo/Art` downloads the raw material and writes sky, road, land, tree and grass pictures
(needs numpy and opencv-python). `py build_car.py ../../Assets/DriveDemo/Art/Car.bytes` writes the car (needs numpy and scipy).
The menu *Rosel* in Unity then builds the scenes from them.

| Source | Used for | Licence |
|---|---|---|
| Poly Haven, kloofendal_48d_partly_cloudy_puresky | sky, light and reflections | CC0 |
| Poly Haven, asphalt_02, asphalt_track, forrest_ground_01, aerial_grass_rock, gravelly_sand | road, fields, meadow, road edge | CC0 |
| Poly Haven, pictures of the models fir_tree_01, pine_tree_01, island_tree_01, island_tree_02 | trees and bushes on flat cards | CC0 |

Grass, field rows and road markings are drawn by the script.

The car is made from formulas and outlines in `build_car.py`. Length, width, height, wheelbase, track and wheel sizes follow the published
figures of the Mercedes-AMG C 63 S Coupe (C205); all other lines were drawn by eye and are not factory data. It carries no badges.
The look of the car has no effect on the physics.
