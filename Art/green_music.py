"""The music of an island that turns green. Run from the project root with Python 3 and numpy:
python3 Art/green_music.py
In C and as fast as the main tune, so that the two can follow each other. The first bar is for the camera to get there. Then
the green spreads for three bars, and the chord they lead up to comes when the whole island is green. Island.cs has the same
times. There is no noise in it on purpose: a rising hiss sounds like sand."""
import wave
import numpy as np

RATE = 44100
OUT = 'Assets/Story/Sounds/green.wav'
BEAT = 60 / 102
BAR = 4 * BEAT
FULL = 4 * BAR
LENGTH = FULL + 3 * BAR + 5.5
NOTES = dict(C=0, D=2, E=4, F=5, G=7, A=9, B=11)
mix = np.zeros((int(LENGTH * RATE), 2))
far = np.zeros_like(mix)
chance = np.random.default_rng(3)


def pitch(note): return 440 * 2 ** ((NOTES[note[0]] + 12 * (int(note[1]) + 1) - 69) / 12)


def add(sound, start, volume, pan=0., space=.3):
    """Pan goes from -1 to 1. Space is how much of it echoes."""
    i = max(0, int(start * RATE))
    sound = sound[:len(mix) - i] * volume
    sides = np.array([np.cos((pan + 1) * np.pi / 4), np.sin((pan + 1) * np.pi / 4)])
    mix[i:i + len(sound)] += sound[:, None] * sides
    far[i:i + len(sound)] += sound[:, None] * sides * space


def shape(time, length, rise, fall):
    return np.minimum(1, time / rise) ** 1.3 * np.where(time < length, 1, np.exp(-(time - length) / fall))


def pad(note, start, length, volume, rise=.5, fall=.35, pan=0.):
    """The warm chord of the first version: clean tones, two of each that beat slowly against each other."""
    time = np.arange(int((length + fall * 5) * RATE)) / RATE
    f = pitch(note)
    for side, off in ((-1, -.7), (1, .8)):
        tone = sum(v * np.sin(2 * np.pi * (f * k + off) * time + k + off) for k, v in ((1, 1), (2, .3), (3, .1)))
        sway = .88 + .12 * np.sin(2 * np.pi * .37 * time + f)
        add(tone * sway * shape(time, length, rise, fall), start, volume, np.clip(pan + side * .5, -1, 1), .5)


def strings(note, start, length, volume, bright, rise=.12, fall=.22, pan=0.):
    """Four players a bit out of tune. Bright is where the tone gets dull, in Hz, from the beginning to the end of the note."""
    time = np.arange(int((length + fall * 5) * RATE)) / RATE
    f = pitch(note)
    cut = np.interp(time, (0, length), bright)
    vibrato = .0035 * np.sin(2 * np.pi * 5.1 * time) * np.minimum(1, time / .6)
    for i, cents in enumerate((-9, -3, 4, 10)):
        phase = 2 * np.pi * np.cumsum(f * 2 ** (cents / 1200) * (1 + vibrato)) / RATE + chance.uniform(0, 6.28)
        tone = np.zeros_like(time)
        for k in range(1, 26):
            if f * k > 9000: break
            tone += np.sin(phase * k) / k * 1 / (1 + (f * k / cut) ** 4)
        add(tone * shape(time, length, rise, fall), start, volume * .5, np.clip(pan + (i - 1.5) * .35, -1, 1), .4)


def bell(note, start, volume, ring=.45, pan=0.):
    """The same bell as "grow" in story_sounds.py."""
    time = np.arange(int(ring * 6 * RATE)) / RATE
    f = pitch(note)
    tone = sum(v * np.sin(2 * np.pi * f * k * time) * np.exp(-time / (ring * d)) for k, d, v in ((1, 1, 1), (2, .62, .35), (3.01, .3, .18)))
    add(tone * np.minimum(1, time / .004), start, volume, pan, .6)


def drum(note, start, volume, ring=.5):
    """A big soft drum with a tone. The upper ones are what a phone can play."""
    time = np.arange(int(ring * 6 * RATE)) / RATE
    f = pitch(note)
    bend = np.cumsum(1 + .5 * np.exp(-time / .03)) / RATE
    tone = sum(v * np.sin(2 * np.pi * f * k * bend) * np.exp(-time / (ring * d)) for k, d, v in ((1, 1, 1), (1.5, .6, .5), (2, .5, .6), (3, .3, .35), (4, .18, .25)))
    add(tone * np.minimum(1, time / .002), start, volume, 0., .35)


def echo(sound, seconds=2.6):
    """A big room."""
    time = np.arange(int(seconds * RATE)) / RATE
    out = np.zeros_like(sound)
    for side in (0, 1):
        room = np.random.default_rng(side).normal(size=len(time)) * np.exp(-time / (seconds / 5)) * np.minimum(1, time / .02)
        size = 2 ** int(np.ceil(np.log2(len(sound) + len(room))))
        pitches = np.fft.rfftfreq(size, 1 / RATE)
        tame = 1 / (1 + (pitches / 3800) ** 4) * (pitches / 180) ** 2 / (1 + (pitches / 180) ** 2)
        out[:, side] = np.fft.irfft(np.fft.rfft(sound[:, side], size) * np.fft.rfft(room, size) * tame, size)[:len(sound)]
    return out / np.sqrt(np.sum(np.exp(-2 * time / (seconds / 5))))


# ---- The camera gets there: the chord opens, tone by tone --------------------------------------------------------------
for i, note in enumerate(('C3', 'G3', 'C4', 'E4')):
    pad(note, i * BEAT * .8, BAR - i * BEAT * .8, .1 + .012 * i, .7)
