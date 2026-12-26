using System.IO.MemoryMappedFiles;
using System.Runtime.CompilerServices;

namespace PedalOverlay.Telemetry;

/// <summary>Read-only view of a named shared memory mapping created by a game.</summary>
public sealed unsafe class SharedMemoryView : IDisposable
{
    private readonly MemoryMappedFile _file;
    private readonly MemoryMappedViewAccessor _view;
    private byte* _ptr;

    public string Name { get; }
    public long Capacity => _view.Capacity;

    private SharedMemoryView(string name, MemoryMappedFile file, MemoryMappedViewAccessor view)
    {
        Name = name;
        _file = file;
        _view = view;
        _view.SafeMemoryMappedViewHandle.AcquirePointer(ref _ptr);
        _ptr += _view.PointerOffset;
    }

    /// <summary>Opens the mapping, or returns null if the game hasn't created it (yet).</summary>
    public static SharedMemoryView? TryOpen(string name, long minimumSize)
    {
        MemoryMappedFile? file = null;
        try
        {
            file = MemoryMappedFile.OpenExisting(name, MemoryMappedFileRights.Read);
            var view = file.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
            if (view.Capacity < minimumSize)
            {
                view.Dispose();
                file.Dispose();
                return null;
            }
            return new SharedMemoryView(name, file, view);
        }
        catch (Exception ex) when (ex is FileNotFoundException or IOException or UnauthorizedAccessException)
        {
            file?.Dispose();
            return null;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T Read<T>(long offset) where T : unmanaged
    {
        if ((ulong)offset > (ulong)(Capacity - sizeof(T))) throw new ArgumentOutOfRangeException(nameof(offset));
        return Unsafe.ReadUnaligned<T>(_ptr + offset);
    }

    public float F32(long offset) => Read<float>(offset);
    public double F64(long offset) => Read<double>(offset);
    public int I32(long offset) => Read<int>(offset);
    public uint U32(long offset) => Read<uint>(offset);
    public byte U8(long offset) => Read<byte>(offset);

    public void Dispose()
    {
        if (_ptr != null)
        {
            _view.SafeMemoryMappedViewHandle.ReleasePointer();
            _ptr = null;
        }
        _view.Dispose();
        _file.Dispose();
    }
}
