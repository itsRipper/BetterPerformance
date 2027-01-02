using BepInEx.Logging;
using Comfort.Common;
using Diz.Jobs;
using EFT;

namespace BetterPerformance.Game;

// EFT prepares characters for bots while it loads, but on SPT 5.0.0 that fails on the first one, and every bot is then built
// within a single frame when it spawns. This keeps a few ready, built by EFT in small steps.
internal sealed class SpareCharacters(Settings settings, ManualLogSource log) : IOptimisation
{
    private const int Spares = 8;
    private const float SecondsBetweenChecks = 0.25f;

    private Il2CppSystem.Threading.Tasks.Task? _expansion;
    private float _wait;
    private bool _failed;

    public string Name => "SpareCharacters";
    public bool Enabled => settings.SpareCharacters.Value;

    public void Start()
    {
        _expansion = null;
        _wait = 0f;
        _failed = false;
    }

    public void Tick(float deltaTime)
    {
        _wait -= deltaTime;
        if (_failed || _wait > 0f) return;
        _wait = SecondsBetweenChecks;

        if (_expansion is { IsCompleted: false }) return;
        if (_expansion is { IsFaulted: true })
        {
            _failed = true;
            log.LogWarning($"BP_SPARES The game cannot prepare characters in this raid: {_expansion.Exception?.Message}");
            return;
        }
        if (!Singleton<ObjectsFactory>.Instance._pools.TryGetValue(ObjectsFactory.PoolsCategory.Raid, out var pools)) return;
        var characters = pools.PlayerAssetPool;
        if (characters == null || characters.IsDisposed || characters._isExpandPoolInProgress) return;
        var missing = Spares - characters.CurrentPoolSize;
        if (missing > 0) _expansion = characters.ExpandPool(missing, JobYieldPriority.Low, pools._poolCancellationSource.Token, Name);
    }

    // EFT clears the prepared characters itself when the raid ends.
    public void Stop() { }
}
