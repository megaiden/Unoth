"""Read-only sprite contact sheets for selecting existing authored frames."""
from pathlib import Path
from PIL import Image, ImageDraw
import re,json
r=Path(__file__).resolve().parents[1]
p=r/'Assets/Addressables/CharacterAssets/NaikaElf/NaikaBow.png'
im=Image.open(p).convert('RGBA');meta=p.with_suffix('.png.meta').read_text()
frames=[]
for b in meta.split('    - serializedVersion: 2\n')[1:]:
 m=re.search(r'name: NaikaBow_(\d+).*?x: (\d+)\s+y: (\d+)\s+width: (\d+)\s+height: (\d+).*?internalID: (-?\d+)',b,re.S)
 if m: frames.append(list(map(int,m.groups())))
out=r/'Tools/CombatReview';out.mkdir(exist_ok=True)
(out/'NaikaBowFrames.json').write_text(json.dumps(frames))
for start,end in [(0,95),(120,178),(346,388)]:
 selected=[f for f in frames if start<=f[0]<end]
 sheet=Image.new('RGB',(110*10,150*((len(selected)+9)//10)),(42,46,53));d=ImageDraw.Draw(sheet)
 for i,(n,x,y,w,h,ident) in enumerate(selected):
  tile=im.crop((x,im.height-y-h,x+w,im.height-y)).resize((w*2,h*2),Image.Resampling.NEAREST)
  ox=(i%10)*110;oy=(i//10)*150
  sheet.paste(tile,(ox+(110-w*2)//2,oy+18),tile);d.text((ox+4,oy+2),str(n),fill='white')
 sheet.save(out/f'BowAudit-{start}.png')
print('Frames:',len(frames),'PPU:',re.search(r'spritePixelsToUnits: (.*)',meta)[1])
