"""
Pongal Village Rush — procedural audio (own work, no third-party samples).
Writes 16-bit mono WAVs into Assets/Audio/SFX and Assets/Audio/Music.

  python3 Audio/generate_audio.py

Everything is synthesised with numpy from oscillators, noise and envelopes, seeded so it is reproducible.
Style: Tamil village on Thai Pongal — wooden cart rumble, brass bells, sugarcane snaps, crowd cheers; a thavil-drum and
nadaswaram-style race tune in raga Mohanam (C D E G A), and a gentle veena-like menu loop. Evocative, not recordings of real instruments.
"""
import os, wave
import numpy as np

SR = 44100
ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "Audio")
rng = np.random.default_rng(42)


# ------------------------------------------------------------------ helpers
def t_axis(dur): return np.arange(int(SR * dur)) / SR

def sweep(f0, f1, dur, curve=1.0):
    """phase-accurate frequency sweep; returns phase array"""
    t = t_axis(dur); x = (t / dur) ** curve
    f = f0 + (f1 - f0) * x
    return 2 * np.pi * np.cumsum(f) / SR

def env(n, a=0.005, d=0.1, shape=4.0):
    """attack then exponential-ish decay over n samples"""
    t = np.arange(n) / SR
    att = np.clip(t / max(a, 1e-4), 0, 1)
    dec = np.exp(-np.maximum(t - a, 0) * shape / max(d, 1e-4))
    return att * dec

def adsr(n, a=0.01, d=0.08, s=0.6, r=0.1):
    e = np.full(n, s, dtype=float)
    na, nd, nr = int(a * SR), int(d * SR), int(r * SR)
    na = min(na, n); e[:na] = np.linspace(0, 1, na, endpoint=False)
    nd = min(nd, n - na); e[na:na + nd] = np.linspace(1, s, nd, endpoint=False)
    nr = min(nr, n); e[n - nr:] *= np.linspace(1, 0, nr)
    return e

def lowpass(x, cutoff):
    """one-pole low-pass (cutoff may be an array)"""
    cutoff = np.broadcast_to(np.asarray(cutoff, dtype=float), x.shape)
    a = 1 - np.exp(-2 * np.pi * cutoff / SR)
    y = np.empty_like(x); acc = 0.0
    for i in range(len(x)):
        acc += a[i] * (x[i] - acc); y[i] = acc
    return y

def highpass(x, cutoff): return x - lowpass(x, cutoff)

def noise(dur): return rng.uniform(-1, 1, int(SR * dur))

def square(phase, duty=0.5): return np.where((phase / (2 * np.pi)) % 1 < duty, 1.0, -1.0)

def tri(phase): return 2 * np.abs(2 * ((phase / (2 * np.pi)) % 1) - 1) - 1

def soft_clip(x, drive=1.5): return np.tanh(x * drive) / np.tanh(drive)

def norm(x, peak=0.9):
    m = np.max(np.abs(x)); return x * (peak / m) if m > 0 else x

def fade(x, ms_in=2, ms_out=8):
    x = x.copy(); a, b = int(SR * ms_in / 1000), int(SR * ms_out / 1000)
    if a: x[:a] *= np.linspace(0, 1, a)
    if b: x[-b:] *= np.linspace(1, 0, b)
    return x

def mix(*parts):
    n = max(len(p) for p in parts); out = np.zeros(n)
    for p in parts: out[:len(p)] += p
    return out

def place(buf, x, at):
    i = int(at * SR); j = min(len(buf), i + len(x)); buf[i:j] += x[:j - i]

def write(path, x, peak=0.9):
    x = norm(x, peak)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    data = (np.clip(x, -1, 1) * 32767).astype(np.int16)
    with wave.open(path, "wb") as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR); w.writeframes(data.tobytes())
    print(f"  {os.path.relpath(path, ROOT):34s} {len(x) / SR:5.2f} s")

def note_hz(n): return 440.0 * 2 ** ((n - 69) / 12)   # MIDI note -> Hz


