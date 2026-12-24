"""Draws the game's handwritten pixel font and writes it to Assets/Story/Font/Kotte.ttf.

Run with: python3 Art/pixel_font.py   (needs fontTools)
Every glyph is a list of rows from the top. Row 7 is the last one above the baseline, and two more hang below it.
"""
import os
from fontTools.fontBuilder import FontBuilder
from fontTools.pens.ttGlyphPen import TTGlyphPen

PIXEL = 100
GLYPHS = {
    'A': ".##. #..# #..# #### #..# #..# #..#", 'B': "###. #..# #..# ###. #..# #..# ###.",
    'C': ".### #... #... #... #... #... .###", 'D': "###. #..# #..# #..# #..# #..# ###.",
    'E': "#### #... #... ###. #... #... ####", 'F': "#### #... #... ###. #... #... #...",
    'G': ".### #... #... #.## #..# #..# .###", 'H': "#..# #..# #..# #### #..# #..# #..#",
    'I': "### .#. .#. .#. .#. .#. ###", 'J': "..## ...# ...# ...# ...# #..# .##.",
    'K': "#..# #..# #.#. ##.. #.#. #..# #..#", 'L': "#... #... #... #... #... #... ####",
    'M': "#...# ##.## #.#.# #.#.# #...# #...# #...#", 'N': "#..# ##.# ##.# #.## #.## #..# #..#",
    'O': ".##. #..# #..# #..# #..# #..# .##.", 'P': "###. #..# #..# ###. #... #... #...",
    'Q': ".##. #..# #..# #..# #..# #.#. .#.#", 'R': "###. #..# #..# ###. #.#. #..# #..#",
    'S': ".### #... #... .##. ...# ...# ###.", 'T': "##### ..#.. ..#.. ..#.. ..#.. ..#.. ..#..",
    'U': "#..# #..# #..# #..# #..# #..# .##.", 'V': "#...# #...# #...# #...# .#.#. .#.#. ..#..",
    'W': "#...# #...# #...# #.#.# #.#.# ##.## #...#", 'X': "#..# #..# .##. .##. .##. #..# #..#",
    'Y': "#...# #...# .#.#. ..#.. ..#.. ..#.. ..#..", 'Z': "#### ...# ..#. .#.. .#.. #... ####",
    'a': "- - .##. ...# .### #..# .###", 'b': "#... #... ###. #..# #..# #..# ###.",
    'c': "- - .## #.. #.. #.. .##", 'd': "...# ...# .### #..# #..# #..# .###",
    'e': "- - .##. #..# #### #... .###", 'f': ".## #.. ### #.. #.. #.. #..",
    'g': "- - .### #..# #..# #..# .### ...# .##.", 'h': "#... #... ###. #..# #..# #..# #..#",
    'i': "# . # # # # #", 'j': ".# .. .# .# .# .# .# .# #.",
    'k': "#... #... #..# #.#. ##.. #.#. #..#", 'l': "#. #. #. #. #. #. .#",
    'm': "- - ##.#. #.#.# #.#.# #.#.# #.#.#", 'n': "- - ###. #..# #..# #..# #..#",
    'o': "- - .##. #..# #..# #..# .##.", 'p': "- - ###. #..# #..# #..# ###. #... #...",
    'q': "- - .### #..# #..# #..# .### ...# ...#", 'r': "- - #.# ##. #.. #.. #..",
    's': "- - .### #... .##. ...# ###.", 't': ".#. .#. ### .#. .#. .#. .##",
    'u': "- - #..# #..# #..# #..# .###", 'v': "- - #...# #...# .#.#. .#.#. ..#..",
    'w': "- - #.#.# #.#.# #.#.# #.#.# .#.#.", 'x': "- - #..# #..# .##. #..# #..#",
    'y': "- - #..# #..# #..# #..# .### ...# .##.", 'z': "- - #### ..#. .#.. #... ####",
    '0': ".##. #..# #..# #..# #..# #..# .##.", '1': ".#. ##. .#. .#. .#. .#. ###",
    '2': ".##. #..# ...# ..#. .#.. #... ####", '3': "###. ...# ...# .##. ...# ...# ###.",
    '4': "#..# #..# #..# #### ...# ...# ...#", '5': "#### #... ###. ...# ...# #..# .##.",
    '6': ".##. #... #... ###. #..# #..# .##.", '7': "#### ...# ...# ..#. ..#. .#.. .#..",
    '8': ".##. #..# #..# .##. #..# #..# .##.", '9': ".##. #..# #..# .### ...# ...# .##.",
    '.': "- - - - - - #", ',': "- - - - - - .# #.", ':': "- - - # . . #", ';': "- - - .# .. .. .# #.",
    '!': "# # # # # . #", '?': ".##. #..# ...# ..#. .#.. .... .#..", "'": "# #", '"': "#.# #.#",
    '-': "- - - - ###", '+': "- - ... .#. ### .#. ...", '=': "- - - ### ... ###", '/': "..# ..# .#. .#. .#. #.. #..",
    '\\': "#.. #.. .#. .#. .#. ..# ..#", '(': ".# #. #. #. #. #. .#", ')': "#. .# .# .# .# .# #.",
    '[': "## #. #. #. #. #. ##", ']': "## .# .# .# .# .# ##", '<': "- ..# .#. #.. .#. ..#", '>': "- #.. .#. ..# .#. #..",
    '*': "- #.# .#. #.#", '#': "- .#.#. ##### .#.#. ##### .#.#.", '%': "#..# ...# ..#. .##. .#.. #... #..#",
    '&': ".#.. #.#. .#.. #.## #.#. #.#. .#.#", '_': "- - - - - - - ####", '|': "# # # # # # # # #",
    '~': "- - - .#.# #.#.", '\u2026': "- - - - - - #.#.#", '\u2019': "# #", '\u2014': "- - - - #####",
    # Small pictures: done, to do, now, going on, heart.
    '\u2713': "- .....# ....#. #..#.. .##... .#....", '\u25a1': "- ##### #...# #...# #...# #####",
    '\u25ba': "- #... ##.. ###. ##.. #...", '\u25bc': "- - ##### .###. ..#..", '\u2665': "- .#.#. ##### ##### .###. ..#..",
}
ACCENTS = {'\u00e5': ('a', ".#. .#."), '\u00e4': ('a', "- #.#"), '\u00f6': ('o', "- #.#"), '\u00e9': ('e', "..# .#."),
           '\u00c5': ('A', None), '\u00c4': ('A', None), '\u00d6': ('O', None)}


