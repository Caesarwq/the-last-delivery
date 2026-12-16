"""The Last Delivery: kodla ses üretimi (müzik, ortam, efektler). Çıktı: OGG (ffmpeg/libvorbis).
Kullanım: python3 gen_audio.py <çıktı klasörü>"""
import sys, os, subprocess, tempfile
import numpy as np
from scipy import signal
from scipy.io import wavfile

SR = 44100
OUT = sys.argv[1]
os.makedirs(OUT, exist_ok=True)
rng = np.random.default_rng(2017)

def t_(sec): return np.arange(int(sec * SR)) / SR
def noise(n): return rng.standard_normal(n)
def lp(x, f, order=2): b, a = signal.butter(order, f / (SR / 2), 'low'); return signal.lfilter(b, a, x, axis=0)
def hp(x, f, order=2): b, a = signal.butter(order, f / (SR / 2), 'high'); return signal.lfilter(b, a, x, axis=0)
def bp(x, f1, f2, order=2): b, a = signal.butter(order, [f1 / (SR / 2), f2 / (SR / 2)], 'band'); return signal.lfilter(b, a, x, axis=0)
def pink(n):
    w = np.fft.rfft(noise(n)); f = np.arange(len(w)); f[0] = 1
    return np.fft.irfft(w / np.sqrt(f), n)
def norm(x, peak=0.9): m = np.max(np.abs(x)); return x * (peak / m) if m > 0 else x
def env_ad(n, a, d):
    t = np.arange(n) / SR
    return np.where(t < a, t / max(a, 1e-4), np.exp(-(t - a) / d))

def reverb(x, seconds=1.6, mix=0.3, damp=3000, stereo=False, predelay=0.015):
    n = int(seconds * SR)
    def ir():
        r = noise(n) * np.exp(-np.arange(n) / SR * (6.9 / seconds))
        r = lp(r, damp); r[:int(predelay * SR)] = 0; return r / np.sqrt(np.sum(r ** 2))
    if x.ndim == 1 and not stereo:
        wet = signal.fftconvolve(x, ir())[:len(x)]
        return x * (1 - mix) + wet * mix
    if x.ndim == 1: x = np.stack([x, x], 1)
    out = np.zeros_like(x)
    for c in range(2):
        wet = signal.fftconvolve(x[:, c], ir())[:len(x)]
        out[:, c] = x[:, c] * (1 - mix) + wet * mix
    return out

def loopify(x, xfade=2.0):
    """Sonu başa yumuşakça bindirerek kesintisiz döngü yapar (x, istenen uzunluk + xfade kadar üretilmeli)."""
    k = int(xfade * SR); body = x[:-k].copy(); tail = x[-k:]
    ramp = np.linspace(0, 1, k)
    if x.ndim == 2: ramp = ramp[:, None]
    body[:k] = body[:k] * ramp + tail * (1 - ramp)
    return body

def save(name, x, peak=0.9, q=5):
    x = norm(x, peak)
    with tempfile.NamedTemporaryFile(suffix='.wav', delete=False) as f: tmp = f.name
    wavfile.write(tmp, SR, (np.clip(x, -1, 1) * 32767).astype(np.int16))
    subprocess.run(['ffmpeg', '-y', '-loglevel', 'error', '-i', tmp, '-c:a', 'libvorbis', '-q:a', str(q), os.path.join(OUT, name + '.ogg')], check=True)
    os.remove(tmp)
    print(name, round(len(x) / SR, 2), 's')

def mtof(m): return 440 * 2 ** ((m - 69) / 12)

# ------------------------------------------------------------------ Müzik
LOOP = 64.0
def pad_voice(freq, n, detune=0.12, cutoff=900):
    t = np.arange(n) / SR
    out = np.zeros((n, 2))
    for i, d in enumerate((-detune, 0, detune)):
        for c, pan in enumerate((-1, 1)):
            f = freq * 2 ** ((d + pan * 0.04) / 12)
            ph = rng.uniform(0, 1)
            saw = 2 * ((t * f + ph) % 1) - 1
            out[:, c] += saw
    lfo = 0.5 + 0.5 * np.sin(2 * np.pi * 0.05 * t + rng.uniform(0, 6))
    out = lp(out, cutoff * (0.7 + 0.5 * lfo)[:, None].mean())
    return out / 6

