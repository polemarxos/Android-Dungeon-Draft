# Dark ambient music loops for Dungeon Draft, one per act. Seamless 48 s stereo loops.
# Layers: soft pad (band-limited additive saws through a gentle roll-off), sub bass,
# sparse bell melody, an act texture, and a long synthetic reverb (wrapped so the loop is seamless).
import numpy as np, os, subprocess, sys
from scipy.signal import fftconvolve

SR = 32000
LEN = 48.0
N = int(SR * LEN)
t = np.arange(N) / SR

def q(f): return round(f * LEN) / LEN          # whole cycles per loop: seamless
def hz(m): return 440.0 * 2 ** ((m - 69) / 12)

def pad_voice(f, amp, cutoff, detune=(-0.07, 0.0, 0.07)):
    out = np.zeros(N)
    for d in detune:
        ff = q(f * 2 ** (d / 12))
        ph = np.random.rand() * 2 * np.pi
        k = 1
        while k * ff < min(cutoff * 2.2, SR / 2 - 500):
            g = (1.0 / k) / (1 + (k * ff / cutoff) ** 4)
            out += g * np.sin(2 * np.pi * k * ff * t + ph * k)  # k*ff stays whole-cycle
            k += 1
    return out * amp / len(detune)

def chord_env(i, n, fade=3.0):
    # each chord owns LEN/n seconds, with crossfades; wraps around so the loop is seamless
    seg = LEN / n
    c = (i + 0.5) * seg
    d = np.abs(((t - c + LEN / 2) % LEN) - LEN / 2)
    return np.clip((seg / 2 + fade / 2 - d) / fade, 0, 1) ** 1.5

def bell(f, start, dur=3.5, amp=0.18):
    out = np.zeros(N)
    s = int(start * SR) % N
    n = int(dur * SR)
    tt = np.arange(n) / SR
    env = np.exp(-tt * 1.6) * np.clip(tt / 0.004, 0, 1)
    mod = np.sin(2 * np.pi * f * 1.414 * tt) * 1.8 * np.exp(-tt * 3)
    sig = np.sin(2 * np.pi * f * tt + mod) * env * amp
    idx = (s + np.arange(n)) % N
    np.add.at(out, idx, sig)
    return out

def noise_lp(amp, a):
    # one-pole low-passed noise (vectorised via lfilter)
    from scipy.signal import lfilter
    x = np.random.randn(N)
    y = lfilter([a], [1, a - 1], np.concatenate([x, x]))[N:]   # run twice: filter state wraps
    return y * amp

def reverb_ir(seconds, decay, seed):
    rng = np.random.default_rng(seed)
    n = int(seconds * SR)
    tt = np.arange(n) / SR
    ir = rng.standard_normal(n) * np.exp(-tt * decay)
    from scipy.signal import lfilter
    ir = lfilter([0.35], [1, -0.65], ir)   # darker tail
    ir[:int(0.012 * SR)] *= 0.2
    return ir / np.sqrt(np.sum(ir ** 2))

def wrap_conv(x, ir):
    y = fftconvolve(np.concatenate([x, x]), ir)[:2 * N]
    return y[N:2 * N]          # second cycle: the tail of the loop's end is already folded in