def rows(text):
    result = [r if r != '-' else '' for r in text.split(' ')]
    width = max(len(r) for r in result)
    return [r.ljust(width, '.') for r in result], width


def cells(text):
    lines, width = rows(text)
    return {(x, 6 - y) for y, line in enumerate(lines) for x, mark in enumerate(line) if mark == '#'}, width


def outline(filled):
    """Walks around the edge of the filled squares, so that no seams show between them."""
    edges = {}
    for x, y in filled:
        for start, end, other in (((x, y), (x, y + 1), (x - 1, y)), ((x, y + 1), (x + 1, y + 1), (x, y + 1)),
                                  ((x + 1, y + 1), (x + 1, y), (x + 1, y)), ((x + 1, y), (x, y), (x, y - 1))):
            if other not in filled:
                edges.setdefault(start, []).append(end)
    loops = []
    while edges:
        first = here = next(iter(edges))
        loop, came = [], None
        while True:
            options = edges[here]
            pick = options[0]
            if len(options) > 1 and came:  # Two squares that touch at a corner stay apart.
                right = (came[1], -came[0])
                pick = next((o for o in options if (o[0] - here[0], o[1] - here[1]) == right), pick)
            options.remove(pick)
            if not options:
                del edges[here]
            step = (pick[0] - here[0], pick[1] - here[1])
            if step != came:
                loop.append(here)
            here, came = pick, step
            if here == first:
                break
        loops.append(loop)
    return loops


def draw(filled):
    pen = TTGlyphPen(None)
    for loop in outline(filled):
        points = [(x * PIXEL, y * PIXEL) for x, y in loop]
        pen.moveTo(points[0])
        for point in points[1:]:
            pen.lineTo(point)
        pen.closePath()
    return pen.glyph()


def main():
    glyphs, metrics, characters = {'.notdef': draw(set())}, {'.notdef': (400, 0)}, {}

    def add(character, filled, width):
        name = f'uni{ord(character):04X}'
        glyphs[name] = draw(filled)
        metrics[name] = ((width + 1) * PIXEL, min((x for x, _ in filled), default=0) * PIXEL)
        characters[ord(character)] = name

    for character, text in GLYPHS.items():
        add(character, *cells(text))
    for character, (base, mark) in ACCENTS.items():
        filled, width = cells(GLYPHS[base])
        dots = cells(mark)[0] if mark else {(0, 8), (width - 1, 8)} if character != '\u00c5' else {(1, 8), (2, 8)}
        add(character, filled | dots, width)
    add(' ', set(), 2)

    builder = FontBuilder(10 * PIXEL, isTTF=True)
    builder.setupGlyphOrder(list(glyphs))
    builder.setupCharacterMap(characters)
    builder.setupGlyf(glyphs)
    builder.setupHorizontalMetrics(metrics)
    builder.setupHorizontalHeader(ascent=8 * PIXEL, descent=-2 * PIXEL)
    builder.setupNameTable({'familyName': 'Kotte', 'styleName': 'Regular'})
    builder.setupOS2(sTypoAscender=8 * PIXEL, sTypoDescender=-2 * PIXEL, usWinAscent=9 * PIXEL, usWinDescent=2 * PIXEL)
    builder.setupPost()
    path = os.path.join(os.path.dirname(__file__), '..', 'Assets', 'Story', 'Font', 'Kotte.ttf')
    os.makedirs(os.path.dirname(path), exist_ok=True)
    builder.save(path)
    print('Wrote', os.path.normpath(path), len(characters), 'characters')


if __name__ == '__main__':
    main()