def music_calm():
    total = LOOP + 4
    n = int(total * SR); out = np.zeros((n, 2))
    chords = [[50, 57, 60, 64, 65], [46, 53, 57, 62, 64], [43, 50, 53, 58, 62], [45, 52, 57, 60, 64]]  # Dm9, Bbmaj9, Gm9, Am(add11)
    seg = LOOP / 4
    for rep in range(2):
        for i, ch in enumerate(chords):
            start = (rep * 4 + i) * seg
            if start >= total: break
            ln = int(min(seg + 6, total - start) * SR); s0 = int(start * SR)
            e = np.minimum(1, np.arange(ln) / (3.5 * SR)) * np.minimum(1, (ln - np.arange(ln)) / (4 * SR))
            for m in ch:
                out[s0:s0 + ln] += pad_voice(mtof(m), ln, cutoff=700) * e[:, None] * 0.5
    t = np.arange(n) / SR
    sub = np.sin(2 * np.pi * mtof(38) * t) * 0.18
    out += sub[:, None]
    # Seyrek, uzak çan/piyano notaları
    notes = [74, 69, 72, 77, 76, 72, 69, 74, 81, 77]
    for k in range(12):
        tt = rng.uniform(2, total - 6); m = notes[k % len(notes)]
        ln = int(5 * SR); s0 = int(tt * SR)
        tn = np.arange(ln) / SR
        tone = (np.sin(2 * np.pi * mtof(m) * tn) + 0.3 * np.sin(2 * np.pi * mtof(m) * 2.01 * tn) + 0.1 * np.sin(2 * np.pi * mtof(m) * 3.98 * tn)) * np.exp(-tn * 1.2)
        pan = rng.uniform(-0.6, 0.6)
        out[s0:s0 + ln, 0] += tone * 0.07 * (1 - pan); out[s0:s0 + ln, 1] += tone * 0.07 * (1 + pan)
    out += np.stack([lp(pink(n), 6000), lp(pink(n), 6000)], 1) * 0.004  # bant cızırtısı
    out = reverb(out, 3.5, 0.45, 2500)
    return loopify(out, 4.0)

def music_tense():
    total = LOOP + 4
    n = int(total * SR); t = np.arange(n) / SR
    out = np.zeros((n, 2))
    # Birbirine sürtünen alçak sesler (D2 + Eb2) — vuruşlu, rahatsız edici
    for m, amp in ((38, 0.3), (39, 0.22), (50.2, 0.08)):
        f = mtof(m)
        v = pad_voice(f, n, detune=0.2, cutoff=500)
        out += v * amp * 2
    # Yavaş yükselip alçalan rüzgârımsı gürültü
    w = bp(pink(n), 200, 1200) * (0.5 + 0.5 * np.sin(2 * np.pi * t / 16 - 1.5)) * 0.25
    out += np.stack([w, np.roll(w, 3000)], 1)
    # Kalp atışı: 54 bpm, çift vuruş, çok alçak
    beat = np.zeros(n); period = 60 / 54
    kick_t = np.arange(int(0.35 * SR)) / SR
    kick = np.sin(2 * np.pi * (48 * kick_t + 40 * (1 - np.exp(-kick_t * 25)) / 25)) * np.exp(-kick_t * 9)
    for k in np.arange(0, total - 0.5, period):
        for off, a in ((0, 1.0), (0.26, 0.6)):
            s0 = int((k + off) * SR); seg = kick[:max(0, min(len(kick), n - s0))]
            beat[s0:s0 + len(seg)] += seg * a
    out += (lp(beat, 160) * 0.55)[:, None]
    # Yay ile çekilmiş metal gibi tiz, uzak inlemeler
    for k in range(7):
        tt = rng.uniform(1, total - 9); ln = int(rng.uniform(5, 8) * SR); s0 = int(tt * SR)
        tn = np.arange(ln) / SR; f0 = rng.choice([1180, 1310, 1555, 1760])
        vib = 1 + 0.004 * np.sin(2 * np.pi * 5.3 * tn) + 0.02 * (tn / tn[-1])
        tone = sum(a * np.sin(2 * np.pi * f0 * r * np.cumsum(vib) / SR) for r, a in ((1, 1), (2.76, 0.35), (5.4, 0.15)))
        e = np.sin(np.pi * tn / tn[-1]) ** 2
        pan = rng.uniform(-0.8, 0.8)
        out[s0:s0 + ln, 0] += tone * e * 0.035 * (1 - pan); out[s0:s0 + ln, 1] += tone * e * 0.035 * (1 + pan)
    out = reverb(out, 4.0, 0.4, 2200)
    return loopify(out, 4.0)

def sting_unknown():
    n = int(7 * SR); t = np.arange(n) / SR
    out = np.zeros((n, 2))
    # Ters dönmüş yükselen ses → ani düşük vuruş → uyumsuz küme
    swell = bp(noise(n), 300, 3000) * np.where(t < 1.2, (t / 1.2) ** 3, 0)
    out += swell[:, None] * 0.5
    hit_t = np.clip(t - 1.2, 0, None)
    boom = np.sin(2 * np.pi * (40 * hit_t + 60 * (1 - np.exp(-hit_t * 8)) / 8)) * np.exp(-hit_t * 1.3) * (t >= 1.2)
    out += boom[:, None] * 0.9
    for m in (62, 63, 68, 69.5):
        f = mtof(m)
        cl = np.sin(2 * np.pi * f * hit_t + 0.6 * np.sin(2 * np.pi * f * 1.41 * hit_t)) * np.exp(-hit_t * 0.8) * (t >= 1.2)
        out[:, 0] += cl * 0.08; out[:, 1] += np.roll(cl, 400) * 0.08
    return reverb(out, 3.5, 0.45, 3000)

def sting_arrival():
    n = int(6 * SR); t = np.arange(n) / SR
    drone = sum(np.sin(2 * np.pi * mtof(m) * t) for m in (26, 26.4, 33)) / 3
    e = np.sin(np.pi * np.clip(t / 6, 0, 1)) ** 1.5
    x = (drone * 0.6 + lp(noise(n), 400) * 0.15) * e
    return reverb(np.stack([x, np.roll(x, 600)], 1), 3, 0.4, 1500)

