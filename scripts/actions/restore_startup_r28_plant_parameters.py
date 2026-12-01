"""Restore the PC card-to-plant initialization of characteristic parameters."""

import argparse
import hashlib
import json
from pathlib import Path
import struct


PARENT = "40614837f7808a9ce656a8616a120bf8c5a17630e1386a824a041827e6b6e0f6"
METHOD = 0x43C20
IL_SIZE = 399


def restore(parent: bytes) -> bytes:
    if hashlib.sha256(parent).hexdigest() != PARENT:
        raise ValueError("Unexpected R28 plant parameter input DLL")
    original = parent[METHOD + 12:METHOD + 12 + IL_SIZE]
    code = bytearray()
    labels = {}
    branches = []

    def emit(hex_code):
        code.extend(bytes.fromhex(hex_code))

    def label(name):
        labels[name] = len(code)

    def branch(opcode, target, width=1):
        code.append(opcode)
        branches.append((len(code), target, width, len(code) + width))
        code.extend(bytes(width))

    # Keep the existing card data copies, using the short forms for V_0.
    code.extend(original[:6])
    branch(0x39, "parameters", 4)
    code.extend(original[11:22])
    emit("0a 06")
    branch(0x39, "parameters", 4)
    code.extend(original[35:286].replace(bytes.fromhex("fe 0c 00 00"), b"\x06"))
    branch(0x2C, "timer")
    code.extend(original[291:311].replace(bytes.fromhex("fe 0c 00 00"), b"\x06"))
    label("timer")
    code.extend(original[312:330])
    branch(0x31, "zero_timer")
    code.extend(original[368:375])   # this, attackInterval
    emit("25 22 00 00 00 3f")       # compare a copy against 0.5
    branch(0x31, "store_timer")
    emit("26 22 00 00 00 3f")
    label("store_timer")
    code.extend(original[375:380])
    branch(0x2B, "parameters")
    label("zero_timer")
    code.extend(original[386:397])

    # PC 0x1803520FC-0x1803521A2: IDs 2 and 3 start with 0 at index
    # 0, ID 4 starts with 3. Add on an empty list and replace an
    # existing first entry. Other plants leave their lists alone.
    label("parameters")
    emit("02 7b b1 04 00 04 18 59 45 03 00 00 00")
    switch_end = len(code) + 12
    for target in ("artillery_or_knight", "artillery_or_knight", "potato"):
        branches.append((len(code), target, 4, switch_end))
        code.extend(bytes(4))
    emit("2a")

    for name, value in (("artillery_or_knight", "16"), ("potato", "19")):
        label(name)
        emit("02 7b fe 04 00 04 25 6f 14 04 00 0a")   # list, dup, get_Count
        branch(0x2D, name + "_replace")
        emit(value + " 6f 13 04 00 0a 2a")             # Add
        label(name + "_replace")
        emit("16 " + value + " 6f fa 01 00 0a 2a")    # set_Item

    for operand, target, width, origin in branches:
        struct.pack_into("<b" if width == 1 else "<i", code, operand, labels[target] - origin)
    if len(code) > IL_SIZE:
        raise ValueError("NumericalInitialize_FromCard exceeds its original body slot")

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
    (args.evidence / "r28-plant-parameters.json").write_text(json.dumps({
        "parent": PARENT,
        "candidate": digest,
        "methods": {"0x0600037D": "Plant.NumericalInitialize_FromCard"},
    }, indent=2) + "\n", encoding="utf-8")
    print(digest)
