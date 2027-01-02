using System.Reflection;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace BetterPerformance.Game;

// EFT stops the physics of a mounted machine gun's ammunition belt when the gun is out of sight, but still computes the belt's shape
// every frame.
internal sealed class HiddenBelts(Settings settings) : IOptimisation
{
    private static bool _active;

    public string Name => "HiddenBelts";
    public bool Enabled => settings.HiddenBelts.Value;

    public static void Install() => new BeltPatch().Enable();

    public void Start() => _active = true;
    public void Tick(float deltaTime) { }
    public void Stop() => _active = false;

    private sealed class BeltPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(MgBelt), nameof(MgBelt.LateUpdate));

        // A belt that is still swinging from a shot or being switched off finishes that first.
        [PatchPrefix]
        private static bool Prefix(MgBelt __instance) =>
            !_active || __instance._isVisible || __instance._termination || __instance._waves.Count > 0;
    }
}
