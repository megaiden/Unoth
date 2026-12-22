"""Targeted, idempotent serialized reference wiring. No scene/puzzle rewrite."""
from pathlib import Path
import re, shutil
root=Path(__file__).resolve().parents[1]
scripts={
 'Player/EnemyHealthBarUI':'b9198008dadb4ac7abbe8338f54a2ad5',
 'Player/FrozenPresentation':'b9198008dadb4ac7abbe8338f54a2ad6',
 'Dungeon/ChargeBreakableDoor':'b9198008dadb4ac7abbe8338f54a2ad7'}
for name,guid in scripts.items():
 p=root/('Assets/Scripts/DemoGameplay/'+name+'.cs.meta')
 if not p.exists(): p.write_text('fileFormatVersion: 2\nguid: '+guid+'\nMonoImporter:\n  externalObjects: {}\n  serializedVersion: 2\n  defaultReferences: []\n  executionOrder: 0\n  icon: {instanceID: 0}\n  userData:\n  assetBundleName:\n  assetBundleVariant:\n')
ice_guid='b9198008dadb4ac7abbe8338f54a2ae0'
dest=root/'Assets/Resources/EnemyProjectiles/IceProjectile.png'
if not dest.exists(): shutil.copy2(Path.home()/'.codex/generated_images/01a00280-363d-7360-b466-7ff81d0c7c3e/exec-c44cdb8d-3a90-4d18-8aad-b04f9f18d79d.png',dest)
meta=(root/'Assets/Resources/EnemyProjectiles/ArrowProjectile.png.meta').read_text()
meta=meta.replace('d2000000000000000000000000000002',ice_guid).replace('spritePixelsToUnits: 512','spritePixelsToUnits: 1024')
meta=meta.replace('5e97eb03825dee720800000000000000','b9198008dadb4ac7abbe8338f54a2ae9')
Path(str(dest)+'.meta').write_text(meta)
enemy_dir=root/'Assets/Scenes/Multiplayer/Resources/Characters/Resources/Prefabs/Enemies'
arrow=(enemy_dir/'Projectiles/ArrowProjectile.prefab').read_text()
ice=arrow.replace('m_Name: ArrowProjectile','m_Name: IceProjectile').replace('d2000000000000000000000000000002',ice_guid)
ice=ice.replace('  status: 0\n  statusDuration: 0','  status: 3\n  statusDuration: 2.8')
ice=ice.replace('m_LocalScale: {x: 0.42, y: 0.42, z: 0.42}','m_LocalScale: {x: 0.3, y: 0.3, z: 0.3}')
(enemy_dir/'Projectiles/IceProjectile.prefab').write_text(ice)
(enemy_dir/'Projectiles/IceProjectile.prefab.meta').write_text('fileFormatVersion: 2\nguid: b9198008dadb4ac7abbe8338f54a2ae1\nPrefabImporter:\n  externalObjects: {}\n  userData:\n  assetBundleName:\n  assetBundleVariant:\n')
def blocks(text):return {m[1]:m[0] for m in re.findall(r'(--- !u!\d+ &(-?\d+)[^\n]*\n.*?)(?=--- !u!|\Z)',text,re.S)}
def component(text,guid):return next(b for b in blocks(text).values() if 'guid: '+guid in b and 'm_Script:' in b)
def add_component(text,go_id,component_id,guid,fields):
 if '\n--- !u!114 &'+component_id+'\n' in text:return text
 block=blocks(text)[go_id]
 text=text.replace(block,block.replace('  m_Layer:', '  - component: {fileID: '+component_id+'}\n  m_Layer:',1))
 return text+f'''--- !u!114 &{component_id}
MonoBehaviour:
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {{fileID: 0}}
  m_PrefabInstance: {{fileID: 0}}
  m_PrefabAsset: {{fileID: 0}}
  m_GameObject: {{fileID: {go_id}}}
  m_Enabled: 1
  m_EditorHideFlags: 0
  m_Script: {{fileID: 11500000, guid: {guid}, type: 3}}
  m_Name:
  m_EditorClassIdentifier:
{fields}'''
naika=root/'Assets/Scenes/Multiplayer/Resources/Characters/Resources/Naika.prefab'
text=naika.read_text()
action_guid=re.search(r'guid: (\w+)',(root/'Assets/Scripts/DemoGameplay/Player/PlayerActionPresentation.cs.meta').read_text())[1]
action=component(text,action_guid)
go=re.search(r'm_GameObject: \{fileID: (\d+)\}',action)[1]
if 'guid: af3728b5bc034409930950994c3ca9cb' not in text:
 text=add_component(text,go,'8991000000000000005','af3728b5bc034409930950994c3ca9cb','  maxHealth: 5\n  currentHealth: 5\n  damageInvulnerability: 1.1\n')
