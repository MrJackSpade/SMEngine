# One Godot instance on the machine at a time: the checks, a movie, a recording or the mods' clips never start beside another
# Godot instance, whoever began it. One takes one to three gigabytes, and the machine is not theirs alone. The owner,
# 2026-12-31: "THE RUNNER NEVER ALLOWS MORE THAN one FUCKING INSTANCE, EVEN IF ITS NOT ITS FUCKING OWN". An instance is a
# process of Godot's editor, of anything whose product is Godot Engine, or of a product named beside it, as a game names its
# own exported build.
#
# A machine that is there to run them, and nothing else, is spared the rule: GODOT_ALLOW_PARALLEL=1 in its environment lets
# Godot run beside other instances, and the checks run in several processes (Get-GodotProcessCount). The owner, 2027-01-01,
# of the Linux build machine: it is to be "pegged for the sake of executing tests". Where it is not set the rule holds.
#
# Dot-source this file, and call Assert-NoGodotRuns as the script begins and again just before it starts Godot: with one
# running it throws, naming the ones running, and the script ends failing.

# Whether this machine lets Godot run beside other instances: GODOT_ALLOW_PARALLEL is 1, or not set. Any other value is a
# mistake, and is refused rather than read as either.
function Test-GodotRunsInParallel {
    $allowed = $env:GODOT_ALLOW_PARALLEL
    if ([string]::IsNullOrEmpty($allowed)) { return $false }
    if ($allowed -ceq '1') { return $true }
    throw "GODOT_ALLOW_PARALLEL is '$allowed': it is 1, where Godot may run beside other instances, or not set."
}

# Throws where another Godot instance runs, unless the machine lets them run side by side. $before says when it was looked
# for, and $Beside names products besides Godot Engine that count as instances.
function Assert-NoGodotRuns([string] $before, [string[]] $Beside = @()) {
    if (Test-GodotRunsInParallel) { return }
    $products = @('Godot Engine') + $Beside
    $running = @(Get-Process | Where-Object { $_.ProcessName -like 'godot*' -or $products -contains $_.Product })
    if ($running.Count -gt 0) {
        $named = ($running | ForEach-Object { "$($_.ProcessName) ($($_.Id))" }) -join ', '
        throw "Godot never runs beside another Godot instance, and $($running.Count) run$(if ($running.Count -eq 1) { 's' }) $before`: $named. Run this once none does."
    }
}

# How many Godot processes the checks run in: one, or where the machine lets them run side by side, half its processor's
# threads.
function Get-GodotProcessCount {
    if (Test-GodotRunsInParallel) { return [Math]::Max(1, [int][Math]::Floor([Environment]::ProcessorCount / 2)) }
    return 1
}