# ------------------------------------------------------------------ Ortam
def rain(bright, total=30, heavy=1.0):
    n = int((total + 2) * SR)
    base = pink(n) * 0.6 + noise(n) * 0.25
    base = bp(base, 400 if bright else 150, 9000 if bright else 1800)
    base *= 0.85 + 0.15 * lp(noise(n), 0.4) * 30  # yavaş dalgalanma
    drops = np.zeros(n)
    count = int(total * (220 if bright else 70) * heavy)
    for _ in range(count):
        s0 = rng.integers(0, n - 2000); ln = rng.integers(200, 1500)
        f = rng.uniform(1500, 6000) if bright else rng.uniform(300, 1200)
        tn = np.arange(ln) / SR
        drops[s0:s0 + ln] += np.sin(2 * np.pi * f * tn) * np.exp(-tn * rng.uniform(150, 500)) * rng.uniform(0.05, 0.4)
    x = base * (0.35 + 0.25 * heavy) + drops * 0.4
    x = reverb(x, 0.6 if not bright else 0.3, 0.2, 4000)
    return loopify(x, 2.0)

def wind(total=30):
    n = int((total + 2) * SR); t = np.arange(n) / SR
    g = 0.5 + 0.5 * np.sin(2 * np.pi * t / 11) * np.sin(2 * np.pi * t / 7.3 + 1)
    x = bp(pink(n), 120, 900) * g + bp(noise(n), 600, 1400) * 0.05 * g ** 3
    return loopify(x, 2.0)

def thunder(seed):
    r = np.random.default_rng(seed)
    n = int(8 * SR); t = np.arange(n) / SR
    x = lp(pink(n), 280) * np.exp(-t * 0.55) * (1 - np.exp(-t * 6))
    for _ in range(6):
        s = r.uniform(0.1, 2.5); x += lp(noise(n), 900) * np.exp(-np.clip(t - s, 0, None) * 4) * (t > s) * r.uniform(0.1, 0.4)
    return reverb(x, 3, 0.35, 1200)

def room_tone(total=20):
    n = int((total + 2) * SR); t = np.arange(n) / SR
    hum = np.sin(2 * np.pi * 60 * t) * 0.02 + np.sin(2 * np.pi * 120 * t) * 0.012  # buzdolabı / elektrik vınlaması
    x = lp(pink(n), 300) * 0.25 + hum
    return loopify(x, 2.0)

# ------------------------------------------------------------------ Efektler
def doorbell():
    n = int(3.2 * SR); t = np.arange(n) / SR; x = np.zeros(n)
    for f, s in ((659.25, 0.0), (523.25, 0.62)):
        tt = np.clip(t - s, 0, None); on = t >= s
        # Metal çubuk: uyumsuz kısmi tonlar
        for r, a, d in ((1, 1, 1.6), (2.76, 0.4, 3.5), (5.40, 0.18, 6), (8.93, 0.08, 9)):
            x += a * np.sin(2 * np.pi * f * r * tt) * np.exp(-tt * d) * on
        x += noise(n) * np.exp(-tt * 200) * on * 0.3  # tokmak vuruşu
    return reverb(x, 1.2, 0.3, 5000)

def knock(count=3, gap=0.28):
    n = int((count * gap + 1.2) * SR); t = np.arange(n) / SR; x = np.zeros(n)
    for k in range(count):
        s = k * gap + rng.uniform(-0.02, 0.02); tt = np.clip(t - s, 0, None); on = t >= s
        body = sum(a * np.sin(2 * np.pi * f * tt) * np.exp(-tt * d) for f, a, d in ((95, 1, 28), (180, 0.6, 35), (410, 0.3, 50), (820, 0.15, 70)))
        x += (body + lp(noise(n), 2500) * np.exp(-tt * 120) * 0.5) * on * rng.uniform(0.85, 1)
    return reverb(x, 0.9, 0.22, 2500)

def _latch(n, t, start, amp=1.0, bright=1.0):
    tt = np.clip(t - start, 0, None); on = t >= start
    click = bp(noise(n), 1800, 7000) * np.exp(-tt * 260) * 0.7
    ring = sum(a * np.sin(2 * np.pi * f * bright * tt) * np.exp(-tt * d) for f, a, d in ((2750, 0.35, 45), (4120, 0.2, 60), (1330, 0.25, 35)))
    return (click + ring) * on * amp

def _swish(n, t, start, length, amp):
    tt = (t - start) / length; on = (tt >= 0) & (tt <= 1)
    e = np.where(on, np.sin(np.pi * np.clip(tt, 0, 1)) ** 1.6, 0)
    return bp(pink(n), 120, 900) * e * amp

def _creak(n, t, start, length, amp, f0=70, f1=140, seed=3):
    """Menteşe: yapış-kay sürtünmesi — artan hızda minik darbeler, yumuşak ve kısa."""
    r = np.random.default_rng(seed)
    x = np.zeros(n); pos = start
    while pos < start + length:
        k = (pos - start) / length
        rate = f0 + (f1 - f0) * k + r.normal(0, 6)
        i = int(pos * SR)
        if i >= n - 400: break
        ln = 300; tt = np.arange(ln) / SR
        x[i:i + ln] += np.sin(2 * np.pi * r.uniform(900, 1300) * tt) * np.exp(-tt * 900) * (np.sin(np.pi * k) ** 0.8)
        pos += 1.0 / max(rate, 20)
    return bp(x, 500, 3000) * amp