if 'guid: 0a2024a1368dd924288a0d861871f4a0' not in text:
 text=add_component(text,go,'8991000000000000004','0a2024a1368dd924288a0d861871f4a0','  poisonTickInterval: 1\n  poisonDamage: 1\n')
parts=blocks(text)
view=next(k for k,b in parts.items() if 'm_GameObject: {fileID: '+go+'}' in b and 'guid: aa584fbee541324448dd18d8409c7a41' in b)
occlusion_guid=re.search(r'guid: (\w+)',(root/'Assets/Scripts/DemoGameplay/Player/LocalCameraOcclusion.cs.meta').read_text())[1]
occlusion=next(k for k,b in parts.items() if 'guid: '+occlusion_guid in b and 'm_Script:' in b)
text=add_component(text,go,'8991000000000000001',scripts['Player/EnemyHealthBarUI'],f'''  ownerView: {{fileID: {view}}}
  hudCanvas: {{fileID: 2776029244255921904}}
  occlusion: {{fileID: {occlusion}}}
  maximumDistance: 18
  headPadding: 9
''')
action_guid=re.search(r'guid: (\w+)',(root/'Assets/Scripts/DemoGameplay/Player/PlayerActionPresentation.cs.meta').read_text())[1]
action=component(text,action_guid)
refs=[re.search(r'  '+n+r': (\{fileID: \d+\})',action)[1] for n in ('sourceRenderer','actionRenderer','gripFeetRenderer','lampRenderer')]
text=add_component(text,go,'8991000000000000002',scripts['Player/FrozenPresentation'],'  characterSprites:\n'+''.join('  - '+r+'\n' for r in refs)+f'  iceCrystal: {{fileID: 21300000, guid: {ice_guid}, type: 3}}\n')
naika.write_text(text)
staff=enemy_dir/'Goblin_Staff.prefab'
text=staff.read_text()
guid=re.search(r'guid: (\w+)',(root/'Assets/Scripts/DemoGameplay/Enemies/GoblinStaffHealer.cs.meta').read_text())[1]
block=component(text,guid)
if 'iceResourceName:' not in block:
 visual=next(k for k,b in blocks(text).items() if b.startswith('--- !u!4 ') and 'm_Father: {fileID: 8200000000000000001}' in b and 'm_LocalRotation:' in b)
 extra=f'''  iceResourceName: Prefabs/Enemies/Projectiles/IceProjectile
  staffVisual: {{fileID: {visual}}}
  downStaffSocket: {{x: -0.32, y: 0.92, z: 0}}
  upStaffSocket: {{x: 0.32, y: 0.95, z: 0}}
  leftStaffSocket: {{x: -0.42, y: 0.85, z: 0}}
  iceRange: 5
  iceCooldown: 2.5
  iceDamage: 1
  frozenDuration: 2.8
'''
 text=text.replace(block,block+extra)
 staff.write_text(text)
wall=root/'Assets/Scenes/Multiplayer/Resources/Characters/Resources/Prefabs/DynamicItems/BreakableWall.prefab'
text=wall.read_text().replace('m_Name: BreakableWall','m_Name: ChargeBreakableDoor')
text=text.replace('m_LocalPosition: {x: 4, y: 0, z: 5.7500043}','m_LocalPosition: {x: 0, y: 0, z: 0}')
durability=component(text,'7375f74a1386454d81963d7d903f3bde')
durability_id=re.search(r'&([0-9]+)',durability)[1]
text=add_component(text,'2348698108344966470','8991000000000000003',scripts['Dungeon/ChargeBreakableDoor'],f'''  durabilitySource: {{fileID: {durability_id}}}
  blockingCollider: {{fileID: 2348698108344966468}}
  navigationBlocker: {{fileID: 0}}
''')
door=wall.with_name('ChargeBreakableDoor.prefab');door.write_text(text)
Path(str(door)+'.meta').write_text('fileFormatVersion: 2\nguid: b9198008dadb4ac7abbe8338f54a2ae2\nPrefabImporter:\n  externalObjects: {}\n  userData:\n  assetBundleName:\n  assetBundleVariant:\n')
print('Assigned existing HUD, player frost, staff socket/ice, and explicit breakable door prefab.')
