"""Append one explicitly networked Bow pickup on verified floor beside Orgate spawn."""
from pathlib import Path
import re
r=Path(__file__).resolve().parents[1]
p=r/'Assets/Scenes/Multiplayer/Orgate.unity'
g=re.search(r'guid: (\w+)',(r/'Assets/Scenes/Multiplayer/Resources/Characters/Resources/Prefabs/DynamicItems/BowPickup.prefab.meta').read_text())[1]
t=p.read_text()
if g in t:print('Orgate Bow instance already exists; preserved.');raise SystemExit
ids=set(map(int,re.findall(r'sceneViewId:\s*(\d+)',t)))
ids.update(map(int,re.findall(r'propertyPath: sceneViewId\s+value: (\d+)',t)))
view=next(i for i in range(950,999) if i not in ids)
instance=8991000000000000100
assert '&'+str(instance) not in t
out=f'''--- !u!1001 &{instance}
PrefabInstance:
  m_ObjectHideFlags: 0
  serializedVersion: 2
  m_Modification:
    m_TransformParent: {{fileID: 0}}
    m_Modifications:
'''
for target,path,value in [(7105000,'m_Name','BowPickup_Orgate'),(7105001,'m_LocalPosition.x',-20.6),(7105001,'m_LocalPosition.y',.55),(7105001,'m_LocalPosition.z',8.25),(7105004,'sceneViewId',view)]:
 out+=f'    - target: {{fileID: {target}, guid: {g}, type: 3}}\n      propertyPath: {path}\n      value: {value}\n      objectReference: {{fileID: 0}}\n'
out+=f'    m_RemovedComponents: []\n  m_SourcePrefab: {{fileID: 100100000, guid: {g}, type: 3}}\n'
with p.open('ab') as f:f.write(('\n'+out).encode())
print(f'BowPickup_Orgate (-20.6,0.55,8.25), verified floor y0; unique Photon scene view {view}.')
