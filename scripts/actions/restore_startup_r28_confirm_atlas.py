"""Keep the original Alpha8 atlas used by the seed chooser's green confirmation label."""

import argparse
from pathlib import Path
import re


def restore_atlas(project: Path) -> None:
    path = project / "Assets/Texture2D/fzcq Atlas_1.png.meta"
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


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--project", required=True, type=Path)
    restore_atlas(parser.parse_args().project)
