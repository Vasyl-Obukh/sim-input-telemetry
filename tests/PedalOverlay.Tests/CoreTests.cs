using System.Text.Json;
using PedalOverlay.Core;
using PedalOverlay.Core.Profiles;
using PedalOverlay.Core.Settings;

namespace PedalOverlay.Tests;

public class InputHistoryTests
{
    private static InputFrame At(double t, float throttle = 0) => new() { Time = t, Throttle = throttle };

    [Fact]
    public void CopySince_returns_window_oldest_first()
    {
        var h = new InputHistory(8);
        for (int i = 0; i < 5; i++) h.Add(At(i, i / 10f));
        var dst = new InputFrame[8];

        int n = h.CopySince(2, dst);

        Assert.Equal(3, n);
        Assert.Equal([2.0, 3.0, 4.0], dst.Take(n).Select(f => f.Time));
    }

    [Fact]
    public void Wraps_around_and_keeps_newest()
    {
        var h = new InputHistory(4);
        for (int i = 0; i < 10; i++) h.Add(At(i));
        var dst = new InputFrame[16];

        int n = h.CopySince(double.NegativeInfinity, dst);

        Assert.Equal(4, n);
        Assert.Equal([6.0, 7.0, 8.0, 9.0], dst.Take(n).Select(f => f.Time));
        Assert.True(h.TryGetLatest(out var last));
        Assert.Equal(9, last.Time);
    }

    [Fact]
    public void Small_destination_gets_newest_samples()
    {
        var h = new InputHistory(16);
        for (int i = 0; i < 10; i++) h.Add(At(i));
        var dst = new InputFrame[3];

        int n = h.CopySince(0, dst);

        Assert.Equal([7.0, 8.0, 9.0], dst.Take(n).Select(f => f.Time));
    }
}

public class PlacementEditorTests
{
    [Fact]
    public void Moves_are_relative_to_widget_yaw()
    {
        var p = new VrPlacement { X = 0, Y = 0, Z = 0, Yaw = 90 };
        PlacementEditor.Apply(p, EditAction.MoveRight, fine: false);

        // Turned 90° to the left, the widget's right points away from the user (-Z).
        Assert.Equal(0f, p.X, 4);
        Assert.Equal(-PlacementEditor.VrStep, p.Z, 4);
    }

    [Fact]
    public void Fine_steps_are_smaller()
    {
        var p = new VrPlacement { Y = 0 };
        PlacementEditor.Apply(p, EditAction.MoveUp, fine: true);
        Assert.Equal(PlacementEditor.VrFineStep, p.Y, 5);
    }

    [Fact]
    public void Matrix_is_orthonormal_and_carries_translation()
    {
        var p = new VrPlacement { X = 0.1f, Y = -0.2f, Z = -0.6f, Pitch = -25, Yaw = 30, Roll = 10 };
        var m = PlacementEditor.ToMatrix34(p);

        for (int c = 0; c < 3; c++)
        {
            double len = Math.Sqrt(m[c] * m[c] + m[4 + c] * m[4 + c] + m[8 + c] * m[8 + c]);
            Assert.Equal(1.0, len, 4);
        }
        Assert.Equal(0.1f, m[3]);
        Assert.Equal(-0.2f, m[7]);
        Assert.Equal(-0.6f, m[11]);
    }

    [Fact]
    public void Negative_pitch_faces_widget_upward()
    {
        var m = PlacementEditor.ToMatrix34(new VrPlacement { Pitch = -25, Yaw = 0, Roll = 0 });
        // Third column is the overlay normal; it should point up (+Y) and toward the user (+Z).
        Assert.True(m[6] > 0.3f);
        Assert.True(m[10] > 0.8f);
    }

    [Fact]
    public void Desktop_scale_is_clamped()
    {
        var d = new DesktopPlacement { Scale = 0.3f };
        for (int i = 0; i < 10; i++) PlacementEditor.Apply(d, EditAction.Smaller, false);
        Assert.Equal(0.25f, d.Scale);
    }
}

