using BepInEx.Configuration;
using UnityEngine;

namespace BetterPerformance;

internal sealed class Settings(ConfigFile config)
{
    public ConfigEntry<bool> QuietCollection { get; } = config.Bind("1. Smooth frames", "Clean up memory in the inventory", true,
        "Cleans up memory while your inventory is open and, with enough free memory, waits longer before doing it during play. The short freeze this causes then happens less often in a fight.");
    public ConfigEntry<bool> WorkerCleanup { get; } = config.Bind("1. Smooth frames", "Keep memory cleanup in small steps", true,
        "Stops background work from forcing a whole memory cleanup at once, which makes the game stutter for up to a second.");
    public ConfigEntry<bool> BotPaths { get; } = config.Bind("1. Smooth frames", "Spread bot path searches", true,
        "Bots that look for a way at the same moment do so one after another over a few frames, and searches that would fail anyway are left out.");
    public ConfigEntry<bool> BotBatches { get; } = config.Bind("1. Smooth frames", "Prepare bots one by one", true,
        "The server sends new bots in large groups. They are prepared over many frames instead of all at once, which freezes the game for a moment.");
    public ConfigEntry<bool> PacedCollection { get; } = config.Bind("1. Smooth frames", "Paced memory cleanup", false,
        "Cleans up memory in many short steps instead of a few long ones. Can cost frame rate: compare with the benchmark before keeping it.");
    public ConfigEntry<float> CollectionStepMs { get; } = config.Bind("1. Smooth frames", "Cleanup step (ms)", 1f,
        new ConfigDescription("Time per frame while a cleanup is running.", new AcceptableValueRange<float>(0.25f, 3f)));
    public ConfigEntry<int> CollectAfterMegabytes { get; } = config.Bind("1. Smooth frames", "Cleanup after (MB)", 256,
        new ConfigDescription("Memory the game may add before the next cleanup starts.", new AcceptableValueRange<int>(64, 1024)));
    public ConfigEntry<bool> MainThreadPriority { get; } = config.Bind("1. Smooth frames", "Prioritise main thread", false,
        "Keeps the game's main thread from waiting behind its own background threads. Compare with the benchmark before keeping it.");

    public ConfigEntry<bool> AdaptiveDetail { get; } = config.Bind("2. Frame rate", "Adaptive detail", true,
        "Reduces ambient occlusion, distant detail and shadow distance only while the frame rate stays below the minimum, and restores them afterwards.");
    public ConfigEntry<int> MinimumFps { get; } = config.Bind("2. Frame rate", "Minimum FPS", 50,
        new ConfigDescription("Adaptive detail does nothing above this frame rate.", new AcceptableValueRange<int>(30, 200)));
    public ConfigEntry<bool> ScopeRelief { get; } = config.Bind("2. Frame rate", "Scope relief", true,
        "While you look through a magnified scope, the view around it is drawn with less distant detail. The scope picture stays the same.");
    public ConfigEntry<bool> HostilityChecks { get; } = config.Bind("2. Frame rate", "Fewer hostility checks", true,
        "Bot groups check who is friend or enemy ten times a second instead of every frame.");
    public ConfigEntry<bool> GroupedPhysics { get; } = config.Bind("2. Frame rate", "Grouped physics updates", true,
        "Characters pass their new positions to the physics engine together instead of one by one.");
    public ConfigEntry<bool> DarkLamps { get; } = config.Bind("2. Frame rate", "Skip dark lamps", true,
        "Lamps the game has dimmed to zero are switched off until they shine again. The picture stays the same.");
    public ConfigEntry<bool> HiddenBelts { get; } = config.Bind("2. Frame rate", "Skip hidden ammo belts", true,
        "Ammunition belts of mounted machine guns are not animated while the gun is out of sight.");
    public ConfigEntry<bool> HiddenBots { get; } = config.Bind("2. Frame rate", "Animate hidden bots less", true,
        "Bots out of your sight are animated every fourth frame. They walk as far and fight as before. Bots that see an enemy are not affected.");
    public ConfigEntry<bool> HiddenObjects { get; } = config.Bind("2. Frame rate", "Skip objects behind walls", true,
        "Objects that are completely behind buildings are no longer drawn. They appear before you can see them, and shadows stay the same.");
    public ConfigEntry<bool> SpareCharacters { get; } = config.Bind("2. Frame rate", "Prepare characters early", true,
        "Keeps a few characters prepared, so that the game does not freeze for a moment when bots spawn.");
    public ConfigEntry<bool> AllProcessors { get; } = config.Bind("2. Frame rate", "Use all processor threads", false,
        "Overrides the game's 'use only physical cores' option during raids. Compare with the benchmark before keeping it.");

    public ConfigEntry<KeyCode> BenchmarkKey { get; } = config.Bind("3. Measure", "Benchmark key", KeyCode.F10,
        "In a raid: compares the frame rate with Better Performance off and on. Press again to cancel.");
    public ConfigEntry<int> BenchmarkBlockSeconds { get; } = config.Bind("3. Measure", "Benchmark seconds per section", 15,
        new ConfigDescription("Four sections are measured with Better Performance off and four with it on.", new AcceptableValueRange<int>(5, 60)));
    public ConfigEntry<KeyCode> ProfileKey { get; } = config.Bind("3. Measure", "Profile key", KeyCode.F11,
        "In a raid: measures what the frame time is spent on. Lowers the frame rate while it runs.");
    public ConfigEntry<int> ProfileSeconds { get; } = config.Bind("3. Measure", "Profile seconds", 20,
        new ConfigDescription("Length of a profile.", new AcceptableValueRange<int>(5, 120)));
}
