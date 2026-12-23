// Compiles Luau and the game's bridge to it (#4973).
//
//   dotnet run build.cs -- windows|linux|macos|android <output folder>
//
// Writes a static library, which a game compiled ahead of time links in, and for a computer a shared one beside it, which
// the editor's builds load. Windows needs Visual Studio's C++ tools, linux and macos clang++ and ar, and android the NDK's, named
// by ANDROID_NDK_ROOT. Every target computes in the same way: no fused multiplications, which would round otherwise.
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

return LuauBuild.Start(args);

/// <summary>Compiles Luau and the game's bridge to it into the libraries a target's game is linked with or loads.</summary>
internal static class LuauBuild
{
    /// <summary>The parts of Luau that are compiled, by their folders: what reads and runs code, without its checker or its command line.</summary>
    private static readonly string[] Parts = ["Common", "Ast", "Bytecode", "Compiler", "VM"];

    /// <summary>The library's name, without what each system puts before it and after it.</summary>
    private const string Name = "engine_luau";

    /// <summary>The folder this file is in, with the bridge's source and Luau's beside it.</summary>
    private static readonly string Here = Folder();

    /// <summary>Windows's own: which failures of this program it shows in a dialog.</summary>
    /// <param name="mode">The failures kept from being shown, a bit each.</param>
    /// <returns>What they were before.</returns>
    [DllImport("kernel32.dll")]
    private static extern uint SetErrorMode(uint mode);

