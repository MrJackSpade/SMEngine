# Builds the C# assembly of a Godot project built on the engine: the engine alone with its own checks (Tests/EngineOnly),
# or a game's project. The one way a Godot project is built from the command line.
# Usage: pwsh -File Tools/build-godot.ps1 -Project <the project's folder> [-Sources <folder> ...] [-Optimized]
#   -Project is a path, from the folder the command is run in where it is not whole.
#   -Sources are the folders of code the project is built from beside the engine's own, which a game's project names:
#   its own code, and any shared code of its own.
# Nothing is built when nothing it is built from has changed since the last build began, built the same way: the project
# file, every C# source and project file of the engine (Godot/, Tests/Engine, Shared/) and of the folders given, and the
# project's own folder. A check or a movie run on unchanged
# code starts at once.
# -Optimized builds the same assembly with its code optimised, as an exported build's is: for timing what the game costs a
# player's machine (#4439). The next build without it builds it again as usual.
param(
    [Parameter(Mandatory)][string]$Project,
    [string[]]$Sources = @(),
    [switch]$Optimized
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

try {
    $repository = Split-Path -Parent $PSScriptRoot
    $folder = [IO.Path]::GetFullPath($Project, (Get-Location).Path)
    $given = @($Sources | ForEach-Object { [IO.Path]::GetFullPath($_, (Get-Location).Path) })
    foreach ($source in $given) { if (-not (Test-Path $source)) { throw "There is no folder of sources $source." } }
    $projectFile = @(Get-ChildItem -Path $folder -Filter '*.csproj' -File)
    if ($projectFile.Count -ne 1) { throw "$folder holds $($projectFile.Count) project files, not one." }
    $projectFile = $projectFile[0]
    $assemblyName = [IO.Path]::GetFileNameWithoutExtension($projectFile.Name)
    $log = Join-Path $folder '.godot\build.log'
    New-Item -ItemType Directory -Force -Path (Split-Path $log) | Out-Null

    $assembly = Join-Path $folder ".godot\mono\temp\bin\Debug\$assemblyName.dll"
    $builtFrom = Join-Path $folder '.godot\build.sources'
    # The code every project builds from: the engine's, and what the project names beside it.
    $codeFolders = @(@('Godot', 'Tests\Engine', 'Shared') | ForEach-Object { Join-Path $repository $_ }) + $given
    $builtOf = @($projectFile) +
        @(Get-ChildItem -File -Filter '*.cs' -Path $folder) +
        @(Get-ChildItem -Recurse -File -Include '*.cs', '*.csproj', '*.props', '*.targets' -Path $codeFolders | Where-Object { $_.FullName -notmatch '[\\/](\.godot|bin|obj)[\\/]' })
    $sourceList = ($builtOf | ForEach-Object { $_.FullName } | Sort-Object -Unique) -join "`n"
    if ($Optimized) { $sourceList += "`n(optimized)" }
    if ((Test-Path $assembly) -and (Test-Path $builtFrom) -and (Get-Content -Raw $builtFrom) -eq $sourceList) {
        # The record is dated as the build began. The assembly's own date will not do: a change in the shared core that
        # leaves what the project sees of it as it was is built without the project's assembly being written again.
        $builtAt = (Get-Item $builtFrom).LastWriteTimeUtc
        $changed = @($builtOf | Where-Object { $_.LastWriteTimeUtc -gt $builtAt })
        if ($changed.Count -eq 0) {
            Write-Output "Build up to date: no C# source has changed since $($builtAt.ToLocalTime())."
            exit 0
        }
    }

    $began = [DateTime]::UtcNow
    # Whether the code is optimised is no input MSBuild weighs in building again: going from one to the other, all of it is.
    $wasOptimized = (Test-Path $builtFrom) -and (Get-Content -Raw $builtFrom).EndsWith('(optimized)')
    $whole = if ($wasOptimized -ne $Optimized.IsPresent) { '--no-incremental' } else { '--nologo' }
    & dotnet build $projectFile.FullName --configuration Debug "/p:Optimize=$($Optimized.IsPresent)" $whole --nologo -consoleloggerparameters:NoSummary *> $log
    $exit = $LASTEXITCODE

    $problems = Select-String -Path $log -Pattern ': (error|warning) ' | ForEach-Object { $_.Line.Trim() } | Sort-Object -Unique
    if ($problems) { $problems | ForEach-Object { Write-Output $_ } }
    if ($exit -ne 0) {
        if (-not $problems) { Get-Content $log | Write-Output }
        [Console]::Error.WriteLine("Build failed (exit $exit). Full output: $log")
        exit 1
    }
    # What compiles can still fail in the editor: a class made there ([Tool]) that holds a script type that is not is
    # handed a placeholder it cannot take. The sources are checked for that, and the build fails on it.
    & (Join-Path $PSScriptRoot 'check-editor-types.ps1') -Folders (@(Join-Path $repository 'Godot') + $given)
    if ($LASTEXITCODE -ne 0) {
        [Console]::Error.WriteLine("Build failed: the editor could not load what is listed above.")
        exit 1
    }

    Set-Content -Path $builtFrom -Value $sourceList -NoNewline
    (Get-Item $builtFrom).LastWriteTimeUtc = $began
    Write-Output "Build succeeded."
    exit 0
}
catch {
    [Console]::Error.WriteLine("$($_.Exception.ToString())`n$($_.ScriptStackTrace)")
    exit 1
}
