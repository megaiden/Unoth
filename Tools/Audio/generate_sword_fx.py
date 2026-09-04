"""Generate the original sword FX used by Unoth.

The output is deterministic, mono, 48 kHz, 16-bit PCM WAV. No source recording
or third-party game audio is sampled. The swing is built primarily from moving
bands of air noise (not a pitched oscillator), while the enemy hit combines a
short blade bite with dense, damped body noise and no hollow resonant tail.
"""

from __future__ import annotations

import math
import wave
from pathlib import Path

import numpy as np


SAMPLE_RATE = 48_000
OUTPUT_DIRECTORY = (
    Path(__file__).resolve().parents[2] / "Assets" / "Audio" / "FX" / "Swords"
)


def _low_pass(signal: np.ndarray, cutoff_hz: float | np.ndarray) -> np.ndarray:
    cutoff = np.broadcast_to(cutoff_hz, signal.shape)
    alpha = 1.0 - np.exp(-2.0 * math.pi * cutoff / SAMPLE_RATE)
    output = np.empty_like(signal)
    previous = 0.0

    for index, sample in enumerate(signal):
        previous += alpha[index] * (sample - previous)
        output[index] = previous

    return output


def _high_pass(signal: np.ndarray, cutoff_hz: float) -> np.ndarray:
    return signal - _low_pass(signal, cutoff_hz)


def _band_pass(
    signal: np.ndarray,
    low_cutoff_hz: float | np.ndarray,
    high_cutoff_hz: float | np.ndarray,
) -> np.ndarray:
    # Two low-pass stages keep the upper noise from turning into broadband hiss.
    filtered = _low_pass(signal, high_cutoff_hz)
    filtered = _low_pass(filtered, high_cutoff_hz)
    return _high_pass(filtered, low_cutoff_hz)


def _smoothstep(edge_start: float, edge_end: float, value: np.ndarray) -> np.ndarray:
    progress = np.clip((value - edge_start) / (edge_end - edge_start), 0.0, 1.0)
    return progress * progress * (3.0 - 2.0 * progress)


def _unit_rms(signal: np.ndarray) -> np.ndarray:
    rms = float(np.sqrt(np.mean(np.square(signal))))
    return signal / rms if rms > 0.0 else signal


def _phase_from_frequency(frequency: np.ndarray) -> np.ndarray:
    return 2.0 * math.pi * np.cumsum(frequency) / SAMPLE_RATE


def _normalise(signal: np.ndarray, peak: float) -> np.ndarray:
    signal = signal - np.mean(signal)
    signal = np.tanh(signal * 1.15) / math.tanh(1.15)
    measured_peak = float(np.max(np.abs(signal)))

    if measured_peak > 0.0:
        signal = signal * (peak / measured_peak)

    fade_samples = int(0.012 * SAMPLE_RATE)
    signal[:fade_samples] *= np.linspace(0.0, 1.0, fade_samples)
    signal[-fade_samples:] *= np.linspace(1.0, 0.0, fade_samples)
    return signal


def _write_wav(path: Path, signal: np.ndarray) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    pcm = np.clip(signal, -1.0, 1.0)
    pcm = np.round(pcm * 32_767.0).astype("<i2")

    with wave.open(str(path), "wb") as wav_file:
        wav_file.setnchannels(1)
        wav_file.setsampwidth(2)
        wav_file.setframerate(SAMPLE_RATE)
        wav_file.writeframes(pcm.tobytes())


