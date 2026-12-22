"""Measure transparent gutters; change import rectangles only, never PNG pixels."""
from pathlib import Path
from PIL import Image
import numpy as np,json,sys
root=Path(__file__).resolve().parents[1];enemy=sys.argv[1] if len(sys.argv)>1 else 'SpikesDemon';review=root/'Tools/ArtReview'/enemy
layout=json.loads((review/'import-layout.json').read_text())
selected=None
if enemy!='SpikesDemon':selected={s['state'] for s in json.loads((root/'Tools/ArtReview/SpikesDemon/FinalRegressionCropFailures.json').read_text())[enemy]}
def separators(projection,parts):
    clear=np.flatnonzero(projection==0)
    bands=[z for z in np.split(clear,np.where(np.diff(clear)>1)[0]+1) if len(z)>0]
    result=[0]
    for i in range(1,parts):
        expected=len(projection)*i/parts
        candidates=[z for z in bands if abs((z[0]+z[-1])/2-expected)<len(projection)/parts*.4]
        if not candidates:
            lo=int(expected-len(projection)/parts*.4);hi=int(expected+len(projection)/parts*.4)
            best=int(np.min(projection[lo:hi]))
            assert best<=1,'No safe transparent gutter found'
            # One low-alpha fringe pixel can bridge an otherwise empty gutter.
            candidates=[np.array([int(z)]) for z in np.flatnonzero(projection==best) if lo<=z<hi]
        band=min(candidates,key=lambda z:abs((z[0]+z[-1])/2-expected))
        result.append(int((band[0]+band[-1])//2))
    return result+[len(projection)]
for sheet in layout['sheets']:
    if selected is not None and sheet['action'] not in selected:continue
    alpha=np.array(Image.open(root/sheet['path']))[:,:,3];ink=alpha>8
    ys=separators(ink.sum(axis=1),sheet['rows']);rects=[]
    for row in range(sheet['rows']):
        y0,y1=ys[row:row+2];xs=separators(ink[y0:y1].sum(axis=0),sheet['cols'])
        rowRects=[];baselines=[]
        for col in range(sheet['cols']):
            x0,x1=xs[col:col+2];piece=ink[y0:y1,x0:x1];yy,xx=np.where(piece)
            assert len(xx)>0
            # Transparent padding stays in the sprite rect. All frames in a row
            # use the same baseline; asymmetrical tails don't get cut off.
            rect=dict(x=int(x0),y=int(y0),width=int(x1-x0),height=int(y1-y0),pivotX=.5,pivotY=0.)
            middle=piece[:,int(piece.shape[1]*.28):int(piece.shape[1]*.72)]
            occupied=np.flatnonzero(middle.sum(axis=1));baselines.append(int(occupied[-1]))
            rowRects.append(rect)
        baseline=max(baselines)+1
        for rect in rowRects:rect['pivotY']=1-baseline/rect['height']
        rects+=rowRects
    sheet['rects']=rects
(review/'import-layout.json').write_text(json.dumps(layout,indent=2))
if selected is not None:
    layout['metadataOnly']=True
    layout['sheets']=[s for s in layout['sheets'] if s['action'] in selected]
(root/'Temp'/enemy/'Project/layout.json').write_text(json.dumps(layout,indent=2))
print(enemy,': safe sprite rectangles measured from transparent gutters. All PNG bytes unchanged.')
