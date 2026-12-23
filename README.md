# Engine

A 2D engine for Godot, in C#: a fixed 60 updates a second, whole-pixel collision of its own, rooms kept as files, looks,
mods in sandboxed Luau, and a game plugged in at one place, its `GameDefinition`.

- `Godot/` is the engine: the Godot code a game's project shares as a resource folder (`res://engine`).
- `Shared/` is what the engine shares with programs that are not Godot projects: its values, its JSON, the generators
  and Luau.
- `Tests/Engine` is the engine's checks, and `Tests/EngineOnly` the Godot project that holds the engine and nothing of
  any game. `pwsh -File Tests/check.ps1` builds it and runs them.
- `Tools/` builds and imports a Godot project built on the engine.
- `packages/` holds the C# packages of our build of Godot, which every project names as its SDK.
- `Docs/` says [how the engine's repositories and a game's stand to each other](Docs/repositories.md).
