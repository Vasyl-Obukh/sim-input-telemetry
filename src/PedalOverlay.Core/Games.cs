namespace PedalOverlay.Core;

/// <summary>Supported games. Profiles store these by name, so new games can go anywhere in the list.</summary>
public enum GameId
{
    None = 0,
    AssettoCorsa,
    AssettoCorsaCompetizione,
    AssettoCorsaEvo,
    LeMansUltimate,
    Automobilista2,
    RaceRoom,
    F1_23,
    F1_24,
    F1_25,
    IRacing,
    ProjectCars,
    ProjectCars2,
    ProjectCars3,
    ProjectMotorRacing,
}

public sealed record GameInfo(GameId Id, string DisplayName, string[] ProcessNames, string SetupHint)
{
    /// <summary>Steam app id, used to find the install folder and Steam's cached icon; 0 if not on Steam.</summary>
    public int SteamAppId { get; init; }

    /// <summary>Executable (relative to the install folder) whose icon to show, when the game process's own has none.</summary>
    public string? IconExe { get; init; }

    /// <summary>Install folders outside Steam (environment variables allowed).</summary>
    public string[] OtherInstallDirs { get; init; } = [];
}

public static class Games
{
    public const int PmrUdpPort = 7576;

    public static readonly IReadOnlyList<GameInfo> All =
    [
        new(GameId.AssettoCorsa, "Assetto Corsa", ["acs"],
            "No setup needed. Data appears once you are on track.")
            { SteamAppId = 244210, IconExe = "AssettoCorsa.exe" },
        new(GameId.AssettoCorsaCompetizione, "Assetto Corsa Competizione", ["AC2-Win64-Shipping"],
            "No setup needed. Data appears once you are on track.")
            { SteamAppId = 805550 },
        new(GameId.AssettoCorsaEvo, "Assetto Corsa EVO", ["AssettoCorsaEVO"],
            "No setup needed. AC EVO is in early access; if values look wrong after a game patch, the shared memory layout may have changed.")
            { SteamAppId = 3058630 },
        new(GameId.LeMansUltimate, "Le Mans Ultimate", ["Le Mans Ultimate"],
            "Turn on LMU's built-in shared memory option in the game settings (it can be off by default), then rejoin the session. No plugin DLL is needed.")
            { SteamAppId = 2399420 },
        new(GameId.IRacing, "iRacing", ["iRacingSim64DX11", "iRacingSim64"],
            "No setup needed. Data appears once you are in the car. If it never does, check that irsdkEnableMem=1 in Documents\\iRacing\\app.ini.")
            { SteamAppId = 266410, OtherInstallDirs = [@"%ProgramFiles(x86)%\iRacing", @"%ProgramFiles%\iRacing"] },
        new(GameId.Automobilista2, "Automobilista 2", ["AMS2AVX", "AMS2"],
            "In AMS2: Options > System > Shared Memory = \"Project CARS 2\".")
            { SteamAppId = 1066890 },
        new(GameId.ProjectCars, "Project CARS", ["pCARS64", "pCARS", "pCARSAVX", "pCARSGld"],
            "In Project CARS: Options & Help > Visuals > Hardware > \"Use Shared Memory\" = Yes.")
            { SteamAppId = 234630 },
        new(GameId.ProjectCars2, "Project CARS 2", ["pCARS2AVX", "pCARS2", "pCARS2Gld"],
            "In Project CARS 2: Options > System > Shared Memory = \"Project CARS 2\".")
            { SteamAppId = 378860 },
        new(GameId.ProjectCars3, "Project CARS 3", ["pCARS3", "pCARS3Gld"],
            "In Project CARS 3: Options > System > Shared Memory = \"Project CARS 2\". If the setting doesn't stick, set it to \"Project CARS 1\", restart the game and set it back.")
            { SteamAppId = 958400 },
        new(GameId.ProjectMotorRacing, "Project Motor Racing", ["ProjectMotorRacingGame", "ProjectMotorRacing"],
            $"In PMR: Settings > Preferences > UDP Enabled On, UDP Frequency 60, UDP Port {PmrUdpPort}. Leave UDP Host at 224.0.0.150 (or use 127.0.0.1).")
            { SteamAppId = 299970 },
        new(GameId.RaceRoom, "RaceRoom Racing Experience", ["RRRE64", "RRRE"],
            "No setup needed. Data appears once you are on track.")
            { SteamAppId = 211500 },
        new(GameId.F1_23, "F1 23", ["F1_23"],
            "In F1 23: Settings > Telemetry Settings > UDP Telemetry On, UDP Port 20777, Send Rate 60Hz, Format 2023.")
            { SteamAppId = 2108330 },
        new(GameId.F1_24, "F1 24", ["F1_24"],
            "In F1 24: Settings > Telemetry Settings > UDP Telemetry On, UDP Port 20777, Send Rate 60Hz, Format 2024.")
            { SteamAppId = 2488620 },
        new(GameId.F1_25, "F1 25", ["F1_25"],
            "In F1 25: Settings > Telemetry Settings > UDP Telemetry On, UDP Port 20777, Send Rate 60Hz, Format 2025.")
            { SteamAppId = 3059520 },
    ];

    public static GameInfo? Get(GameId id) => All.FirstOrDefault(g => g.Id == id);

    public static string NameOf(GameId id) => id == GameId.None ? "No game" : Get(id)?.DisplayName ?? id.ToString();

    public static bool IsF1(GameId id) => id is GameId.F1_23 or GameId.F1_24 or GameId.F1_25;
}
