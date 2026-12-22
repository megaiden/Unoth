"""Target only independent active elevator identities and EastPit endpoint collisions."""
from pathlib import Path
import re, json
root=Path(__file__).resolve().parents[1]
scene=root/'Assets/Scenes/Multiplayer/Orgate.unity'
raw=scene.read_bytes(); text=raw.decode('utf-8')
blocks=re.split(r'(?=^--- !u!)',text,flags=re.M)
indices={re.search(r'&(-?\d+)',b)[1]:i for i,b in enumerate(blocks) if b.startswith('--- !u!')}
def block(fid):return blocks[indices[str(fid)]]
def ref(b,field):return re.search(r'^  '+field+r': \{fileID: (-?\d+)\}',b,re.M)[1]
mapping={'wall_box (12)':'WestPit01','wall_box (15)':'SouthPitLever01',
         'wall_box (13)':'CentralPit01','wall_box (16)':'NorthPit01',
         'wall_box (17)':'NorthBridge01','wall_box (18)':'EastPit01'}
changes=[]
for i,b in enumerate(blocks):
    if '045df6239c0ea4f439b223c33338d8e9' not in b:continue
    if '  m_Enabled: 1\n' not in b:continue # Disabled Bridge copies are static geometry.
    go=block(ref(b,'m_GameObject'));name=re.search(r'^  m_Name: (.*)$',go,re.M)[1]
    old=re.search(r'^  elevatorId: (.*)$',b,re.M)[1];new=mapping[name]
    blocks[i]=re.sub(r'^  elevatorId: .*$', '  elevatorId: '+new,b,flags=re.M)
    changes.append({'object':name,'component':re.search(r'&(-?\d+)',b)[1],'oldId':old,'id':new})
    if name!='wall_box (18)':continue
    for field in ('topPoint','bottomPoint'):
        point=block(ref(b,field));point_go=block(ref(point,'m_GameObject'))
        for component in re.findall(r'component: \{fileID: (-?\d+)\}',point_go):
            c=block(component)
            if not re.match(r'--- !u!(64|65|135|136) ',c):continue
            blocks[indices[component]]=c.replace('  m_Enabled: 1','  m_Enabled: 0')
            changes.append({'endpoint':field,'collider':component,'enabled':False})
assert len([c for c in changes if 'object' in c])==6,changes
output=root/'Tools/ElevatorReview';output.mkdir(parents=True,exist_ok=True)
backup=output/'Orgate-configuration-before.txt'
if not backup.exists(): backup.write_text('\n'.join(b for b in re.split(r'(?=^--- !u!)',text,flags=re.M) if '045df6239c0ea4f439b223c33338d8e9' in b),encoding='utf-8')
assert scene.read_bytes()==raw,'Scene changed during preparation'
scene.write_bytes(''.join(blocks).encode('utf-8'))
(output/'Scene-changes.json').write_text(json.dumps(changes,indent=2),encoding='utf-8')
print(json.dumps(changes,indent=2))
