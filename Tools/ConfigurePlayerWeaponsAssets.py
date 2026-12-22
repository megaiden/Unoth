"""Targeted Naika weapon wiring; preserves unrelated prefab content and GUIDs."""
from pathlib import Path
import re
root=Path(__file__).resolve().parents[1]
prefab=root/'Assets/Scenes/Multiplayer/Resources/Characters/Resources/Naika.prefab'
text=prefab.read_text()
def blocks(text):return {m[1]:m[0] for m in re.findall(r'(--- !u!\d+ &(-?\d+)[^\n]*\n.*?)(?=--- !u!|\Z)',text,re.S)}
parts=blocks(text)
sword=next(b for b in parts.values() if 'm_Script: {fileID: 11500000, guid: 60543c290affeff4b9c064c0fa343c75' in b)
if 'worldSpaceProfiles:' not in sword:
 text=text.replace(sword,sword+'  worldSpaceProfiles: 1\n  maximumElevationDifference: 0.6\n  activeDamageDuration: 0.083333\n')
for name,center,size in [('Down','0, y: 0, z: -1.25','1.1, y: 1.1, z: 2.5'),('Up','0, y: 0, z: 1.25','1.1, y: 1.1, z: 2.5'),('Left','-1.25, y: 0, z: 0','2.5, y: 1.1, z: 1.1'),('Right','1.25, y: 0, z: 0','2.5, y: 1.1, z: 1.1')]:
 id=re.search(r'hitbox'+name+r': \{fileID: (\d+)\}',sword)[1]
 old=parts[id]
 new=re.sub(r'  m_Size: .*','  m_Size: {x: '+size+'}',old)
 new=re.sub(r'  m_Center: .*','  m_Center: {x: '+center+'}',new)
 text=text.replace(old,new)
prefab.write_text(text)
print('Naika: four level, world-unit melee profiles, forward edge 2.5, width 1.1, height 1.1.')
controller=root/'Assets/Addressables/CharacterAssets/NaikaElf/Animation/NaikaAnimController.controller'
text=controller.read_text();parts=blocks(text)
attacks={id for id,b in parts.items() if re.search(r'm_Name: Attack(?:Down|Up|Left|Right)Sword\n',b)}
for block in parts.values():
 if block.startswith('--- !u!1101 ') and any('m_DstState: {fileID: '+id+'}' in block for id in attacks):
  updated=re.sub(r'm_TransitionDuration: .*','m_TransitionDuration: 0',block)
  updated=updated.replace('m_CanTransitionToSelf: 1','m_CanTransitionToSelf: 0')
  text=text.replace(block,updated)
controller.write_text(text)
print('Sword entry transitions are immediate; original contact/recovery sprite keys and events unchanged.')
