using PedalOverlay.Core;

namespace PedalOverlay.Telemetry.Sources;

/// <summary>
/// Synthetic lap (straight, heavy braking with ABS, trail braking, corner, exit) for previewing the
/// widget without a game. Enabled with --demo or from the tray menu.
/// </summary>
public sealed class DemoSource : ITelemetrySource
{
    private const double LapSeconds = 14;

    public GameId Game => GameId.None;
    public string Name => "Demo lap";
    public SourceStatus Status => SourceStatus.Live;
    public string? StatusDetail => "Showing a simulated lap.";

    public bool TryRead(ref InputFrame f)
    {
        Sample(Clock.Now, ref f);
        return true;
    }

    public static void Sample(double time, ref InputFrame f)
    {
        double u = time % LapSeconds;
        float thr = 0, brk = 0, clu = 0, steer = 0, speed;
        bool abs = false;
        int gear;
        static double Seg(double u, double a, double b) => Math.Clamp((u - a) / (b - a), 0, 1);

        if (u < 3) { thr = 1; gear = u > 1.5 ? 6 : 5; speed = (float)(230 + u * 12); }
        else if (u < 3.15) { thr = (float)(1 - Seg(u, 3, 3.15)); gear = 6; speed = 266; }
        else if (u < 5.6)
        {
            double k = Seg(u, 3.15, 5.6);
            double b = k < 0.08 ? k / 0.08 * 0.96 : 0.96 - Math.Max(0, k - 0.45) * 1.2;
            brk = (float)Math.Max(0.25, b + Math.Sin(u * 40) * 0.015);
            abs = k is > 0.1 and < 0.5 && Math.Sin(u * 55) > -0.2;
            speed = (float)(266 - k * 170);
            gear = Math.Max(2, 6 - (int)(k * 4.5));
            clu = Math.Abs(Math.Sin(k * 4.5 * Math.PI)) > 0.9 ? 0.6f : 0f;
            steer = (float)(-Math.Max(0, k - 0.6) * 0.9);
        }
        else if (u < 7.2)
        {
            double k = Seg(u, 5.6, 7.2);
            brk = (float)Math.Max(0, 0.25 - k * 0.6);
            steer = (float)(-0.36 - Math.Sin(k * Math.PI) * 0.1);
            thr = k > 0.5 ? (float)((k - 0.5) * 0.5) : 0;
            speed = (float)(96 - k * 8);
            gear = 2;
        }
        else if (u < 10)
        {
            double k = Seg(u, 7.2, 10);
            thr = (float)Math.Min(1, 0.25 + k * 1.3 + Math.Sin(u * 9) * 0.03 * (1 - k));
            steer = (float)(-0.36 * (1 - k));
            speed = (float)(88 + k * 110);
            gear = 2 + (int)(k * 3);
        }
        else { thr = 1; speed = (float)(198 + (u - 10) * 8); gear = 5; }

        f.Throttle = InputFrame.Clamp01(thr);
        f.Brake = InputFrame.Clamp01(brk);
        f.Clutch = clu;
        f.Steering = steer;
        f.SteeringRangeDeg = 0;
        f.Gear = gear;
        f.HasGear = true;
        f.SpeedKmh = speed;
        f.HasSpeed = true;
        f.Abs = abs ? AidActivity.Active : AidActivity.Inactive;
        f.Tc = thr > 0.4 && u is > 7.6 and < 8.4 ? AidActivity.Active : AidActivity.Inactive;

        // FFB: grows with cornering and braking load; clips briefly at turn-in.
        float ffb = 0.18f + Math.Abs(steer) * 2.2f + brk * 0.35f + (float)Math.Sin(u * 23) * 0.025f;
        f.Ffb = Math.Clamp(ffb, 0f, 1f);
        f.HasFfb = true;
        f.FfbClipping = ffb >= FfbTracker.ClipLevel;
        f.WheelSteering = steer;
        f.HasWheelSteering = false;
    }

    public void Dispose() { }
}