# ------------------------------------------------------------------ SFX
def splash(d, bright=1.0, drops=10, seed=0):
    r = np.random.default_rng(seed)
    n = noise(d)
    body = lowpass(highpass(n, 250), np.linspace(5000 * bright, 900, len(n))) * env(len(n), 0.004, d * 0.55, 3)
    buf = body.copy()
    for k in range(drops):
        dd = 0.06; tt = t_axis(dd); f0 = r.uniform(900, 2200) * bright
        place(buf, np.sin(sweep(f0, f0 * 1.8, dd, 0.5)) * env(len(tt), 0.001, 0.04, 5) * r.uniform(0.1, 0.25), r.uniform(0.03, d * 0.8))
    return buf

def bell(hz, dur, vel=1.0):
    """small brass bell: inharmonic partials, long ring"""
    t = t_axis(dur)
    x = sum(a * np.sin(2 * np.pi * hz * m * t) * np.exp(-t * dcy) for m, a, dcy in [(1, 1, 3), (2.76, 0.5, 5), (5.4, 0.25, 8), (8.9, 0.12, 12)])
    return x * env(len(t), 0.001, dur, 1.5) * vel

def thud(hz=90, d=0.25):
    return np.sin(sweep(hz * 1.8, hz, d, 0.3)) * env(int(SR * d), 0.001, d * 0.6, 4) + lowpass(noise(d), 600) * env(int(SR * d), 0.001, 0.06, 5) * 0.5

