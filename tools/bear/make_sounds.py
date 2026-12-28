#!/usr/bin/env python3
"""Makes the bear's own sounds from nothing but numbers: a throat (pulses that are never quite even) and a mouth (filters).
  make_sounds.py <output folder>     writes bear-roar.wav, bear-growl.wav, bear-snarl.wav
Needs: numpy scipy. Always makes the same sounds."""
import os, sys, wave
import numpy as np
from scipy.signal import butter, iirpeak, lfilter, sosfilt

RATE = 22050
rng = np.random.default_rng(11)


def wander(n, slow, much):
    """Slow random movement around 0."""
    points = rng.normal(0, 1, max(4, int(n / RATE * slow) + 3))
    return much * np.interp(np.linspace(0, len(points) - 1, n), np.arange(len(points)), points)


def curve(n, *points):
    """A line through (part of the time, value)."""
    x, y = zip(*points)
    return np.interp(np.linspace(0, 1, n), x, y)


def voice(seconds, pitch, loud, mouth, rough, breath):
    n = int(seconds * RATE)
    hertz = curve(n, *pitch) * (1 + wander(n, 9, 0.05) + wander(n, 45, 0.05))
    phase = np.cumsum(hertz) / RATE
    # Each pulse opens slowly and closes at once. Every second one is weaker: that is the rattle in a big animal's throat.
    part = phase % 1
    pulse = np.where(part < 0.6, np.sin(np.pi * part / 0.6) ** 2 * part, -0.35 * np.exp(-(part - 0.6) * 22))
    beat = 1 - rough * (np.floor(phase) % 2) * (0.7 + wander(n, 6, 0.25))
    source = pulse * beat * (1 + wander(n, 60, 0.25))
    air = sosfilt(butter(2, [180, 3800], "band", fs=RATE, output="sos"), rng.normal(0, 1, n))
    source = source - source.mean() + breath * air * (0.35 + np.clip(pulse * 1.6, 0, 1))
    # The mouth opens: every filter runs twice, closed and open, and one fades into the other.
    opened = curve(n, *mouth)
    sound = np.zeros(n)
    for shut, wide, width, strength in ((230, 400, 2.0, 1.7), (620, 950, 4.0, 0.8), (1500, 1750, 5.0, 0.4), (2600, 2900, 5.0, 0.18)):
        a, b = (lfilter(*iirpeak(f, width, fs=RATE), source) for f in (shut, wide))
        sound += strength * (a * (1 - opened) + b * opened)
    sound += 0.55 * sosfilt(butter(2, 170, "low", fs=RATE, output="sos"), source)  # The chest.
    sound *= curve(n, *loud)
    sound = np.tanh(2.2 * sound / np.percentile(np.abs(sound), 99))
    # The forest answers a little.
    for late, much in ((0.021, 0.22), (0.047, 0.14), (0.083, 0.08)):
        k = int(late * RATE)
        sound[k:] += much * sound[:-k]
    fade = min(n, int(0.03 * RATE))
    sound[-fade:] *= np.linspace(1, 0, fade)
    sound[:200] *= np.linspace(0, 1, 200)
    return 0.92 * sound / np.abs(sound).max()


SOUNDS = {
    "bear-roar": voice(2.6, ((0, 62), (0.16, 98), (0.45, 108), (0.75, 84), (1, 52)), ((0, 0), (0.08, 0.5), (0.2, 1), (0.62, 0.95), (0.85, 0.4), (1, 0)), ((0, 0), (0.22, 1), (0.65, 0.9), (1, 0.1)), 0.55, 0.5),
    "bear-growl": voice(1.9, ((0, 44), (0.4, 52), (1, 40)), ((0, 0), (0.15, 0.8), (0.6, 1), (1, 0)), ((0, 0), (0.5, 0.2), (1, 0)), 0.7, 0.25),
    "bear-snarl": voice(0.8, ((0, 85), (0.25, 128), (1, 70)), ((0, 0), (0.1, 1), (0.45, 0.8), (1, 0)), ((0, 0.2), (0.25, 1), (1, 0.3)), 0.45, 0.6),
}

for name, sound in SOUNDS.items():
    with wave.open(os.path.join(sys.argv[1], name + ".wav"), "wb") as out:
        out.setnchannels(1)
        out.setsampwidth(2)
        out.setframerate(RATE)
        out.writeframes((sound * 32767).astype("<i2").tobytes())
