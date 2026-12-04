<#
.SYNOPSIS
    Creates a folder of fake videos for trying File Mover by hand (docs/manual-test-checklist.md).

.DESCRIPTION
    The "videos" are small files with video extensions, not real videos. Nothing outside -Path is touched.
    -Path must not exist yet, so an existing folder can never be changed by mistake.

.EXAMPLE
    .\tools\New-TestFolder.ps1 -Path "$env:USERPROFILE\Desktop\FileMoverTest"

.EXAMPLE
    .\tools\New-TestFolder.ps1 -Path D:\FileMoverTest -IncludeLargeFolder
    Also adds a 1.1 GB folder to test the large-folder prompt. It uses 1.1 GB of disk space until deleted.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string] $Path,

    [switch] $IncludeLargeFolder
)

$ErrorActionPreference = 'Stop'

if (Test-Path -LiteralPath $Path) {
    throw "'$Path' already exists. Choose a new folder name."
}

function Add-File([string] $Relative, [int] $Size = 1024, [int] $Seed = 1) {
    $full = Join-Path $Path $Relative
    New-Item -ItemType Directory -Force -Path (Split-Path $full) | Out-Null
    $bytes = New-Object byte[] $Size
    for ($i = 0; $i -lt $Size; $i++) { $bytes[$i] = [byte](($Seed + $i * 7) % 256) }
    [IO.File]::WriteAllBytes($full, $bytes)
}

New-Item -ItemType Directory -Path $Path | Out-Null

# A simple film with one subtitle and some leftovers.
Add-File 'The Film (2024)\The Film (2024).mkv' 4096
Add-File 'The Film (2024)\The Film (2024).srt' 200
Add-File 'The Film (2024)\The Film (2024).nfo' 300
Add-File 'The Film (2024)\poster.jpg' 500
Add-File 'The Film (2024)\Sample\sample.mkv' 2048

# Several subtitles: File Mover asks which to take.
Add-File 'Another Film\Another Film.mp4' 4096 2
Add-File 'Another Film\Subs\English.srt' 200
Add-File 'Another Film\Subs\English.SDH.srt' 210
Add-File 'Another Film\Subs\French.srt' 220

# A TV season, nested two levels deep.
Add-File 'Show\Season 1\Show.S01E01.mkv' 3000 3
Add-File 'Show\Season 1\Show.S01E02.mkv' 3000 4
Add-File 'Show\Season 1\Show.S01E02.srt' 150

# A name clash with a different file already in the root, and an identical duplicate.
Add-File 'Clash.mkv' 1000 5
Add-File 'Clash Folder\Clash.mkv' 1000 6
Add-File 'Duplicate.mkv' 1000 7
Add-File 'Duplicate Folder\Duplicate.mkv' 1000 7

# Another video type. (All the fake videos are tiny, so any minimum size excludes them all.)
Add-File 'Tiny\tiny.avi' 100 8

# Hidden folder: skipped by the scan.
Add-File 'Hidden Stuff\hidden.mkv' 1000 9
(Get-Item -LiteralPath (Join-Path $Path 'Hidden Stuff')).Attributes += 'Hidden'

# A leftover folder with no videos: offered for cleanup straight away.
Add-File 'Old Download\readme.txt' 100

if ($IncludeLargeFolder) {
    $big = Join-Path $Path 'Large Leftover\disc.iso'
    New-Item -ItemType Directory -Force -Path (Split-Path $big) | Out-Null
    $stream = [IO.File]::Create($big)
    try { $stream.SetLength(1.1GB) } finally { $stream.Dispose() }
}

Write-Host "Created test folder: $Path"