def sfx():
    out = os.path.join(ROOT, "SFX")
    # cart rumble: seamless 2 s loop of wooden wheels on a dirt road (pitched by speed in game)
    d = 2.3; t = t_axis(d)
    clack = np.zeros(len(t)); r = np.random.default_rng(3)
    for k in range(int(d * 14)): place(clack, thud(r.uniform(110, 160), 0.05) * r.uniform(0.2, 0.45), k / 14 + r.uniform(0, 0.02))
    x = lowpass(noise(d), 350) * 0.6 + clack[:len(t)] * 0.7 + 0.15 * np.sin(2 * np.pi * 55 * t)
    xf = int(SR * 0.3); x[:xf] = x[:xf] * np.linspace(0, 1, xf) + x[-xf:] * np.linspace(1, 0, xf); x = x[:-xf]
    write(f"{out}/PV_Rumble.wav", x, 0.6)
    # boost: rising whoosh with a bright reed chirp
    d = 0.8; n = noise(d); t = t_axis(d)
    x = lowpass(highpass(n, 400), np.linspace(1200, 7000, len(n))) * env(len(n), 0.05, 0.6, 2.5)
    x += 0.35 * reed(sweep(500, 1100, d, 0.6), d) * env(len(n), 0.02, 0.5, 2.5)
    write(f"{out}/PV_Boost.wav", fade(x, 2, 60), 0.6)
    # sugarcane pick-up: a crisp snap + two rising chimes
    buf = np.zeros(int(SR * 0.6))
    place(buf, highpass(noise(0.03), 1500) * env(int(SR * 0.03), 0.0003, 0.012, 6), 0)
    place(buf, bell(note_hz(84), 0.4, 0.5), 0.03); place(buf, bell(note_hz(88), 0.45, 0.5), 0.1)
    write(f"{out}/PV_Pickup.wav", fade(buf, 0, 60), 0.6)
    # bump: wooden knock
    write(f"{out}/PV_Bump.wav", fade(mix(thud(80, 0.3), 0.4 * thud(180, 0.15))), 0.75)
    # hop: springy wooden "boing"
    d = 0.35; t = t_axis(d)
    x = np.sin(sweep(220, 520, d, 0.5) + 2 * np.sin(2 * np.pi * 14 * t)) * env(len(t), 0.005, 0.25, 3)
    write(f"{out}/PV_Hop.wav", fade(x), 0.5)
    # arch: a brass bell
    write(f"{out}/PV_Checkpoint.wav", fade(bell(note_hz(79), 1.2), 0, 120), 0.55)
    # lap: two bells
    buf = np.zeros(int(SR * 1.5)); place(buf, bell(note_hz(79), 1.0), 0); place(buf, bell(note_hz(84), 1.1), 0.18)
    write(f"{out}/PV_Lap.wav", fade(buf, 0, 150), 0.6)
    # splash into the pond
    write(f"{out}/PV_Splash.wav", fade(splash(0.8, 0.7, 16, 4), 0, 80), 0.75)
    # bullock cart bells (a jingle of small bells)
    buf = np.zeros(int(SR * 1.4)); r = np.random.default_rng(8)
    for k in range(10): place(buf, bell(r.uniform(1300, 1900), 0.5, 0.35), k * 0.11 + r.uniform(0, 0.03))
    write(f"{out}/PV_CartBells.wav", fade(buf, 0, 150), 0.45)
    # crowd cheer (festival crowd: swelling voices)
    d = 2.6; t = t_axis(d)
    crowd = lowpass(highpass(noise(d), 300), 2500) * (np.minimum(1, t / 0.3)) * np.exp(-np.maximum(t - 1.2, 0) * 1.5)
    r = np.random.default_rng(5); voices = np.zeros(len(t))
    for k in range(14):
        f0 = r.uniform(250, 520); st = r.uniform(0, 0.8); dd = r.uniform(0.6, 1.4)
        place(voices, lowpass(sum(np.sin(m * sweep(f0, f0 * r.uniform(1.05, 1.3), dd, 0.5)) / m for m in range(1, 5)), 1800) * adsr(int(SR * dd), 0.08, 0.1, 0.7, 0.3) * 0.12, st)
    write(f"{out}/PV_Cheer.wav", fade(crowd * 0.8 + voices, 5, 300), 0.7)
    # count: a thavil stroke; go: a thavil flourish + a held reed note
    write(f"{out}/PV_Count.wav", fade(mix(thavil(True) * 0.9, thavil(False) * 0.3)), 0.7)
    buf = np.zeros(int(SR * 1.3))
    for k in range(6): place(buf, thavil(k % 2 == 0) * (0.6 + 0.08 * k), k * 0.07)
    place(buf, reed(2 * np.pi * np.cumsum(np.full(int(SR * 0.9), note_hz(72))) / SR, 0.9) * adsr(int(SR * 0.9), 0.03, 0.1, 0.8, 0.2) * 0.5, 0.42)
    write(f"{out}/PV_Go.wav", fade(buf, 0, 100), 0.75)
    # village morning: birds and distant chatter (8 s loop)
    d = 8.3; t = t_axis(d); bed = lowpass(highpass(noise(d), 250), 1100) * 0.12
    r = np.random.default_rng(12)
    for k in range(18):
        f0 = r.uniform(2500, 4200); st = r.uniform(0, d - 0.4)
        for j in range(r.integers(2, 4)):
            dd = 0.07; place(bed, np.sin(sweep(f0, f0 * r.uniform(1.1, 1.4), dd, 0.5)) * env(int(SR * dd), 0.005, 0.05, 3) * 0.12, st + j * 0.09)
    xf = int(SR * 0.3); bed[:xf] = bed[:xf] * np.linspace(0, 1, xf) + bed[-xf:] * np.linspace(1, 0, xf); bed = bed[:-xf]
    write(f"{out}/PV_Ambience.wav", bed, 0.45)
    # podium: reed fanfare in Mohanam; lower: a gentle falling phrase
    buf = np.zeros(int(SR * 2.4))
    for i, m in enumerate([67, 69, 72, 74, 76, 79]): place(buf, reed_note(note_hz(m), 0.32 if i < 5 else 1.0, 0.5), i * 0.14)
    for k in range(10): place(buf, thavil(k % 2 == 0) * 0.5, 0.7 + k * 0.12)
    write(f"{out}/PV_Victory.wav", fade(buf, 0, 200), 0.8)
    buf = np.zeros(int(SR * 1.6))
    for i, m in enumerate([76, 74, 72, 69]): place(buf, reed_note(note_hz(m), 0.35 if i < 3 else 0.8, 0.4), i * 0.25)
    write(f"{out}/PV_Defeat.wav", fade(buf, 0, 150), 0.7)
    d = 0.05; t = t_axis(d)
    write(f"{out}/PV_Click.wav", fade(np.sin(2 * np.pi * 1800 * t) * env(len(t), 0.0005, 0.03, 6), 0, 5), 0.45)


