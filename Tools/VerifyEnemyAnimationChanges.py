"""Static integrity verification for the targeted enemy animation / bow changes.
This does NOT replace Unity compilation or Photon playtesting.
"""
from pathlib import Path
import re
import sys
from PIL import Image

A = Path(__file__).resolve().parents[1] / 'Assets'
P = A / 'Scenes/Multiplayer/Resources/Characters/Resources/Prefabs/Enemies'
N = A / 'Scripts/DemoGameplay/Enemies'
checks = []

def check(name, result):
    checks.append((name,bool(result)))
    print(('PASS' if result else 'FAIL') + ': ' + name)

for name,asset in [('Goblin_Sword','GoblinSword'),('Goblin_Bow','GoblinBow'),('Cyclops','Cyclops'),('BattleShip_SpikesDemon','SpikesDemon'),('Goblin_Staff','GoblinStaff')]:
    prefab = (P / (name + '.prefab')).read_text()
    check(name+' has procedural presentation component', 'c13b8f45eab44e6b9b2b4b8a1a6d0f21' in prefab)
    expected = ['Walk_0','Walk_1','Walk_2','Walk_3','Attack_0','Attack_1','Attack_2','Attack_3','Hurt_0','Hurt_1','Death_0','Death_1','Death_2']
    files = list((A/'Resources/EnemyAnimations'/asset).glob('*.png'))
    check(asset+' frame set complete', all((A/'Resources/EnemyAnimations'/asset/(x+'.png')).exists() for x in expected) and len(files)==13)
    source = Image.open(A/'Resources/EnemyPlaceholders'/(asset+'.png'))
    check(asset+' frame dimensions and transparency', all(Image.open(p).size==source.size and Image.open(p).mode=='RGBA' for p in files))

arrow_prefab = (P/'Projectiles/ArrowProjectile.prefab').read_text()
check('Arrow uses SpriteRenderer', 'SpriteRenderer:' in arrow_prefab and 'MeshRenderer:' not in arrow_prefab)
check('Arrow references real sprite', 'd2000000000000000000000000000002' in arrow_prefab)
check('Arrow collision untouched', 'm_Radius: 0.12' in arrow_prefab)

for fn in ('EnemyProceduralAnimator.cs','EnemyAIController.cs','EnemyRangedAttack.cs','EnemyProjectile.cs','SpikesDemonCharge.cs'):
    s=(N/fn).read_text()
    # Simplified structural test, not a C# syntax parser.
    check(fn+' balanced braces',s.count('{')==s.count('}'))
check('Ranged bow has windup', 'preparingShot = true' in (N/'EnemyRangedAttack.cs').read_text())
check('Spikes Demon charge drives rolling state', 'SetChargeVisual(true)' in (N/'SpikesDemonCharge.cs').read_text())
check('Enemy presentation wired to frames', 'ConfigureFrames(spriteName)' in (N/'EnemyAIController.cs').read_text())
meta = list(A.rglob('*.meta'))
guids = [m.group(1) for p in meta if (m:=re.search(r'^guid: ([0-9a-f]{32})', p.read_text(errors='ignore')[:250], re.M))]
check('Unity meta GUIDs unique',len(guids)==len(set(guids)))
print('RESULT:',sum(ok for _,ok in checks),'/',len(checks))
sys.exit(0 if all(ok for _,ok in checks) else 1)
