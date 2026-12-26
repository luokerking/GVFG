"""Generates the GVFG app icon from code so the branding is reproducible.

Usage: python tools/make_icon.py
Requires Pillow (pip install pillow).
"""

from __future__ import annotations

import math
from pathlib import Path

from PIL import Image, ImageDraw, ImageFilter


ROOT = Path(__file__).resolve().parents[1]
ASSETS = ROOT / "src" / "Gvfg.App" / "Assets"
ASSETS.mkdir(parents=True, exist_ok=True)

SIZE = 1024
SCALE = 2
W = SIZE * SCALE


def lerp(a: float, b: float, t: float) -> float:
    return a + (b - a) * t


def mix(c1: tuple[int, int, int], c2: tuple[int, int, int], t: float) -> tuple[int, int, int, int]:
    return (
        int(lerp(c1[0], c2[0], t)),
        int(lerp(c1[1], c2[1], t)),
        int(lerp(c1[2], c2[2], t)),
        255,
    )


def make_gradient() -> Image.Image:
    top = (142, 105, 255)
    mid = (95, 116, 255)
    bottom = (55, 210, 236)
    image = Image.new("RGBA", (W, W))
    pixels = image.load()
    for y in range(W):
        for x in range(W):
            t = (x * 0.35 + y * 0.65) / (W - 1)
            if t < 0.52:
                color = mix(top, mid, t / 0.52)
            else:
                color = mix(mid, bottom, (t - 0.52) / 0.48)
            pixels[x, y] = color
    return image


def rounded_mask(size: int, radius: int) -> Image.Image:
    mask = Image.new("L", (size, size), 0)
    ImageDraw.Draw(mask).rounded_rectangle((0, 0, size - 1, size - 1), radius=radius, fill=255)
    return mask


def main() -> None:
    margin = 36 * SCALE
    tile = W - margin * 2
    radius = int(tile * 0.225)

    tile_image = make_gradient().resize((tile, tile), Image.Resampling.LANCZOS)

    # Soft highlight in the upper-left gives the flat gradient a glassy depth.
    highlight = Image.new("RGBA", (tile, tile), (0, 0, 0, 0))
    highlight_px = highlight.load()
    for y in range(tile):
        for x in range(tile):
            d = math.hypot(x - tile * 0.22, y - tile * 0.16) / (tile * 0.62)
            alpha = int(max(0.0, 1.0 - d) ** 2 * 74)
            highlight_px[x, y] = (255, 255, 255, alpha)
    tile_image = Image.alpha_composite(tile_image, highlight)

    mask = rounded_mask(tile, radius)
    tile_image.putalpha(mask)

    canvas = Image.new("RGBA", (W, W), (0, 0, 0, 0))
    # Drop shadow under the tile.
    shadow = Image.new("RGBA", (W, W), (0, 0, 0, 0))
    shadow_draw = ImageDraw.Draw(shadow)
    shadow_draw.rounded_rectangle(
        (margin, margin + 22 * SCALE, W - margin, W - margin + 22 * SCALE),
        radius=radius,
        fill=(0, 0, 0, 110),
    )
    shadow = shadow.filter(ImageFilter.GaussianBlur(22 * SCALE))
    canvas = Image.alpha_composite(canvas, shadow)
    canvas.alpha_composite(tile_image, (margin, margin))

    # Five rounded waveform bars - a voice becoming a signal.
    bars_layer = Image.new("RGBA", (W, W), (0, 0, 0, 0))
    bars_shadow = Image.new("RGBA", (W, W), (0, 0, 0, 0))
    draw = ImageDraw.Draw(bars_layer)
    shadow_draw = ImageDraw.Draw(bars_shadow)

    bar_width = 80 * SCALE
    gap = 36 * SCALE
    heights = [255, 420, 600, 420, 255]
    total = len(heights) * bar_width + (len(heights) - 1) * gap
    x = (W - total) // 2
    center_y = int(W * 0.515)

    for height in heights:
        h = height * SCALE
        top = center_y - h // 2
        box = (x, top, x + bar_width, top + h)
        r = bar_width // 2
        shadow_draw.rounded_rectangle(
            (box[0] + 6 * SCALE, box[1] + 14 * SCALE, box[2] + 6 * SCALE, box[3] + 14 * SCALE),
            radius=r,
            fill=(18, 8, 65, 105),
        )
        draw.rounded_rectangle(box, radius=r, fill=(255, 255, 255, 250))
        x += bar_width + gap

    bars_shadow = bars_shadow.filter(ImageFilter.GaussianBlur(12 * SCALE))
    canvas = Image.alpha_composite(canvas, bars_shadow)
    canvas = Image.alpha_composite(canvas, bars_layer)

    final = canvas.resize((SIZE, SIZE), Image.Resampling.LANCZOS)

    # A slim translucent rim makes the tile feel finished on light and dark backgrounds.
    rim = Image.new("RGBA", (W, W), (0, 0, 0, 0))
    rim_draw = ImageDraw.Draw(rim)
    rim_draw.rounded_rectangle(
        (margin, margin, W - margin - 1, W - margin - 1),
        radius=radius,
        outline=(255, 255, 255, 54),
        width=2 * SCALE,
    )
    final = Image.alpha_composite(final, rim.resize((SIZE, SIZE), Image.Resampling.LANCZOS))

    final.save(ASSETS / "gvfg-512.png")
    final.resize((256, 256), Image.Resampling.LANCZOS).save(
        ASSETS / "gvfg.ico",
        format="ICO",
        sizes=[(256, 256), (128, 128), (64, 64), (48, 48), (32, 32), (24, 24), (16, 16)],
    )
    final.resize((256, 256), Image.Resampling.LANCZOS).save(ASSETS / "gvfg-256.png")
    print(f"Wrote {ASSETS / 'gvfg.ico'}")


if __name__ == "__main__":
    main()
