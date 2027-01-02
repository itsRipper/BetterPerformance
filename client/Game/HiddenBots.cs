using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using AnimationSystem;
using Comfort.Common;
using EFT;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace BetterPerformance.Game;

// Animates bots that are out of sight every fourth frame. Their walking comes from the animation, so in the frames between they keep
// moving at the speed it last had. Bots that see an enemy or are being shot at always run at full rate.
internal sealed unsafe class HiddenBots(Settings settings) : IOptimisation
{
    private sealed class Bot(Player player, int number)
    {
        public readonly Player Player = player;
        // Picks the bot's turn and its two animator slots.
        public readonly int Number = number;
        public readonly IntPtr Context = player.MovementContext.Pointer;
        public readonly UnityAnimatorWrapper? Body = player.BodyAnimatorCommon?.TryCast<UnityAnimatorWrapper>();
        public readonly MovementState?[] States = new MovementState?[4];
        public readonly float[] StateTimes = new float[4];
        public int Moves;
        public bool Sleeps;
        public bool Runs = true;
        public float Time;
        public GroundHit Ground;
    }

    private struct GroundHit
    {
        public fixed float Ray[6];
        public float Length;
        public float At;
        public fixed byte Hit[HitSize];
    }

    private const int Stride = 4;
    private const int MaxBots = 128;
    private const float NearMetres = 20f;
    private const float LongestStep = 0.25f;
    private const int StateContext = 0x48;
    private const int HitSize = 48, HitDistance = 0x1C;
    private const float GroundSeconds = 0.06f, GroundMetres = 0.15f;

    private static readonly List<Bot> Bots = [];
    private static readonly Dictionary<IntPtr, Bot> ByPlayer = [], ByContext = [], ByBody = [];
    private static readonly bool[] Taken = new bool[MaxBots];

    private static nint _visualPass, _propUpdate, _triggers, _ground, _deltaPosition, _deltaRotation;
    private static bool _installed, _active, _moving;
    private static float _deltaTime, _now;
    private static int _alive, _slots;
    private static IntPtr _newest;

    public string Name => "HiddenBots";
    public bool Enabled => _installed && settings.HiddenBots.Value;

    public static void Install()
    {
        // All methods are checked before the first one is changed, so a conflict with another mod leaves EFT as it was.
        var deltaPosition = NativeHook.Method(typeof(UnityAnimatorWrapper), "get_deltaPosition");
        var deltaRotation = NativeHook.Method(typeof(UnityAnimatorWrapper), "get_deltaRotation");
        var propUpdate = NativeHook.Method(typeof(Player), nameof(Player.PropUpdate));
        var triggers = NativeHook.Method(typeof(Player), nameof(Player.UpdateTriggerColliderSearcher));
        var ground = NativeHook.Method(typeof(MovementContext), nameof(MovementContext.GroundCollisionRaycast));
        var visualPassIsShared = NativeHook.IsPatched(typeof(Player), nameof(Player.VisualPass));
        var visualPass = visualPassIsShared ? 0 : NativeHook.Method(typeof(Player), nameof(Player.VisualPass));
        EngineAnimation.Install(MoveSleepers);

        new MovePatch().Enable();
        NativeHook.Install(deltaPosition, (nint)(delegate* unmanaged<Vector3*, nint, nint, Vector3*>)&OnDeltaPosition, ref _deltaPosition);
        NativeHook.Install(deltaRotation, (nint)(delegate* unmanaged<Quaternion*, nint, nint, Quaternion*>)&OnDeltaRotation, ref _deltaRotation);
        NativeHook.Install(propUpdate, (nint)(delegate* unmanaged<nint, nint, void>)&OnPropUpdate, ref _propUpdate);
        NativeHook.Install(triggers, (nint)(delegate* unmanaged<nint, float, byte, nint, void>)&OnTriggers, ref _triggers);
        NativeHook.Install(ground, (nint)(delegate* unmanaged<nint, float*, float, float, float, byte*, nint, byte>)&OnGround, ref _ground);
        if (visualPassIsShared) new SharedVisualPassPatch().Enable();
        else NativeHook.Install(visualPass, (nint)(delegate* unmanaged<nint, nint, void>)&OnVisualPass, ref _visualPass);
        _installed = true;
    }

