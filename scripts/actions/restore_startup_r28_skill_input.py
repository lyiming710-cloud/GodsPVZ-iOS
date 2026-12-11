"""Restore the original detail dismissal and separate iPad aim from legacy input."""

import argparse
import hashlib
import json
from pathlib import Path
import struct

from restore_startup_r28_prepare_team import Body, align
from restore_startup_r28_plant_drag import touch_dispatch_prefix


PARENT = "f2ca9dae456b0a4f1f5e232094cf4730600d4de28f69bf77191a4925f44a54fc"
SECTION = 0x1C8
BOARD = 0x230
DETAIL = 0x3CF
MOUSE_POSITION = 0x23A

EXPOSE = {
    0x1844806: "Update_DevicePrefabOnField",
    0x1844826: "Update_SkillOnHand",
    0x1844956: "MouseDown_PlantSkillCrosshairs",
    0x183E5F8: "fX",
    0x183E600: "fY",
    0x183E608: "mouseWorldPosition",
    0x183E638: "plantSkillCrosshairs",
}


def legacy_guard():
    b = Body()
    b.op(0x28).token(0x0A00030F).op(0x1E).branch(0x40, "native")
    b.op(0x28).token(0x0A000326).branch(0x39, "native")
    b.op(0x02).field(0x233).op(0x1A).branch(0x3B, "release_owned")
    b.op(0x02).field(0x233).op(0x17).branch(0x40, "native")
    b.op(0x02).field(0x23B).op(0x28).token(0x0A00000B).branch(0x39, "native")
    b.op(0x02).field(0x23B).field(0x404).branch(0x39, "native")
    b.label("release_owned").op(0x2A).label("native")
    return b.bytes()


def detail_item(b, field):
    return b.op(0x02).field(BOARD).field(DETAIL).field(field)


def world_position(b):
    return b.call(0x0A000001).call(0x0A000037)


def detail_clear():
    b = Body()
    b.op(0x02).method(0x1D5).op(0x28).token(0x0A00000B).branch(0x3A, "return")
    b.op(0x02).method(0x1D6).op(0x28).token(0x0A00000B).branch(0x3A, "return")
    b.op(0x02).field(BOARD).field(0x3D0).branch(0x39, "return")
    b.op(0x02).field(0x246).op(0x22).token(0).branch(0x3D, "return")

    # Original Android preserves touches near the roll control, skill icon and range button.
    for field, radius in ((0x870, 180.0), (0x871, 60.0), (0x86F, 50.0)):
        b.op(0x02).field(MOUSE_POSITION)
        detail_item(b, field)
        if field == 0x871:
            b.op(0x16).call(0x0A000157)
        world_position(b)
        b.op(0x28).token(0x0A0001F9).op(0x0B)
        b.op(0x12, 1, 0x28).token(0x0A000212).op(0x22)
        b.code.extend(struct.pack("<f", radius))
        b.branch(0x3F, "return")

    # The stats panel itself protects a strip 180 world units from its image center.
    b.op(0x02).field(MOUSE_POSITION).op(0x7B).token(0x0A00001D)
    detail_item(b, 0x877).field(0x79C)
    world_position(b).op(0x7B).token(0x0A00001D)
    b.op(0x59, 0x28).token(0x0A000217).op(0x22)
    b.code.extend(struct.pack("<f", 180.0))
    b.branch(0x3F, "return").op(0x02).field(BOARD).op(0x17, 0x17).method(0x2BA)
    return b.label("return").op(0x2A).bytes()


def skill_press_guard():
    # Pointer-down already armed this same manual skill. Ignore the Button's release click.
    b = Body()
    b.op(0x02).field(0x86A).field(0x3D9).field(0x233).op(0x1A).branch(0x40, "original")
    b.op(0x02).field(0x86A).field(0x3D9).field(0x244)
    b.op(0x02).field(0x86B).branch(0x40, "original")
    return b.op(0x2A).label("original").bytes()


def read_body(image, row, virtual, raw):
    rva, = struct.unpack_from("<I", image, row)
    # These methods live in the original .text section or the existing appended section.
    offset = raw + rva - virtual if rva >= virtual else 0x200 + rva - 0x2000
    flags, _, size, locals_token = struct.unpack_from("<HHII", image, offset)
    if flags != 0x3013:
        raise ValueError("Unexpected method header")
    return image[offset + 12:offset + 12 + size], locals_token


def restore(parent):
    if hashlib.sha256(parent).hexdigest() != PARENT:
        raise ValueError("Unexpected R28 touch skill input")
    virtual, _, raw = struct.unpack_from("<3I", parent, SECTION + 12)
    result = bytearray(parent)

    def append(row, code, stack, locals_token):
        result.extend(bytes(align(len(result), 4) - len(result)))
        struct.pack_into("<I", result, row, virtual + len(result) - raw)
        result.extend(struct.pack("<HHII", 0x3013, stack, len(code), locals_token) + code)

    old_dispatch, locals_token = read_body(parent, 0x18448E0, virtual, raw)
    prefix = touch_dispatch_prefix()
    if not old_dispatch.startswith(prefix):
        raise ValueError("Unexpected existing plant touch guard")
    native = bytearray(old_dispatch[len(prefix):])
    # Switch arm 0 at IL_0064, leaving all other hand states at their original offsets.
    native[88:136] = (bytes.fromhex("02 28 d4 01 00 06 38") + struct.pack("<i", 386 - 111)).ljust(48, b"\x00")
    append(0x18448E0, legacy_guard() + native, 3, locals_token)
    append(0x1844900, detail_clear(), 3, 0x1100016A)

    original_press, locals_token = read_body(parent, 0x1849220, virtual, raw)
    append(0x1849220, skill_press_guard() + original_press, 3, locals_token)
    for offset in EXPOSE:
        result[offset] = result[offset] & ~7 | 6

    length = len(result) - raw
    result.extend(bytes(align(length, 0x200) - length))
    struct.pack_into("<I", result, SECTION + 8, length)
    struct.pack_into("<I", result, SECTION + 16, align(length, 0x200))
    struct.pack_into("<I", result, 0xD0, align(virtual + length, 0x2000))
    return bytes(result)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--project", type=Path, required=True)
    parser.add_argument("--evidence", type=Path, required=True)
    args = parser.parse_args()
    path = args.project / "Assets/Plugins/GodsPVZRuntime1.dll"
    data = restore(path.read_bytes())
    path.write_bytes(data)
    receipt = {
        "parent_sha256": PARENT,
        "candidate_sha256": hashlib.sha256(data).hexdigest(),
        "android_detail_dismissal": "0x0136881C-0x01368B4C",
        "android_skill_follow": "0x01366FB8-0x013670B8",
    }
    (args.evidence / "r28-skill-device-input.json").write_text(json.dumps(receipt, indent=2) + "\n", encoding="utf-8")
    print(receipt["candidate_sha256"])
