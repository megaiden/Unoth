"""Measure approved sprite art without modifying pixels; prepare isolated Unity import."""
import json, shutil, hashlib
from pathlib import Path
from PIL import Image

root = Path(__file__).resolve().parents[1]
project = root / 'Temp/GoblinSword/Project'
art = root / 'Assets/Art/Enemies/Goblin_Sword'
actions = ['Idle', 'Walk', 'Attack', 'Hurt', 'Death']
entries = []
for direction in ['Down', 'Left', 'Up']:
    for action in actions:
        source = art / ('ArtReview/GoblinSword_'+action+'_Down_v01.png' if direction == 'Down'
                        else 'Sheets/GoblinSword_'+action+'_'+direction+'.png')
        im = Image.open(source)
        cols, rows = (2,2) if action == 'Idle' else (3,1) if action == 'Hurt' else (3,2)
        assert im.mode == 'RGBA' and im.width % cols == 0 and im.height % rows == 0, source
        w, h = im.width//cols, im.height//rows
        reference_frame = cols*rows-1 if action in ['Attack','Hurt'] else 0
        rx, ry = reference_frame % cols * w, reference_frame // cols * h
        # Core-column silhouette excludes the low sword tip and raised blade.
        points = [(x,y) for y in range(h) for x in range(int(w*.38), int(w*.67))
                  if im.getpixel((rx+x,ry+y))[3] > 127]
        top, bottom = min(y for x,y in points), max(y for x,y in points)
        ppu = float(bottom-top+1)  # one world unit of body height at authored scale
        # Common ground origin across frames; preserve airborne run poses and collapse.
        baseline = max(y for i in range(cols*rows) for y in range(int(h*.5),h)
                       for x in range(int(w*.27),int(w*.85))
                       if im.getpixel(((i%cols)*w+x,(i//cols)*h+y))[3]>127)
        path = source.relative_to(root).as_posix()
        dest = project / path
        dest.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(source, dest)
        meta = Path(str(source)+'.meta')
        if meta.exists(): shutil.copy2(meta, str(dest)+'.meta')
        entries.append(dict(path=path, action=action, direction=direction, cols=cols, rows=rows,
                            ppu=ppu, pivotY=1-(baseline+1)/h,
                            fps={'Idle':5,'Walk':8,'Run':12,'Attack':9.375,'Hurt':10,'Death':8}[action]))
(project/'layout.json').write_text(json.dumps({'sheets':entries},indent=2))
(root/'Tools/ArtReview/GoblinSword/import-layout.json').write_text(json.dumps({'sheets':entries},indent=2))
print('Prepared',len(entries),'sheets; unchanged pixels, measured scale and ground pivots.')
