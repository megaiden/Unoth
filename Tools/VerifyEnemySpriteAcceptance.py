"""Read-only final provenance/reference/crop checks; does not modify assets."""
from pathlib import Path
from PIL import Image
import numpy as np,hashlib,json,re,subprocess
root=Path(__file__).resolve().parents[1]
baseline=json.loads((root/'Tools/ArtReview/SpikesDemon/ContinuationBaseline.json').read_text())
failures=[];checks=[];modified=[]
def digest(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def check(ok,label):
    (checks if ok else failures).append(label)
folders=['Goblin_Sword','Goblin_Bow','Goblin_Staff','Cyclops']
for name in folders:
    prefix='Assets/Art/Enemies/'+name+'/'
    for path,old in baseline.items():
        if path.startswith(prefix) and not path.endswith('.png.meta'):
            check(digest(root/path)==old,'Preserved '+path)
    prefab='Assets/Scenes/Multiplayer/Resources/Characters/Resources/Prefabs/Enemies/'+name+'.prefab'
    check(digest(root/prefab)==baseline[prefab],'Preserved actual prefab '+name)
check(digest(root/'Assets/Art/Enemies/Placeholders/EnemyPlaceholderSheet.png').upper()=='98660E68662551D261210243BA8EA59A6895410AA0B2CCB7230128E70955AFBD','Original approved character design sheet unchanged')
for enemy in ['GoblinBow','GoblinStaff','Cyclops','SpikesDemon']:
    review=root/'Tools/ArtReview'/enemy;manifest=json.loads((review/'manifest.json').read_text())
    for entry in manifest['sequences']:
        check(digest(root/entry['file'])==digest(Path(entry['source'])),'PNG source bytes unchanged '+entry['file'])
    layout=json.loads((review/'import-layout.json').read_text())
    for sheet in layout['sheets']:
        if 'rects' not in sheet:continue
        alpha=np.array(Image.open(root/sheet['path']))[:,:,3]>127;h,w=alpha.shape
        cut=0
        for rect in sheet['rects']:
            x,y,rw,rh=[int(rect[k]) for k in ['x','y','width','height']]
            check(0<=x<x+rw<=w and 0<=y<y+rh<=h,'Valid source rectangle '+sheet['action']+' '+enemy)
            for xx in [x,x+rw]:
                if 0<xx<w:cut+=int((alpha[y:y+rh,xx-1]&alpha[y:y+rh,xx]).sum())
            for yy in [y,y+rh]:
                if 0<yy<h:cut+=int((alpha[yy-1,x:x+rw]&alpha[yy,x:x+rw]).sum())
        check(cut==0,'No opaque character pixels cut by import rectangles '+enemy+' '+sheet['action'])
    catalog=json.loads((review/'clip-catalog.json').read_text())['entries']
    check(len(catalog)==(21 if enemy=='SpikesDemon' else 15),'Clip catalog count '+enemy)
    for clip in catalog:
        meta=(root/(clip['clipPath']+'.meta')).read_text()
        check('guid: '+clip['clipGuid'] in meta,'Clip GUID retained '+clip['clipPath'])
for path,old in baseline.items():
    p=root/path
    if p.is_file() and digest(p)!=old:modified.append(path)
new=[]
for path in subprocess.check_output(['git','ls-files','--cached','--others','--exclude-standard'],cwd=root,text=True).splitlines():
    if path.startswith(('Assets/Scripts/DemoGameplay/','Assets/Art/Enemies/','Assets/Scenes/Multiplayer/Resources/Characters/Resources/Prefabs/Enemies/','Tools/')) and path not in baseline and (root/path).is_file():new.append(path)
report=dict(passed=len(checks),failures=failures,checks=checks,modifiedSinceContinuation=modified,newDeliverables=new)
destination=root/'Tools/ArtReview/FinalAcceptance';destination.mkdir(exist_ok=True)
(destination/'IntegrityChecks.json').write_text(json.dumps(report,indent=2))
print(len(checks),'integrity checks passed;',len(failures),'failed')
for failure in failures:print('FAILED',failure)
if failures:raise SystemExit(1)
