"""Download the Corvette Grand Sport logs (1.6 GB) into data/.

Kegelman, J. C. and Gerdes, J. C., Revs Vehicle Dynamics Database, Stanford Digital Repository:
  2013 Targa 66 (Palm Beach), https://purl.stanford.edu/yf219gg2055 (licence: ODC-By 1.0)
  2013 Monterey Motorsports Reunion (Laguna Seca), https://purl.stanford.edu/tt103jr6546
"""
from pathlib import Path
from urllib.request import urlopen
import shutil

DATA = Path(__file__).resolve().parents[1] / "data"
SETS = {
    "corvette_1963": ("yf219gg2055", ("20130222_01_01_03", "20130222_01_02_03", "20130222_02_01_03",
                                      "20130223_01_01_03", "20130223_01_02_03")),
    "corvette_laguna_seca_2013": ("tt103jr6546", ("20130811_01_01_01", "20130811_02_01_01", "20130815_01_01_02")),
}

if __name__ == "__main__":
    for folder, (druid, runs) in SETS.items():
        out = DATA / folder
        out.mkdir(parents=True, exist_ok=True)
        for name in ["README.txt", "grandsport.csv"] + [f"{r}_grandsport.mat" for r in runs]:
            if (out / name).exists():
                print("have", name)
                continue
            print("downloading", name, flush=True)
            part = out / (name + ".part")      # renamed when complete, so a broken download is not used
            with urlopen(f"https://stacks.stanford.edu/file/druid:{druid}/{name}", timeout=60) as src, open(part, "wb") as dst:
                shutil.copyfileobj(src, dst)
            part.replace(out / name)
