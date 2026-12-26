# D-100, Yeniçağa towards Gerede

6.8 km of the divided state road, made from open data. `py build_d100.py <raw folder> ../../Assets/D100/Data --download`
fetches the data and writes the input files; the menu *Rosel > Build D-100 Scene* in Unity builds the scene from them.

| Source | Used for | Licence |
|---|---|---|
| © OpenStreetMap contributors | road line, distance between the carriageways, side roads, villages, mosques, filling station | ODbL, openstreetmap.org/copyright |
| Microsoft Global ML Building Footprints | place, size and direction of 7000 buildings | ODbL |
| High Resolution Canopy Height Maps by Meta and World Resources Institute (2024) | place and height of trees | CC BY 4.0 |
| NASA SRTM, from AWS Terrain Tiles | height of land and road | public domain |
| Sentinel-2 cloudless 2016 by EOX (s2maps.eu), contains modified Copernicus Sentinel data | parcels, brightness and forest of the land; `landcover.py` puts early summer colours on them (estimated) and plants the forest that can be seen from the road | CC BY 4.0 |

Look of the road: `observed.py` lists where steel rails, concrete barriers, the stone wall, kerbs and planting stand; `FurnitureBuilder.cs` places lamps,
the board bridge, boards, warning signs, traffic lights, shelters, the concrete works and marker posts. All of this was noted by eye from street level
pictures of 2014 to 2026 (Google Street View, eastbound lane; places good to about 30 m) and the cover picture of "Gerede-Yeniçağa-Bolu Yolu, Temmuz 2016"
by Mustafa Kemal Dalman (youtube.com/watch?v=uE3gLhMxUyE). No picture, texture or measurement from either is part of this project: boards and the wall
picture are drawn by `observed.py`. The westbound edge was only seen from across the road. Season: early summer, green.

Rails, barriers and the wall stop the car; kerbs are drawn only and the car drives over them without a bump. The traffic lights always show green.
Missing: the weigh station west of the crossroads, separate turning lanes, moving traffic.

`DetailsBuilder.cs` adds what the pictures show of markings (arrows, bars, the closed area beside the stone wall), signs, the lorry park and the concrete
works. Places are good to about 30 m. Estimated: the size of the works and of the paved ground, number and places of the lorries. The lorry park is only
drawn: the tyres still find grass there, and nothing stops the car at a lorry or a silo.

Houses (`HouseBuilder.cs`): 571 of the 7036 buildings lie within 650 m of the road and are modelled, the others are simple. Place, size and direction come
from the map. The kinds follow what stands along this road (long whitewashed houses of one storey, white houses of two storeys with balconies and wide
eaves, orange tiles, chimneys, solar water heaters) and descriptions of old houses in Bolu province (stone ground floor with a plastered timber frame
above). Three houses beside the junction at x = 2200 were matched to the pictures in kind and colour; for all others the kind is a guess from the size of the building
and the number of neighbours. The power line at the junction was seen; the spacing of its poles is an estimate.

Estimated, not measured: lane and shoulder widths, road markings, crossfall and banking, size of kerbs, barriers, wall, lamps and boards; storeys, kind, colours, windows and roofs
of the houses (see below); kind of the trees; text and place of the road signs (villages from the map, look by hand); the filling
station, which is moved clear of the road. SRTM is off by a few metres, so the road height is smoothed over 200 m: long climbs are right, small bumps
and dips are missing. Side roads join as mapped (shape and place real; widths, wider mouths, markings, stop signs and the way into the filling station
estimated). The underpass at the middle of the section is missing: its road ends at the slope. No overpass crosses this section on the map.

The first download of the tree heights needs `rasterio`; everything else needs numpy, opencv-python and Pillow.

Colours of the asphalt, rails, kerbs, stone wall, grass, leaves and sky were set by eye against street level pictures taken in June (14 places along the
road, side by side). They are not measured, and no picture or texture from there is used. Parts of the road that were only seen in winter pictures look
greener here than in those.

Light: the sun gives level ground about five times the light of the sky, as on a clear day (estimate; it was 1.7 times before, which washed the shadows
out). Shadows reach 320 m.
