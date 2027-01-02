"""Bake the existing 16px road masks. uv run --with pillow --with numpy tools/godot/paint-meadows.py [--check]"""
import json
import sys
from pathlib import Path
from random import Random

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ART = Path(__file__).resolve().parents[2] / 'godot/assets/story'
DEST = ART / 'may'


def paint(room, name):
    rng = Random(name)
    ri = rng.randint
    grid = np.array(room['Ground']).reshape(room['Rows'] * 4, -1)
    h, w = (v * 13 for v in grid.shape)
    town = name.endswith('v') or name in ('village', 'lilacworld1x2', 'lilacworld2x1')
    forest = name in ('lilacworld6x1', 'lilacworld12x3', 'lilacworld3x2')

    def smooth(mask, radius):
        enlarged = Image.fromarray(mask.astype('uint8') * 255).resize((w, h), Image.Resampling.NEAREST)
        return np.asarray(enlarged.filter(ImageFilter.GaussianBlur(radius)), dtype='int16')

    def noise(scale):
        values = bytes(ri(0, 255) for _ in range((w // scale)*(h // scale)))
        small = Image.frombytes('L', (w // scale, h // scale), values)
        return np.asarray(small.resize((w, h), Image.Resampling.BICUBIC), dtype='int16') - 128

    # Keep the original route centres, rounding the outside corners and feathering the verge.
    grass = noise(24) + noise(6)//3 + noise(2)//4
    fleck = noise(2)
    road = smooth(grid >= 1160, 9) + noise(12)//4 + fleck//7
    shade = smooth(grid < 0, 13) + grass//2
    base = ('#90c84c' if town else '#78c752' if not forest else '#67b451')
    image = Image.new('RGBA', (w, h), base)
    for mask, color in [(grass>85, '#9bd552' if town else '#87cf58'),
                        (grass<-78, '#7cba47' if town else '#64b24c'),
                        (shade>62, '#62ad44' if town else '#56a242'),
                        (shade>140, '#46933d'), (shade>214, '#367c40'),
                        (road>105, '#a6c352'), (road>124, '#beaa54'),
                        (road>143, '#deb064'), (road>167, '#f0cc83' if town else '#e8bf75'),
                        (road>180, '#f5d88e' if town else '#edcb80')]:
        image.paste(color, mask=Image.fromarray(mask))
    draw = ImageDraw.Draw(image)

    def tufts(x, y):
        color = '#439447' if shade[y, x]<120 else '#2a7337'
        for dx in [-2, 0, 2]:
            height = ri(1, 3)
            draw.line((x+dx, y, x+dx*1.5, y-height), color)
            draw.point((x+dx+1, y-height), '#c1e864')

    def blossom(x, y, col):
        draw.line((x-2,y,x+2,y),'#448540')
        draw.line((x-1,y-1,x+2,y-1),'#64ab32')
        draw.ellipse((x-2,y-5,x+2,y-1),'#bd7053')
        draw.rectangle((x-1,y-6,x+1,y-2),col)
        draw.rectangle((x-2,y-5,x+2,y-3),col)
        draw.point((x,y-4),'#ff9831')

    def cap(x, y):
        draw.ellipse((x-4,y-2,x+4,y),'#397936')
        draw.rectangle((x-1,y-5,x+1,y-1),'#ffdfa6')
        draw.ellipse((x-5,y-10,x+5,y-4),'#942d30')
        draw.ellipse((x-4,y-10,x+4,y-5),'#f14727')
        for dx, dy in [(-3,-7),(0,-9),(2,-7)]:
            draw.rectangle((x+dx,y+dy,x+dx+1,y+dy+1),'#fffac5')

    bloom = Image.open(DEST / 'bloom.png')
    for _ in range(h*w//66):
        x, y = ri(0,w-1), ri(0,h-1)
        if road[y,x]>185:
            if ri(1,9)==1:
                draw.line((x-1,y+1,x+2,y+1),'#cc9957')
                draw.line((x,y,x+2,y),'#ffe7a4')
            elif town and ri(0,6)==0:
                draw.rounded_rectangle((x-4,y,x+5,y+5),2,'#d1a556')
                draw.rounded_rectangle((x-4,y-1,x+5,y+4),2,'#ffdfa0')
        elif road[y,x]<125:
            if ri(0,4)==0 or shade[y,x]>94:
                tufts(x,y)
            else:
                draw.line((x,y,x+1,y-1),rng.choice(['#aadd52','#72b344','#96cf46']))
    for _ in range(w*h//1300):
        x, y = ri(14,w-15),ri(16,h-8)
        if road[y,x]>77 or shade[y,x]>190: continue
        if shade[y,x]>76:
            if ri(0,4): image.alpha_composite(bloom,(x-13,y-17))
            else: cap(x,y)
        elif ri(0,2):
            color = rng.choice(['#ffffdb','#fffed7','#ffcc53','#ffa6ba','#e7abff'])
            for _ in range(ri(2,6)):
                blossom(x+ri(-10,10),y+ri(-7,6),color)
    # A plank rail ends at each opening, with no new collision lines inside the field.
    for j in range(1,len(grid)):
        for i in range(0,grid.shape[1]-1,2):
            if not (grid[j,i]<0 and grid[j-1,i]>=0) or room['WaterAnim']: continue
            if not town and ((i//8+j)%3!=0): continue
            x,y=i*13,j*13+3
            for delta in [0,6]:
                draw.rectangle((x,y-10+delta,x+26,y-7+delta),'#563734')
                draw.line((x,y-9+delta,x+26,y-9+delta),'#e49a58')
                draw.line((x,y-8+delta,x+26,y-8+delta),'#ad5b38')
            for k in (x,x+26):
                draw.rectangle((k-2,y-12,k+2,y+1),'#533338')
                draw.rectangle((k-1,y-12,k+1,y),'#9f5435')
                draw.line((k-1,y-11,k-1,y),'#e29951')
                draw.ellipse((k-3,y-15,k+3,y-10),'#563333')
                draw.ellipse((k-2,y-14,k+2,y-11),'#f6ba6e')
                draw.line((k-1,y-13,k+1,y-13),'#ae653d')
    if room['WaterAnim']:
        image.putalpha(Image.fromarray(smooth(grid>=0,0).astype('uint8')))
    return image


if __name__ == '__main__':
    count = 0
    for path in sorted(ART.glob('*.json')):
        data = json.loads(path.read_text())
        if data['Theme'] != 'meadow' or data.get('Trail') is not None: continue
        pixels = paint(data, path.stem)
        out = DEST / (path.stem+'.png')
        if '--check' in sys.argv:
            assert Image.open(out).tobytes() == pixels.tobytes(), path
        else:
            pixels.save(out)
        count += 1
    print(f'MEADOWS_OK {count}')
