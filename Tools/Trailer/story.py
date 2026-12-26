"""The first trailer: the story, to the game's finale. Quiet, big, quiet."""

# "Dawning Tale" has a bar every 1.4118 s, the first one at 0.42 s.
def bar(n): return 0 if n == 0 else 0.42 + 1.41176 * n


# Bar where it begins, take, and second in the take. The full orchestra comes in on bar 36, and the last deep chord at 83.0 s.
SHOTS = [
    (0, "open", 0.75), (3, "night", 1.35), (6, "answers", 0.6),
    (8, "morning", 1.0), (10, "burning", 0.5),
    (12, "roll", 0.75), (16, "roll", 8.4),
    (18, "fire1", 0.87), (20, "climb", 0.8), (21, "fire2", 1.6), (23, "leap", 0.705),
    (25, "bo", 1.0), (28, "mill", 1.6), (30, "bridge", 7.2), (32, "twins", 0.5), (34, "plant", 0.6),
    (36, "green1", 0.3), (38, "green2", 0.3), (39, "race-start", 2.35), (40, "race", 2.7), (41, "pine", 2.4), (43, "violet", 4.2), (45, "kite", 11.3),
    (50, "frost", 0.0), (54, "carry", 2.65),
]
TOTAL = 92.0

# Where the words stand: from, to, middle of the picture, height.
WORDS = [
    (6.5, 10.9, "On midwinter night,\nevery island sent up a firework.", 22),
    (12.2, 16.7, "In the morning,\nthe forest had burned.", 22),
    (17.8, 21.0, "You are a small hedgehog.", 26),
    (73.0, 78.0, "There is one fire\nyou must not put out.", 22),
]
LOGO = 83.0
LOGO_HEIGHT = 22
SIGNS = [(1.4, "522.games", 112, 20), (2.6, "Music: \"Dawning Tale\" by PeriTune, CC BY 4.0", 160, 10)]
DUSK = 0.35

MUSIC = "Story/Music/finale.mp3"
BEGINS = [0]
FADE = 1.2

# How loud a take's own sounds are, where they aren't as loud as the others.
LEVEL = {"night": 5, "answers": 5, "fire1": 2.5, "leap": 6, "green1": 1.6, "green2": 1.6}
