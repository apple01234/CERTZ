#!/usr/bin/env python3
"""
Generates Undertale-inspired emotional leitmotif soundtrack (.ogg) and
character voice blip / save-star chime SFX for SERTZ (CERTZ).
All tracks share the "Lilac Pendant" 8-bar leitmotif across different moods
and wrap reverb seamlessly across loop boundaries.
"""
import math
import os
import subprocess
import tempfile
import wave
import numpy as np

SR = 44100
OUT_DIR = os.path.join(os.path.dirname(__file__), "../../godot/assets/audio")
os.makedirs(OUT_DIR, exist_ok=True)


def midi_to_hz(m: float) -> float:
    return 440.0 * (2.0 ** ((m - 69.0) / 12.0))


def simple_lowpass(sig: np.ndarray, cutoff_hz: float) -> np.ndarray:
    rc = 1.0 / (2.0 * math.pi * cutoff_hz)
    dt = 1.0 / SR
    alpha = dt / (rc + dt)
    out = np.empty_like(sig)
    y = 0.0
    for i in range(len(sig)):
        y += alpha * (sig[i] - y)
        out[i] = y
    return out


def add_loop_reverb(stereo: np.ndarray, mix: float = 0.28) -> np.ndarray:
    """Circular multi-tap delay reverb that wraps seamlessly across the loop."""
    n = stereo.shape[0]
    wet = np.zeros_like(stereo)
    taps = [
        (0.037, 0.38, 0.12),
        (0.061, 0.14, 0.34),
        (0.097, 0.26, 0.19),
        (0.149, 0.16, 0.24),
        (0.211, 0.18, 0.14),
        (0.283, 0.11, 0.15),
    ]
    for delay_s, gl, gr in taps:
        d = int(delay_s * SR) % n
        rolled = np.roll(stereo, d, axis=0)
        wet[:, 0] += rolled[:, 0] * gl + rolled[:, 1] * (gr * 0.45)
        wet[:, 1] += rolled[:, 1] * gr + rolled[:, 0] * (gl * 0.45)
    # Soften reverb highs
    wet[:, 0] = simple_lowpass(wet[:, 0], 3400.0)
    wet[:, 1] = simple_lowpass(wet[:, 1], 3400.0)
    return stereo * (1.0 - mix * 0.4) + wet * mix


