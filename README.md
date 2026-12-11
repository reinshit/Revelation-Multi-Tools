# Revelation Multi Tools

A multi-boxing companion for the **Revelation Mobile / Thiên Dụ** PC client (Unity 2022.3 IL2CPP).
Broadcast one set of inputs to many game windows, auto-login each account, create new accounts,
record macros, arrange windows, and run extra clients light so the machine can take more of them.

## Features

| Page | What it does |
|------|--------------|
| **Accounts** | Stores accounts in a DPAPI-encrypted vault (per-user, never leaves the machine) and auto-logs each one into the client via a scripted browser flow. Reveal a saved password per row (decrypted locally), and **Import** accounts in bulk from an `accounts.dat` or a JSON export (skips duplicates). |
| **ZingID Gen** | Batch-creates Zing (`id.zing.vn`) accounts by driving the real signup page with Playwright: random name / strong password / phone (`845…`), username checked for availability first. The invisible reCAPTCHA stays native — any challenge is left for you to solve (no solving/bypassing). Live results table, **Add to Accounts** (into the vault), and **Save as JSON**. Optional **proxy** with per-account rotation (`host:port`, `host:port:user:pass`, `user:pass@host:port`, `socks5://…`) used for both the availability check and the browser. |
| **Sync** | Scans for game windows, picks a master, and broadcasts its keyboard/mouse to the followers via an injected hook DLL (`syncinput.dll`) with a WndProc focus-fake. Live DWM thumbnails of every window. |
| **Macro** | Records an input sequence on the master and replays it across the synced windows. |
| **Performance** | Per-window multi-box levers (`litebox.dll` + Win32). **Lite** (auto-applied on inject) is one max-RAM preset: low quality, FPS cap, eighth-res textures, periodic asset unload, and a physical-RAM trim. **Lock RAM** hard-caps a window's physical RAM at a chosen cap (default 1 GB) **without suspending** — RAM can't climb back and the bot keeps running (best for idle/background boxes). **Render** is a separate toggle (OFF frees the most RAM — world stops drawing, bot keeps running — but fully restoring visuals may need a game restart). **Hide** and **Suspend** (auto-trims RAM) park background clients. |
| **Layout** | Tiles / arranges the game windows on screen. |

## Architecture

- **RevelationMultiSync.Core** — service layer (AnyCPU): Win32 interop, injector + named-pipe client,
  DPAPI account store, sync engine, macro engine, perf controller, Playwright login service, DWM thumbnails.
- **RevelationMultiSync** — WinUI 3 app (x64, unpackaged, self-contained), MVVM via CommunityToolkit.Mvvm
  with DI. Navigation shell + one page per feature.
- **native/** — three reused language-agnostic C mods: `syncinput.dll`, `litebox.dll`, `oauth_hook.dll`.
  Loaded next to the exe; control contracts are preserved as-is.

x64-only on purpose: DLL injection requires the injector and the target to match bitness.

## Build

Prereqs: a per-user .NET 10 SDK.

```powershell
# Debug run
dotnet build RevelationMultiSync\RevelationMultiSync.csproj -c Debug -p:Platform=x64

# Release: one self-contained, single-file distributable
powershell -ExecutionPolicy Bypass -File publish-release.ps1
# -> dist\win-x64\RevelationMultiTools.exe  (~314 MB, compressed; bundles .NET + Windows App SDK runtimes)
```

The app elevates via UAC on launch. Auto-login and ZingID Gen need Chromium once:

```powershell
playwright.ps1 install chromium   # the browser is NOT bundled
```

## Data & privacy

These live only under `%LOCALAPPDATA%\RevelationMultiSync` and are **git-ignored** — they never get committed:

- `accounts.dat` — DPAPI-encrypted credential vault (decryptable only by the same Windows user).
- `login_profiles/` — per-account browser session state.
- `settings.json`, `macros/`.

## Layout

```
├─ RevelationMultiSync/          WinUI 3 app (pages, viewmodels, app shell)
├─ RevelationMultiSync.Core/     services + Win32 interop
├─ native/                       syncinput.dll, litebox.dll, oauth_hook.dll
└─ publish-release.ps1           one-shot Release build
```