for i, note in enumerate(('G4', 'C5', 'E5')): bell(note, BEAT * (2 + i * .5), .09 + .02 * i, pan=-.3 + i * .3)

# ---- The green spreads: up through F, G, A minor and G to C -------------------------------------------------------------
chords = [  # start and length in bars, bass, chord, what the high strings play, and what the bells climb through
    (1, 1, 'F2', ('C4', 'F4', 'A4'), ('A4', 'C5'), 'F4 A4 C5 F5 A4 C5 F5 A5'),
    (2, 1, 'G2', ('D4', 'G4', 'B4'), ('B4', 'D5'), 'G4 B4 D5 G5 B4 D5 G5 B5'),
    (3, .5, 'A2', ('E4', 'A4', 'C5'), ('E5',), 'A4 C5 E5 A5 C5 E5 A5 C6'),
    (3.5, .5, 'B2', ('D4', 'G4', 'B4'), ('G5',), 'B4 D5 G5 B5 D5 G5 B5 D6'),
]
for start, length, bass, chord, lead, climb in chords:
    grown = (start - 1) / 3
    then = grown + length / 3
    when, long = start * BAR, length * BAR - .05
    bright = (700 + 2600 * grown ** 1.4, 700 + 2600 * then ** 1.4)
    loud = .055 + .1 * grown ** 1.2
    pad(bass, when, long, .13 + .08 * grown, .25)
    for i, note in enumerate(chord):
        pad(note, when, long, .07 + .035 * grown, .3, pan=(i - 1) * .3)
        strings(note, when, long, loud, bright, pan=(i - 1) * .5)
    strings(bass, when, long, loud * 1.2, bright)
    strings(bass[0] + str(int(bass[1]) + 1), when, long, loud, bright)
    for i, note in enumerate(lead): strings(note, when + i * long / len(lead), long / len(lead), loud * 1.35, (bright[0] * 1.6, bright[1] * 1.6), .1)
    climb = climb.split()
    for i, note in enumerate(climb):
        bell(note, when + i * length * BAR / 8, .1 + .1 * grown + .008 * i, pan=np.sin(i * 1.7 + start) * .6)

# A drum that comes closer, and a harp that runs up to the chord.
for i in range(16): drum('G2' if i >= 8 else 'A2', 3 * BAR + i * BAR / 16, .015 + .12 * (i / 15) ** 1.8, .16)
run = [n + o for o in '456' for n in 'CDEFGAB'][4:21]
for i, note in enumerate(run): bell(note, FULL - BEAT * 1.15 * (1 - i / len(run)), .04 + .09 * i / len(run), .3, -.7 + 1.4 * i / len(run))

# ---- The whole island is green ------------------------------------------------------------------------------------------
drum('C2', FULL, .62, .8)
drum('G2', FULL, .2, .5)
for i, note in enumerate(('C5', 'G5', 'C6', 'E6', 'G6')): bell(note, FULL + i * .012, .2 - .02 * i, 1.3, -.6 + i * .3)
after = [  # start and length in bars, bass, chord and lead
    (4, 1, 'C2', ('C3', 'G3', 'C4', 'E4', 'G4', 'C5'), (('G5', 0, 2.95), ('C6', 0, 2.95), ('G5', 3, .95)), 1.),
    (5, 1, 'F2', ('C3', 'F3', 'A3', 'C4', 'F4', 'A4'), (('A5', 0, 1.95), ('F5', 2, 1), ('G5', 3, .95)), .78),
    (6, 1.1, 'C2', ('C3', 'G3', 'C4', 'E4', 'G4'), (('E5', 0, 4.2),), .55),
]
for start, length, bass, chord, lead, loud in after:
    when, long = start * BAR, length * BAR - .04
    last = start == 6
    bright = (4200 * loud, 2600 * loud)
    fall = 3.2 if last else .3
    pad(bass, when, long, .22 * loud, .02, fall)
    strings(bass, when, long, .2 * loud, bright, .03, fall)
    for i, note in enumerate(chord):
        side = (i / (len(chord) - 1) - .5) * 1.4
        pad(note, when, long, .1 * loud, .03, fall, side * .5)
        strings(note, when, long, .125 * loud, bright, .03, fall, side)
    for note, beat, beats in lead: strings(note, when + beat * BEAT, beats * BEAT, .2 * loud, (bright[0] * 1.5, bright[1] * 1.5), .04, fall, .1)
for i, note in enumerate('G5 C6 E6 G6 E6 C6 G5 E5 A5 C6 F6 C6 A5 F5 G5 B5 C6 G5 E5 C5'.split()):
    bell(note, FULL + (i + 1) * BEAT * .5, .13 * .95 ** i, .7, np.sin(i * 1.9) * .7)
drum('F2', FULL + BAR, .2, .5)
drum('C2', FULL + 2 * BAR, .22, .7)

sound = mix + echo(far) * .9
sound = sound / np.abs(sound).max() * 1.5
sound = np.tanh(sound) / np.tanh(1.5) * .92
# It dies away slowly. Music.cs keeps quiet for a while after it.
end = int(6 * RATE)
sound[-end:] *= (np.linspace(1, 0, end) ** 1.2)[:, None]
with wave.open(OUT, 'wb') as file:
    file.setnchannels(2)
    file.setsampwidth(2)
    file.setframerate(RATE)
    file.writeframes((sound * 32767).astype('<i2').tobytes())
print(f'full at {FULL:.2f} s, {LENGTH:.1f} s long')