def synth_note(inst: str, midi: float, dur: float, vel: float = 0.7) -> np.ndarray:
    n = max(1, int(dur * SR))
    t = np.arange(n, dtype=np.float64) / SR
    f = midi_to_hz(midi)

    if inst == "musicbox":
        # Warm celesta / music-box bell (His Theme / Memory vibe)
        env = np.minimum(1.0, t / 0.006) * np.exp(-t * 3.8)
        w = (
            1.00 * np.sin(2 * math.pi * f * t)
            + 0.35 * np.sin(2 * math.pi * f * 2.0 * t) * np.exp(-t * 5.0)
            + 0.14 * np.sin(2 * math.pi * f * 3.0 * t) * np.exp(-t * 8.0)
            + 0.06 * np.sin(2 * math.pi * f * 5.0 * t) * np.exp(-t * 14.0)
        )
        return (w * env * vel * 0.34).astype(np.float64)

    if inst == "piano":
        # Soft felt piano (Once Upon a Time / Undertale vibe)
        env = np.minimum(1.0, t / 0.010) * np.exp(-t * 2.1)
        rel = np.clip((dur - t) / 0.06, 0.0, 1.0)
        w = (
            1.00 * np.sin(2 * math.pi * f * t)
            + 0.42 * np.sin(2 * math.pi * f * 2.0 * t) * np.exp(-t * 2.8)
            + 0.16 * np.sin(2 * math.pi * f * 3.0 * t) * np.exp(-t * 4.5)
            + 0.05 * np.sin(2 * math.pi * f * 4.0 * t) * np.exp(-t * 7.0)
        )
        return (w * env * rel * vel * 0.30).astype(np.float64)

    if inst == "guitar":
        # Warm acoustic/harp pluck (Home / Snowdin vibe)
        env = np.minimum(1.0, t / 0.008) * np.exp(-t * 2.9)
        rel = np.clip((dur - t) / 0.05, 0.0, 1.0)
        w = (
            1.00 * np.sin(2 * math.pi * f * t)
            + 0.48 * np.sin(2 * math.pi * f * 2.0 * t) * np.exp(-t * 3.5)
            + 0.22 * np.sin(2 * math.pi * f * 3.0 * t) * np.exp(-t * 5.5)
            + 0.09 * np.sin(2 * math.pi * f * 4.0 * t) * np.exp(-t * 8.0)
        )
        return (w * env * rel * vel * 0.28).astype(np.float64)

    if inst == "chip_lead":
        # Warm Undertale pulse/square lead with gentle vibrato
        vib = 1.0 + 0.0045 * np.sin(2 * math.pi * 5.2 * t) * np.clip((t - 0.08) / 0.15, 0.0, 1.0)
        phase = np.cumsum(2 * math.pi * f * vib / SR)
        # Softened 25% pulse wave (bandlimited via first 5 harmonics)
        w = (
            np.sin(phase)
            + 0.55 * np.sin(2 * phase)
            + 0.32 * np.sin(3 * phase)
            + 0.16 * np.sin(5 * phase)
        ) / 1.45
        env = np.minimum(1.0, t / 0.012) * np.exp(-t * 0.85)
        rel = np.clip((dur - t) / 0.035, 0.0, 1.0)
        return (w * env * rel * vel * 0.24).astype(np.float64)

    if inst == "chip_arp":
        # Crisp chiptune arpeggio pulse
        phase = 2 * math.pi * f * t
        w = (np.sin(phase) + 0.45 * np.sin(2 * phase) + 0.22 * np.sin(3 * phase)) / 1.3
        env = np.minimum(1.0, t / 0.005) * np.exp(-t * 5.5)
        rel = np.clip((dur - t) / 0.02, 0.0, 1.0)
        return (w * env * rel * vel * 0.16).astype(np.float64)

    if inst == "tri_bass":
        # Classic NES triangle bass (warm, rounded)
        phase = 2 * math.pi * f * t
        w = (2.0 / math.pi) * np.arcsin(np.sin(phase)) + 0.25 * np.sin(phase)
        env = np.minimum(1.0, t / 0.012) * np.exp(-t * 0.65)
        rel = np.clip((dur - t) / 0.04, 0.0, 1.0)
        return (w * env * rel * vel * 0.30).astype(np.float64)

    if inst == "pad":
        # Lush warm emotional string/choir pad
        detune1 = np.sin(2 * math.pi * f * 1.003 * t)
        detune2 = np.sin(2 * math.pi * f * 0.997 * t)
        octv = 0.28 * np.sin(2 * math.pi * f * 2.0 * t)
        w = (detune1 + detune2) * 0.5 + octv
        att = np.clip(t / 0.35, 0.0, 1.0)
        rel = np.clip((dur - t) / 0.35, 0.0, 1.0)
        return (w * att * rel * vel * 0.17).astype(np.float64)

    if inst == "boss_lead":
        # Expressive driving chiptune/sawtooth lead for boss fights
        vib = 1.0 + 0.006 * np.sin(2 * math.pi * 6.0 * t) * np.clip((t - 0.06) / 0.12, 0.0, 1.0)
        phase = np.cumsum(2 * math.pi * f * vib / SR)
        w = (
            np.sin(phase)
            + 0.50 * np.sin(2 * phase)
            + 0.33 * np.sin(3 * phase)
            + 0.25 * np.sin(4 * phase)
            + 0.18 * np.sin(5 * phase)
        ) / 1.55
        env = np.minimum(1.0, t / 0.008) * np.exp(-t * 0.75)
        rel = np.clip((dur - t) / 0.025, 0.0, 1.0)
        return (w * env * rel * vel * 0.25).astype(np.float64)

    if inst == "kick":
        f_env = 125.0 * np.exp(-t * 28.0) + 42.0
        phase = np.cumsum(2 * math.pi * f_env / SR)
        env = np.exp(-t * 14.0)
        return (np.sin(phase) * env * vel * 0.38).astype(np.float64)

    if inst == "snare":
        rng = np.random.default_rng(1337 + int(midi))
        noise = rng.uniform(-1.0, 1.0, n)
        body = np.sin(2 * math.pi * 185.0 * t) * np.exp(-t * 22.0)
        env = np.exp(-t * 18.0)
        return ((noise * 0.55 + body * 0.45) * env * vel * 0.22).astype(np.float64)

    if inst == "hat":
        rng = np.random.default_rng(4242 + int(midi))
        noise = rng.uniform(-1.0, 1.0, n)
        # Simple highpass via diff
        hp = np.diff(noise, prepend=0.0)
        env = np.exp(-t * 48.0)
        return (hp * env * vel * 0.11).astype(np.float64)

    return np.zeros(n, dtype=np.float64)


