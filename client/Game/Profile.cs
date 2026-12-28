using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Diz.Jobs;
using EFT;
using EFT.CameraControl;
using EFT.Communications;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace BetterPerformance.Game;

internal sealed class Profile(Settings settings, ManualLogSource log)
{
    private const double SettleSeconds = 2;
    private const BindingFlags Declared = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
    private static readonly string[] Messages = ["Update", "LateUpdate", "FixedUpdate", "OnGUI"];

    private static readonly Dictionary<MethodBase, Entry> Entries = [];
    private static readonly Dictionary<IntPtr, Entry> Cameras = [];
    private static bool _counting;

    private readonly List<ModulePatch> _patches = [];
    private readonly Il2CppStructArray<FrameTiming> _timing = new(1);
    private double _mainThread, _renderThread, _gpu;
    private int _timed, _frames;
    private long _started, _countingFrom;
    private string _map = "";

    public bool Running { get; private set; }

    public void Toggle(string map)
    {
        if (Running)
        {
            Cancel();
            Notify("Better Performance profile cancelled");
            return;
        }
        _map = map;
        _frames = _timed = 0;
        _mainThread = _renderThread = _gpu = 0;
        Running = true;
        foreach (var method in Targets()) Add(new TimingPatch(method), method);
        Add(new CameraBeginPatch(), null);
        Add(new CameraEndPatch(), null);
        _started = Stopwatch.GetTimestamp();
        Notify(FormattableString.Invariant($"Better Performance profile started: {settings.ProfileSeconds.Value} seconds"));
    }

    public void Tick()
    {
        if (!Running) return;
        if (!_counting)
        {
            if (Stopwatch.GetElapsedTime(_started).TotalSeconds < SettleSeconds) return;
            _counting = true;
            _countingFrom = Stopwatch.GetTimestamp();
            return;
        }
        _frames++;
        FrameTimingManager.CaptureFrameTimings();
        if (FrameTimingManager.GetLatestTimings(1, _timing) > 0)
        {
            var timing = _timing[0];
            _timed++;
            _mainThread += timing.cpuMainThreadFrameTime;
            _renderThread += timing.cpuRenderThreadFrameTime;
            _gpu += timing.gpuFrameTime;
        }
        var seconds = Stopwatch.GetElapsedTime(_countingFrom).TotalSeconds;
        if (seconds < settings.ProfileSeconds.Value) return;
        _counting = false;
        var report = Report(seconds);
        Cancel();
        var path = Reports.Write("profile", report);
        log.LogDebug($"BP_PROFILE {path}{Environment.NewLine}{report}");
        Notify("Better Performance profile finished: BepInEx\\BetterPerformance");
    }

    public void Cancel()
    {
        if (!Running) return;
        Running = _counting = false;
        foreach (var patch in _patches)
        {
            try { patch.Disable(); }
            catch (PatchException exception) { log.LogWarning($"BP_PROFILE_PATCH {exception.Message}"); }
        }
        _patches.Clear();
        Entries.Clear();
        Cameras.Clear();
    }

    private void Add(ModulePatch patch, MethodBase? method)
    {
        try
        {
            if (method != null) Entries[method] = new Entry($"{method.DeclaringType!.FullName}.{method.Name}");
            patch.Enable();
            _patches.Add(patch);
        }
        catch (PatchException exception)
        {
            if (method != null) Entries.Remove(method);
            log.LogWarning($"BP_PROFILE_PATCH {exception.Message}");
        }
    }

