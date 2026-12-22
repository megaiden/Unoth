"""Reuse generated three-row sheets with the existing Unity import pipeline."""
from pathlib import Path
from PIL import Image
import json,shutil,statistics,sys
root=Path(__file__).resolve().parents[1]
enemy=sys.argv[1] if len(sys.argv)>1 else 'GoblinBow'
folder={'GoblinBow':'Goblin_Bow','GoblinStaff':'Goblin_Staff','Cyclops':'Cyclops','SpikesDemon':'BattleShip_SpikesDemon'}[enemy]
review=root/'Tools/ArtReview'/enemy
project=root/'Temp'/enemy/'Project'
manifest=json.loads((review/'manifest.json').read_text(encoding='utf-8'))
entries=[]
for sheet in manifest['sequences']:
    path=sheet['file'];im=Image.open(root/path);cols,rows=sheet['cols'],sheet['rows'];w,h=im.width//cols,im.height//rows
    assert im.mode=='RGBA' and im.getchannel('A').getextrema()[0]==0
    heights=[];baselines=[]
    for row in range(rows):
        frame=cols-1 if sheet['state'] in ['Attack','Hurt'] else 0
        xs,ys=frame*w,row*h
        ys_with_pixels=[y for y in range(h) if any(im.getpixel((xs+x,ys+y))[3]>127 for x in range(int(w*.38),int(w*.67)))]
        heights.append(max(ys_with_pixels)-min(ys_with_pixels)+1)
        baselines.append(max(y for y in range(h//2,h) if any(im.getpixel((f*w+x,row*h+y))[3]>127 for f in range(cols) for x in range(int(w*.2),int(w*.85)))))
    fps={'Idle':5,'Walk':8,'Attack':4/.38,'Hurt':10,'Death':8,'Anticipation':3/.7,'Charge':12,'WallImpact':10,'Vulnerable':5,'Recovery':3/.45}[sheet['state']]
    if enemy=='Cyclops' and sheet['state']=='Attack':fps=4/.65
    entries.append(dict(path=path,action=sheet['state'],rowDirections=sheet['directions'],cols=cols,rows=rows,ppu=statistics.median(heights),pivotY=1-(max(baselines)+1)/h,fps=fps))
    dest=project/path;dest.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(root/path,dest)
    meta=Path(str(root/path)+'.meta')
    if meta.exists():shutil.copy2(meta,str(dest)+'.meta')
layout=dict(enemyName=enemy,outputFolder='Assets/Art/Enemies/'+folder+'/Animation',sheets=entries)
for dest in [project/'layout.json',review/'import-layout.json']:dest.write_text(json.dumps(layout,indent=2),encoding='utf-8')
for d in ['Assets/Editor','Packages','ProjectSettings']:(project/d).mkdir(parents=True,exist_ok=True)
shutil.copy2(root/'Tools/BuildGoblinSwordClips.cs',project/'Assets/Editor/BuildGoblinSwordClips.cs')
shutil.copy2(root/'ProjectSettings/ProjectVersion.txt',project/'ProjectSettings/ProjectVersion.txt')
dependencies={'com.unity.modules.'+m:'1.0.0' for m in ['animation','physics','physics2d','audio','imgui','ui','jsonserialize','particlesystem']}
dependencies['com.unity.2d.sprite']='1.0.0'
(project/'Packages/manifest.json').write_text(json.dumps(dict(dependencies=dependencies)))
print(enemy,': prepared',len(entries),'existing sheets, no regenerated pixels.')