class TrackBuilder:
    def __init__(self, bpm: float, total_beats: float):
        self.bpm = bpm
        self.beat_sec = 60.0 / bpm
        self.total_sec = total_beats * self.beat_sec
        self.n = int(round(self.total_sec * SR))
        self.buf = np.zeros((self.n, 2), dtype=np.float64)

    def add(self, inst: str, midi: float, beat: float, dur_beats: float, vel: float = 0.7, pan: float = 0.0):
        start = int(round(beat * self.beat_sec * SR)) % self.n
        sig = synth_note(inst, midi, dur_beats * self.beat_sec, vel)
        gl = math.cos((pan + 1.0) * math.pi / 4.0)
        gr = math.sin((pan + 1.0) * math.pi / 4.0)
        end = start + len(sig)
        if end <= self.n:
            self.buf[start:end, 0] += sig * gl
            self.buf[start:end, 1] += sig * gr
        else:
            first = self.n - start
            self.buf[start:, 0] += sig[:first] * gl
            self.buf[start:, 1] += sig[:first] * gr
            rem = len(sig) - first
            # Wrap tail seamlessly to start of loop
            self.buf[:rem, 0] += sig[first:] * gl
            self.buf[:rem, 1] += sig[first:] * gr

    def render(self, reverb_mix: float = 0.28, target_peak: float = 0.86) -> np.ndarray:
        out = add_loop_reverb(self.buf, mix=reverb_mix)
        peak = np.max(np.abs(out)) + 1e-9
        if peak > target_peak:
            out = out * (target_peak / peak)
        # Gentle soft limiter
        out = np.tanh(out * 1.08) / math.tanh(1.08) * target_peak
        return out


def save_ogg(filename: str, stereo: np.ndarray, quality: str = "4"):
    out_path = os.path.join(OUT_DIR, filename)
    pcm = np.clip(stereo * 32767.0, -32768, 32767).astype(np.int16)
    with tempfile.NamedTemporaryFile(suffix=".wav", delete=False) as tf:
        wav_path = tf.name
    try:
        with wave.open(wav_path, "wb") as wf:
            wf.setnchannels(2 if pcm.ndim == 2 else 1)
            wf.setsampwidth(2)
            wf.setframerate(SR)
            wf.writeframes(pcm.tobytes())
        subprocess.run(
            ["ffmpeg", "-y", "-loglevel", "error", "-i", wav_path, "-c:a", "libvorbis", "-q:a", quality, out_path],
            check=True,
        )
    finally:
        if os.path.exists(wav_path):
            os.remove(wav_path)
    print(f"Wrote {filename} ({os.path.getsize(out_path) / 1024:.1f} KB)")


# ---------------------------------------------------------------------------
# Shared "Lilac Pendant" Leitmotif (F major / D minor)
# Motif intervals: F4 - C5 - A4 - G4 | F4 - G4 - A4 - D5 - C5 ...
# ---------------------------------------------------------------------------

