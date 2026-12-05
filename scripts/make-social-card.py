#!/usr/bin/env python3
"""Render assets/social-card.png (1280x640) for the beesum-min launch.

Palette comes from docs/assets/stylesheets/suprematism.css: black paper,
red accent, hard edges. The bee mark is black and red on transparency, so it
sits on a paper tile instead of directly on the black background.

Usage:
    python scripts/make-social-card.py
"""

from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[1]
MARK = ROOT / "docs" / "assets" / "brand" / "mark.png"
OUTPUT = ROOT / "assets" / "social-card.png"

WIDTH, HEIGHT = 1280, 640
SCALE = 2  # render large, downscale for clean edges

BLACK = (0, 0, 0)
PAPER = (241, 237, 227)  # --md-default-bg-color
INK = (17, 17, 17)       # --md-primary-fg-color
RED = (215, 25, 32)      # --md-accent-fg-color

BOLD_FONTS = (
    "C:/Windows/Fonts/arialbd.ttf",
    "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf",
    "/System/Library/Fonts/Supplemental/Arial Bold.ttf",
)
MONO_FONTS = (
    "C:/Windows/Fonts/consolab.ttf",
    "/usr/share/fonts/truetype/dejavu/DejaVuSansMono-Bold.ttf",
    "/System/Library/Fonts/Supplemental/Courier New Bold.ttf",
)

TITLE = "beesum-min"
STATS = "589,451 -> 61,609 chars, 89.5% less, 8 GB GPU"
MARGIN = 72


def load_font(candidates: tuple[str, ...], size: int) -> ImageFont.FreeTypeFont:
    for candidate in candidates:
        path = Path(candidate)
        if path.exists():
            return ImageFont.truetype(str(path), size)
    raise SystemExit("No usable font found; add one to the font candidates.")


def fit_font(
    draw: ImageDraw.ImageDraw,
    text: str,
    candidates: tuple[str, ...],
    start: int,
    maximum_width: int,
) -> ImageFont.FreeTypeFont:
    size = start
    while size > 8:
        font = load_font(candidates, size)
        if draw.textlength(text, font=font) <= maximum_width:
            return font
        size -= 1
    return load_font(candidates, 8)


def rotated_square(size: int, color: tuple[int, int, int], angle: float) -> Image.Image:
    layer = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    ImageDraw.Draw(layer).rectangle((0, 0, size - 1, size - 1), fill=color + (255,))
    return layer.rotate(angle, expand=True, resample=Image.BICUBIC)


def main() -> None:
    canvas = Image.new("RGB", (WIDTH * SCALE, HEIGHT * SCALE), BLACK)
    draw = ImageDraw.Draw(canvas)

    def scaled(value: int) -> int:
        return value * SCALE

    # Paper tile that keeps the black bee strokes visible.
    tile = (scaled(MARGIN), scaled(84), scaled(MARGIN + 330), scaled(84 + 330))
    draw.rectangle(tile, fill=PAPER)

    mark = Image.open(MARK).convert("RGBA")
    mark = mark.crop(mark.getbbox())  # drop the transparent margin
    mark.thumbnail((scaled(286), scaled(286)), Image.LANCZOS)
    mark_x = tile[0] + ((tile[2] - tile[0]) - mark.width) // 2
    mark_y = tile[1] + ((tile[3] - tile[1]) - mark.height) // 2
    canvas.paste(mark, (mark_x, mark_y), mark)

    # Suprematist red square and rule.
    accent = rotated_square(scaled(84), RED, 9)
    canvas.paste(accent, (scaled(1128), scaled(104)), accent)

    draw.rectangle(
        (scaled(MARGIN), scaled(442), scaled(WIDTH - MARGIN), scaled(450)),
        fill=RED,
    )

    title_font = fit_font(draw, TITLE, BOLD_FONTS, scaled(112), scaled(640))
    title_box = draw.textbbox((0, 0), TITLE, font=title_font)
    title_y = tile[1] + ((tile[3] - tile[1]) - (title_box[3] - title_box[1])) // 2 - title_box[1]
    draw.text((scaled(452), title_y), TITLE, font=title_font, fill=PAPER)

    # Paper band under the red rule carries the measured numbers in ink.
    draw.rectangle(
        (scaled(MARGIN), scaled(458), scaled(WIDTH - MARGIN), scaled(566)),
        fill=PAPER,
    )
    stats_font = fit_font(draw, STATS, MONO_FONTS, scaled(44), scaled(WIDTH - 2 * MARGIN - 48))
    stats_width = draw.textlength(STATS, font=stats_font)
    stats_x = (scaled(WIDTH) - stats_width) / 2
    stats_box = draw.textbbox((0, 0), STATS, font=stats_font)
    stats_y = (
        scaled(458)
        + ((scaled(566) - scaled(458)) - (stats_box[3] - stats_box[1])) // 2
        - stats_box[1]
    )
    draw.text((stats_x, stats_y), STATS, font=stats_font, fill=INK)

    card = canvas.resize((WIDTH, HEIGHT), Image.LANCZOS)
    OUTPUT.parent.mkdir(parents=True, exist_ok=True)
    card.save(OUTPUT, format="PNG", optimize=True)
    print(f"wrote {OUTPUT.relative_to(ROOT)} ({WIDTH}x{HEIGHT})")


if __name__ == "__main__":
    main()
