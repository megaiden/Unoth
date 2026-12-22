"""Verify the bridge's authored objects were not changed by the presentation feature."""
from pathlib import Path
import re, json, hashlib
root=Path(__file__).resolve().parents[1]
text=(root/'Assets/Scenes/Multiplayer/Orgate.unity').read_text(encoding='utf-8')
blocks=re.split(r'(?=^--- !u!)',text,flags=re.M)
byid={re.search(r'&(-?\d+)',b)[1]:b for b in blocks if b.startswith('--- !u!')}
records=json.loads((root/'Tools/RadarBridgeReview/Scene-inventory.json').read_text(encoding='utf-8'))
for record in records:
    transform=byid[record['transform']]
    go=byid[re.search(r'm_GameObject: {fileID: (\d+)',transform)[1]]
    components=[byid[c] for c in re.findall(r'component: {fileID: (\d+)',go)]
    digest=hashlib.sha256((''.join(components)+go).encode()).hexdigest()
    assert digest==record['sha256'], f"Authored component changed: {record['name']}"
component=byid['9100000000000000241']
sources=re.findall(r'source: {fileID: (\d+)',component)
assert sources==[r['collider'] for r in records]
assert 'requireRadarSelected' not in component
assert text.count('guid: 7320136cf1bc4bba846531d1675b97d3')==1
result='PASS: all 16 authored GameObjects and their complete components are byte-equivalent to the pre-feature snapshot. All 16 baked footprints reference the original colliders. Exactly one map-only bridge component; no old world-reveal setting.'
(root/'Tools/RadarBridgeReview/Scene-preservation.txt').write_text(result+'\n',encoding='utf-8')
print(result)
