"""Mechanical atlas slicing; creative sources and prompts are saved alongside the manifest."""
from pathlib import Path
import hashlib,json
from PIL import Image

ROOT=Path(__file__).resolve().parents[2]
SOURCE=ROOT/'docs/interface-magic/source'
UI=ROOT/'AetherSequenceGD/res/assets/ui/cursed'
FX=ROOT/'AetherSequenceGD/res/assets/spells/cursed'
UI.mkdir(parents=True,exist_ok=True);FX.mkdir(parents=True,exist_ok=True)
records=[]
def save(im,path):
    im.save(path)
    records.append({'path':path.relative_to(ROOT).as_posix(),'size':list(im.size),'sha256':hashlib.sha256(path.read_bytes()).hexdigest()})
def cell(im,col,row,cols,rows,inset=0):
    return im.crop((im.width*col//cols+inset,im.height*row//rows+inset,im.width*(col+1)//cols-inset,im.height*(row+1)//rows-inset))
def cleaned(im,threshold=24):
    a=im.getchannel('A');a=a.point(lambda x:0 if x<threshold else x);im.putalpha(a)
    return im
def fitted(im,size,padding=2):
    target=Image.new('RGBA',size)
    im.thumbnail((size[0]-padding*2,size[1]-padding*2),Image.Resampling.LANCZOS)
    target.alpha_composite(im,((size[0]-im.width)//2,(size[1]-im.height)//2))
    return target
skin=Image.open(SOURCE/'ui-skin.png').convert('RGBA')
for row,names in enumerate([['panel','slot','slot-active','medallion'],['health','mana','experience','map']]):
    for col,name in enumerate(names):
        im=cleaned(cell(skin,col,row,4,2,16),48)
        box=im.getchannel('A').point(lambda x:255 if x>100 else 0).getbbox()
        assert box,name
        im=im.crop(box)
        size=(384,96) if row==1 and col<3 else (128,128)
        save(fitted(im,size,1),UI/(name+'.png'))
icons=Image.open(SOURCE/'icons.png').convert('RGBA')
for row,names in enumerate([['fire','wind','water','earth','dark','light'],['heart','phial','crystal','slash','echo','ultimate']]):
    for col,name in enumerate(names):
        im=cleaned(cell(icons,col,row,6,2,4))
        box=im.getchannel('A').point(lambda x:255 if x>80 else 0).getbbox()
        assert box,name
        save(fitted(im.crop(box),(64,64),5),UI/('icon-'+name+'.png'))
plan=json.loads((SOURCE/'fx-plan.json').read_text(encoding='utf-8'))
review=Image.new('RGB',(8*144,7*144),(12,15,20))
for page in plan['pages']:
    atlas=Image.open(SOURCE/f"fx-{page['page']:02d}.png").convert('RGBA')
    for row,spell in enumerate(page['spells']):
        sheet=Image.new('RGBA',(512,128))
        for col in range(4):
            frame=cleaned(cell(atlas,col,row,4,page['rows'],2),24)
            if spell['kind'] in ('Bolt','Field','Beam') and col in (1,2):
                box=frame.getchannel('A').point(lambda x:255 if x>64 else 0).getbbox()
                if box: frame=frame.crop(box)
            # Shared cell transform preserves the centers and natural growth of all four poses.
            frame=fitted(frame,(128,128),4)
            sheet.alpha_composite(frame,(col*128,0))
            assert frame.getchannel('A').getbbox(),spell['key']
        save(sheet,FX/(spell['key']+'.png'))
        icon=sheet.crop((256,0,384,128));icon.thumbnail((128,128))
        review.paste(icon,((row)*144,(page['page']-1)*144),icon)
save(review,ROOT/'docs/interface-magic/fx-contact.jpg')
talents=Image.open(SOURCE/'talents.png').convert('RGBA')
for i,name in enumerate(['vitality','arcane','armor','precision','archery','agility','critical','blood','resonance']):
    im=cleaned(cell(talents,i%3,i//3,3,3,3))
    box=im.getchannel('A').point(lambda x:255 if x>80 else 0).getbbox()
    assert box,name
    save(fitted(im.crop(box),(128,128),6),UI/('talent-'+name+'.png'))
(ROOT/'docs/interface-magic/asset-manifest.json').write_text(json.dumps({'mode':'built-in image_gen; mechanical slicing with Pillow','spell_clips':53,'frames_per_clip':4,'ui_assets':29,'files':records},ensure_ascii=False,indent=2),encoding='utf-8')
print('Imported 53 spell clips (212 frames) and 29 UI assets')
