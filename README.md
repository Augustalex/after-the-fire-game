# After the Fire
![After The Fire - GGJ22 by Johan, August and Jonas](afterthefire_header.png)

Made during Global Game Jam 2022 with the theme: Duality.

You can play it here: https://augustalex.itch.io/after-the-fire

## Credits:
Johan  - Game Artist:  https://johanhandin.com/

August - Programmer and Designer: https://augustalex.itch.io/

Jonas - Sound, VFX, Programmer, Composer, Stressed: https://www.instagram.com/jonassandstedt/?hl=en

## Game description

OH NO, you have accidentally put the forest on fire in the preparation for your BIG party!!!! Now you need to save your hedgehog friends by putting out the fires and collect pinecones to regrow the forest. Maybe you can find some tasty beetles to make your famous beelte stew. Press E to Roll or Unroll. Press SHIFT to collect snow and grow your snowball. Roll on trees to collect pinecones. Roll on fire to put it out. Talk to your friends the regrow the forest. The game is about duality: Fire and Ice Destruction and Healing You are both the villian and the hero.

## Building and developing

Make sure you have Unity 7000.0.0b2 installed (a beta), clone this project, and open it with Unity. The main scene is `Assets/Scenes/_Main.unity`.

The simulation runs in Unity Entities and Unity Physics:

- `Assets/Ecs` holds the simulation: snow, world streaming, the ball, the hedgehog, trees, fires and islands.
- `ProceduralLandscapeGenerator` starts it. It turns the prefabs and the scene's colliders into entities when the scene loads, so there are no subscenes to bake.
- `Assets/Scripts` holds what stays as GameObjects: animation, cameras, UI, sound, dialogue and quests. `WorldPresenter` tells them what happened in the simulation.

Run the tests in Window > General > Test Runner, under EditMode. `GameplayTests` plays the main scene from the first pine cone to the finished stew.

To measure performance, start a build with the environment variable `ATF_BENCHMARK` set to an output folder. It plays a scripted run and writes frame times and screenshots there. `ATF_BENCHMARK_SECONDS` sets the length.
