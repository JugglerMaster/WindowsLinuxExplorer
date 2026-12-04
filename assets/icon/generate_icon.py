#!/usr/bin/env python3
"""Reproducible generator for the WindowsLinuxExplorer app icon.

Usage: python "assets/icon/generate_icon.py"

Outputs a multi-size .ico file at src/WindowsLinuxExplorer.App/Assets/app.ico.
Source artwork (rendered at 512px, then resampled to each ICO entry):
a deep-indigo rounded tile with a subtle vertical gradient and a
bright-blue border; inside it, two dual-pane boxes (left = yellow local folder,
right = white terminal) with a blue transfer arrow bridging them.
"""
from __future__ import annotations
from pathlib import Path
from PIL import Image, ImageDraw

SIZES = [16, 24, 32, 48, 64, 128, 256]
OUT = Path(__file__).resolve().parent.parent.parent / "src" / "WindowsLinuxExplorer.App" / "Assets" / "app.ico"

# Artwork constants (unit space 0..1).
TILE_RADIUS = 0.20
PANE_TOP, PANE_BOTTOM = 0.20, 0.76
PANE_W = 0.36
LEFT_X0, LEFT_X1 = 0.07, 0.07 + PANE_W
RIGHT_X0, RIGHT_X1 = 0.57, 0.57 + PANE_W
DIVIDER_X = 0.50
ACCENT = (0x4C, 0x9A, 0xFF, 255)
WHITE = (0xE8, 0xEE, 0xF8, 255)
YELLOW = (0xFF, 0xD4, 0x4D, 255)


def draw_artwork(size: int) -> Image.Image:
    img = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)

    # Deep indigo vertical gradient background (clipped to rounded tile).
    grad = Image.new("RGB", (size, size))
    gdraw = ImageDraw.Draw(grad)
    for y in range(size):
        t = y / max(1, size - 1)
        r = int(0x2B - (0x2B - 0x1A) * t)
        g = int(0x4A - (0x4A - 0x2A) * t)
        b = int(0x7B - (0x7B - 0x4B) * t)
        gdraw.rectangle([0, y, size, y], fill=(r, g, b))
    mask = Image.new("L", (size, size), 0)
    md = ImageDraw.Draw(mask)
    radius = int(size * TILE_RADIUS)
    md.rounded_rectangle([0, 0, size - 1, size - 1], radius=radius, fill=255)
    grad.putalpha(mask)
    img.paste(grad, (0, 0), mask)
    draw = ImageDraw.Draw(img)

    # Bright blue border.
    draw.rounded_rectangle(
        [1, 1, size - 2, size - 2],
        radius=radius - 1,
        outline=ACCENT,
        width=max(1, size // 96),
    )

    def u(x: float) -> int:
        return int(x * size)

    pane_rad = int(size * 0.035)
    # Pane boxes.
    left_fill, right_fill = (0x3D, 0x55, 0x77, 255), (0x24, 0x36, 0x5C, 255)
    for x0, x1, fill in ((LEFT_X0, LEFT_X1, left_fill), (RIGHT_X0, RIGHT_X1, right_fill)):
        draw.rounded_rectangle(
            [u(x0), u(PANE_TOP), u(x1), u(PANE_BOTTOM)],
            radius=pane_rad,
            fill=fill,
            outline=WHITE,
            width=max(1, size // 128),
        )

    # Left pane: yellow folder glyph (body + tab), centered.
    folder_w, folder_h = 0.26, 0.24
    folder_x0 = LEFT_X0 + (PANE_W - folder_w) / 2
    folder_y0 = PANE_TOP + (PANE_BOTTOM - PANE_TOP - folder_h) / 2
    # Tab (small rectangle on the top-left edge).
    draw.rectangle(
        [u(folder_x0 + 0.02), u(folder_y0 - 0.022), u(folder_x0 + 0.11), u(folder_y0 + 0.004)],
        fill=YELLOW,
    )
    # Body.
    draw.rounded_rectangle(
        [u(folder_x0), u(folder_y0), u(folder_x0 + folder_w), u(folder_y0 + folder_h)],
        radius=int(size * 0.02),
        fill=YELLOW,
    )

    # Right pane: white terminal glyph (prompt + cursor line), centered.
    term_w, term_h = 0.24, 0.28
    term_x0 = RIGHT_X0 + (PANE_W - term_w) / 2
    term_y0 = PANE_TOP + (PANE_BOTTOM - PANE_TOP - term_h) / 2
    pane_mid_y = PANE_TOP + (PANE_BOTTOM - PANE_TOP) / 2
    # Prompt chevron at left of a terminal line.
    prompt_cx = term_x0 + 0.045
    prompt_y = term_y0 + 0.07
    chevron_w, chevron_h = 0.035, 0.055
    draw.line([u(prompt_cx), u(prompt_y), u(prompt_cx + chevron_w), u(prompt_y + chevron_h / 2)], fill=WHITE, width=max(1, size // 96))
    draw.line([u(prompt_cx + chevron_w), u(prompt_y + chevron_h / 2), u(prompt_cx), u(prompt_y + chevron_h)], fill=WHITE, width=max(1, size // 96))
    # Cursor/line to the right of the chevron.
    draw.line([u(term_x0 + 0.12), u(prompt_y + chevron_h / 2), u(term_x0 + 0.19), u(prompt_y + chevron_h / 2)], fill=WHITE, width=max(1, size // 96))
    # Second prompt line (lower), shorter.
    prompt_y2 = term_y0 + 0.16
    draw.line([u(term_x0 + 0.045), u(prompt_y2), u(term_x0 + 0.07), u(prompt_y2 + chevron_h * 0.9)], fill=WHITE, width=max(1, size // 96))
    draw.line([u(term_x0 + 0.07), u(prompt_y2 + chevron_h * 0.9), u(term_x0 + 0.045), u(prompt_y2 + chevron_h * 1.5)], fill=WHITE, width=max(1, size // 96))
    draw.line([u(term_x0 + 0.11), u(prompt_y2 + chevron_h * 0.7), u(term_x0 + 0.19), u(prompt_y2 + chevron_h * 0.7)], fill=WHITE, width=max(1, size // 96))

    # Blue transfer arrows bridging the two panes across the divider.
    arrow_y = pane_mid_y
    ax0 = LEFT_X1 + 0.015
    ax1 = RIGHT_X0 - 0.015
    arrow_w = max(2, size // 56)
    draw.line([u(ax0), u(arrow_y), u(ax1), u(arrow_y)], fill=ACCENT, width=arrow_w)
    head_y = arrow_y + 0.055
    draw.line([u(ax1), u(arrow_y), u(ax1 - 0.045), u(arrow_y - 0.045)], fill=ACCENT, width=arrow_w)
    draw.line([u(ax1), u(arrow_y), u(ax1 - 0.045), u(arrow_y + 0.045)], fill=ACCENT, width=arrow_w)

    img.putalpha(mask)
    return img


def main() -> None:
    OUT.parent.mkdir(parents=True, exist_ok=True)
    artwork = draw_artwork(512)
    artwork.save(OUT, format="ICO", sizes=[(s, s) for s in SIZES])
    print(f"Wrote {OUT} ({len(SIZES)} sizes, {OUT.stat().st_size} bytes)")
    artwork.convert("RGBA").save(Path(__file__).resolve().parent / "preview.png")


if __name__ == "__main__":
    main()
