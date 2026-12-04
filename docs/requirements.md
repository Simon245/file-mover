# File Mover – Requirements (v1)

| | |
|---|---|
| Status | Draft for review |
| Last updated | 2026-12-04 |
| Related | [decisions.md](decisions.md), [roadmap.md](roadmap.md) |

## 1. Purpose

File Mover is a personal Windows desktop app that consolidates video files. Given a folder, it
finds video files in any of its subfolders, moves them up into that folder, optionally brings
their subtitles along, and then optionally cleans up the leftover subfolders.

It replaces an older batch script, but fixes that script's problems: it could silently overwrite
files, it had a fragile "already in the top folder" check, and it gave no preview and no undo.

## 2. Terms

| Term | Meaning |
|---|---|
| **Root folder** | The folder the user picks. Videos are moved *into* it. |
| **Subfolder** | Any folder below the root, at any depth. |
| **Eligible video** | A file in a subfolder that matches the video types and is not excluded (see FR-FILT). |
| **Video's folder** | The folder that directly contains an eligible video. |
| **Subtitle candidates** | Subtitle files in a video's folder, plus those in any of its subfolders that contain no videos (for example `Subs/`). |
| **Plan** | The full list of proposed moves, with each one's outcome, worked out *before* anything is touched. |
| **Run** | One execution of a plan. |

Requirement IDs (for example `FR-SCAN-1`) are referenced by tests and the roadmap.
Each "**AC:**" line is an acceptance criterion: a statement that must be true for the requirement to count as done.

## 3. Functional requirements

### 3.1 Choosing the root folder (FR-ROOT)

