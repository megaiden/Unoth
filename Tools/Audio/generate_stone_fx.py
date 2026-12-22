"""Original deterministic masonry FX: filtered fracture transients and granular rubble.
No samples from other games. Mono 48 kHz PCM; peaks capped at -4.4 dBFS.
"""
from pathlib import Path
import wave
import numpy as np

ROOT=Path(__file__).resolve().parents[2]
OUT=ROOT/'Assets/Audio/FX/Stone'
SR=48000
def noise(rng,n,low,high):
    x=rng.normal(0,1,n)
    f=np.fft.rfftfreq(n,1/SR)
    w=(1-np.exp(-(f/max(low,1))**4))*np.exp(-(f/high)**4)
    y=np.fft.irfft(np.fft.rfft(x)*w,n)
    return y/(np.std(y)+1e-9)
def make(name,duration,seed,heavy=False,collapse=False,fracture=False):
    rng=np.random.default_rng(seed);n=int(duration*SR);t=np.arange(n)/SR;y=np.zeros(n)
    y+=noise(rng,n,35,500)*(1-np.exp(-t*1600))*np.exp(-t/(.12 if heavy else .045))*.5
    y+=noise(rng,n,650,6500)*np.exp(-t/.012)*.22
    # Irregular, inharmonic fracture bursts; no pitched bell/wood resonance.
    count=45 if collapse else 14 if fracture else 6
    for i in range(count):
        start=0 if i==0 else rng.uniform(.015,duration*.87)
        if not collapse: start*=.6
        a=int(start*SR);length=min(n-a,int(rng.uniform(.018,.14)*SR))
        tt=np.arange(length)/SR
        cutoff=rng.uniform(1200,6500)
        grain=noise(rng,length,80 if heavy else 180,cutoff)*np.exp(-tt/rng.uniform(.006,.04))
        amp=(.25 if collapse else .12)*(1-start/duration)*rng.uniform(.4,1)
        y[a:a+length]+=grain*amp
    if collapse:
        y+=noise(rng,n,35,210)*np.exp(-t/.5)*(1-np.exp(-t*40))*.23
    y*=np.minimum(1,t/.0008)*np.clip((duration-t)/.035,0,1)
    y-=y.mean();y*=.6/max(abs(y).max(),1e-9)
    OUT.mkdir(parents=True,exist_ok=True)
    with wave.open(str(OUT/(name+'.wav')),'wb') as w:
        w.setnchannels(1);w.setsampwidth(2);w.setframerate(SR);w.writeframes((y*32767).astype('<i2').tobytes())
    print(name, 'seconds=',duration,'peak=',round(float(abs(y).max()),4),'RMS=',round(float(np.sqrt(np.mean(y*y))),4))
for i in range(2): make('StoneHit'+str(i+1),.3+i*.035,810+i)
for i in range(2): make('StoneFracture'+str(i+1),.68+i*.1,820+i,heavy=True,fracture=True)
make('StoneCollapse',2.25,830,heavy=True,collapse=True)
make('StoneBossImpact',.75,840,heavy=True,fracture=True)
