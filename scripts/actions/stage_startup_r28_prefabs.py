"""Install existing R28 prefab files from the completed gameplay run artifact."""
import argparse
import json
from pathlib import Path
import shutil


def hide_retired_settings_toggle(project: Path) -> None:
    # H has an empty label, shares G's auto-time-slow callback behavior,
    # and is absent from OptionsMenu_UIController's serialized toggle list.
    for path, object_id in (
        ("prefabs/ui/MainMenu.prefab", 1964469411310401),
        ("prefabs/board/Adventure.prefab", 1499726237547504),
    ):
        asset = project / "Assets/Resources" / path
        data = asset.read_bytes()
        start = data.index(f"--- !u!1 &{object_id}".encode())
        end = data.index(b"\n--- ", start)
        obj = data[start:end]
        if b"m_Name: H" not in obj or b"m_IsActive: 1" not in obj:
            raise ValueError(f"Unexpected retired settings toggle in {path}")
        asset.write_bytes(data[:start] + obj.replace(b"m_IsActive: 1", b"m_IsActive: 0", 1) + data[end:])


def stage_prefabs(project: Path, artifact: Path) -> None:
    for owner in ("plant", "zombie"):
        snapshot = artifact / f"{owner}-source-restoration"
        records = json.loads((snapshot / "SOURCE-RESTORATION.json").read_text(encoding="utf-8"))
        for record in records["records"]:
            destination = project / record["file"]
            shutil.copyfile(snapshot / "after" / destination.name, destination)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("project", type=Path)
    parser.add_argument("artifact", type=Path)
    parser.add_argument("--hide-retired-settings-toggle", action="store_true")
    args = parser.parse_args()
    stage_prefabs(args.project, args.artifact)
    if args.hide_retired_settings_toggle:
        hide_retired_settings_toggle(args.project)