    public void Start() => _active = true;

    public void Tick(float deltaTime)
    {
        _deltaTime = deltaTime;
        _now = Time.time;
        var world = Singleton<GameWorld>.Instance;
        var players = world.AllAlivePlayersList;
        var frame = Direct.Frame;
        var count = players.Count;
        var newest = count > 0 ? players[count - 1].Pointer : IntPtr.Zero;
        if (count != _alive || newest != _newest)
        {
            _alive = count;
            _newest = newest;
            Refresh(players);
        }
        var viewer = world.MainPlayer;
        if (deltaTime <= 0f || !Direct.Exists(viewer))
        {
            WakeAll();
            return;
        }

        var eye = Direct.Position(viewer);
        for (var index = 0; index < Bots.Count; index++)
        {
            var bot = Bots[index];
            if (bot.Runs) bot.Time = 0f;
            var visible = !Direct.Exists(bot.Player) || Direct.IsVisible(bot.Player);
            var turn = (frame + bot.Number) % Stride == 0;
            if (bot.Sleeps)
            {
                bot.Time = Math.Min(bot.Time + deltaTime, LongestStep);
                bot.Sleeps = !visible && (!turn || MaySleep(bot, eye));
                bot.Runs = turn || !bot.Sleeps;
            }
            else
            {
                bot.Time = deltaTime;
                bot.Runs = true;
                // Falling asleep on the turn keeps the missed time of all bots with the same turn equal.
                bot.Sleeps = turn && !visible && MaySleep(bot, eye);
            }
            if (bot.Runs) bot.Moves = 0;
            // The animators can only change with the weapon, so looking once per turn is enough.
            if (turn)
            {
                Assign(bot.Number * 2, bot.Body);
                Assign(bot.Number * 2 + 1, bot.Player.ArmsAnimatorCommon?.TryCast<UnityAnimatorWrapper>());
            }
            Plan(bot.Number * 2, bot);
            Plan(bot.Number * 2 + 1, bot);
        }
        EngineAnimation.Use(_slots, deltaTime);
    }

    public void Stop()
    {
        _active = false;
        EngineAnimation.Use(0, 0f);
        for (var slot = 0; slot < MaxBots * 2; slot++) EngineAnimation.Slots[slot] = default;
        Array.Clear(Taken);
        Bots.Clear();
        ByPlayer.Clear();
        ByContext.Clear();
        ByBody.Clear();
        _alive = 0;
        _newest = IntPtr.Zero;
    }

    private static void Assign(int index, UnityAnimatorWrapper? wrapper)
    {
        ref var slot = ref EngineAnimation.Slots[index];
        var animator = wrapper?.Animator;
        var pointer = animator is not null ? animator.m_CachedPtr : IntPtr.Zero;
        if (slot.Animator != pointer) slot = new EngineAnimation.Slot { Animator = pointer };
    }

    private static void Plan(int index, Bot bot)
    {
        ref var slot = ref EngineAnimation.Slots[index];
        // A graph that was not updated last frame may be gone, and its address may belong to another one.
        if (!slot.Seen) slot.Graph = 0;
        slot.Prepared = EngineAnimation.Preparation.Usual;
        slot.Seen = slot.SatOut = false;
        slot.Time = bot.Time;
        slot.Runs = bot.Runs;
    }

    private static bool MaySleep(Bot bot, Vector3 eye)
    {
        if (bot.Body == null || (Direct.Position(bot.Player) - eye).sqrMagnitude < NearMetres * NearMetres) return false;
        var memory = bot.Player.AIData?.BotOwner?.Memory;
        return memory != null && !memory.IsUnderFire && memory.GoalEnemy is not { IsVisible: true };
    }

