"""Deterministically creates original enemy FX used by the gameplay prefabs."""
import math
import random
import struct
import wave
from pathlib import Path

RATE = 44100
ROOT = Path(__file__).resolve().parents[2] / "Assets" / "Audio" / "FX" / "Enemies"


def write(name, seconds, sample):
    path = ROOT / name
    path.parent.mkdir(parents=True, exist_ok=True)
    random.seed(7341)
    frames = []
    for index in range(int(RATE * seconds)):
        time = index / RATE
        value = max(-1.0, min(1.0, sample(time, seconds)))
        frames.append(struct.pack("<h", int(value * 32767)))
    with wave.open(str(path), "wb") as output:
        output.setnchannels(1)
        output.setsampwidth(2)
        output.setframerate(RATE)
        output.writeframes(b"".join(frames))


def spider_shriek(t, duration):
    attack = min(1.0, t / 0.012)
    release = max(0.0, 1.0 - t / duration) ** 2.2
    glide = 1550.0 - 920.0 * (t / duration)
    vibrato = 1.0 + 0.055 * math.sin(2.0 * math.pi * 31.0 * t)
    rasp = random.uniform(-1.0, 1.0) * (0.24 + 0.2 * math.sin(2 * math.pi * 83 * t))
    tonal = (
        0.55 * math.sin(2 * math.pi * glide * vibrato * t) +
        0.25 * math.sin(2 * math.pi * glide * 1.91 * t)
    )
    return (tonal + rasp * 0.35) * attack * release * 0.72


def web_cast(t, duration):
    env = math.sin(math.pi * min(1.0, t / duration)) ** 0.8
    wet = random.uniform(-1, 1) * math.exp(-13 * t)
    snap = math.sin(2 * math.pi * (430 + 1500 * t) * t)
    return (wet * 0.7 + snap * 0.35) * env * 0.6


write("Spider/Spider_HurtShriek_01.wav", 0.42, spider_shriek)
write("Spider/Spider_WebCast_01.wav", 0.28, web_cast)
