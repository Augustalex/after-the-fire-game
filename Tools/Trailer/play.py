"""The second trailer: play, to Jonas's own tune. No words, the pictures tell it."""

# The tune has 102 beats a minute, four in a bar, and goes round after 48 bars. Its first beat is at 0.04 s. It comes in
# sections of six bars: a soft one, two lively ones that both end in a short drum break, and one that goes elsewhere.
# After those four it is taken from the beginning again, which is what follows them in the game as well.
def bar(n): return 0 if n == 0 else 0.0425 + 2.35288 * n


# Bar where it begins, take, and second in the take. What lands, lands on a beat.
SHOTS = [
    # What a day is like, and what went wrong.
    (0, "boing", 0.36), (2, "night", 2.1), (3, "answers", 0.6), (4, "redlight", 0.0), (5, "morning", 1.0),
    # Snow against fire. The break is Bo's.
    (6, "roll", 2.3), (7, "fire1", 1.11), (8, "climb", 0.9), (9, "fire2", 1.6), (10, "leap", 1.53), (11, "hmph", 1.1),
    # Building it up again. The break is a long way down.
    (12, "plant", 0.6), (13, "mill", 2.0), (14, "bridge", 8.4), (14.5, "twins", 0.6), (15.5, "targets", 1.6), (16, "hoop", 0.3), (17, "cannonball", 0.32),
    # And then all of it.
    (18, "green1", 0.6), (19, "race-start", 2.35), (20, "race", 2.9), (20.5, "chase", 8.2), (22, "pine", 2.89), (23, "leapoff", 1.3), (24, "kite", 13.0),
    # Somebody is shy, and then isn't.
    (25, "shy", 0.0),
]
TOTAL = bar(30)

WORDS = []
LOGO = bar(27)
LOGO_HEIGHT = 6
SIGNS = [(1.18, "522.games", 84, 20), (2.35, "Music by Jonas Sandstedt", 106, 10)]
DUSK = 0.2

MUSIC = "Sfx and Music/Duality Music Färd.wav"
BEGINS = [0, bar(24) - 0.0425]
FADE = 2.5

# How loud a take's own sounds are, where they aren't as loud as the others.
LEVEL = {"night": 5, "answers": 5, "fire1": 3, "leap": 2, "fire2": 0.7, "green1": 1.6, "plant": 0.7, "pine": 0.7, "race-start": 0.7}