    private static void Refresh(Il2CppSystem.Collections.Generic.List<Player> players)
    {
        var known = new Dictionary<IntPtr, Bot>(ByPlayer);
        Bots.Clear();
        ByPlayer.Clear();
        ByContext.Clear();
        ByBody.Clear();
        var added = new List<Player>();
        for (var index = 0; index < _alive; index++)
        {
            var player = players[index];
            if (player == null || !player.IsAI) continue;
            if (known.Remove(player.Pointer, out var bot)) Add(bot);
            else added.Add(player);
        }
        foreach (var gone in known.Values)
        {
            Taken[gone.Number] = false;
            EngineAnimation.Slots[gone.Number * 2] = EngineAnimation.Slots[gone.Number * 2 + 1] = default;
        }
        foreach (var player in added)
        {
            var number = Array.IndexOf(Taken, false);
            if (number < 0) break;
            Taken[number] = true;
            Add(new Bot(player, number));
        }
        _slots = (Array.LastIndexOf(Taken, true) + 1) * 2;
    }

    private static void Add(Bot bot)
    {
        Bots.Add(bot);
        ByPlayer[bot.Player.Pointer] = bot;
        ByContext[bot.Context] = bot;
        if (bot.Body != null) ByBody[bot.Body.Pointer] = bot;
    }

    private static void WakeAll()
    {
        for (var index = 0; index < Bots.Count; index++)
        {
            var bot = Bots[index];
            bot.Sleeps = false;
            bot.Runs = true;
        }
        EngineAnimation.Use(0, _deltaTime);
    }

    private static void MoveSleepers()
    {
        _moving = true;
        try
        {
            for (var index = 0; index < Bots.Count; index++)
            {
                var bot = Bots[index];
                ref var body = ref EngineAnimation.Slots[bot.Number * 2];
                if (!body.SatOut) continue;
                body.SatOut = false;
                for (var move = 0; move < bot.Moves; move++) bot.States[move]!.OnStateMove(bot.StateTimes[move]);
            }
        }
        finally { _moving = false; }
    }

    private static float Share(nint wrapper)
    {
        if (!_active || !ByBody.TryGetValue(wrapper, out var bot)) return 1f;
        ref var body = ref EngineAnimation.Slots[bot.Number * 2];
        // While it sits out frames, even a single frame's movement has to be fitted to the current frame's length.
        return body.Step > 0f && (_moving || body.Step > _deltaTime) ? _deltaTime / body.Step : 1f;
    }

