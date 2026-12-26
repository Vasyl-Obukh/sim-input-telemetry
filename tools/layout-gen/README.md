# Layout generator

The shared-memory readers use byte offsets into each game's structs. Counting those by hand is error-prone,
because the structs are large and mix packing rules: LMU uses `pack(4)` inside a naturally aligned wrapper,
R3E uses `pack(1)`, and AMS2 and Project CARS use natural alignment. So the offsets are computed by a C/C++ compiler from the
real headers and written to `src/PedalOverlay.Telemetry/Layouts/GameLayouts.g.cs`.

## Inputs

| File | Source |
|---|---|
| `SharedMemoryInterface.hpp`, `InternalsPlugin.hpp`, `PluginObjects.hpp` | `Le Mans Ultimate\Support\SharedMemoryInterface\` |
| `SharedMemory.h` | `Automobilista 2\Support\SharedMemory\AMS2_SharedMemoryExampleApp\` (Project CARS 2 and 3 use the same layout up to the fields read here) |
| `r3e.h` | https://github.com/sector3studios/r3e-api (`sample-c/src/r3e.h`) |
| `acphys.c` | AC/ACC/AC EVO physics page transcribed here; it matches the Kunos docs and the `kerb` crate |
| `pcars1.c` | Project CARS 1 `SharedMemory.h` (version 5) transcribed here up to `mAntiLockActive`; PC1 doesn't ship the header |

The headers aren't redistributed in this repo; use the copies that ship with the games.

## Regenerate

Any C++17 compiler that targets Windows x64 works. With [Zig](https://ziglang.org/) (`winget install zig.zig`):

```sh
zig c++ -std=c++17 -target x86_64-windows-gnu -w \
  -I "<LMU>/Support/SharedMemoryInterface" \
  -I "<AMS2>/Support/SharedMemory/AMS2_SharedMemoryExampleApp" \
  -I <dir containing r3e.h> -o offsets.exe offsets.cpp
zig cc -target x86_64-windows-gnu -o acphys.exe acphys.c
zig cc -target x86_64-windows-gnu -o pcars1.exe pcars1.c
{ ./offsets.exe; echo; ./acphys.exe; echo; ./pcars1.exe; } > ../../src/PedalOverlay.Telemetry/Layouts/GameLayouts.g.cs
```

Then run `dotnet test`. `Layout_constants_match_known_sdk_sizes` and the shared-memory reader tests check the result.
