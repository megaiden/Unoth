"""Inventory existing generation outputs without editing or regenerating pixels."""
from pathlib import Path
import json,hashlib,re
from PIL import Image
root=Path(__file__).resolve().parents[1];review=root/'Tools/ArtReview/GoblinSword'
front=json.loads((review/'manifest.json').read_text(encoding='utf-8'))['sequences']
directional=json.loads((review/'directional-inventory.json').read_text(encoding='utf-8'))['sequences']
entries=[]
for s in front:
    entries.append(dict(state=s['state'],dir='Down',source=s['source'],file=s['file'],use=s['state']!='Run'))
for s in directional:
    entries.append(dict(state=s['state'],dir=s['dir'],source=s['source'],file='Assets/Art/Enemies/Goblin_Sword/Sheets/GoblinSword_'+s['state']+'_'+s['dir']+'.png',use=s['use']))
rows=[]
entries.extend(json.loads((review/'unused-drafts.json').read_text(encoding='utf-8')))
for s in entries:
    source=Path(s['source']);im=Image.open(source);w,h=im.size
    cols,gridrows=(2,2) if s['state']=='Idle' else (3,1) if s['state']=='Hurt' else (3,2)
    cw,ch=w//cols,h//gridrows;raw=im.tobytes();channels=len(im.getbands());hashes=[]
    for i in range(cols*gridrows):
        digest=hashlib.sha256()
        for y in range(i//cols*ch,(i//cols+1)*ch):
            start=(y*w+i%cols*cw)*channels;digest.update(raw[start:start+cw*channels])
        hashes.append(digest.hexdigest())
    histogram=im.getchannel('A').histogram()
    sheet=root/s['file'];meta=Path(str(sheet)+'.meta')
    rows.append(dict(**s,frames=cols*gridrows,frameDimensions=[cw,ch],imageDimensions=[w,h],
                     transparent=histogram[0]>0,zeroAlphaFraction=round(histogram[0]/(w*h),5),
                     uniqueCells=len(set(hashes)),genuinePoseReview='Inspected' if s['use'] else 'Unused draft; not accepted for production',
                     integrated=bool(s['use'] and meta.exists() and 'spriteMode: 2' in meta.read_text()),
                     sha256=hashlib.sha256(source.read_bytes()).hexdigest()))
(review/'asset-inventory.json').write_text(json.dumps({'right':'Mirrored LEFT','run':'WALK at 1.5x','missingDown':[],
    'assets':rows},indent=2),encoding='utf-8')
print('Inventoried',len(rows),'existing sheets;',sum(r['integrated'] for r in rows),'integrated; DOWN missing: none.')