public class ProfileTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "PedalOverlayTests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    [Fact]
    public void Removed_wheel_icons_load_as_round_instead_of_breaking_the_profile()
    {
        var store = new ProfileStore(_dir);
        File.WriteAllText(Path.Combine(store.ProfilesDirectory, "Old.json"),
            """{ "name": "Old", "isDefault": true, "widget": { "wheel": { "icon": "simagicGtNeo", "rotationDeg": 1080 } } }""");

        var p = Assert.Single(store.LoadProfiles());
        Assert.Equal("Old", p.Name);
        Assert.Equal(WheelIcon.Round, p.Widget.Wheel.Icon);
        Assert.Equal(1080f, p.Widget.Wheel.RotationDeg);
        Assert.Equal(WheelIcon.Custom, JsonSerializer.Deserialize<WheelConfig>("""{ "icon": "custom" }""", ProfileStore.Json)!.Icon);
    }

    [Fact]
    public void Removed_profile_forgets_its_file()
    {
        var store = new ProfileStore(_dir);
        var mgr = new ProfileManager(store);
        var extra = mgr.Add("Extra");
        var path = extra.FilePath;
        Assert.NotNull(path);
        Assert.True(File.Exists(path));

        mgr.Remove(extra);

        Assert.False(File.Exists(path));
        Assert.Null(extra.FilePath); // a late autosave can't write the old file back
    }

    [Fact]
    public void Creates_default_profile_and_round_trips()
    {
        var store = new ProfileStore(_dir);
        var profiles = store.LoadProfiles();
        var def = Assert.Single(profiles);
        Assert.True(def.IsDefault);

        def.Widget.Wheel.Icon = WheelIcon.Formula;
        def.Vr.Pitch = -12.5f;
        def.Games.Add(GameId.RaceRoom);
        store.Save(def);

        var reloaded = Assert.Single(new ProfileStore(_dir).LoadProfiles());
        Assert.Equal(WheelIcon.Formula, reloaded.Widget.Wheel.Icon);
        Assert.Equal(-12.5f, reloaded.Vr.Pitch);
        Assert.Contains(GameId.RaceRoom, reloaded.Games);
        Assert.Contains("\"formula\"", File.ReadAllText(reloaded.FilePath!));
    }

    [Fact]
    public void Game_gets_its_own_profile_cloned_from_default()
    {
        var store = new ProfileStore(_dir);
        var mgr = new ProfileManager(store);
        mgr.Default.Vr.Y = -0.42f;

        mgr.OnGameChanged(GameId.LeMansUltimate);

        var lmu = mgr.Active;
        Assert.False(lmu.IsDefault);
        Assert.Equal("Le Mans Ultimate", lmu.Name);
        Assert.Equal(-0.42f, lmu.Vr.Y);
        Assert.Equal([GameId.LeMansUltimate], lmu.Games);

        // Switching back and forth reuses the same profile.
        mgr.OnGameChanged(GameId.None);
        Assert.True(mgr.Active.IsDefault);
        mgr.OnGameChanged(GameId.LeMansUltimate);
        Assert.Same(lmu, mgr.Active);
        Assert.Equal(2, new ProfileStore(_dir).LoadProfiles().Count);
    }

    [Fact]
    public void Assigning_a_game_removes_it_from_other_profiles()
    {
        var mgr = new ProfileManager(new ProfileStore(_dir));
        mgr.OnGameChanged(GameId.F1_25);
        var f1 = mgr.Active;
        var other = mgr.Add("Formula cars");

        mgr.AssignGame(other, GameId.F1_25, true);

        Assert.DoesNotContain(GameId.F1_25, f1.Games);
        Assert.Contains(GameId.F1_25, other.Games);
        Assert.Same(other, mgr.ForGame(GameId.F1_25));
    }

    [Fact]
    public void Broken_profile_file_is_skipped_and_backed_up()
    {
        var store = new ProfileStore(_dir);
        store.LoadProfiles();
        var broken = Path.Combine(store.ProfilesDirectory, "zz broken.json");
        File.WriteAllText(broken, "{ not json");

        var profiles = new ProfileStore(_dir).LoadProfiles();

        Assert.Single(profiles);
        Assert.True(File.Exists(broken + ".broken"));
    }
}

public class DeviceAxisBindingTests
{
    [Fact]
    public void Reversed_range_maps_rest_to_zero()
    {
        // Pedal rests at 65535 and goes to 0 when pressed.
        var b = new DeviceAxisBinding { RawMin = 65535, RawMax = 0, Deadzone = 0 };
        Assert.Equal(0f, b.Normalize(65535));
        Assert.Equal(1f, b.Normalize(0));
        Assert.Equal(0.5f, b.Normalize(32767), 3);
    }

    [Fact]
    public void Deadzone_and_invert()
    {
        var b = new DeviceAxisBinding { RawMin = 0, RawMax = 1000, Deadzone = 0.02f, Invert = true };
        Assert.Equal(1f, b.Normalize(5));    // inverted 0.995 -> full
        Assert.Equal(0f, b.Normalize(995));  // inverted 0.005 -> zero
    }

    [Fact]
    public void Game_detection_matches_process_names()
    {
        Assert.Equal(GameId.AssettoCorsaCompetizione, GameDetector.Detect(n => n == "AC2-Win64-Shipping"));
        Assert.Equal(GameId.Automobilista2, GameDetector.Detect(n => n == "AMS2"));
        Assert.Equal(GameId.IRacing, GameDetector.Detect(n => n == "iRacingSim64DX11"));
        Assert.Equal(GameId.ProjectCars, GameDetector.Detect(n => n == "pCARS64"));
        Assert.Equal(GameId.ProjectCars2, GameDetector.Detect(n => n == "pCARS2AVX"));
        Assert.Equal(GameId.ProjectCars3, GameDetector.Detect(n => n == "pCARS3"));
        Assert.Equal(GameId.ProjectMotorRacing, GameDetector.Detect(n => n == "ProjectMotorRacingGame"));
        Assert.Equal(GameId.None, GameDetector.Detect(_ => false));
    }
}
