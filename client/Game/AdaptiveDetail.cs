using BepInEx.Logging;
using BetterPerformance.Pure;
using Comfort.Common;
using EFT.CameraControl;
using EFT.Settings;
using EFT.Settings.Graphics;
using UnityEngine;

namespace BetterPerformance.Game;

internal sealed class AdaptiveDetail(Settings settings, ManualLogSource log) : IOptimisation
{
    private const float LowestLodScale = 0.6f;
    private const float LowestShadowScale = 0.5f;

    // Ambient occlusion takes over a fifth of the graphics card's time at High and more above it. This one costs hardly more than Off.
    private const ESSAOMode LightOcclusion = ESSAOMode.FastPerformance;

    private readonly DetailController _controller = new();
    private readonly EffectTrial _occlusion = new();
    private ScaledSetting _lodBias;
    private ScaledSetting _shadowDistance;

    public static float LodScale { get; private set; } = 1f;

    public string Name => "AdaptiveDetail";
    public bool Enabled => settings.AdaptiveDetail.Value;

    public void Start()
    {
        _controller.Reset();
        _occlusion.Reset();
    }

    public void Tick(float deltaTime)
    {
        var cap = FrameRateCap();
        if (_occlusion.Observe(deltaTime, settings.MinimumFps.Value, cap, _controller.Level == 0)) ChangeOcclusion();
        if (_occlusion.Comparing || !_controller.Observe(deltaTime, settings.MinimumFps.Value, cap)) return;
        // The scope camera multiplies lodBias while it renders and puts it back, so it's safe to change here.
        LodScale = DetailController.Scale(_controller.Level, LowestLodScale);
        QualitySettings.lodBias = _lodBias.Apply(QualitySettings.lodBias, LodScale);
        QualitySettings.shadowDistance = _shadowDistance.Apply(QualitySettings.shadowDistance, DetailController.Scale(_controller.Level, LowestShadowScale));
        log.LogDebug(FormattableString.Invariant($"BP_DETAIL level={_controller.Level} lodBias={QualitySettings.lodBias:0.##} shadowDistance={QualitySettings.shadowDistance:0.##}"));
    }

    private void ChangeOcclusion()
    {
        var lower = _occlusion.Lowered;
        var own = Singleton<SettingsManager>.Instance.Graphics.Settings.Ssao.Value;
        var manager = CameraManager.Instance?.TryCast<CameraManagerRs>();
        if (manager == null || lower && own is not (ESSAOMode.HighQuality or ESSAOMode.HighestQuality or ESSAOMode.ColoredHighestQuality))
        {
            _occlusion.GiveUp();
            return;
        }
        manager.SetSSAO(lower ? LightOcclusion : own);
        log.LogDebug($"BP_OCCLUSION {(lower ? LightOcclusion : own)}");
    }

    private static float FrameRateCap()
    {
        var vSync = QualitySettings.vSyncCount;
        return vSync > 0 ? (float)Screen.currentResolution.refreshRateRatio.value / vSync : Math.Max(0, Application.targetFrameRate);
    }

    public void Stop()
    {
        if (_occlusion.Lowered)
        {
            _occlusion.Reset();
            ChangeOcclusion();
        }
        LodScale = 1f;
        QualitySettings.lodBias = _lodBias.Restore(QualitySettings.lodBias);
        QualitySettings.shadowDistance = _shadowDistance.Restore(QualitySettings.shadowDistance);
    }
}