def _make_sword_swing() -> np.ndarray:
    # A compact, readable fantasy slash: broad air first, a crisp blade edge at
    # the centre of the arc, then a very short low-mid wake. There is no pitched
    # frequency sweep, which keeps the result away from a laser-like character.
    duration = 0.34
    sample_count = int(duration * SAMPLE_RATE)
    time = np.arange(sample_count, dtype=np.float64) / SAMPLE_RATE
    progress = time / duration
    rng = np.random.default_rng(0x5A1A52)

    arc_envelope = (
        _smoothstep(0.006, 0.048, time)
        * np.exp(-np.power((time - 0.095) / 0.135, 2.0))
        * (1.0 - _smoothstep(0.255, duration, time))
    )
    moving_high_cutoff = 8_800.0 - 7_150.0 * _smoothstep(
        0.035, 0.285, time
    )
    air = _unit_rms(
        _band_pass(
            rng.normal(0.0, 1.0, sample_count),
            240.0,
            moving_high_cutoff,
        )
    )

    edge_envelope = (
        _smoothstep(0.015, 0.045, time)
        * np.exp(-np.power((time - 0.073) / 0.058, 2.0))
    )
    edge = _unit_rms(
        _band_pass(rng.normal(0.0, 1.0, sample_count), 1_650.0, 10_200.0)
    )

    wake_envelope = (
        _smoothstep(0.035, 0.080, time)
        * np.exp(-np.power((time - 0.135) / 0.115, 2.0))
        * (1.0 - _smoothstep(0.250, duration, time))
    )
    wake = _unit_rms(
        _band_pass(rng.normal(0.0, 1.0, sample_count), 105.0, 1_750.0)
    )

    # A tiny unpitched snap makes the blade cross the centre of its arc cleanly.
    snap = _unit_rms(
        _band_pass(rng.normal(0.0, 1.0, sample_count), 620.0, 6_200.0)
    )
    snap *= np.exp(-np.power((time - 0.061) / 0.009, 2.0))

    # Extremely short fixed partials read as a blade glint rather than a tone.
    glint_start = 0.052
    glint_time = np.maximum(0.0, time - glint_start)
    glint_mask = (time >= glint_start).astype(np.float64)
    glint = (
        np.sin(2.0 * math.pi * 2_630.0 * glint_time + 0.4)
        + 0.57 * np.sin(2.0 * math.pi * 4_170.0 * glint_time + 1.7)
        + 0.31 * np.sin(2.0 * math.pi * 6_310.0 * glint_time + 2.4)
    )
    glint *= glint_mask * np.exp(-glint_time * 92.0)

    signal = (
        0.51 * air * arc_envelope
        + 0.135 * edge * edge_envelope
        + 0.26 * wake * wake_envelope
        + 0.10 * snap
        + 0.012 * glint
    )
    return _normalise(signal, peak=0.86)


def _make_enemy_impact() -> np.ndarray:
    # A sword bite plus a compact, non-resonant body thud. The old version used
    # several ringing partials and reflections; removing those prevents the
    # characteristic empty-container sound.
    duration = 0.26
    sample_count = int(duration * SAMPLE_RATE)
    time = np.arange(sample_count, dtype=np.float64) / SAMPLE_RATE
    rng = np.random.default_rng(0xE11E17)

    crack = _unit_rms(
        _band_pass(rng.normal(0.0, 1.0, sample_count), 480.0, 5_800.0)
    )
    crack_envelope = (1.0 - np.exp(-time * 2_200.0)) * np.exp(-time * 72.0)

    body = _unit_rms(
        _band_pass(rng.normal(0.0, 1.0, sample_count), 45.0, 1_050.0)
    )
    body_envelope = (1.0 - np.exp(-time * 850.0)) * np.exp(-time * 30.0)

    bite = _unit_rms(
        _band_pass(rng.normal(0.0, 1.0, sample_count), 760.0, 4_450.0)
    )
    bite_envelope = (
        _smoothstep(0.001, 0.009, time)
        * np.exp(-np.power((time - 0.018) / 0.034, 2.0))
    )

    # Several damped, noisy micro-impacts create a dense cut/crunch texture.
    texture = _unit_rms(
        _band_pass(rng.normal(0.0, 1.0, sample_count), 190.0, 2_150.0)
    )
    texture_envelope = np.zeros_like(time)
    for start, gain, decay in (
        (0.004, 1.00, 105.0),
        (0.011, 0.68, 120.0),
        (0.021, 0.43, 135.0),
        (0.034, 0.25, 150.0),
    ):
        local_time = np.maximum(0.0, time - start)
        texture_envelope += (
            gain
            * (time >= start).astype(np.float64)
            * (1.0 - np.exp(-local_time * 1_700.0))
            * np.exp(-local_time * decay)
        )

    # A very short falling thump supplies weight, but dies before it can ring.
    thud_frequency = 142.0 - 58.0 * _smoothstep(0.0, 0.045, time)
    thud = np.sin(_phase_from_frequency(thud_frequency))
    thud *= (1.0 - np.exp(-time * 650.0)) * np.exp(-time * 47.0)

    signal = (
        0.255 * crack * crack_envelope
        + 0.49 * body * body_envelope
        + 0.22 * bite * bite_envelope
        + 0.22 * texture * texture_envelope
        + 0.15 * thud
    )
    return _normalise(signal, peak=0.88)


def main() -> None:
    outputs = {
        "Sword_Swing_Fantasy_01.wav": _make_sword_swing(),
        "Sword_Hit_Enemy_01.wav": _make_enemy_impact(),
    }

    for filename, signal in outputs.items():
        output_path = OUTPUT_DIRECTORY / filename
        _write_wav(output_path, signal)
        rms = float(np.sqrt(np.mean(np.square(signal))))
        peak = float(np.max(np.abs(signal)))
        print(
            f"{output_path}: {len(signal) / SAMPLE_RATE:.3f}s, "
            f"peak={20.0 * math.log10(peak):.2f} dBFS, "
            f"RMS={20.0 * math.log10(rms):.2f} dBFS"
        )


if __name__ == "__main__":
    main()