def build_title_bgm():
    """Once Upon a Lilac: tender music-box & felt piano (86 BPM, 32 beats)."""
    tb = TrackBuilder(bpm=86, total_beats=32)
    chords = [
        (0,  [53, 57, 60, 64]),  # Fmaj7
        (4,  [52, 55, 59, 64]),  # Em7
        (8,  [50, 53, 57, 60]),  # Dm7
        (12, [48, 52, 55, 60]),  # C
        (16, [46, 50, 53, 57]),  # Bbmaj7
        (20, [45, 48, 52, 57]),  # Am7
        (24, [43, 46, 50, 53]),  # Gm7
        (28, [48, 52, 55, 58]),  # C7
    ]
    for b, notes in chords:
        tb.add("pad", notes[0], b, 4.0, 0.50, -0.15)
        tb.add("pad", notes[2], b, 4.0, 0.40, 0.15)
        for i, n in enumerate(notes):
            tb.add("piano", n, b + i * 0.5, 2.2, 0.52, -0.1 + i * 0.07)
            tb.add("piano", n + 12, b + 2.0 + i * 0.5, 1.5, 0.36, 0.1 - i * 0.05)

    melody = [
        # Bar 1-4: Lilac leitmotif
        (0.0, 65, 1.0, 0.78), (1.0, 72, 1.5, 0.85), (2.5, 69, 0.5, 0.72), (3.0, 67, 1.0, 0.76),
        (4.0, 64, 1.5, 0.78), (5.5, 67, 0.5, 0.72), (6.0, 72, 2.0, 0.84),
        (8.0, 69, 1.0, 0.80), (9.0, 74, 1.5, 0.86), (10.5, 72, 0.5, 0.74), (11.0, 69, 1.0, 0.76),
        (12.0, 67, 3.0, 0.80), (15.0, 65, 1.0, 0.70),
        # Bar 5-8: Emotional lift & gentle resolution
        (16.0, 70, 1.0, 0.82), (17.0, 74, 1.5, 0.88), (18.5, 72, 0.5, 0.76), (19.0, 69, 1.0, 0.78),
        (20.0, 72, 1.5, 0.82), (21.5, 69, 0.5, 0.74), (22.0, 64, 2.0, 0.78),
        (24.0, 67, 1.0, 0.78), (25.0, 69, 1.0, 0.80), (26.0, 70, 1.0, 0.82), (27.0, 69, 1.0, 0.76),
        (28.0, 67, 2.5, 0.78), (30.5, 64, 1.5, 0.70),
    ]
    for b, m, d, v in melody:
        tb.add("musicbox", m + 12, b, d + 0.5, v * 0.78, 0.12)
        tb.add("piano", m, b, d + 0.4, v * 0.65, -0.08)

    save_ogg("bgm_ut_title.ogg", tb.render(reverb_mix=0.36))


def build_village_bgm():
    """Home of the Pendant: warm acoustic guitar & mellow melody (96 BPM, 32 beats)."""
    tb = TrackBuilder(bpm=96, total_beats=32)
    prog = [
        (0,  41, [53, 57, 60, 65]),  # F
        (4,  48, [52, 55, 60, 64]),  # C/E
        (8,  50, [50, 57, 60, 65]),  # Dm7
        (12, 46, [50, 53, 58, 62]),  # Bb
        (16, 41, [53, 57, 60, 65]),  # F
        (20, 45, [52, 57, 60, 64]),  # Am7
        (24, 43, [50, 55, 58, 62]),  # Gm7
        (28, 48, [52, 55, 58, 64]),  # C7
    ]
    for b, bass, arp in prog:
        tb.add("tri_bass", bass, b, 2.0, 0.62, -0.05)
        tb.add("tri_bass", bass + 7, b + 2.0, 1.8, 0.48, -0.05)
        for step in range(8):
            note = arp[step % len(arp)]
            tb.add("guitar", note, b + step * 0.5, 0.9, 0.52 if step % 2 == 0 else 0.38, -0.22 + (step % 4) * 0.14)

    melody = [
        (0.0, 69, 1.5, 0.76), (1.5, 72, 0.5, 0.70), (2.0, 74, 1.0, 0.80), (3.0, 72, 1.0, 0.74),
        (4.0, 67, 1.5, 0.74), (5.5, 69, 0.5, 0.68), (6.0, 72, 2.0, 0.78),
        (8.0, 65, 1.0, 0.74), (9.0, 69, 1.0, 0.76), (10.0, 72, 1.5, 0.80), (11.5, 69, 0.5, 0.70),
        (12.0, 70, 2.0, 0.78), (14.0, 69, 1.0, 0.72), (15.0, 67, 1.0, 0.70),
        (16.0, 65, 1.0, 0.76), (17.0, 72, 1.5, 0.82), (18.5, 69, 0.5, 0.72), (19.0, 67, 1.0, 0.74),
        (20.0, 64, 1.5, 0.74), (21.5, 67, 0.5, 0.68), (22.0, 69, 2.0, 0.78),
        (24.0, 67, 1.0, 0.76), (25.0, 69, 1.0, 0.78), (26.0, 70, 1.0, 0.80), (27.0, 72, 1.0, 0.82),
        (28.0, 67, 2.5, 0.76), (30.5, 69, 1.5, 0.70),
    ]
    for b, m, d, v in melody:
        tb.add("piano", m, b, d + 0.25, v * 0.76, 0.14)
        tb.add("musicbox", m + 12, b, d + 0.35, v * 0.42, 0.22)

    save_ogg("bgm_ut_village.ogg", tb.render(reverb_mix=0.28))


