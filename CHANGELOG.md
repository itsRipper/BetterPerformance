# Changelog

## 1.1.0

- ~50% more FPS in raids with many bots.
- Fixed stutter of up to a second while the game cleans up memory. One short pause is left.
- Fixed a freeze of up to 0.2 seconds each time the server sends new bots during a raid. They are now prepared one after another.
- Objects that are completely behind buildings are no longer drawn, which raises the frame rate in cities. Shadows stay the same.
- The mod itself leaves less memory behind that has to be cleaned up.
- Bots out of your sight are animated less often, which raises the frame rate with many bots. They walk as far as before.
- Fewer short freezes when many bots look for a way at the same time.
- Fixed freezes of up to 0.2 seconds when a bot wants to go somewhere that has no way to it, for example a roof.
- Memory is cleaned up every time you open the inventory after a while, and less often during play when enough memory is free.
- Fixed iron sights and other small weapon parts losing detail while adaptive detail or scope relief was active, for example on the Five-seveN.
- Adaptive detail now helps when the graphics card is the limit. It lowers ambient occlusion first, and only keeps it lowered if your frame rate improves.
- With Fika the mod no longer runs in the hideout, the same as without Fika.

## 1.0.0

First release, for SPT 5.0.

- Higher frame rate in raids with many bots, without removing or limiting them.
- Less work for the host and the Headless in Fika raids.
- Adaptive detail, only while the frame rate is below your minimum.
- Benchmark (F10) and profile (F11) to check the effect on your own PC.
