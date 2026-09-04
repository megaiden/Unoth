"""Generate Unoth's original wooden impact and break FX.

The output is deterministic, mono, 48 kHz, 16-bit PCM WAV.  Both sounds are
synthesized from filtered noise and short damped partials; no recording or
third-party game audio is sampled.
"""

from __future__ import annotations

import math
import wave
from pathlib import Path

import numpy as np


SAMPLE_RATE = 48_000
OUTPUT_DIRECTORY = (
    Path(__file__).resolve().parents[2] / "Assets" / "Audio" / "FX" / "Wood"
)


def _low_pass(signal: np.ndarray, cutoff_hz: float) -> np.ndarray:
    alpha = 1.0 - math.exp(-2.0 * math.pi * cutoff_hz / SAMPLE_RATE)
    output = np.empty_like(signal)
    previous = 0.0

    for index, sample in enumerate(signal):
        previous += alpha * (sample - previous)
        output[index] = previous

    return output


def _band_pass(signal: np.ndarray, low_hz: float, high_hz: float) -> np.ndarray:
    upper = _low_pass(_low_pass(signal, high_hz), high_hz)
    return upper - _low_pass(upper, low_hz)


def _unit_rms(signal: np.ndarray) -> np.ndarray:
    rms = float(np.sqrt(np.mean(np.square(signal))))
    return signal / rms if rms > 0.0 else signal


def _normalise(signal: np.ndarray, peak: float) -> np.ndarray:
    signal -= np.mean(signal)
    signal = np.tanh(signal * 1.18) / math.tanh(1.18)
    measured_peak = float(np.max(np.abs(signal)))
    if measured_peak > 0.0:
        signal *= peak / measured_peak

    fade_samples = int(0.008 * SAMPLE_RATE)
    signal[:fade_samples] *= np.linspace(0.0, 1.0, fade_samples)
    signal[-fade_samples:] *= np.linspace(1.0, 0.0, fade_samples)
    return signal


def _damped_partial(
    time: np.ndarray,
    frequency: float,
    decay: float,
    phase: float = 0.0,
) -> np.ndarray:
    return np.sin(2.0 * math.pi * frequency * time + phase) * np.exp(
        -time * decay
    )


def _burst(
    time: np.ndarray,
    noise: np.ndarray,
    start: float,
    decay: float,
    attack: float = 1_800.0,
) -> np.ndarray:
    local_time = np.maximum(0.0, time - start)
    active = (time >= start).astype(np.float64)
    envelope = active * (1.0 - np.exp(-local_time * attack)) * np.exp(
        -local_time * decay
    )
    return noise * envelope


def _make_wood_hit() -> np.ndarray:
    duration = 0.24
    count = int(duration * SAMPLE_RATE)
    time = np.arange(count, dtype=np.float64) / SAMPLE_RATE
    rng = np.random.default_rng(0xB00D11)

    crack_noise = _unit_rms(
        _band_pass(rng.normal(0.0, 1.0, count), 620.0, 6_800.0)
    )
    body_noise = _unit_rms(
        _band_pass(rng.normal(0.0, 1.0, count), 85.0, 1_050.0)
    )
    fibres = _unit_rms(
        _band_pass(rng.normal(0.0, 1.0, count), 1_250.0, 4_100.0)
    )

    crack = _burst(time, crack_noise, 0.002, 86.0, 2_500.0)
    body = _burst(time, body_noise, 0.003, 31.0, 950.0)
    fibre_snap = (
        0.80 * _burst(time, fibres, 0.008, 125.0)
        + 0.42 * _burst(time, fibres, 0.018, 145.0)
        + 0.22 * _burst(time, fibres, 0.033, 165.0)
    )

    # Very short, quickly damped wood body.  The high decay avoids a hollow box ring.
    wooden_body = (
        0.48 * _damped_partial(time, 184.0, 42.0, 0.2)
        + 0.24 * _damped_partial(time, 307.0, 55.0, 1.1)
        + 0.11 * _damped_partial(time, 493.0, 72.0, 2.0)
    )
    wooden_body *= 1.0 - np.exp(-time * 1_200.0)

    signal = 0.31 * crack + 0.34 * body + 0.21 * fibre_snap + wooden_body
    return _normalise(signal, 0.88)


def _make_wood_break() -> np.ndarray:
    duration = 0.72
    count = int(duration * SAMPLE_RATE)
    time = np.arange(count, dtype=np.float64) / SAMPLE_RATE
    rng = np.random.default_rng(0xB12EA4)

    sharp_noise = _unit_rms(
        _band_pass(rng.normal(0.0, 1.0, count), 520.0, 7_600.0)
    )
    mid_noise = _unit_rms(
        _band_pass(rng.normal(0.0, 1.0, count), 120.0, 2_300.0)
    )
    debris_noise = _unit_rms(
        _band_pass(rng.normal(0.0, 1.0, count), 90.0, 1_450.0)
    )

    main_snap = (
        0.48 * _burst(time, sharp_noise, 0.003, 58.0, 2_600.0)
        + 0.42 * _burst(time, mid_noise, 0.005, 24.0, 1_000.0)
    )

    splinters = np.zeros_like(time)
    for start, gain, decay in (
        (0.012, 0.44, 120.0),
        (0.030, 0.36, 132.0),
        (0.052, 0.31, 145.0),
        (0.079, 0.25, 155.0),
        (0.116, 0.19, 168.0),
    ):
        splinters += gain * _burst(time, sharp_noise, start, decay, 2_200.0)

    debris = np.zeros_like(time)
    for start, gain, decay in (
        (0.120, 0.34, 33.0),
        (0.205, 0.28, 38.0),
        (0.310, 0.22, 43.0),
        (0.430, 0.15, 48.0),
    ):
        debris += gain * _burst(time, debris_noise, start, decay, 800.0)

    body = (
        0.44 * _damped_partial(time, 128.0, 24.0, 0.1)
        + 0.26 * _damped_partial(time, 221.0, 31.0, 1.0)
        + 0.13 * _damped_partial(time, 368.0, 43.0, 2.1)
    )
    body *= 1.0 - np.exp(-time * 900.0)

    signal = main_snap + splinters + debris + body
    return _normalise(signal, 0.90)


def _write_wav(path: Path, signal: np.ndarray) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    pcm = np.round(np.clip(signal, -1.0, 1.0) * 32_767.0).astype("<i2")

    with wave.open(str(path), "wb") as wav_file:
        wav_file.setnchannels(1)
        wav_file.setsampwidth(2)
        wav_file.setframerate(SAMPLE_RATE)
        wav_file.writeframes(pcm.tobytes())


def main() -> None:
    outputs = {
        "Wood_Sword_Hit_01.wav": _make_wood_hit(),
        "Wood_Break_01.wav": _make_wood_break(),
    }

    for filename, signal in outputs.items():
        path = OUTPUT_DIRECTORY / filename
        _write_wav(path, signal)
        rms = float(np.sqrt(np.mean(np.square(signal))))
        peak = float(np.max(np.abs(signal)))
        print(
            f"{path}: {len(signal) / SAMPLE_RATE:.3f}s, "
            f"peak={20.0 * math.log10(peak):.2f} dBFS, "
            f"RMS={20.0 * math.log10(rms):.2f} dBFS"
        )


if __name__ == "__main__":
    main()
