import numpy as np, soundfile as sf
SR = 44100

def note(f, dur, amp=1.0, decay=6.0, bright=0.10):
    """Soft mallet tone (marimba / kalimba): fundamental + quickly fading overtones, gentle attack."""
    t = np.arange(int(dur * SR)) / SR
    env = np.exp(-decay * t) * (1 - np.exp(-t / 0.004))
    x = np.sin(2 * np.pi * f * t)
    x += bright * np.exp(-25 * t) * np.sin(2 * np.pi * 4.0 * f * t)     # marimba 4th partial, dies fast
    x += 0.18 * np.exp(-10 * t) * np.sin(2 * np.pi * 2.0 * f * t)
    return amp * env * x

def lowpass(x, fc):
    a = np.exp(-2 * np.pi * fc / SR); y = np.zeros_like(x); s = 0.0
    for i, v in enumerate(x): s = (1 - a) * v + a * s; y[i] = s
    return y

def room(x, mix=0.18):
    y = x.copy()
    for d, g in ((0.031, 0.5), (0.047, 0.4), (0.071, 0.3), (0.113, 0.2)):
        n = int(d * SR); z = np.zeros_like(x); z[n:] = x[:-n] * g; y += mix * z
    return y

def place(t0, buf, x):
    i = int(t0 * SR); buf[i:i + len(x)] += x[:len(buf) - i]

def finish(x, peak=0.6, fade=0.05):
    x = lowpass(x, 5000)
    x = room(x)
    n = int(fade * SR); x[-n:] *= np.linspace(1, 0, n)
    return (x / np.abs(x).max() * peak).astype(np.float32)

def mtof(m): return 440.0 * 2 ** ((m - 69) / 12)

# --- block put down / copy: two soft rising mallet notes + a tiny low "tok" body
def place_sound(root, name):
    buf = np.zeros(int(0.5 * SR))
    place(0.0, buf, note(mtof(root), 0.45, 0.8, decay=9))
    place(0.07, buf, note(mtof(root + 7), 0.4, 0.7, decay=10))
    t = np.arange(int(0.09 * SR)) / SR
    body = 0.5 * np.exp(-40 * t) * np.sin(2 * np.pi * (170 - 60 * t / 0.09) * t)     # soft wooden knock
    place(0.0, buf, body)
    sf.write(name, finish(buf, 0.55), SR, subtype='PCM_16')

# --- tool done: one gentle plink (a fifth or an octave up)
def done_sound(a, b, name):
    buf = np.zeros(int(0.45 * SR))
    place(0.0, buf, note(mtof(a), 0.4, 0.7, decay=11))
    place(0.06, buf, note(mtof(b), 0.38, 0.55, decay=12))
    sf.write(name, finish(buf, 0.45), SR, subtype='PCM_16')

# --- level complete: soft marimba arpeggio up + a held chord
def win_sound(name, notes, step, chord, length):
    buf = np.zeros(int(length * SR))
    for i, m in enumerate(notes): place(i * step, buf, note(mtof(m), 0.9, 0.75, decay=5))
    t0 = len(notes) * step + 0.05
    for j, m in enumerate(chord): place(t0 + j * 0.018, buf, note(mtof(m), length - t0, 0.5, decay=2.2, bright=0.05))
    sf.write(name, finish(buf, 0.6, 0.3), SR, subtype='PCM_16')

place_sound(67, 'sfx_place_soft_00.wav')        # G4 -> D5
place_sound(69, 'sfx_place_soft_01.wav')        # A4 -> E5
done_sound(72, 79, 'sfx_done_soft_00.wav')      # C5 G5
done_sound(74, 81, 'sfx_done_soft_01.wav')      # D5 A5
win_sound('win_soft_00.wav', [60, 64, 67, 72], 0.11, [60, 64, 67, 72, 76], 2.0)
win_sound('all_complete_soft_00.wav', [60, 64, 67, 72, 67, 72, 76], 0.12, [53, 60, 64, 67, 72, 76], 3.0)
