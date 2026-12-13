"""Mechanical atlas import: fixed pivots, a common scale, no synthesized poses."""
from pathlib import Path
import json, hashlib, statistics
from PIL import Image

ROOT = Path(__file__).resolve().parents[2]
SRC = ROOT / 'docs/arrow-animation/source'
ASSETS = ROOT / 'AetherSequenceGD/res/assets'

def cells(path):
    im = Image.open(path).convert('RGBA')
    w, h = im.size
    result = []
    for row in range(6):
        for col in range(4):
            cell = im.crop((round(col*w/4), round(row*h/6), round((col+1)*w/4), round((row+1)*h/6)))
            cell.putalpha(cell.getchannel('A').point(lambda a: 0 if a <= 16 else a))
            result.append(cell)
    return result

def main():
    files = []
    def save(im, relative):
        dest = ASSETS / relative; dest.parent.mkdir(parents=True, exist_ok=True); im.save(dest)
        files.append(dict(path=dest.relative_to(ROOT).as_posix(), size=list(im.size), sha256=hashlib.sha256(dest.read_bytes()).hexdigest()))
    tags = ['fire','wind','water','earth','dark','light']
    for kind in ['flight','impact']:
        for i, cell in enumerate(cells(SRC / f'{kind}.png')):
            size = (48,24) if kind == 'flight' else (64,64)
            save(cell.resize(size,Image.Resampling.NEAREST), f'fx/cursed16/arrows/{kind}-{tags[i//4]}-{i%4}.png')
    for key,height in [('archer',38),('mage',40),('samurai',40)]:
        frames = cells(SRC / f'{key}.png')
        boxes = [im.getchannel('A').point(lambda a: 255 if a>245 else 0).getbbox() for im in frames]
        assert all(boxes), key
        scale = height / statistics.median(b[3]-b[1] for b in boxes[:16])
        for i, cell in enumerate(frames):
            # Keep each row's common foot baseline; individual pose bounds never rescale.
            baseline = statistics.median(b[3] for b in boxes[i//4*4:i//4*4+4])
            canvas = Image.new('RGBA',(96,96));w,h = cell.size
            resized = cell.resize((round(w*scale),round(h*scale)),Image.Resampling.NEAREST)
            offset = (48-round(w*.5*scale),72-round(baseline*scale))
            box = resized.getchannel('A').getbbox();assert box
            assert box[0]+offset[0]>=0 and box[2]+offset[0]<=96 and box[1]+offset[1]>=0 and box[3]+offset[1]<=96,(key,i,box,offset)
            canvas.alpha_composite(resized,offset)
            save(canvas,f'sprites/cursed16/directions/{key}_{i}.png')
    (ROOT/'docs/arrow-animation/assets.json').write_text(json.dumps(dict(files=files),indent=2),encoding='utf-8')
    print(len(files),'assets imported')

if __name__ == '__main__': main()