def build_ruins_bgm():
    """Echoes of the Lilac Meadow: Undertale Ruins-style chiptune waltz/march (118 BPM, 32 beats)."""
    tb = TrackBuilder(bpm=118, total_beats=32)
    prog = [
        (0,  50, [62, 65, 69, 72]),  # Dm7
        (4,  46, [58, 62, 65, 69]),  # Bbmaj7
        (8,  48, [60, 64, 67, 72]),  # C
        (12, 45, [57, 60, 64, 69]),  # Am
        (16, 46, [58, 62, 65, 70]),  # Bb
        (20, 48, [60, 64, 67, 72]),  # C
        (24, 50, [62, 65, 69, 74]),  # Dm
        (28, 45, [57, 61, 64, 69]),  # A7
    ]
    for b, bass, arp in prog:
        tb.add("tri_bass", bass, b, 1.0, 0.74, 0.0)
        tb.add("tri_bass", bass + 12, b + 1.0, 0.8, 0.55, 0.0)
        tb.add("tri_bass", bass, b + 2.0, 1.0, 0.70, 0.0)
        tb.add("tri_bass", bass + 7, b + 3.0, 0.8, 0.58, 0.0)
        for step in range(8):
            tb.add("chip_arp", arp[step % 4], b + step * 0.5, 0.45, 0.48, -0.28 if step % 2 == 0 else 0.28)

    melody = [
        (0.0, 69, 0.75, 0.80), (0.75, 74, 0.75, 0.84), (1.5, 72, 0.5, 0.74), (2.0, 69, 1.0, 0.78), (3.0, 67, 1.0, 0.74),
        (4.0, 65, 1.5, 0.80), (5.5, 67, 0.5, 0.72), (6.0, 69, 2.0, 0.84),
        (8.0, 67, 0.75, 0.78), (8.75, 72, 0.75, 0.84), (9.5, 71, 0.5, 0.74), (10.0, 67, 1.0, 0.76), (11.0, 64, 1.0, 0.74),
        (12.0, 69, 2.5, 0.82), (14.5, 67, 0.5, 0.72), (15.0, 65, 1.0, 0.74),
        (16.0, 70, 1.0, 0.84), (17.0, 74, 1.0, 0.86), (18.0, 72, 1.0, 0.80), (19.0, 70, 1.0, 0.78),
        (20.0, 72, 1.5, 0.84), (21.5, 74, 0.5, 0.78), (22.0, 76, 2.0, 0.86),
        (24.0, 74, 1.0, 0.84), (25.0, 72, 1.0, 0.80), (26.0, 69, 1.0, 0.78), (27.0, 65, 1.0, 0.74),
        (28.0, 69, 2.0, 0.82), (30.0, 67, 1.0, 0.76), (31.0, 64, 1.0, 0.72),
    ]
    for b, m, d, v in melody:
        tb.add("chip_lead", m, b, d, v, 0.08)

    save_ogg("bgm_ut_ruins.ogg", tb.render(reverb_mix=0.26))


