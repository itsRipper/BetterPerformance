using BepInEx.Logging;
using Comfort.Common;
using EFT;
using UnityEngine;

namespace BetterPerformance.Game;

internal sealed class Raid(Settings settings, Optimisations optimisations, SpareCharacters spares, ManualLogSource log)
{
    private const string Hideout = "hideout";

    private readonly Benchmark _benchmark = new(settings, optimisations, log);
    private readonly Profile _profile = new(settings, log);
    private int _worldId;
    private bool _started;
    private bool _loading;
    private string _map = "";

    public void Update(float deltaTime)
    {
        var world = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance : null;
        var worldId = world != null ? world.GetInstanceID() : 0;
        if (worldId != _worldId)
        {
            End();
            _worldId = worldId;
            // Wait for this event, because EFT runs a full garbage collection while it creates the raid.
            _loading = worldId != 0 && world!.TryCast<HideoutGameWorld>() == null;
            if (_loading)
            {
                spares.Start();
                world!.AfterGameStarted += (Action)(() => Begin(worldId));
            }
        }
        if (_loading) PrepareCharacters(deltaTime);
        if (!_started) return;
        try { Tick(deltaTime); }
        catch (Exception exception)
        {
            log.LogError($"BP_FAILED Better Performance is off for the rest of this raid: {exception}");
            End();
        }
    }

    public void End()
    {
        if (!_started) return;
        _started = false;
        _benchmark.Cancel();
        _profile.Cancel();
        optimisations.StopAll();
    }

    // Building a character takes one long frame, which the loading screen hides.
    private void PrepareCharacters(float deltaTime)
    {
        try { if (spares.Enabled) spares.Tick(deltaTime); }
        catch (Exception exception)
        {
            _loading = false;
            log.LogError($"BP_FAILED No characters are prepared while loading: {exception}");
        }
    }

    private void Begin(int worldId)
    {
        if (worldId != _worldId) return;
        _loading = false;
        _map = Singleton<GameWorld>.Instance.LocationId;
        // With Fika the hideout has the same world type as a raid. Story scenes have no location.
        if (string.IsNullOrEmpty(_map) || _map == Hideout) return;
        _started = true;
        log.LogDebug($"BP_RAID map={_map}");
    }

    private void Tick(float deltaTime)
    {
        // The profiler slows EFT down and would ruin a benchmark.
        if (Input.GetKeyDown(settings.BenchmarkKey.Value) && !_profile.Running) _benchmark.Toggle(_map);
        if (Input.GetKeyDown(settings.ProfileKey.Value) && !_benchmark.Running) _profile.Toggle(_map);
        optimisations.Tick(deltaTime);
        _benchmark.Tick();
        _profile.Tick();
    }
}
