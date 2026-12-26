#!/usr/bin/env python3
"""Cuts the filmed shots to music from the game, adds the words and mixes the sound.

    python3 Tools/Trailer/cut.py <story or play> <folder with takes> <out.mp4> [height, 360 for a quick look] [crf] [preset]
"""
import importlib, os, subprocess, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont

takes, out = sys.argv[2], sys.argv[3]
height = int(sys.argv[4]) if len(sys.argv) > 4 else 1080
crf = sys.argv[5] if len(sys.argv) > 5 else "16"
preset = sys.argv[6] if len(sys.argv) > 6 else "medium"
assets = os.path.dirname(os.path.abspath(__file__)) + "/../../Assets/"
SR, FPS, W, H = 48000, 60, 320, 180

which = os.path.splitext(os.path.basename(sys.argv[1]))[0]
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
cut = importlib.import_module(which)
bar, SHOTS, WORDS, LEVEL, TOTAL, LOGO = cut.bar, cut.SHOTS, cut.WORDS, cut.LEVEL, cut.TOTAL, cut.LOGO
SNOW, INK = (255, 250, 240), (64, 43, 66)

SOUNDS = {"collideWithTreeFire": "Collide with tree and put out fire", "collideWithTree": "Collide with tree", "seedPickup": "Collect",
          "collideWithTreeSeedDrop": "Collide with tree seed drop", "splash": "SPLASH_Small_01_mono", "gettingBug": "Getting bug",
          "success": "FIREWORKS_Segment_Rockets_Explode_03_stereo", "burst": "FIREWORKS_Segment_Rockets_Explode_03_stereo"}


# ---------------------------------------------------------------- the picture
starts = [bar(n) for n, _, _ in SHOTS] + [TOTAL]
films, papers = {}, {}
for name in {name for _, name, _ in SHOTS}:
    films[name] = np.memmap(f"{takes}/{name}.rgb", np.uint8, "r").reshape(-1, H, W, 3)
    if os.path.exists(f"{takes}/{name}.rgba"):
        papers[name] = np.memmap(f"{takes}/{name}.rgba", np.uint8, "r").reshape(-1, 1080, 1920, 4)


def font(size): return ImageFont.truetype(assets + "Story/Font/Kotte.ttf", size)


def write(text, y, size=10, line=13):
    """Snow on ink, as the game writes over the world: whole pixels, the same size as the world's own."""
    image = Image.new("RGBA", (W, H))
    ink, snow = Image.new("L", (W, H)), Image.new("L", (W, H))
    for layer, spots in ((ink, [(x, z) for x in (-1, 0, 1) for z in (-1, 0, 1, 2)]), (snow, [(0, 0)])):
        draw = ImageDraw.Draw(layer)
        for i, row in enumerate(text.split("\n")):
            x = round((W - draw.textlength(row, font=font(size))) / 2)
            for dx, dy in spots: draw.text((x + dx, y + i * line + dy), row, font=font(size), fill=255)
    image.paste(INK + (255,), (0, 0, W, H), ink)
    image.paste(SNOW + (255,), (0, 0, W, H), snow)
    return np.asarray(image, np.float32)