def door_open():
    n = int(1.4 * SR); t = np.arange(n) / SR
    x = _latch(n, t, 0.0, 0.8) + _latch(n, t, 0.07, 0.5, 1.07)        # kol basılır, dil çekilir
    x += _swish(n, t, 0.18, 0.9, 0.35)                                 # kapı kanadı havayı iter
    x += _creak(n, t, 0.25, 0.55, 0.18)                                # hafif menteşe gıcırtısı
    x += np.sin(2 * np.pi * 95 * t) * np.exp(-np.clip(t - 0.08, 0, None) * 30) * (t > 0.08) * 0.15  # kanat oynar
    return reverb(x, 0.7, 0.25, 4500)

def door_close():
    n = int(1.2 * SR); t = np.arange(n) / SR
    hit = 0.3
    x = _swish(n, t, 0.0, 0.32, 0.3)
    tt = np.clip(t - hit, 0, None); on = t >= hit
    body = sum(a * np.sin(2 * np.pi * f * tt) * np.exp(-tt * d) for f, a, d in ((82, 1.0, 16), (138, 0.6, 22), (231, 0.35, 30), (412, 0.2, 45)))
    x += body * on * 0.9 + lp(noise(n), 2500) * np.exp(-tt * 90) * on * 0.5   # ahşap çarpma
    x += _latch(n, t, hit + 0.008, 0.9) + _latch(n, t, hit + 0.045, 0.35, 0.93)  # dil yerine oturur, küçük tıkırtı
    return reverb(x, 0.9, 0.28, 3500)

def locked():
    n = int(0.6 * SR); t = np.arange(n) / SR; x = np.zeros(n)
    for s in (0, 0.13, 0.25):
        tt = np.clip(t - s, 0, None); on = t >= s
        x += (bp(noise(n), 1500, 6000) * np.exp(-tt * 90) + np.sin(2 * np.pi * 2300 * tt) * np.exp(-tt * 60) * 0.3) * on
    return reverb(x, 0.4, 0.15, 6000)

def deadbolt(lock=True):
    n = int(0.7 * SR); t = np.arange(n) / SR; x = np.zeros(n)
    # Döner topuz: kısa sürtünme + sürgünün yerine oturduğu metal "klak"
    turn = bp(noise(n), 1200, 6000) * np.where(t < 0.18, np.sin(np.pi * t / 0.18), 0) * 0.25
    s1 = 0.2 if lock else 0.12
    tt = np.clip(t - s1, 0, None); on = t >= s1
    clack = (bp(noise(n), 700, 5000) * np.exp(-tt * 70) + sum(a * np.sin(2 * np.pi * f * tt) * np.exp(-tt * d) for f, a, d in ((1850, 0.5, 40), (3150, 0.3, 55), (420, 0.6, 30)))) * on
    return reverb(turn + clack * (1 if lock else 0.7), 0.5, 0.18, 6000)

def breathing(total=8.0):
    n = int((total + 1) * SR); t = np.arange(n) / SR; x = np.zeros(n)
    cyc = 2.6  # tutulmaya çalışılan, titrek nefes
    for k in np.arange(0, total + 1, cyc):
        for s, d, f1, f2, a in ((0.0, 1.0, 500, 2200, 0.8), (1.15, 1.2, 300, 1500, 1.0)):
            st = k + s; tt = (t - st) / d; on = (tt >= 0) & (tt <= 1)
            e = np.where(on, np.sin(np.pi * np.clip(tt, 0, 1)) ** 1.5, 0) * (1 + 0.15 * np.sin(2 * np.pi * 9 * t))
            x += bp(noise(n), f1, f2) * e * a
    return loopify(lp(x, 3000), 1.0)

def rustle(seconds=1.1, seed=7):
    r = np.random.default_rng(seed)
    n = int(seconds * SR); t = np.arange(n) / SR; x = np.zeros(n)
    for _ in range(14):  # kumaş hışırtısı + zemine sürtünme
        s0 = r.uniform(0, seconds - 0.2); d = r.uniform(0.06, 0.22)
        tt = (t - s0) / d; on = (tt >= 0) & (tt <= 1)
        x += bp(noise(n), r.uniform(600, 1500), r.uniform(3000, 7000)) * np.where(on, np.sin(np.pi * np.clip(tt, 0, 1)), 0) * r.uniform(0.3, 1)
    thump = np.sin(2 * np.pi * 70 * t) * np.exp(-np.clip(t - seconds * 0.6, 0, None) * 18) * (t > seconds * 0.6) * 0.6
    return reverb(x + thump, 0.4, 0.15, 4000)

