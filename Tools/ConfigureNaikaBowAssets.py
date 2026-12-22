"""Integrate inspected existing NaikaBow art. Keep PNG, sprite IDs and prior systems."""
from pathlib import Path
import re,json,uuid,shutil
r=Path(__file__).resolve().parents[1]
def guid(name):return uuid.uuid5(uuid.NAMESPACE_URL,'unoth/naika-bow/'+name).hex
def meta(p,kind='PrefabImporter'):
 m=Path(str(p)+'.meta')
 if not m.exists():m.write_text('fileFormatVersion: 2\nguid: '+guid(p.name)+'\n'+kind+':\n  externalObjects: {}\n  userData:\n  assetBundleName:\n  assetBundleVariant:\n')
def blocks(t):return {m[1]:m[0] for m in re.findall(r'(--- !u!\d+ &(-?\d+)[^\n]*\n.*?)(?=--- !u!|\Z)',t,re.S)}
art=r/'Assets/Addressables/CharacterAssets/NaikaElf'
p=art/'NaikaBow.png.meta';t=p.read_text();texture=re.search(r'^guid: (\w+)',t,re.M)[1]
frames={f[0]:f for f in json.loads((r/'Tools/CombatReview/NaikaBowFrames.json').read_text())}
seq={'Down':(146,370),'Up':(120,352),'Left':(133,361),'Right':(159,379)}
clips={}
template=(art/'Animation/NaikaReachDown.anim').read_text()
for direction,(attack,locomotion) in seq.items():
 actions={'Idle':[locomotion],'Walk':list(range(locomotion+1,locomotion+9)), 'Draw':list(range(attack,attack+7)), 'Hold':[attack+6], 'Release':[attack+7,attack+8], 'Recovery':list(range(attack+9,attack+(12 if direction=='Left' else 13)))}
 for action,indices in actions.items():
  name='NaikaBow'+action+direction; fps=20 if action in ('Draw','Release','Recovery') else 12
  c=template.replace('m_Name: NaikaReachDown','m_Name: '+name)
  keys=''.join('    - time: '+str(i/fps)+'\n      value: {fileID: '+str(frames[n][-1])+', guid: '+texture+', type: 3}\n' for i,n in enumerate(indices))
  c=re.sub(r'(?<=  - curve:\n).*?(?=    attribute:)',lambda _:keys,c,flags=re.S)
  maps=''.join('    - {fileID: '+str(frames[n][-1])+', guid: '+texture+', type: 3}\n' for n in indices)
  c=re.sub(r'(?<=    pptrCurveMapping:\n).*?(?=  m_AnimationClipSettings:)',lambda _:maps,c,flags=re.S)
  c=re.sub(r'm_SampleRate: .*','m_SampleRate: '+str(fps),c)
  c=re.sub(r'm_StopTime: .*','m_StopTime: '+str(len(indices)/fps),c)
  c=c.replace('m_LoopTime: 1','m_LoopTime: '+('1' if action in ('Idle','Walk','Hold') else '0'))
  dest=art/('Animation/'+name+'.anim');dest.write_text(c);meta(dest,'NativeFormatImporter');clips[action,direction]=guid(dest.name)
 # Fixed character origin, not the bounding box of the bow. Existing sprite IDs retained.
 for n in range(attack,attack+(12 if direction=='Left' else 13)):
  f=frames[n];x,y,w,h=f[1:5];anchorX=32+(n-attack)*64;anchorY={'Up':2880,'Left':2816,'Down':2752,'Right':2688}[direction]+27
  pattern=r'(      name: NaikaBow_'+str(n)+r'\n.*?)(?=    - serializedVersion:|    outline:)'
  def pivot(m):return re.sub(r'      alignment: \d+\n      pivot: .*',f'      alignment: 9\n      pivot: {{x: {(anchorX-x)/w:.8f}, y: {(anchorY-y)/h:.8f}}}',m[0])
  t=re.sub(pattern,pivot,t,flags=re.S)
 for n in range(locomotion,locomotion+9):
  f=frames[n];x,y,w,h=f[1:5];anchorX=64+(n-locomotion)*128;anchorY={'Up':416,'Left':288,'Down':160,'Right':32}[direction]+27
  t=re.sub(r'(      name: NaikaBow_'+str(n)+r'\n.*?)(?=    - serializedVersion:|    outline:)',pivot,t,flags=re.S)
# Keep source pixels sharp at their authored resolution.
t=t.replace('maxTextureSize: 2048','maxTextureSize: 4096').replace('filterMode: 1','filterMode: 0')
p.write_text(t)
for name in ('PlayerBowCombat','PlayerArrowProjectile'):
 p=r/('Assets/Scripts/DemoGameplay/Combat/'+name+'.cs');meta(p,'MonoImporter')
