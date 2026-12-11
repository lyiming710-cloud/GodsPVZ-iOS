"""Restore the original projectile hit table and device occupancy routing."""

import argparse
import hashlib
import json
from pathlib import Path
import struct

from restore_startup_r28_prepare_team import Body, align


PARENT = "040e7582554969fb92a122d674f354b1895edbb7bc5fd6e73478b8045755028d"
SECTION = 0x1C8


def write_device_slot():
    b = Body()
    b.op(0x03).field(0x473).op(0x45).token(5)
    slots = (0x38C, 0x38F, 0x38D, 0x390, 0x38E)
    for field in slots:
        b.branches.append((len(b.code), f"slot{field}"))
        # Switch offsets are measured from the end of the entire switch table.
        b.token(0)
    table_end = len(b.code)
    b.branch(0x38, f"slot{0x38D}")
    for field in slots:
        b.label(f"slot{field}").op(0x02, 0x03).store(field).op(0x2A)
    for offset, name in b.branches[:len(slots)]:
        struct.pack_into("<i", b.code, offset, b.labels[name] - table_end)
    b.branches = b.branches[len(slots):]
    return b.bytes()


def hit_type():
    b = Body()
    b.op(0x17, 0x13, 20)
    for projectile in (9, 15, 21):
        b.op(0x03, 0x1F, projectile).branch(0x3B, "ground")
    # IDs 26 through 32 also use ground collision in the original jump table.
    b.op(0x03, 0x1F, 26, 0x59, 0x1C).branch(0x42, "store")
    b.label("ground").op(0x16, 0x13, 20)
    b.branch(0x38, "store")
    b.labels["store"] = 548 - 271
    return b.bytes()


def restore(parent):
    if hashlib.sha256(parent).hexdigest() != PARENT:
        raise ValueError("Unexpected R28 collision/occupancy input")
    result = bytearray(parent)

    # Native Grid.CanPlacing checks sheath for 1 and common for 2, for both plants and devices.
    for location, before, after in (
        (189, 0x389, 0x38A), (208, 0x38A, 0x389),
        (272, 0x38D, 0x38F), (291, 0x38F, 0x38D),
    ):
        offset = 0x10A0A00 + location + 1
        if struct.unpack_from("<I", parent, offset)[0] != 0x04000000 | before:
            raise ValueError("Unexpected CanPlacing field")
        struct.pack_into("<I", result, offset, 0x04000000 | after)

    # The following block begins after projectile dimensions were initialized and ends
    # before the preserved initial-entry block. All existing branch targets stay fixed.
    result[0x4C6C4 + 271:0x4C6C4 + 461] = hit_type().ljust(461 - 271, b"\x00")

    virtual, _, raw = struct.unpack_from("<3I", parent, SECTION + 12)
    result.extend(bytes(align(len(result), 4) - len(result)))
    struct.pack_into("<I", result, 0x1845590, virtual + len(result) - raw)
    code = write_device_slot()
    result.extend(struct.pack("<HHII", 0x3013, 2, len(code), 0) + code)
    length = len(result) - raw
    result.extend(bytes(align(length, 0x200) - length))
    struct.pack_into("<I", result, SECTION + 8, length)
    struct.pack_into("<I", result, SECTION + 16, align(length, 0x200))
    struct.pack_into("<I", result, 0xD0, align(virtual + length, 0x2000))
    return bytes(result)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--project", required=True, type=Path)
    parser.add_argument("--evidence", required=True, type=Path)
    args = parser.parse_args()
    path = args.project / "Assets/Plugins/GodsPVZRuntime1.dll"
    data = restore(path.read_bytes())
    path.write_bytes(data)
    report = {
        "parent_sha256": PARENT,
        "candidate_sha256": hashlib.sha256(data).hexdigest(),
        "android_hit_table": "0x0073201C",
        "android_device_slot_table": "0x00706D7E",
        "android_device_placement_test_table": "0x00706D70",
    }
    (args.evidence / "r28-hit-and-device-slots.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print(report["candidate_sha256"])
