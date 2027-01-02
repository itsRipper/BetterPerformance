using System.Reflection;
using BetterPerformance.Pure;
using EFT.CameraControl;
using HarmonyLib;
using RenderStackStructure.HiZGpuCullingStructure;
using SPTushonka.Reflection.Patching;
using UnityEngine;
using UnityEngine.Rendering;

namespace BetterPerformance.Game;

// Knows what buildings hide, from the depth pyramid EFT builds for every picture. That arrives a few frames late, so it allows for the
// distance the eye can have moved by then.
internal sealed class DepthView {
    // One picture on its way from the graphics card.
    private sealed class Picture {
        public readonly DepthMap Map = new();
        public Viewpoint View;
        public int RowTiles;
        public System.Numerics.Vector3 Step;
        public float NearestDepth, FarthestDepth, Time;
        public volatile bool Finished;
    }

    private const float EyeMargin = 0.04f, StepSeconds = 0.08f, LongestStep = 1f, OldestPicture = 0.25f;

    private static DepthView? _active;

    private Picture[] _pictures = [];
    private DepthReader? _reader;
    private System.Numerics.Vector3 _eye;
    private float _eyeTime;
    private int _drawnSlot = -1, _currentSlot = -1;
    private IntPtr _renderer;

    public static void Install() => new PicturePatch().Enable();

    public static System.Numerics.Vector3 Plain(Vector3 vector) => new(vector.x, vector.y, vector.z);

    public void Start() {
        if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Direct3D11) throw new NotSupportedException($"{SystemInfo.graphicsDeviceType} is not supported.");
        _active = this;
    }

    public void Stop() {
        _active = null;
        _reader?.Dispose();
        _reader = null;
        _pictures = [];
        (_renderer, _drawnSlot, _currentSlot) = (IntPtr.Zero, -1, -1);
    }

    public void Tick() {
        if (_reader?.Failure is { } failure) throw new InvalidOperationException("The depth picture could not be read.", failure);
        if (_drawnSlot < 0) {
            _reader?.CollectIfFull();
            return;
        }
        _reader!.Request(_drawnSlot);
        _drawnSlot = -1;
    }

    public DepthMap? Newest(System.Numerics.Vector3 eye) {
        for (var slot = 0; slot < _pictures.Length; slot++) {
            if (!_pictures[slot].Finished || slot == _currentSlot) continue;
            var old = slot;
            if (_currentSlot < 0 || _pictures[slot].Time > _pictures[_currentSlot].Time) (old, _currentSlot) = (_currentSlot, slot);
            if (old < 0) continue;
            _pictures[old].Finished = false;
            _reader!.GiveBack(old);
        }
        if (_currentSlot < 0) return null;
        var current = _pictures[_currentSlot];
        return Direct.Now - current.Time < OldestPicture && current.Map.Covers(eye) ? current.Map : null;
    }

    // Runs while EFT prepares to draw, when the camera is in its final place.
    private void Describe(HiZGpuCullingRenderer renderer) {
        if (_drawnSlot >= 0) return;
        var pyramid = renderer._pyramid?.Texture;
        if (pyramid == null) return;
        if (renderer.Pointer != _renderer) {
            if (!pyramid.name.Contains("FPS Camera")) return;
            _renderer = renderer.Pointer;
        }
        if (_reader == null || !_reader.Reads(pyramid)) {
            _reader?.Dispose();
            _reader = null;
            _pictures = [];
            _currentSlot = -1;
            var source = pyramid.IsCreated() ? pyramid.GetNativeTexturePtr() : IntPtr.Zero;
            if (source == IntPtr.Zero) return;
            // The old reader may still be working on its pictures.
            var pictures = _pictures = [.. Enumerable.Range(0, DepthReader.Slots).Select(_ => new Picture())];
            _reader = new DepthReader(pyramid, source, (slot, depths) => Finish(pictures[slot], depths));
        }
        if (!_reader.TryReserve(out var slot)) return;

        var camera = CameraManager.Instance.Camera;
        var place = camera.transform;
        var picture = _pictures[slot];
        var eye = Plain(Direct.Position(place));
        picture.Time = Direct.Now;
        var step = picture.Time > _eyeTime ? (eye - _eye) * (StepSeconds / (picture.Time - _eyeTime)) : default;
        picture.Step = step.Length() < LongestStep ? step : default;
        (_eye, _eyeTime) = (eye, picture.Time);
        (picture.NearestDepth, picture.FarthestDepth, picture.RowTiles) = (camera.nearClipPlane, camera.farClipPlane, _reader.Width);

        var projection = camera.nonJitteredProjectionMatrix;
        var tilePixels = 1 << _reader.Level;
        var size = new System.Numerics.Vector2(camera.pixelWidth / (float)tilePixels, camera.pixelHeight / (float)tilePixels);
        var focal = new System.Numerics.Vector2(projection.m00 * size.X * 0.5f, projection.m11 * size.Y * 0.5f);
        picture.View = new Viewpoint(eye, Plain(place.right), Plain(place.up), Plain(place.forward), size, focal);
        _drawnSlot = slot;
    }

    // Runs on a worker thread.
    private static void Finish(Picture picture, float[] depths) {
        int width = (int)picture.View.Size.X, height = (int)picture.View.Size.Y;
        float perDepth = 1f / picture.NearestDepth - 1f / picture.FarthestDepth, atInfinity = 1f / picture.FarthestDepth;
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++) depths[y * width + x] = 1f / (depths[y * picture.RowTiles + x] * perDepth + atInfinity);
        picture.Map.Build(depths, picture.View, picture.Step, EyeMargin);
        picture.Finished = true;
    }

    private sealed class PicturePatch : ModulePatch {
        protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(HiZGpuCullingRenderer), nameof(HiZGpuCullingRenderer.Render));

        [PatchPostfix]
        private static void Postfix(HiZGpuCullingRenderer __instance) => _active?.Describe(__instance);
    }
}