icon=r/'Assets/Resources/Inventory/Icons/Bow.png'
if not icon.exists():shutil.copy2(Path.home()/'.codex/generated_images/01a00280-363d-7360-b466-7ff81d0c7c3e/exec-7aefb8a7-a002-40f8-a0dc-2bda45169f44.png',icon)
t=(r/'Assets/Resources/Inventory/Icons/Sword.png.meta').read_text();t=re.sub(r'^guid: .*','guid: '+guid('Bow.png'),t,flags=re.M);t=re.sub(r'spritePixelsToUnits: .*','spritePixelsToUnits: 1280',t);Path(str(icon)+'.meta').write_text(t)
root=r/'Assets/Scenes/Multiplayer/Resources/Characters/Resources'
t=(root/'Prefabs/DynamicItems/SwordPickup.prefab').read_text().replace('SwordPickup','BowPickup').replace('toolType: 5','toolType: 6').replace('7dfbdd2fe607db24ba981a114f04e653',guid('Bow.png'))
# Explicit visual child lets ToolPickup hide the art while preserving the network root.
parts=blocks(t);go=parts['7105000'];tr=parts['7105001'];sr=parts['7105002']
t=t.replace(go,go.replace('  - component: {fileID: 7105002}\n',''))
t=t.replace(tr,tr.replace('  m_Children: []','  m_Children:\n  - {fileID: 7105011}'))
t=t.replace(sr,sr.replace('m_GameObject: {fileID: 7105000}','m_GameObject: {fileID: 7105010}'))
child=go.replace('&7105000','&7105010').replace('m_Name: BowPickup','m_Name: Visual')
child=re.sub(r'  m_Component:\n.*?(?=  m_Layer:)', '  m_Component:\n  - component: {fileID: 7105011}\n  - component: {fileID: 7105002}\n',child,flags=re.S)
childTr=tr.replace('&7105001','&7105011').replace('m_GameObject: {fileID: 7105000}','m_GameObject: {fileID: 7105010}').replace('m_Father: {fileID: 0}','m_Father: {fileID: 7105001}')
childTr=re.sub(r'  m_LocalRotation: .*','  m_LocalRotation: {x: 0, y: 0, z: 0, w: 1}',childTr)
childTr=re.sub(r'  m_LocalPosition: .*','  m_LocalPosition: {x: 0, y: 0, z: 0}',childTr)
childTr=childTr.replace('m_LocalEulerAnglesHint: {x: 60, y: 0, z: 0}','m_LocalEulerAnglesHint: {x: 0, y: 0, z: 0}')
t=t.replace('worldVisualRoot: {fileID: 0}','worldVisualRoot: {fileID: 7105010}')+child+childTr
p=root/'Prefabs/DynamicItems/BowPickup.prefab';p.write_text(t);meta(p)
p=root/'Prefabs/Enemies/Projectiles/PlayerArrow.prefab';t=(p.parent/'ArrowProjectile.prefab').read_text().replace('m_Name: ArrowProjectile','m_Name: PlayerArrow')
b=next(b for b in blocks(t).values() if 'e2000000000000000000000000000001' in b)
renderer=next(i for i,b in blocks(t).items() if b.startswith('--- !u!212'))
new=b[:b.index('  speed:')].replace('e2000000000000000000000000000001',guid('PlayerArrowProjectile.cs'))+f'  arrowRenderer: {{fileID: {renderer}}}\n  radius: 0.055\n  lifetime: 4\n'
t=t.replace(b,new)
# Flight is reconstructed from immutable instantiation data; no competing transform stream.
t=re.sub(r'  ObservedComponents:\n(?:  - .*\n)+','  ObservedComponents: []\n',t);t=t.replace('Synchronization: 3','Synchronization: 0')
p.write_text(t);meta(p)
p=root/'Naika.prefab';t=p.read_text();parts=blocks(t);cid='8991000000000000010'
if cid not in parts:
 b=parts['1050239784658099781'];t=t.replace(b,b.replace('  m_Layer:',f'  - component: {{fileID: {cid}}}\n  m_Layer:',1))
 t=t.replace('  - {fileID: 990200001}\n','  - {fileID: 990200001}\n  - {fileID: '+cid+'}\n')
 b=parts['8991000000000000001'];header=b[:b.index('  ownerView:')] if '  ownerView:' in b else b[:b.index('  m_EditorClassIdentifier:')]+ '  m_EditorClassIdentifier: \n'
 header=re.sub(r'&\d+', '&'+cid,header,count=1);header=re.sub(r'm_Script: .*','m_Script: {fileID: 11500000, guid: '+guid('PlayerBowCombat.cs')+', type: 3}',header)
 t+=header
else:
 t=t.replace(parts[cid],parts[cid][:parts[cid].index('  inventory:')])
fields={'inventory':'6140675970225835232','movement':'1050239784658099788','input':'990100001','presentation':'990200001','health':'8991000000000000005','statuses':'8991000000000000004'}
# Resolve router by its actual script GUID, not guessed IDs.
inputGuid=re.search(r'guid: (\w+)',(r/'Assets/Scripts/DemoGameplay/Player/GameplayInputRouter.cs.meta').read_text())[1]
fields['input']=next(i for i,b in parts.items() if 'guid: '+inputGuid in b)
t+=''.join('  '+k+': {fileID: '+v+'}\n' for k,v in fields.items())
t+='  maximumCharge: 1.35\n  arrowSpeed: {x: 8, y: 18}\n  damageMultiplier: {x: 0.6, y: 1.6}\n  baseDamage: 2\n  recovery: 0.28\n  projectileResource: Prefabs/Enemies/Projectiles/PlayerArrow\n  bowSockets:\n  - {x: 0.08, y: 0.1, z: -0.5}\n  - {x: -0.08, y: 0.1, z: 0.5}\n  - {x: -0.5, y: 0.1, z: 0.06}\n  - {x: 0.5, y: 0.1, z: 0.06}\n'
for action in ('Idle','Walk','Draw','Hold','Release','Recovery'):
 t+='  '+('recover' if action=='Recovery' else action.lower())+':\n'+''.join('  - {fileID: 7400000, guid: '+clips[action,d]+', type: 2}\n' for d in ('Down','Up','Left','Right'))
p.write_text(t)
print('24 Bow clips, 87 existing sprite origins aligned; fragment145 excluded. Bow prefab, icon, projectile and Naika references assigned.')
