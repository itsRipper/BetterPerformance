# Better Performance

Better Performance raises the frame rate in raids in SPT 5.0. It helps most on big maps with many bots. There is no AI limiter: all bots stay active and hits are calculated as before.

**Same bots, less work for your PC.** Bots keep EFT's own AI: the same aim, vision, hearing and decisions. Better Performance changes how much work they cost, not how they play.

## Features

### Bots and physics

- **Lighter bot AI:** EFT recalculates which players and bots are enemies for every bot group on every frame. This now happens ten times a second, which frees up a lot of CPU time in raids with many bots. Bots fight, see and hear as before.
- **Faster hitbox updates:** hitboxes of moving bots are updated together instead of one at a time. They are always up to date when a bullet or melee attack is checked.
- **Smoother bot spawns:** a few bot bodies are built in advance, and new bots are prepared one after another instead of all at once.
- **Lighter hidden bots:** bots out of your sight are animated every fourth frame. They keep walking and fighting, and bots that see an enemy are not affected.
- **No freezes from path searches:** EFT can freeze for up to 0.2 seconds when a bot wants to reach a place without a way to it, for example a roof. Such searches now end almost immediately.

### Memory

- **Cleanup in small steps:** EFT could freeze for up to a second while it cleaned up memory. This now happens in small steps, or while your inventory is open.

### Graphics

- **Objects behind buildings:** objects that are completely hidden are no longer drawn. Shadows stay the same.
- **Lamp optimisation:** EFT keeps thousands of lamps active even when they give no light. These are switched off until they are needed, with no visible difference.
- **Adaptive detail:** if your FPS drops below a minimum you choose, ambient occlusion, distant objects and shadows are reduced step by step. Ambient occlusion is only reduced if that helps on your PC. Full detail returns when the FPS recovers.
- **Better FPS with scopes:** magnified scopes make the game draw the world twice. While you aim, the area around the scope is drawn with less distant detail. The view through the scope is not changed.

## Benchmark results

Measured in single player with version 1.1.0, in raids with 31 to 48 characters. The gain is largest with many bots, where the processor limits the frame rate.

| Map | FPS without | FPS with | Gain | 1% low without | 1% low with | Gain |
|---|---:|---:|---:|---:|---:|---:|
| Customs | 114 | 167 | +47% | 60 | 92 | +53% |
| Streets of Tarkov | 79 | 112 | +42% | 51 | 67 | +32% |

"1% low" is the average FPS of the slowest 1% of frames. Higher means fewer noticeable drops.

| Freezes in the first 4 minutes on Streets | Without | With | Change |
|---|---:|---:|---:|
| Frames over 25 ms | 9.7 | 6.0 | -38% |
| Frames over 35 ms | 4.3 | 2.0 | -53% |

Averages of three raids each. The number varies from raid to raid.

**Test system**

- AMD Ryzen 7 7800X3D, NVIDIA GeForce RTX 4090, 32 GB RAM, Windows 11
- SPT 5.0.0 with no other gameplay mods
- 3440x1440, graphics on High, no upscaling, no FPS limit
- Bot amount set to High, clear weather

**Method**

- All values are averages of three raids per map, each after a fresh start of the game.
- FPS: the mod was switched off and on within the same raid while running, at two places per map, in eight pairs of 7 seconds each.
- Freezes: counted over 4 minutes in separate raids, three with and three without the mod.

Your results depend on your PC, settings, map and number of bots. If your graphics card is the limit, for example at maximum settings, the gain can be smaller. You can run the same comparison yourself with F10.

## Measure it yourself

- **F10** runs the benchmark: about two minutes, split into four sections without and four with the mod. The report lists average FPS, 1% lows and the slowest frame of every section. Keep doing the same thing while it runs.
- **F11** measures what takes up the frame time, including your other mods.

Results are saved in `BepInEx/BetterPerformance`.

## Fika co-op

Better Performance works in Fika 3.0 raids, and not every player needs it. The host gains the most. A Headless works too, but lighter hidden bots have no effect there. If you join someone else's raid, you may not notice a difference.

## Known limitations

- Occasional short freezes can still happen.
- Bots can take up to 0.1 seconds longer to recognise someone as a new enemy.
- The benchmark does not cover bot bodies that are already built.
- If another mod already changes certain bot functions, lighter hidden bots stay off. The BepInEx log then names the function.
- Avoid using it together with other performance mods. They may change the same parts of EFT, which can cause errors or crashes.
- The scope setting does nothing while you wear thermal goggles.

## Requirements

- SPT 5.0 (Escape from Tarkov 1.3.5.1.48982). On any other EFT version the mod stays off.

## Installation

Close the game, then extract `BetterPerformance-1.1.0.zip` into the SPT folder containing `EscapeFromTarkov.exe`.

## Configuration

Use the BepInEx configuration manager (F12) or edit `BepInEx/config/itsripper.betterperformance.cfg`. Changes apply during the raid.

| Setting | Default | Description |
|---|---|---|
| Adaptive detail, Minimum FPS | true, 50 | Lower ambient occlusion and distant detail below this frame rate. |
| Scope relief | true | Less detail around a magnified scope. |
| Fewer hostility checks | true | Recalculate enemies ten times a second instead of every frame. |
| Grouped physics updates | true | Update the hitboxes of moving bots together. |
| Skip dark lamps | true | Switch off lamps that give no light. |
| Animate hidden bots less | true | Animate bots out of your sight every fourth frame. |
| Skip hidden ammo belts | true | Do not animate ammo belts of mounted guns that are out of sight. |
| Skip objects behind walls | true | Do not draw objects that buildings hide completely. |
| Clean up memory in the inventory | true | Clean up memory while your inventory is open, and less often during play. |
| Keep memory cleanup in small steps | true | Stop background work from forcing a whole memory cleanup at once. |
| Spread bot path searches | true | Spread path searches over a few frames and skip those that would fail. |
| Prepare bots one by one | true | Prepare new bots over many frames instead of all at once. |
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
