using System.Diagnostics;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using BetterPerformance.Game;
using SPTushonka.Reflection.Patching;

namespace BetterPerformance;

[BepInPlugin("itsripper.betterperformance", "Better Performance", "1.1.0")]
[BepInDependency("com.sptushonka.core")]
public sealed class Plugin : BasePlugin
{
    private const string SupportedGame = "1.3.5.48982";

    public override void Load()
    {
        var game = FileVersionInfo.GetVersionInfo(Path.Combine(BepInEx.Paths.GameRootPath, "EscapeFromTarkov.exe"));
        var installed = $"{game.FileMajorPart}.{game.FileMinorPart}.{game.FileBuildPart}.{game.FilePrivatePart}";
        if (installed != SupportedGame)
        {
            Log.LogError($"Better Performance stays off: it supports EFT {SupportedGame}, this is {installed}.");
            return;
        }
        var settings = new Settings(Config);
        try
        {
            ScopeRelief.Install();
            HostilityChecks.Install();
            DarkLamps.Install();
            HiddenBelts.Install();
            GroupedPhysics.Install();
        }
        finally { ModulePatch.Summarise("Better Performance"); }
        NativeHook.Log = Log;
        try { HiddenBots.Install(); }
        catch (Exception exception) { Log.LogError($"BP_FAILED HiddenBots stays off: {exception}"); }
        try { BotPaths.Install(); }
        catch (Exception exception) { Log.LogError($"BP_FAILED BotPaths stays off: {exception}"); }
        try { BotBatches.Install(); }
        catch (Exception exception) { Log.LogError($"BP_FAILED BotBatches stays off: {exception}"); }
        try { QuietCollection.Install(); }
        catch (Exception exception) { Log.LogError($"BP_FAILED QuietCollection cannot delay cleanups: {exception}"); }
        try { WorkerCleanup.Install(); }
        catch (Exception exception) { Log.LogError($"BP_FAILED WorkerCleanup stays off: {exception}"); }
        try { HiddenObjects.Install(); }
        catch (Exception exception) { Log.LogError($"BP_FAILED HiddenObjects stays off: {exception}"); }
        var spares = new SpareCharacters(settings, Log);
        AddComponent<PerformanceDriver>().Raid = new Raid(settings, new Optimisations(
        [
            new QuietCollection(settings),
            new WorkerCleanup(settings),
            new BotPaths(settings),
            new BotBatches(settings),
            new PacedCollection(settings, Log),
            new MainThreadPriority(settings),
            new AdaptiveDetail(settings, Log),
            new ScopeRelief(settings, Log),
            new HeldItemDetail(settings),
            new HostilityChecks(settings),
            new DarkLamps(settings),
            new HiddenBelts(settings),
            new HiddenObjects(settings),
            new HiddenBots(settings),
            spares,
            new GroupedPhysics(settings),
            new AllProcessors(settings, Log)
        ], Log), spares, Log);
    }
}
