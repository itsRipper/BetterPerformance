using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using BetterPerformance.Pure;
using Comfort.Common;
using EFT;
using EFT.CameraControl;
using EFT.Interactive;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace BetterPerformance.Game;

// EFT draws thousands of objects that stand completely behind buildings. This takes them out of the main camera's list of visible objects
// while Unity's worker threads put it together. Shadows and other cameras have lists of their own and stay as they are.
internal sealed unsafe class HiddenObjects(Settings settings) : IOptimisation {
    private readonly record struct Box(System.Numerics.Vector3 Center, System.Numerics.Vector3 HalfSize);

    private const int CullCamera = 0x143B8A0, CullBlock = 0x145ED30;
    // Positions in Unity's culling result of a camera.
    private const int Parameters = 0x480, CameraNumber = Parameters + 0xD0, CameraPlace = Parameters + 0x19C;
    // Positions in the job that fills one of its lists. Every block of the list has a first place and a count.
    private const int JobObjects = 0x10, JobPrecomputed = 0x18, JobList = 0x20, JobItems = 0x28, JobBlocks = 0x30, BlockSize = 12;

    private static readonly System.Numerics.Vector3 CharacterCenter = new(0f, 1f, 0f), CharacterHalfSize = new(0.9f, 1.2f, 0.9f);
    private static readonly System.Numerics.Vector3 DoorHalfSize = new(2.5f, 2.5f, 2.5f), VehicleHalfSize = new(6f, 4f, 6f), CarriageHalfSize = new(15f, 5f, 15f);
    // An older picture can still show a door closed or a vehicle where it was.
    private const float MovingSeconds = 0.3f, LargestDrift = 0.02f;

    private static nint _cullCamera, _cullBlock;
    private static bool _installed;
    private static HiddenObjects? _active;
    private static DepthMap? _map;
    private static nint _parameters;

    private readonly Dictionary<IntPtr, (System.Numerics.Vector3 Place, float Until)> _doors = [], _vehicles = [];
    private readonly List<IntPtr> _closed = [];
    private readonly DepthView _view = new();
    private IntPtr _cameraObject;
    private int _camera;

    public string Name => "HiddenObjects";
    public bool Enabled => _installed && settings.HiddenObjects.Value;

    public static void Install() {
        DepthView.Install();
        new DoorPatch(typeof(WorldInteractiveObject)).Enable();
        new DoorPatch(typeof(SlidingDoor)).Enable();
        NativeHook.Install(NativeHook.Code("UnityPlayer.dll", CullBlock, [0x40, 0x55, 0x41, 0x54, 0x41, 0x55, 0x41, 0x56, 0x41, 0x57, 0x48, 0x83, 0xEC, 0x50, 0x48, 0x8D, 0x6C, 0x24, 0x30]),
            (nint)(delegate* unmanaged<byte*, uint, void>)&OnCullBlock, ref _cullBlock);
        NativeHook.Install(NativeHook.Code("UnityPlayer.dll", CullCamera, [0x48, 0x89, 0x5C, 0x24, 0x18, 0x55, 0x56, 0x57, 0x48, 0x81, 0xEC, 0xA0, 0x01, 0x00, 0x00]),
            (nint)(delegate* unmanaged<byte*, void>)&OnCullCamera, ref _cullCamera);
        _installed = true;
    }

    public void Start() {
        _view.Start();
        _active = this;
    }

    public void Tick(float deltaTime) {
        _view.Tick();
        var camera = CameraManager.Instance.Camera;
        if (Direct.Exists(camera) && camera.Pointer != _cameraObject) (_cameraObject, _camera) = (camera.Pointer, camera.GetInstanceID());
    }

    public void Stop() {
        _active = null;
        _doors.Clear();
        _vehicles.Clear();
        _view.Stop();
    }

    private DepthMap? Prepare(System.Numerics.Vector3 eye) {
        var map = _view.Newest(eye);
        if (map == null) return null;
        var world = Singleton<GameWorld>.Instance;
        var players = world.AllAlivePlayersList;
        for (var index = 0; index < players.Count; index++) {
            var player = players[index];
            if (Direct.Exists(player) && !Direct.IsYours(player)) map.Open(DepthView.Plain(Direct.Position(player)) + CharacterCenter, CharacterHalfSize);
        }
        var now = Direct.Now;
        if (world.BtrController?.BtrView is { } vehicle) OpenMoving(map, vehicle, VehicleHalfSize, now);
        if (world.Platforms is { } platforms) foreach (var platform in platforms) OpenMoving(map, platform, CarriageHalfSize, now);

        foreach (var (door, (place, until)) in _doors)
            if (now < until) map.Open(place, DoorHalfSize);
            else _closed.Add(door);
        foreach (var door in _closed) _doors.Remove(door);
        _closed.Clear();
        return map;
    }

    private void OpenMoving(DepthMap map, UnityEngine.Component vehicle, System.Numerics.Vector3 halfSize, float now) {
        if (!Direct.Exists(vehicle)) return;
        var place = DepthView.Plain(Direct.Position(vehicle.transform));
        var known = _vehicles.GetValueOrDefault(vehicle.Pointer);
        if (System.Numerics.Vector3.DistanceSquared(place, known.Place) > LargestDrift * LargestDrift) _vehicles[vehicle.Pointer] = known = (place, now + MovingSeconds);
        if (now < known.Until) map.Open(place, halfSize);
    }

    [UnmanagedCallersOnly, MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static void OnCullCamera(byte* result) {
        try {
            if (_active is { } active && *(int*)(result + CameraNumber) == active._camera
                && active.Prepare(*(System.Numerics.Vector3*)(result + CameraPlace)) is { } map)
                (_map, _parameters) = (map, (nint)result + Parameters);
        }
        catch (Exception exception) { NativeHook.Report("culling", exception); }
        // Waits for its jobs before it returns.
        ((delegate* unmanaged<byte*, void>)_cullCamera)(result);
        _parameters = 0;
    }

    [UnmanagedCallersOnly, MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static void OnCullBlock(byte* job, uint number) {
        // Precomputed visibility leaves the first list to another job.
        var hides = *(nint*)job == _parameters && (*(int*)(job + JobList) != 0 || **(byte**)(job + JobPrecomputed) == 0);
        ((delegate* unmanaged<byte*, uint, void>)_cullBlock)(job, number);
        if (!hides) return;
        var map = _map!;
        var boxes = **(Box***)(job + JobObjects);
        var block = (int*)(job + JobBlocks + number * BlockSize);
        var items = new Span<int>(**(int***)(job + JobItems) + block[0], block[1]);
        var kept = 0;
        foreach (var item in items) if (!map.Hides(boxes[item].Center, boxes[item].HalfSize)) items[kept++] = item;
        block[1] = kept;
    }

    // Every door that swings or slides gets its new angle here, no matter who opened it.
    private sealed class DoorPatch(Type type) : ModulePatch {
        protected override MethodBase GetTargetMethod() => AccessTools.PropertySetter(type, nameof(WorldInteractiveObject.CurrentAngle));

        [PatchPrefix]
        private static void Prefix(WorldInteractiveObject __instance) {
            if (_active is { } active) active._doors[__instance.Pointer] = (DepthView.Plain(Direct.Position(__instance.transform)), Direct.Now + MovingSeconds);
        }
    }
}
