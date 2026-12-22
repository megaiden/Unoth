"""Export verified Unity import results, preserving the existing prefab identity."""
import json, re, shutil, uuid
from pathlib import Path
root=Path(__file__).resolve().parents[1]
project=root/'Temp/GoblinSword/Project'
catalog=json.loads((project/'catalog.json').read_text())['entries']
layout=json.loads((project/'layout.json').read_text())['sheets']
assert len(catalog)==15
for sheet in layout:
    # Original PNG bytes stay untouched. Only Unity's slicing/import metadata is copied.
    shutil.copy2(project/(sheet['path']+'.meta'),root/(sheet['path']+'.meta'))
for entry in catalog:
    for suffix in ['', '.meta']:
        src=project/(entry['clipPath']+suffix);dest=root/(entry['clipPath']+suffix)
        dest.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(src,dest)
controller='Assets/Art/Enemies/Goblin_Sword/Animation/GoblinSword.controller'
for suffix in ['', '.meta']:shutil.copy2(project/(controller+suffix),root/(controller+suffix))
controller_guid=re.search(r'^guid: (\w+)',(root/(controller+'.meta')).read_text(),re.M)[1]
for folder in [root/'Assets/Art/Enemies/Goblin_Sword',root/'Assets/Art/Enemies/Goblin_Sword/ArtReview',root/'Assets/Art/Enemies/Goblin_Sword/Sheets',root/'Assets/Art/Enemies/Goblin_Sword/Animation']:
    meta=Path(str(folder)+'.meta')
    if not meta.exists():meta.write_text('fileFormatVersion: 2\nguid: '+uuid.uuid4().hex+'\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n  userData:\n  assetBundleName:\n  assetBundleVariant:\n')
prefab=root/'Assets/Scenes/Multiplayer/Resources/Characters/Resources/Prefabs/Enemies/Goblin_Sword.prefab'
text=prefab.read_text();backup=project.parent/'Goblin_Sword.before.prefab'
if not backup.exists():backup.write_text(text)
start=text.index('--- !u!114 &8990000000000000000')
block=text[start:]
block=block[:block.index('  visualRoot:')] if '  visualRoot:' in block else block[:block.index('  spriteRenderer:')]
block=block.replace('c13b8f45eab44e6b9b2b4b8a1a6d0f21','714afb350913472a9b85261dccf87dad')
block+='  spriteRenderer: {fileID: 7858393564057159111}\n  animator: {fileID: 8990000000000000001}\n  sequences:\n'
actions={'Idle':0,'Walk':1,'Attack':3,'Hurt':4,'Death':5};directions={'Down':0,'Left':1,'Up':3}
for e in catalog:
    block+=f"  - action: {actions[e['action']]}\n    facing: {directions[e['direction']]}\n    clip: {{fileID: 7400000, guid: {e['clipGuid']}, type: 2}}\n"
block+='  runSpeedThreshold: 1.3\n  runPlaybackSpeed: 1.5\n'
text=text[:start]+block
if '  - component: {fileID: 8990000000000000001}' not in text:
    text=text.replace('  - component: {fileID: 8990000000000000000}','  - component: {fileID: 8990000000000000000}\n  - component: {fileID: 8990000000000000001}')
text+='''--- !u!95 &8990000000000000001
Animator:
  serializedVersion: 5
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {fileID: 0}
  m_PrefabInstance: {fileID: 0}
  m_PrefabAsset: {fileID: 0}
  m_GameObject: {fileID: 3400303443810773440}
  m_Enabled: 1
  m_Avatar: {fileID: 0}
  m_Controller: {fileID: 9100000, guid: CONTROLLER_GUID, type: 2}
  m_CullingMode: 0
  m_UpdateMode: 0
  m_ApplyRootMotion: 0
  m_LinearVelocityBlending: 0
  m_StabilizeFeet: 0
  m_WarningMessage:
  m_HasTransformHierarchy: 1
  m_AllowConstantClipSamplingOptimization: 1
  m_KeepAnimatorControllerStateOnDisable: 0
'''.replace('CONTROLLER_GUID',controller_guid)
text=text.replace('  enemyRigidbody: {fileID: 0}','  enemyRigidbody: {fileID: 8200000000000000002}')
text=text.replace('  networkHealth: {fileID: 0}','  networkHealth: {fileID: 8200000000000000005}')
if '  frameAnimator:' not in text:text=text.replace('  spriteAnimator: {fileID: 0}','  spriteAnimator: {fileID: 0}\n  frameAnimator: {fileID: 8990000000000000000}')
text=text.replace('  attackRecovery: 0.62','  attackRecovery: 0.64').replace('  hurtPause: 0.22','  hurtPause: 0.3')
text=text.replace('  m_LocalPosition: {x: 0, y: 0.35, z: 0}','  m_LocalPosition: {x: 0, y: 0.02, z: 0}')
idle=next(e for e in catalog if e['action']=='Idle' and e['direction']=='Down')
text=re.sub(r'  m_Sprite: \{[^\n]+\}',f"  m_Sprite: {{fileID: {idle['spriteId']}, guid: {idle['spriteGuid']}, type: 3}}",text)
text=re.sub(r'[ \t]+$', '',text,flags=re.M)
prefab.write_text(text)
shutil.copy2(project/'catalog.json',root/'Tools/ArtReview/GoblinSword/clip-catalog.json')
print('Integrated 15 real Unity clips and assigned Goblin_Sword, same prefab GUID.')
