using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using UnityEngine;

namespace BetterPerformance.Game;

// Copies a small level of EFT's depth pyramid to main memory without making anything wait. The build of Unity in EFT has no asynchronous
// readback, so this asks Direct3D for it on the render thread. The result arrives a few frames later.
internal sealed unsafe class DepthReader : IDisposable {
    public const int Slots = 6;

    private const int WidestLevel = 512;
    // An event carries the reader's number and the slot to copy, or one of these two values.
    private const int ReleaseEvent = Slots, CollectEvent = Slots + 1, EventsPerReader = Slots + 2;
    private const int Free = 0, Requested = 1, Copied = 2, Received = 3;
    private const uint FormatR32Typeless = 39, FormatR32Float = 41, UsageStaging = 3, CpuRead = 0x20000, MapRead = 1, DoNotWait = 0x100000;
    private const int StillDrawing = unchecked((int)0x887A000A);
    // Positions in the interfaces' method tables, as declared in d3d11.h.
    private const int AddRefMethod = 1, ReleaseMethod = 2, GetDevice = 3, CreateTexture2D = 5, GetDescription = 10, MapMethod = 14, UnmapMethod = 15,
        GetImmediateContext = 40, CopySubresourceRegion = 46;

    private struct TextureDescription {
        public uint Width, Height, Levels, ArraySize, Format, SampleCount, SampleQuality, Usage, BindFlags, CpuAccess, Misc;
    }

    private struct Mapped {
        public byte* Data;
        public uint RowBytes, DepthBytes;
    }

    private static readonly ConcurrentDictionary<int, DepthReader> Readers = [];
    private static int _created;

    private readonly int _number = _created++;
    private readonly Action<int, float[]> _receive;
    private readonly int[] _states = new int[Slots];
    private readonly float[][] _depths = new float[Slots][];
    private readonly nint[] _staging = new nint[Slots];
    private readonly nint _source;
    private readonly RenderTexture _pyramid;
    private nint _context;
    private volatile Exception? _failure;

    public int Level { get; }
    public int Width { get; }
    public int Height { get; }
    public Exception? Failure => _failure;

    // The receiver runs on a worker thread. Its slot stays taken until it is given back.
    public DepthReader(RenderTexture pyramid, nint source, Action<int, float[]> receive) {
        _receive = receive;
        _pyramid = pyramid;
        while (pyramid.width >> Level > WidestLevel) Level++;
        Width = pyramid.width >> Level;
        Height = pyramid.height >> Level;
        _source = source;
        // EFT replaces the texture when the resolution changes, possibly before the render thread is done with it.
        ((delegate* unmanaged<nint, uint>)Method(_source, AddRefMethod))(_source);
        Readers[_number] = this;
    }

    public bool Reads(RenderTexture pyramid) => _pyramid == pyramid && pyramid.IsCreated();

    public bool TryReserve(out int slot) {
        slot = Array.IndexOf(_states, Free);
        if (slot < 0) return false;
        Volatile.Write(ref _states[slot], Requested);
        return true;
    }

    public void GiveBack(int slot) => Volatile.Write(ref _states[slot], Free);

    // To be called when the frame of the reserved slot has been drawn.
    public void Request(int slot) => Send(slot);

    // Copies are collected along with the next request, which cannot come while every slot is taken.
    public void CollectIfFull() {
        if (Array.IndexOf(_states, Free) < 0) Send(CollectEvent);
    }

    public void Dispose() => Send(ReleaseEvent);

    private void Send(int value) =>
        GL.IssuePluginEvent((nint)(delegate* unmanaged<int, void>)&OnRenderThread, _number * EventsPerReader + value);

    [UnmanagedCallersOnly]
    private static void OnRenderThread(int value) {
        if (!Readers.TryGetValue(value / EventsPerReader, out var reader)) return;
        try {
            var slot = value % EventsPerReader;
            if (slot == ReleaseEvent) reader.Release();
            else if (reader._failure == null) {
                reader.Collect();
                if (slot != CollectEvent) reader.Copy(slot);
            }
        }
        catch (Exception exception) { reader._failure = exception; }
    }

    private void Collect() {
        for (var slot = 0; slot < Slots; slot++)
            if (Volatile.Read(ref _states[slot]) == Copied) Collect(slot);
    }

    private void Copy(int requested) {
        if (_context == 0) Create();
        ((delegate* unmanaged<nint, nint, uint, uint, uint, uint, nint, uint, nint, void>)Method(_context, CopySubresourceRegion))
            (_context, _staging[requested], 0, 0, 0, 0, _source, (uint)Level, 0);
        Volatile.Write(ref _states[requested], Copied);
    }

    private void Collect(int slot) {
        Mapped mapped;
        var result = ((delegate* unmanaged<nint, nint, uint, uint, uint, Mapped*, int>)Method(_context, MapMethod))
            (_context, _staging[slot], 0, MapRead, DoNotWait, &mapped);
        if (result == StillDrawing) return;
        Marshal.ThrowExceptionForHR(result);
        for (var row = 0; row < Height; row++)
            new ReadOnlySpan<float>(mapped.Data + row * mapped.RowBytes, Width).CopyTo(_depths[slot].AsSpan(row * Width));
        ((delegate* unmanaged<nint, nint, uint, void>)Method(_context, UnmapMethod))(_context, _staging[slot], 0);
        Volatile.Write(ref _states[slot], Received);
        ThreadPool.UnsafeQueueUserWorkItem(static item => item.Reader.Receive(item.Slot), (Reader: this, Slot: slot), preferLocal: false);
    }

    private void Receive(int slot) {
        try { _receive(slot, _depths[slot]); }
        catch (Exception exception) { _failure = exception; }
    }

    private void Create() {
        nint device, context;
        ((delegate* unmanaged<nint, nint*, void>)Method(_source, GetDevice))(_source, &device);
        try {
            TextureDescription description;
            ((delegate* unmanaged<nint, TextureDescription*, void>)Method(_source, GetDescription))(_source, &description);
            if (description.Format is not (FormatR32Typeless or FormatR32Float)) throw new NotSupportedException($"The depth pyramid has format {description.Format}.");
            description = new TextureDescription {
                Width = (uint)Width, Height = (uint)Height, Levels = 1, ArraySize = 1, Format = FormatR32Float, SampleCount = 1, Usage = UsageStaging, CpuAccess = CpuRead
            };
            for (var slot = 0; slot < Slots; slot++) {
                nint texture;
                Marshal.ThrowExceptionForHR(((delegate* unmanaged<nint, TextureDescription*, nint, nint*, int>)Method(device, CreateTexture2D))(device, &description, 0, &texture));
                _staging[slot] = texture;
                _depths[slot] = new float[Width * Height];
            }
            ((delegate* unmanaged<nint, nint*, void>)Method(device, GetImmediateContext))(device, &context);
            _context = context;
        }
        finally { Release(device); }
    }

    private void Release() {
        foreach (var texture in _staging) Release(texture);
        Array.Clear(_staging);
        Release(_context);
        Release(_source);
        _context = 0;
        Readers.TryRemove(_number, out _);
    }

    private static void Release(nint item) {
        if (item != 0) ((delegate* unmanaged<nint, uint>)Method(item, ReleaseMethod))(item);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static nint Method(nint item, int index) => (*(nint**)item)[index];
}
