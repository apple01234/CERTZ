#!/usr/bin/env python3
"""Turn the smooth Godot artwork into real pixel art. Needs pillow and numpy.

  uv run --with pillow --with numpy tools/godot/pixelate-art.py [--check]

Run it after paint-oath.mjs or after replacing a title layer. Files keep their size, so
no layout, UV or expression rectangle changes: every art pixel is just a GRID x GRID block.
Already converted files pass through unchanged. --check only verifies the grid.
"""
import sys
from pathlib import Path

import numpy as np
from PIL import Image

ASSETS = Path(__file__).resolve().parents[2] / 'godot/assets'
CAST = ('lilac', 'vellica', 'lucy', 'scarlet', 'haru')
FACE = 36          # Portrait buttons show it at exactly 2x.
CAST_GRID = 4      # 900x880 busts become 225x220.
CAST_COLORS = 48


def load(path):
    return np.asarray(Image.open(path).convert('RGBA')).astype(np.float32)


def save(path, rgba):
    kwargs = {'lossless': True, 'method': 6} if path.suffix == '.webp' else {'optimize': True}
    Image.fromarray(rgba.astype(np.uint8), 'RGBA').save(path, **kwargs)


def is_grid(rgba, grid):
    first = [np.arange(size) // grid * grid for size in rgba.shape[:2]]
    return np.array_equal(rgba[first[0]][:, first[1]], rgba)


def shrink(rgba, grid, ink=.34, solid=.45):
    """One colour per block. A block crossed by a dark outline keeps the outline."""
    h, w = rgba.shape[:2]
    H, W = -(-h // grid), -(-w // grid)
    pad = np.pad(rgba, ((0, H * grid - h), (0, W * grid - w), (0, 0)), mode='edge')
    cells = pad.reshape(H, grid, W, grid, 4).transpose(0, 2, 1, 3, 4).reshape(H, W, -1, 4)
    alpha = cells[..., 3:] / 255
    total = alpha.sum(2)
    mean = (cells[..., :3] * alpha).sum(2) / np.maximum(total, 1e-3)
    luma = cells[..., :3] @ np.array([.3, .59, .11], np.float32)
    dark = ((luma < (mean @ np.array([.3, .59, .11], np.float32))[..., None] - 26) & (cells[..., 3] > 127))[..., None]
    share = dark.mean(2)
    line = (cells[..., :3] * dark).sum(2) / np.maximum(dark.sum(2), 1)
    color = np.where(share >= ink, line, mean)
    return color, total[..., 0] / cells.shape[2] >= solid


def tidy(mask):
    """Drop single pixels left over from hair strands thinner than the grid."""
    p = np.pad(mask, 1)
    around = sum(np.roll(p, (y, x), (0, 1)) for y in (-1, 0, 1) for x in (-1, 0, 1) if y or x)
    return mask & (around[1:-1, 1:-1] >= 2)


def palette_of(samples, colors):
    """Shared palette for all parts of one picture, so the seams match."""
    rgb = np.concatenate([c[m] for c, m in samples])
    # Count colours by the root of their area, or hair and coat crowd out the irises.
    bins, index, count = np.unique((rgb // 10).astype(int), axis=0, return_inverse=True, return_counts=True)
    rgb = np.stack([np.bincount(index.ravel(), rgb[:, i]) / count for i in range(3)], 1)
    rgb = rgb.repeat(np.ceil(count ** .5).astype(int), 0)
    strip = Image.fromarray(rgb.clip(0, 255).astype(np.uint8)[None], 'RGB')
    pal = strip.quantize(colors, Image.Quantize.MEDIANCUT, kmeans=4).getpalette()[:colors * 3]
    return np.array(pal, np.float32).reshape(-1, 3)


def snap(color, palette):
    flat = color.reshape(-1, 1, 3)
    out = np.empty((flat.shape[0], 3), np.float32)
    for i in range(0, len(flat), 20000):
        diff = (flat[i:i + 20000] - palette[None]) * np.array([.55, .77, .33], np.float32)
        out[i:i + 20000] = palette[(diff ** 2).sum(2).argmin(1)]
    return out.reshape(color.shape)


def expand(color, mask, grid, size):
    rgba = np.dstack([color, mask * 255.])
    rgba[~mask] = 0
    return rgba.repeat(grid, 0).repeat(grid, 1)[:size[0], :size[1]]


def convert(jobs, grid, colors, clean=True, **options):
    """jobs: [(source array, destination)]. All of them share one palette."""
    cells = [shrink(a, grid, **options) for a, _ in jobs]
    if clean:
        cells = [(c, tidy(m)) for c, m in cells]
    palette = palette_of(cells, colors)
    for (source, path), (c, m) in zip(jobs, cells):
        save(path, expand(snap(c, palette), m, grid, source.shape[:2]))
        print(f'{path.relative_to(ASSETS)}  {source.shape[1]}x{source.shape[0]} / {grid}, {colors} colours')


def cast(check):
    folder = ASSETS / 'illustrations'
    for name in CAST:
        body, sheet, blink = (folder / f'{name}{s}.webp' for s in ('', '-expressions', '-blink'))
        # The blink sits at (195, 207) on the bust. Pad it so that both share one grid.
        if check:
            yield body, is_grid(load(body), CAST_GRID)
            yield sheet, is_grid(load(sheet), CAST_GRID)
            continue
        if is_grid(load(body), CAST_GRID):
            continue
        source = load(body)
        face = load(folder / f'{name}-face.webp')
        convert([(source, body), (load(sheet), sheet)], CAST_GRID, CAST_COLORS)
        px, py = 195 % CAST_GRID, 207 % CAST_GRID
        art = np.pad(load(blink), ((py, 0), (px, 0), (0, 0)), mode='edge')
        convert([(art, blink)], CAST_GRID, CAST_COLORS)
        save(blink, load(blink)[py:, px:])
        # A separate 36 pixel head: cropping the bust would leave the eyes too coarse or uneven.
        small = Image.fromarray(face.astype(np.uint8)).resize((FACE * 4, FACE * 4), Image.Resampling.LANCZOS)
        convert([(np.asarray(small).astype(np.float32), folder / f'{name}-face.webp')], 4, 32, clean=False, ink=.42)
        head = load(folder / f'{name}-face.webp')[::4, ::4]
        save(folder / f'{name}-face.webp', head)


SCENERY = [
    # group of files that share a palette, grid, colours
    (['title/land.webp', 'title/front.webp'], 3, 72),
    (['title/sky.webp'], 3, 48),
    (['title/line1.webp', 'title/line2.webp', 'title/line3.webp', 'title/ornament.webp'], 2, 20),
    ([f'story/portal{i}.webp' for i in range(8)], 2, 14),
]
LIGHTS = [  # file, grid, brightness steps
    ('phaser_fx/aura_ring.webp', 8, 6), ('phaser_fx/aura_glow2.webp', 4, 6), ('phaser_fx/aura_circle.webp', 4, 6),
    ('story/glow.png', 2, 6), ('story/fx_ground_shadow.png', 8, 10),
]


def scenery(check):
    for files, grid, colors in SCENERY:
        paths = [ASSETS / f for f in files]
        if check:
            for p in paths:
                yield p, is_grid(load(p), grid)
        elif not all(is_grid(load(p), grid) for p in paths):
            convert([(load(p), p) for p in paths], grid, colors, ink=.5, clean='line' not in files[0])
    for name, grid, steps in LIGHTS:
        if check:
            yield ASSETS / name, is_grid(load(ASSETS / name), grid)
        elif not is_grid(load(ASSETS / name), grid):
            glow(ASSETS / name, grid, steps)
    if check:
        yield ASSETS / 'ui/world_map_sertz.webp', is_grid(load(ASSETS / 'ui/world_map_sertz.webp'), 4)
        return
    convert([(load(ASSETS / 'ui/world_map_sertz.jpg'), ASSETS / 'ui/world_map_sertz.webp')], 4, 72, clean=False)


def glow(path, grid, steps):
    """Light falls off in visible rings instead of a gradient."""
    source = load(path)
    h, w = source.shape[:2]
    cells = source.reshape(h // grid, grid, w // grid, grid, 4).mean((1, 3))
    channel = slice(0, 3) if source[..., 3].min() > 250 else slice(3, 4)  # aura_ring has no alpha
    cells[..., channel] = np.round(cells[..., channel] / 255 * steps) / steps * 255
    cells[cells[..., 3] == 0] = 0
    save(path, cells.repeat(grid, 0).repeat(grid, 1))
    print(f'{path.relative_to(ASSETS)}  {steps} light steps')


def main():
    check = '--check' in sys.argv
    results = list(cast(check)) + list(scenery(check))
    bad = [str(p.relative_to(ASSETS)) for p, ok in results if not ok]
    if bad:
        sys.exit('Not on the pixel grid: ' + ', '.join(bad))
    if check:
        print(f'PIXEL_ART_OK {len(results)} files')


main()
