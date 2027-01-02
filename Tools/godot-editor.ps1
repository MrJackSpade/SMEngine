# Gives the path of the Godot editor the projects are built for: the installed one whose own SDK package is of the version
# GodotProject.props names (GodotSdkVersion). That line is the one place the version is set. No environment variable is
# read, and no other editor is given in its place: where that one is not installed, this fails and says which it is.
# Usage: $godot = & Tools/godot-editor.ps1
# Editors are installed in tools/godot of the user's folder, each release's unpacked zip in a folder of its own. One is
# known by the package it holds and not by its folder's name. The zip is the release's for the system this runs on, Windows
# or Linux, and the editor in it is that system's.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$machine = switch ([Runtime.InteropServices.RuntimeInformation]::OSArchitecture) {
    'X64' { 'x86_64' }
    'Arm64' { 'arm64' }
    default { throw "Our editor is released for x86_64 and arm64, not $_." }
}
$program = if ($IsWindows) { "godot.windows.editor.$machine.mono.exe" }
    elseif ($IsLinux) { "godot.linuxbsd.editor.$machine.mono" }
    else { throw "The scripts run our editor on Windows and Linux, not on $([Runtime.InteropServices.RuntimeInformation]::OSDescription)." }

$props = Join-Path $PSScriptRoot '..\Godot\GodotProject.props'
$versions = @(([xml](Get-Content -Raw $props)).SelectNodes('/Project/PropertyGroup/GodotSdkVersion') | ForEach-Object { $_.InnerText.Trim() })
if ($versions.Count -ne 1 -or -not $versions[0]) { throw "$props names $($versions.Count) versions of Godot's SDK (GodotSdkVersion), not one." }
$version = $versions[0]

$installed = Join-Path ([Environment]::GetFolderPath('UserProfile')) 'tools\godot'
$editors = @(Get-ChildItem -Path (Join-Path $installed "*\*\GodotSharp\Tools\nupkgs\Godot.NET.Sdk.$version.nupkg") |
    ForEach-Object { Join-Path $_.Directory.Parent.Parent.Parent.FullName $program })
if ($editors.Count -ne 1) {
    throw "The projects are built for Godot $version ($props), of which $($editors.Count) editors are installed in $installed, not one. Its release is at https://github.com/MrJackSpade/godot/releases."
}
if (-not (Test-Path $editors[0])) { throw "The editor of Godot $version has no $($editors[0])." }
Write-Output $editors[0]
