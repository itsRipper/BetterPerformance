# Better Performance

Better Performance raises the frame rate in raids in SPT 5.0. It helps most on big maps with many bots. There is no AI limiter: all bots stay active and hits are calculated as before.

## Features

### Bots and physics

- **Lighter bot AI:** EFT recalculates which players and bots are enemies for every bot group on every frame. This now happens ten times a second, which frees up a lot of CPU time in raids with many bots. Bots fight, see and hear as before.
- **Faster hitbox updates:** hitboxes of moving bots are updated together instead of one at a time. They are always up to date when a bullet or melee attack is checked.
- **Smoother bot spawns:** a few bot bodies are built in advance, so the game has less work at the moment a bot spawns.

### Graphics

- **Lamp optimisation:** EFT keeps thousands of lamps active even when they give no light. These are switched off until they are needed, with no visible difference.
- **Adaptive detail:** if your FPS drops below a minimum you choose, distant objects and shadows are reduced step by step. Full detail returns when the FPS recovers.
- **Better FPS with scopes:** magnified scopes make the game draw the world twice. While you aim, the area around the scope is drawn with less distant detail. The view through the scope is not changed.

## Benchmark results

Measured in single player at 3440x1440 with version 1.0.0. The gain is largest on maps with many bots, where the processor limits the frame rate.

| Map | Bots | FPS without | FPS with | Gain | 1% low without | 1% low with |
|---|---:|---:|---:|---:|---:|---:|
| Customs | about 38 | 126 | 149 | +19% | 56 | 76 |
| Interchange | about 53 | 87 | 99 | +14% | 56 | 69 |
| Streets of Tarkov | about 45 | 88 | 100 | +13% | 56 | 58 |
| Factory | about 18 | 135 | 134 | 0% | 76 | 78 |

"1% low" is the average FPS of the slowest 1% of frames. Higher means fewer noticeable drops.

**Test system**

- AMD Ryzen 7 7800X3D, NVIDIA GeForce RTX 4090, 32 GB RAM, Windows 11
- SPT 5.0.0 with no other gameplay mods
- 3440x1440 borderless
- Bot amount set to High

**Method**

- The mod was switched off and on within the same raid, in eight sections of 15 seconds each, four without and four with the mod.
- The first two seconds of every section were not counted.
- Streets is the average of two raids, the other maps are one raid each.

Your results depend on your PC, settings, map and number of bots. If your graphics card is the limit, for example at maximum settings, the gain can be smaller. You can run the same comparison yourself with F10.

## Measure it yourself

- **F10** runs the benchmark: about two minutes, split into four sections without and four with the mod. The report lists average FPS, 1% lows and the slowest frame of every section. Keep doing the same thing while it runs.
- **F11** measures what takes up the frame time, including your other mods.

Results are saved in `BepInEx/BetterPerformance`.

## Fika co-op

Better Performance works in Fika 3.0 raids, and not every player needs it. The host gains the most. If you join someone else's raid, you may not notice a difference.

## Known limitations

- Occasional short freezes can still happen.
- Bots can take up to 0.1 seconds longer to recognise someone as a new enemy.
- The benchmark does not cover bot bodies that are already built.
- The scope setting does nothing while you wear thermal goggles.

## Requirements

- SPT 5.0 (Escape from Tarkov 1.3.5.1.48982). On any other EFT version the mod stays off.

## Installation

Close the game, then extract `BetterPerformance-1.0.0.zip` into the SPT folder containing `EscapeFromTarkov.exe`.

## Configuration

Use the BepInEx configuration manager (F12) or edit `BepInEx/config/itsripper.betterperformance.cfg`. Changes apply during the raid.

| Setting | Default | Description |
|---|---|---|
| Adaptive detail, Minimum FPS | true, 50 | Lower distant detail below this frame rate. |
| Scope relief | true | Less detail around a magnified scope. |
| Fewer hostility checks | true | Recalculate enemies ten times a second instead of every frame. |
| Grouped physics updates | true | Update the hitboxes of moving bots together. |
| Skip dark lamps | true | Switch off lamps that give no light. |
| Prepare characters early | true | Build a few bot bodies before they are needed. |
| Paced memory cleanup | false | Clean up memory in many small steps. |
| Prioritise main thread | false | Give the game's main thread priority over its background threads. |
| Use all processor threads | false | Override EFT's "use only physical cores" during raids. |
| Benchmark key, Profile key | F10, F11 | Start or cancel a measurement. |

The three settings that are off by default help on some PCs and cost FPS on others. Try them with the benchmark.

## Uninstallation

Delete `BepInEx/plugins/BetterPerformance`.

## Building

You need the .NET 10 SDK. No game files are required.

```
dotnet build client -c Release
dotnet run --project tests
```

## Licence

MIT.
