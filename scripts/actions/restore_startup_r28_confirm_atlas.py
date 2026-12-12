"""Preserve the PC Alpha8 format on the R28 dynamic TMP atlases in Resources."""

import argparse
from pathlib import Path
import re


# Match the actual R3 texture names. The first atlas backs the green confirm
# label. SourceHanSerifCN-Medium-6 backs the plant's current level. Its baked
# character table contains 0, 2 and 3 but requires runtime writes for 4 and 7.
RESOURCE_ATLASES = (
    "fzcq Atlas_1",
    "SourceHanSerifCN-Medium-6 Atlas",
    "SourceHanSerifCN-Heavy-4 Atlas",
    "SourceHanSerifCN-SemiBold-7 Atlas",
    "Slidefu-Regular-2 Atlas_0",
    "fzcq Atlas_0",
    "fzcq Atlas_2",
    "fzjz Atlas_1",
    "wryh+pico12num Atlas",
)


def set_alpha8(path: Path) -> None:
    source = path.read_text(encoding="utf-8")
    head, contents = source.split("  platformSettings:\n", 1)
    settings, tail = contents.split("  spriteSheet:\n", 1)
    blocks = re.split(r"(?m)(?=^  - serializedVersion:)", settings)
    seen_default = False
    for index, block in enumerate(blocks):
        if "    buildTarget: DefaultTexturePlatform\n" in block:
            seen_default = True
        elif "    buildTarget: iPhone\n" in block:
            block = re.sub(r"(?m)^    overridden: \d+$", "    overridden: 1", block)
        else:
            continue
        block = re.sub(r"(?m)^    textureFormat: -?\d+$", "    textureFormat: 1", block)
        blocks[index] = re.sub(r"(?m)^    textureCompression: \d+$", "    textureCompression: 0", block)
    if not seen_default:
        raise ValueError(f"Missing texture platform settings in {path}")
    path.write_text(head + "  platformSettings:\n" + "".join(blocks) + "  spriteSheet:\n" + tail, encoding="utf-8")


def restore_atlas(project: Path) -> None:
    for texture in RESOURCE_ATLASES:
        set_alpha8(project / "Assets/Texture2D" / (texture + ".png.meta"))


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--project", required=True, type=Path)
    restore_atlas(parser.parse_args().project)
