# Revelation Multi Sync → WinUI 3 Rewrite Roadmap

Refactor of the Python + customtkinter app (`../autosync_py`) into a native
**C#/.NET 8 + WinUI 3** desktop app. This document is the plan of record; work
through it phase by phase. Backup of the Python app lives at
`../autosync_py_backup_20261205_winui/` (includes the unversioned `accounts.dat`
and `login_profiles/`).

---

## 0. Decision & stack (locked)

| Choice | Value | Why |
|---|---|---|
| UI | **WinUI 3** (Windows App SDK 1.8.x) | The Fluent look the user wants |
| Runtime | **.NET 10 (LTS)** | Newest LTS; **required by the current WinUI `dotnet new` template tooling** (templates refuse SDK < 10.0). Was .NET 8 in the first draft; changed 2026-12-05 when scaffolding — both are LTS, so no support loss |
| Packaging | **UNPACKAGED** (`WindowsPackageType=None`) | **Packaged MSIX breaks always-elevated**; unpackaged = normal Win32 process, so hooks/injection/suspend/admin all work |
| Bitness | **x64 only** | A host can only `CreateRemoteThread`-inject a DLL into a target of the **same** bitness; the game (`tym.exe`) is x64 |
| Pattern | **MVVM** + CommunityToolkit.Mvvm + DI | Keeps dangerous P/Invoke isolated from UI, testable |
| Native DLLs | **Reused AS-IS** (`syncinput.dll`, `litebox.dll`, `oauth_hook.dll`) | Language-agnostic C DLLs; C# is "just" the orchestrator. Contracts MUST be preserved byte-for-byte |