def vibrate():
    n = int(0.9 * SR); t = np.arange(n) / SR
    on = ((t < 0.32) | ((t > 0.46) & (t < 0.78))).astype(float)
    on = lp(on, 60)
    motor = np.sin(2 * np.pi * 165 * t) + 0.5 * np.sign(np.sin(2 * np.pi * 165 * t)) * 0.4
    rattle = bp(noise(n), 300, 2500) * 0.25  # masada titreşen telefon
    return (motor * 0.6 + rattle) * on * (0.8 + 0.2 * np.sin(2 * np.pi * 23 * t))

def notification():
    n = int(0.9 * SR); t = np.arange(n) / SR; x = np.zeros(n)
    for f, s in ((1046.5, 0), (1568, 0.11)):
        tt = np.clip(t - s, 0, None); on = t >= s
        x += (np.sin(2 * np.pi * f * tt) + 0.25 * np.sin(2 * np.pi * f * 2 * tt)) * np.exp(-tt * 7) * on
    return reverb(x, 0.5, 0.15, 8000)

def click():
    n = int(0.06 * SR); t = np.arange(n) / SR
    return hp(noise(n), 1500) * np.exp(-t * 300) + np.sin(2 * np.pi * 3000 * t) * np.exp(-t * 400) * 0.3

def engine(total=4.0):
    n = int((total + 0.5) * SR); t = np.arange(n) / SR
    rpm = 750 / 60 * 2  # 4 silindir ateşleme frekansı (~25 Hz)
    f = rpm * (1 + 0.01 * np.sin(2 * np.pi * 0.7 * t))
    ph = np.cumsum(f) / SR
    pulses = np.exp(-((ph % 1) * 9))  # her ateşlemede bir vuruş
    x = lp(pulses - pulses.mean(), 400) * 1.0 + lp(noise(n), 250) * 0.3 + np.sin(2 * np.pi * f * 2 * t) * 0.15
    return loopify(x, 0.5)

def ringback():
    n = int(6 * SR); t = np.arange(n) / SR
    x = (np.sin(2 * np.pi * 440 * t) + np.sin(2 * np.pi * 480 * t)) * (t < 2)
    return lp(x, 3400) * 0.5  # telefon hattı gibi

def footstep(kind, seed):
    """Gerçekçi, yumuşak ayak sesi: topuk teması (boğuk darbe) + taban sürtünmesi + parmak ucu; zemine göre gövde rezonansı."""
    r = np.random.default_rng(seed)
    n = int(0.42 * SR); t = np.arange(n) / SR
    def burst(start, attack, decay, amp):
        tt = np.clip(t - start, 0, None)
        e = np.where(tt < attack, tt / attack, np.exp(-(tt - attack) / decay)) * (t >= start)
        return e * amp
    heel_e = burst(0.0, 0.003, r.uniform(0.018, 0.028), 1.0)
    toe_t = r.uniform(0.075, 0.11)
    toe_e = burst(toe_t, 0.006, r.uniform(0.02, 0.03), r.uniform(0.35, 0.55))
    scuff_e = burst(0.01, 0.02, r.uniform(0.03, 0.05), r.uniform(0.12, 0.22))
    nz = noise(n)
    if kind == 'wood':
        thud = lp(nz, r.uniform(1400, 2000)) * heel_e + lp(noise(n), 1600) * toe_e
        body = bp(nz * (heel_e + toe_e * 0.6), r.uniform(150, 190), r.uniform(320, 420), order=3) * 2.2
        scuff = bp(noise(n), 500, 3000) * scuff_e
        x = thud * 0.55 + body + scuff
        if r.random() < 0.25:   # zaman zaman alçak, kısa döşeme gıcırtısı
            ct = np.clip(t - 0.05, 0, None)
            cr = np.sin(2 * np.pi * np.cumsum(260 + 60 * np.sin(2 * np.pi * 9 * t)) / SR) * np.exp(-ct * 14) * (t > 0.05)
            x += bp(cr, 200, 1200) * 0.05
        return reverb(lp(x, 5000), 0.35, 0.12, 3000)
    if kind == 'carpet':
        x = lp(nz, 550) * heel_e + lp(noise(n), 500) * toe_e * 0.8 + bp(noise(n), 300, 1500) * scuff_e * 0.6
        return reverb(x, 0.25, 0.06, 1500)
    if kind == 'concrete':
        x = lp(nz, 3500) * heel_e * 0.8 + lp(noise(n), 3000) * toe_e + hp(noise(n), 2500) * scuff_e * 0.6
        x += bp(nz * heel_e, 120, 260) * 1.2
        return reverb(x, 0.45, 0.14, 5000)
    if kind == 'grass':
        crunch = bp(nz, 1200, 6000) * (burst(0.0, 0.015, 0.06, 0.6) + toe_e * 0.6)
        thud = lp(noise(n), 400) * heel_e * 0.8
        return lp(crunch + thud, 7000)
    raise ValueError(kind)

# Karakter sesleri: (f0 aralığı, formant çarpanı, hece süresi, alçak geçiren, nefes, telefon hattı mı, yankı)
VOICES = {
    'ethan':  dict(f0=(118, 138), fs=1.06, dur=(0.11, 0.20), cut=2800, breath=0.06, phone=False, verb=(0.3, 0.1)),
    'daniel': dict(f0=(84, 96),   fs=0.90, dur=(0.15, 0.26), cut=2600, breath=0.10, phone=False, verb=(0.5, 0.12)),
    'mom':    dict(f0=(195, 235), fs=1.17, dur=(0.10, 0.18), cut=3400, breath=0.05, phone=True,  verb=(0.2, 0.05)),
    'dad':    dict(f0=(100, 115), fs=0.95, dur=(0.12, 0.21), cut=3000, breath=0.05, phone=True,  verb=(0.2, 0.05)),
}

