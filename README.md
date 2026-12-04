# File Mover

A Windows desktop app that consolidates video files. It finds videos in a folder's subfolders, moves them up into
that folder (bringing subtitles along), and can optionally send the leftover subfolders to the Recycle Bin.
It always shows a preview first, never overwrites files, and can undo the last run.

> **Status:** in development. See the [roadmap](docs/roadmap.md).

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
tools/                   New-TestFolder.ps1: makes a folder of fake videos to try the app on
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
