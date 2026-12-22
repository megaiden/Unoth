"""Isolated tests using the actual Orgate scene and referenced assets; source untouched."""
from pathlib import Path
import re, shutil, json
root = Path(__file__).resolve().parents[1]
project = root / 'Temp/CombatExpansion/Project'
assets = project / 'Assets'
assets.mkdir(parents=True, exist_ok=True)
guid_paths, scripts = {}, []
package_scripts = list((root / 'Library/PackageCache/com.unity.ugui@1.0.0/Runtime').rglob('*.cs.meta'))
for package in (root / 'Library/PackageCache').glob('com.unity.textmeshpro@*'):
    package_scripts += list((package / 'Scripts/Runtime').rglob('*.cs.meta'))
for meta in list((root / 'Assets').rglob('*.meta')) + package_scripts:
    match = re.search(r'^guid: ([a-f0-9]{32})$', meta.read_text(errors='ignore'), re.M)
    if match:
        path = Path(str(meta)[:-5])
        guid_paths[match[1]] = path
        if path.suffix == '.cs': scripts.append(match[1] + '|' + path.stem)
pending = [root / 'Assets/Scenes/Multiplayer/Orgate.unity',
           root / 'Assets/Scenes/Multiplayer/Resources/Characters/Resources/Naika.prefab']
pending += list((root / 'Assets/Scenes/Multiplayer/Resources/Characters/Resources/Prefabs/Enemies').rglob('*.prefab'))
pending += list((root / 'Assets/Resources/EnemyProjectiles').glob('*.png'))
pending += list((root / 'Assets/Resources/BreakableWall').glob('*.obj'))
pending += [root / 'Assets/Scenes/Multiplayer/Resources/Characters/Resources/Prefabs/DynamicItems/ChargeBreakableDoor.prefab']
pending += list((root / 'Assets/Scenes/Multiplayer/Resources/Characters/Resources/Prefabs/DynamicItems').glob('*.prefab'))
pending += [root / ('Assets/Scenes/Multiplayer/Resources/Characters/Resources/'+n+'.prefab') for n in ('Lamp','MapRadar')]
seen = set()
while pending:
    path = pending.pop()
    if path in seen or not path.is_file(): continue
    seen.add(path)
    if path.suffix in ('.cs', '.dll', '.asmdef', '.asmref'): continue
    destination = project / path.relative_to(root)
    destination.parent.mkdir(parents=True, exist_ok=True)
    shutil.copy2(path, destination)
    meta = Path(str(path)+'.meta')
    if meta.exists(): shutil.copy2(meta, str(destination)+'.meta')
    if path.suffix in ('.unity','.prefab','.mat','.asset','.controller','.anim','.overridecontroller'):
        for guid in re.findall(r'guid: ([a-f0-9]{32})',path.read_text(errors='ignore')):
            if guid in guid_paths: pending.append(guid_paths[guid])
    if path.suffix in ('.shader','.cginc'):
        for include in re.findall(r'#include\s+"([^"]+)"',path.read_text(errors='ignore')):
            if (path.parent/include).exists(): pending.append(path.parent/include)
(project/'Packages').mkdir(exist_ok=True)
(project/'Packages/manifest.json').write_text(json.dumps({'dependencies': {
    'com.unity.modules.'+m:'1.0.0' for m in ('physics','physics2d','audio','animation','imgui','ui','particlesystem','jsonserialize','terrain','terrainphysics','ai','video')}}))
(project/'ProjectSettings').mkdir(exist_ok=True)
for name in ('ProjectVersion.txt','TagManager.asset','QualitySettings.asset'):
    shutil.copy2(root/'ProjectSettings'/name,project/'ProjectSettings'/name)
(project/'ScriptGuids.txt').write_text('\n'.join(scripts))
(assets/'Editor').mkdir(exist_ok=True)
shutil.copy2(root/'Tools/UnityCombatExpansionTests.cs',assets/'Editor/UnityCombatExpansionTests.cs')
print('Copied actual Orgate dependencies:',len(seen))
