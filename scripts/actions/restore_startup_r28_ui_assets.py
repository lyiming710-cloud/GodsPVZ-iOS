"""Restore original PC sprite bounds and dynamic font atlas formats."""

import argparse
from pathlib import Path
import re


# Original sharedassets0.assets Sprite.m_Rect and Sprite.m_RD.textureRectOffset.
# The R3 atlas texture IDs, render rectangles, mesh data and UI transforms
# already match the corresponding original inputs and are reused.
MAIN_MENU_SPRITES = {
    "UI0_2": ((518, 498, 1402, 461), (0, 0)),
    "UI0_3": ((518, 4, 1402, 461), (27.07611, 0)),
    "UI1_3": ((1405, 703, 476, 341), (0, 88.07611)),
    "UI1_5": ((910, 780, 426, 113), (0, 4.076111)),
    "WarehouseKey_0": ((0, 0, 178, 130), (0, 3.026751)),
}

# PC 1.0.2 resources.assets, full source rectangles and tight-mesh offsets.
# Daytime0 and Secretforest already have their original center in R3.
BOARD_BACKGROUNDS = {
    "Snowfield": ((0, 0, 2048, 827), (23.07612, 0)),
    "DarkSnowfield": ((0, 0, 2048, 827), (168.07613, 31.07612)),
    "Daytime": ((0, 0, 2048, 790), (0, 19.07612)),
    "Night": ((0, 0, 2048, 790), (0, 18.07612)),
    "Twilight": ((0, 0, 2048, 790), (0, 19.07612)),
}

# The nine original plant portrait sprites in resources.assets share a
# 450x750 design rectangle. Their visible art occupies a smaller atlas rect.
PLANT_PORTRAIT_BOTTOM_PADDING = {
    "Peasniper": 172.07613,
    "Sunflower": 165.05132,
    "CherryBlaster": 218.02675,
    "Nutknight": 179.02675,
    "Potatomortar": 173.07613,
    "SnowpeaWitch": 124.07612,
    "ChomperViking": 175.07613,
    "Repearbalester": 169.07613,
    "StarfruitSwordImmortal": 123.00404,
}


def restore_sprite_bounds(path: Path, rect: tuple, offset: tuple) -> None:
    source = path.read_text(encoding="utf-8")
    x, y, width, height = rect
    bounds = (
        f"  m_Rect:\n    serializedVersion: 2\n    x: {x}\n    y: {y}\n"
        f"    width: {width}\n    height: {height}\n"
        "  m_Offset: {x: 0, y: 0}\n"
    )
    patched, count = re.subn(r"(?ms)^  m_Rect:\n.*?^  m_Offset: [^\n]+\n", bounds, source)
    if count != 1:
        raise ValueError(f"Unexpected rect layout in {path}")
    patched, count = re.subn(r"(?m)^  m_Pivot: [^\n]+", "  m_Pivot: {x: 0.5, y: 0.5}", patched)
    if count != 1:
        raise ValueError(f"Unexpected pivot layout in {path}")
    trimmed_offset = f"    textureRectOffset: {{x: {offset[0]}, y: {offset[1]}}}"
    patched, count = re.subn(r"(?m)^    textureRectOffset: [^\n]+", trimmed_offset, patched, count=1)
    if count != 1:
        raise ValueError(f"Unexpected render rectangle layout in {path}")
    path.write_text(patched, encoding="utf-8")


def restore_menu_sprites(project: Path) -> None:
    for name, (rect, offset) in MAIN_MENU_SPRITES.items():
        restore_sprite_bounds(project / "Assets/Sprite" / (name + ".asset"), rect, offset)
    portraits = project / "Assets/Resources/sprites/portrait/plant"
    for name, padding in PLANT_PORTRAIT_BOTTOM_PADDING.items():
        restore_sprite_bounds(portraits / (name + ".asset"), (0, 0, 450, 750), (0, padding))


def restore_board_backgrounds(project: Path) -> None:
    folder = project / "Assets/Resources/sprites/board/background"
    for name, (rect, offset) in BOARD_BACKGROUNDS.items():
        # Both the exported Sprite and the PNG importer register the same
        # Resources path. A pivot relative to the trimmed area shifts the
        # full PNG while the map, device and touch coordinates stay put.
        restore_sprite_bounds(folder / (name + ".asset"), rect, offset)
        meta = folder / (name + ".png.meta")
        source = meta.read_text(encoding="utf-8")
        source = re.sub(r"(?m)^  spritePivot: [^\n]+", "  spritePivot: {x: 0.5, y: 0.5}", source)
        meta.write_text(source, encoding="utf-8")


def restore_dynamic_font_atlases(project: Path) -> None:
    # The original fzyh and fzcq atlases are readable 8192x8192 Alpha8
    # Texture2D assets. Do not let the PNG importer compress their glyph data.
    start = "    buildTarget: DefaultTexturePlatform\n"
    original_import = "    textureFormat: -1\n    textureCompression: 2\n"
    atlas_import = "    textureFormat: 1\n    textureCompression: 0\n"
    for font in ("fzyh", "fzcq"):
        path = project / "Assets/Texture2D" / (font + " Atlas.png.meta")
        source = path.read_text(encoding="utf-8")
        header, target = source.split(start, 1)
        target, after = target.split("  spriteSheet:\n", 1)
        if original_import not in target or "    maxTextureSize: 8192\n" not in target:
            raise ValueError(f"Unexpected dynamic font atlas importer in {path}")
        target = target.replace(original_import, atlas_import, 1)
        path.write_text(header + start + target + "  spriteSheet:\n" + after, encoding="utf-8")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--project", type=Path, required=True)
    args = parser.parse_args()
    restore_menu_sprites(args.project)
    restore_board_backgrounds(args.project)
    restore_dynamic_font_atlases(args.project)
