# Changelog

All notable changes to this project are recorded here.
The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow
[Semantic Versioning](https://semver.org/).

## [Unreleased]

## [1.0.0] - 2026-12-04

First release for everyday use. It replaces the old batch script.

### Added
- `tools/Publish.ps1` builds `FileMover.exe` as a single self-contained file (about 60 MB) that runs without .NET installed.
- GitHub Actions workflow: build, style check and tests on every push and pull request; on a version tag, it publishes the `.exe` to a GitHub release.
- Cleanup on drives with no Recycle Bin, such as network drives (D22). Folders are deleted permanently, with a warning question each time, or without the question if the new option **Clean up permanently where there's no Recycle Bin** is on. Nothing is deleted if a folder contains a link.
- MIT licence.

### Changed
- Files open in another program (a playing video, a download still being written) are now skipped and left where they are, even when Windows would allow the move (D21). Locked files are now reported as *Skipped* instead of *Failed*.

## [0.3.0] - 2026-12-04

### Added
- The window (M3). The whole workflow now works through the app:
  - **Folder:** Browse… or type a path. Picking a folder scans it straight away. Unsafe or missing folders show the reason in red. The last folder is remembered.
  - **Options:** a collapsible panel with a one-line summary. Each change is saved and rescans the folder. Invalid values show a message and are not used. Includes "Restore defaults".
  - **Preview:**
    - every video and subtitle, with its destination, size and result, and the reason on hover
    - a Show filter and totals
    - videos can be unticked to leave them where they are, and the plan is rebuilt so names stay correct
  - **Subtitle choice dialog** for videos with several subtitles. Move is disabled until every choice is made.
  - **Move** with progress and Cancel, then a summary listing problems with reasons and an "Open log" button.
  - **Undo last run**, showing the run's date, with a confirmation and a summary.
  - **Cleanup confirmation** with tickable folders, file counts and sizes, and a list of folders that can't be cleaned and why.
  - **Large folders (over 1 GB)** in cleanup are listed separately and start unticked. If you tick one, a second prompt warns that Windows may delete it permanently without asking, and that Undo can't bring it back (D19).
  - The window won't close in the middle of a move, cleanup or undo.
- ViewModel tests (50) on real temporary folders, plus a test that creates every window to catch XAML errors.
- `docs/manual-test-checklist.md` and `tools/New-TestFolder.ps1`, which creates a folder of fake videos for testing by hand.

### Changed
- A run that moves nothing no longer replaces the previous run for Undo (D20).

### Fixed
- Corrupted dashes in `docs/decisions.md`.

## [0.2.0] - 2026-12-04

### Added
- Move, undo and cleanup (M2). Core can now carry out a plan safely:
  - **Moving:**
    - existing files are never overwritten
    - if a name became taken after the preview, the clash rule is applied again, and subtitles follow a renamed video
    - locked, denied or vanished files are reported and the run carries on
    - Cancel stops after the current file
    - sub+idx pairs move together or not at all
  - **Run records:** each move is written as it happens, so a run can be undone even after a crash. The latest 50 records are kept.
  - **Undo last move:**
    - restores files and recreates folders, even after cleanup
    - skips files that changed or disappeared, and never overwrites
    - works once, and only for the most recent run
  - **Cleanup:**
    - offers the highest leftover folders that have no eligible videos, looking inside hidden folders too
    - holds back folders it can't fully check
    - checks each folder again just before recycling it
    - only ever uses the Recycle Bin, and only on local fixed drives
  - **Settings:** `settings.json`, saved safely, with repairs for unreadable or odd values, and "Restore defaults".
  - **Logs:** a readable log for every run, undo and cleanup. The latest 50 are kept.
- 60 new tests (200 in total), including a 10,000-file performance check: scanning and planning take about 150 ms.

### Changed
- The move plan now records the clash rule it was built with.

## [0.1.0] - 2026-12-04

### Added
- Scan and plan (M1). Core can now work out everything a run would do, without changing anything on disk:
  - **Root folder check:** refuses drive roots and system folders, and folders that are missing or can't be read.
  - **Folder scan:** searches every subfolder, skips hidden and system items, never follows junctions or
    symbolic links, warns about folders it can't read, and reports progress and can be cancelled.
  - **Filters:**
    - editable video types
    - whole-word exclusion words, which also exclude folders named after them (for example `Sample\`)
    - an optional minimum size
    - every excluded video is listed with its reason
  - **Subtitles:**
    - srt, ass, ssa and vtt files, plus sub+idx pairs
    - a single subtitle is taken automatically, including from a `Subs\` folder
    - season packs are matched to episodes by name
    - anything ambiguous is offered as a choice
  - **Move plan:**
    - duplicates are detected by comparing content
    - name clashes are renamed or skipped, including clashes between files in the same plan
    - subtitles are renamed to match their video
    - totals are calculated
- 140 automated tests that run against real temporary folders.

## [0.0.0] - 2026-12-04

### Added
- Project foundations (M0):
  - solution with the Core, App and test projects
  - shared build settings
  - code style rules
  - README
  - requirements, decisions and roadmap docs
