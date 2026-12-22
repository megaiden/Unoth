"""Only serialized Bow balance and pickup settings; no art/clip regeneration."""
from pathlib import Path
import re
r=Path(__file__).resolve().parents[1]
p=r/'Assets/Scenes/Multiplayer/Resources/Characters/Resources/Naika.prefab';t=p.read_text()
b=re.search(r'--- !u!114 &8991000000000000010\n.*?(?=--- !u!|\Z)',t,re.S)[0]
n=re.sub(r'  (damageMultiplier|baseDamage|swordDamageFraction|swordReference|fireInterval|equippedMovement|chargingMovement): .*\n','',b)
n=n.replace('  recovery: 0.28','  recovery: 0.45')
swordGuid=re.search(r'guid: (\w+)',(r/'Assets/Scripts/DemoGameplay/Combat/PlayerSwordCombat.cs.meta').read_text())[1]
swordId=next(m[1] for m in re.findall(r'(--- !u!114 &(\d+)\n.*?)(?=--- !u!|\Z)',t,re.S) if 'guid: '+swordGuid in m[0])
n+=f'  swordReference: {{fileID: {swordId}}}\n  swordDamageFraction: {{x: 0.1, y: 0.25}}\n  fireInterval: 0.9\n  chargingMovement: 0.5\n'
p.write_text(t.replace(b,n))
p=r/'Assets/Scenes/Multiplayer/Resources/Characters/Resources/Prefabs/DynamicItems/BowPickup.prefab';t=p.read_text()
t=t.replace('m_Size: {x: 0.9, y: 0.9, z: 0.9}','m_Size: {x: 0.7, y: 0.7, z: 0.7}')
if 'maximumPickupDistance:' not in t:t=t.replace('  localRequestCooldown:', '  maximumPickupDistance: 1.5\n  maximumVerticalDifference: 1.25\n  pickupObstructionLayers:\n    serializedVersion: 2\n    m_Bits: 4294967295\n  localRequestCooldown:',1)
p.write_text(t)
print('Bow balance references actual Sword; .1/.25 damage, 1/.5 speed, .9 interval, .45 recovery. Pickup .7 trigger, 1.5 XZ, 1.25 Y.')
