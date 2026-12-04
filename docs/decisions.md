# File Mover – Decision Record

Each entry notes what was decided and why, so that the reasoning survives later changes.
New decisions are added at the bottom. A decision is never edited away: if it changes, a new
entry *supersedes* it.

**Status values:** *Accepted* means agreed. *Proposed* means it is awaiting review.

---

## D1 – C# on .NET 10 (LTS)
- **Status:** Accepted (2026-12-03)
- **Context:** a personal Windows desktop tool. The developer preferred C#.
- **Decision:** C# on .NET 10. .NET 10 is a long-term support (LTS) release, supported until November 2028.
- **Alternatives:**
  - Python with a GUI toolkit: weaker native Windows integration, and harder to ship as a single `.exe`.
  - Electron: heavy for a small utility.
- **Consequences:** the .NET 10 SDK is needed to build the app, but not to run the published `.exe` (D13).

## D2 – WPF for the user interface
- **Status:** Accepted (2026-12-03)
- **Decision:** use WPF.
- **Alternatives:**
  - WinForms: simpler, but dated and with weaker data binding.
  - WinUI 3: modern, but heavier tooling and packaging, which is overkill here.
- **Consequences:** VS Code has no WPF designer, so the window layout is written as XAML text. That is acceptable for a small window.

## D3 – MVVM with CommunityToolkit.Mvvm
- **Status:** Accepted (2026-12-03)
- **Decision:** windows bind to ViewModels, and the ViewModels hold the screen logic.
  - The `CommunityToolkit.Mvvm` NuGet package supplies the repetitive parts (property-change notifications and commands).
- **Consequences:**
  - The screen logic can be tested without opening a window.
  - The package is a reference inside the project only; nothing is installed globally.

## D4 – Separate Core, App and test projects
- **Status:** Accepted (2026-12-03)
- **Decision:**
  - `src/FileMover.Core` holds all file logic and has no UI.
  - `src/FileMover.App` is the WPF app.
  - `tests/FileMover.Core.Tests` holds the tests.
- **Why:** the part that touches real files must be testable automatically and in isolation.
- **Consequences:** Core must not reference WPF. Progress and results reach the UI through `IProgress<T>` and returned result objects.

## D5 – Tests use xUnit and real temporary folders
- **Status:** Accepted (2026-12-04)
- **Decision:** use xUnit. File tests build a real folder tree in a temporary folder, run Core against it, check the result on disk, and then delete the temporary folder.
- **Alternatives:** a fake in-memory file system (`System.IO.Abstractions`). It was rejected because it can't reproduce the behaviours that matter most here:
  - hidden and system attributes
  - junctions
  - locked files
  - case-insensitive paths
- **Consequences:**
  - Tests are slightly slower, but they are realistic.
  - Some tests are Windows-only (junctions, file locks). That is acceptable for a Windows-only app.
  - The Recycle Bin is the one exception and sits behind an interface (D7).

## D6 – Plan first, then execute
- **Status:** Accepted (2026-12-04)
- **Decision:** Core works in two separate steps:
  1. `Scan` + `Plan` produce a read-only *plan*: every item with its source, destination and outcome. **This step never touches the disk.**
  2. `Execute(plan)` carries the plan out, re-checking each destination at the moment of the move (FR-MOVE-2).
- **Why:**
  - The preview is the plan itself, so what you see is exactly what will happen.
  - Planning rules (filters, clashes, subtitles) can be tested without moving anything.
  - Undo and cleanup can work from the same records.

## D7 – Recycle Bin behind an interface
- **Status:** Accepted (2026-12-04)
- **Decision:**
  - Cleanup calls an `IRecycleBin` interface.
  - The real implementation uses .NET's built-in `Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(…, RecycleOption.SendToRecycleBin)`.
  - Tests use a fake implementation.
- **Why:** tests must never fill the real Recycle Bin. Using the built-in API also avoids calling the Windows shell directly (P/Invoke).
- **Consequences:** Core targets `net10.0-windows`. That is acceptable because the app is Windows-only.

## D8 – Settings, run records and logs as JSON and text in %AppData%
- **Status:** Accepted (2026-12-04)
- **Decision:**
  - `%AppData%\FileMover\settings.json` holds the settings.
  - `runs\<timestamp>.jsonl` holds the run records used for undo. These are "JSON Lines" files: one JSON object per line, added and saved after every move, so a record survives a crash mid-run. Each record starts with a schema version, so the format can change later (for example for FileBot renames, D18). *(Refined in M2.)*
  - `logs\<timestamp>.log` holds readable logs.
  - JSON is handled with `System.Text.Json`.
