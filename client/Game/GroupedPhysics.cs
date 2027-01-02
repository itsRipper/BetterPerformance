using System.Reflection;
using EFT;
using EFT.Ballistics;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace BetterPerformance.Game;

// Every character that moves makes the next physics query transfer its thirty or so hitboxes to the engine again, several times
// per frame. Here that happens once before all characters move, and again right before anything that can hit someone.
internal sealed class GroupedPhysics(Settings settings) : IOptimisation
{
    private enum Step { None, Tick, Animator, Late }

    private static bool _active;
    private static bool _holding;
    private static Step _step;
    private static int _frame;

    public string Name => "GroupedPhysics";
    public bool Enabled => settings.GroupedPhysics.Value;

    public static void Install()
    {
        // These go first, so grouping never runs without them.
        new HitPatch(AccessTools.Method(typeof(Shot), nameof(Shot.CheckCollision),
            [typeof(Vector3), typeof(Vector3), typeof(LayerMask), typeof(LayerMask), typeof(Il2CppSystem.Func<RaycastHit, bool>)])).Enable();
        new HitPatch(AccessTools.Method(typeof(Shot), nameof(Shot.CheckCollisionWithSpirit))).Enable();
        new HitPatch(AccessTools.Method(typeof(Player.BaseKnifeController), nameof(Player.BaseKnifeController.KnifeCast))).Enable();
        new HitPatch(AccessTools.Method(typeof(Player.FirearmController), nameof(Player.FirearmController.LightAndSoundShot))).Enable();
        new TickPatch().Enable();
        new AnimatorPatch().Enable();
        new LatePatch().Enable();
    }

    public void Start() => _active = true;

    public void Tick(float deltaTime) { }

    public void Stop()
    {
        _active = false;
        Release();
    }

    private static bool Hold(Step step)
    {
        // If it's already off, another mod handles it.
        if (!_active || _holding || !Physics.autoSyncTransforms) return false;
        var frame = Direct.Frame;
        if (step != _step || frame != _frame)
        {
            _step = step;
            _frame = frame;
            Physics.SyncTransforms();
        }
        Physics.autoSyncTransforms = false;
        return _holding = true;
    }

    // The next physics query picks up any movement that is still pending.
    private static void Release()
    {
        if (!_holding) return;
        _holding = false;
        Physics.autoSyncTransforms = true;
    }

    private sealed class HitPatch(MethodBase target) : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => target;

        [PatchPrefix]
        private static void Prefix() { if (_holding) Physics.SyncTransforms(); }
    }

    private sealed class TickPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(GameWorld), nameof(GameWorld.SafePlayerOperation));

        [PatchPrefix]
        private static void Prefix(out bool __state) => __state = Hold(Step.Tick);

        [PatchFinalizer]
        private static void Finalizer(bool __state) { if (__state) Release(); }
    }

    private sealed class AnimatorPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(MovementState), nameof(MovementState.OnStateMove));

        [PatchPrefix]
        private static void Prefix(out bool __state) => __state = Hold(Step.Animator);

        [PatchFinalizer]
        private static void Finalizer(bool __state) { if (__state) Release(); }
    }

    private sealed class LatePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(Player), nameof(Player.LateUpdate));

        // Skip the local player, whose shots need exact hitbox positions.
        [PatchPrefix]
        private static void Prefix(Player __instance, out bool __state) => __state = !Direct.IsYours(__instance) && Hold(Step.Late);

        [PatchFinalizer]
        private static void Finalizer(bool __state) { if (__state) Release(); }
    }
}
