"""Restore the PC PlantDie -> DestroyThis teardown in the R28 desktop candidate."""
import argparse
import hashlib
import json
from pathlib import Path
import struct

PARENT = "59f1ae1d9ec04307f3588d5c0be97fa7bc1b3b6c5d084b8c58c32fdc1a1b5b3e"
DEATH_RVA_CELL = 0x1846530  # Plant.PlantDie, MethodDef 0x06000397
DEATH_BODY_FILE = 0x18A68FC
DEATH_RVA = 0x18AB6FC
DEATH_DIRECT_DESTROY = bytes.fromhex("02 28 09 00 00 0a 28 25 00 00 0a 2a")
DEATH_TEARDOWN = bytes.fromhex("02 28 5c 03 00 06 00 00 00 00 00 2a")
CERTIFIED_DEATH_PREFIX = bytes.fromhex("02 17 7d c1 04 00 04")  # this.isDied = true


def restore(parent: bytes) -> bytes:
    if hashlib.sha256(parent).hexdigest() != PARENT:
        raise ValueError("Unexpected R28 desktop plant HUD repair parent")
    if struct.unpack_from("<I", parent, DEATH_RVA_CELL)[0] != DEATH_RVA:
        raise ValueError("PlantDie relocation does not match the audited method")
    size = struct.unpack_from("<I", parent, DEATH_BODY_FILE + 4)[0]
    end = DEATH_BODY_FILE + 12 + size
    expected = CERTIFIED_DEATH_PREFIX + DEATH_DIRECT_DESTROY
    if not parent[:end].endswith(expected):
        raise ValueError("PlantDie no longer has the audited direct-destroy tail")

    # PC PlantDie calls DestroyThis at 0x1803561D8. That existing recovered
    # routine destroys UI_HP, UI_Elements, UI_Buff and UI_Characteristic and
    # then the plant object. Use the same cleanup, retaining the desktop
    # path's current grid, selection, manager and death-state ordering.
    # The call consumes the same 'this'; padding keeps the body and offsets
    # byte-for-byte stable elsewhere. A second List.Remove is a no-op.
    return parent[:end - len(DEATH_DIRECT_DESTROY)] + DEATH_TEARDOWN + parent[end:]


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--project", type=Path, required=True)
    parser.add_argument("--evidence", type=Path, required=True)
    args = parser.parse_args()
    dll = args.project / "Assets/Plugins/GodsPVZRuntime1.dll"
    if not (args.project / "ProjectSettings/ProjectVersion.txt").is_file() or dll.is_symlink():
        raise ValueError("This patch requires a disposable Unity project")
    candidate = restore(dll.read_bytes())
    digest = hashlib.sha256(candidate).hexdigest()
    dll.write_bytes(candidate)
    (args.evidence / "r28-plant-death-hud.json").write_text(json.dumps({
        "parent": PARENT,
        "candidate": digest,
        "method": "0x06000397 Plant.PlantDie",
        "restored_call": "0x0600035C Plant.DestroyThis",
        "original_pc_call": "0x1803561D8 -> 0x18034E540",
    }, indent=2) + "\n", encoding="utf-8")
    print(digest)