- **Alternatives:**
  - The registry: harder to inspect and back up.
  - A file next to the `.exe`: may not be writable.
- **Consequences:**
  - No extra dependencies are needed.
  - In tests, the location is passed in so that tests use a temporary folder.

## D9 – Duplicate detection by size, then content
- **Status:** Accepted (2026-12-04)
- **Decision:** a clash counts as a duplicate only if the two files are the same size *and* a byte-by-byte comparison is identical. The comparison stops at the first difference.
- **Alternatives:** hashing both files. It was rejected because hashing always reads both files in full, while a direct comparison can stop early.
- **Consequences:** comparing two large identical files is slow. It only happens on a name clash where the sizes match, which is rare.

## D10 – Build quality settings
- **Status:** Accepted (2026-12-04)
- **Decision:** a shared `Directory.Build.props` turns on:
  - nullable reference types (the compiler's null-safety checks)
  - implicit usings
  - warnings as errors
  - the latest analysers
- `.editorconfig` defines the code style, and `dotnet format` checks it.

## D11 – Git workflow and versioning
- **Status:** Accepted (2026-12-04)
- **Decision:**
  - `main` must always build and pass its tests.
  - Each feature or milestone task gets its own branch, merged when finished.
  - Versions follow Semantic Versioning, starting at 0.1.0.
  - Changes are recorded in `CHANGELOG.md` in the "Keep a Changelog" format.
  - Each release gets a git tag.

## D12 – GitHub and CI
- **Status:** Accepted (2026-12-04)
- **Decision:** when the repo is pushed to GitHub (planned for M4, but possible earlier), a GitHub Actions workflow will build and test on `windows-latest` for every push and pull request.

## D13 – Publish as a self-contained single file
- **Status:** Accepted (2026-12-04)
- **Decision:** `dotnet publish -r win-x64 --self-contained -p:PublishSingleFile=true`.
- **Consequences:**
  - The `.exe` is larger (roughly 70–150 MB), but it runs on any Windows x64 PC without .NET installed.
  - There is no installer in v1.

---

## Added while writing the requirements (accepted 2026-12-04)

## D14 – Exclusion words match whole words, and folder names count too
- **Status:** Accepted (2026-12-04)
- **Decision:** see FR-FILT-2. An exclusion word must match a whole word in the file name, so `sample` doesn't exclude `Samples of Life.mkv`. A folder named `Sample` or `Samples` also excludes everything inside it.
- **Why:**
  - A plain "contains" match would exclude real films.
  - Sample clips often sit in their own `Sample` folder.

## D15 – Cleanup ignores excluded videos
- **Status:** Accepted (2026-12-04)
- **Decision:** see FR-CLEAN-2. When deciding whether a folder can be cleaned up, only *eligible* videos count as "remaining". Excluded samples and files under the minimum size don't stop a folder being offered.
- **Why:** otherwise, every release folder that contains a sample clip could never be cleaned up, which defeats the purpose of the feature. Sending folders to the Recycle Bin and the confirmation preview keep this safe.

## D16 – Undo still works after cleanup
- **Status:** Accepted (2026-12-04)
- **Decision:** see FR-UNDO-2. Undo recreates missing original folders and moves the videos and subtitles back.
  - Any other files from cleaned-up folders stay in the Recycle Bin. You restore them by hand if needed.
- **Why:** this keeps undo useful without the complexity of restoring things from the Recycle Bin automatically.

## D17 – Subtitle renaming and multi-video matching
- **Status:** Accepted (2026-12-04)
- **Decision:** see FR-SUB-3 and FR-SUB-4. Subtitles are renamed to match their video. In folders with several videos, subtitles are matched to videos by name prefix, and anything ambiguous goes to the prompt.
- **Why:** players load subtitles automatically only when the names match. Generic names like `English.srt` would also clash once everything sits in the root folder.

---

## Added during M3

## D19 – Large folders in cleanup need a separate confirmation
- **Status:** Accepted (2026-12-04)
- **Context:** Windows deletes a folder permanently, instead of recycling it, when the folder is too big for the Recycle Bin. With the dialogs File Mover uses, it may not ask first. That would break NFR-1.
- **Decision:** see FR-CLEAN-4.
  - A folder over **1 GB** is shown separately in the cleanup preview, and starts unticked.
  - If it is ticked, a second prompt explains that Windows may delete it permanently, without asking, and that neither the Recycle Bin nor Undo could bring it back.
  - The default answer is **Leave it** (or **Leave them** for several folders). Only **Yes, delete it** (or **them**) lets File Mover try to recycle it, accepting that Windows may delete it permanently.
  - Core enforces this as well: `CleanupExecutor` skips large folders unless it is told that the user confirmed (`largeFoldersConfirmed`).
- **Why:**
  - Leftover folders are normally small, so this rarely comes up.
  - When it does, the user decides with the risk spelled out.
  - The app never deletes large folders silently.

## D20 – Runs that move nothing are not kept for undo
- **Status:** Accepted (2026-12-04)
- **Decision:** see FR-UNDO-3. The run record is still created before the first move, so a failure to write it stops the run before any file is touched. If nothing moved, the record is deleted at the end; the log is kept. `RunHistory` also passes over any record that has no moves, such as one left by a crash before the first move.
- **Why:** a run where everything was skipped shouldn't take away the ability to undo the previous real run.

## D21 – Files open in another program are left alone
- **Status:** Accepted (2026-12-04)
- **Context:** moving a file within the same drive is a rename. Windows allows it even while another program has the file open, if that program allows it. Most video players do, and so do some download tools, so a half-downloaded file could be moved.
- **Decision:** see FR-MOVE-3. Just before moving each file, `MoveExecutor` tries to open it with no sharing. If that fails because another program has it open, the item is skipped, with the reason given. If it fails for any other reason, the move goes ahead and reports its own error.
- **Why:**
  - It's safer to leave a file that's in use than to move it from under the program using it.
  - The check is quick: it opens and closes the file without reading it.
  - There is a tiny gap between the check and the move. A file locked in that moment still fails safely, as before (FR-MOVE-3, sub+idx rollback).

## D22 – Permanent cleanup where there's no Recycle Bin
- **Status:** Accepted (2026-12-04)
- **Context:** the developer always runs File Mover on a network location. Network drives have no Recycle Bin, so cleanup skipped every folder (FR-CLEAN-4).
- **Decision:** see FR-CLEAN-4.
  - Where there's no Recycle Bin, cleanup deletes permanently, but only with consent. Either:
    - the user answers a warning question each time (the default; **Cancel** is the default button), or
    - the user turns on the saved option **Clean up permanently where there's no Recycle Bin**.
  - The cleanup list and its button always say "permanently".
  - In Core, `CleanupExecutor` deletes permanently only when given `CleanupConsent(PermanentDeletion: true)`, and only where the Recycle Bin isn't available. Where a Recycle Bin exists, it always recycles.
  - `DeletePermanently` first walks the whole folder: if anything inside is a link (a junction or symbolic link), it deletes nothing. It also clears read-only attributes, so a delete doesn't stop half-way.
- **Why:**
  - The user asked for it, for their everyday setup.
  - The default stays the cautious one.
  - The safety checks that remain (the re-check before deleting, and never following links) keep permanent deletion limited to the leftover folders shown in the preview.

---

## Proposed: awaiting review

## D18 – v2: renaming through the FileBot command line
- **Status:** Proposed (2026-12-04). This is for v2 and doesn't change v1.
- **Context:** the developer wants files renamed automatically using FileBot, a separate commercial tool that has a command-line interface (CLI). FileBot 5.3.0 is installed on the development PC from the Microsoft Store.
- **Decision:**
  - File Mover runs `filebot -rename` as a separate process **after** the move. It never bundles FileBot or re-implements its matching.
  - The feature is optional. It is only enabled when FileBot is found, either on the PATH or at a path set in settings.
  - It keeps the plan-first approach (D6):
    1. A dry run (`--action test`) produces proposed renames.
    2. The renames are shown as a preview, where you can untick items.
    3. Only the ticked files are then renamed for real.
  - Existing files are never replaced. FileBot's `--conflict` option is never set to `replace` (NFR-1).
  - Renames are added to File Mover's own run record, so that "Undo last move" also undoes them. FileBot's own undo (`-revert`) isn't relied on.
  - Core reaches FileBot through an `IMediaRenamer` interface:
    - Tests use a fake implementation, plus FileBot output captured from real runs.
    - Tests that call the real FileBot only run when it is installed.
- **Why:**
  - FileBot does the hard part (looking up the online film and TV databases).
  - Wrapping its CLI keeps File Mover small.
  - The preview and undo keep the same safety guarantees as v1.
- **Consequences:**
  - NFR-6 ("no network calls") must be changed: File Mover itself still makes none, but FileBot looks things up online when this feature is used.
  - FileBot needs its own paid licence, and its output format may change between versions. The version is checked on startup, and parsing is covered by tests.
  - Subtitles that have already been renamed to match their video (D17) will be renamed consistently by FileBot along with it.
