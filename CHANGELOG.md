# Changelog

All notable changes to this project are recorded here.
The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow
[Semantic Versioning](https://semver.org/).

## [Unreleased]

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
