using System.Reflection;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace BetterPerformance.Game;

// EFT dims lamps out of sight to zero but leaves them enabled, several thousand on Streets, and Unity goes through all of them
// every frame. They stay switched off until EFT brightens them, which wakes them in the same call.
internal sealed class DarkLamps(Settings settings) : IOptimisation
{
    private const int LampsPerFrame = 50;

    private static readonly List<CullingLightObject> Lamps = [];
    private static readonly Dictionary<IntPtr, CullingLightObject> Asleep = [];
    private static bool _active;

    private int _next;

    public string Name => "DarkLamps";
    public bool Enabled => settings.DarkLamps.Value;

    public static void Install()
    {
        new AwakePatch().Enable();
        new IntensityPatch().Enable();
        new DisablePatch().Enable();
    }

    public void Start() => _active = true;

    // Parts of the map that become active bring enabled dark lamps with them, without setting their brightness.
    public void Tick(float deltaTime)
    {
        for (var count = Math.Min(LampsPerFrame, Lamps.Count); count > 0; count--)
        {
            if (++_next >= Lamps.Count) _next = 0;
            var lamp = Lamps[_next];
            if (Direct.Exists(lamp))
            {
                Refresh(lamp);
                continue;
            }
            Lamps[_next] = Lamps[^1];
            Lamps.RemoveAt(Lamps.Count - 1);
        }
    }

    public void Stop()
    {
        _active = false;
        foreach (var lamp in Asleep.Values)
            if (lamp != null) Wake(lamp);
        Asleep.Clear();
    }

    private static void Refresh(CullingLightObject lamp)
    {
        if (!_active) return;
        var light = lamp._light;
        if (!Direct.Exists(light)) return;
        if (Direct.Intensity(light) > 0f)
        {
            if (Asleep.Remove(lamp.Pointer)) Wake(lamp);
        }
        // Other components control flickering and volumetric lamps too.
        else if (Direct.IsEnabled(light) && !Direct.Exists(lamp._flicker) && !Direct.Exists(lamp._volumetricLight))
        {
            light.enabled = false;
            Asleep[lamp.Pointer] = lamp;
        }
    }

    // _isEnabled is EFT's own switch. A lamp that was turned off or shot in the meantime has to stay off.
    private static void Wake(CullingLightObject lamp)
    {
        var light = lamp._light;
        if (light != null && lamp._isEnabled) light.enabled = true;
    }

    // Finding all lamps at raid start took about 90 ms on Streets, so collect them while the map loads.
    private sealed class AwakePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(CullingLightObject), nameof(CullingLightObject.Awake));

        [PatchPostfix]
        private static void Postfix(CullingLightObject __instance) => Lamps.Add(__instance);
    }

    private sealed class IntensityPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(CullingLightObject), nameof(CullingLightObject.UpdateCullingObject));

        [PatchPostfix]
        private static void Postfix(CullingLightObject __instance) => Refresh(__instance);
    }

    private sealed class DisablePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(CullingLightObject), nameof(CullingLightObject.OnDisable));

        [PatchPostfix]
        private static void Postfix(CullingLightObject __instance) => Refresh(__instance);
    }
}
