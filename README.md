# File Mover

A Windows desktop app that consolidates video files. It finds videos in a folder's subfolders, moves them up into
that folder (bringing subtitles along), and can optionally send the leftover subfolders to the Recycle Bin.
It always shows a preview first, never overwrites files, and can undo the last run.

> **Status:** v1.0.0, in everyday use. Download `FileMover.exe` from the [latest release](https://github.com/Simon245/file-mover/releases/latest), or build it yourself (below). See the [roadmap](docs/roadmap.md) for v2 plans.

## Get the app

Build `FileMover.exe` yourself, from the repository root:

```powershell
.\tools\Publish.ps1
```

This creates `publish\FileMover.exe`, a single file of about 60 MB that runs on any Windows 10/11 x64 PC without
.NET installed. Copy it anywhere (for example `%LOCALAPPDATA%\Programs\File Mover\`) and pin it to Start or the
taskbar. Settings, logs and undo records are kept in `%AppData%\FileMover`.

Once the repo is on GitHub, each version tag also builds the `.exe` and attaches it to a GitHub release.
## Documentation

- [Requirements](docs/requirements.md): what the app does, with acceptance criteria
- [Decisions](docs/decisions.md): architecture choices and why they were made
- [Roadmap](docs/roadmap.md): milestones and the v2 backlog
- [Manual test checklist](docs/manual-test-checklist.md): checks for the window and the real Recycle Bin
- [Changelog](CHANGELOG.md)

## Project layout

```
FileMover.slnx
src/
  FileMover.Core/        File logic (scan, plan, move, undo, cleanup). No UI.
  FileMover.App/         WPF app (MVVM), builds FileMover.exe
tests/
  FileMover.Core.Tests/  xUnit tests, run against real temporary folders
  FileMover.App.Tests/   ViewModel tests (the window's logic, without showing windows)
docs/                    Requirements, decisions, roadmap, manual test checklist
tools/                   Publish.ps1 builds the .exe; New-TestFolder.ps1 makes fake videos to test with
.github/workflows/       CI: build and test on every push; publish a release on version tags
```

## Prerequisites

- Windows 10 (1809+) or Windows 11, x64
- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- Optional: VS Code with the C# Dev Kit extension

## Build, test, run

From the repository root:

```powershell
dotnet build                        # build everything (warnings are errors)
dotnet test                         # run the tests
dotnet format --verify-no-changes   # check code style
dotnet run --project src/FileMover.App
```

## Contributing workflow

- `main` must always build and pass its tests.
- Work happens on a branch for each feature or milestone, which is merged when finished.
- Record notable changes in `CHANGELOG.md` under **Unreleased**.

## Licence

MIT. See [LICENSE](LICENSE).