# ------------------------------------------------------------------ instruments
def pluck(hz, dur, vel=1.0, bright=1.0):
    t = t_axis(dur); ph = 2 * np.pi * hz * t
    x = np.sin(ph) + 0.5 * bright * np.sin(2 * ph) * np.exp(-t * 10) + 0.25 * bright * tri(3 * ph) * np.exp(-t * 18)
    return x * env(len(t), 0.003, dur * 0.7, 3) * vel

def pad(hz, dur, vel=1.0):
    t = t_axis(dur)
    x = sum(np.sin(2 * np.pi * hz * k * t + 0.3 * np.sin(2 * np.pi * 5 * t)) / k for k in (1, 2, 3))
    return x * adsr(len(t), min(0.08, dur * 0.3), 0.1, 0.7, min(0.25, dur * 0.4)) * vel

def bass(hz, dur, vel=1.0):
    t = t_axis(dur); ph = 2 * np.pi * hz * t
    x = np.sin(ph) + 0.35 * square(ph, 0.5) * np.exp(-t * 8)
    return lowpass(x, 900) * adsr(len(t), 0.004, 0.05, 0.75, 0.04) * vel

def kick():
    d = 0.22; return np.sin(sweep(140, 45, d, 0.4)) * env(int(SR * d), 0.001, 0.16, 3.5)

def snare():
    d = 0.18; n = highpass(noise(d), 1200) * env(int(SR * d), 0.001, 0.12, 4)
    body = np.sin(2 * np.pi * 190 * t_axis(d)) * env(int(SR * d), 0.001, 0.05, 4) * 0.5
    return n * 0.8 + body

def reed(phase, dur):
    """nadaswaram-like reed tone: bright, nasal, double-reed buzz (odd-heavy harmonics, formant at ~1.4 kHz)"""
    x = sum(np.sin(k * phase) * (1.0 / k if k % 2 else 0.6 / k) for k in range(1, 12))
    return lowpass(x, 3200)

def reed_note(hz, dur, vel=1.0, glide=0.0):
    t = t_axis(dur)
    f = hz * (1 + 0.008 * np.sin(2 * np.pi * 5.5 * t) * np.minimum(1, t / 0.15)) * (1 + glide * np.exp(-t * 18))
    return reed(2 * np.pi * np.cumsum(f) / SR, dur) * adsr(len(t), 0.02, 0.06, 0.8, min(0.08, dur * 0.3)) * vel

def thavil(right=True):
    """thavil-like stroke: right hand = sharp ringing head, left = stick crack"""
    if right:
        d = 0.25; t = t_axis(d)
        return (np.sin(sweep(260, 190, d, 0.3)) + 0.4 * np.sin(sweep(520, 380, d, 0.3))) * env(len(t), 0.001, 0.18, 4) * 0.9
    d = 0.08; return highpass(noise(d), 1800) * env(int(SR * d), 0.0005, 0.03, 6) * 0.8

def veena(hz, dur, vel=1.0):
    t = t_axis(dur); ph = 2 * np.pi * hz * t
    x = np.sin(ph) + 0.5 * np.sin(2 * ph + 0.3) * np.exp(-t * 4) + 0.3 * np.sin(3 * ph) * np.exp(-t * 6) + 0.12 * np.sin(5 * ph) * np.exp(-t * 9)
    return x * env(len(t), 0.002, dur * 0.85, 2.5) * vel

def steel(hz, dur, vel=1.0):
    """steel drum: slightly inharmonic partials with a quick bright decay"""
    t = t_axis(dur); ph = 2 * np.pi * hz * t
    x = np.sin(ph) + 0.55 * np.sin(2.0 * ph) * np.exp(-t * 6) + 0.3 * np.sin(3.01 * ph) * np.exp(-t * 10) + 0.18 * np.sin(4.2 * ph) * np.exp(-t * 16)
    return x * env(len(t), 0.002, dur * 0.8, 3) * vel

