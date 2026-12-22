# Security policy

## Supported versions

| Version | Supported |
|---|---|
| 1.0.x (latest release) | Yes |
| Older builds | No, please update to the [latest release](https://github.com/PriyanshuGeTRekT/shutdown-pc-when-download-finishes/releases/latest) |

## Reporting a vulnerability

Please report security issues **privately** through GitHub Security Advisories:
[Report a vulnerability](https://github.com/PriyanshuGeTRekT/shutdown-pc-when-download-finishes/security/advisories/new)
(repo → **Security** tab → **Report a vulnerability**).

Include what you found, how to reproduce it, and which version you tested. Please don't open a public issue or post details elsewhere until a fix is out. You'll get a reply as soon as possible, and credit in the release notes if you'd like.

## Scope

SleepWhenDone runs locally without admin rights, makes no network connections, and only runs `shutdown.exe` / Windows power APIs after its countdown. Reports about it being tricked into a power action without the countdown, writing outside `%APPDATA%\SleepWhenDone` or the `HKCU\...\Run` value, or running other programs are especially welcome.

Note: the exe isn't code-signed, so Windows SmartScreen warns about it. That's expected and not a vulnerability; download it only from this repo's Releases page.