def mumble(seed, voice='ethan'):
    """Anlamsız tek hece (ünsüz + ünlü): karakter konuşuyormuş gibi duyulur ama kelimeler anlaşılmaz."""
    V = VOICES[voice]
    r = np.random.default_rng(seed)
    vowels = {'a': (700, 1220, 2600), 'e': (500, 1750, 2500), 'i': (330, 2000, 2800), 'o': (480, 900, 2500),
              'u': (350, 800, 2300), 'uh': (560, 1300, 2500)}
    v = list(vowels.keys())[r.integers(len(vowels))]
    F = tuple(f * V['fs'] for f in vowels[v])
    dur = r.uniform(*V['dur'])
    n = int(dur * SR); t = np.arange(n) / SR
    f0 = r.uniform(*V['f0']) * (1 + 0.04 * np.sin(2 * np.pi * r.uniform(2, 4) * t)) * (1 - 0.06 * t / dur)
    f0 = f0 * (1 + 0.01 * noise(n).cumsum() / np.sqrt(n))          # jitter
    phase = np.cumsum(f0) / SR
    src = 2 * (phase % 1) - 1                                         # testere dişi (gırtlak)
    src = lp(src, 3500) + noise(n) * V['breath']                             # biraz nefes
    voiced = np.zeros(n)
    for f, bw, a in zip(F, (90, 120, 180), (1.0, 0.6, 0.25)):
        voiced += bp(src, max(60, f - bw), f + bw) * a
    env = np.minimum(1, t / 0.025) * np.minimum(1, (dur - t) / 0.05)
    voiced *= np.clip(env, 0, 1) ** 1.3
    cons = r.choice(['m', 'n', 'h', 't', 'k', 's', 'w', 'l', '', ''])
    pre = np.zeros(0)
    if cons in ('m', 'n', 'w', 'l'):                                  # yumuşak, burun/dudak sesi
        k = int(0.05 * SR); tk = np.arange(k) / SR
        hum = np.sin(2 * np.pi * np.cumsum(np.full(k, f0[0])) / SR) * np.minimum(1, tk / 0.015) * 0.35
        pre = lp(hum, 450)
    elif cons in ('t', 'k'):
        k = int(0.03 * SR); tk = np.arange(k) / SR
        pre = bp(noise(k), 1500 if cons == 'k' else 3000, 6000) * np.exp(-tk * 120) * 0.25
    elif cons == 's':
        k = int(0.07 * SR); tk = np.arange(k) / SR
        pre = hp(noise(k), 4500) * np.sin(np.pi * tk / tk[-1]) * 0.12
    elif cons == 'h':
        k = int(0.05 * SR); tk = np.arange(k) / SR
        pre = bp(noise(k), 600, 2500) * np.minimum(1, tk / 0.02) * 0.12
    x = np.concatenate([pre, voiced, np.zeros(int(0.03 * SR))])
    x = lp(x, V['cut'])                                               # kısık: anlaşılmasın
    if V['phone']:                                                    # telefon hattı: dar bant, hafif cızırtı
        x = bp(x, 320, 3300, 3) + noise(len(x)) * 0.004
        x = np.tanh(x * 3) / 3
    return reverb(x, *V['verb'], 2500)

def _ha(f0a, f0b, dur, fs, breath, vowel=(700, 1220, 2600), h_len=0.045, h_amp=0.35):
    """Tek gülme hecesi: nefesli 'h' + ünlü; perde f0a'dan f0b'ye kayar."""
    n = int(dur * SR); t = np.arange(n) / SR
    f0 = np.linspace(f0a, f0b, n) * (1 + 0.03 * np.sin(2 * np.pi * 6 * t))
    phase = np.cumsum(f0) / SR
    src = lp(2 * (phase % 1) - 1, 3500) + noise(n) * breath
    v = np.zeros(n)
    for f, bw, a in zip([f * fs for f in vowel], (110, 140, 200), (1.0, 0.55, 0.22)):
        v += bp(src, max(60, f - bw), f + bw) * a
    v *= np.clip(np.minimum(1, t / 0.02) * np.minimum(1, (dur - t) / 0.06), 0, 1)
    k = int(h_len * SR); tk = np.arange(k) / SR
    h = bp(noise(k), 500, 3000) * np.minimum(1, tk / 0.01) * h_amp
    return np.concatenate([h, v])

