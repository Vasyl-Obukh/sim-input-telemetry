namespace PedalOverlay.Core;

public enum EditAction
{
    MoveUp, MoveDown, MoveLeft, MoveRight, MoveFarther, MoveCloser,
    PitchUp, PitchDown, YawLeft, YawRight,
    Larger, Smaller, Reset,
}

/// <summary>Applies keyboard edit steps to a placement.</summary>
public static class PlacementEditor
{
    public const float VrStep = 0.01f, VrFineStep = 0.001f;        // meters
    public const float AngleStep = 1f, AngleFineStep = 0.1f;       // degrees
    public const float ScaleStep = 1.05f, ScaleFineStep = 1.005f;  // multiplier
    public const double DesktopStep = 10, DesktopFineStep = 1;     // DIPs

    public static void Apply(Profiles.VrPlacement p, EditAction action, bool fine)
    {
        float step = fine ? VrFineStep : VrStep;
        float angle = fine ? AngleFineStep : AngleStep;
        float scale = fine ? ScaleFineStep : ScaleStep;

        // Horizontal moves follow the widget's yaw so "left" is always the widget's own left.
        double yaw = p.Yaw * Math.PI / 180.0;
        float rightX = (float)Math.Cos(yaw), rightZ = (float)-Math.Sin(yaw);
        float fwdX = (float)-Math.Sin(yaw), fwdZ = (float)-Math.Cos(yaw); // "farther" direction

        switch (action)
        {
            case EditAction.MoveUp: p.Y += step; break;
            case EditAction.MoveDown: p.Y -= step; break;
            case EditAction.MoveRight: p.X += rightX * step; p.Z += rightZ * step; break;
            case EditAction.MoveLeft: p.X -= rightX * step; p.Z -= rightZ * step; break;
            case EditAction.MoveFarther: p.X += fwdX * step; p.Z += fwdZ * step; break;
            case EditAction.MoveCloser: p.X -= fwdX * step; p.Z -= fwdZ * step; break;
            case EditAction.PitchUp: p.Pitch = WrapAngle(p.Pitch + angle); break;
            case EditAction.PitchDown: p.Pitch = WrapAngle(p.Pitch - angle); break;
            case EditAction.YawLeft: p.Yaw = WrapAngle(p.Yaw + angle); break;
            case EditAction.YawRight: p.Yaw = WrapAngle(p.Yaw - angle); break;
            case EditAction.Larger: p.WidthMeters *= scale; break;
            case EditAction.Smaller: p.WidthMeters /= scale; break;
            case EditAction.Reset:
                var d = new Profiles.VrPlacement();
                p.X = d.X; p.Y = d.Y; p.Z = d.Z; p.Pitch = d.Pitch; p.Yaw = d.Yaw; p.Roll = d.Roll;
                break;
        }
    }

    public static void Apply(Profiles.DesktopPlacement p, EditAction action, bool fine)
    {
        double step = fine ? DesktopFineStep : DesktopStep;
        float scale = fine ? 0.01f : 0.05f;
        switch (action)
        {
            case EditAction.MoveUp: p.Y -= step; break;
            case EditAction.MoveDown: p.Y += step; break;
            case EditAction.MoveLeft: p.X -= step; break;
            case EditAction.MoveRight: p.X += step; break;
            case EditAction.Larger: p.Scale += scale; break;
            case EditAction.Smaller: p.Scale -= scale; break;
            case EditAction.Reset:
                var d = new Profiles.DesktopPlacement();
                p.X = d.X; p.Y = d.Y; p.Scale = d.Scale;
                break;
        }
    }

    private static float WrapAngle(float a)
    {
        a %= 360f;
        if (a > 180f) a -= 360f;
        if (a < -180f) a += 360f;
        return a;
    }

    /// <summary>
    /// Row-major 3x4 transform (rotation | translation) for the overlay: R = Ry(yaw) * Rx(pitch) * Rz(roll).
    /// Matches OpenVR's HmdMatrix34_t layout (m0..m11).
    /// </summary>
    public static float[] ToMatrix34(Profiles.VrPlacement p)
    {
        double y = p.Yaw * Math.PI / 180, x = p.Pitch * Math.PI / 180, z = p.Roll * Math.PI / 180;
        double cy = Math.Cos(y), sy = Math.Sin(y), cx = Math.Cos(x), sx = Math.Sin(x), cz = Math.Cos(z), sz = Math.Sin(z);

        // Ry * Rx
        double[,] ryrx =
        {
            { cy, sy * sx, sy * cx },
            { 0, cx, -sx },
            { -sy, cy * sx, cy * cx },
        };
        double[,] rz =
        {
            { cz, -sz, 0 },
            { sz, cz, 0 },
            { 0, 0, 1 },
        };
        var m = new float[12];
        for (int r = 0; r < 3; r++)
            for (int c = 0; c < 3; c++)
            {
                double v = 0;
                for (int k = 0; k < 3; k++) v += ryrx[r, k] * rz[k, c];
                m[r * 4 + c] = (float)v;
            }
        m[3] = p.X;
        m[7] = p.Y;
        m[11] = p.Z;
        return m;
    }
}
