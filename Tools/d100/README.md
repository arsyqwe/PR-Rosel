# D-100, Yeniçağa towards Gerede

6.8 km of the divided state road, made from open data. `py build_d100.py <raw folder> ../../Assets/D100/Data --download`
fetches the data and writes the input files; the menu *Rosel > Build D-100 Scene* in Unity builds the scene from them.

| Source | Used for | Licence |
|---|---|---|
| © OpenStreetMap contributors | road line, distance between the carriageways, side roads, villages, mosques, filling station | ODbL, openstreetmap.org/copyright |
| Microsoft Global ML Building Footprints | place, size and direction of 7000 buildings | ODbL |
| High Resolution Canopy Height Maps by Meta and World Resources Institute (2024) | place and height of trees | CC BY 4.0 |
| NASA SRTM, from AWS Terrain Tiles | height of land and road | public domain |
| Sentinel-2 cloudless 2016 by EOX (s2maps.eu), contains modified Copernicus Sentinel data | colour of the land | CC BY 4.0 |

Look of the road (guard rails along both edges and the median, ripe fields, bushes): modelled by hand after the cover picture of
"Gerede-Yeniçağa-Bolu Yolu, Temmuz 2016" by Mustafa Kemal Dalman (youtube.com/watch?v=uE3gLhMxUyE). No part of the video is used here.

Estimated, not measured: lane and shoulder widths, road markings, crossfall and banking, ends of the guard rails; storeys, colours, windows and roofs
of the houses; kind of the trees and low bushes along the rails; text and place of the road signs (villages from the map, look by hand); the filling
station, which is moved clear of the road. SRTM is off by a few metres, so the road height is smoothed over 200 m: long climbs are right, small bumps
and dips are missing. Side roads join as mapped (shape and place real; widths, wider mouths, markings, stop signs and the way into the filling station
estimated). The underpass at the middle of the section is missing: its road ends at the slope. No overpass crosses this section on the map.

The first download of the tree heights needs `rasterio`; everything else needs numpy and Pillow.
