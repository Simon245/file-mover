# Manual test checklist

The automated tests cover Core and the ViewModels. This checklist covers what they can't: the real window, the real dialogs and the real Recycle Bin (D7, NFR-8).

Run it before each release, on a **test folder**, never on your only copy of real videos.

## Setup

1. Build and start the app: `dotnet run --project src/FileMover.App`.
2. Create a test folder (it must not exist yet):
   ```powershell
   .\tools\New-TestFolder.ps1 -Path "$env:USERPROFILE\Desktop\FileMoverTest"
   ```
   For the large-folder checks, add `-IncludeLargeFolder`. This adds a 1.1 GB folder, which uses 1.1 GB of disk space until it's deleted.

Record the date, version and result of each run at the bottom.

## 1. Folder and scanning

- [ ] **Browse…** opens a folder picker. Picking the test folder scans it straight away and fills the preview.
- [ ] Typing a folder path and pressing **Enter** scans it.
- [ ] Typing `C:\` shows a red message: it's the root of a drive. The preview is empty and **Clean up folders…** is disabled.
- [ ] Typing a folder that doesn't exist shows a red message.
- [ ] **Refresh** scans again.
- [ ] Close and reopen the app. The test folder is remembered and scanned.

## 2. Preview

- [ ] The summary line reads "8 to move (15.3 KB) · 1 skipped · 1 excluded".
- [ ] `The Film (2024).srt` sits under its video, indented, with no tick box.
- [ ] `Clash Folder\Clash.mkv` → `Clash (1).mkv`, *Move – renamed*.
- [ ] `Duplicate Folder\Duplicate.mkv` → *Skip – duplicate*, greyed out, no tick box.
- [ ] `Sample\sample.mkv` → *Excluded*. Hovering over the result shows the reason.
- [ ] Nothing from `Hidden Stuff` is listed.
- [ ] **Show** filters the list: All, To move, Skipped, Excluded.
- [ ] Unticking `Show.S01E02.mkv` changes it to *Skip – unticked*, and its subtitle to *Skip – video not moved*. The **Move** button's count drops. Ticking it again restores both.
- [ ] Making the window smaller and larger keeps the layout usable.

## 3. Options

- [ ] The collapsed Options line summarises the settings.
- [ ] Expanding Options shows all settings. Changing one (e.g. untick **Include subtitles**) rescans, and the summary line updates.
- [ ] Typing `abc` in **Minimum size** shows a red message. Nothing rescans until it's fixed.
- [ ] Setting **Name clash** to **Skip** shows `Clash.mkv` as *Skip – name taken*.
- [ ] **Restore defaults** resets the options and keeps the folder.
- [ ] Close and reopen the app: the options are remembered.

## 4. Subtitles

- [ ] The line under the preview says "⚠ 1 subtitle choice needed", and **Move** is disabled.
- [ ] **Choose…** opens the subtitle dialog for `Another Film.mp4`, listing the three subtitles.
- [ ] **Cancel** changes nothing; the choice is still needed.
- [ ] Ticking `English.srt` and clicking **Done** adds it under the video as `Another Film.srt`. **Move** is enabled.
- [ ] Reopening **Choose…** shows `English.srt` still ticked.
- [ ] **None** unticks everything on the page.

## 5. Move

- [ ] **Move** shows progress at the bottom (count, current file) with **Cancel**. The window stays responsive.
- [ ] The summary lists counts, and the skipped items with reasons. **Open log** opens the log in a text editor.
- [ ] Afterwards the preview is rescanned. Only the skipped, excluded and unticked items remain.
- [ ] In Explorer, the moved videos and subtitles are in the test folder, and nothing was overwritten (`Clash.mkv` is still the original).
- [ ] **Locked file:** lock a video in a subfolder by running this in a separate PowerShell window (change the path):
  ```powershell
  $lock = [IO.File]::Open("$env:USERPROFILE\Desktop\FileMoverTest\Show\Season 1\Show.S01E01.mkv", 'Open', 'Read', 'None')
  ```
  Then click **Move**. That file is skipped as "open in another program", and the rest still move. Afterwards, run `$lock.Close()` to release it.
- [ ] **Playing video:** play a video from a subfolder in your usual player, then click **Move**. It is skipped as "open in another program" and keeps playing.
- [ ] **Cancel:** with many files, Cancel stops after the current file, and the summary says what wasn't moved.
- [ ] Closing the window during a move asks you to wait.

## 6. Undo

- [ ] The **Undo last run** button shows the run's date and time.
- [ ] Clicking it asks for confirmation. **Cancel** changes nothing.
- [ ] **Undo** puts every file back in its original folder, shows a summary and rescans.
- [ ] Undo is then disabled until the next run.
- [ ] A run where everything is skipped doesn't take away Undo for the previous run.

## 7. Cleanup – including the real Recycle Bin

- [ ] After a move, **Clean up folders…** lists the leftover folders with their file counts and sizes. `Old Download` is listed.
- [ ] A folder that still has an unticked or skipped video isn't listed.
- [ ] Unticking a folder changes the button text, e.g. "Recycle 2 folders". **Cancel** changes nothing.
- [ ] **Recycle** sends the folders to the **real Recycle Bin**. Open the Recycle Bin: they're there and can be restored.
- [ ] With no leftovers, Cleanup says there's nothing to clean up.
- [ ] **Large folder** (`-IncludeLargeFolder`): `Large Leftover` is listed separately with a warning, and starts unticked.
  - [ ] Leaving it unticked recycles the others, with no extra question.
  - [ ] Ticking it asks a second question, saying that Windows may delete it permanently without asking, and that Undo can't bring it back.
  - [ ] **Leave it** recycles the others and keeps `Large Leftover`.
  - [ ] **Cancel cleanup** changes nothing.
  - [ ] **Yes, delete it** removes it. Check whether it went to the Recycle Bin or was deleted permanently.
- [ ] **Network drive (no Recycle Bin):** make a test folder on a network location and run a move there.
  - [ ] With the option **Clean up permanently where there's no Recycle Bin** off, **Clean up folders…** first asks whether to continue. **Cancel** changes nothing.
  - [ ] **Continue** shows the folder list with the red "deleted permanently" warning. **Delete N folders permanently** removes them, and they are not in the Recycle Bin.
  - [ ] With the option on, the list appears straight away, with the same warning.

## 8. Settings file

- [ ] Close the app, put `{ not json` into `%AppData%\FileMover\settings.json`, and start it. A warning says the settings couldn't be read, and the defaults are used.

## Results

| Date | Version | Tester | Result | Notes |
|------|---------|--------|--------|-------|
|   2026-12-04   |    0.3.0     |    Simon    |    Pass    |   Large Leftover sent to recycle bin. USB not tested.   |