- **FR-ROOT-1** The user picks the root folder with a folder picker. The last folder used is remembered (FR-SET).
- **FR-ROOT-2** The app refuses unsafe roots and shows the reason. Unsafe roots are:
  - the root of any drive (for example `C:\`)
  - the Windows folder
  - `Program Files`, `Program Files (x86)` and `ProgramData`
  - any folder inside the Windows, Program Files or ProgramData folders
  - **AC:** picking `D:\` shows an error, and Scan stays disabled.
- **FR-ROOT-3** If the root no longer exists or can't be read, the app says so instead of crashing.

### 3.2 Scanning (FR-SCAN)

- **FR-SCAN-1** The scan searches every subfolder of the root, at any depth.
- **FR-SCAN-2** Files directly in the root are never moved.
  - **AC:** comparing paths is not affected by upper/lower case or a trailing slash.
- **FR-SCAN-3** Hidden or system folders and files are skipped.
- **FR-SCAN-4** Folder links (junctions and symbolic links) are not followed, and each one skipped is listed as a warning. Cloud placeholder files (for example OneDrive files that aren't downloaded) are not links and are scanned normally.
  - **AC:** a junction that points back to the root doesn't cause a loop, and nothing beyond it is listed.
- **FR-SCAN-5** Folders that can't be read are skipped and listed as warnings. The rest of the scan carries on.
- **FR-SCAN-6** The scan runs in the background, shows progress and can be cancelled.

### 3.3 Filtering (FR-FILT)

- **FR-FILT-1** Video types are editable. The defaults are `mkv, mp4, avi, m4v, mov, wmv, webm`. Matching ignores case.
- **FR-FILT-2** An editable list of exclusion words; the default is `sample`. A video is excluded if either:
  - its file name (without the extension) contains an exclusion word *as a whole word*, or
  - any folder between the root and the video has a name that is exactly an exclusion word, or that word with an `s` on the end.
  - Word separators are spaces, `.`, `_`, `-`, `(`, `)`, `[` and `]`. Matching ignores case.
  - **AC:** `movie-sample.mkv` and `Sample\movie.mkv` are excluded. `Samples of Life.mkv` is **not** excluded.
- **FR-FILT-3** An optional minimum file size, in MB. It is off by default. Smaller videos are excluded.
- **FR-FILT-4** Excluded videos appear in the preview as "Excluded", with the reason, so you can see why they're not moving.

### 3.4 Subtitles (FR-SUB)

- **FR-SUB-1** Subtitle handling is included and can be switched off. The subtitle types are `srt, ass, ssa, vtt` and `sub`+`idx` pairs. A `sub`+`idx` pair counts as one subtitle and always moves as a pair.
- **FR-SUB-2** When a video's folder contains **one** eligible video:
  - exactly **one** subtitle candidate → it is included automatically.
  - **more than one** candidate → the user is asked to choose (FR-SUB-5).
  - **none** → nothing happens.
- **FR-SUB-3** When a video's folder contains **several** eligible videos (for example a season pack):
  - First, subtitles are matched to videos by name. A subtitle matches a video if its name starts with the video's name, for example `Episode 01.en.srt` matches `Episode 01.mkv`.
  - A video with exactly one matching subtitle gets it automatically.
  - Anything ambiguous or unmatched goes to the prompt (FR-SUB-5).
- **FR-SUB-4** Moved subtitles are renamed so that video players load them automatically:
  - one subtitle for the video → `<video name>.<ext>`, for example `Movie.srt`.
  - several chosen for the video → `<video name>.<original name>.<ext>`, for example `Movie.English.srt`.
  - if the original name already starts with the video's name, it is kept unchanged, for example `Movie.en.srt`.
  - if the video itself is renamed because of a clash, its subtitles follow the new name, for example `Movie (1).srt` or `Movie (1).en.srt`.
- **FR-SUB-5** The subtitle prompt appears during the preview, before anything moves.
  - It lists each video that has an undecided choice, together with its candidate subtitles, which can be ticked or unticked.
  - The default is none ticked.
  - Subtitles that aren't chosen stay where they are.
- **FR-SUB-6** A subtitle only moves if its video moves. If the video is skipped or fails, the subtitle stays too.
- **FR-SUB-7** Subtitles in the root, and subtitles that belong to excluded videos, are ignored.

### 3.5 Planning and preview (FR-PLAN)

- **FR-PLAN-1** Before anything is moved, the app builds a plan and shows it in full. For each item, the preview shows:
  - the source
  - the destination name
  - the outcome, which is one of: *Move*, *Move (renamed)*, *Skip – duplicate*, *Skip – name clash*, *Skip – video not moved* (a subtitle whose video stays, FR-SUB-6), *Skip – unticked* (FR-PLAN-5), or *Excluded*
- **FR-PLAN-2** **Duplicates:** if a file with the same name already exists in the root *and* the two have the same size and identical content, the item is skipped as a duplicate. The same applies when an identical file with the same name is already being moved by an earlier item in the plan.
- **FR-PLAN-3** **Name clashes:** a clash with a different file is handled by the clash setting:
  - **Rename** (the default) → use the lowest free `name (n).ext`.
  - **Skip** → don't move the file.
  - **AC:** existing files are never overwritten, under any setting.
- **FR-PLAN-4** Clashes *within the plan* are handled too. For example, if two subfolders both contain `movie.mkv`, they get `movie.mkv` and `movie (1).mkv`.
- **FR-PLAN-5** The user can untick individual items in the preview to leave them where they are.
  - Only videos have a tick box. A subtitle follows its video, so unticking a video leaves its subtitles too (*Skip – video not moved*).
  - The plan is rebuilt after each change, so an unticked video no longer holds a name and others aren't renamed because of it.
  - Ticks are kept when the folder is scanned again, and cleared when a different folder is chosen.
- **FR-PLAN-6** The preview shows totals: number of files to move, total size, and how many are skipped or excluded.

### 3.6 Moving (FR-MOVE)

- **FR-MOVE-1** Moving only starts after the user presses **Move** on a preview.
- **FR-MOVE-2** Each file is moved without overwriting. If, by the time of the move, the destination has appeared since the plan was made, the clash rule is applied again at that point.
  - If this renames a video, its subtitles follow the new name.
  - A `sub`+`idx` pair moves as a unit: if the second file fails, the first is moved back.
- **FR-MOVE-3** Locked, in-use or permission-denied files are skipped with the reason recorded, and the run carries on.
  - **Open files (D21):** just before each file is moved, it is checked. If another program has it open in any way, it is skipped ("open in another program") and left where it is, even if Windows would allow the move. This covers a video that is playing and a download that is still being written. For a `sub`+`idx` pair, neither file moves if either is open.
- **FR-MOVE-4** Progress shows the count, the total and the current file. The window stays responsive throughout.
- **FR-MOVE-5** **Cancel** stops the run after the current file.
  - **AC:** every file ends up either fully moved or untouched. A half-moved file is never left behind.
- **FR-MOVE-6** At the end of a run, a summary shows the counts for each outcome and lists every skipped or failed item with its reason.

### 3.7 Run record and undo (FR-UNDO)

- **FR-UNDO-1** Each run saves a record of every completed move (source and destination) in `%AppData%\FileMover\runs\`.
  - Each move is written to the record as soon as it happens, so the record survives the app closing or crashing mid-run.
  - The 50 most recent records are kept.
- **FR-UNDO-2** **Undo last move** reverses the most recent run: each file is moved back to its original path.
  - Missing original folders are recreated, which means undo still works after cleanup.
  - Files that changed or disappeared since the run, and original paths that are now occupied, are skipped and reported. A file counts as "changed" if its size or last-modified time differs from when it was moved.
  - Undo can't be cancelled. It is quick, and a half-undone run would be confusing.
- **FR-UNDO-3** Undo is offered only for the most recent run, and only once. The undo itself is recorded in the log.
  - A run that moved nothing is logged but not recorded, so **Undo** still offers the previous run that did move something. The Undo button shows that run's date and time.

### 3.8 Cleanup (FR-CLEAN)

- **FR-CLEAN-1** Cleanup is a separate, optional step. It is available after a run, or after a scan of the root.
- **FR-CLEAN-2** A subfolder is offered for cleanup only if nothing below it contains an eligible video. The offered folders are the highest such folders below the root.
  - Excluded videos (samples, files under the minimum size) don't count as eligible, so they don't stop a folder being offered.
  - **AC:** a folder that still holds a video that was skipped, failed or unticked is **not** offered.
  - Because everything inside an offered folder is recycled, cleanup also looks inside hidden and system folders. A hidden video that would otherwise be eligible blocks its folder.
  - A folder containing something that can't be checked (a folder that can't be read, or a link) is not offered. Neither is any folder above it.
  - Hidden or system folders are never offered themselves.
- **FR-CLEAN-3** The cleanup preview lists each folder with its file count and size, including hidden files. Folders can be unticked. Nothing is deleted until the user confirms.
  - Just before recycling, each folder is checked again. If a video has appeared in it since the preview, it is skipped.
- **FR-CLEAN-4** Folders are sent to the **Recycle Bin**. They are only deleted permanently with the user's agreement (below).
  - The Recycle Bin is only trusted on local fixed drives. Network drives and removable drives (USB sticks, SD cards) usually have no Recycle Bin.
  - **No Recycle Bin (D22):** on such drives, cleanup deletes folders permanently, but only if the user agrees.
    - By default, clicking **Clean up folders…** there first asks whether to continue. The question explains that folders will be deleted permanently, can't be restored, and can't be undone. **Cancel** is the default.
    - The option **Clean up permanently where there's no Recycle Bin** (off by default) skips that question.
    - Either way, the folder list says that folders will be deleted permanently, and the button reads "Delete N folders permanently".
    - All folders are listed together and start ticked. The separate large-folder step (below) doesn't apply, since everything here is deleted permanently anyway.
    - The usual safety checks still apply: each folder is checked again just before deleting, and nothing is deleted if anything inside is a link.
  - **Large folders (D19):** a folder over 1 GB may be too big for the Recycle Bin, and Windows may then delete it permanently without asking. Such folders are listed separately and start unticked. If the user ticks one, a second prompt explains:
    - Windows may delete it permanently, without asking.
    - A permanently deleted folder can't be restored from the Recycle Bin, and Undo can't bring it back.

    The prompt offers **Leave it** (the default: large folders are skipped and the rest are recycled), **Yes, delete it**, or **Cancel cleanup**. With several large folders, the wording and buttons are plural ("Leave them", "Yes, delete them"). If the user doesn't confirm, large folders are never touched.
- **FR-CLEAN-5** The root folder itself is never deleted.

### 3.9 Settings and logs (FR-SET)

- **FR-SET-1** These settings are remembered between sessions:
  - last root folder
  - video types
  - exclusion words
  - minimum size
  - subtitles on/off
  - clash rule
  - clean up permanently where there's no Recycle Bin (D22)
- **FR-SET-2** Settings are stored in `%AppData%\FileMover\settings.json`. If the file is missing or corrupt, the defaults are used and a warning is shown.
- **FR-SET-3** **Restore defaults** resets every setting except the last folder.
- **FR-SET-4** Each run (and each undo and cleanup) writes a readable log to `%AppData%\FileMover\logs\`. Only the 50 most recent logs are kept.

## 4. Non-functional requirements (NFR)

- **NFR-1 Safety:** the app never overwrites a file and never permanently deletes one. The only exceptions are in cleanup, and both need the user's agreement (FR-CLEAN-4):
  - a large folder that the user has separately agreed Windows may delete permanently (D19)
  - folders on a drive with no Recycle Bin, where the user has agreed to permanent deletion (D22)
- **NFR-2 Platform:** Windows 10 (1809 or later) or Windows 11, x64.
- **NFR-3 Long paths:** paths longer than 260 characters work.
- **NFR-4 Responsiveness:** the window never freezes. Scanning, planning, moving and cleanup all run in the background.
- **NFR-5 Performance:** scanning and planning 10,000 files on a local SSD takes under 10 seconds, not counting duplicate content checks.
- **NFR-6 Privacy:** the app makes no network calls and collects no usage data.
- **NFR-7 Distribution:** the app is a single self-contained `.exe` that runs without .NET installed.
- **NFR-8 Quality:** every functional requirement in the Core library has automated tests. A manual checklist covers the window.

## 5. Out of scope for v1

These are deferred; candidates are listed in the [roadmap backlog](roadmap.md#v2-backlog).

- dragging a folder onto the window, passing a folder when launching the app, and an Explorer right-click menu option
- watching a folder and moving files automatically
- an installer, code signing and auto-update
- languages other than English
