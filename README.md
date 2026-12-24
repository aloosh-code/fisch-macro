# Fisch Macro

A small Christmas-themed Windows app that casts, clears SHAKE prompts and reels in the Roblox game Fisch. It can also place crab cages, fish while they fill, and take them back.

It looks at the screen and sends normal mouse and keyboard input. It does not read or change Roblox's memory or files, and it only sends input while Roblox is the active window.

> **Ban risk:** check the current macro rules in the official Fisch Discord before using this. Sharing macros has been reported as a bannable offence.

## Use

1. Open `Fisch Macro.exe`.
2. In Fisch, equip your rod and face the water.
3. Press **Start fishing**.

| Key | Action |
| --- | --- |
| F4 | Save the spot for crab cages |
| F6 | Start or stop |
| F7 | Save a screenshot of the game to `snapshots` |
| F8 | Close the app |

Clearing SHAKE prompts uses Roblox's UI navigation, so turn on **UI Navigation Toggle** in the Roblox settings and keep its default key.

## Crab cages

1. Put your crab cages and your rod in the item bar, and stand next to the water.
2. Hold a cage, point the mouse where it turns green, and press **F4**. Put the cage away and keep the camera like that.
3. Under **Cages**, choose how many to place (up to 10,000) and how long to wait after the last one.
4. Press **Start fishing**.

If you have fewer cages than that, it places all but one, because the game only offers to take cages back while you hold one. It places the cages, fishes until the time is up, takes the cages back and starts over. It only clicks while the cage glows green, and it watches the number on the cage's item slot to see whether each one was placed or taken back.

## Tuning

Settings are saved in `Fisch Macro settings.txt` next to the app. Any field of `Cfg` in `source/Core.cs` can be added there as `Name=value`, for example `BarColor=#F4F4F4` for a rod that recolors the reel bar.

## Build

Needs only Windows, which includes the compiler:

```powershell
powershell -ExecutionPolicy Bypass -File source\build.ps1
```

Offline checks that send no input: `"Fisch Macro.exe" --selftest result.txt`

## Status

Bar position, colors and cast time were measured from one 1920x1080 recording with one rod. The color of the bar while the fish is outside it is an estimate.

Placing cages follows a recording. Taking them back has been tested only on a simulated screen: how a full cage looks in the game has not been seen, so the app goes by time. 10 minutes is what guides give for the Reinforced Crab Cage.

## License

[MIT](LICENSE)