def build_waterfall_bgm():
    """Starlight Corridor: ethereal Waterfall/Quiet Water celesta & pads (92 BPM, 32 beats)."""
    tb = TrackBuilder(bpm=92, total_beats=32)
    prog = [
        (0,  45, [57, 60, 64, 67, 72]),  # Am7
        (4,  41, [53, 57, 60, 64, 69]),  # Fmaj7
        (8,  48, [55, 60, 64, 67, 72]),  # C
        (12, 43, [55, 59, 62, 67, 71]),  # G
        (16, 45, [57, 60, 64, 69, 72]),  # Am
        (20, 41, [53, 57, 60, 65, 69]),  # F
        (24, 50, [53, 57, 62, 65, 69]),  # Dm
        (28, 40, [52, 56, 59, 64, 68]),  # E
    ]
    for b, bass, notes in prog:
        tb.add("pad", bass, b, 4.0, 0.62, -0.2)
        tb.add("pad", notes[1], b, 4.0, 0.45, 0.2)
        tb.add("tri_bass", bass, b, 3.8, 0.50, 0.0)
        for step in range(8):
            m = notes[step % len(notes)] + (12 if step >= 4 else 0)
            tb.add("musicbox", m, b + step * 0.5, 1.2, 0.46, -0.35 + (step / 7.0) * 0.70)

    melody = [
        (0.0, 76, 2.0, 0.78), (2.0, 72, 1.0, 0.72), (3.0, 74, 1.0, 0.74),
        (4.0, 72, 2.5, 0.80), (6.5, 69, 1.5, 0.70),
        (8.0, 72, 1.5, 0.78), (9.5, 76, 0.5, 0.74), (10.0, 79, 2.0, 0.84),
        (12.0, 74, 3.0, 0.78), (15.0, 71, 1.0, 0.68),
        (16.0, 76, 1.5, 0.82), (17.5, 79, 0.5, 0.76), (18.0, 81, 2.0, 0.86),
        (20.0, 76, 1.5, 0.80), (21.5, 74, 0.5, 0.74), (22.0, 72, 2.0, 0.78),
        (24.0, 74, 1.5, 0.80), (25.5, 72, 0.5, 0.74), (26.0, 69, 2.0, 0.76),
        (28.0, 71, 2.5, 0.80), (30.5, 76, 1.5, 0.74),
    ]
    for b, m, d, v in melody:
        tb.add("piano", m, b, d + 0.5, v * 0.76, 0.0)
        tb.add("musicbox", m, b, d + 0.6, v * 0.50, -0.15)

    save_ogg("bgm_ut_waterfall.ogg", tb.render(reverb_mix=0.40))


def build_boss_bgm():
    """Determination of the Blade: driving emotional Undertale boss theme (148 BPM, 32 beats)."""
    tb = TrackBuilder(bpm=148, total_beats=32)
    prog = [
        (0,  50, [62, 65, 69, 74]),  # Dm
        (4,  46, [58, 62, 65, 70]),  # Bb
        (8,  48, [60, 64, 67, 72]),  # C
        (12, 45, [57, 61, 64, 69]),  # A7
        (16, 46, [58, 62, 65, 70]),  # Bb
        (20, 48, [60, 64, 67, 72]),  # C
        (24, 50, [62, 65, 69, 74]),  # Dm
        (28, 45, [57, 61, 64, 69]),  # A7
    ]
    for b, bass, arp in prog:
        # Driving 8th-note bass
        for s in range(8):
            note = bass if s % 2 == 0 else bass + 12
            tb.add("tri_bass", note, b + s * 0.5, 0.44, 0.82 if s % 2 == 0 else 0.58, 0.0)
        # Rapid 16th-note chiptune arpeggios
        for s in range(16):
            tb.add("chip_arp", arp[s % 4], b + s * 0.25, 0.22, 0.52, -0.35 if s % 2 == 0 else 0.35)
        # Drums
        for beat_off in range(4):
            t_b = b + beat_off
            if beat_off in (0, 2):
                tb.add("kick", 36, t_b, 0.25, 0.85, 0.0)
            if beat_off in (1, 3):
                tb.add("snare", 38 + beat_off, t_b, 0.22, 0.78, 0.05)
            tb.add("hat", 42 + beat_off, t_b, 0.12, 0.55, -0.15)
            tb.add("hat", 46 + beat_off, t_b + 0.5, 0.12, 0.45, 0.15)

    melody = [
        # Urgent heroic statement of Lilac leitmotif
        (0.0, 74, 0.75, 0.90), (0.75, 77, 0.75, 0.92), (1.5, 76, 0.5, 0.84), (2.0, 74, 1.0, 0.88), (3.0, 72, 1.0, 0.84),
        (4.0, 70, 1.0, 0.88), (5.0, 74, 1.0, 0.90), (6.0, 72, 1.0, 0.86), (7.0, 69, 1.0, 0.82),
        (8.0, 72, 0.75, 0.88), (8.75, 76, 0.75, 0.92), (9.5, 74, 0.5, 0.84), (10.0, 72, 1.0, 0.86), (11.0, 67, 1.0, 0.82),
        (12.0, 69, 2.0, 0.90), (14.0, 73, 1.0, 0.88), (15.0, 76, 1.0, 0.92),
        # Soaring emotional chorus (Hopes and Dreams feel)
        (16.0, 77, 1.5, 0.94), (17.5, 76, 0.5, 0.86), (18.0, 74, 1.0, 0.90), (19.0, 77, 1.0, 0.92),
        (20.0, 79, 1.5, 0.95), (21.5, 77, 0.5, 0.86), (22.0, 76, 2.0, 0.92),
        (24.0, 81, 1.0, 0.96), (25.0, 79, 1.0, 0.92), (26.0, 77, 1.0, 0.90), (27.0, 74, 1.0, 0.88),
        (28.0, 76, 2.0, 0.92), (30.0, 73, 1.0, 0.86), (31.0, 69, 1.0, 0.84),
    ]
    for b, m, d, v in melody:
        tb.add("boss_lead", m, b, d, v, 0.06)
        tb.add("piano", m - 12, b, d + 0.2, v * 0.45, -0.10)

    save_ogg("bgm_ut_boss.ogg", tb.render(reverb_mix=0.22))


