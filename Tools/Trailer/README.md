# Trailer

Films the real game and cuts it into a trailer. Nothing in the game itself changes: everything happens in a copy of the
project, which `film.sh` makes. There are two trailers from the same shots:

- `story.py`, 92 seconds to the finale: everything burned in one night, and a small hedgehog with a snowball makes it green again.
- `play.py`, 71 seconds to Jonas's tune: mostly playing. No words, the story is in the pictures.

Who started the fire and how it ends is left for the players.

## How

```sh
Tools/Trailer/film.sh /tmp/atf /tmp/takes open night answers morning burning roll fire1 fire2 leap climb bo mill bridge plant \
    green1 green2 race pine violet kite frost carry loops swerve redlight hmph targets hoop cannonball chase leapoff shy
python3 Tools/Trailer/cut.py play /tmp/takes trailer.mp4           # 1920 x 1080, 60 frames a second
python3 Tools/Trailer/cut.py play /tmp/takes quick.mp4 360 20 veryfast
```

Needs ffmpeg, and Python with numpy, scipy and pillow. One shot takes 10 to 30 seconds to film, and all of them need about
8 GB. Two copies can film different shots at the same time. Delete the copy and the takes afterwards, and keep videos out of git.

- `TrailerShots.cs` has the shots. A shot begins with a saved game (which islands burn, which quests are done), and says how
  the ball rolls and where the camera is.
- `Film.cs` saves every frame, 320 x 180 as the game draws it, and writes down which sound is heard when. `Pilot` steers the
  ball along a line, `Eye` holds the camera when the game's own doesn't. Time stands still between frames, so nothing stutters.
- `story.py` and `play.py` say which shot comes on which bar of the music, and `cut.py` puts it together and mixes the sound.

## Good to know

- Batch mode draws no interface. `Film.Roll(name, true)` films it as a second picture.
- Every game fades in, so a shot starts five seconds later. The story camera glides to its place, which takes three more.
- The finale is never cut. It has a bar every 1.4118 s from 0.42 s, holds its breath before 34.3 s, the full orchestra comes in
  at 51.2 s, and the last deep chord at 83.0 s.
- Jonas's tune has a bar every 2.3529 s from 0.04 s. In `play.py` what lands lands on a beat, and the jokes are on the drum breaks.
- The game's sounds are played low, without their sharp edge, and the same sound at most four times in a row.

## Credits

Music: "Dawning Tale" by Sei Mutsuki (PeriTune), CC BY 4.0, which is the game's own finale, and Jonas Sandstedt's tune from the
game. The first trailer names its music at the end, as the licence asks.
All sounds are the game's own, see `CREDITS.md`.
