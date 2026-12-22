# Changelog

All notable changes to SleepWhenDone are listed here.
The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project uses [Semantic Versioning](https://semver.org/).

## [Unreleased]

### Added
- GitHub Actions build, issue/PR templates, contributing and security guides.
- README: banner, badges, video guide, screenshot table and a note on the DRY RUN badge.

## [1.0.0] - 2026-12-22

### Added
- First release: a single portable `SleepWhenDone.exe` for Windows 10/11 (.NET Framework 4.8).
- Triggers: **Download finishes** (network speed below a threshold for a set time), **Steam finishes** (Steam's own download queue), **Program closes**, **Program goes idle** (CPU), **Folder stops growing**, **Timer**.
- Actions: shut down, restart, sleep, hibernate, sign out, lock, or just notify.
- 60-second full-screen countdown with Cancel / Esc before every power action.
- **Test (dry run)** button and `--dry-run` mode that only log the action.
- Live download/upload speed graph, tray icon with status colours, history log, Start with Windows.
- Command line: `--when`, `--below`, `--for`, `--then`, `--dry-run`.

[Unreleased]: https://github.com/PriyanshuGeTRekT/shutdown-pc-when-download-finishes/compare/v1.0.0...HEAD
[1.0.0]: https://github.com/PriyanshuGeTRekT/shutdown-pc-when-download-finishes/releases/tag/v1.0.0