def build_sfx():
    """Undertale-style dialogue voice blips & golden Save Star chime."""
    def make_blip(freq: float, wave_kind: str, dur: float = 0.052) -> np.ndarray:
        n = int(dur * SR)
        t = np.arange(n, dtype=np.float64) / SR
        env = np.minimum(1.0, t / 0.004) * np.exp(-t * 28.0)
        if wave_kind == "soft":
            w = np.sin(2 * math.pi * freq * t) + 0.25 * np.sin(4 * math.pi * freq * t)
        elif wave_kind == "warm":
            w = (2.0 / math.pi) * np.arcsin(np.sin(2 * math.pi * freq * t)) + 0.3 * np.sin(2 * math.pi * freq * t)
        elif wave_kind == "deep":
            w = np.sign(np.sin(2 * math.pi * freq * t)) * 0.55 + np.sin(2 * math.pi * freq * t) * 0.45
            w = simple_lowpass(w, 1200.0)
        else:  # astral
            w = np.sin(2 * math.pi * freq * t) + 0.45 * np.sin(2 * math.pi * freq * 2.5 * t)
        mono = w * env * 0.55
        return np.stack([mono, mono], axis=-1)

    save_ogg("sfx_voice_soft.ogg", make_blip(540.0, "soft"), quality="3")
    save_ogg("sfx_voice_warm.ogg", make_blip(340.0, "warm"), quality="3")
    save_ogg("sfx_voice_deep.ogg", make_blip(175.0, "deep"), quality="3")
    save_ogg("sfx_voice_astral.ogg", make_blip(740.0, "astral"), quality="3")

    # Classic shimmering 3-note ascending Save Star chime (F5 -> A5 -> C6 -> F6)
    dur = 0.95
    n = int(dur * SR)
    buf = np.zeros((n, 2), dtype=np.float64)
    notes = [(0.00, 77, 0.55), (0.09, 81, 0.55), (0.18, 84, 0.65), (0.28, 89, 0.62)]
    for start_s, midi, ndur in notes:
        s = int(start_s * SR)
        sig = synth_note("musicbox", midi, ndur, 0.95)
        e = min(n, s + len(sig))
        buf[s:e, 0] += sig[: e - s]
        buf[s:e, 1] += sig[: e - s]
    buf = add_loop_reverb(buf, mix=0.32)
    peak = np.max(np.abs(buf)) + 1e-9
    buf = buf / peak * 0.85
    save_ogg("sfx_save_star.ogg", buf, quality="4")


if __name__ == "__main__":
    build_title_bgm()
    build_village_bgm()
    build_ruins_bgm()
    build_waterfall_bgm()
    build_boss_bgm()
    build_sfx()
    print("ALL_UNDERTALE_AUDIO_OK")