def make(act, seed):
    np.random.seed(seed)
    rng = np.random.default_rng(seed)
    if act == 'crypt':
        prog = [[50, 53, 57, 62], [46, 50, 53, 58], [43, 50, 55, 58], [45, 49, 52, 57]]   # Dm Bb Gm A
        cutoff, bellOct, texture = 900, 24, 'choir'
    elif act == 'sewers':
        prog = [[40, 47, 52, 55], [41, 48, 53, 57], [40, 47, 52, 55], [38, 45, 50, 54]]   # Em F Em D
        cutoff, bellOct, texture = 650, 24, 'drips'
    else:
        prog = [[45, 52, 57, 59, 64], [41, 48, 52, 57, 60], [48, 55, 59, 64], [43, 50, 55, 59, 62]]  # Am(add9) Fmaj7 C G
        cutoff, bellOct, texture = 1400, 36, 'glass'
    n = len(prog)
    pad = np.zeros(N); bass = np.zeros(N)
    for i, ch in enumerate(prog):
        e = chord_env(i, n)
        v = np.zeros(N)
        for m in ch:
            v += pad_voice(hz(m), 0.22, cutoff)
        pad += v * e
        bass += np.sin(2 * np.pi * q(hz(ch[0] - 12)) * t) * 0.32 * e
    # slow breathing on the pad
    pad *= 0.8 + 0.2 * np.sin(2 * np.pi * t / 12.0)
    # bells: sparse notes from the current chord, on a slow grid, seeded
    bells = np.zeros(N)
    step = 1.5
    for k in range(int(LEN / step)):
        if rng.random() < (0.42 if act != 'sewers' else 0.3):
            ci = int((k * step) / (LEN / n)) % n
            m = rng.choice(prog[ci][1:]) + bellOct - 12 * (rng.random() < 0.3)
            bells += bell(hz(m), k * step + rng.random() * 0.12, amp=0.12 if act != 'ice' else 0.09)
    tex = np.zeros(N)
    if texture == 'choir':
        # breathy low "ooh": pad filtered around vowel formants
        from scipy.signal import butter, sosfilt
        src = np.zeros(N)
        for i, ch in enumerate(prog):
            src += pad_voice(hz(ch[1]), 0.5, 3000, detune=(-0.12, 0.1)) * chord_env(i, n)
        for fc, g in ((450, 1.0), (800, 0.5)):
            sos = butter(2, [fc * 0.8, fc * 1.25], btype='band', fs=SR, output='sos')
            tex += sosfilt(sos, src) * g
        tex *= 0.55 * (0.6 + 0.4 * np.sin(2 * np.pi * t / 16 + 1))
    elif texture == 'drips':
        for k in range(int(LEN * 0.9)):
            s = rng.random() * LEN
            f0 = rng.uniform(900, 1800)
            nn = int(0.09 * SR); tt = np.arange(nn) / SR
            sig = np.sin(2 * np.pi * (f0 * tt + 2500 * tt * tt)) * np.exp(-tt * 45) * rng.uniform(0.04, 0.1)
            idx = (int(s * SR) + np.arange(nn)) % N
            np.add.at(tex, idx, sig)
        tex += noise_lp(0.05, 0.01) * (0.7 + 0.3 * np.sin(2 * np.pi * t / 8))
        # a low slow pulse, like distant machinery
        tex += np.sin(2 * np.pi * q(41.2) * t) * 0.12 * (0.5 + 0.5 * np.sin(2 * np.pi * t / 3.0)) ** 4
    else:
        # wind and shimmering glass
        tex += noise_lp(0.09, 0.02) * (0.5 + 0.5 * np.sin(2 * np.pi * t / 12 + 0.5)) ** 2
        for k in range(int(LEN / 0.75)):
            if rng.random() < 0.35:
                ci = int((k * 0.75) / (LEN / n)) % n
                tex += bell(hz(rng.choice(prog[ci]) + 48), k * 0.75, dur=2.0, amp=0.035)
    dry = pad + bass + tex + bells
    # stereo: two reverbs with different seeds, plus the dry signal slightly panned
    irL = reverb_ir(4.0 if act != 'sewers' else 3.2, 1.3, seed + 1)
    irR = reverb_ir(4.0 if act != 'sewers' else 3.2, 1.3, seed + 2)
    wetL = wrap_conv(dry, irL); wetR = wrap_conv(dry, irR)
    L = 0.55 * (pad + bass + tex) + 0.35 * bells + 0.55 * wetL
    R = 0.55 * (pad + bass + tex) + 0.45 * bells + 0.55 * wetR
    st = np.stack([L, R], 1)
    st -= st.mean(0)
    st *= 0.5 / np.max(np.abs(st))          # peak -6 dB
    return st.astype(np.float32)

for i, act in enumerate(['crypt', 'sewers', 'ice']):
    st = make(act, 11 + i * 7)
    rms = 20 * np.log10(np.sqrt(np.mean(st ** 2)))
    print(act, 'rms dB', round(rms, 1))
    subprocess.run(['ffmpeg', '-v', 'error', '-y', '-f', 'f32le', '-ar', str(SR), '-ac', '2', '-i', '-',
                    '-c:a', 'libvorbis', '-q:a', '3', os.path.join(os.environ.get('SND_DIR', 'snd'), 'out', f'music_{act}.ogg')],
                   input=st.tobytes(), check=True)
