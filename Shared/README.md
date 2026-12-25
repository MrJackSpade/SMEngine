# Shared

The code the engine shares with programs that are not Godot projects: a game's tools, and the tools that check a
project. Nothing here references Godot, so each of those programs builds and runs on .NET alone, and reads and writes
the engine's files exactly as the engine does.

## What goes here

| Folder | What it holds |
| --- | --- |
| `Core/` | Exact numbers the engine computes with (`Shared/`), the classes of its data files (`Values/`), and how those files are read and written (`Json/`). |
| `Scripting/` | What runs the code a mod carries: Luau, behind a boundary another language could stand behind too. `native/` holds Luau's C++ source, the bridge to it, and the program that compiles them (`build.cs`). |
| `Generators/` | The source generators the projects run as they compile: `Json/` writes the readers and writers of the data files, `Configuration/` makes the settings that `[Configuration]` properties read, `Mods/` joins mods' code to the game and writes the reference of what mods reach, and `Shaders/` lists every shader a game draws with. |

`Directory.Build.props` gives every project here the same settings: the latest C#, nullable references, documentation
comments, and warnings treated as errors.

A project's folder is its namespace with its parts in reverse order, without the engine's name
(`Engine.Json.Generator` is `Generators/Json`), and every generator is in `Generators/`.