    private static IEnumerable<MethodBase> Targets()
    {
        (Type Type, string Name)[] game =
        [
            (typeof(GameWorldUnityTickListener), nameof(GameWorldUnityTickListener.Update)),
            (typeof(GameWorldUnityTickListener), nameof(GameWorldUnityTickListener.LateUpdate)),
            (typeof(GameWorldUnityTickListener), nameof(GameWorldUnityTickListener.FixedUpdate)),
            (typeof(GameWorld), nameof(GameWorld.DoWorldTick)),
            (typeof(GameWorld), nameof(GameWorld.DoOtherWorldTick)),
            (typeof(Player), nameof(Player.LateUpdate)),
            (typeof(Player), nameof(Player.VisualPass)),
            (typeof(BotsController), nameof(BotsController.UpdateByUnity)),
            (typeof(JobScheduler), nameof(JobScheduler.LateUpdate)),
            (typeof(TarkovApplication), nameof(TarkovApplication.Update)),
            (typeof(LocalGame), nameof(LocalGame.LateUpdate)),
            (typeof(EFT.Interactive.LampSystem), nameof(EFT.Interactive.LampSystem.LateUpdate)),
            (typeof(EFT.Weather.WeatherControllerRs), nameof(EFT.Weather.WeatherControllerRs.LateUpdate)),
            (typeof(EFT.FoliageIntersectionSystem), nameof(EFT.FoliageIntersectionSystem.LateUpdate)),
            (typeof(Audio.SpatialSystem.SpatialAudioSystem), nameof(Audio.SpatialSystem.SpatialAudioSystem.LateUpdate)),
            (typeof(BetterAudio), nameof(BetterAudio.LateUpdate)),
            (typeof(DecalSystem), nameof(DecalSystem.LateUpdate)),
            (typeof(ObservedCullingManager), nameof(ObservedCullingManager.Update)),
            (typeof(GPUInstancer.GPUInstancerManager), nameof(GPUInstancer.GPUInstancerManager.LateUpdate)),
            (typeof(AIData), nameof(AIData.LateUpdate))
        ];
        foreach (var (type, name) in game) yield return AccessTools.DeclaredMethod(type, name);

        foreach (var plugin in IL2CPPChainloader.Instance.Plugins.Values)
        {
            // Skip our own plugin, because its Update adds and removes these patches.
            if (plugin.Instance == null || plugin.Instance is Plugin) continue;
            foreach (var type in AccessTools.GetTypesFromAssembly(plugin.Instance.GetType().Assembly))
            {
                if (type.ContainsGenericParameters || !typeof(MonoBehaviour).IsAssignableFrom(type)) continue;
                foreach (var message in Messages)
                    if (type.GetMethod(message, Declared, Type.EmptyTypes) is { IsAbstract: false } method) yield return method;
            }
        }
    }

    private string Report(double seconds)
    {
        var text = new StringBuilder();
        text.AppendLine(FormattableString.Invariant($"map {_map}, {_frames} frames in {seconds:0.0} s = {_frames / seconds:0.0} fps, {1000 * seconds / _frames:0.00} ms per frame"));
        text.AppendLine(_timed == 0
            ? "frame timing: not available in this build"
            : FormattableString.Invariant($"main thread {_mainThread / _timed:0.00} ms, render thread {_renderThread / _timed:0.00} ms, GPU {_gpu / _timed:0.00} ms"));
        text.AppendLine("Times include everything a method calls, so entries can overlap.");
        text.AppendLine();
        text.AppendLine("ms/frame  worst ms  calls/frame");
        foreach (var entry in Entries.Values.Concat(Cameras.Values).Where(entry => entry.Calls > 0).OrderByDescending(entry => entry.Ticks))
            text.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0,8:0.000}  {1,8:0.00}  {2,11:0.0}  {3}",
                Milliseconds(entry.Ticks) / _frames, Milliseconds(entry.Worst), (double)entry.Calls / _frames, entry.Name));
        return text.ToString();
    }

    private static double Milliseconds(long ticks) => 1000.0 * ticks / Stopwatch.Frequency;

    private static void Notify(string message) => NotificationManager.DisplayMessageNotification(message);

    private sealed class Entry(string name)
    {
        public readonly string Name = name;
        public long Started, Ticks, Worst;
        public int Calls;

        public void Record(long started)
        {
            var ticks = Stopwatch.GetTimestamp() - started;
            Ticks += ticks;
            Worst = Math.Max(Worst, ticks);
            Calls++;
        }
    }

    private sealed class TimingPatch(MethodBase target) : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => target;

        [PatchPrefix]
        private static void Prefix(out long __state) => __state = _counting ? Stopwatch.GetTimestamp() : 0;

        [PatchPostfix]
        private static void Postfix(long __state, MethodBase __originalMethod)
        {
            if (__state != 0 && Entries.TryGetValue(__originalMethod, out var entry)) entry.Record(__state);
        }
    }

    // Culling and drawing of a camera happen between these two calls.
    private sealed class CameraBeginPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(CameraLodBiasController), nameof(CameraLodBiasController.OnPreCull));

        [PatchPrefix]
        private static void Prefix(CameraLodBiasController __instance)
        {
            if (!_counting) return;
            if (!Cameras.TryGetValue(__instance.Pointer, out var entry))
                Cameras[__instance.Pointer] = entry = new Entry($"camera {__instance.name}");
            entry.Started = Stopwatch.GetTimestamp();
        }
    }

    private sealed class CameraEndPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(CameraLodBiasController), nameof(CameraLodBiasController.OnPostRender));

        [PatchPostfix]
        private static void Postfix(CameraLodBiasController __instance)
        {
            if (!_counting || !Cameras.TryGetValue(__instance.Pointer, out var entry) || entry.Started == 0) return;
            entry.Record(entry.Started);
            entry.Started = 0;
        }
    }
}