def laugh(seed, voice='ethan', creepy=False):
    """Gülme: art arda 'ha' heceleri, perde gittikçe düşer. creepy: yavaş, kalın, titrek, sonunda içe çekilen nefes."""
    V = VOICES[voice]
    r = np.random.default_rng(seed)
    lo, hi = V['f0']
    count = r.integers(5, 8) if creepy else r.integers(3, 6)
    parts = []
    for i in range(count):
        k = i / max(1, count - 1)
        base = (hi * (1.25 - 0.45 * k)) if not creepy else (hi * (1.05 - 0.35 * k))
        dur = r.uniform(0.09, 0.13) if not creepy else r.uniform(0.13, 0.2)
        syl = _ha(base, base * 0.88, dur, V['fs'], V['breath'] * (2.5 if creepy else 1.5),
                  vowel=(560, 1300, 2500) if creepy else (700, 1220, 2600))
        if creepy:  # titreyen, boğazdan gelen ses
            tt = np.arange(len(syl)) / SR
            syl = syl * (0.75 + 0.25 * np.sin(2 * np.pi * r.uniform(11, 15) * tt))
        parts.append(syl)
        parts.append(np.zeros(int((r.uniform(0.07, 0.11) if not creepy else r.uniform(0.12, 0.2)) * SR)))
    if creepy:  # sonunda dişlerin arasından içe çekilen nefes
        k = int(0.55 * SR); tk = np.arange(k) / SR
        parts.append(hp(noise(k), 2500) * np.sin(np.pi * tk / tk[-1]) ** 2 * 0.18)
    x = np.concatenate(parts)
    x = lp(x, V['cut'] + 400)
    if V['phone']:
        x = np.tanh(bp(x, 320, 3300, 3) * 3) / 3
    return reverb(x, *(V['verb'] if not creepy else (0.9, 0.22)), 2500)

def water_run(total=6.0):
    """Musluktan akan su: bant geçiren gürültü, hızlı dalgalanan parlaklık, lavaboda çarpma."""
    n = int((total + 1.0) * SR); t = np.arange(n) / SR
    x = bp(noise(n), 500, 6000, 2)
    flutter = 0.75 + 0.25 * lp(noise(n), 18) / 0.05
    x = x * np.clip(flutter, 0.3, 1.3)
    x += bp(noise(n), 150, 600) * 0.35
    return loopify(reverb(x, 0.4, 0.15, 4000), 1.0)

def clink(seed):
    """Tabak/bardak çarpması: birkaç yüksek parsiyel, hızlı sönüm."""
    r = np.random.default_rng(seed)
    n = int(0.6 * SR); t = np.arange(n) / SR
    x = np.zeros(n)
    for f in r.uniform(1800, 5200, 4):
        x += np.sin(2 * np.pi * f * t) * np.exp(-t * r.uniform(9, 22)) * r.uniform(0.4, 1)
    x += hp(noise(n), 3000) * np.exp(-t * 90) * 0.6
    return reverb(x, 0.5, 0.15, 5000)

def _chime_tone(f, n, start, amp, cracked=False, r=None):
    t = np.arange(n - start) / SR
    tone = np.zeros(len(t))
    if not cracked:
        for k, a in ((1.0, 1.0), (2.76, 0.45), (5.4, 0.22), (8.93, 0.1)):
            tone += a * np.sin(2 * np.pi * f * k * t) * np.exp(-t * (1.1 + k * 0.9))
    else:
        # Çatlak boru: kısmi sesler kaymış, ikiz frekans vuruşu (dalgalanma), tıkırtılı vızıltı, kısa sönüm.
        for k, a in ((1.0, 1.0), (2.61, 0.5), (4.95, 0.3), (7.7, 0.2)):
            tone += a * np.sin(2 * np.pi * f * k * t) * np.exp(-t * (2.2 + k * 1.3))
            tone += a * 0.8 * np.sin(2 * np.pi * f * k * 1.027 * t + 0.5) * np.exp(-t * (2.6 + k * 1.3))
        rattle = (np.sign(np.sin(2 * np.pi * 37 * t)) * 0.5 + 0.5) * bp(noise(len(t)), 1800, 5000) * np.exp(-t * 9) * 0.35
        tone = tone * (1 + 0.35 * np.sin(2 * np.pi * 23 * t)) + rattle
    out = np.zeros(n); out[start:] = tone * amp
    return out

# Annenin rüzgâr çanı: hep aynı 3 notalı motif (yüksek, alçak, ortada çatlak/akortsuz son nota). Tanınabilir olsun.
CHIME_MOTIF = (86, 79, 83)

def chime(seed, loud=False):
    r = np.random.default_rng(seed)
    total = 4.5 if loud else 3.6
    n = int(total * SR)
    x = np.zeros(n)
    gap1 = r.uniform(0.22, 0.34) * (0.85 if loud else 1.0)
    gap2 = r.uniform(0.26, 0.4) * (0.85 if loud else 1.0)
    s0 = int(r.uniform(0.0, 0.08) * SR)
    starts = (s0, s0 + int(gap1 * SR), s0 + int((gap1 + gap2) * SR))
    amps = (1.0, r.uniform(0.75, 0.95), r.uniform(0.8, 1.0))
    for i, (m, st, a) in enumerate(zip(CHIME_MOTIF, starts, amps)):
        x += _chime_tone(mtof(m), n, st, a, cracked=(i == 2), r=r)
    if loud:
        # Rüzgâr sertçe vurunca motifin ardından borular birbirine çarpar.
        for k in range(3):
            st = starts[2] + int(r.uniform(0.35, 1.1) * SR)
            m = CHIME_MOTIF[r.integers(0, 3)]
            x += _chime_tone(mtof(m), n, st, r.uniform(0.2, 0.4), cracked=(m == CHIME_MOTIF[2]))
    return reverb(x, 1.6, 0.25, 5000)

