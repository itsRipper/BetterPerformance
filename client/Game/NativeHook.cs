using System.Reflection;
using System.Runtime.InteropServices;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP.Hook;
using HarmonyLib;
using Il2CppInterop.Common;

namespace BetterPerformance.Game;

// Replaces native functions directly. Harmony cannot reach the engine, and its bridge costs too much for functions that run for every
// character on every frame.
internal static unsafe class NativeHook
{
    private delegate void Replacement();

    private const int LandingSize = 32, LandingPadding = 16;
    private const uint CommitAndReserve = 0x3000, ReadWrite = 0x04, ExecuteRead = 0x20;
    private const byte Nop = 0x90, NearJump = 0xE9;

    // Collected detours would take their code with them.
    private static readonly List<INativeDetour> Installed = [];
    private static readonly HashSet<string> Reported = [];

    public static ManualLogSource? Log { private get; set; }

    public static void Install(nint address, nint replacement, ref nint original)
    {
        var detour = INativeDetour.Create(address, Marshal.GetDelegateForFunctionPointer<Replacement>(Landing(replacement)));
        detour.GenerateTrampoline<Replacement>();
        // Set first: worker threads can call the replacement as soon as it is applied.
        original = detour.TrampolinePtr;
        detour.Apply();
        Installed.Add(detour);
    }

    // BepInEx follows jumps before it patches. Another mod patching the same method would end up in .NET's own entry code and crash
    // EFT, so every hook lands here first, where the padding can be patched.
    private static nint Landing(nint replacement)
    {
        Span<byte> code = stackalloc byte[LandingSize];
        code.Fill(Nop);
        ReadOnlySpan<byte> loadTarget = [0x48, 0xB8], jump = [0xFF, 0xE0];
        loadTarget.CopyTo(code[LandingPadding..]);
        MemoryMarshal.Write(code[(LandingPadding + loadTarget.Length)..], in replacement);
        jump.CopyTo(code[(LandingPadding + loadTarget.Length + sizeof(nint))..]);
        return Executable(code);
    }

    public static nint Executable(ReadOnlySpan<byte> code)
    {
        var size = (nuint)code.Length;
        var address = VirtualAlloc(0, size, CommitAndReserve, ReadWrite);
        if (address == 0) throw new OutOfMemoryException("No memory for a hook.");
        code.CopyTo(new Span<byte>((void*)address, code.Length));
        if (!VirtualProtect(address, size, ExecuteRead, out _)) throw new InvalidOperationException("A hook could not be made executable.");
        FlushInstructionCache(Native.GetCurrentProcess(), address, size);
        return address;
    }

    // Only other mods' ModulePatches, which a ModulePatch of ours can join. Any other change to a method cannot be shared.
    public static bool IsPatched(Type type, string name) => Harmony.GetPatchInfo(AccessTools.Method(type, name)) is { Owners.Count: > 0 };

    public static nint Method(Type type, string name)
    {
        var info = Il2CppInteropUtils.GetIl2CppMethodInfoPointerFieldForGeneratedMethod(AccessTools.Method(type, name));
        var address = *(nint*)(nint)info.GetValue(null)!;
        var start = (byte*)address;
        if (start[0] == NearJump || (start[0] == 0xFF && start[1] == 0x25))
            throw new InvalidOperationException($"Another mod already changes {type.Name}.{name}.");
        return address;
    }

    public static nint Code(string module, int offset, ReadOnlySpan<byte> expected)
    {
        var address = NativeLibrary.Load(module) + offset;
        if (!new ReadOnlySpan<byte>((void*)address, expected.Length).SequenceEqual(expected))
            throw new InvalidOperationException($"{module}+{offset:X} is not the expected function.");
        return address;
    }

    // An exception must not leave a replacement, it would crash EFT. Some replacements run on several threads at once.
    public static void Report(string place, Exception exception)
    {
        lock (Reported)
            if (!Reported.Add(place)) return;
        Log?.LogWarning($"BP_HOOK {place}: {exception.Message}");
    }

    [DllImport("kernel32")]
    private static extern nint VirtualAlloc(nint address, nuint size, uint type, uint protection);

    [DllImport("kernel32")]
    private static extern bool VirtualProtect(nint address, nuint size, uint protection, out uint previous);

    [DllImport("kernel32")]
    private static extern bool FlushInstructionCache(nint process, nint address, nuint size);
}
