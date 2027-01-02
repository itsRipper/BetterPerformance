using System.Runtime.InteropServices;

namespace BetterPerformance.Game;

internal static class Native
{
    public const int PriorityAboveNormal = 1;

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length;
        public uint Load;
        public ulong TotalPhysical, AvailablePhysical, TotalPageFile, AvailablePageFile, TotalVirtual, AvailableVirtual, AvailableExtended;
    }

    [DllImport("kernel32.dll")] public static extern nint GetCurrentThread();
    [DllImport("kernel32.dll")] public static extern int GetThreadPriority(nint thread);
    [DllImport("kernel32.dll")] public static extern bool SetThreadPriority(nint thread, int priority);
    [DllImport("kernel32.dll")] private static extern int GetThreadDescription(nint thread, out nint name);
    [DllImport("kernel32.dll")] private static extern nint OpenThread(uint access, bool inherit, int id);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint handle);
    [DllImport("kernel32.dll")] private static extern nint LocalFree(nint memory);
    [DllImport("kernel32.dll")] public static extern nint GetCurrentProcess();
    [DllImport("kernel32.dll")] private static extern bool GetProcessAffinityMask(nint process, out nuint processMask, out nuint systemMask);
    [DllImport("kernel32.dll")] private static extern bool SetProcessAffinityMask(nint process, nuint mask);
    [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

    public static string ThreadName(int id)
    {
        const uint queryLimitedInformation = 0x0800;
        var thread = OpenThread(queryLimitedInformation, false, id);
        if (thread == 0) return "";
        var found = GetThreadDescription(thread, out var text) >= 0;
        CloseHandle(thread);
        if (!found) return "";
        var name = Marshal.PtrToStringUni(text) ?? "";
        LocalFree(text);
        return name;
    }

    public static long AvailablePhysicalBytes()
    {
        var status = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        return GlobalMemoryStatusEx(ref status) ? (long)status.AvailablePhysical : long.MaxValue;
    }

    public static (nuint Process, nuint System) Affinity() =>
        GetProcessAffinityMask(GetCurrentProcess(), out var process, out var system) ? (process, system) : (0, 0);

    public static bool SetAffinity(nuint mask) => SetProcessAffinityMask(GetCurrentProcess(), mask);
}
