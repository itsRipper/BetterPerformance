using BetterPerformance.Pure;
using Comfort.Common;
using EFT;
using UnityEngine;

namespace BetterPerformance.Game;

// lodBias also applies to the item in your hands, where small parts such as iron sights would change to their coarse model.
// Their size grows as lodBias shrinks, so every part keeps the detail it normally has.
internal sealed class HeldItemDetail(Settings settings) : IOptimisation {
    private const float SearchSeconds = 1f;

    private sealed class Part(LODGroup group) {
        public readonly LODGroup Group = group;
        public ScaledSetting Size;
    }

    private readonly List<Part> _parts = [];
    private IntPtr _hands;
    private float _scale = 1f;
    private float _untilSearch;

    public string Name => "HeldItemDetail";
    public bool Enabled => settings.AdaptiveDetail.Value || settings.ScopeRelief.Value;

    public void Start() { }

    public void Tick(float deltaTime) {
        var scale = AdaptiveDetail.LodScale * ScopeRelief.LodScale;
        if (scale == 1f) {
            Stop();
            return;
        }
        var player = Singleton<GameWorld>.Instance.MainPlayer;
        var controller = player != null ? player.HandsController : null;
        var hands = controller != null ? controller.Pointer : IntPtr.Zero;
        _untilSearch -= deltaTime;
        if (hands != _hands || _untilSearch <= 0f) {
            // Parts can be attached and removed while the weapon stays in the hands.
            Release();
            _hands = hands;
            _untilSearch = SearchSeconds;
            if (controller != null) Find(controller.ControllerGameObject);
        }
        else if (scale == _scale) return;
        _scale = scale;
        foreach (var part in _parts)
            if (part.Group != null) part.Group.size = part.Size.Apply(part.Group.size, 1f / scale);
    }

    public void Stop() {
        Release();
        _hands = IntPtr.Zero;
        _scale = 1f;
    }

    private void Find(GameObject? item) {
        if (item == null) return;
        foreach (var group in item.GetComponentsInChildren<LODGroup>(true)) _parts.Add(new Part(group));
    }

    private void Release() {
        foreach (var part in _parts)
            if (part.Group != null) part.Group.size = part.Size.Restore(part.Group.size);
        _parts.Clear();
    }
}
