"""Create a directional review page from existing sheets; does not edit artwork."""
import json,re
from pathlib import Path
root=Path(__file__).resolve().parents[1]
review=root/'Tools/ArtReview/GoblinSword'
layout=json.loads((review/'import-layout.json').read_text(encoding='utf-8'))['sheets']
items=[]
for direction in ['Down','Left','Right','Up']:
    for action in ['Idle','Walk','Run','Attack','Hurt','Death']:
        source=next(s for s in layout if s['direction']==('Left' if direction=='Right' else direction) and s['action']==('Walk' if action=='Run' else action))
        items.append(dict(state=action,direction=direction,file='../../../'+source['path'],cols=source['cols'],rows=source['rows'],count=source['cols']*source['rows'],fps=source['fps']*(1.5 if action=='Run' else 1),loop=action in ['Idle','Walk','Run'],ppu=source['ppu'],pivotY=source['pivotY']))
html=(review/'index.html').read_text(encoding='utf-8')
html=re.sub(r'const sequences=.+?;\n', 'const sequences='+json.dumps(items)+';\n',html,count=1)
html=html.replace('Borrador v01 · pendiente de aprobación · vista frontal','Goblin Sword · UP / DOWN / LEFT · RIGHT en espejo')
html=html.replace('seis secuencias para revisar','animaciones en cuatro direcciones')
html=html.replace('No se aplican rotaciones, desplazamientos ni cambios de escala entre fotogramas.','RIGHT refleja LEFT. Run reproduce Walk más rápido. Escala y suelo usan los valores de importación de Unity.')
html=html.replace('<main id="cards">','<label>Dirección <select id="direction"><option>Down</option><option>Left</option><option>Right</option><option>Up</option></select></label><main id="cards">')
html=html.replace('Run:"Carrera · revisar continuidad del ciclo"','Run:"Walk a 1.5× · mismos sprites"')
html=html.replace('article.innerHTML=', 'article.dataset.direction=seq.direction;article.hidden=seq.direction!=="Down";article.innerHTML=')
old='ctx.drawImage(img,(frame%seq.cols)*w,Math.floor(frame/seq.cols)*h,w,h,0,0,size,size)'
new='const k=size*.58/seq.ppu;ctx.save();if(seq.direction==="Right"){ctx.translate(size,0);ctx.scale(-1,1)}ctx.drawImage(img,(frame%seq.cols)*w,Math.floor(frame/seq.cols)*h,w,h,size/2-w*k/2,size*.88-(1-seq.pivotY)*h*k,w*k,h*k);ctx.restore()'
assert old in html
html=html.replace(old,new)
html=html.replace('<p>Pendiente: aprobación de identidad y movimiento, continuidad de Run, ajuste uniforme de escala y pivotes, otras direcciones, clips y prefab de Unity, estados de combate y verificación multijugador. Estas hojas no están asignadas al prefab.</p>', '<p>15 hojas únicas, 75 dibujos. DOWN reutiliza las hojas aprobadas; LEFT y UP conservan su arte existente. Consulta el informe de pruebas para distinguir comprobaciones de Unity y pruebas pendientes en Orgate/Photon.</p>')
html=html.replace('window.reviewStatus=', 'document.querySelector("#direction").onchange=e=>{for(const card of document.querySelectorAll("article"))card.hidden=card.dataset.direction!==e.target.value;document.querySelector("#restart").click()};\nwindow.reviewStatus=')
(review/'directions.html').write_text(html,encoding='utf-8')
print('Directional preview: four directions, 24 views from 15 sheets. No new pixels generated.')
