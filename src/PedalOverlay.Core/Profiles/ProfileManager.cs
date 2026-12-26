using System.Collections.ObjectModel;

namespace PedalOverlay.Core.Profiles;

/// <summary>
/// Holds the profile list and decides which one is active. When a game starts for the first time
/// it gets its own profile, cloned from the default, so in-game placement edits stick to that game.
/// </summary>
public sealed class ProfileManager
{
    private readonly ProfileStore _store;
    private Profile _active;

    public ObservableCollection<Profile> Profiles { get; }
    public GameId CurrentGame { get; private set; }

    /// <summary>Raised whenever the active profile changes (on the caller's thread).</summary>
    public event Action<Profile>? ActiveChanged;

    public ProfileManager(ProfileStore store)
    {
        _store = store;
        Profiles = new ObservableCollection<Profile>(store.LoadProfiles());
        _active = Default;
    }

    public Profile Active => _active;

    public Profile Default => Profiles.FirstOrDefault(p => p.IsDefault) ?? Profiles[0];

    public Profile? ForGame(GameId game) =>
        game == GameId.None ? null : Profiles.FirstOrDefault(p => p.Games.Contains(game));

    /// <summary>Activates the profile assigned to <paramref name="game"/>, creating one if needed.</summary>
    public void OnGameChanged(GameId game)
    {
        CurrentGame = game;
        if (game == GameId.None)
        {
            Activate(Default);
            return;
        }

        var profile = ForGame(game);
        if (profile is null)
        {
            profile = ProfileStore.Clone(Default, Games.NameOf(game));
            profile.Games.Add(game);
            _store.Save(profile);
            Profiles.Add(profile);
        }
        Activate(profile);
    }

    public void Activate(Profile profile)
    {
        if (ReferenceEquals(profile, _active)) return;
        _active = profile;
        ActiveChanged?.Invoke(profile);
    }

    public void ActivateNext()
    {
        if (Profiles.Count == 0) return;
        int i = Profiles.IndexOf(_active);
        Activate(Profiles[(i + 1) % Profiles.Count]);
    }

    public Profile Add(string name, Profile? source = null)
    {
        var p = ProfileStore.Clone(source ?? _active, name);
        _store.Save(p);
        Profiles.Add(p);
        return p;
    }

    public void Remove(Profile profile)
    {
        if (profile.IsDefault || Profiles.Count <= 1) return;
        _store.Delete(profile);
        Profiles.Remove(profile);
        if (ReferenceEquals(profile, _active)) Activate(ForGame(CurrentGame) ?? Default);
    }

    /// <summary>A game may belong to only one profile; assigning it here removes it elsewhere.</summary>
    public void AssignGame(Profile profile, GameId game, bool assigned)
    {
        if (assigned)
        {
            foreach (var other in Profiles.Where(p => !ReferenceEquals(p, profile) && p.Games.Contains(game)).ToList())
            {
                other.Games.Remove(game);
                _store.Save(other);
            }
            if (!profile.Games.Contains(game)) profile.Games.Add(game);
        }
        else
        {
            profile.Games.Remove(game);
        }
        _store.Save(profile);
    }

    public void Save(Profile profile) => _store.Save(profile);

    public void SaveAll()
    {
        foreach (var p in Profiles) _store.Save(p);
    }
}
