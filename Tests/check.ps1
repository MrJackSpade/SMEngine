# Builds a checks' Godot project (only where its C# has changed), then runs its checks headless through the one
# test-runner scene, in one Godot process (several on a machine spared the one-instance rule). The one way checks are run.
# Usage: pwsh -File Tests/check.ps1 [--project <folder> [--sources <folder>;<folder>...]] [--beside <product>] [--mod=<folder>] [name ...]
#   With no project, the checks are the engine's alone, built and run in the project that holds the engine and nothing
#   of any game (Tests/EngineOnly): that they pass there is what shows the engine stands without a game.
#   A game gives its own checks' project, and the folders of code it is built from beside the engine's.
#   With --mod= and a mod's folder, the checks are those the mod keeps with it. Each lays the mod itself, with the options
#   it is about, so nothing is laid over the others. Give the folder without its drive: pwsh -File cuts an argument at its
#   first colon.
#   With no names, every check runs. With names, only checks whose class or method name contains one of them run.
# The checks run one Godot process at a time, at idle priority, and never while another Godot instance runs, whoever began it
# (Tools/one-godot.ps1, which says why, and which machines are spared it): an instance is also a product named with
# --beside, as a game names its own exported build. It is looked for as the run begins and again just before the checks'
# processes start; with one running the run ends at once, failing, and names it. A run of every check is shared among
# several processes, each a part of them, so that each begins with nothing of the others' and none outgrows its memory: one
# after another, or side by side on a machine spared the rule. Godot runs with --headless: nothing is drawn.
# Each run keeps its processes' logs in a folder of its own, the project's .godot/checks/<when it began>, which it names as
# it begins, so that no run writes over another's; and each check's result, with what its process says, is printed as it
# comes, so that a run stopped part of the way says how far it went. At the end the failures are said again, with how many
# passed and failed.
# A run takes 30 minutes at the most, from its start, its build among them: the owner's words, 2027-01-01, "The full test
# suite (movies excluded) does NOT EXCEED 30 FUCKING MINUTES", "EVER". One still going then is stopped, its processes
# ended, and fails, saying so and how many checks had reported.
# A check process holds 1 GB of memory at the most, the owner, 2027-01-01: "Now set a 1GB memory cap on the test process so
# it dies if it exceeds 1gb". Each is looked at as its results are read, every half second; one holding more is ended, and
# the run fails, naming the last check it reported.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
. (Join-Path $PSScriptRoot '..\Tools\one-godot.ps1')

# The longest a run may take, from its start.
$Limit = [TimeSpan]::FromMinutes(30)
# The most memory a check process may hold.
$MemoryLimit = 1GB
# How many processes a run of every check is shared among.
$PartsOfAll = 8
$began = [Diagnostics.Stopwatch]::StartNew()

# Fails the run once it has taken longer than it may, saying what it was doing.
function Assert-WithinLimit([string] $doing) {
    if ($began.Elapsed -gt $Limit) {
        throw "The run has taken $([int]$began.Elapsed.TotalMinutes) minutes, past the $($Limit.TotalMinutes) a run may take, $doing."
    }
}

