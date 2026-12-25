"""Small sounds for the story. Run from the project root with Python 3 and numpy:
python3 Art/story_sounds.py
The ice also has recordings in it, which are in Art/Found. They are read with ffmpeg.
Made of noise and simple tones. The rough ones are a bit crushed so that they sit with the low resolution of the picture,
but never the ones that ring: crushing makes those sound like sand."""
import os, subprocess, wave
import numpy as np

RATE = 22050
OUT = 'Assets/Story/Sounds'
CLEAN = ('grow', 'spread', 'ice', 'crack', 'tick', 'pop')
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


def bells(time, tones, start=0.):
    """Clean tones that ring out, each with its own start."""
    out = np.zeros_like(time)
    for when, pitch, length, volume in tones:
        now = time - when - start
        out += np.where(now > 0, np.sin(2 * np.pi * pitch * now) + .25 * np.sin(4 * np.pi * pitch * now) * np.exp(-now / length * 2), 0) \
            * np.exp(-np.maximum(0, now) / length) * np.minimum(1, np.maximum(0, now) / .008) * volume
    return out


def spread():
    """Green that runs over the ground: a warm chord that opens up, with small bells on top."""
    time = t(6.5)
    shape = np.sin(np.pi * np.minimum(1, time / 6.5)) ** .8
    chord = np.zeros_like(time)
    for i, pitch in enumerate((165, 247.5, 330, 415, 495)):
        come = np.clip((time - i * .9) / 1.5, 0, 1)
        for off in (-.7, .8):
            chord += np.sin(2 * np.pi * (pitch + off) * time + i + off) * come * (.85 + .15 * np.sin(2 * np.pi * (.31 + i * .07) * time + i))
    notes = (660, 742.5, 825, 990, 1100, 1320, 990, 1237.5, 1320, 1485, 1650, 1980)
    twinkle = bells(time, [(.35 + i * .44, note, .5, .16 + .1 * np.sin(i * 2.1)) for i, note in enumerate(notes)])
    return chord * shape * .13 + twinkle * np.minimum(1, (6.5 - time) / 1.2)


def found(name, cutoff):
    """A recording, without the hiss in it."""
    raw = subprocess.run(['ffmpeg', '-v', 'error', '-i', f'Art/Found/{name}.ogg', '-ac', '1', '-ar', str(RATE), '-f', 'f32le', '-'],
                         capture_output=True, check=True).stdout
    sound = low(low(np.frombuffer(raw, '<f4').astype(float), cutoff), cutoff)
    return sound / np.abs(sound).max()


def clear(sound):
    return sound / np.abs(sound).max()


def ring_of_ice():
    """A knock that rings, and the chirp that runs away through the sheet."""
    time = t(.7)
    body = ring(time, [(212, .05, 1), (331, .04, .6), (1190, .05, .3), (1868, .035, .22), (2930, .02, .12)])
    pitch = 420 + 2600 * np.exp(-time / .035) + 500 * np.exp(-time / .16)
    chirp = np.sin(2 * np.pi * np.cumsum(pitch) / RATE) * fade(time, .11) * np.minimum(1, time / .004)
    return body + chirp * .5


def ice():
    """Something hard on thin, clear ice."""
    return at(.7, (0, found('default_ice_footstep.3', 4000)), (.01, clear(ring_of_ice()) * .25))


def crack():
    """The ice gives a little: a deep snap, and chirps from farther and farther away, like on a lake at night."""
    time = t(1.8)
    deep = np.sin(2 * np.pi * np.cumsum(62 + 120 * fade(time, .03)) / RATE) * fade(time, .2) * 1.3
    parts = [(0, deep), (0, ring_of_ice() * 1.1)]
    for when, volume, height in ((.07, .6, 1.25), (.16, .5, .9), (.34, .32, 1.1), (.62, .2, .8)):
        now = t(.6)
        pitch = height * (360 + 3000 * np.exp(-now / .045) + 420 * np.exp(-now / .2))
        parts.append((when, np.sin(2 * np.pi * np.cumsum(pitch) / RATE) * fade(now, .13) * np.minimum(1, now / .004) * volume))
    return at(1.8, (0, found('default_ice_dug', 6000)), (.12, found('default_ice_footstep.2', 6000) * .4),
              (0, clear(at(1.8, *parts)) * .35))


def tick():
    """Off the ice again."""
    time = t(.2)
    return ring(time, [(620, .025, 1), (1410, .03, .6), (2350, .02, .3)]) * np.minimum(1, time / .002)


def ignite():
    time = t(.8)
    shape = np.minimum(1, time / .09) * fade(np.maximum(0, time - .09), .22)
    return low(hiss(time), 350 + 1500 * shape) * shape * 2.4


os.makedirs(OUT, exist_ok=True)
for make in (knock, pop, whoosh, creak, crash, grow, spread, ignite, ice, crack, tick):
    sound = make()
    sound = sound / np.abs(sound).max() * .85
    end = np.linspace(1, 0, min(300, len(sound)))
    sound[-len(end):] *= end
    crushed = sound if make.__name__ in CLEAN else np.round(sound * 400) / 400
    with wave.open(f'{OUT}/{make.__name__}.wav', 'wb') as file:
        file.setnchannels(1)
        file.setsampwidth(2)
        file.setframerate(RATE)
        file.writeframes((crushed * 32767).astype('<i2').tobytes())
