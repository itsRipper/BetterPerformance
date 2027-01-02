using EFT;
using HarmonyLib;
using Il2CppInterop.Common;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using UnityEngine;

namespace BetterPerformance.Game;

// Reads values without the usual bridge to EFT, which packs every number, flag and vector into a new object that EFT's garbage collector
// has to clean up. Only for things that exist, because an exception in EFT's code would not be caught.
internal static unsafe class Direct {
    private static readonly nint PlayerPosition = Info(typeof(Player), "get_Position"), PlayerVisible = Info(typeof(Player), "get_IsVisible"),
        PlayerIsYours = Info(typeof(Player), "get_IsYourPlayer"),
        LightIntensity = Info(typeof(Light), "get_intensity"), LightEnabled = Info(typeof(Behaviour), "get_enabled"),
        TransformPosition = Info(typeof(Transform), "get_position"), FrameCount = Info(typeof(Time), "get_frameCount"),
        UnscaledTime = Info(typeof(Time), "get_unscaledTime");

    public static int Frame => ((delegate* unmanaged<nint, int>)Code(FrameCount))(FrameCount);
    public static float Now => ((delegate* unmanaged<nint, float>)Code(UnscaledTime))(UnscaledTime);

    public static bool Exists(UnityEngine.Object? item) => item is not null && item.m_CachedPtr != IntPtr.Zero;

    public static Vector3 Position(Player player) => Vector(player, PlayerPosition);
    public static Vector3 Position(Transform transform) => Vector(transform, TransformPosition);
    public static bool IsVisible(Player player) => Flag(player, PlayerVisible);
    public static bool IsYours(Player player) => Flag(player, PlayerIsYours);
    public static bool IsEnabled(Light light) => Flag(light, LightEnabled);

    public static float Intensity(Light light) {
        var method = Find(light, LightIntensity, out var self);
        return ((delegate* unmanaged<nint, nint, float>)Code(method))(self, method);
    }

    private static bool Flag(Il2CppObjectBase item, nint method) {
        method = Find(item, method, out var self);
        return ((delegate* unmanaged<nint, nint, byte>)Code(method))(self, method) != 0;
    }

    private static Vector3 Vector(Il2CppObjectBase item, nint method) {
        method = Find(item, method, out var self);
        Vector3 result;
        ((delegate* unmanaged<Vector3*, nint, nint, Vector3*>)Code(method))(&result, self, method);
        return result;
    }

    // Other classes of players have their own version of some methods.
    private static nint Find(Il2CppObjectBase item, nint method, out nint self) => IL2CPP.il2cpp_object_get_virtual_method(self = item.Pointer, method);

    private static nint Info(Type type, string name) =>
        (nint)Il2CppInteropUtils.GetIl2CppMethodInfoPointerFieldForGeneratedMethod(AccessTools.Method(type, name)).GetValue(null)!;

    // The first entry of a method's description is its address.
    private static nint Code(nint method) => *(nint*)method;
}
