"""Augment the existing 13 regions using Unity-exported, upward collider faces.
Run UnityOrgateMapTests.Inspect first. Does not modify the scene or room identities.
"""
import csv,json
from pathlib import Path
root=Path(__file__).resolve().parents[1]
path=root/'Assets/Resources/Maps/OrgateMap.json'
data=json.loads(path.read_text(encoding='utf-8'))
for room in data['rooms']:
    room['floors']=[s for s in room['floors'] if s.get('logicalFloor',1)==1]
    # Snap insignificant exporter precision differences; avoid black tile seams.
    for shape in room['floors']:
        for p in shape['points']:p['x']=round(p['x'],2);p['y']=round(p['y'],2)
faces=csv.DictReader((root/'Temp/CombatExpansion/Project/OrgateMapUpperFaces.csv').open())
seen=set()
for face in faces:
    points=[dict(x=round(float(face[f'x{i}']),2),y=round(float(face[f'z{i}']),2)) for i in range(1,4)]
    elevation=round(float(face['y']),2)
    key=(tuple(sorted((p['x'],p['y']) for p in points)),elevation)
    if key in seen:continue
    seen.add(key)
    x=sum(p['x'] for p in points)/3;z=sum(p['y'] for p in points)/3
    room=min(data['rooms'],key=lambda r:(sum(p['x'] for p in r['outline'])/len(r['outline'])-x)**2+(sum(p['y'] for p in r['outline'])/len(r['outline'])-z)**2)
    room['floors'].append(dict(points=points,raised=True,logicalFloor=2,elevation=elevation))
data['logicalFloors']=[1,2]
path.write_text(json.dumps(data,indent=2)+'\n',encoding='utf-8')
print('Preserved',len(data['rooms']),'rooms; authored',len(seen),'real upper support faces.')
