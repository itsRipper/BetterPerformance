using System.Reflection;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace BetterPerformance.Game;

// Every bot group checks all friend-or-enemy rules against every living character on every frame, which takes longer than the
// rest of the AI together. Ten times a second gives the same answers, at most 0.1 seconds later.
internal sealed class HostilityChecks(Settings settings) : IOptimisation
{
    private const float IntervalSeconds = 0.1f;

    private static readonly Dictionary<IntPtr, float> CheckAt = [];
    private static bool _active;
    private static float _now;

    public string Name => "HostilityChecks";
    public bool Enabled => settings.HostilityChecks.Value;

    public static void Install() => new UpdatePatch().Enable();

    public void Start()
    {
        _now = Time.time;
        _active = true;
    }

    public void Tick(float deltaTime) => _now = Time.time;

    public void Stop()
    {
        _active = false;
        CheckAt.Clear();
    }

    private sealed class UpdatePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(BotGroupHostility), nameof(BotGroupHostility.UpdateHostilityStatusForAllPlayers));

        [PatchPrefix]
        private static bool Prefix(BotGroupHostility __instance)
        {
            if (!_active) return true;
            var group = __instance.Pointer;
            if (!CheckAt.TryGetValue(group, out var checkAt))
            {
                // Spread the groups out so they aren't all checked in the same frame.
                CheckAt[group] = _now + IntervalSeconds * (CheckAt.Count * 0.618f % 1f);
                return true;
            }
            if (_now < checkAt) return false;
            CheckAt[group] = _now + IntervalSeconds;
            return true;
        }
    }
}