def shaker():
    d = 0.06; return highpass(noise(d), 5000) * adsr(int(SR * d), 0.01, 0.02, 0.5, 0.02) * 0.3

def clave():
    d = 0.08; t = t_axis(d); return np.sin(2 * np.pi * 2500 * t) * env(len(t), 0.0005, 0.04, 5) * 0.35

def hat(open_=False):
    d = 0.12 if open_ else 0.04
    return highpass(noise(d), 7000) * env(int(SR * d), 0.0005, d * 0.6, 4) * 0.35


# ------------------------------------------------------------------ music
MOHANAM = [0, 2, 4, 7, 9]   # raga Mohanam (pentatonic): Sa Ri2 Ga3 Pa Dha2

def battle_loop():
    """Race music: 140 BPM, 16 bars — thavil-style rhythm (3+3+2 feel), a drone, and a nadaswaram-style tune in Mohanam."""
    bpm = 140; beat = 60 / bpm; bars = 16
    buf = np.zeros(int(SR * beat * 4 * bars))
    sa = 60
    tune = [12, 9, 7, 9, 12, 14, 12, 9,  7, 4, 7, 9, 7, 4, 2, 0,  4, 7, 9, 12, 9, 7, 9, 12,  14, 16, 14, 12, 9, 7, 9, 12]
    for bar in range(bars):
        t0 = bar * 4 * beat
        for e, hit in enumerate([1, 0, 0, 1, 0, 0, 1, 0]):          # 3+3+2 on the right-hand head
            if hit: place(buf, thavil(True) * 0.55, t0 + e * beat / 2)
        for e in range(8):                                          # stick on the off-beats
            if e % 2: place(buf, thavil(False) * 0.35, t0 + e * beat / 2)
        place(buf, kick() * 0.5, t0); place(buf, kick() * 0.35, t0 + 2 * beat)
        for b in range(4): place(buf, bass(note_hz(sa - 24 + (7 if b == 2 else 0)), beat * 0.9, 0.35), t0 + b * beat)
        place(buf, pad(note_hz(sa - 12), beat * 4, 0.06) + 0, t0)     # drone
        place(buf, pad(note_hz(sa - 5), beat * 4, 0.04), t0)
        if bar >= 2:
            half = (bar % 4) * 8
            for e in range(8):
                if bar % 4 == 3 and e >= 6: continue
                m = sa + tune[(half + e) % len(tune)] + (12 if bar >= 10 else 0)
                place(buf, reed_note(note_hz(m), beat * 0.55, 0.22, glide=0.03 if e % 3 == 0 else 0), t0 + e * beat / 2)
    return buf

def menu_loop():
    """Gentle menu loop: 84 BPM veena-like plucks in Mohanam over a soft drone."""
    bpm = 84; beat = 60 / bpm; bars = 8
    total = int(SR * beat * 4 * bars)
    buf = np.zeros(total + SR * 2)
    sa = 62
    phrase = [0, 4, 7, 9, 7, 4, 2, 0, 2, 4, 7, 12, 9, 7, 4, 2]
    for bar in range(bars):
        t0 = bar * 4 * beat
        place(buf, pad(note_hz(sa - 12), beat * 4, 0.07), t0); place(buf, pad(note_hz(sa - 5), beat * 4, 0.04), t0)
        for e in range(8):
            m = sa + phrase[(bar * 8 + e) % len(phrase)] + (12 if bar % 4 == 3 else 0)
            place(buf, veena(note_hz(m), beat * 0.9, 0.16), t0 + e * beat / 2)
        place(buf, thavil(True) * 0.15, t0); place(buf, thavil(False) * 0.1, t0 + 2.5 * beat)
    tail = buf[total:]; buf = buf[:total]; buf[:len(tail)] += tail
    return buf


def main():
    print("SFX:"); sfx()
    print("Music:")
    out = os.path.join(ROOT, "Music")
    b = battle_loop(); write(f"{out}/PV_Battle.wav", b, 0.8)
    m = menu_loop(); write(f"{out}/PV_Menu.wav", m, 0.7)


if __name__ == "__main__":
    main()
