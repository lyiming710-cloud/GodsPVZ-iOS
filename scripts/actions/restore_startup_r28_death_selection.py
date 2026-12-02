"""Release the other original plant selections when their unit dies."""

import argparse
import hashlib
import json
from pathlib import Path
import struct


PARENT = "a2bad56e39c486bc5d92ee96e830da2ad7d3f6bf3084c240c27e7fae1af1d514"
METHOD = 0x46FDC
METHOD_RVA_CELL = 0x1846530
DESTINATION = 0x18A68FC
DESTINATION_RVA = 0x18AB6FC
SECTION_VIRTUAL_SIZE = 456 + 8
SECTION_RAW_START = 0x115200


def restore(parent: bytes) -> bytes:
    if hashlib.sha256(parent).hexdigest() != PARENT:
        raise ValueError("Unexpected R28 plant selection input DLL")
    body = parent[METHOD + 12:METHOD + 12 + 147]
    cleanup = bytearray()
    branches = []
    labels = {}

    def emit(instructions):
        cleanup.extend(bytes.fromhex(instructions))

    def branch(opcode, target):
        cleanup.append(opcode)
        branches.append((len(cleanup), target))
        cleanup.append(0)

    # Preserve board on the stack through the original two mouse-owner checks.
    # Native PlantDie 0x18035627F-0x180356318 handles glove first, then aim.
    emit("25 7b d9 03 00 04 25")                       # board, mouse, dup
    branch(0x2C, "pop_mouse")
    for token, label in (("43 02 00 04", "skill"), ("44 02 00 04", "pop_mouse")):
        emit("25 7b " + token + " 02 28 12 00 00 0a") # Unity equality with this
        branch(0x2C, label)
        emit("25 6f c8 01 00 06")                     # mouse.DropDownAll()
        if label == "skill":
            labels[label] = len(cleanup)
    labels["pop_mouse"] = len(cleanup)
    emit("26")

    # Native 0x180356319-0x1803563B9 only closes the page showing this plant.
    emit("25 7b cf 03 00 04 25 28 0b 00 00 0a")      # detail, Unity truth test
    branch(0x2C, "pop_detail")
    emit("7b 6b 08 00 04 02 28 12 00 00 0a")         # detail.plant == this
    branch(0x2C, "pop_board")
    emit("25 7b d0 03 00 04")                        # board.onDetailPage
    branch(0x2C, "pop_board")
    emit("17 17 6f ba 02 00 06")                     # board.Fold_DetailPage(true,true)
    branch(0x2B, "manager")
    labels["pop_detail"] = len(cleanup)
    emit("26")
    labels["pop_board"] = len(cleanup)
    emit("26")
    labels["manager"] = len(cleanup)

    for offset, target in branches:
        struct.pack_into("<b", cleanup, offset, labels[target] - offset - 1)
    code = bytearray(body[:0x47] + cleanup + body[0x65:])
    struct.pack_into("<b", code, 0x28, 0x47 + len(cleanup) - 0x29)
    relocated = parent[METHOD:METHOD + 4] + struct.pack("<I", len(code)) + parent[METHOD + 8:METHOD + 12] + code
    end = DESTINATION + len(relocated)
    if end > len(parent) or any(parent[DESTINATION:end]):
        raise ValueError("PlantDie does not fit in the existing .n29meta alignment padding")
    result = bytearray(parent)
    struct.pack_into("<I", result, METHOD_RVA_CELL, DESTINATION_RVA)
    struct.pack_into("<I", result, SECTION_VIRTUAL_SIZE, end - SECTION_RAW_START)
    result[DESTINATION:end] = relocated
    return bytes(result)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--project", required=True, type=Path)
    parser.add_argument("--evidence", required=True, type=Path)
    args = parser.parse_args()
    dll = args.project / "Assets/Plugins/GodsPVZRuntime1.dll"
    candidate = restore(dll.read_bytes())
    digest = hashlib.sha256(candidate).hexdigest()
    dll.write_bytes(candidate)
    (args.evidence / "r28-death-selection.json").write_text(json.dumps({
        "parent": PARENT,
        "candidate": digest,
        "method": {"0x06000397": "Plant.PlantDie"},
        "original_pc_selection_cleanup": "0x18035627F-0x1803563B9",
        "repro_run": 46774460347,
    }, indent=2) + "\n", encoding="utf-8")
    print(digest)

