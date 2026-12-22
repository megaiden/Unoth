"""Attach presentation to the authored bridge, preserving every existing child block."""
from pathlib import Path
import re, json, hashlib
root = Path(__file__).resolve().parents[1]
scene = root/'Assets/Scenes/Multiplayer/Orgate.unity'
raw = scene.read_bytes(); text = raw.decode('utf-8')
blocks = re.split(r'(?=^--- !u!)', text, flags=re.M)
index = {re.search(r'&(-?\d+)', b)[1]: i for i,b in enumerate(blocks) if b.startswith('--- !u!')}
def block(fid): return blocks[index[str(fid)]]
def ref(b, key): return re.search(r'^  '+key+r': \{fileID: (-?\d+)\}', b, re.M)[1]
parent = next(b for b in blocks if '  m_Name: InvisibleBridge\n' in b)
go = re.search(r'&([0-9]+)', parent)[1]
transform = block(re.search(r'component: \{fileID: (\d+)\}', parent)[1])
children = re.findall(r'^  - \{fileID: (\d+)\}', transform, re.M)
renderers=[]; records=[]
for child in children:
    t = block(child); g = block(ref(t,'m_GameObject'))
    name = re.search(r'^  m_Name: (.*)$',g,re.M)[1]
    assert name.startswith('wall_box'), name
    components = [block(c) for c in re.findall(r'component: \{fileID: (\d+)\}',g)]
    renderer = next(b for b in components if b.startswith('--- !u!23 '))
    collider = next(b for b in components if b.startswith('--- !u!64 '))
    assert '  m_Enabled: 1\n' in collider and '  m_IsTrigger: 0\n' in collider
    assert '  m_StaticEditorFlags: 0\n' in g, 'Review baked visibility first'
    rid = re.search(r'&(\d+)',renderer)[1]; renderers.append(rid)
    records.append(dict(name=name,transform=child,renderer=rid,collider=re.search(r'&(\d+)',collider)[1],
        position=re.search(r'^  m_LocalPosition: (.*)$',t,re.M)[1],
        sha256=hashlib.sha256((''.join(components)+g).encode()).hexdigest()))
assert len(renderers)==16
component='9100000000000000241'
if component not in index:
    blocks[index[go]]=parent.replace('  m_Layer:',f'  - component: {{fileID: {component}}}\n  m_Layer:',1)
    blocks.append(f'''--- !u!114 &{component}
MonoBehaviour:
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {{fileID: 0}}
  m_PrefabInstance: {{fileID: 0}}
  m_PrefabAsset: {{fileID: 0}}
  m_GameObject: {{fileID: {go}}}
  m_Enabled: 1
  m_EditorHideFlags: 0
  m_Script: {{fileID: 11500000, guid: 7320136cf1bc4bba846531d1675b97d3, type: 3}}
  m_Name:
  m_EditorClassIdentifier:
  bridgeRenderers:
'''+''.join(f'  - {{fileID: {rid}}}\n' for rid in renderers)+'  mapFootprints: []\n')
    assert scene.read_bytes()==raw, 'Scene changed during preparation'
    scene.write_bytes(''.join(blocks).encode())
output=root/'Tools/RadarBridgeReview';output.mkdir(exist_ok=True)
(output/'Scene-inventory.json').write_text(json.dumps(records,indent=2),encoding='utf-8')
print(json.dumps(records,indent=2))