    /// <summary>Builds for the target asked for; what goes wrong is written whole to the console's error output.</summary>
    /// <param name="args">The target and the output folder, as the top of this file gives them.</param>
    /// <returns>The program's exit code: 0 when built, 1 when something failed, 2 when asked wrongly.</returns>
    public static int Start(string[] args)
    {
        if (OperatingSystem.IsWindows())
            SetErrorMode(0x0001 | 0x0002 | 0x8000);
        if (args.Length != 2 || args[0] is not ("windows" or "linux" or "macos" or "android"))
        {
            Console.Error.WriteLine("usage: dotnet run build.cs -- windows|linux|macos|android <output folder>");
            return 2;
        }
        try
        {
            string output = Path.GetFullPath(args[1]);
            Directory.CreateDirectory(output);
            switch (args[0])
            {
                case "windows":
                    Windows(output);
                    break;
                case "linux":
                    Clang(output, ["clang++"], "ar", shared: "so");
                    break;
                case "macos":
                    // The version of macOS .NET's own osx build links for.
                    Clang(output, ["clang++", "-arch", "arm64", "-mmacosx-version-min=12.0"], "ar", shared: "dylib");
                    break;
                default:
                {
                    string host = OperatingSystem.IsWindows() ? "windows-x86_64" : "linux-x86_64";
                    string root = Environment.GetEnvironmentVariable("ANDROID_NDK_ROOT") ?? throw new InvalidOperationException("ANDROID_NDK_ROOT is not set.");
                    string tools = Path.Combine(root, "toolchains", "llvm", "prebuilt", host, "bin");
                    string suffix = OperatingSystem.IsWindows() ? ".exe" : "";
                    // The level .NET's own linux-bionic build links for.
                    Clang(output, [Path.Combine(tools, $"clang++{suffix}"), "--target=aarch64-linux-android21"], Path.Combine(tools, $"llvm-ar{suffix}"),
                        shared: null, copier: Path.Combine(tools, $"llvm-objcopy{suffix}"));
                    break;
                }
            }
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception.ToString());
            return 1;
        }
    }

    /// <summary>The folder of this source file, wherever the build is run from.</summary>
    /// <param name="file">Left out: the compiler gives the path of the file that calls, which is this one.</param>
    private static string Folder([CallerFilePath] string file = "") =>
        Path.GetDirectoryName(file) ?? throw new InvalidOperationException("The build's own folder is unknown.");

    /// <summary>Every C++ file compiled: the bridge, then each part of Luau's, in the order of their names.</summary>
    private static List<string> Sources() =>
    [
        Path.Combine(Here, "ModBridge.cpp"),
        .. Parts.SelectMany(part => Directory.EnumerateFiles(Path.Combine(Here, "luau", part, "src"), "*.cpp").Order(StringComparer.Ordinal)),
    ];

    /// <summary>The folders the compiler looks for headers in, one for each part of Luau.</summary>
    private static IEnumerable<string> Includes() => Parts.Select(part => Path.Combine(Here, "luau", part, "include"));

    /// <summary>Compiles with the newest Visual Studio there is into <c>engine_luau.lib</c> and <c>engine_luau.dll</c>, by a command file that sets its tools up first.</summary>
    /// <param name="output">The folder the libraries, and all that is made on the way to them, are written to.</param>
    /// <exception cref="InvalidOperationException">No Visual Studio with the C++ tools was found, or a tool failed.</exception>
    private static void Windows(string output)
    {
        string vswhere = Path.Combine(Environment.GetEnvironmentVariable("ProgramFiles(x86)") ?? throw new InvalidOperationException("ProgramFiles(x86) is not set."),
            "Microsoft Visual Studio", "Installer", "vswhere.exe");
        string found = Capture(vswhere, ["-latest", "-products", "*", "-requires", "Microsoft.VisualStudio.Component.VC.Tools.x86.x64", "-property", "installationPath"]).Trim();
        if (found.Length == 0)
            throw new InvalidOperationException("No Visual Studio with the C++ tools was found.");
        List<string> sources = Sources();
        var utf8 = new UTF8Encoding(false);
        string options = Path.Combine(output, "compile.rsp");
        File.WriteAllText(options, string.Join("\n",
            ["/nologo /c /MP /O2 /EHsc /MT /DNDEBUG /std:c++17 /W0 /fp:precise", $"/Fo\"{output.Replace('\\', '/')}/\"",
             .. Includes().Select(each => $"/I\"{each}\""), .. sources.Select(each => $"\"{each}\"")]), utf8);
        string objects = Path.Combine(output, "link.rsp");
        File.WriteAllText(objects, string.Join("\n", sources.Select(each => $"\"{Path.Combine(output, Path.GetFileNameWithoutExtension(each) + ".obj")}\"")), utf8);
        string script = Path.Combine(output, "build.cmd");
        File.WriteAllText(script, string.Join("\r\n",
            "@echo off", $"call \"{found}\\VC\\Auxiliary\\Build\\vcvars64.bat\" >nul || exit /b 1",
            $"cl @\"{options}\" || exit /b 1", $"lib /nologo /out:\"{Path.Combine(output, Name + ".lib")}\" @\"{objects}\" || exit /b 1",
            $"link /nologo /dll /out:\"{Path.Combine(output, Name + ".dll")}\" /implib:\"{Path.Combine(output, "shared.lib")}\" @\"{objects}\" || exit /b 1"), utf8);
        Run("cmd", ["/c", script]);
    }

    /// <summary>
    /// One object of them all and the C++ library they use, only the bridge's own functions seen from outside. .NET's
    /// runtime for Android holds an unwinder of its own under the same names (__unw_step), and a C++ exception raised with
    /// the two mixed is never caught.
    /// </summary>
    /// <param name="output">The folder the object is written to.</param>
    /// <param name="compiler">The compiler and what it is always given, which joins the objects here.</param>
    /// <param name="copier">The path of <c>objcopy</c>, which hides every other name.</param>
    /// <param name="objects">The compiled files, joined into one.</param>
    /// <returns>The path of the one object.</returns>
    private static string Seal(string output, IReadOnlyList<string> compiler, string copier, IReadOnlyList<string> objects)
    {
        string whole = Path.Combine(output, "whole.o"), sealed_ = Path.Combine(output, "sealed.o");
        Run(compiler[0], [.. compiler.Skip(1), "-nostdlib", "-r", .. objects, "-Wl,--start-group", "-lc++_static", "-lc++abi", "-lunwind", "-Wl,--end-group", "-o", whole]);
        IEnumerable<string> names = Regex.Matches(File.ReadAllText(Path.Combine(Here, "ModBridge.cpp"), Encoding.UTF8), @"^BRIDGE .*?(Mod[A-Z]\w*)\(", RegexOptions.Multiline)
            .Select(match => match.Groups[1].Value);
        Run(copier, [.. names.Select(name => $"--keep-global-symbol={name}"), whole, sealed_]);
        return sealed_;
    }

    /// <summary>Compiles with <paramref name="compiler"/> into a static library, and a shared one whose name ends in <paramref name="shared"/>, none for null.</summary>
    /// <param name="output">The folder the libraries and the compiled files are written to.</param>
    /// <param name="compiler">The compiler's path or name, and what it is always given: the target it compiles for.</param>
    /// <param name="archiver">The path or name of <c>ar</c>, which makes the static library.</param>
    /// <param name="shared">The ending of a shared library on the target; null to make none.</param>
    /// <param name="copier">The path of <c>objcopy</c>, for a target whose library must show only the bridge's names (<see cref="Seal"/>); null for any other.</param>
    private static void Clang(string output, IReadOnlyList<string> compiler, string archiver, string? shared, string? copier = null)
    {
        var objects = new List<string>();
        foreach (string source in Sources())
        {
            string made = Path.Combine(output, Path.GetFileNameWithoutExtension(source) + ".o");
            Run(compiler[0], [.. compiler.Skip(1), "-c", "-O2", "-DNDEBUG", "-std=c++17", "-fPIC", "-ffp-contract=off", "-fvisibility=hidden",
                .. Includes().Select(each => $"-I{each}"), source, "-o", made]);
            objects.Add(made);
        }
        if (copier is not null)
            objects = [Seal(output, compiler, copier, objects)];
        string library = Path.Combine(output, $"lib{Name}.a");
        File.Delete(library);
        Run(archiver, ["rcs", library, .. objects]);
        if (shared is not null)
            Run(compiler[0], [.. compiler.Skip(1), "-shared", .. objects, "-o", Path.Combine(output, $"lib{Name}.{shared}")]);
    }

    /// <summary>Runs a program, its output going where this build's goes; it throws when the program fails.</summary>
    /// <param name="program">Its path, or a name the system finds it by.</param>
    /// <param name="arguments">What it is given, each quoted as it needs.</param>
    /// <exception cref="InvalidOperationException">It could not be started, or its exit code was not 0.</exception>
    private static void Run(string program, IReadOnlyList<string> arguments)
    {
        var start = new ProcessStartInfo(program) { UseShellExecute = false };
        foreach (string argument in arguments)
            start.ArgumentList.Add(argument);
        using Process process = Process.Start(start) ?? throw new InvalidOperationException($"{program} could not be started.");
        process.WaitForExit();
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"{program} {string.Join(' ', arguments)} failed ({process.ExitCode}).");
    }

    /// <summary>Runs a program and gives what it printed; it throws when the program fails.</summary>
    /// <param name="program">Its path, or a name the system finds it by.</param>
    /// <param name="arguments">What it is given, each quoted as it needs.</param>
    /// <exception cref="InvalidOperationException">It could not be started, or its exit code was not 0.</exception>
    private static string Capture(string program, IReadOnlyList<string> arguments)
    {
        var start = new ProcessStartInfo(program) { UseShellExecute = false, RedirectStandardOutput = true };
        foreach (string argument in arguments)
            start.ArgumentList.Add(argument);
        using Process process = Process.Start(start) ?? throw new InvalidOperationException($"{program} could not be started.");
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"{program} {string.Join(' ', arguments)} failed ({process.ExitCode}).");
        return output;
    }
}
