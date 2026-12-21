<p align="center"><img src="docs/icon.png" width="96" alt="SleepWhenDone icon"></p>

<h1 align="center">SleepWhenDone: shut down your PC when a download finishes</h1>

<p align="center"><b>Shut down your PC when a download finishes, or put it to sleep when a Steam update, render or any program is done. A tiny free Windows tool with a 60-second countdown you can always cancel.</b></p>

Want to turn off your computer when a download finishes but don't want to sit and watch it? SleepWhenDone waits for the job for you. It can shut down the PC after a Steam download, sleep the PC once an Epic, EA or browser download goes quiet, or shut down when a program closes (HandBrake, ffmpeg, an installer). It also works as a plain shutdown timer.

<p align="center"><img src="docs/main.png" alt="SleepWhenDone main window: a real 200 MB download, then the speed drops and the quiet timer runs" width="860"></p>

## What it does

| | |
|---|---|
| **Download finishes** | Watches your network adapter's real download speed. When it stays below a threshold (default 100 KB/s) for a set time (default 3 min), the job counts as done. It works with any launcher or browser: Epic, EA app, Battle.net, Xbox app, Ubisoft Connect, Chrome, qBittorrent… |
| **Steam download done** | Reads Steam's own install manifests (`steamapps\appmanifest_*.acf`, all libraries). Fires when nothing is downloading any more. |
| **Program closes** | Fires when every process of a program you pick has exited (an installer, `HandBrake.exe`, `ffmpeg.exe`, a game patcher…). |
| **Program goes idle** | Fires when a program's CPU use stays below X % for N minutes. Good for renders, encodes and AI jobs. |
| **Folder stops growing** | Fires when a folder (a game install folder, a render output folder) hasn't changed for N minutes. |
| **Timer** | Plain "shut down in 90 minutes". |
| **…then** | Shut down, restart, sleep, hibernate, sign out, lock, or just notify me (sound + pop-up). |
| **Safe by design** | Every power action starts with a **60-second full-screen countdown** with a big **Cancel** button (Esc works too). There's a **Test (dry run)** button and a `--dry-run` mode that never actually does anything. |
| **Live speed graph** | Download and upload speed of your internet adapter, with the "idle" threshold drawn on it. |
| **Tray icon** | Keeps running in the tray. The dot is cyan while it watches, amber once the job looks done and red during the countdown. Hover it for the status. |

<p align="center"><img src="docs/countdown.png" alt="The 60-second cancellable countdown" width="760"></p>

## Download

