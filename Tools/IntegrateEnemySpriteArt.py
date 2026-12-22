"""Assign imported directional art to an existing enemy prefab, preserving its GUID."""
from pathlib import Path
import sys,json,re,shutil,uuid
root=Path(__file__).resolve().parents[1];enemy=sys.argv[1]
folder={'GoblinBow':'Goblin_Bow','GoblinStaff':'Goblin_Staff','Cyclops':'Cyclops','SpikesDemon':'BattleShip_SpikesDemon'}[enemy]
project=root/'Temp'/enemy/'Project';review=root/'Tools/ArtReview'/enemy
catalog=json.loads((project/'catalog.json').read_text())['entries'];layout=json.loads((project/'layout.json').read_text())
for s in layout['sheets']:shutil.copy2(project/(s['path']+'.meta'),root/(s['path']+'.meta'))
for e in catalog:
    for suffix in ['','.meta']:
        dest=root/(e['clipPath']+suffix);dest.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(project/(e['clipPath']+suffix),dest)
controller=layout['outputFolder']+'/'+enemy+'.controller'
for suffix in ['','.meta']:shutil.copy2(project/(controller+suffix),root/(controller+suffix))
guid=re.search(r'^guid: (\w+)',(root/(controller+'.meta')).read_text(),re.M)[1]
for directory in [root/'Assets/Art/Enemies'/folder,root/'Assets/Art/Enemies'/folder/'Sheets',root/'Assets/Art/Enemies'/folder/'Animation']:
    meta=Path(str(directory)+'.meta')
    if not meta.exists():meta.write_text('fileFormatVersion: 2\nguid: '+uuid.uuid4().hex+'\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n  userData:\n  assetBundleName:\n  assetBundleVariant:\n')
prefab=root/'Assets/Scenes/Multiplayer/Resources/Characters/Resources/Prefabs/Enemies'/(folder+'.prefab')
text=prefab.read_text();backup=project.parent/(folder+'.before.prefab')
if not backup.exists():backup.write_text(text)
blocks=re.split(r'(?=--- !u!)',text)
sprite=next(b for b in blocks if b.startswith('--- !u!212 '));spriteid=re.search(r'&(-?\d+)',sprite)[1];visualid=re.search(r'm_GameObject: \{fileID: (\d+)\}',sprite)[1]
visualTransform=next(b for b in blocks if b.startswith('--- !u!4 ') and f'm_GameObject: {{fileID: {visualid}}}' in b)
transformid=re.search(r'&(\d+)',visualTransform)[1]
driver=next(b for b in blocks if 'c13b8f45eab44e6b9b2b4b8a1a6d0f21' in b or '714afb350913472a9b85261dccf87dad' in b)
driverid=re.search(r'&(\d+)',driver)[1]
prefix=driver[:driver.index('  visualRoot:')] if '  visualRoot:' in driver else driver[:driver.index('  spriteRenderer:')]
prefix=prefix.replace('c13b8f45eab44e6b9b2b4b8a1a6d0f21','714afb350913472a9b85261dccf87dad')
newdriver=prefix+f'  spriteRenderer: {{fileID: {spriteid}}}\n  animator: {{fileID: 8990000000000000001}}\n  sequences:\n'
actions={'Idle':0,'Walk':1,'Attack':3,'Hurt':4,'Death':5,'Anticipation':6,'Charge':7,'WallImpact':8,'Vulnerable':9,'Recovery':10};directions={'Down':0,'Left':1,'Up':3}
for e in catalog:newdriver+=f"  - action: {actions[e['action']]}\n    facing: {directions[e['direction']]}\n    clip: {{fileID: 7400000, guid: {e['clipGuid']}, type: 2}}\n"
newdriver+='  runSpeedThreshold: 1.3\n  runPlaybackSpeed: 1.5\n'
text=text.replace(driver,newdriver)
component=f'  - component: {{fileID: {transformid}}}'
if '  - component: {fileID: 8990000000000000001}' not in text:text=text.replace(component,component+'\n  - component: {fileID: 8990000000000000001}')
text=re.sub(r'--- !u!95 &8990000000000000001\n.*?(?=--- !u!|\Z)','',text,flags=re.S)
text+=f'''--- !u!95 &8990000000000000001
Animator:
  serializedVersion: 5
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {{fileID: 0}}
  m_PrefabInstance: {{fileID: 0}}
  m_PrefabAsset: {{fileID: 0}}
  m_GameObject: {{fileID: {visualid}}}
  m_Enabled: 1
  m_Avatar: {{fileID: 0}}
  m_Controller: {{fileID: 9100000, guid: {guid}, type: 2}}
  m_CullingMode: 0
  m_UpdateMode: 0
  m_ApplyRootMotion: 0
  m_LinearVelocityBlending: 0
  m_StabilizeFeet: 0
  m_WarningMessage:
  m_HasTransformHierarchy: 1
  m_AllowConstantClipSamplingOptimization: 1
  m_KeepAnimatorControllerStateOnDisable: 0
'''
idle=next(e for e in catalog if e['action']=='Idle' and e['direction']=='Down')
text=re.sub(r'  m_Sprite: \{[^\n]+\}',f"  m_Sprite: {{fileID: {idle['spriteId']}, guid: {idle['spriteGuid']}, type: 3}}",text,count=1)
text=text.replace('  enemyRigidbody: {fileID: 0}','  enemyRigidbody: {fileID: 8200000000000000002}').replace('  networkHealth: {fileID: 0}','  networkHealth: {fileID: 8200000000000000005}')
if '  frameAnimator:' not in text:text=text.replace('  spriteAnimator: {fileID: 0}',f'  spriteAnimator: {{fileID: 0}}\n  frameAnimator: {{fileID: {driverid}}}')
text=text.replace('  hurtPause: 0.22','  hurtPause: 0.3').replace('  m_LocalPosition: {x: 0, y: 0.35, z: 0}','  m_LocalPosition: {x: 0, y: 0.02, z: 0}')
if enemy=='GoblinBow':
    ranged=next(b for b in blocks if '3704fd947448d494c9d9c6b574262a40' in b);rangedid=re.search(r'&(\d+)',ranged)[1]
    text=text.replace('  rangedAttack: {fileID: 0}',f'  rangedAttack: {{fileID: {rangedid}}}')
    if '  bowVisual:' not in text:text=text.replace('  circleTarget: 1',f'  circleTarget: 1\n  bowWindup: 0.38\n  bowRecovery: 0.19\n  bowVisual: {{fileID: {transformid}}}\n  downBowSocket: {{x: 0.28, y: 0.45, z: 0}}\n  upBowSocket: {{x: -0.12, y: 0.9, z: 0}}\n  leftBowSocket: {{x: -0.38, y: 0.56, z: 0}}')
