using PedalOverlay.Core.Settings;

namespace PedalOverlay.App;

/// <summary>Builds the key hint shown in the widget's edit banner from the current hotkeys.</summary>
public static class EditHints
{
    public static string Build(HotkeySettings k, EditTarget target)
    {
        var parts = new List<string> { Keys(k.MoveUp, k.MoveDown, k.MoveLeft, k.MoveRight) + " move" };
        if (target == EditTarget.Vr)
        {
            parts.Add(Keys(k.MoveFarther, k.MoveCloser) + " distance");
            parts.Add(Keys(k.PitchUp, k.PitchDown) + " tilt");
            parts.Add(Keys(k.YawLeft, k.YawRight) + " turn");
        }
        else
        {
            parts[0] = "drag or " + parts[0];
        }
        parts.Add(Keys(k.Larger, k.Smaller) + " size");
        parts.Add(Keys(k.Reset) + " reset");
        parts.Add($"hold {k.FineModifier} for fine steps");
        parts.Add(k.ToggleEdit + " done");
        return string.Join("  ·  ", parts);
    }

    /// <summary>"NumPad8","NumPad2" → "Num 8/2"; other keys are listed with short names.</summary>
    private static string Keys(params string[] keys)
    {
        var names = keys.Select(Short).ToArray();
        if (names.All(n => n.StartsWith("Num ", StringComparison.Ordinal)))
            return "Num " + string.Join("/", names.Select(n => n[4..]));
        return string.Join("/", names);
    }

    private static string Short(string key) => key switch
    {
        "Divide" => "Num /",
        "Multiply" => "Num *",
        "Add" => "Num +",
        "Subtract" => "Num −",
        _ when key.StartsWith("NumPad", StringComparison.OrdinalIgnoreCase) => "Num " + key[6..],
        _ => key,
    };
}