def logo():
    sign = Image.open(assets + "UI/logo.png").convert("RGBA")
    sign = sign.crop(sign.getbbox())
    sign = sign.resize((sign.width * 2, sign.height * 2), Image.NEAREST)
    image = Image.new("RGBA", (W, H))
    image.paste(sign, ((W - sign.width) // 2, cut.LOGO_HEIGHT), sign)
    return np.asarray(image, np.float32)


titles = [(a, b, write(text, y), 0.35) for a, b, text, y in WORDS]
titles += [(LOGO, TOTAL + 1, logo(), 0.5)]
titles += [(LOGO + after, TOTAL + 1, write(text, y, size), 0.5) for after, text, y, size in cut.SIGNS]


def over(picture, layer, strength):
    alpha = layer[..., 3:] / 255 * strength
    return picture * (1 - alpha) + layer[..., :3] * alpha


def frame(i):
    t = i / FPS
    k = max(j for j in range(len(SHOTS)) if round(starts[j] * FPS) <= i)
    _, name, start = SHOTS[k]
    n = i - round(starts[k] * FPS) + round(start * FPS)
    film = films[name]
    if n >= len(film): raise SystemExit(f"{name} is too short: {n} of {len(film)}")
    picture = np.asarray(film[n][::-1], np.float32)
    if t > LOGO - 1.5: picture = picture * (1 - cut.DUSK * min(1, (t - LOGO + 1.5) / 2))
    for a, b, layer, slow in titles:
        strength = min(1, (t - a) / slow, (b - t) / slow)
        if strength > 0: picture = over(picture, layer, strength)
    if t > TOTAL - 0.8: picture = picture * max(0, (TOTAL - t) / 0.8)
    big = np.repeat(np.repeat(np.round(picture).astype(np.uint8), height // H, 0), height // H, 1)
    if name in papers:
        paper = papers[name][n][::-1][:: 1080 // height, :: 1080 // height].astype(np.float32)
        rows, columns = np.where(paper[..., 3].any(1))[0], np.where(paper[..., 3].any(0))[0]
        if len(rows):
            # Twice as large as in the game, so that it can be read in a small window too.
            bubble = np.repeat(np.repeat(paper[rows[0] : rows[-1] + 1, columns[0] : columns[-1] + 1], 2, 0), 2, 1)
            y, x = rows[-1] + 1 - bubble.shape[0], (columns[0] + columns[-1] - bubble.shape[1]) // 2
            part = (slice(y, y + bubble.shape[0]), slice(x, x + bubble.shape[1]))
            big[part] = over(big[part].astype(np.float32), bubble, 1)
    return big


# ------------------------------------------------------------------ the sound
def load(path):
    raw = subprocess.run(["ffmpeg", "-v", "error", "-i", path, "-ac", "2", "-ar", str(SR), "-f", "f32le", "-"], capture_output=True, check=True).stdout
    return np.frombuffer(raw, np.float32).reshape(-1, 2)


def soften(x, cutoff):
    """Takes the edge off."""
    from scipy.signal import butter, sosfilt
    return sosfilt(butter(2, cutoff, "low", fs=SR, output="sos"), x, axis=0).astype(np.float32)


clips = {}
def clip(name):
    if name not in clips:
        path = assets + (f"Sfx and Music/{SOUNDS[name]}.wav" if name in SOUNDS else f"Story/Sounds/{name}.wav")
        clips[name] = soften(load(path), 5500)
    return clips[name]


N = int(TOTAL * SR)
world = np.zeros((N + SR * 12, 2), np.float32)
last = {}
heard = []
for k, (_, name, start) in enumerate(SHOTS):
    shot, seconds = np.zeros_like(world[: int((starts[k + 1] - starts[k] + 1.2) * SR)]), starts[k + 1] - starts[k]
    for line in open(f"{takes}/{name}.txt"):
        when, sound, volume, pitch = line.split()
        when, volume, pitch = float(when) - start, float(volume), float(pitch)
        if not 0 <= when < seconds: continue
        sound = sound.replace("clip:", "")
        sound = {"FIREWORKS_Segment_Rockets_Explode_03_stereo": "success"}.get(sound, sound)

        # The same sound soon again is softer every time, and never a rattle.
        since = starts[k] + when - last.get(sound, (-9, 0))[0]
        again = last[sound][1] + 1 if since < 1.2 and sound in last else 0
        if since < 0.12 or again > 3: continue
        last[sound] = (starts[k] + when, again)
        volume *= 0.65 ** min(again, 5)
        x = clip(sound)
        if pitch != 1: x = np.stack([np.interp(np.arange(0, len(x) - 1, pitch), np.arange(len(x)), x[:, c]) for c in (0, 1)], 1)
        i = int(when * SR)
        x = x[: len(shot) - i]
        shot[i : i + len(x)] += x * min(volume * LEVEL.get(name, 1), 3 if sound == "burst" else 1.3)
        heard.append((round(starts[k] + when, 2), name, sound, round(volume, 2)))
    tail = int(1.2 * SR)
    shot[-tail:] *= np.linspace(1, 0, tail)[:, None] ** 2
    a = int(starts[k] * SR)
    world[a : a + len(shot)] += shot
world = world[:N]

music = np.zeros((N, 2), np.float32)
tune = load(assets + cut.MUSIC)
for begin in cut.BEGINS:
    i = int(begin * SR)
    x = tune[: max(0, N - i)].copy()
    if i:
        soft = np.linspace(0, 1, int(SR * .01))[:, None]
        x[: len(soft)] = x[: len(soft)] * soft + music[i : i + len(soft)] * (1 - soft)
    music[i:] = 0
    music[i : i + len(x)] = x
music[-int(SR * cut.FADE):] *= np.linspace(1, 0, int(SR * cut.FADE))[:, None] ** 1.5


def level(x): return 20 * np.log10(np.sqrt(np.mean(x ** 2)) + 1e-9)


def loudness(x):
    log = subprocess.run(["ffmpeg", "-hide_banner", "-f", "f32le", "-ar", str(SR), "-ac", "2", "-i", "-", "-af", "ebur128", "-f", "null", "-"],
                         input=x.astype(np.float32).tobytes(), capture_output=True).stderr.decode()
    return float(log.rsplit("I:", 1)[1].split("LUFS")[0])


# The music leads; the sounds lie low under it, and lower where it is quiet.
near = np.convolve(np.abs(music).mean(1)[::480], np.ones(150) / 150, "same")
follow = np.interp(np.arange(N), np.arange(len(near)) * 480, np.clip(near / near.max(), 0.35, 1))[:, None]
mix = music + world * follow * 0.32


def limit(x, top=0.8):
    need = np.minimum(1, top / np.maximum(1e-9, np.abs(x).max(1)))
    w = 240
    need = np.concatenate([need, np.ones(-len(need) % w)]).reshape(-1, w).min(1)
    need = np.array([need[max(0, i - 1) : i + 2].min() for i in range(len(need))])
    v, gain = 1.0, np.empty(len(need))
    for i, goal in enumerate(need):
        v = goal if goal < v else v + (goal - v) * 0.06
        gain[i] = v
    return np.clip(x * np.interp(np.arange(len(x)), np.arange(len(gain)) * w + w / 2, gain)[:, None], -top, top)


for _ in range(3): mix = limit(mix * 10 ** ((-14.5 - loudness(mix)) / 20))
print(f"{TOTAL} s, {loudness(mix):.1f} LUFS, peak {20 * np.log10(np.abs(mix).max()):.1f} dB, sounds {level(world * follow * 0.32) - level(music):.1f} dB under the music")
for when, name, sound, volume in heard:
    a, b = int(when * SR), int((when + 0.4) * SR)
    print(when, name, sound, volume, f"{level((world * follow * 0.32)[a:b]) - level(music[a:b]):.0f} dB")
print("music by bar", " ".join(f"{level(music[int(bar(n) * SR):int(bar(n + 2) * SR)]):.0f}" for n in range(0, 64, 2)))
mix.astype(np.float32).tofile(out + ".f32")

encoder = subprocess.Popen(["ffmpeg", "-v", "error", "-y", "-f", "rawvideo", "-pix_fmt", "rgb24", "-s", f"{height * 16 // 9}x{height}", "-r", str(FPS), "-i", "-",
                            "-f", "f32le", "-ar", str(SR), "-ac", "2", "-i", out + ".f32", "-vf", "scale=out_color_matrix=bt709:out_range=tv",
                            "-c:v", "libx264", "-preset", preset, "-crf", crf, "-pix_fmt", "yuv420p", "-color_range", "tv", "-colorspace", "bt709",
                            "-color_primaries", "bt709", "-color_trc", "bt709", "-c:a", "aac", "-b:a", "256k", "-movflags", "+faststart", out], stdin=subprocess.PIPE)
for i in range(round(TOTAL * FPS)): encoder.stdin.write(frame(i).tobytes())
encoder.stdin.close()
if encoder.wait(): raise SystemExit("ffmpeg failed")
os.remove(out + ".f32")
