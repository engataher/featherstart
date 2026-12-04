# Launch plan (researched 2026-12-04)

## Name

**BootTrim was dropped.** TrimBoot, a C# Windows startup manager listed under "PC Optimizers", was updated in
October 2026 and owns trimboot.com (https://sourceforge.net/projects/trimboot/). Same product class, reversed
name: high confusion and trademark risk.

**Featherstart** was clean in every check: no software with that name turned up, and neither
featherstart.com nor featherstart.app resolved in DNS. Runners-up: Lightboot (.com parked and for sale,
.app unresolved) and Pareback.

Not yet verified (do before announcing):
- Register the domain at a registrar; "no DNS" only means nobody is using it, not that it's unregistered.
- Search USPTO / EUIPO trademark databases, and the Microsoft Store and GitHub for the name.

## Competition

| Tool | Price | Strength | Weakness |
|---|---|---|---|
| Task Manager (built in) | Free | Already there; same startup switch | No memory view per startup app, no cleanup, no AI |
| Sysinternals Autoruns | Free | Covers every autostart location | Built for experts; dated |
| Mem Reduct | Free, GPL-3 | Popular tray memory cleaner | Memory only; needs admin |
| Wise Memory Optimizer | Free | One-click cleanup | Dated; memory only |
| ISLC | Free | Standby-list purging for games | Narrow; gaming only |
| CCleaner | Free tier, Pro about $45/yr | Startup manager inside a big suite | Bundling, ads, upsell complaints |
| Glary Utilities | Free, Pro from about $20 | Good startup manager | Memory optimiser called "useless" by reviewers |
| Startup Delayer | Free + Premium | Delays startup apps | Doesn't block them; no memory tools |
| TrimBoot | Free | Startup, services and tasks | No memory or AI features |
| GamePause | Free, MIT | Unloads LM Studio/Ollama models when a game starts | Nothing else |

No existing tool combines startup control, memory cleanup and local AI model unloading.

**Positioning:** a small, modern, free tool for people who run local LLMs on 16 to 32 GB machines. It frees
memory held by Ollama, LM Studio and llama.cpp through their own controls, and cleans up what starts with
Windows.

**Avoid over-claiming.** Mark Russinovich's "memory-optimization hoax" piece and How-To Geek's "worse than
useless" article are what reviewers will quote. Don't promise "faster PC" or "boost". Credible claims:
- unloading models frees real RAM and VRAM;
- ending an app frees real memory;
- blocking startup apps means less loading at sign-in.

The README already takes this line.

## Channels

1. **GitHub Releases** (free). Upload the zip from `.\package.ps1 -GitHubRepo you/featherstart` and paste
   SHA256SUMS.txt into the release notes.
2. **winget**: open a pull request to microsoft/winget-pkgs with `release\winget\1.0.0\*`. Automated checks
   include SmartScreen URL reputation and a malware scan; Microsoft can refuse a submission.
3. **Microsoft Store**: individual registration is free (ID plus selfie check).
   - **MSIX package:** the Store signs it for you, so users see no SmartScreen warning.
   - **Plain EXE:** you must sign it yourself.
   - **Before choosing MSIX:** test that the admin-only standby purge and the global shortcut work in an
     MSIX full-trust app.
4. Posts on r/LocalLLaMA, r/ollama and r/Windows11. Lead with the AI-unload feature, which is the gap
   nobody else fills.

## Code signing (removes the SmartScreen warning over time)

| Option | Cost | Notes |
|---|---|---|
| Azure Artifact Signing (was Trusted Signing) | $9.99 a month | Individuals in the US or Canada only (organisations from more countries); paid Azure subscription; reputation still builds over time |
| OV certificate | About $150 to $300 a year | Hardware token or cloud HSM required |
| SignPath Foundation | Free | Open-source only: OSI licence, public automated build; the Foundation appears as publisher |
| EV certificate | More | No longer skips SmartScreen (since 2024); not worth the premium |

## Ready now

- `dist\Featherstart.exe`: icon, version info, per-monitor DPI manifest, runs as a normal user.
- README, CHANGELOG and screenshots (light and dark, both tabs) in `assets\screenshots`.
  These show your own apps; retake them on a clean machine if you'd rather not publish that list.
- `release\`: the zip, its SHA-256 and the winget manifest.

## Decided

- **Licence: MIT** (LICENSE file, version info and winget manifest updated). This makes the project eligible
  for free code signing through SignPath Foundation.

## Free signing through SignPath Foundation

Apply at https://signpath.org once the public repo exists. Their terms require:
- an OSI licence (MIT qualifies);
- builds produced automatically from the public repo, such as a GitHub Actions workflow that runs `build.ps1`
  on `windows-latest`;
- no proprietary components;
- MFA on every maintainer account;
- a published code-signing policy, such as a short section in the README.

The certificate names SignPath Foundation as publisher, not you.

## Decisions left to you

- **Copyright holder.** LICENSE says "Featherstart contributors". Replace it with your name if you want it there.
- **Publisher name** in the winget manifest, and the GitHub repo name.
- **Domain:** register featherstart.com or .app.
