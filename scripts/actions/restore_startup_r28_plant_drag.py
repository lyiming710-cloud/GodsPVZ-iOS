"""Expose the existing grid/planting path and give an iPad touch sole ownership of it."""

import argparse
import hashlib
import json
import shutil
import struct
from pathlib import Path


PARENT = "2f90e5b5a297555bb697ea227a12a69447a57da874ce151148b02c150519a09f"
ALMANAC_PARENT = "ea9bd3da7338e0c4e0925467164714133fcdb473a1cb9d0cb545a7e92124339d"
DISPATCH_RVA_CELL = 0x18448E0  # MouseManager.MouseDownUpdateOnBoard, 0x060001D2
METADATA_SECTION = 0x1C8
SIZE_OF_IMAGE = 0xD0
FILE_ALIGNMENT = 0x200
SECTION_ALIGNMENT = 0x2000

# FieldDef flags, then MethodDef flags. Existing signatures and token identities are unchanged.
ACCESS = {
    0x183E5D8: "GridX",
    0x183E5E0: "GridY",
    0x1844816: "Update_PlantPrefabOnField",
    0x1844936: "MouseDown_CardOnCardBank",
}


def align(value: int, alignment: int) -> int:
    return (value + alignment - 1) & -alignment


def touch_dispatch_prefix() -> bytes:
    # Preserve desktop, non-touch, and other hand items. The player script handles the
    # entire press/move/release for a bank plant, including cancellation by another UI.
    checks = (
        (bytes.fromhex("28 0f 03 00 0a 1e"), 0x33),  # Application.platform != IPhonePlayer (8)
        (bytes.fromhex("28 26 03 00 0a"), 0x2C),     # Input.touchCount == 0
        (bytes.fromhex("02 7b 33 02 00 04 17"), 0x33),  # handItemType != CardOnCardbank
        (bytes.fromhex("02 7b 3c 02 00 04 28 0b 00 00 0a"), 0x2C),  # !plantPrefabOnHand
        (bytes.fromhex("02 7b 3b 02 00 04 28 0b 00 00 0a"), 0x2C),  # !cardOfBankOnHand
        (bytes.fromhex("02 7b 3b 02 00 04 7b 04 04 00 04"), 0x2C),  # !cardOfBankOnHand.isOnBank
    )
    prefix = bytearray()
    original_entry = sum(len(code) + 2 for code, _ in checks) + 1
    for code, branch in checks:
        prefix.extend(code)
        prefix.extend((branch, original_entry - len(prefix) - 2))
    prefix.append(0x2A)
    return bytes(prefix)


def restore(parent: bytes) -> bytes:
    if hashlib.sha256(parent).hexdigest() not in (PARENT, ALMANAC_PARENT):
        raise ValueError("Unexpected R28 plant-drag input DLL")

    section_rva, _, section_start = struct.unpack_from("<3I", parent, METADATA_SECTION + 12)
    original_rva, = struct.unpack_from("<I", parent, DISPATCH_RVA_CELL)
    original_offset = original_rva - section_rva + section_start
    header = parent[original_offset:original_offset + 12]
    code_size, = struct.unpack_from("<I", header, 4)
    original = parent[original_offset + 12:original_offset + 12 + code_size]
    code = touch_dispatch_prefix() + original

    result = bytearray(parent)
    for offset in ACCESS:
        result[offset] = result[offset] & ~0x07 | 0x06

    new_rva = section_rva + len(result) - section_start
    result.extend(header[:4] + struct.pack("<I", len(code)) + header[8:] + code)
    section_size = len(result) - section_start
    raw_size = align(section_size, FILE_ALIGNMENT)
    result.extend(bytes(raw_size - section_size))

    struct.pack_into("<I", result, DISPATCH_RVA_CELL, new_rva)
    struct.pack_into("<I", result, METADATA_SECTION + 8, section_size)
    struct.pack_into("<I", result, METADATA_SECTION + 16, raw_size)
    struct.pack_into("<I", result, SIZE_OF_IMAGE, align(section_rva + section_size, SECTION_ALIGNMENT))
    return bytes(result)


def stage(project: Path, evidence: Path) -> str:
    dll = project / "Assets/Plugins/GodsPVZRuntime1.dll"
    parent = dll.read_bytes()
    candidate = restore(parent)
    digest = hashlib.sha256(candidate).hexdigest()

    script = Path(__file__).with_name("GodsPVZR28PlantDrag.cs")
    definition = script.with_name("GodsPVZPlantDrag.asmdef")
    runtime = project / "Assets/GodsPVZRuntime"
    runtime.mkdir(exist_ok=True)
    shutil.copyfile(script, runtime / script.name)
    shutil.copyfile(definition, runtime / definition.name)
    skill = script.with_name("GodsPVZR28SkillDrag.cs")
    shutil.copyfile(skill, runtime / skill.name)
    dll.write_bytes(candidate)

    report = {
        "parent_sha256": hashlib.sha256(parent).hexdigest(),
        "candidate_sha256": digest,
        "runtime_script_sha256": hashlib.sha256(script.read_bytes()).hexdigest(),
        "runtime_skill_script_sha256": hashlib.sha256(skill.read_bytes()).hexdigest(),
        "runtime_asmdef_sha256": hashlib.sha256(definition.read_bytes()).hexdigest(),
        "method": "0x060001D2 MouseManager.MouseDownUpdateOnBoard",
        "public_members": list(ACCESS.values()),
        "android_touch_evidence": {
            "follow": "0x1366CBC, y offset -0.45f",
            "preview": "0x1366DE0, TestPlanting and GetGridPosition + (57,44)",
            "release": "0x1368758, Input.GetMouseButtonUp",
        },
    }
    (evidence / "r28-plant-drag.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    return digest


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--project", required=True, type=Path)
    parser.add_argument("--evidence", required=True, type=Path)
    args = parser.parse_args()
    print(stage(args.project, args.evidence))