def phone_line_chime():
    """Bilinmeyen arama: hatta sadece yağmur ve uzaktan çatlak çanın motifi (telefon hattı filtresi)."""
    total = 7.0
    n = int(total * SR); t = np.arange(n) / SR
    rain_bed = bp(noise(n), 400, 3200) * 0.25 + bp(pink(n), 300, 2500) * 0.35
    c = np.zeros(n)
    ch = chime(777, True)
    st = int(2.2 * SR)
    c[st:st + min(len(ch), n - st)] = ch[:n - st] * 0.9
    hiss = hp(noise(n), 3000) * 0.03
    x = bp(rain_bed + c, 300, 3400, 3) + hiss
    # Hat cızırtısı: ara ara kısa kopmalar.
    gate = np.ones(n)
    for s in (1.4, 4.7, 5.9):
        a = int(s * SR); gate[a:a + int(0.05 * SR)] = 0.2
    return x * gate * np.clip(t / 0.15, 0, 1)

def ringtone():
    """Ethan'ın telefonunun zil sesi (özgün): yumuşak marimba arpeji, 2 tur + sessizlik; döngü."""
    total = 4.0
    n = int(total * SR); x = np.zeros(n)
    seq = (76, 79, 83, 79, 76, 79, 83, 86)
    for rep in range(2):
        for i, m in enumerate(seq):
            st = int((rep * 1.5 + i * 0.16) * SR)
            tt = np.arange(n - st) / SR
            f = mtof(m)
            tone = (np.sin(2 * np.pi * f * tt) + 0.25 * np.sin(2 * np.pi * f * 4 * tt) * np.exp(-tt * 30)) * np.exp(-tt * 7)
            x[st:] += tone * 0.6
    return x

def call_drop():
    """Hat düşünce üç kısa meşgul bip."""
    n = int(1.3 * SR); t = np.arange(n) / SR
    x = np.zeros(n)
    for k in range(3):
        on = (t >= k * 0.4) & (t < k * 0.4 + 0.18)
        x += np.sin(2 * np.pi * 480 * t) * on + np.sin(2 * np.pi * 620 * t) * on
    return lp(x, 3400) * 0.5

MUMBLE_COUNT = 18

STEP_VARIANTS = 6

if __name__ == '__main__':
    save('music_calm', music_calm(), 0.5, q=4)
    save('music_tense', music_tense(), 0.85, q=4)
    save('sting_unknown', sting_unknown(), 0.85)
    save('sting_arrival', sting_arrival(), 0.6)
    save('rain_inside', rain(False, heavy=1.0), 0.5, q=3)
    save('rain_outside', rain(True, heavy=1.0), 0.6, q=3)
    save('rain_light', rain(True, heavy=0.35), 0.45, q=3)
    save('wind', wind(), 0.5, q=3)
    save('room_tone', room_tone(), 0.35, q=3)
    for i in range(3): save(f'thunder_{i + 1}', thunder(50 + i), 0.9)
    save('doorbell', doorbell(), 0.85)
    save('knock', knock(), 0.9)
    save('knock_slow', knock(2, 0.7), 0.9)
    save('door_open', door_open(), 0.7)
    save('door_close', door_close(), 0.9)
    save('locked', locked(), 0.7)
    save('vibrate', vibrate(), 0.6)
    save('lock', deadbolt(True), 0.8)
    save('unlock', deadbolt(False), 0.8)
    save('breathing', breathing(), 0.35)
    save('hide_bed', rustle(1.1, 7), 0.6)
    save('hide_closet', rustle(0.9, 11), 0.6)
    save('notification', notification(), 0.6)
    save('click', click(), 0.5)
    save('engine', engine(), 0.6)
    save('ringback', ringback(), 0.4)
    for vi, voice in enumerate(VOICES):
        for i in range(MUMBLE_COUNT): save(f'{voice}_mumble_{i + 1}', mumble(500 + 100 * vi + i, voice), 0.6)
    for vi, voice in enumerate(VOICES):
        for i in range(3): save(f'{voice}_laugh_{i + 1}', laugh(900 + 10 * vi + i, voice, creepy=(voice == 'daniel')), 0.6)
    save('water_run', water_run(), 0.45, q=3)
    for i in range(4): save(f'chime_{i + 1}', chime(300 + i), 0.45)
    save('chime_loud', chime(320, True), 0.7)
    save('phone_line_chime', phone_line_chime(), 0.6, q=4)
    save('ringtone', ringtone(), 0.6)
    save('call_drop', call_drop(), 0.5)
    for i in range(3): save(f'dish_clink_{i + 1}', clink(70 + i), 0.5)
    for kind in ('wood', 'carpet', 'concrete', 'grass'):
        for i in range(STEP_VARIANTS):
            save(f'step_{kind}_{i + 1}', footstep(kind, {'wood': 11, 'carpet': 23, 'concrete': 37, 'grass': 41}[kind] * 100 + i),
                 {'wood': 0.55, 'carpet': 0.4, 'concrete': 0.55, 'grass': 0.45}[kind])
