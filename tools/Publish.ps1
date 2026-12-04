<#
.SYNOPSIS
    Builds FileMover.exe as one self-contained file that runs without .NET installed (D13).

.DESCRIPTION
    Output: publish\FileMover.exe in the repository root (ignored by Git).
    Copy that one file wherever you like; it needs nothing else.

.EXAMPLE
    .\tools\Publish.ps1
#>
[CmdletBinding()]
param(
    # Where to put FileMover.exe.
    [string] $Output = (Join-Path $PSScriptRoot '..\publish')
)

$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot '..\src\FileMover.App\FileMover.App.csproj'

# - SelfContained + PublishSingleFile: one .exe, no .NET install needed.
# - IncludeNativeLibrariesForSelfExtract: WPF's native DLLs go inside the .exe instead of beside it.
# - EnableCompressionInSingleFile: roughly halves the size, for a slightly slower first start.
# - DebugType=embedded: error details include line numbers, without a separate .pdb file.
dotnet publish $project `
    --configuration Release `
    --runtime win-x64 `
    --self-contained true `
    --output $Output `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:DebugType=embedded

if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE."
}

$exe = Get-Item (Join-Path $Output 'FileMover.exe')
Write-Host ("Published {0} ({1:N0} MB)" -f $exe.FullName, ($exe.Length / 1MB))
