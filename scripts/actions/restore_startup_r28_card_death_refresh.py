"""Restore the original immediate card refresh when a plant dies in R28 desktop."""
import argparse
import hashlib
import json
from pathlib import Path
import struct

PARENT = "f7c46b3276d68e72cf58f0c7fa3ab1c3a48ec1a097f02f590e9754997591958b"
DEATH_RVA_CELL = 0x1846530
DEATH_RVA = 0x18AB6FC
DEATH_BODY = 0x18A68FC + 12
DEATH_PREFIX = bytes.fromhex(
    "02 7b f4 04 00 04 25 2c 13 25 16 7d 03 04 00 04"
    "22 00 00 00 00 7d 02 04 00 04 2b 01 26"
)
RESET = bytes.fromhex("28 e5 02 00 06 00 00 00 00 00")


def restore(parent: bytes) -> bytes:
    if hashlib.sha256(parent).hexdigest() != PARENT:
        raise ValueError("Unexpected R28 desktop HUD-restored DLL")
    if struct.unpack_from("<I", parent, DEATH_RVA_CELL)[0] != DEATH_RVA:
        raise ValueError("Unexpected PlantDie method relocation")
    if parent[DEATH_BODY:DEATH_BODY + len(DEATH_PREFIX)] != DEATH_PREFIX:
        raise ValueError("Unexpected PlantDie bank-card initialization")
    # One Card reference remains after the cardState=Cooling store.
    # The existing ResetCard_PlantDie uses that reference, resets the same
    # alTime to zero and runs CardStateSet immediately, as stock PC does.
    # Equal-length replacement preserves null branch, teardown and timing.
    start = DEATH_BODY + 16
    return parent[:start] + RESET + parent[start + len(RESET):]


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
    (args.evidence / "r28-card-death-refresh.json").write_text(json.dumps({
        "parent": PARENT, "candidate": digest, "method": "0x06000397 Plant.PlantDie",
        "restored_call": "0x060002E5 Card.ResetCard_PlantDie -> Card.CardStateSet",
        "original_pc_call": "0x1803561CE -> 0x180343140",
    }, indent=2) + chr(10), encoding="utf-8")
    print(digest)
