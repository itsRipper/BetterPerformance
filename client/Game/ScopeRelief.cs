using System.Reflection;
using BepInEx.Logging;
using EFT.CameraControl;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace BetterPerformance.Game;

// EFT draws the world a second time for a magnified scope. Meanwhile the view around it gets less distant detail.
internal sealed class ScopeRelief(Settings settings, ManualLogSource log) : IOptimisation
{
    private const float ScopedLodScale = 0.75f;
    private const float ShadowScale = 0.7f;

    private static IntPtr _mainController;
    private static bool _scoped;
    private static bool _applied;
    private static float _shadowDistance;
    private static ThermalVision? _thermalGoggles;

    private Camera? _main;
    private bool _reported;

    public static float LodScale => _scoped ? ScopedLodScale : 1f;

    public string Name => "ScopeRelief";
    public bool Enabled => settings.ScopeRelief.Value;

    public static void Install()
    {
        new PreCullPatch().Enable();
        new PostRenderPatch().Enable();
    }

    public void Start() => _main = null;

    public void Tick(float deltaTime)
    {
        if (!CameraManager.Exist) { _scoped = false; return; }
        var manager = CameraManager.Instance;
        var optic = manager.OpticCameraManager?.Camera;
        _scoped = optic != null && optic.isActiveAndEnabled;
        if (!_scoped) return;
        var main = manager.Camera;
        if (main != _main)
        {
            _main = main;
            var controller = main == null ? null : main.GetComponent<CameraLodBiasController>();
            _mainController = controller == null ? IntPtr.Zero : controller.Pointer;
            _thermalGoggles = main == null ? null : main.GetComponent<ThermalVision>();
        }
        if (_reported) return;
        _reported = true;
        log.LogDebug($"BP_SCOPE controller={_mainController != IntPtr.Zero}");
    }

    public void Stop()
    {
        _scoped = false;
        _mainController = IntPtr.Zero;
        _thermalGoggles = null;
        Restore();
    }

    private static void Restore()
    {
        if (!_applied) return;
        _applied = false;
        QualitySettings.shadowDistance = _shadowDistance;
    }

    private sealed class PreCullPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(CameraLodBiasController), nameof(CameraLodBiasController.OnPreCull));

        [PatchPostfix]
        private static void Postfix(CameraLodBiasController __instance)
        {
            if (!_scoped || _applied || __instance.Pointer != _mainController) return;
            // Thermal goggles also save and restore the shadow distance here, so our lower value could get stuck.
            if (_thermalGoggles != null && _thermalGoggles.On) return;
            // EFT has just saved lodBias for this camera and puts it back in OnPostRender.
            QualitySettings.lodBias *= ScopedLodScale;
            _shadowDistance = QualitySettings.shadowDistance;
            QualitySettings.shadowDistance = _shadowDistance * ShadowScale;
            _applied = true;
        }
    }

    private sealed class PostRenderPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(CameraLodBiasController), nameof(CameraLodBiasController.OnPostRender));

        [PatchPostfix]
        private static void Postfix(CameraLodBiasController __instance)
        {
            if (_applied && __instance.Pointer == _mainController) Restore();
        }
    }
}
