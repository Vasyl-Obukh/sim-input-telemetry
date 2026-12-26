namespace PedalOverlay.Core;

/// <summary>
/// Thread-safe ring buffer of input samples. The telemetry thread writes, the render thread copies
/// out the most recent window.
/// </summary>
public sealed class InputHistory
{
    private readonly InputFrame[] _buffer;
    private readonly object _lock = new();
    private int _head;   // next write index
    private int _count;

    public InputHistory(int capacity = 8192)
    {
        if (capacity < 2) throw new ArgumentOutOfRangeException(nameof(capacity));
        _buffer = new InputFrame[capacity];
    }

    public int Capacity => _buffer.Length;

    public int Count
    {
        get { lock (_lock) return _count; }
    }

    public void Add(in InputFrame frame)
    {
        lock (_lock)
        {
            _buffer[_head] = frame;
            _head = (_head + 1) % _buffer.Length;
            if (_count < _buffer.Length) _count++;
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            _head = 0;
            _count = 0;
        }
    }

    /// <summary>The most recent sample, or false when empty.</summary>
    public bool TryGetLatest(out InputFrame frame)
    {
        lock (_lock)
        {
            if (_count == 0)
            {
                frame = default;
                return false;
            }
            frame = _buffer[(_head - 1 + _buffer.Length) % _buffer.Length];
            return true;
        }
    }

    /// <summary>
    /// Copies samples with <c>Time &gt;= since</c>, oldest first, into <paramref name="destination"/>.
    /// If the destination is too small, the newest samples win. Returns the number copied.
    /// </summary>
    public int CopySince(double since, Span<InputFrame> destination)
    {
        lock (_lock)
        {
            // Walk backwards from the newest sample to find how many qualify.
            int available = 0;
            int max = Math.Min(_count, destination.Length);
            while (available < max)
            {
                int idx = (_head - 1 - available + _buffer.Length * 2) % _buffer.Length;
                if (_buffer[idx].Time < since) break;
                available++;
            }

            int start = (_head - available + _buffer.Length * 2) % _buffer.Length;
            for (int i = 0; i < available; i++)
                destination[i] = _buffer[(start + i) % _buffer.Length];
            return available;
        }
    }
}
