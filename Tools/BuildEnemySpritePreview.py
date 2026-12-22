"""Preview imported rows with the same integer cells, pivots and PPU as Unity."""
from pathlib import Path
import json,re,sys
root=Path(__file__).resolve().parents[1];enemy=sys.argv[1];review=root/'Tools/ArtReview'/enemy
layout=json.loads((review/'import-layout.json').read_text())['sheets'];items=[]
actions=['Idle','Walk','Run','Attack','Hurt','Death'] if enemy!='SpikesDemon' else ['Idle','Anticipation','Charge','WallImpact','Vulnerable','Recovery','Death']
for direction in ['Down','Left','Right','Up']:
    for action in actions:
        source=next(s for s in layout if s['action']==('Walk' if action=='Run' else action))
        items.append(dict(state=action,direction=direction,file='../../../'+source['path'],cols=source['cols'],rows=source['rows'],rowOffset=source['rowDirections'].index('Left' if direction=='Right' else direction),count=source['cols'],fps=source['fps']*(1.5 if action=='Run' else 1),loop=action in ['Idle','Walk','Run','Charge','Vulnerable'],ppu=source['ppu'],pivotY=source['pivotY']))
        if 'rects' in source:items[-1]['rects']=source['rects']
html=(root/'Tools/ArtReview/GoblinSword/directions.html').read_text(encoding='utf-8').replace('Goblin Sword',enemy)
html=re.sub(r'const sequences=.+?;\n','const sequences='+json.dumps(items)+';\n',html,count=1)
html=html.replace('img.naturalWidth/seq.cols,h=img.naturalHeight/seq.rows','Math.floor(img.naturalWidth/seq.cols),h=Math.floor(img.naturalHeight/seq.rows)').replace('Math.floor(frame/seq.cols)*h','(seq.rowOffset+Math.floor(frame/seq.cols))*h')
html=html.replace('Respiración · 4 dibujos','Respiración · 3 dibujos').replace('Preparación, corte y recuperación','Preparación, lanzamiento y recuperación')
html=re.sub(r'<p>15 hojas únicas.*?</p>','<p>5 hojas, 69 dibujos únicos, 15 clips. Cada fila corresponde a una dirección. Esta reproducción permite revisar cada dibujo; consulta los informes de Unity para las pruebas de gameplay.</p>',html)
old='ctx.drawImage(img,(frame%seq.cols)*w,(seq.rowOffset+Math.floor(frame/seq.cols))*h,w,h,size/2-w*k/2,size*.88-(1-seq.pivotY)*h*k,w*k,h*k);'
new='if(seq.rects){const r=seq.rects[seq.rowOffset*seq.cols+frame];ctx.drawImage(img,r.x,r.y,r.width,r.height,size/2-r.width*k*r.pivotX,size*.88-(1-r.pivotY)*r.height*k,r.width*k,r.height*k);}else{'+old+'}'
assert old in html
html=html.replace(old,new)
if enemy=='SpikesDemon':
    html=html.replace('5 hojas, 69 dibujos únicos, 15 clips','7 hojas, 78 dibujos únicos, 21 clips')
    html=html.replace('const notes={','const notes={Anticipation:"Preparación · dirección fijada",Charge:"Zancadas de carga · sin rodamiento",WallImpact:"Contacto, retroceso y aturdimiento",Vulnerable:"Núcleo expuesto · 2.75 segundos",Recovery:"Cierre de armadura",')
    html=html.replace('Run reproduce Walk más rápido.','La marcha reutiliza las zancadas de carga a menor velocidad.')
(review/'directions.html').write_text(html,encoding='utf-8')
print(review/'directions.html')
