using System.Diagnostics;

namespace PedalOverlay.Core;

/// <summary>Process-wide monotonic clock in seconds.</summary>
public static class Clock
{
    private static readonly long Start;

    // Explicit static constructor: guarantees Start is set before the first Now call reads the timestamp
    // (with lazy field init, the first Now could otherwise come out slightly negative).
    static Clock() => Start = Stopwatch.GetTimestamp();

    public static double Now => (Stopwatch.GetTimestamp() - Start) / (double)Stopwatch.Frequency;
}
