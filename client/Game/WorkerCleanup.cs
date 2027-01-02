using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace BetterPerformance.Game;

// When Unity detaches a background worker during a garbage collection, the collector finishes at once in case the thread's stack goes away.
// New objects wait for that, up to 0.7 s of 40-100 ms frames. These workers never end, so the collection can go on in small steps.
internal sealed unsafe class WorkerCleanup(Settings settings) : IOptimisation {
    private const int WaitForCollection = 0x684790;
    private const string WorkerName = "Background Job.Worker";
    private const int MaxWorkers = 64;

    // Thread numbers of the workers, ended by a zero. A zero at the start lets every thread wait.
    private static int* _workers;

    public string Name => "WorkerCleanup";
    public bool Enabled => _workers != null && settings.WorkerCleanup.Value;

    public static void Install() {
        var address = NativeHook.Code("GameAssembly.dll", WaitForCollection, [0x40, 0x57, 0x48, 0x83, 0xEC, 0x40, 0x83, 0x3D, 0x23, 0xD7, 0xF5, 0x06, 0x00]);
        var workers = (int*)NativeMemory.AllocZeroed(MaxWorkers + 1, sizeof(int));
        var original = (nint*)NativeMemory.AllocZeroed((nuint)sizeof(nint));
        NativeHook.Install(address, NativeHook.Executable(SkipWorkers((nint)workers, (nint)original)), ref *original);
        _workers = workers;
    }

    public void Start() {
        // Windows gives the numbers of ended threads to new ones, so an old list must not be used again.
        var workers = FindWorkers();
        for (var index = 1; index <= MaxWorkers; index++) _workers[index] = index < workers.Length ? workers[index] : 0;
        Volatile.Write(ref _workers[0], workers.FirstOrDefault());
    }

    public void Tick(float deltaTime) { }
    public void Stop() => Volatile.Write(ref _workers[0], 0);

    private static int[] FindWorkers() {
        using var process = Process.GetCurrentProcess();
        return process.Threads.Cast<ProcessThread>().Select(thread => thread.Id)
            .Where(id => Native.ThreadName(id).StartsWith(WorkerName, StringComparison.Ordinal)).Take(MaxWorkers).ToArray();
    }

    // EFT also calls this for threads that are ending. .NET has already let go of those and ends the process when they enter it, so this
    // has to be machine code.
    private static byte[] SkipWorkers(nint workers, nint original) {
        byte[] code = [
            0x48, 0xB8, .. Bytes(workers),                         // mov rax, workers
            0x65, 0x44, 0x8B, 0x14, 0x25, 0x48, 0x00, 0x00, 0x00,  // mov r10d, gs:[0x48], the number of this thread
            0x44, 0x8B, 0x18,                                      // next: mov r11d, [rax]
            0x45, 0x85, 0xDB,                                      // test r11d, r11d
            0x74, 0x0A,                                            // jz wait
            0x48, 0x83, 0xC0, 0x04,                                // add rax, 4
            0x45, 0x39, 0xD3,                                      // cmp r11d, r10d
            0x75, 0xEF,                                            // jne next
            0xC3,                                                  // ret
            0x48, 0xB8, .. Bytes(original),                        // wait: mov rax, original
            0xFF, 0x20                                             // jmp [rax]
        ];
        return code;
    }

    private static byte[] Bytes(nint address) {
        var bytes = new byte[sizeof(nint)];
        BinaryPrimitives.WriteInt64LittleEndian(bytes, address);
        return bytes;
    }
}
