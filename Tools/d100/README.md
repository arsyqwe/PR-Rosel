# D-100, Yeniçağa towards Gerede

6.8 km of the divided state road, made from open data. `py build_d100.py <raw folder> ../../Assets/D100/Data --download`
fetches the data and writes the input files; the menu *Rosel > Build D-100 Scene* in Unity builds the scene from them.

| Source | Used for | Licence |
|---|---|---|
| © OpenStreetMap contributors | road line, distance between the carriageways, building outlines | ODbL, openstreetmap.org/copyright |
| NASA SRTM, from AWS Terrain Tiles | height of land and road | public domain |
| Sentinel-2 cloudless 2016 by EOX (s2maps.eu), contains modified Copernicus Sentinel data | colour of the land, where trees stand | CC BY 4.0 |

Estimated, not measured: lane and shoulder widths, road markings, crossfall and banking, guard rails, marker posts,
shape and exact place of trees, walls and roofs. SRTM is off by a few metres, so the road height is smoothed over 200 m:
long climbs are right, small bumps and dips are missing. Junctions, bridges and villages without mapped buildings are missing.