Get **`SleepWhenDone.exe`** from the [latest release](https://github.com/PriyanshuGeTRekT/shutdown-pc-when-download-finishes/releases/latest). It's a single small portable .exe. There's no installer and it doesn't need admin rights.

**Requirements:** Windows 10 or 11 (64-bit). It uses .NET Framework 4.8, which is already part of Windows 10 (1903 and newer) and Windows 11.

> **"Windows protected your PC"?** SleepWhenDone isn't code-signed (certificates cost money), so SmartScreen warns about new unsigned apps.
> Click **More info → Run anyway**. The full source is here if you'd rather build it yourself.

## Quick start

1. Download `SleepWhenDone.exe` and put it anywhere (e.g. `Documents\Tools`). Run it.
2. Under **1 · When this is done…** pick what you're waiting for, e.g. **Download finishes**.
3. Under **2 · …then** pick what should happen, e.g. **Shut down**.
4. Click **Test (dry run)** once if you like. You'll see the countdown and the result, and nothing actually happens.
5. Start your download, then click **Start watching**. You can close the window; SleepWhenDone keeps watching from the tray.
6. When the job is done, the 60-second countdown appears. Walk away and the PC shuts down, or click **Cancel**.

## Features

### Download finishes (any launcher or browser)
- Reads the byte counters Windows keeps for your network adapter once per second. There's no packet capture, no driver, no admin.
- **Adapter:** *Auto* uses the adapter Windows routes internet traffic through (your Ethernet or Wi-Fi). You can pick *All adapters* or a specific one in Settings.
- **"Only after a real download was seen"** (on by default): the timer only starts once the speed has stayed above the threshold for a few seconds. So if you click Start before the download really begins, it waits instead of firing straight away.
- Uses a 5-second average, so one short burst doesn't count as a download. Any real traffic above the threshold resets the quiet timer.
- Thresholds: 20 KB/s – 5 MB/s. Quiet time: 15 s – 1 h.
- It measures **total** traffic on the adapter, not one app. If something else on the PC (or a background update) keeps downloading above the threshold, it waits for that too. Pick a threshold above your normal background traffic (the graph shows it).

### Steam download done
- Finds Steam from the registry, reads `libraryfolders.vdf` and every `appmanifest_*.acf` in every library every 3 seconds.
- A game counts as downloading while Steam marks it as updating, downloading, pre-allocating, staging, committing or verifying (`StateFlags`). Paused downloads don't count.
- Shows what's downloading and how much is left. Fires once Steam's queue has stayed empty for the grace time (default 1 min), so it won't fire between two queued games.

### Program closes / program goes idle
- **Choose…** opens a list of running programs with icons, CPU and memory (busy ones first), or type any exe name, even one that isn't running yet.
- *Program closes* waits for every process with that name to exit (and makes sure it doesn't restart within 3 s). If it isn't running yet, it waits for it to start first.
- *Program goes idle* adds up the CPU of every process with that name, shown as a percentage of the whole CPU like Task Manager. It starts counting once the program has been busy, and fires after CPU stays below the threshold for the set time, or as soon as the program exits.
- A program running as administrator hides its CPU use from normal apps. Use *Program closes* for those, or run SleepWhenDone as administrator.

### Folder stops growing
- Adds up size, file count and newest change time of everything in the folder. A big folder is checked less often, so this never hogs the disk.
- Starts counting once the folder has changed at least once, then fires after it has been unchanged for the set time.
- Some launchers reserve the full file size first and fill it in later, so the size alone may not change. The change time usually does, but for those launchers *Download finishes* is the more reliable trigger.

### The countdown
- 60 seconds, always, for shut down / restart / sleep / hibernate / sign out / lock. It's on top of everything on the screen where your mouse is. **Cancel** and **Esc** stop it; "*Shut down* now" skips the wait.
- Shut down, restart and sign out use Windows' own `shutdown.exe`. By default, apps with unsaved work can still ask you to save, so you don't lose anything. Turn on **Force apps to close** in Settings if you'd rather it always goes through.
- Sleep and Hibernate are greyed out if your PC doesn't support them (`powercfg /a`).
- **Keep the PC awake while watching** (on by default) stops Windows' own sleep timer from sending the PC to sleep in the middle of your download.

### Settings & history

<p align="center"><img src="docs/settings.png" alt="Settings and history" width="760"></p>

Settings are saved to `%APPDATA%\SleepWhenDone\settings.ini` (plain text, safe to delete). Every start, trigger, countdown, cancel and action is written to `%APPDATA%\SleepWhenDone\history.log`, so in the morning you can see when your PC shut down and why. **Start with Windows** adds SleepWhenDone to `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` (it starts hidden in the tray); turning it off removes the entry.

<p align="center">
  <img src="docs/picker.png" alt="Program picker" width="420">
  &nbsp;
  <img src="docs/toast.png" alt="Dry-run result pop-up" width="420">
</p>

### Command line
Handy for shortcuts and scripts. With `--when`, the job starts right away:

```bat
SleepWhenDone.exe --when download --below 100 --for 3m --then shutdown
SleepWhenDone.exe --when steam --then sleep
SleepWhenDone.exe --when exit:HandBrake.exe --then hibernate
SleepWhenDone.exe --when cpu:blender --below 5 --for 2m --then shutdown
SleepWhenDone.exe --when "folder:D:\Games\Some Game" --for 5m --then restart
SleepWhenDone.exe --when timer:90m --then shutdown
SleepWhenDone.exe --dry-run          (never does anything for real, only logs it)
```

If SleepWhenDone is already running, launching it again just brings its window to the front.

## FAQ

**Can I shut down my PC after a Steam download finishes?** Yes. Pick **Steam download done**. It reads Steam's own download state, so it knows the difference between "finished" and "paused". **Download finishes** works too, and it covers every other launcher.

**What about Epic Games, EA app, Battle.net, Xbox app or a browser download?** Use **Download finishes**. It doesn't care which app is downloading. Use **Folder stops growing** if you'd rather watch the install folder.

**Will it shut down while I'm still using the PC?** Only after the 60-second countdown, which covers the screen and has a big Cancel button. Unsaved apps can still ask you to save unless you turned on *Force apps to close*.

**My download pauses for a bit sometimes. Will that trigger it?** Set the quiet time longer than those pauses (3–5 minutes is a good default for game launchers). Any traffic above the threshold resets the timer.

**Can I sleep the PC after a render or an encode?** Yes. Use **Program goes idle** (CPU) or **Program closes** on your render or encoder app (Blender, HandBrake, ffmpeg, DaVinci Resolve…).

**Does it work while the window is closed?** Yes. Closing the window hides it to the tray; the job keeps running. Use **Exit** in the tray menu to quit.

**Is there a way to try it without the PC turning off?** Click **Test (dry run)** (10-second countdown, nothing happens), or start the app with `--dry-run`. Then the whole flow runs for real and the action is only written to the history.

## Troubleshooting

- **It never starts counting ("Waiting for a download to start")**: the download is slower than the threshold, or it's on another adapter. Lower the threshold, or pick the right adapter / *All adapters* in Settings.
- **It never fires ("Downloading at …")**: something else keeps traffic above the threshold. Check the graph and raise the threshold above that background level.
- **"Program goes idle" never starts counting**: some programs hand the real work to a helper process with another name (a launcher, a Python venv `python.exe` that starts `python3.13.exe`…). Open **Choose…** while the job runs and pick the busy one; busy programs are listed first.
- **"Can't read …'s CPU usage"**: that program runs as administrator. Use *Program closes*, or run SleepWhenDone as administrator.
- **Sleep or Hibernate is greyed out**: your PC doesn't offer it. Run `powercfg /a` in a terminal. Hibernate needs `powercfg /hibernate on`.
- **The PC didn't shut down**: an app asked to save its work. Check `%APPDATA%\SleepWhenDone\history.log`, or turn on *Force apps to close*.
- **Something crashed**: details are appended to `%APPDATA%\SleepWhenDone\error.log`.
- **Reset everything**: exit SleepWhenDone and delete `%APPDATA%\SleepWhenDone`.

## Build from source

Requires the .NET SDK (8 or newer) on Windows; the app itself targets .NET Framework 4.8.

```bat
git clone https://github.com/PriyanshuGeTRekT/shutdown-pc-when-download-finishes.git
cd shutdown-pc-when-download-finishes
build.bat
```

The exe lands in `dist\SleepWhenDone.exe`. `tools\make_icon.ps1` regenerates the icon.
`SleepWhenDone.exe --screenshot <folder>` runs a real *download finishes → shut down* job in dry-run mode and renders the README screenshots at 2x. Start a download yourself right after launching it.

## Privacy

- **Reads:** your network adapters' byte counters, the list of running programs (names, CPU, memory, icons), Steam's manifest files and the folder you pick, all locally.
- **Writes:** `%APPDATA%\SleepWhenDone\settings.ini`, `history.log`, `error.log` only on a crash, and the `HKCU\…\Run` value only if you turn on *Start with Windows*.
- **Does:** run `shutdown.exe`, ask Windows to sleep/hibernate, or lock the PC, and only after the countdown for the job you set up.
- **Doesn't:** send anything anywhere, collect telemetry, check for updates, need admin rights, or control Steam or any launcher.

## License

[MIT](LICENSE) © 2026 PriyanshuGeTRekT
