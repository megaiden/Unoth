"""Author Orgate navigation data from the actual Unity-exported floor bounds.
Room boundaries/connections are deliberate design annotations, not inferred topology.
Run UnityOrgateMapTests.Inspect first. Does not modify Orgate or any art.
"""
import csv, json, re, uuid
from pathlib import Path
root=Path(__file__).resolve().parents[1]
inspection=root/'Temp/CombatExpansion/Project'
def point(x,z): return dict(x=round(x,3),y=round(z,3))
def rect(a,b,c,d): return [point(a,b),point(c,b),point(c,d),point(a,d)]
# Bounds follow the inside faces of Orgate's enclosing walls, in world XZ.
regions=[('entry','Hall of supplies',(-22,1,-6,13)),('torches','Hall of four flames',(2,1,18,13)),
 ('northwest','Western cistern',(2,21,18,33)),('traps','Spike gallery',(26,21,42,33)),
 ('northpit','Northern crossing',(50,21,66,33)),('northeast','Upper treasury',(74,21,90,33)),
 ('center','Divided chamber',(26,1,42,13)),('eastcourt','Eastern court',(50,-1,66,13)),
 ('southwest','Sunken chamber',(2,-19,18,-7)),('southhall','Southern gallery',(26,-19,58,-7)),
 ('switches','Switch terrace',(60,-19,66,1)),('eastchasm','Eastern chasm',(74,-19,90,17)),
 ('secret_south','Hidden treasury',(2,-39,18,-27))]
# The scene's tile origin differs from whole units by these measured offsets.
dx,dz=.11555,-.15070
rooms=[]
for key,name,(a,b,c,d) in regions:
 rooms.append(dict(id=key,name=name,secret=key.startswith('secret'),minimumY=-1,maximumY=7,
                   outline=rect(a+dx,b+dz,c+dx,d+dz),floors=[],stairs=[]))
rows=list(csv.DictReader((inspection/'OrgateMapFloors.csv').open()))
for row in rows:
 x,z,y,w,h=[float(row[k]) for k in ('x','z','y','width','depth')]
 if y < -1.5 or 'floorHole' in row['name']: continue
 for room,(_,_,(a,b,c,d)) in zip(rooms,regions):
  left,bottom,right,top=max(x-w/2,a+dx),max(z-h/2,b+dz),min(x+w/2,c+dx),min(z+h/2,d+dz)
  if right-left>.02 and top-bottom>.02:
   room['floors'].append(dict(points=rect(left,bottom,right,top),raised=y>1))
   if 'stairs' in row['name']:room['stairs'].append(point(x,z))
# Spike plates are walkable floor geometry, not decorative missing tiles.
rooms[3]['floors'].append(dict(points=rect(30+dx,21+dz,34+dx,33+dz),raised=False))
platforms=inspection/'OrgateMapPlatforms.txt'
if platforms.exists():
 for line in platforms.read_text().splitlines():
  if not line.startswith('wall_box'):continue
  values=[float(v) for v in re.findall(r'-?\d+\.\d+',line)]
  if len(values)!=6:continue
  x,y,z,w,height,h=values
  if y+height/2>3.1:continue
  for room,(_,_,(a,b,c,d)) in zip(rooms,regions):
   if a+dx<x<c+dx and b+dz<z<d+dz:
    room['floors'].append(dict(points=rect(x-w/2,z-h/2,x+w/2,z+h/2),raised=True))
connections=[]
def link(a,b,points,width=3.4,stairs=False):
 connections.append(dict(from_=a,to=b,points=[point(x+dx,z+dz) for x,z in points],width=width,stairs=stairs))
link('entry','torches',[(-6,7),(2,7)])
link('torches','center',[(18,7),(26,7)])
link('torches','southwest',[(10,1),(10,-7)])
link('center','southhall',[(34,1),(34,-7)])
link('center','eastcourt',[(42,5),(50,5)])
link('southwest','southhall',[(18,-13),(26,-13)])
link('northwest','traps',[(18,27),(26,27)])
link('traps','northpit',[(42,29),(50,29)])
link('northpit','northeast',[(66,27),(74,27)])
link('northpit','eastcourt',[(54,21),(54,13)])
link('northeast','eastchasm',[(82,21),(82,17)])
link('eastcourt','switches',[(58,-.1),(61,-.1)],1.8,True)
link('southhall','switches',[(58,-13),(60,-13)],1.5)
link('southwest','secret_south',[(10,-19),(10,-27)],3.4)
for c in connections:c['from']=c.pop('from_')
# Merge touching, coplanar floor rectangles; the UI draws navigation surfaces, not tiles.
for room in rooms:
 boxes=[]
 for shape in room['floors']:
  p=shape['points'];box=(p[0]['x'],p[0]['y'],p[2]['x'],p[2]['y'],shape['raised'])
  if box not in boxes:boxes.append(box)
 changed=True
 while changed:
  changed=False
  for i,a in enumerate(boxes):
   for j in range(i+1,len(boxes)):
    b=boxes[j]
    if a[4]!=b[4]:continue
    horizontal=a[1]==b[1] and a[3]==b[3] and (a[2]==b[0] or b[2]==a[0])
    vertical=a[0]==b[0] and a[2]==b[2] and (a[3]==b[1] or b[3]==a[1])
    if horizontal or vertical:
     boxes[i]=(min(a[0],b[0]),min(a[1],b[1]),max(a[2],b[2]),max(a[3],b[3]),a[4]);boxes.pop(j);changed=True;break
   if changed:break
 room['floors']=[dict(points=rect(*box[:4]),raised=box[4]) for box in boxes]
destination=root/'Assets/Resources/Maps/OrgateMap.json'
destination.parent.mkdir(parents=True,exist_ok=True)
destination.write_text(json.dumps(dict(id='Orgate',title='Orgate · Dungeon map',rooms=rooms,connections=connections),indent=2),encoding='utf-8')
def meta(path,kind):
 m=Path(str(path)+'.meta')
 if not m.exists():
  guid=uuid.uuid4().hex
  m.write_text('fileFormatVersion: 2\nguid: '+guid+'\n'+kind+'\n',encoding='utf-8')
 return re.search(r'guid: (\w+)',m.read_text()).group(1)
guid=meta(destination,'TextScriptImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: ')
meta(destination.parent,'folderAsset: yes\nDefaultImporter:\n  externalObjects: {}')
for path in [*root.glob('Assets/Scripts/DemoGameplay/Radar/DungeonMap*.cs'),root/'Assets/Scripts/DemoGameplay/Player/PlayerMapDisplay.Dungeon.cs',root/'Assets/Scripts/DemoGameplay/Tools/ToolPickup.Map.cs']:
 meta(path,'MonoImporter:\n  externalObjects: {}\n  serializedVersion: 2\n  defaultReferences: []\n  executionOrder: 0\n  icon: {instanceID: 0}')
prefab=root/'Assets/Scenes/Multiplayer/Resources/Characters/Resources/Naika.prefab'
s=prefab.read_text()
if '  dungeonMapAsset:' not in s:s=s.replace('  mapRoot: {fileID: 2197730501930227910}','  dungeonMapAsset: {fileID: 4900000, guid: '+guid+', type: 3}\n  mapRoot: {fileID: 2197730501930227910}')
prefab.write_text(s)
print('Authored',len(rooms),'rooms,',len(connections),'connections; assigned existing Naika map component.')
