# Changelog

## 1.0.0 (2026-12-04)

First release.

- Startup apps: allow or block each one, with icon, publisher, scope and current memory use.
- Running apps: non-system apps grouped by program and sorted by memory; end an app or set it to start with Windows.
- Free memory: trims every process's working set; as administrator also flushes the modified list and empties the standby cache.
- Global shortcut (Ctrl+Alt+M, falls back to the next free combination).
- Unload local AI models: Ollama (API unload), LM Studio (`lms unload --all`), and confirmed shutdown of other local model servers.
- Tray mode, open at sign-in, single instance (launching again brings the window forward).
- Light and dark themes that follow Windows, with a matching title bar on Windows 11.
