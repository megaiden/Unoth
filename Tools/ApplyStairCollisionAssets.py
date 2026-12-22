"""Prepare authored collision proxies without reserializing Orgate."""
from pathlib import Path
import re, shutil, uuid
root=Path(__file__).resolve().parents[1]
def guid(path): return re.search(r'^guid: (\w+)',path.read_text(encoding='utf-8'),re.M)[1]
def meta(path,folder=False):
    m=Path(str(path)+'.meta')
    if not m.exists(): m.write_text('fileFormatVersion: 2\nguid: '+uuid.uuid4().hex+'\n'+('folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n' if folder else 'MonoImporter:\n  externalObjects: {}\n  serializedVersion: 2\n  defaultReferences: []\n  executionOrder: 0\n  icon: {instanceID: 0}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n'),encoding='utf-8')
target=root/'Assets/Collision/OrgateStairs'
target.mkdir(parents=True,exist_ok=True)
for f in (root/'Temp/CombatExpansion/Project/Assets/Collision/OrgateStairs').iterdir():
    if not (target/f.name).exists(): shutil.copy2(f,target/f.name)
meta(target.parent,True);meta(target,True)
script=root/'Assets/Scripts/DemoGameplay/World/StairWalkSurface.cs';meta(script)
scriptguid=guid(Path(str(script)+'.meta'))
materialguid=guid(target/'StairRampFriction.physicMaterial.meta')
scene=root/'Assets/Scenes/Multiplayer/Orgate.unity'
data=scene.read_bytes().decode('utf-8')
blocks=re.split(r'(?=^--- !u!)',data,flags=re.M)
objects={re.search(r'^--- !u!\d+ &(-?\d+)',b)[1]:i for i,b in enumerate(blocks) if b.startswith('--- !u!')}
extra=[];count=0
for i,b in enumerate(blocks):
    match=re.search(r'^  m_Name: stairs_(wallsAll|wallLeft|wallRight|noWalls) \(',b,re.M)
    if not match: continue
    objectid=re.search(r'&(-?\d+)',b)[1]
    components=re.findall(r'component: \{fileID: (-?\d+)\}',b)
    colliders=[objects[c] for c in components if blocks[objects[c]].startswith('--- !u!64 ')]
    assert len(colliders)==1,(match[0],colliders)
    ci=colliders[0]
    meshguid=guid(target/('StairRamp_'+match[1]+'.asset.meta'))
    blocks[ci]=re.sub(r'  m_Mesh: .*',f'  m_Mesh: {{fileID: 4300000, guid: {meshguid}, type: 2}}',blocks[ci])
    blocks[ci]=re.sub(r'  m_Material: .*',f'  m_Material: {{fileID: 13400000, guid: {materialguid}, type: 2}}',blocks[ci])
    if any(scriptguid in blocks[objects[c]] for c in components): continue
    new_id=str(880122260000000000+count)
    assert new_id not in objects
    blocks[i]=b.replace('  m_Layer:',f'  - component: {{fileID: {new_id}}}\n  m_Layer:',1)
    extra.append(f'''--- !u!114 &{new_id}
MonoBehaviour:
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {{fileID: 0}}
  m_PrefabInstance: {{fileID: 0}}
  m_PrefabAsset: {{fileID: 0}}
  m_GameObject: {{fileID: {objectid}}}
  m_Enabled: 1
  m_EditorHideFlags: 0
  m_Script: {{fileID: 11500000, guid: {scriptguid}, type: 3}}
  m_Name: 
  m_EditorClassIdentifier: 
''')
    count+=1
(root/'Temp/StairCollisionPrepared.unity').write_bytes((''.join(blocks)+''.join(extra)).encode('utf-8'))
print('Stair surface components added:',count)
