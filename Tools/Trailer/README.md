# Trailer

Films the real game and cuts it into a 92 second trailer. Nothing in the game itself changes: everything happens in a copy
of the project, which `film.sh` makes.

It sells one thought: everything burned in one night, and a small hedgehog with a snowball makes it green again. Who
started the fire and how it ends is left for the players.

## How

```sh
Tools/Trailer/film.sh /tmp/atf /tmp/takes open night answers morning burning roll fire1 fire2 leap climb bo mill bridge plant \
    green1 green2 race pine violet kite frost carry
python3 Tools/Trailer/cut.py /tmp/takes trailer.mp4           # 1920 x 1080, 60 frames a second
python3 Tools/Trailer/cut.py /tmp/takes quick.mp4 360 20 veryfast
```

Needs ffmpeg, and Python with numpy, scipy and pillow. One shot takes 10 to 30 seconds to film, and all of them need about
6 GB. Two copies can film different shots at the same time. Delete the copy and the takes afterwards, and keep videos out of git.

- `TrailerShots.cs` has the shots. A shot begins with a saved game (which islands burn, which quests are done), and says how
  the ball rolls and where the camera is.
- `Film.cs` saves every frame, 320 x 180 as the game draws it, and writes down which sound is heard when. `Pilot` steers the
  ball along a line, `Eye` holds the camera when the game's own doesn't. Time stands still between frames, so nothing stutters.
- `cut.py` has the cut, the words, and the mix. Every cut lies on a bar of the music.

## Good to know

- Batch mode draws no interface. `Film.Roll(name, true)` films it as a second picture.
- Every game fades in, so a shot starts five seconds later. The story camera glides to its place, which takes three more.
- The music is never cut. It has a bar every 1.4118 s from 0.42 s, holds its breath before 34.3 s, the full orchestra comes in
  at 51.2 s, and the last deep chord at 83.0 s.
- The game's sounds are played low, without their sharp edge, and the same sound at most four times in a row.

## Credits

Music: "Dawning Tale" by Sei Mutsuki (PeriTune), CC BY 4.0. It is the game's own finale, and the trailer names it at the end.
All sounds are the game's own, see `CREDITS.md`.
