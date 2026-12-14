#!/usr/bin/env python3
"""
Generates crisp pixel-art Undertale-inspired landmark sprites:
- save_star.png (4-frame animated 16x16 golden Determination Save Star)
- memory_flower.png (4-frame animated 16x16 glowing cyan-lilac Echo Flower)
"""
import os
from PIL import Image

OUT_DIR = os.path.join(os.path.dirname(__file__), "../../godot/assets/story")
os.makedirs(OUT_DIR, exist_ok=True)


def make_save_star():
    # 4 frames x 16x16 horizontal strip (64x16)
    img = Image.new("RGBA", (64, 16), (0, 0, 0, 0))
    px = img.load()

    gold_core = (255, 252, 214, 255)
    gold_mid = (255, 224, 92, 255)
    gold_edge = (232, 158, 36, 255)
    gold_glow = (255, 210, 90, 95)

    for f in range(4):
        ox = f * 16
        cx, cy = 8, 8
        reach = [6, 7, 6, 5][f]
        for y in range(16):
            for x in range(16):
                dx = abs(x - cx)
                dy = abs(y - cy)
                # Classic 4-point diamond/star sparkle
                if dx == 0 and dy <= reach:
                    col = gold_core if dy <= 2 else (gold_mid if dy <= reach - 2 else gold_edge)
                elif dy == 0 and dx <= reach:
                    col = gold_core if dx <= 2 else (gold_mid if dx <= reach - 2 else gold_edge)
                elif dx == 1 and dy <= max(1, reach - 3):
                    col = gold_core if dy == 1 else gold_mid
                elif dy == 1 and dx <= max(1, reach - 3):
                    col = gold_core if dx == 1 else gold_mid
                elif dx == 2 and dy == 2 and f in (1, 2):
                    col = gold_mid
                elif dx + dy <= reach - 1 and (dx <= 2 and dy <= 2):
                    col = gold_glow
                else:
                    continue
                px[ox + x, y] = col

        # Subtle floating corner sparkles on alternating frames
        if f in (0, 2):
            px[ox + 3, 3] = gold_mid
            px[ox + 13, 13] = gold_mid
        else:
            px[ox + 13, 3] = gold_mid
            px[ox + 3, 13] = gold_mid

    path = os.path.join(OUT_DIR, "save_star.png")
    img.save(path)
    print(f"Wrote {path}")


def make_memory_flower():
    # 4 frames x 16x16 horizontal strip (64x16) - Waterfall Echo Flower inspired
    img = Image.new("RGBA", (64, 16), (0, 0, 0, 0))
    px = img.load()

    stem_dark = (42, 92, 118, 255)
    stem_mid = (72, 146, 178, 255)
    petal_outer = (96, 176, 255, 255)
    petal_mid = (164, 224, 255, 255)
    petal_core = (242, 250, 255, 255)
    glow = (145, 215, 255, 110)

    for f in range(4):
        ox = f * 16
        sway = [0, 1, 0, -1][f]

        # Stem & leaves
        for y in range(9, 15):
            sx = 8 + (sway if y <= 11 else 0)
            px[ox + sx, y] = stem_dark if y >= 13 else stem_mid
        px[ox + 6, 12] = stem_mid
        px[ox + 7, 13] = stem_dark
        px[ox + 10, 12] = stem_mid
        px[ox + 9, 13] = stem_dark

        # Glowing blossom head
        cx, cy = 8 + sway, 6
        for dy in range(-3, 4):
            for dx in range(-3, 4):
                d = abs(dx) + abs(dy)
                x, y = cx + dx, cy + dy
                if not (0 <= x < 16 and 0 <= y < 16):
                    continue
                if d <= 1:
                    px[ox + x, y] = petal_core
                elif d == 2:
                    px[ox + x, y] = petal_mid
                elif d == 3 and (dx == 0 or dy == 0 or (abs(dx) == 2 and abs(dy) == 1)):
                    px[ox + x, y] = petal_outer
                elif d == 4 and (dx == 0 or dy == 0) and f in (1, 2):
                    px[ox + x, y] = glow

        # Drifting echo spore above flower
        sy = [2, 1, 2, 3][f]
        sx = 8 + [1, 2, -1, 0][f]
        px[ox + sx, sy] = petal_core

    path = os.path.join(OUT_DIR, "memory_flower.png")
    img.save(path)
    print(f"Wrote {path}")


if __name__ == "__main__":
    make_save_star()
    make_memory_flower()
    print("ALL_UNDERTALE_ART_OK")
