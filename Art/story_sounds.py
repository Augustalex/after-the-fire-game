"""Small sounds for the story. Run from the project root with Python 3 and numpy:
python3 Art/story_sounds.py
Made of noise and simple tones, a bit crushed so that they sit with the low resolution of the picture."""
import os, wave
import numpy as np

RATE = 22050
OUT = 'Assets/Story/Sounds'
noise = np.random.default_rng(4)


def t(seconds): return np.arange(int(seconds * RATE)) / RATE
def fade(time, length): return np.exp(-time / length)
def hiss(time): return noise.uniform(-1, 1, len(time))


def low(sound, cutoff):
    """Takes away what is brighter than the cutoff, which may change along the way."""
    share = 1 - np.exp(-2 * np.pi * np.broadcast_to(cutoff, sound.shape) / RATE)
    out, last = np.empty_like(sound), 0.
    for i, (x, a) in enumerate(zip(sound, share)):
        last += a * (x - last)
        out[i] = last
    return out


def ring(time, tones): return sum(v * np.sin(2 * np.pi * f * time) * fade(time, d) for f, d, v in tones)


def at(length, *parts):
    out = np.zeros(int(length * RATE))
    for start, part in parts:
        i = int(start * RATE)
        n = min(len(part), len(out) - i)
        out[i:i + n] += part[:n]
    return out


def knock():
    """A hammer on wood."""
    time = t(.22)
    return ring(time, [(410, .03, 1), (640, .02, .6), (1130, .012, .4), (190, .05, .7)]) + hiss(time) * fade(time, .004) * .8


def pop():
    """Something small comes out of the ground."""
    time = t(.16)
    return np.sin(2 * np.pi * np.cumsum(280 + 620 * (time / .16) ** .6) / RATE) * np.sin(np.pi * np.minimum(1, time / .16)) ** .7


def whoosh():
    time = t(.32)
    shape = np.sin(np.pi * time / .32) ** 2
    return low(hiss(time), 500 + 2600 * shape) * shape * 2.2


def creak():
    """A trunk that begins to give way: clicks that come closer and closer."""
    parts, now, pause = [], .0, .085
    while now < .78:
        time = t(.05)
        pitch = noise.uniform(.85, 1.15) * (330 + now * 260)
        parts.append((now, (ring(time, [(pitch, .012, 1), (pitch * 2.7, .006, .7)]) + hiss(time) * fade(time, .003)) * (.4 + now)))
        now += pause * noise.uniform(.6, 1.3)
        pause *= .93
    return at(.9, *parts)


def crash():
    """The trunk hits the ground."""
    time = t(1.1)
    boom = np.sin(2 * np.pi * np.cumsum(38 + 60 * fade(time, .07)) / RATE) * fade(time, .22) * 1.4
    snow = low(hiss(time), 300 + 2400 * fade(time, .12)) * fade(time, .2) * 1.6
    splinters = [(noise.uniform(.0, .32), knock() * noise.uniform(.15, .45)) for _ in range(7)]
    return at(1.1, (0, boom + snow), *splinters)


def grow():
    """A soft bell, for flowers that open. Played at different pitches."""
    time = t(1.1)
    return ring(time, [(660, .32, 1), (1320, .2, .35), (1987, .1, .18)]) * np.minimum(1, time / .006)


def spread():
    """Green that runs over the ground: a long rustle that rises."""
    time = t(6.5)
    shape = np.sin(np.pi * np.minimum(1, time / 6.5)) ** .8
    rustle = low(hiss(time), 500 + 1500 * time / 6.5) * shape * (.75 + .25 * np.sin(2 * np.pi * 5.5 * time) * np.sin(2 * np.pi * .7 * time))
    chord = sum(np.sin(2 * np.pi * f * time + i) * np.clip((time - i * .9) / 1.5, 0, 1) for i, f in enumerate((165, 247.5, 330, 415, 495)))
    return rustle * .8 + chord * shape * .13


def ignite():
    time = t(.8)
    shape = np.minimum(1, time / .09) * fade(np.maximum(0, time - .09), .22)
    return low(hiss(time), 350 + 1500 * shape) * shape * 2.4


os.makedirs(OUT, exist_ok=True)
for make in (knock, pop, whoosh, creak, crash, grow, spread, ignite):
    sound = make()
    sound = sound / np.abs(sound).max() * .85
    end = np.linspace(1, 0, min(300, len(sound)))
    sound[-len(end):] *= end
    crushed = np.round(sound * 400) / 400
    with wave.open(f'{OUT}/{make.__name__}.wav', 'wb') as file:
        file.setnchannels(1)
        file.setsampwidth(2)
        file.setframerate(RATE)
        file.writeframes((crushed * 32767).astype('<i2').tobytes())
