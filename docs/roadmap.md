# File Mover – Roadmap

| | |
|---|---|
| Status | Draft for review |
| Last updated | 2026-12-04 |
| Related | [requirements.md](requirements.md), [decisions.md](decisions.md) |

Every milestone ends with `main` building cleanly, all tests passing and `CHANGELOG.md` updated.
Requirement IDs refer to [requirements.md](requirements.md).

## Overview

| Milestone | Version | Theme |
|---|---|---|
| [M0](#m0--foundations) | – | Repository and project skeleton |
| [M1](#m1--scan-and-plan) | 0.1.0 | Finding files and building the plan (no file changes) |
| [M2](#m2--move-undo-cleanup) | 0.2.0 | Carrying out the plan safely |
| [M3](#m3--the-window) | 0.3.0 | The WPF user interface |
| [M4](#m4--v10-release) | 1.0.0 | Release, GitHub and CI |
| [Backlog](#v2-backlog) | 2.x | Ideas for after v1 |

---

## M0 – Foundations

**Goal:** an empty but correctly set up solution.

- [x] `git init`, `.gitignore` (the standard .NET one) and `.gitattributes`
- [x] `FileMover.slnx` (the new solution file format that .NET 10 creates by default) with `src/FileMover.Core`, `src/FileMover.App` and `tests/FileMover.Core.Tests`
- [x] `Directory.Build.props` with the build quality settings (D10), and `.editorconfig`
- [x] Add `CommunityToolkit.Mvvm` to the App project and xUnit to the test project
- [x] `README.md` (what it is, how to build and test), `CHANGELOG.md`
- [x] Commit the docs

**Done when:**
- `dotnet build` succeeds with no warnings.
- `dotnet test` runs one placeholder test that passes.
- `dotnet format --verify-no-changes` reports no problems.
- The empty WPF window opens.

## M1 – Scan and plan

**Goal:** Core can describe exactly what *would* happen, without touching anything.

- [x] A test helper that builds a folder tree in a temporary folder
- [x] Checking the root folder: FR-ROOT-2, FR-ROOT-3
- [x] Scanning: FR-SCAN-1 to FR-SCAN-6 (hidden and system items, junctions, unreadable folders, cancel)
- [x] Filtering: FR-FILT-1 to FR-FILT-4 (types, whole-word exclusions, sample folders, minimum size)
- [x] Subtitle discovery and matching: FR-SUB-1 to FR-SUB-3, FR-SUB-7, with ambiguous cases flagged for the prompt
- [x] Subtitle renaming rules: FR-SUB-4
- [x] Plan building: FR-PLAN-1 to FR-PLAN-4, FR-PLAN-6 (duplicates, rename and skip, clashes within the plan)

*Completed 2026-12-04 as v0.1.0, with 140 tests.* FR-PLAN-5 (unticking items) is left for M3: the planner will take the unticked items as an input and rebuild the plan, so that numbering stays correct.

**Done when:** every listed requirement has passing tests, and a scan-and-plan test leaves the folder tree byte-for-byte unchanged.

## M2 – Move, undo, cleanup

**Goal:** Core can safely carry out, reverse and clean up after a plan.

- [x] Running the plan: FR-MOVE-1 to FR-MOVE-3, FR-MOVE-5, FR-MOVE-6 (re-check at move time, locked files, cancel)
- [x] Subtitles follow their video: FR-SUB-6
- [x] Run records and undo: FR-UNDO-1 to FR-UNDO-3, including undo after cleanup
- [x] Cleanup planning: FR-CLEAN-1, FR-CLEAN-2, FR-CLEAN-5
- [x] `IRecycleBin` with the real and fake versions: FR-CLEAN-4
- [x] Settings storage: FR-SET-1 to FR-SET-3
- [x] Run logs and keeping only the latest 50: FR-SET-4
- [x] Performance check against NFR-5 with 10,000 generated files (scan and plan take about 150 ms)

**Done when:**
- Tests show that no existing file is ever overwritten (NFR-1).
- Tests show that undo puts the tree back as it was.
- Tests show that cleanup only offers folders with no eligible videos left.

*Completed 2026-12-04 as v0.2.0, with 200 tests.* The real `WindowsRecycleBin` is never called by automated tests (D7). Sending a folder to the real Recycle Bin must be checked by hand in the M3 manual checklist.

## M3 – The window

**Goal:** the whole workflow can be used through the window.

- [x] Main window layout: folder box with Browse and Refresh, collapsible Options panel, automatic scanning
- [x] Preview list with outcome, reasons, item ticks, Show filter and totals: FR-PLAN-1, FR-PLAN-5, FR-PLAN-6
- [x] Subtitle choice dialog: FR-SUB-5
- [x] Progress bar, Cancel and end-of-run summary: FR-MOVE-4 to FR-MOVE-6
- [x] Cleanup preview and confirmation, including large folders: FR-CLEAN-3, FR-CLEAN-4, D19
- [x] Undo last move button showing the run's date: FR-UNDO-3, D20
- [x] Load and save settings, and Restore defaults
- [x] Error messages for unsafe or missing roots
- [x] ViewModel tests for the screen logic (button enable/disable rules and state changes)
- [x] Write `docs/manual-test-checklist.md`
- [x] Run the manual checklist by hand, including the real Recycle Bin

**Done when:** the full workflow (pick → scan → preview → choose subtitles → move → summary → cleanup → undo) works by hand on a generated test folder.

*Completed 2026-12-04 as v0.3.0, with 261 tests (211 Core, 50 App). The manual checklist passed, including the real Recycle Bin; a 1.1 GB folder also went to the Recycle Bin. USB drives are not tested yet.*

## M4 – v1.0 release

**Goal:** a usable `.exe` that replaces the batch script.

- [x] Run the manual checklist on a **copy** of real video folders
- [x] Fix any problems found, and add a test for each one
- [x] Publish the self-contained single-file `.exe` (D13), and write the steps in the README (`tools/Publish.ps1`, 62 MB)
- [x] Write the GitHub Actions workflow: build, style check and tests on every push; publish a release on version tags
- [x] Create the GitHub repo and push, and check the workflow runs green (D12)
- [ ] Optionally, create GitHub milestones and issues from this roadmap
- [x] Tag `v1.0.0` and update the CHANGELOG

**Done when:** v1.0.0 is tagged, CI is green on GitHub, and the app is in everyday use instead of the script.

*Completed 2026-12-04 as v1.0.0, with 277 tests (221 Core, 56 App). Public at https://github.com/Simon245/file-mover (MIT). The release job attaches `FileMover.exe` to each version tag.*

---

## v2 backlog

These are ideas only, not commitments. Each one should be reviewed against what you learn from using v1.

### Planned: automatic renaming with FileBot (see D18)
- [ ] Find FileBot (on the PATH or at a path set in settings) and check its version. The feature is hidden if FileBot isn't found.
- [ ] Settings for the database (TheMovieDB, TheTVDB, …), the naming format and the language
- [ ] Dry run (`--action test`), then read the results into proposed renames
- [ ] Preview of the renames, with ticks, then run only the ticked renames
- [ ] Add the renames to the run record, so that undo also reverses them
- [ ] Tests that read captured FileBot output, plus tests against the real FileBot that only run when it is installed
- [ ] Update NFR-6 (network use only through FileBot, and only when you choose to use it)

### Other ideas

- Drag a folder onto the window to choose it
- Pass the folder path when launching the app (`FileMover.exe "D:\Videos"`)
- An Explorer right-click menu option: "Consolidate videos here"
- A recent-folders list
- Dark theme
- Optionally restore cleaned-up folders from the Recycle Bin when undoing
- Watch a folder and consolidate it automatically
