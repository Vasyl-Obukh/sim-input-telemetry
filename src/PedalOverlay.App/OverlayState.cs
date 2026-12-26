namespace PedalOverlay.App;

public enum EditTarget
{
    Vr,
    Desktop,
}

/// <summary>State shared between the UI thread and the render thread.</summary>
public sealed class OverlayState
{
    private volatile bool _visible = true;
    private volatile bool _editMode;
    private volatile EditTarget _editTarget = EditTarget.Desktop;
    private volatile bool _vrConnected;
    private volatile string? _editHint;

    public bool Visible { get => _visible; set => _visible = value; }
    public bool EditMode { get => _editMode; set => _editMode = value; }
    public EditTarget EditTarget { get => _editTarget; set => _editTarget = value; }
    public bool VrConnected { get => _vrConnected; set => _vrConnected = value; }
    /// <summary>Key hint shown in the widget while editing.</summary>
    public string? EditHint { get => _editHint; set => _editHint = value; }
}
