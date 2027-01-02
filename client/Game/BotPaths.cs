using System.Diagnostics;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using BetterPerformance.Pure;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using Time = UnityEngine.Time;

namespace BetterPerformance.Game;

// Bots that spawned together renew their ways in the same frame, a freeze of 20-40 ms. EFT also repeats searches that just failed, and
// tries about 50 waypoints to a target without a way, for example on a roof, a freeze of up to 0.2 s.
internal sealed unsafe class BotPaths(Settings settings) : IOptimisation
{
    private const double FrameMilliseconds = 1;
    // A search that fails on a small piece of ground takes under 0.1 ms, one that gives up in the open more than 1 ms.
    private const double SmallGroundMilliseconds = 0.4;

    private static readonly PathMemory Memory = new();
    private static nint _findPath;
    private static bool _installed, _active;
    private static int _frame;
    private static long _spent;

    public string Name => "BotPaths";
    public bool Enabled => _installed && settings.BotPaths.Value;

    public static void Install()
    {
        new RenewPatch().Enable();
        NativeHook.Install(NativeHook.Method(typeof(BotPathFinderCorePoints), nameof(BotPathFinderCorePoints.FindPath)),
            (nint)(delegate* unmanaged<Vector3*, Vector3*, nint*, nint, byte>)&OnFindPath, ref _findPath);
        _installed = true;
    }

    public void Start() => _active = true;
    public void Tick(float deltaTime) { }
    public void Stop() => _active = false;

    private static void EnterFrame()
    {
        var frame = Direct.Frame;
        if (frame == _frame) return;
        _frame = frame;
        _spent = 0;
        Memory.Clear();
    }

    [UnmanagedCallersOnly, MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static byte OnFindPath(Vector3* from, Vector3* to, nint* corners, nint method)
    {
        try
        {
            var original = (delegate* unmanaged<Vector3*, Vector3*, nint*, nint, byte>)_findPath;
            if (!_active) return original(from, to, corners, method);
            EnterFrame();
            if (Memory.KnownToFail(*from, *to))
            {
                *corners = 0;
                return 0;
            }
            var started = Stopwatch.GetTimestamp();
            byte found = 0;
            if (Memory.MayBeCutOff(*to) && IsCutOff(from, to, method)) *corners = 0;
            else found = original(from, to, corners, method);
            _spent += Stopwatch.GetTimestamp() - started;
            if (found == 0) Memory.RememberFailure(*from, *to);
            return found;
        }
        catch (Exception exception)
        {
            NativeHook.Report("FindPath", exception);
            *corners = 0;
            return 0;
        }
    }

    // On a small piece of ground without a way out, a search from the target fails at once, while one towards it covers the whole map.
    private static bool IsCutOff(Vector3* from, Vector3* to, nint method)
    {
        nint corners = 0;
        var started = Stopwatch.GetTimestamp();
        var found = ((delegate* unmanaged<Vector3*, Vector3*, nint*, nint, byte>)_findPath)(to, from, &corners, method);
        if (found == 0 && Stopwatch.GetElapsedTime(started).TotalMilliseconds < SmallGroundMilliseconds) return true;
        Memory.MarkWellConnected(*to);
        return false;
    }

    private sealed class RenewPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(BotGoToPointData), nameof(BotGoToPointData.UpdateToGo));

        // Runs every frame for a walking bot and keeps its old way until then, so the rest can wait for the next frame.
        [PatchPrefix]
        private static bool Prefix()
        {
            if (!_active) return true;
            EnterFrame();
            return Stopwatch.GetElapsedTime(0, _spent).TotalMilliseconds < FrameMilliseconds;
        }
    }
}
