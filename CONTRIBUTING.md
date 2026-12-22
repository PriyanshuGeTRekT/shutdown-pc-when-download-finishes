# Contributing to SleepWhenDone

Thanks for helping out! Bug reports, ideas and pull requests are all welcome.

## Build it

You need Windows and the [.NET SDK](https://dotnet.microsoft.com/download) 8 or newer. The app itself targets .NET Framework 4.8, which ships with Windows 10 (1903+) and 11.

```bat
git clone https://github.com/PriyanshuGeTRekT/shutdown-pc-when-download-finishes.git
cd shutdown-pc-when-download-finishes
build.bat
```

The exe lands in `dist\SleepWhenDone.exe`. Every push and pull request is also built by GitHub Actions (`.github/workflows/build.yml`).

**Test safely:** run `dist\SleepWhenDone.exe --dry-run` while you work. The whole flow runs, but no shutdown/sleep/restart is ever executed; the action is only written to the history.

## Code style

- C# with `LangVersion latest`, WinForms, no extra NuGet runtime dependencies. Keep the exe small and portable.
- Match the existing style: 4-space indent, braces on new lines, short methods, comments only where the *why* isn't obvious.
- UI text: plain, friendly English. Every power action must keep going through the 60-second countdown.
- Nothing may phone home: no telemetry, no update checks, no network calls.
- Files are UTF-8 without BOM.

## Pull requests

1. Fork, create a branch, make your change.
2. Run `build.bat` and test with `--dry-run`.
3. Describe what you changed and how you tested it (Windows version, which trigger/action).

## Reporting bugs

Use the [bug report form](https://github.com/PriyanshuGeTRekT/shutdown-pc-when-download-finishes/issues/new?template=bug_report.yml). Helpful things to include: Windows version, SleepWhenDone version (Settings → bottom line), the trigger and action you picked, and the relevant lines from `%APPDATA%\SleepWhenDone\history.log` or `error.log`.

**Privacy reminder:** logs and screenshots can contain your Windows user name (for example in `C:\Users\<name>\...` paths) or your PC's name. Replace them with `USERNAME` / `PC-NAME` before you post.

## Security

Please don't open public issues for security problems. See [SECURITY.md](SECURITY.md).
