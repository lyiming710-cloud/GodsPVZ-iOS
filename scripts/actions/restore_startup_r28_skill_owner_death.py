"""Release the original skill reticle when its plant dies during gameplay."""

import argparse
import hashlib
import json
from pathlib import Path
import struct


PARENT = "20c940da1098042c9a8ef0cd20e98723ea7b5d3f1a65da8cdb1fa9cb7a5911a6"
METHOD = 0x46FDC
IL_SIZE = 163


def restore(parent: bytes) -> bytes:
    if hashlib.sha256(parent).hexdigest() != PARENT:
        raise ValueError("Unexpected R28 Plant.PlantDie input DLL")

    code = bytearray()
    labels = {}
    branches = []

    def emit(instructions):
        code.extend(bytes.fromhex(instructions))

    def label(name):
        labels[name] = len(code)

    def branch(opcode, target):
        code.append(opcode)
        branches.append((len(code), target))
        code.append(0)

    # Preserve the card reset and the grid/list removal from the linked body.
    emit("02 7b f4 04 00 04 25")                       # this.cardOnBank, dup
    branch(0x2C, "no_card")
    emit("25 16 7d 03 04 00 04")                       # card.cardState = 0
    emit("22 00 00 00 00 7d 02 04 00 04")              # card.alTime = 0f
    branch(0x2B, "board")
    label("no_card")
    emit("26")

    label("board")
    emit("02 7b f3 04 00 04 25")                       # this.board, dup
    branch(0x2D, "grid")
    emit("26")
    branch(0x2B, "manager")
    label("grid")
    emit("25 02 7b a0 04 00 04 02 7b a1 04 00 04")     # board, x, y
    emit("6f c4 02 00 06 25")                          # board.GetGrid(x,y), dup
    branch(0x2C, "no_grid")
    emit("02 6f 9c 02 00 06")                          # grid.RemovePlant(this)
    branch(0x2B, "aim")
    label("no_grid")
    emit("26")

    # PC PlantDie at 0x1803562DC-0x180356318 tests the selected skill
    # owner and cancels that aim via the existing MouseManager.DropDownAll.
    label("aim")
    emit("7b d9 03 00 04 25")                          # board.mouseManager, dup
    branch(0x2C, "no_aim")
    emit("25 7b 44 02 00 04 02 28 12 00 00 0a")        # owner == this (Unity equality)
    branch(0x2C, "no_aim")
    emit("6f c8 01 00 06")                             # mouse.DropDownAll()
    branch(0x2B, "manager")
    label("no_aim")
    emit("26")

    label("manager")
    emit("02 7b f2 04 00 04 25")                       # this.plantManager, dup
    branch(0x2C, "no_list")
    emit("7b b1 02 00 04 25")                          # manager.plants, dup
    branch(0x2C, "no_list")
    emit("02 6f 02 02 00 0a 26")                       # plants.Remove(this)
    branch(0x2B, "death")
    label("no_list")
    emit("26")
    label("death")
    emit("02 17 7d c1 04 00 04")                       # isDied = true
    emit("02 28 09 00 00 0a 28 25 00 00 0a 2a")        # Destroy(gameObject)

    for offset, target in branches:
        struct.pack_into("<b", code, offset, labels[target] - offset - 1)
    if len(code) > IL_SIZE:
        raise ValueError("PlantDie exceeds the existing method slot")
    candidate = bytearray(parent)
    struct.pack_into("<HI", candidate, METHOD + 2, 4, len(code))
    candidate[METHOD + 12:METHOD + 12 + IL_SIZE] = code.ljust(IL_SIZE, b"\0")
    return bytes(candidate)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--project", required=True, type=Path)
    parser.add_argument("--evidence", required=True, type=Path)
    args = parser.parse_args()
    dll = args.project / "Assets/Plugins/GodsPVZRuntime1.dll"
    candidate = restore(dll.read_bytes())
    digest = hashlib.sha256(candidate).hexdigest()
    dll.write_bytes(candidate)
    (args.evidence / "r28-skill-owner-death.json").write_text(json.dumps({
        "parent": PARENT,
        "candidate": digest,
        "method": {"0x06000397": "Plant.PlantDie"},
        "original_pc_skill_owner_cleanup": "0x1803562DC-0x180356318",
        "repro_run": 46705623050,
    }, indent=2) + "\n", encoding="utf-8")
    print(digest)

