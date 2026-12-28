using BepInEx.Logging;

namespace BetterPerformance.Game;

internal sealed class Optimisations(IOptimisation[] all, ManualLogSource log)
{
    private readonly HashSet<IOptimisation> _running = [];
    private readonly HashSet<IOptimisation> _failed = [];

    public bool Suspended { get; set; }

    public string Active => string.Join(",", all.Where(item => item.Enabled && !_failed.Contains(item)).Select(item => item.Name));

    public void Tick(float deltaTime)
    {
        foreach (var item in all)
        {
            if (_failed.Contains(item)) continue;
            try
            {
                var wanted = item.Enabled && !Suspended;
                if (wanted && _running.Add(item)) item.Start();
                else if (!wanted && _running.Remove(item)) item.Stop();
                if (wanted) item.Tick(deltaTime);
            }
            catch (Exception exception)
            {
                _failed.Add(item);
                log.LogError($"BP_FAILED {item.Name} is off for the rest of this raid: {exception}");
                Stop(item);
            }
        }
    }

    public void StopAll()
    {
        foreach (var item in all) Stop(item);
        _failed.Clear();
        Suspended = false;
    }

    private void Stop(IOptimisation item)
    {
        if (!_running.Remove(item)) return;
        try { item.Stop(); }
        catch (Exception exception) { log.LogError($"BP_STOP_FAILED {item.Name} {exception}"); }
    }
}