try {
    $project = Join-Path $PSScriptRoot 'EngineOnly'
    $sources = @()
    $names = @($args)
    if ($names.Count -gt 1 -and $names[0] -eq '--project') {
        $project = [IO.Path]::GetFullPath($names[1], (Get-Location).Path)
        $names = @($names | Select-Object -Skip 2)
    }
    if ($names.Count -gt 1 -and $names[0] -eq '--sources') {
        $sources = @($names[1].Split(';') | ForEach-Object { [IO.Path]::GetFullPath($_, (Get-Location).Path) })
        $names = @($names | Select-Object -Skip 2)
    }
    $beside = @()
    while ($names.Count -gt 1 -and $names[0] -eq '--beside') {
        $beside += $names[1]
        $names = @($names | Select-Object -Skip 2)
    }

    Assert-NoGodotRuns 'as the run begins' -Beside $beside
    # Godot runs from its project's folder, so the mod's is given it whole.
    $names = @($names | ForEach-Object { if ($_ -like '--mod=?*') { "`"--mod=$([IO.Path]::TrimEndingDirectorySeparator((Resolve-Path -LiteralPath $_.Substring(6)).Path))`"" } else { $_ } })
    # Called here and not as a program of its own, which would take a list of folders as one word.
    & (Join-Path $PSScriptRoot '..\Tools\build-godot.ps1') -Project $project -Sources $sources
    if ($LASTEXITCODE -ne 0) { exit 1 }
    & (Join-Path $PSScriptRoot '..\Tools\import-godot.ps1') -Project $project
    if ($LASTEXITCODE -ne 0) { exit 1 }
    Assert-WithinLimit 'before its checks began'

    $godot = & (Join-Path $PSScriptRoot '..\Tools\godot-editor.ps1')

    # How many processes run at once: one, or several where the machine is spared that (see the top of this file). Every check
    # is shared among the parts; those a name was given for are few, and one process's.
    $atOnce = Get-GodotProcessCount
    $parts = if ($names.Count -eq 0) { [Math]::Max($PartsOfAll, $atOnce) } else { $atOnce }
    Assert-NoGodotRuns 'as the checks would start' -Beside $beside
    $logs = Join-Path $project ".godot\checks\$((Get-Date).ToString('yyyyMMdd-HHmmss-fff'))"
    New-Item -ItemType Directory -Path $logs -Force | Out-Null
    Write-Output "Logs: $logs"
    $runs = @()

    # Starts the next part's process.
    function Start-Part {
        $index = $script:runs.Count
        $out = Join-Path $logs "check.$index.out.log"
        $err = Join-Path $logs "check.$index.err.log"
        $arguments = @('--headless', '--path', "`"$project`"", 'res://engine_tests/test_runner.tscn', '--', "--shard=$index/$parts") + $names
        $process = Start-Process -FilePath $godot -ArgumentList $arguments -NoNewWindow -PassThru -RedirectStandardOutput $out -RedirectStandardError $err
        $process.PriorityClass = [System.Diagnostics.ProcessPriorityClass]::Idle
        $script:runs += [pscustomobject]@{ Process = $process; Out = $out; Err = $err; OutAt = [long]0; ErrAt = [long]0; OutLeft = ''; ErrLeft = ''; Done = $false }
    }

    $results = [ordered]@{}
    $failedProcesses = 0

    # The whole lines a log has gained since it was last read, from where it was read to; what follows the last line is kept for the next read.
    function Read-Lines($run, [string] $which) {
        $file = $run.$which
        if (-not (Test-Path $file)) { return @() }
        $stream = [System.IO.File]::Open($file, 'Open', 'Read', 'ReadWrite')
        try {
            $null = $stream.Seek($run."$($which)At", 'Begin')
            $reader = [System.IO.StreamReader]::new($stream)
            $text = $run."$($which)Left" + $reader.ReadToEnd()
            $run."$($which)At" = $stream.Position
        }
        finally { $stream.Dispose() }
        $end = $text.LastIndexOf("`n")
        if ($end -lt 0) { $run."$($which)Left" = $text; return @() }
        $run."$($which)Left" = $text.Substring($end + 1)
        return $text.Substring(0, $end).Split("`n") | ForEach-Object { $_.TrimEnd("`r") }
    }

    # Prints what the processes have said since last asked: each check's result the first time it comes, and every failure.
    function Show-Progress {
        foreach ($run in $runs) {
            if ($run.Done) { continue }
            $ended = $run.Process.HasExited
            foreach ($line in Read-Lines $run 'Out') {
                if ($line -match '^(pass|FAIL)  (.+)$') {
                    $name = $Matches[2]
                    if (-not $results.Contains($name) -or ($Matches[1] -eq 'FAIL' -and $results[$name] -ne 'FAIL')) {
                        $results[$name] = $Matches[1]
                        Write-Output $line
                    }
                }
                elseif ($line -notmatch '^\d+ passed, \d+ failed\.$') { Write-Output $line }
            }
            foreach ($line in Read-Lines $run 'Err') { [Console]::Error.WriteLine($line) }
            if ($ended) {
                if ($run.OutLeft) { Write-Output $run.OutLeft }
                if ($run.ErrLeft) { [Console]::Error.WriteLine($run.ErrLeft) }
                $run.Done = $true
                # A process that ended badly before it said how many of its checks passed failed outside them, as one ended
                # for a check played past its time (Tests/Engine/CheckTime.cs) is, the checks after it unrun.
                if ($run.Process.ExitCode -ne 0 -and -not (Select-String -Path $run.Out -Pattern '^\d+ passed, \d+ failed\.$' -Quiet)) {
                    [Console]::Error.WriteLine("Check process $([array]::IndexOf($runs, $run)) ended before it reported all its checks.")
                    $script:failedProcesses++
                }
            }
        }
    }

    while ($runs.Count -lt $parts -or @($runs | Where-Object { -not $_.Done }).Count -gt 0) {
        while ($runs.Count -lt $parts -and @($runs | Where-Object { -not $_.Done }).Count -lt $atOnce) { Start-Part }
        Show-Progress
        foreach ($run in @($runs | Where-Object { -not $_.Done })) {
            $run.Process.Refresh()
            if (-not $run.Process.HasExited -and $run.Process.WorkingSet64 -gt $MemoryLimit) {
                $held = [int]($run.Process.WorkingSet64 / 1MB)
                Stop-Process -Id $run.Process.Id -Force
                $run.Process.WaitForExit()
                $reported = @(Select-String -Path $run.Out -Pattern '^(pass|FAIL)  (.+)$')
                $last = if ($reported.Count -gt 0) { " after $($reported[-1].Matches[0].Groups[2].Value)" } else { ' before its first check ended' }
                [Console]::Error.WriteLine("Check process $([array]::IndexOf($runs, $run)) held $held MB, past the $($MemoryLimit / 1MB) MB a check process may hold, and is ended$last.")
            }
        }
        if ($began.Elapsed -gt $Limit) {
            foreach ($run in @($runs | Where-Object { -not $_.Done })) {
                Stop-Process -Id $run.Process.Id -Force
                $run.Process.WaitForExit()
            }
            Show-Progress
            Assert-WithinLimit "with $($results.Count) checks reported; its processes are stopped"
        }
        if (@($runs | Where-Object { -not $_.Done }).Count -gt 0) { Start-Sleep -Milliseconds 500 }
    }

    $failedNames = @($results.Keys | Where-Object { $results[$_] -eq 'FAIL' })
    foreach ($name in $failedNames) { Write-Output "FAIL  $name" }
    $failed = $failedNames.Count
    Write-Output "$($results.Count - $failed) passed, $failed failed."
    if ($results.Count -eq 0) { [Console]::Error.WriteLine('No check ran.'); exit 1 }
    if ($failed -gt 0 -or $failedProcesses -gt 0) { exit 1 }
    exit 0
}
catch {
    [Console]::Error.WriteLine("$($_.Exception.ToString())`n$($_.ScriptStackTrace)")
    exit 1
}
