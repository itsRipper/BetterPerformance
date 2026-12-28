using System.Diagnostics;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using BetterPerformance.Game;
using SPTushonka.Reflection.Patching;

namespace BetterPerformance;

[BepInPlugin("itsripper.betterperformance", "Better Performance", "1.0.0")]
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
            GroupedPhysics.Install();
        }
        finally { ModulePatch.Summarise("Better Performance"); }
        var spares = new SpareCharacters(settings, Log);
        AddComponent<PerformanceDriver>().Raid = new Raid(settings, new Optimisations(
        [
            new PacedCollection(settings, Log),
            new MainThreadPriority(settings),
            new AdaptiveDetail(settings, Log),
            new ScopeRelief(settings, Log),
            new HostilityChecks(settings),
            new DarkLamps(settings),
            spares,
            new GroupedPhysics(settings),
            new AllProcessors(settings, Log)
        ], Log), spares, Log);
    }
}