**Contingency (one line):** if the WinUI DWM-thumbnail *airspace* plumbing +
elevated-picker papercuts prove too costly, fall back to **WPF (.NET 8) + the
[WPF-UI](https://github.com/lepoco/wpfui) library** — near-identical Fluent look,
far less interop friction, and the hooks/injection/elevation code is byte-for-byte
the same. Decide this no later than end of Phase 2.

---

## 1. Non-negotiable constraints (carry into every phase)

1. **Build x64**, unpackaged, `requireAdministrator` in `app.manifest` (plus a
   "continue without admin" fallback, same as `main.py` today).
2. **LL hooks run on a dedicated pumped thread**, never the WinUI UI thread. The
   callback only timestamps + enqueues (Channel/ring buffer); mirroring happens
   off-thread. A XAML layout hitch on the UI thread would stall global input
   machine-wide.
3. **DPAPI is NOT in the BCL** — add the `System.Security.Cryptography.ProtectedData`
   NuGet package. Use `DataProtectionScope.CurrentUser`.
4. **DWM thumbnails need a child HWND** (`WS_CHILD` parented to the main window
   HWND) as the destination; XAML cannot render over that rectangle. Design the
   thumbnail grid as opaque reserved islands; sync child-HWND position on
   resize/scroll manually.
5. **When elevated**, `FileOpenPicker`/`FolderPicker` fail — call Win32
   `IFileDialog`/`GetOpenFileName` instead. Explorer drag-drop is blocked by UIPI.
6. **Preserve the native DLL control contracts exactly** (see §4) or the DLLs
   silently do nothing.
7. **Keep `accounts.dat` format-compatible** (JSON list of
   `{name,user,password_enc(base64 DPAPI),cid,tid,proxy}`) so existing stores
   migrate; preserve "bad decrypt → empty password, don't crash".
8. **Use `[LibraryImport]`** (source-generated) over `[DllImport]` where possible;
   `[StructLayout(Sequential, Pack=1)]` for shared structs; match calling convention.

---

## 2. Target solution layout

```
RevelationMultiSync.sln
├─ RevelationMultiSync.Core/           net10.0-windows  — NO WinUI refs (unit-testable)
│   ├─ Interop/      User32 Kernel32 Ntdll Dwmapi Crypt32 Shell32 + structs/consts
│   ├─ Services/
│   │   ├─ IWin32InteropService     enum/arrange/show/hide windows, DPI convert
│   │   ├─ IInjectorService         OpenProcess→VirtualAllocEx→WPM→CreateRemoteThread
│   │   ├─ ISyncEngine              LL-hook thread, master→slave mirror, macro rec/replay
│   │   ├─ IPipeClient              40-byte Cmd protocol to syncinput.dll
│   │   ├─ IAccountStore            DPAPI credential CRUD (ProtectedData)
│   │   ├─ IPerfController           litebox control file + suspend/hide
│   │   └─ ILoginService            Playwright per-account login + oauth_hook env
│   └─ Models/       GameWindow, Account, InputEvent/MacroStep, LayoutPreset, AppSettings
└─ RevelationMultiSync.App/            net10.0-windows10.0.26100.0 — WinUI 3 (WindowsAppSDK 2.7.0), WindowsPackageType=None
    ├─ App.xaml(.cs)      DI host (Microsoft.Extensions.DependencyInjection)
    ├─ MainWindow.xaml    NavigationView shell + content Frame + Log pane
    ├─ ViewModels/        Shell, Accounts, Sync, Macro, Performance, Layout
    ├─ Views/             AccountsPage, SyncPage, MacroPage, PerformancePage, LayoutPage
    └─ Themes/            dark + violet accent ResourceDictionary
```

NuGet: `Microsoft.WindowsAppSDK`, `CommunityToolkit.Mvvm`,
`CommunityToolkit.WinUI.Controls.SettingsControls` (+ `DataGrid`),
`Microsoft.Extensions.DependencyInjection`,
`System.Security.Cryptography.ProtectedData`, `Microsoft.Playwright`.

---

## 3. Module port map (Python → C#)

| Python (`autosync/…`) | → C# target | Mechanism | Risk |
|---|---|---|---|
| `win32.py` | `Core/Interop/*` + `Win32InteropService` | user32/kernel32/advapi32/shell32/dwmapi P/Invoke, DPI | med |
| `windows.py` (`GameWindow`, `find_game_windows`, `CaptionRenamer`) | `Models/GameWindow` + `Win32InteropService` | EnumWindows, QueryFullProcessImageNameW, SetWindowTextW | low |
| `mapping.py` (`InputEvent`, normalize/dispatch/locate) | `Models/InputEvent` + `SyncEngine` helpers | ChildWindowFromPointEx, GetGUIThreadInfo, PostMessageW, DPI convert | **high** |
| `sync.py` (`HookThread`, `SyncEngine`) | `SyncEngine` (dedicated hook thread) | **WH_MOUSE_LL/WH_KEYBOARD_LL + msg loop** | **high** |
| `injector.py` | `InjectorService` | DLL injection | **high** |
| `ipc.py` (`pack`, `PipeClient`) | `PipeClient` | named pipe + 40-byte struct | **high** (byte-exact) |
| `macro.py` (`Recorder`, `Player`, save/load) | `MacroService` + `MacroViewModel` | PostMessage replay, JSON | med |
| `layout.py` | `Win32InteropService.Arrange` + `LayoutViewModel` | SetWindowPos | low |
| `thumbs.py` (`ThumbnailViewer`) | `PerformancePage`/`SyncPage` DWM host | **DwmRegisterThumbnail in child HWND** | **high (airspace)** |
| `config.py` | `AppSettings` + `ISettingsService` | System.Text.Json | low |
| `accounts.py` (`AccountStore`) | `AccountStore` | **DPAPI ProtectedData** | med |
| `lightweight.py` (`LiteController`, suspend/hide) | `PerfController` + `PerformanceViewModel` | litebox control file, NtSuspendProcess, injection | med |
| `login/*` (`login_account`, `_playwright`, `_input`, `_inject`, `calibrate`) | `LoginService` + `AccountsViewModel` | Playwright .NET, oauth_hook env, injection, synthetic click | **high** |
| `gui.py` (`App`, 5 pages) | `App` + `MainWindow` + 6 ViewModels + 5 Views | NavigationView, DispatcherQueue marshalling | med |
| `main.py` (`_maybe_elevate`) | `Program`/`App` startup + manifest | ShellExecuteW "runas" / manifest | low |

Native `syncinput.dll` / `litebox.dll` / `oauth_hook.dll` + their `.c`/`build_*.ps1`:
**copied as-is** into the new repo's `native/` (ship all three — note the current
Python `build_exe.ps1` only bundles `syncinput.dll`; the C# packaging must include
all three).

