"""Install existing R28 prefab files from the completed gameplay run artifact."""
import json
from pathlib import Path
import shutil
import sys


def stage_prefabs(project: Path, artifact: Path) -> None:
    for owner in ("plant", "zombie"):
        snapshot = artifact / f"{owner}-source-restoration"
        records = json.loads((snapshot / "SOURCE-RESTORATION.json").read_text(encoding="utf-8"))
        for record in records["records"]:
            destination = project / record["file"]
            shutil.copyfile(snapshot / "after" / destination.name, destination)


if __name__ == "__main__":
    stage_prefabs(*map(Path, sys.argv[1:]))
