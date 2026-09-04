import math
import random
import struct
import wave
from pathlib import Path


SAMPLE_RATE = 44100
DURATION = 0.62
random.seed(7319)


def impact(t, start, strength):
    local = t - start
    if local < 0.0:
        return 0.0
    body = math.sin(2.0 * math.pi * 118.0 * local) * math.exp(-local * 24.0)
    metal = (
        math.sin(2.0 * math.pi * 612.0 * local + 0.2)
        + 0.58 * math.sin(2.0 * math.pi * 947.0 * local + 1.1)
        + 0.32 * math.sin(2.0 * math.pi * 1390.0 * local + 2.0)
    ) * math.exp(-local * 15.5)
    scrape = (random.random() * 2.0 - 1.0) * math.exp(-local * 42.0)
    return strength * (0.55 * body + 0.28 * metal + 0.17 * scrape)


samples = []
for index in range(int(SAMPLE_RATE * DURATION)):
    t = index / SAMPLE_RATE
    value = (
        impact(t, 0.018, 1.0)
        + impact(t, 0.145, 0.72)
        + impact(t, 0.265, 0.86)
        + impact(t, 0.355, 0.48)
    )
    value += 0.05 * math.sin(2.0 * math.pi * 74.0 * t) * math.exp(-t * 6.5)
    samples.append(value)

peak = max(abs(value) for value in samples)
gain = 0.88 / peak
output = Path("Assets/Audio/FX/Puzzles/Door_Locked_Rattle.wav")
output.parent.mkdir(parents=True, exist_ok=True)
with wave.open(str(output), "wb") as audio:
    audio.setnchannels(1)
    audio.setsampwidth(2)
    audio.setframerate(SAMPLE_RATE)
    audio.writeframes(b"".join(
        struct.pack("<h", int(max(-1.0, min(1.0, value * gain)) * 32767))
        for value in samples
    ))