---

## 4. Native DLL control contracts (DO NOT CHANGE — the C# side must match)

**syncinput.dll** — slave input bridge. No exports. Driven by a named pipe
`\\.\pipe\autosync_<pid>` the DLL creates; client opens `GENERIC_WRITE` (with a
connect-retry loop — pipe may not exist yet) and writes 40-byte little-endian
`Cmd` structs. C#: `[StructLayout(Sequential, Pack=1)]`:
```
uint Type; uint Msg; int X; int Y; uint Flags; int Wheel; uint Vk; uint Scan; ulong Hwnd;
```
`Type`: 1=mouse, 2=key, 3=config(set HWND + subclass), 4=clear. Send `CONFIG`
first with the game HWND, then stream mouse/key in the target's **client coords**.

**litebox.dll** — performance. No exports. Control file `%TEMP%\revlite_<pid>.txt`,
polled every 500 ms, `key=value` lines: `render` 0/1, `lite` 0/1, `fps` int,
`resscale` 0.1–1.0 (write 2 decimals), `farclip` metres (0=off). Write via temp +
atomic rename. Defaults when absent: `render=1 lite=1 fps=30 resscale=1.0 farclip=0`.
(RVAs inside the DLL are game-build-specific — a game update means a new DLL build,
not a C# change.)

**oauth_hook.dll** — login URL capture. No exports. Controlled by env vars set on
the game's process before launch: `REVLOGIN_SUPPRESS=1` (no-op the real browser),
`REVLOGIN_METHOD=zing|email|google`, `REVLOGIN_URLFILE=<unique path>` (where the
captured `login.vnggames.com/oauth/...` URL is written). Per-launch unique URLFILE =
concurrent logins safe.

**General:** a loaded DLL is locked (close the game before rebuild); re-injecting
the same path is a no-op (DllMain won't re-run).

---

## 5. Phases (ordered by dependency, then risk)

> **Guiding rule:** reach a *working elevated build* (Phases 0–2) BEFORE fanning
> out feature work. The machine has no .NET SDK yet, so parallel code that can't
> compile = unvalidated. Validate the toolchain + interfor spine first.

### Phase 0 — Toolchain + scaffold  *(user action required; ~30–60 min)*
- Install .NET 8 SDK (and optionally VS 2022 Community for designer/native debug).
- Install WinUI `dotnet new` templates; scaffold `winui-navview`; flip to unpackaged
  x64 (see §7 commands).
- Copy `native/` (all three DLLs + `.c` + `build_*.ps1` + `minhook/`) from the
  Python repo into the new repo.
- **Done when:** `dotnet build -c Release -p:Platform=x64` produces a runnable
  `.exe` that launches an empty NavigationView window **elevated**.

### Phase 1 — Core interop spine (no UI)  *(parallelizable: 3 tracks)*
- **1a** `Interop/*` + `Win32InteropService` (enum/arrange/show/hide, DPI convert) + `GameWindow`.
- **1b** `InjectorService` + `PipeClient` (40-byte struct) — validate against a
  running game + `syncinput.dll` (or the Python `probe.exe` harness).
- **1c** `AccountStore` (DPAPI) + `ISettingsService`/`AppSettings` (JSON) —
  **must read existing `accounts.dat`**; port the DPAPI round-trip test.
- **Done when:** xUnit tests pass for window-coord mapping, DPAPI round-trip,
  settings load/save, and a manual inject+pipe smoke test delivers input to a slave.

### Phase 2 — App shell + theme
- `App` DI host, `MainWindow` with NavigationView (Accounts/Sync/Macro/Performance/
  Layout) + content Frame + Log pane; dark theme + violet accent ResourceDictionary;
  DispatcherQueue marshalling helper; elevated Win32 file-dialog wrapper.
- **Done when:** all 5 pages navigate (empty), theme matches the violet target,
  runs elevated cleanly. **Go/No-go on WinUI vs WPF-UI contingency here.**

### Phase 3 — Sync engine  *(serial, single owner — highest value + risk)*
- `SyncEngine`: dedicated hook thread (WH_MOUSE_LL/KEYBOARD_LL) + message pump;
  master→slave mirroring via both PostMessage and the injection/pipe path;
  global hotkeys Ctrl+Alt+S/R/X; `SyncViewModel` + `SyncPage` (Scan, Set master,
  Thumbnails btn, All-windows, filter, Start/Stop, mouse-move + injection-mode).
- **Done when:** parity with Python — a click on master lands at the same relative
  spot on every slave across different window sizes; keyboard routes to focus;
  hotkeys work; both plain and injection modes work.

### Phase 4 — Performance page  *(can run parallel to Phase 5)*
- `PerfController` (litebox control file + inject + NtSuspendProcess/hide) +
  `PerformanceViewModel` + `PerformancePage`: per-window Inject/Render/Lite/Hide/
  Suspend, global FPS/Res/Far + Apply-to-all, Auto-inject-on-scan, release-on-exit.
- **Done when:** parity with the current Performance tab against a live game.

### Phase 5 — Accounts + Login  *(can run parallel to Phase 4)*
- `AccountStore` UI (Add/Edit/Delete/Launch/Launch-All) + `LoginService`
  (Playwright .NET persistent-context-per-account, off-screen headed window,
  oauth_hook env + 127.0.0.1 handoff detection, "never false-fail"). Port
  `calibrate` as a one-time helper.
- **Done when:** a stored Zing account auto-logs-in with parity to Python.

### Phase 6 — Macro + Layout + DWM thumbnails
- `MacroService` (record/replay, JSON compatible with current `macros/*.json`) +
  `LayoutViewModel` (grid arrange, rename/restore) + **DWM thumbnail grid via
  child-HWND host** (the airspace plumbing). Thumbnails last because the host layer
  is isolated and the riskiest UI piece.
- **Done when:** macros record/play on all targets, windows arrange/rename, live
  thumbnails render and track on resize.

### Phase 7 — Package + migrate + polish
- Self-contained single-file x64 EXE (`WindowsAppSDKSelfContained`,
  `PublishSingleFile`, etc.) or WiX/Inno installer; bundle all 3 native DLLs;
  migrate `settings.json`/`macros/`/`accounts.dat` from the Python app dir;
  icon, about, first-run.
- **Done when:** fresh-machine install runs; existing user data is picked up.

---

## 6. Using multiple agents (per the request)

- **Research (done):** 2 subagents produced the Python inventory + the WinUI tech
  map that this roadmap is built from.
- **Build phases — recommended fan-out:**
  - Phases 0–2 are a **serial spine** (one session) — get a green build first.
  - Phase 1 can split into **3 parallel sessions** (1a interop, 1b injector/pipe,
    1c accounts/settings) once §2 interfaces are stubbed — they touch different
    files.
  - Phases **4 and 5 run in parallel** (two sessions) after Phase 3; they share
    only read-only Core services.
  - Phase 3 and Phase 6's thumbnail host are **single-owner** (tricky, stateful).
- **Mechanics:** use `start_session` per phase-sized chunk (each ends in its own
  branch/commit); use subagents for bounded research/lookups whose result you need
  inline. Never two writers on the same files. Define the §2 service interfaces
  first so parallel tracks code against stable contracts.

---

## 7. Phase 0 commands — DONE 2026-12-05 (what actually worked)

Machine had no .NET SDK and no VS, and the shell was not elevated, so a **per-user**
SDK install was used (no admin / no UAC). The WinUI `dotnet new` templates require
**SDK ≥ 10.0**, so .NET 10 was installed (both 8 and 10 are LTS).
```powershell
Invoke-WebRequest https://dot.net/v1/dotnet-install.ps1 -OutFile $env:TEMP\dotnet-install.ps1
& "$env:TEMP\dotnet-install.ps1" -Channel 10.0 -InstallDir "$env:LOCALAPPDATA\Microsoft\dotnet" -NoPath
```
```powershell
dotnet new install Microsoft.WindowsAppSDK.WinUI.CSharp.Templates
dotnet new winui-navview -n RevelationMultiSync -o "F:\claude dump\Ai\rea\revelation_winui\RevelationMultiSync"
```
Flip to unpackaged + self-contained — added to the first `<PropertyGroup>` of the `.csproj`
(self-contained so the .exe runs without pre-installing the .NET / Windows App runtimes):
```xml
<WindowsPackageType>None</WindowsPackageType>
<EnableMsixTooling>false</EnableMsixTooling>
<EnableWinAppRunSupport>false</EnableWinAppRunSupport>
<WindowsAppSDKSelfContained>true</WindowsAppSDKSelfContained>
<SelfContained>true</SelfContained>
```
Build (clean, 0 errors) — exe at `bin\x64\Debug\net10.0-windows10.0.26100.0\win-x64\`:
```powershell
dotnet build -c Debug -p:Platform=x64
```
Deferred to Phase 2: `requireAdministrator` in `app.manifest` (kept it off for easy
non-elevated run verification); replacing the template Home/About/Settings pages with
the 5 real nav pages + violet theme.
(Optional) Visual Studio 2022 for the XAML designer + native debugging:
```powershell
winget install Microsoft.VisualStudio.2022.Community --override "--add Microsoft.VisualStudio.Workload.ManagedDesktop --add Microsoft.VisualStudio.ComponentGroup.WindowsAppSDK.Cs --includeRecommended"
```

---

## 8. Risk register

| Risk | Phase | Mitigation |
|---|---|---|
| LL hook stalls machine input | 3 | dedicated pumped thread; trivial callback → queue |
| Injection fails (bitness/token) | 1b | x64 build; run elevated; SeDebugPrivilege |
| Pipe struct mismatch → silent no-op | 1b | `Pack=1` struct; port the Python inject→pipe test |
| DWM airspace (no XAML over previews) | 6 | child-HWND host; opaque thumbnail islands |
| Elevated file picker fails | 2 | Win32 `IFileDialog`, not `FileOpenPicker` |
| DPAPI not in BCL | 1c | add `System.Security.Cryptography.ProtectedData` NuGet |
| Playwright parity (reCAPTCHA/headed/handoff) | 5 | mirror off-screen headed window + per-account profile exactly |
| Game update breaks litebox RVAs | — | re-derive RVAs, rebuild DLL (not a C# change) |
| WinUI friction bigger than expected | ≤2 | fall back to WPF + WPF-UI (same interop code) |

---

## 9. Open decisions for the user

1. **App/namespace name** — `RevelationMultiSync` assumed.
2. **Keep the Python app alive** during the rewrite until full parity? (recommended: yes.)
3. **Distribution** — single-file self-contained EXE vs installer (Phase 7).
4. **Confirm unpackaged WinUI 3** vs the WPF-UI fallback (research strongly favors
   unpackaged WinUI 3; WPF-UI only if airspace/picker friction bites in Phase 2).
