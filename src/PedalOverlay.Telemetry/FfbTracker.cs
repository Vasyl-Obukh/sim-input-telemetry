using PedalOverlay.Core;

namespace PedalOverlay.Telemetry;

/// <summary>
/// Turns a game's force-feedback output into <see cref="InputFrame.Ffb"/> / <see cref="InputFrame.FfbClipping"/>.
/// Games are expected to report the FFB output where ±1 is the wheel's full scale (RaceRoom documents this;
/// AC/ACC/EVO and LMU are assumed to). If values far above 1 show up, the game evidently reports torque in
/// real units instead: the trace is then scaled to the recent peak and clipping is not marked, because the
/// wheel's limit isn't known.
/// </summary>
public sealed class FfbTracker
{
    public const float ClipLevel = 0.99f;
    /// <summary>Above this the value can't be a normalized output, even a pre-clamp one while clipping hard.</summary>
    public const float UnnormalizedLevel = 3f;
    private const float PeakDecayPerSample = 0.99995f; // ~1 %/s at 250 Hz

    private readonly bool _knownNormalized;
    private float _peak = 1f;

    public FfbTracker(bool knownNormalized = false) => _knownNormalized = knownNormalized;

    /// <summary>True once the game sent values that can't be a normalized output.</summary>
    public bool Unnormalized { get; private set; }

    public void Apply(float raw, ref InputFrame f)
    {
        if (!float.IsFinite(raw))
        {
            f.HasFfb = false;
            f.FfbClipping = false;
            return;
        }

        float mag = Math.Abs(raw);
        if (!_knownNormalized && mag > UnnormalizedLevel) Unnormalized = true;
        f.HasFfb = true;

        if (!Unnormalized)
        {
            f.Ffb = Math.Clamp(raw, -1f, 1f);
            f.FfbClipping = mag >= ClipLevel;
            return;
        }

        _peak = Math.Max(Math.Max(mag, 1e-3f), _peak * PeakDecayPerSample);
        f.Ffb = Math.Clamp(raw / _peak, -1f, 1f);
        f.FfbClipping = false;
    }
}
