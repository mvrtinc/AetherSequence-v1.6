"""Reproducible atlas slicing/registration; no synthesized or warped poses."""
from pathlib import Path
from PIL import Image, ImageFilter, ImageChops
import json, hashlib, statistics

ROOT=Path(__file__).resolve().parents[2]
SRC=ROOT/'docs/final-pass/source'
DEST=ROOT/'AetherSequenceGD/res/assets/sprites/cursed16/facing'

def cells(path, rows):
    im=Image.open(path).convert('RGBA');w,h=im.size
    result=[]
    for row in range(rows):
        for col in range(4):
            cell=im.crop((round(col*w/4),round(row*h/rows),round((col+1)*w/4),round((row+1)*h/rows)))
            cell.putalpha(cell.getchannel('A').point(lambda a:0 if a<=16 else a));result.append(cell)
    return result

def box(im):
    return im.getchannel('A').point(lambda a:255 if a>220 else 0).getbbox()

def register(im, height, refs, canvas):
    boxes=[box(r) for r in refs];assert all(boxes)
    scale=height/statistics.median(b[3]-b[1] for b in boxes)
    baseline=statistics.median(b[3] for b in boxes)
    # A common cell center and foot baseline; never resize a pose by its own bounds.
    resized=im.resize((round(im.width*scale),round(im.height*scale)),Image.Resampling.NEAREST)
    offset=(canvas//2-round(im.width*.5*scale),canvas*3//4-round(baseline*scale))
    out=Image.new('RGBA',(canvas,canvas));out.alpha_composite(resized,offset)
    core=box(resized);assert core
    assert core[0]+offset[0]>0 and core[2]+offset[0]<canvas and core[1]+offset[1]>0 and core[3]+offset[1]<canvas, (height,core,offset,canvas)
    return out

def main():
    DEST.mkdir(parents=True,exist_ok=True);files=[]
    def save(key,index,im,echo=False):
        p=DEST/f'{key}_{index}{"_echo" if echo else ""}.png';im.save(p)
        files.append(dict(path=p.relative_to(ROOT).as_posix(),size=list(im.size),sha256=hashlib.sha256(p.read_bytes()).hexdigest()))
    def enemy(key,index,im):
        save(key,index,im)
        alpha=im.getchannel('A');edge=ImageChops.subtract(alpha.filter(ImageFilter.MaxFilter(3)),alpha.filter(ImageFilter.MinFilter(3)))
        outline=Image.new('RGBA',im.size,(113,219,201,0));outline.putalpha(edge);save(key,index,outline,True)
    for key,height in [('slime',26),('minislime',17),('knight',36),('shade',38),('sentinel',30)]:
        source=cells(SRC/f'{"slime" if key=="minislime" else key}.png',12)
        for region in range(3):
            # Regional material sets share an anatomical target height.
            refs=[source[region*16+d*4+p] for d in range(4) for p in (0,1)]
            for d in range(4):
                for phase in range(4):
                    i=region*16+d*4+phase;enemy(key,i,register(source[i],height,refs,96))
    for key,height in [('warden',82),('rotking',86),('golem',92)]:
        source=cells(SRC/f'{key}.png',12)
        for direction in range(4):
            refs=[source[p*4+direction] for p in range(4)]
            for pose in range(12):enemy(key,direction*12+pose,register(source[pose*4+direction],height,refs,192))
    old=ROOT/'AetherSequenceGD/res/assets/sprites/cursed16/directions'
    for key,height in [('mage',40),('archer',38),('samurai',40)]:
        source=cells(SRC/f'hero-{key}.png',6)
        refs=[source[row*4+3] for row in range(6)]
        for direction in range(4):
            for pose in range(12):
                if pose<4:im=Image.open(old/f'{key}_{direction*4+pose}.png').convert('RGBA')
                elif pose<8 and direction in (1,3):im=Image.open(old/f'{key}_{(16 if direction==1 else 20)+pose-4}.png').convert('RGBA')
                else:
                    row=(0 if direction==0 else 1) if pose<8 else 2+direction
                    im=register(source[row*4+pose%4],height,refs,96)
                save(key,direction*12+pose,im)
    (ROOT/'docs/final-pass/assets.json').write_text(json.dumps(dict(files=files),indent=2),encoding='utf-8')
    print(len(files),'body and echo frames imported')

if __name__=='__main__':main()