    [UnmanagedCallersOnly, MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static Vector3* OnDeltaPosition(Vector3* result, nint wrapper, nint method)
    {
        try
        {
            ((delegate* unmanaged<Vector3*, nint, nint, Vector3*>)_deltaPosition)(result, wrapper, method);
            var share = Share(wrapper);
            result->x *= share;
            result->y *= share;
            result->z *= share;
        }
        catch (Exception exception) { NativeHook.Report("deltaPosition", exception); }
        return result;
    }

    [UnmanagedCallersOnly, MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static Quaternion* OnDeltaRotation(Quaternion* result, nint wrapper, nint method)
    {
        try
        {
            ((delegate* unmanaged<Quaternion*, nint, nint, Quaternion*>)_deltaRotation)(result, wrapper, method);
            var share = Share(wrapper);
            var rotation = (System.Numerics.Quaternion*)result;
            if (share != 1f) *rotation = System.Numerics.Quaternion.Slerp(System.Numerics.Quaternion.Identity, *rotation, share);
        }
        catch (Exception exception) { NativeHook.Report("deltaRotation", exception); }
        return result;
    }

    private static bool SitsOut(nint player) => _active && ByPlayer.TryGetValue(player, out var bot) && !bot.Runs;

    // Posture and held items build on the animated pose, so they only change together with it.
    [UnmanagedCallersOnly, MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static void OnVisualPass(nint player, nint method)
    {
        if (SitsOut(player)) return;
        try { ((delegate* unmanaged<nint, nint, void>)_visualPass)(player, method); }
        catch (Exception exception) { NativeHook.Report("VisualPass", exception); }
    }

    [UnmanagedCallersOnly, MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static void OnPropUpdate(nint player, nint method)
    {
        if (SitsOut(player)) return;
        try { ((delegate* unmanaged<nint, nint, void>)_propUpdate)(player, method); }
        catch (Exception exception) { NativeHook.Report("PropUpdate", exception); }
    }

    [UnmanagedCallersOnly, MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static void OnTriggers(nint player, float deltaTime, byte flag, nint method)
    {
        if (SitsOut(player)) return;
        try { ((delegate* unmanaged<nint, float, byte, nint, void>)_triggers)(player, deltaTime, flag, method); }
        catch (Exception exception) { NativeHook.Report("triggers", exception); }
    }

    [UnmanagedCallersOnly, MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static byte OnGround(nint context, float* ray, float a, float b, float c, byte* hit, nint method)
    {
        try
        {
            var bot = _active && ByContext.TryGetValue(context, out var found) && found.Sleeps ? found : null;
            if (bot != null && KnownGround(ref bot.Ground, ray, a + b, hit)) return 1;
            var grounded = ((delegate* unmanaged<nint, float*, float, float, float, byte*, nint, byte>)_ground)(context, ray, a, b, c, hit, method);
            if (bot != null) Remember(ref bot.Ground, ray, a + b, hit, grounded != 0);
            return grounded;
        }
        catch (Exception exception)
        {
            NativeHook.Report("ground", exception);
            return 0;
        }
    }

    private static bool KnownGround(ref GroundHit known, float* ray, float length, byte* hit)
    {
        if (known.Length != length || _now - known.At > GroundSeconds) return false;
        float x = ray[0] - known.Ray[0], y = ray[1] - known.Ray[1], z = ray[2] - known.Ray[2];
        if (x * x + z * z > GroundMetres * GroundMetres) return false;
        for (var axis = 3; axis < 6; axis++) if (ray[axis] != known.Ray[axis]) return false;
        fixed (byte* source = known.Hit)
        {
            var distance = *(float*)(source + HitDistance) - (x * ray[3] + y * ray[4] + z * ray[5]);
            if (distance <= 0f || distance >= length) return false;
            Unsafe.CopyBlock(hit, source, HitSize);
            *(float*)(hit + HitDistance) = distance;
        }
        return true;
    }

    private static void Remember(ref GroundHit known, float* ray, float length, byte* hit, bool grounded)
    {
        known.Length = grounded ? length : -1f;
        known.At = _now;
        for (var axis = 0; axis < 6; axis++) known.Ray[axis] = ray[axis];
        fixed (byte* target = known.Hit) Unsafe.CopyBlock(target, hit, HitSize);
    }

    // Slower than the native hook, so only for when another mod patched the method first.
    private sealed class SharedVisualPassPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(Player), nameof(Player.VisualPass));

        [PatchPrefix]
        private static bool Prefix(Player __instance) => !SitsOut(__instance.Pointer);
    }

    private sealed class MovePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(MovementState), nameof(MovementState.OnStateMove));

        [PatchPrefix]
        private static void Prefix(MovementState __instance, float __0)
        {
            if (!_active || _moving || !ByContext.TryGetValue(*(nint*)(__instance.Pointer + StateContext), out var bot)) return;
            if (!bot.Sleeps || bot.Moves == bot.States.Length) return;
            bot.States[bot.Moves] = __instance;
            bot.StateTimes[bot.Moves++] = __0;
        }
    }
}
