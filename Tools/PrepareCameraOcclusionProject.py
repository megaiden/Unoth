"""Copy only referenced assets into an isolated visual-test project. Never edit source assets."""
from pathlib import Path
import re, shutil, json
root = Path(__file__).resolve().parents[1]
project = root / 'Temp/CameraOcclusion/Project'
assets = project / 'Assets'
assets.mkdir(parents=True, exist_ok=True)
guid_paths = {}
for meta in (root / 'Assets').rglob('*.meta'):
    match = re.search(r'^guid: ([a-f0-9]{32})$', meta.read_text(errors='ignore'), re.M)
    if match: guid_paths[match[1]] = Path(str(meta)[:-5])
pending = [root / p for p in (
    'Assets/Scenes/Multiplayer/Orgate.unity',
    'Assets/Scenes/Multiplayer/Resources/Characters/Resources/Naika.prefab',
    'Assets/Shaders/LocalDungeonFade.shader', 'Assets/Shaders/LocalPlayerSilhouette.shader')]
seen, scripts = set(), []
while pending:
    path = pending.pop()
    if path in seen or not path.is_file(): continue
    seen.add(path)
    meta = Path(str(path) + '.meta')
    if path.suffix == '.cs':
        guid = re.search(r'^guid: (\w+)$', meta.read_text(), re.M)[1]
        scripts.append(guid + '|' + path.stem)
        continue
    # Existing compiled assembly supplies all scripts; do not import source code.
    if path.suffix in ('.dll', '.asmdef', '.asmref'): continue
    destination = project / path.relative_to(root)
    destination.parent.mkdir(parents=True, exist_ok=True)
    shutil.copy2(path, destination)
    if meta.exists(): shutil.copy2(meta, str(destination) + '.meta')
    if path.suffix.lower() in ('.unity','.prefab','.mat','.asset','.controller','.anim','.overridecontroller'):
        for guid in re.findall(r'guid: ([a-f0-9]{32})', path.read_text(errors='ignore')):
            if guid in guid_paths: pending.append(guid_paths[guid])
    if path.suffix.lower() in ('.shader', '.cginc'):
        for include in re.findall(r'#include\s+"([^"]+)"', path.read_text(errors='ignore')):
            dependency = path.parent / include
            if dependency.exists(): pending.append(dependency)
plugins = assets / 'Plugins'
plugins.mkdir(exist_ok=True)
for dll in (root / 'Temp/CombatExpansion/Project/Assets/Plugins').glob('*.dll'):
    shutil.copy2(dll, plugins / dll.name)
(project / 'Packages').mkdir(exist_ok=True)
(project / 'Packages/manifest.json').write_text(json.dumps({'dependencies': {
    'com.unity.modules.' + m: '1.0.0' for m in ('physics','physics2d','audio','animation','imgui','ui','particlesystem','jsonserialize','terrain','terrainphysics','ai','video')}}))
(project / 'ProjectSettings').mkdir(exist_ok=True)
for name in ('ProjectVersion.txt', 'TagManager.asset', 'QualitySettings.asset'):
    shutil.copy2(root / 'ProjectSettings' / name, project / 'ProjectSettings' / name)
(project / 'ScriptGuids.txt').write_text('\n'.join(scripts))
editor = assets / 'Editor'
editor.mkdir(exist_ok=True)
shutil.copy2(root / 'Tools/UnityCameraOcclusionTests.cs', editor / 'UnityCameraOcclusionTests.cs')
print('Isolated occlusion project:', len(seen), 'referenced assets;', len(scripts), 'script mappings')
