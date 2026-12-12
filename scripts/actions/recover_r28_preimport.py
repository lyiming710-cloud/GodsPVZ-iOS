"""Recover the R3 input after expiry of the original Actions artifact.

The ordered Drive IDs are from stage9-r3-exact-cache.yml at 188a9b2277ee.
The calling workflow still checks all twelve part hashes and the full archive.
"""
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
import shutil
import subprocess
import sys
import time

PARTS = (
    "111hFaHbkXIkSyRoAEdushS_qZ5sPFqUI",  # 00
    "1nYIm3Bk9yxckfbwVlk6ijSUcaid6aorm",  # 01
    "1Y9pMN1FvEpXTFzoKWAx3frra-1-O4s-y",  # 02
    "1I3yfH8qb4nrAvEErO-KaZLX4Ds77x_5C",  # 03
    "1QUYoGuNGP83hTo6_hoeKlosAonRJCJ-n",  # 04
    "1Dp8BsTeRmJ9K2yni834KMrxN_Zp18Pe2",  # 05
    "1pfqVCotdu3GMYp8Vl1Bbxp7ls8SPGLsW",  # 06
    "1fgUDh-crdy3oNjYAwGr50kdAY7BTwF2J",  # 07
    "1mhL4lliMszPy7ITjfAlSkKQEh19UjhAu",  # 08
    "12sojmPtnZPiWmnyfW-c5MhQjvR2DZMJg",  # 09
    "1P-vcBUiPmSH3gR3l_zkgjA63J8UnsVpG",  # 10
    "1EGPUP5nBjKqvIMft0TAQXvgqpxSVpsyI",  # 11
)


def fetch(index):
    size = 67108864 if index < 11 else 48568114
    part = root / f"r3.{index:02}.part"
    for attempt in range(3):
        if attempt:
            time.sleep(5 * attempt)
        run = subprocess.run([sys.executable, "-m", "gdown", "--quiet",
                              "--output", str(part), PARTS[index]])
        if run.returncode == 0 and part.stat().st_size == size:
            print(f"Retrieved part {index:02}", flush=True)
            return part
    raise RuntimeError(f"Drive part {index:02} unavailable")


if __name__ == "__main__":
    root = Path(sys.argv[1])
    root.mkdir(parents=True, exist_ok=True)
    with ThreadPoolExecutor(max_workers=4) as pool:
        paths = list(pool.map(fetch, range(len(PARTS))))
    with (root / "GodsPVZ-Stage9.1-preimport-r3.tar.zst").open("xb") as output:
        for path in paths:
            with path.open("rb") as source:
                shutil.copyfileobj(source, output)
            path.unlink()
