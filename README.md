# After the Fire
![After The Fire - GGJ22 by Johan, August and Jonas](afterthefire_header.png)

Made during Global Game Jam 2022 with the theme: Duality.

You can get it for Mac and Windows here: https://www.522.games/games/after-the-fire

The first version, from 2022, is still on itch: https://augustalex.itch.io/after-the-fire (tag `itch-2022`).

## Credits:
Johan  - Game Artist:  https://johanhandin.com/

August - Programmer and Designer: https://augustalex.itch.io/

Jonas - Sound, VFX, Programmer, Composer, Stressed: https://www.instagram.com/jonassandstedt/?hl=en

More music and sounds by PeriTune, Kevin MacLeod, HorrorPen, Otto Halmén, SoundKit, InspectorJ and Angel_Perez_Grandi. See [CREDITS.md](CREDITS.md) for the titles and licences.

## Game description

On midwinter night every island sends up a firework and makes a wish. In the morning there is smoke in the air, and the forest has burned. You are Kotte, a small hedgehog who rolls into a snowball. Put out the fires, help your neighbours to build up their islands again, and find out what really fell from the sky that night. The game is about duality: fire and ice, destruction and healing. You are both the villain and the hero.

The snow is real. The ball grows by picking it up, leaves tracks that stay, and can lay it down again as ramps, walls and towers. Snow never comes from nowhere and never just disappears: what the ball picks up is what it can lay down, and holes fill up when snow is poured into them. Every quest is about using it: digging, reaching, filling, sheltering, drawing, racing, aiming, jumping and, in the end, carrying something warm through the cold.

When the story is over, everybody goes home, and there is more to do: a giant pine far out in the snow desert, a violet cone that sings, a race against all the others, shooting stars to catch, and a kite.

| | Keyboard | Gamepad | Touch |
|---|---|---|---|
| Roll | WASD | Left stick | Left thumb, anywhere on the left side |
| Look | Mouse | Right stick | Swipe on the right side |
| Faster | Shift | RB | Push the stick far out |
| Jump | Space | A | JUMP |
| Dig | Left mouse button or C | RT | DIG |
| Lay snow | Ctrl or right mouse button | LT | BUILD |
| Roll up, stand up, talk, and whatever the game offers to do on the spot | E | B | USE |
| Dive (once learned) | E in the air | B in the air | USE in the air |
| Fly the kite (once you have it) | Hold Space in the air, and dig to sink | Hold A in the air, and RT to sink | Hold JUMP in the air, and DIG to sink |
| Plant a cone, throw snow (once learned) | Q | X | THROW |
| Unfold the note with the plan, and again to follow another quest | Tab | D-pad up | Tap the note |
| Kotte's book: things to do, map, friends, skills and settings | I or Esc | Start | Tap the book |

The game saves by itself.

## Building and developing

Make sure you have Unity 7000.0.0b2 installed (a beta), clone this project, and open it with Unity. The main scene is `Assets/Scenes/_Main.unity`.

The simulation runs in Unity Entities and Unity Physics:

- `Assets/Ecs` holds the simulation: snow, world streaming, the ball, the hedgehog, trees, fires and islands.
- `ProceduralLandscapeGenerator` starts it. It turns the prefabs and the scene's colliders into entities when the scene loads, so there are no subscenes to bake.
- `Assets/Scripts` holds what stays as GameObjects: animation, cameras, UI and sound. `WorldPresenter` tells them what happened in the simulation.
- `Assets/Story` holds the story. Each file in `Chapters` is one quest line, written from top to bottom as a list of steps with their dialogue. `Scripts/Step.cs` has the kinds of steps. Steps are saved by number, so when you add or remove one in the middle of a chapter, raise the version in `SaveGame.cs` and say there how to move old saved games.
- `Story.cs` and its parts run it all: `StoryCamera.cs` has the title screen, the cutscenes and the camera of conversations. The text, the notes and the book are drawn on paper made by `Paper.cs`, on a canvas of 640x360.
- `Art/pixel_font.py` makes the handmade pixel font, `Assets/Story/Font/Kotte.ttf`. Run it with Python 3 and fontTools.
- `Art/story_props.py` makes the story's models in Blender. Run it with `Blender -b --factory-startup -P Art/story_props.py`, and then choose After the Fire > Rebuild story assets in Unity. `Art/story_sounds.py` makes the small sounds, with Python 3 and numpy. `Art/green_music.py` makes the music of an island that turns green. `Island.cs` lets the green spread in time with it.
- `StoryBuilding.cs` has what the player gets to watch: handing things over, buildings that go up, and islands that turn green. `Growth.cs` paints ash and grass on a map of the world, and `Shaders/Growth.hlsl` draws that on the islands. `FarSnow.cs` draws all the snow in the world where no tiles are loaded, so that the world doesn't end when the air is clear. `Mood.cs` tells `WorldStreamingSystem` how far one can see through the haze, and islands and trees are put there before they come into sight.
- `RockGround.cs` evens out the islands, which are made of flat triangles, so that the ball rolls as smoothly there as in the snow.
- `IceStorm.cs` is the end of the world. The snow ends 500 m from the middle (`SnowMath.SnowEnds`), nobody lives on the ice beyond it, and a storm sends whoever goes too far back to Home.

- `TouchControls.cs` draws the stick and the buttons for touch screens and reads the fingers. `Ui.Keys` names the keys, buttons or touch controls in the texts, whichever the player uses. The ball rolls slower for those who touch, and races are fitted to that.

For iPhone and iPad, install Unity's iOS Build Support. This writes an Xcode project (leave out `-simulator` for a real phone):

    Unity -batchmode -nographics -quit -projectPath . -buildTarget iOS -executeMethod BuildScript.iOS -simulator -buildOutput Builds/iOS

The snow is one grid of heights (`SnowField`) that slides along with the player. The ball rolls on the same heights that it changes and that are drawn, so what you see is what you roll on.

Run the tests in Window > General > Test Runner, under EditMode. `StoryTests` plays every chapter to its end and climbs every island. `GameplayTests` checks the ball, the snow and the trees. `TouchTests` plays with fingers. `SmoothTests` measures how much the ball jolts on every island, and writes it to `Logs`. The tests keep away from your own saved game.

`Assets/Story/Scripts/PlayTime.cs` sends how long the game is played, as `after-the-fire`. Players turn it off on the last page of Kotte's book, under Share play time. The rules are in `play/README.md` of the fttg repo.

To measure performance, start a build with the environment variable `ATF_BENCHMARK` set to an output folder. It plays a scripted run and writes frame times and screenshots there. `ATF_BENCHMARK_SECONDS` sets the length.
