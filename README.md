<p align="center"><img src="assets/icon-256.png" width="96" alt="Featherstart icon"></p>

# Featherstart

Choose what starts with Windows, see what is using your memory, and get RAM back from local AI models,
in one small window.

![Featherstart, light theme](assets/screenshots/light-startup.png)

## What it does

- **Starts with Windows.** Every app set to launch at sign-in, with its real icon, publisher and how much
  memory it is using right now. Switch an app off to stop it starting. This is the same switch Task Manager
  uses, so nothing is deleted and you can turn it back on at any time.
- **Running now.** The apps you are running (Windows' own processes are left out), largest first. End an app,
  or decide from here whether it should start with Windows.
- **Unload local AI models.** Asks Ollama and LM Studio to unload their models, which frees RAM and VRAM
  while the apps keep running. If llama.cpp, KoboldCpp, Jan, GPT4All, LocalAI or a Python model server is
  still holding memory, it lists them and ends them only if you confirm.
- **Free memory, one shortcut.** Press **Ctrl+Alt+M** from anywhere. If another app already uses that
  shortcut, Featherstart takes the next free one (Ctrl+Alt+F, Ctrl+Shift+Alt+M or Ctrl+Alt+F12) and shows it
  in the window.
- Sits in the tray, follows the Windows light or dark theme, and can open itself at sign-in.

![Running apps, dark theme](assets/screenshots/dark-running.png)

## An honest note about "freeing memory"

The **Free memory** button asks every app to hand back memory it isn't actively using. As administrator it
also empties Windows' standby cache. The number goes up straight away, but apps take back what they need
as you use them, and Windows refills its cache on purpose because cached memory makes things faster.

What frees memory for good is stopping what you don't need: switch off startup apps you never use, end the
heavy ones, and unload AI models when you're done with them. Featherstart is built around those three.

## Install

1. Download `Featherstart-1.0.0-win-x64.zip` from Releases and unzip it anywhere.
2. Run `Featherstart.exe`. Nothing to install: it uses .NET Framework 4.8, which is part of Windows 10 and 11.

Windows SmartScreen may warn about an unrecognised app until the release is code-signed. Choose
**More info, Run anyway** if you trust the download (check its SHA-256 against the release page).

**Administrator rights** are needed only to change startup apps registered for all users and to empty the
standby cache. Use **Restart as administrator** in the app when you need it.

## Uninstall

Turn off **Open at sign-in** (or delete the `Featherstart` value under
`HKCU\Software\Microsoft\Windows\CurrentVersion\Run`), quit from the tray, and delete the folder.
Startup choices you made stay as you set them; Task Manager's Startup apps page shows the same switches.

## Privacy

No telemetry, no accounts, no update checks. The only network traffic is to `127.0.0.1:11434` (a local
Ollama server, if one is running). Errors, if any, are written to `%LOCALAPPDATA%\Featherstart\error.log`.

## Build from source

```powershell
.\build.ps1
```

Uses the C# compiler that ships with Windows; output goes to `dist\`. `tools\make-icon.ps1` redraws the icon,
and `.\package.ps1` makes the release zip, its checksum and the winget manifest.

## What it does not cover

Scheduled tasks and Windows services can also start programs at boot. Featherstart covers the same entries
as Task Manager's Startup apps page; use Sysinternals Autoruns if you need everything.

## Code signing policy

Release builds are produced by the GitHub Actions workflow in this repository from tagged commits only.
Once approved, they will be signed with free code signing provided by [SignPath.io](https://signpath.io),
with a certificate from the [SignPath Foundation](https://signpath.org).

- Committers and reviewers: the members of this repository with write access.
- Approvers: the repository owner approves each signing request.
- Featherstart sends no data anywhere; see Privacy above.

## License

MIT. See [LICENSE](LICENSE). Contributions welcome.
