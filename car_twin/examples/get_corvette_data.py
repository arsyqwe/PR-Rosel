"""Download the Corvette Grand Sport logs (540 MB) into data/corvette_1963.

Kegelman, J. C. and Gerdes, J. C.: 2013 Targa 66. Revs Vehicle Dynamics Database.
Stanford Digital Repository, https://purl.stanford.edu/yf219gg2055 (licence: ODC-By 1.0)
"""
from pathlib import Path
from urllib.request import urlopen
import shutil

BASE = "https://stacks.stanford.edu/file/druid:yf219gg2055/"
RUNS = ("20130222_01_01_03", "20130222_01_02_03", "20130222_02_01_03", "20130223_01_01_03", "20130223_01_02_03")
OUT = Path(__file__).resolve().parents[1] / "data" / "corvette_1963"

if __name__ == "__main__":
    OUT.mkdir(parents=True, exist_ok=True)
    for name in ["README.txt", "channels.txt", "grandsport.csv"] + [f"{r}_grandsport.mat" for r in RUNS]:
        if (OUT / name).exists():
            print("have", name)
            continue
        print("downloading", name, flush=True)
        part = OUT / (name + ".part")          # renamed when complete, so a broken download is not used
        with urlopen(BASE + name, timeout=60) as src, open(part, "wb") as dst:
            shutil.copyfileobj(src, dst)
        part.replace(OUT / name)
