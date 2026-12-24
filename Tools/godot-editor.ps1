# Gives the path of the Godot editor the projects are built for: the installed one whose own SDK package is of the version
# GodotProject.props names (GodotSdkVersion). That line is the one place the version is set. No environment variable is
# read, and no other editor is given in its place: where that one is not installed, this fails and says which it is.
# Usage: $godot = & Tools/godot-editor.ps1
# Editors are installed in tools/godot of the user's folder, each release's unpacked zip in a folder of its own. One is
# known by the package it holds and not by its folder's name.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$props = Join-Path $PSScriptRoot '..\Godot\GodotProject.props'
$versions = @(([xml](Get-Content -Raw $props)).SelectNodes('/Project/PropertyGroup/GodotSdkVersion') | ForEach-Object { $_.InnerText.Trim() })
if ($versions.Count -ne 1 -or -not $versions[0]) { throw "$props names $($versions.Count) versions of Godot's SDK (GodotSdkVersion), not one." }
$version = $versions[0]

$installed = Join-Path ([Environment]::GetFolderPath('UserProfile')) 'tools\godot'
$editors = @(Get-ChildItem -Path (Join-Path $installed "*\*\GodotSharp\Tools\nupkgs\Godot.NET.Sdk.$version.nupkg") |
    ForEach-Object { Join-Path $_.Directory.Parent.Parent.Parent.FullName 'godot.windows.editor.x86_64.mono.exe' })
if ($editors.Count -ne 1) {
    throw "The projects are built for Godot $version ($props), of which $($editors.Count) editors are installed in $installed, not one. Its release is at https://github.com/MrJackSpade/godot/releases."
}
if (-not (Test-Path $editors[0])) { throw "The editor of Godot $version has no $($editors[0])." }
Write-Output $editors[0]
