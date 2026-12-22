"""Original UNOTH cues, deterministic synthesis; no sampled/copyrighted melody.
Run with Python 3 (standard library only). Writes two mono PCM WAV assets.
"""
from pathlib import Path
import math
import random
import struct
import wave

ROOT = Path(__file__).resolve().parents[1]
RATE = 44100
rng = random.Random(20261024)

def save(relative, samples, peak):
    # DC removal, short click-free fades, headroom (never peak-normalize to 0 dB).
    mean = sum(samples) / len(samples)
    samples = [v - mean for v in samples]
    fade = int(RATE * .018)
    for i in range(fade):
        samples[i] *= i / fade
        samples[-1-i] *= i / fade
    gain = peak / max(abs(v) for v in samples)
    samples = [v * gain for v in samples]
    path = ROOT / relative
    path.parent.mkdir(parents=True, exist_ok=True)
    with wave.open(str(path), 'wb') as out:
        out.setparams((1, 2, RATE, 0, 'NONE', 'not compressed'))
        out.writeframes(struct.pack('<%dh' % len(samples), *(round(v * 32767) for v in samples)))
    rms = math.sqrt(sum(v*v for v in samples) / len(samples))
    print(f'{relative}: {len(samples)/RATE:.2f}s, peak {20*math.log10(peak):.1f} dBFS, RMS {20*math.log10(rms):.1f} dBFS')

def chest():
    out = [0.] * int(RATE * .82)
    low_noise = 0.
    for i in range(len(out)):
        t = i / RATE
        low_noise += .11 * (rng.uniform(-1, 1) - low_noise)
        # Small latch release, then friction and softly damped wooden lid movement.
        for start, amplitude in ((.025, .32), (.09, .17), (.62, .18)):
            u = t - start
            if u >= 0:
                out[i] += amplitude * math.exp(-u*65) * (
                    math.sin(2*math.pi*930*u)*.25 + low_noise*2)
        if .12 <= t <= .66:
            u = t - .12
            envelope = math.sin(math.pi*u/.54)**1.5
            friction = .11 * low_noise * (1 + .35*math.sin(2*math.pi*13*u))
            wood = .018*math.sin(2*math.pi*(170*u + 12*u*u))
            out[i] += envelope * (friction + wood)
        if t >= .59:
            u = t-.59
            out[i] += .13*math.exp(-u*30)*(math.sin(2*math.pi*115*u)+.3*math.sin(2*math.pi*207*u))
    return out

def puzzle():
    out = [0.] * int(RATE * 1.42)
    # Five original warm plucked/mallet notes: D4 A4 E5 F#5 D5.
    for start, midi, amplitude in ((.015, 62, .72), (.19, 69, .64),
                                   (.38, 76, .52), (.58, 78, .48), (.80, 74, .65)):
        f = 440 * 2**((midi-69)/12)
        for i in range(int(start*RATE), len(out)):
            u = i/RATE-start
            attack = min(1, u/.009)
            tone = (math.sin(2*math.pi*f*u)*math.exp(-u*8) +
                    .2*math.sin(2*math.pi*f*2*u)*math.exp(-u*17) +
                    .07*math.sin(2*math.pi*f*3*u)*math.exp(-u*24))
            out[i] += tone * attack * amplitude
    dry = out[:]
    for delay, wet in ((.053, .09), (.089, .065), (.139, .035)):
        shift = int(RATE*delay)
        for i in range(shift, len(out)): out[i] += dry[i-shift]*wet
    for i in range(int(1.18*RATE), len(out)):
        out[i] *= max(0, (1.42-i/RATE)/.24)**2
    return out

if __name__ == '__main__':
    save('Assets/Audio/FX/Puzzles/Chest_Open_Wood_02.wav', chest(), .48)
    save('Assets/Audio/Music/Puzzle_Resolve_02.wav', puzzle(), .50)