if enemy=='GoblinStaff' and '  castWindup:' not in text:
    text=text.replace('  healAmount: 1','  healAmount: 1\n  castWindup: 0.38\n  castRecovery: 0.19')
if enemy=='Cyclops':
    text=text.replace('  stunDuration: 1.1','  recovery: 0.325')
if enemy=='SpikesDemon':
    charge=next(b for b in blocks if '  maximumChargeTime:' in b);chargeid=re.search(r'&(\d+)',charge)[1]
    text=text.replace('  vulnerableDuration: 2.2','  vulnerableDuration: 2.75\n  impactDuration: 0.3\n  recoveryDuration: 0.45')
    observed='  - {fileID: 8200000000000000006}'
    if f'  - {{fileID: {chargeid}}}' not in text:text=text.replace(observed,observed+f'\n  - {{fileID: {chargeid}}}')
    text=text.replace('  m_CollisionDetection: 0','  m_CollisionDetection: 2').replace('  damageable: 1','  damageable: 0')
    text=text.replace('  wallLayers:\n    serializedVersion: 2\n    m_Bits: 18432','  wallLayers:\n    serializedVersion: 2\n    m_Bits: 18433')
    if '  impactSound:' not in text:text=text.replace('  contactDamage: 2','  contactDamage: 2\n  impactSound: {fileID: 8300000, guid: 2851634dc02f26f4293fe88ad13187a8, type: 3}\n  impactMixerGroup: {fileID: 8446176118346114079, guid: 43e5737af11bda8458cff2b7c698b953, type: 2}')
prefab.write_text(re.sub(r'[ \t]+$','',text,flags=re.M))
shutil.copy2(project/'catalog.json',review/'clip-catalog.json')
print(enemy,':',len(catalog),'clips assigned to existing prefab.')
