using BepInEx.Logging;
using BetterPerformance.Pure;
using UnityEngine;

namespace BetterPerformance.Game;

internal sealed class AdaptiveDetail(Settings settings, ManualLogSource log) : IOptimisation
{
    private const float LowestLodScale = 0.6f;
    private const float LowestShadowScale = 0.5f;

    private readonly DetailController _controller = new();
    private ScaledSetting _lodBias;
    private ScaledSetting _shadowDistance;

    public string Name => "AdaptiveDetail";
    public bool Enabled => settings.AdaptiveDetail.Value;

    public void Start() => _controller.Reset();

    public void Tick(float deltaTime)
    {
        if (!_controller.Observe(deltaTime, settings.MinimumFps.Value, FrameRateCap())) return;
        // The scope camera multiplies lodBias while it renders and puts it back, so it's safe to change here.
        QualitySettings.lodBias = _lodBias.Apply(QualitySettings.lodBias, DetailController.Scale(_controller.Level, LowestLodScale));
        QualitySettings.shadowDistance = _shadowDistance.Apply(QualitySettings.shadowDistance, DetailController.Scale(_controller.Level, LowestShadowScale));
        log.LogDebug(FormattableString.Invariant($"BP_DETAIL level={_controller.Level} lodBias={QualitySettings.lodBias:0.##} shadowDistance={QualitySettings.shadowDistance:0.##}"));
    }

    private static float FrameRateCap()
    {
        var vSync = QualitySettings.vSyncCount;
        return vSync > 0 ? (float)Screen.currentResolution.refreshRateRatio.value / vSync : Math.Max(0, Application.targetFrameRate);
    }

    public void Stop()
    {
        QualitySettings.lodBias = _lodBias.Restore(QualitySettings.lodBias);
        QualitySettings.shadowDistance = _shadowDistance.Restore(QualitySettings.shadowDistance);
    }
}
