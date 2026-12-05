# BingWallpaper tasks

## Ticket workflow

1. Add each new ticket under Open. Use the next unused ID (`T-001`, `T-002`, and so on).
   Describe the task and what must be true to close it.
2. Update the status as work progresses. Set **Blocked by** to `None` when work can proceed.
   When blocked, list the ticket IDs or describe what must happen before work can continue.
3. Check each completion criterion against the implementation. Record the checks and any gaps.
   When all criteria are met, set the status to `Done`, add a one-sentence **Result**, and move
   the ticket to Done. Keep its original ID.

| Status | Meaning |
| --- | --- |
| `Open` | The task is ready to start. |
| `In progress` | Work has started. |
| `Blocked` | A dependency or other issue prevents work from starting or continuing. |
| `Done` | The task meets its completion criteria. |

## Ticket template

```markdown
### T-NNN Task title

- **Task** — What needs to change.
- **Start with** — Relevant files, docs, or commands.
- **Completion criteria**
  - [ ] A result that can be verified.
- **Status** — Open
- **Blocked by** — None
```

## Open

### T-018 Report failures when Windows cannot set the wallpaper

- **Task** — Check the native call result and tell the user when **Set Wallpaper** fails.
- **Start with** — `src/Infrastructure/Windows/NativeMethods.cs`.
- **Completion criteria**
  - [x] Test a failed call. Verify the user sees the cause or a recovery step and can select another image.
  - [ ] Verify a later attempt with a valid image succeeds.
- **Status** — Blocked
- **Blocked by** — A test Windows profile for the final desktop check.
- **Verification** — Debug and Release builds passed without warnings with .NET SDK 11.0.100.
  All 74 tests passed in each configuration. A private-desktop WPF check verified the error dialog
  for a missing JPEG and confirmed that the button accepted another JPEG with a simulated Windows
  apply. The actual desktop change on retry still needs a test profile.

### T-019 Remove the unused lock screen method

- **Task** — Remove `NativeMethods.SetLockScreen` to keep the Windows code focused on desktop wallpaper.
- **Start with** — `src/Infrastructure/Windows/NativeMethods.cs`.
- **Completion criteria**
  - [ ] Confirm the method has no callers, remove it, and run the solution build and tests.
- **Status** — Open
- **Blocked by** — None

## Done

### T-017 Continue catch-up after an unavailable Bing image

- **Task** — Download newer wallpapers when Bing cannot serve an older archive image.
- **Start with** — `src/Wallpapers/MainViewModel.cs`.
- **Completion criteria**
  - [x] Test a catch-up pass where an older image returns HTTP 404. Verify the failure is logged and today's image and history entry are saved once.
- **Status** — Done
- **Blocked by** — None
- **Result** — BingWallpaper logs a 404 for an older image and continues to newer images in the
  same refresh.
- **Verification** — Debug and Release builds passed without warnings with .NET SDK 10.0.404.
  All 71 tests passed in each configuration. The new catch-up test reproduced the bug before the
  fix. An isolated Windows smoke check used simulated Bing responses and temporary SQLite history.
  It verified one new JPEG and history entry for today, no duplicate on the next timer refresh,
  and one JSON error with HTTP status 404 after tray exit.

### T-016 Open Settings when the wallpaper folder is unavailable

- **Task** — Let the user recover when the configured drive or folder is unavailable at startup.
- **Start with** — `src/Program.cs`.
- **Completion criteria**
  - [x] Start with an unavailable folder. Verify the app opens, identifies the folder, and lets the user open Settings.
  - [x] Select a usable folder and verify that the next download writes there.
- **Status** — Done
- **Blocked by** — None
- **Result** — BingWallpaper opens when it cannot prepare the configured folder and offers to
  open Settings so the user can save a usable path for the next download.
- **Verification** — Debug and Release builds passed without warnings. All 68 tests passed in
  each configuration. An isolated Windows smoke check covered an existing file in place of the
  folder, an unavailable drive, and a folder the app could create. It verified both warning
  choices and confirmed that saving a usable path led to one JPEG and one history entry on the
  next refresh. The check used temporary settings and history, simulated Bing responses, and a
  shorter refresh interval.

### T-015 Refresh wallpapers while the app runs

- **Task** — Keep the slideshow folder current while the app stays in the tray.
- **Start with** — `src/Wallpapers/MainViewModel.cs`.
- **Completion criteria**
  - [x] Verify that a running app downloads the next day's wallpaper once across a date change.
  - [x] Start offline and restore the connection. Verify the app retries without a restart and
    that download passes cannot overlap.
- **Status** — Done
- **Blocked by** — None
- **Result** — BingWallpaper checks for new images every five minutes and retries failed
  downloads while it runs in the tray.
- **Verification** — Debug and Release builds passed without warnings with .NET SDK 10.0.404.
  All 67 tests passed in each configuration. An isolated Windows smoke check used a shorter timer
  interval, temporary SQLite history, and simulated Bing responses. The hidden app recovered
  from offline startup and saved one JPEG and history entry for the next date.
  A slow response confirmed that passes cannot overlap. The app kept the selection on reopen,
  resumed refresh after a simulated update failure, and canceled a pending request on tray exit.
  The date change and Bing publication were simulated.

### T-005 Repair GitHub Actions releases

- **Task** — Add Windows build checks for pull requests and a GitHub release workflow for
  three-part version tags (`vMAJOR.MINOR.PATCH`).
- **Start with** — The [release instructions](docs/development.md#windows-release),
  [BingWallpaper.csproj](src/BingWallpaper.csproj), and
  [ReleaseUpdates.cs](src/Infrastructure/Windows/ReleaseUpdates.cs).
- **Completion criteria**
  - [x] Pull requests build and test the solution with read-only repository access.
  - [x] Only the release job receives `contents: write`. A mismatched tag and project version,
    failed build, or failed test stops publication. [GitHub workflow permissions][workflow]
  - [x] Publish one Windows x64 executable locally and verify that its file version matches
    the tag. Simulate publication of the single installer and verify that the updater accepts
    its name, size, and SHA-256 digest.
  - [x] Trace the reported failure from tag push to asset download. Record the first failed step
    and its cause. Fix it and document how to release a version and retry a failed release.
- **Status** — Done
- **Blocked by** — None
- **Result** — GitHub Actions builds and tests pull requests, and the release workflow verifies
  one `BingWallpaper.exe` by release ID before publishing.
- **Diagnosis** — The `v3.0.0` build passed. **Verify and publish release** failed when the tag
  lookup returned public release 469351437 with no assets. The upload had gone to draft 469354160.
  The legacy download URL returns HTTP 404. The release job now uses one release ID for upload,
  verification, and draft publication.
  [Failed release job](https://github.com/torabi-ali/BingWallpaper/actions/runs/47365686550/job/145155978443)
- **Hosted verification** — PR #4 passed the build and tests. The `v3.0.1` tag passed the release
  workflow and published release notes and both installer names. The README **Download** link
  led to `v3.0.1` without authentication. The downloaded `BingWallpaper.exe` had file version
  `3.0.1.0`, and its size and SHA-256 digest matched GitHub's metadata.
  [PR build](https://github.com/torabi-ali/BingWallpaper/actions/runs/47369997724)
  [Tag run](https://github.com/torabi-ali/BingWallpaper/actions/runs/47371096382)
  [Latest release checked](https://github.com/torabi-ali/BingWallpaper/releases/tag/v3.0.1)
- **Local verification** — The Debug and Release builds and all 64 tests in each configuration
  passed with .NET SDK 10.0.404. Windows x64 publish produced one `BingWallpaper.exe` with file
  version `3.0.1.0`. Actionlint passed. The tag check accepted `v3.0.1` and rejected four invalid
  or mismatched tags. Eleven simulated release cases covered draft selection, retries, extra
  assets, and invalid metadata. The updater read the live feed and verified the download with
  a test response containing only the canonical installer.
- **Follow-up** — [T-020](#t-020-verify-single-installer-releases-and-client-updates) tracks the
  remaining hosted and Windows checks.

### T-011 Build and debug in Visual Studio Code

- **Task** — Provide workspace settings for building and debugging the WPF app on Windows.
- **Start with** — [BingWallpaper.slnx](BingWallpaper.slnx) and the
  [development guide](docs/development.md#visual-studio-code).
- **Completion criteria**
  - [x] Add a default Debug build task and document how to use it. Verify the task builds the
    solution and produces the executable and symbols.
  - [x] Start the WPF app with F5 and hit a breakpoint in the C# source.
- **Status** — Done
- **Blocked by** — None
- **Result** — The documented VS Code configuration builds the solution and stops at C# breakpoints.
- **Verification** — VS Code ran the Start Debugging command bound to F5 in a temporary editor
  profile. The .NET SDK 10.0.404 build task exited with code 0. The debugger opened the configured
  executable and hit a breakpoint in `Program.Main`. The check used a temporary stop at entry to
  verify the launch before applying user settings.

### T-014 Move application setup into Program

- **Task** — Move service registration, Serilog setup, and settings startup into `Program.cs`.
  Keep the windows and tray in `App`.
- **Completion criteria**
  - [x] Handle installation commands before normal startup. Run SQLite migrations before loading
    and applying settings. Preserve the Serilog output and unexpected error reporting.
  - [x] Build the app, run the tests, and check Windows startup and shutdown.
- **Status** — Done
- **Blocked by** — None
- **Result** — `Program` sets up the process and supplies the services that `App` uses for the UI.
- **Verification** — Debug and Release builds passed with zero warnings. All 58 tests passed in
  Debug. An isolated Windows check used a fresh database and temporary settings to check the main
  window, close-to-tray behavior, startup settings, and shutdown. It also checked the Serilog entry
  for malformed settings. The packaged install and update flows were not run.

### T-013 Add an explicit Windows application entry point

- **Task** — Start the WPF app from `Program.Main` and keep shared resources in `App.xaml`.
- **Start with** — [BingWallpaper.csproj](src/BingWallpaper.csproj) and [App.xaml](src/App.xaml).
- **Completion criteria**
  - [x] Build the app with `Program.Main` as its only entry point and run the test suite.
  - [x] Verify that startup loads the XAML resources, uses an STA UI thread, and returns the WPF
    exit code.
- **Status** — Done
- **Blocked by** — None
- **Result** — `Program.Main` loads the WPF application and returns its exit code.
- **Verification** — Debug and Release builds passed with zero warnings. All 58 tests passed in
  Debug. An isolated Windows check invoked the compiled entry point and verified the STA thread,
  the XAML resource, the shutdown mode, and exit code propagation. An interactive launch with a
  test Windows profile was not run.

### T-010 Align application settings with Microsoft configuration APIs

- **Task** — Simplify typed settings loading and validation in `SettingService`. Use the
  existing `Microsoft.Extensions.Configuration` JSON provider and binder to read settings.
  Use `System.Text.Json` to persist edits to the per-user file.
  [Microsoft configuration guidance][configuration] and [JSON editing][json-dom]
- **Start with** — [SettingService.cs](src/Settings/SettingService.cs),
  [SettingViewModel.cs](src/Settings/SettingViewModel.cs), and the
  [embedded defaults](src/appsettings.json).
- **Completion criteria**
  - [x] Use a consistent binding path for the typed `ApplicationSettings` section. Verify that
    embedded defaults fill missing keys, user JSON takes precedence, and legacy SQLite settings
    import when the user file is absent. Preserve path validation and environment variable
    expansion.
  - [x] Update known settings in `%LOCALAPPDATA%\BingWallpaper\appsettings.json`.
    Preserve unrelated sections and unknown keys. Write to a temporary file in the same folder
    before replacing the target. Verify that a save and reload returns the edited values.
  - [x] With Settings open, test a malformed file and a failed write. Verify that Save reports
    the error, keeps the file intact, and leaves the active settings in effect. A successful save
    applies the edits, including the startup choice. Extend the settings tests if T-008 exists,
    or use a test Windows profile.
- **Status** — Done
- **Blocked by** — None
- **Result** — The JSON provider binds defaults, user overrides, and imported legacy settings in
  one pass, and Save preserves other JSON keys and sections when it replaces the user file.
- **Verification** — Debug and Release builds passed with zero warnings. All 58 tests passed in both
  configurations. An isolated WPF check used the Settings window to save against malformed and locked
  files, then confirmed that a retry saved the edits and passed the startup choice to the apply
  callback. The check used temporary files and left the Windows startup registry entry untouched.
  The merge review also checked that Save rejects an unavailable wallpaper folder and that a
  failed Windows startup change leaves the window open for retry.

### T-001 Replace NLog with Serilog

- **Task** — Register Serilog as the file logging provider for `Microsoft.Extensions.Logging`.
  Keep application code on `ILogger<T>` and configure the provider in `App`.
- **Start with** — [App.xaml.cs](src/App.xaml.cs), the former `src/NLog.config` file, and the
  `ILogger` calls in `src/Wallpapers/`.
- **Completion criteria**
  - [x] Remove the NLog package, configuration file, embedded resource, and setup code. Update
    logging references in the README and development guide.
  - [x] Retain the `Logs` folder beside the executable for development and under
    `%LOCALAPPDATA%\BingWallpaper` for installed runs. Keep daily rolling files, with `Warning`
    as the default application level. Log timestamps with an offset, levels, source categories,
    rendered messages, structured properties, and exception details when present.
  - [x] Use named placeholders for values at log call sites and pass exceptions to the logger.
    Verify that a failed download writes one entry with the exception and source category and
    that the entry is still present after the app exits.
  - [x] Make failure records useful for troubleshooting. Include the operation and cause in the
    rendered message and keep fields that an OpenTelemetry exporter can map.
- **Status** — Done
- **Blocked by** — None
- **Result** — Serilog writes daily JSON logs through `ILogger<T>` with a readable failure message,
  structured fields, and exception details.
- **Verification** — Debug and Release builds passed. A Windows smoke test checked HTTP errors,
  an unreachable network, missing archive data, and a denied file write. Each failure left one
  record with its cause and exception after shutdown. The test also checked the service fields,
  numeric HTTP status, timestamp offset, and lack of entries for success and duplicate images.
  The installed log path was checked in code. The app was run from a build output folder.

### T-006 Simplify installation and updates

- **Task** — Simplify the existing per-user install and update flow. Keep update checks,
  downloads, and verification inside the running app. Limit the process handoff to work that
  requires the app to exit, such as the executable swap and restart.
- **Start with** — `StartApplication`, `ApplyUpdate`, and `InstallPendingExecutable` in
  [WindowsInstallation.cs](src/Infrastructure/Windows/WindowsInstallation.cs), and `CheckForUpdates` in
  [MainWindow.xaml.cs](src/Wallpapers/MainWindow.xaml.cs).
- **Completion criteria**
  - [x] The normal in-app update path removes an auxiliary process or redundant executable copy
    from the current `cmd.exe` and maintenance-copy sequence. First install, manual upgrade, and
    in-app update share the executable placement and registration logic. Document the handoff.
  - [x] A standard user can cancel or complete first install. Manual and in-app upgrades retain
    the install path, shortcuts, startup choice, settings, image history, and wallpapers. An
    older installer leaves the newer installed version in place. Legacy database import works.
  - [x] Keep checks for asset size, SHA-256, and file version. Cancel a prompt, interrupt a
    download, supply an invalid asset in a test, and simulate a failed replacement. In each
    case the app keeps or restores the previous installed version and can retry the update.
  - [x] Keep the existing uninstall entry point and verify that it still removes app files and
    registration while retaining user data. Update the install and update smoke checks.
- **Status** — Done
- **Blocked by** — None
- **Result** — In-app updates use one helper to place the verified executable through the shared
  installation code and restart the app.
- **Verification** — Debug and Release builds passed on Windows with .NET SDK 10.0.404. The
  published Windows x64 bundle showed its install prompt and exited cleanly when declined.
  Isolated Windows checks covered installation, legacy SQLite import, manual upgrades, an older
  installer, and an in-app update with simulated release responses. The checks confirmed recovery
  after a canceled update, interrupted transfer, incorrect size, digest or version, locked
  executable, and launch failure. A retry kept the settings, startup entry, shortcut, image history,
  and wallpapers. The registered uninstall command removed the app and its registration, and
  reinstall recovered the retained data.
  The merge review repeated the isolated Windows checks. It verified that a second launch leaves
  the staged update available to the helper and that rollback retries while Windows holds the
  executable after a failed launch.

### T-008 Add a test project that mirrors the app

- **Task** — Add `tests/BingWallpaper.Tests.csproj` to the solution. Use MSTest and target the
  same Windows framework as the app. Mirror `src/` as test files are added.
- **Start with** — [BingWallpaper.slnx](BingWallpaper.slnx) and
  [SettingService.cs](src/Settings/SettingService.cs). Use `tests/Settings/SettingServiceTests.cs`
  for the first tests. [MSTest setup][mstest]
- **Completion criteria**
  - [x] The project references the app. Test folders match the corresponding `src/` paths and
    test files use `<SourceFile>Tests.cs`, such as `Settings/SettingServiceTests.cs`.
  - [x] Cover embedded defaults, a saved override after reload, and legacy SQLite settings
    import when the JSON file is absent. Use temporary files and a test database so the tests
    run offline and do not touch the user's data or registry.
  - [x] `dotnet test .\BingWallpaper.slnx` discovers and passes the tests on Windows. Add the
    command to the development guide and to the GitHub Actions checks if T-005 already exists.
- **Status** — Done
- **Blocked by** — None
- **Result** — The solution includes an MSTest project with three isolated settings tests, and
  the Windows workflow requires the tests on pull requests and before packaging a release.
- **Verification** — Debug and Release builds and all three tests passed on Windows using the
  .NET 11 SDK and .NET 10 Desktop Runtime. The test directories were removed. The Release test
  command from the workflow passed locally. A hosted GitHub Actions run was not performed.

### T-012 Test the critical application workflows

- **Task** — Extend the MSTest suite to cover wallpaper downloads and history, settings changes,
  update verification, and installer file replacement and recovery.
- **Completion criteria**
  - [x] Cover successful operations, common failures, and retry or rollback where applicable.
  - [x] Run the tests without live services, user data, or registry changes.
  - [x] Run Debug and Release checks on Windows and document the remaining manual checks.
- **Status** — Done
- **Blocked by** — None
- **Result** — The suite covers the main wallpaper, settings, update, and installer workflows,
  including recovery when a wallpaper file or its history row cannot be saved.
- **Verification** — All 48 test cases passed in Debug and Release on Windows with the .NET 11
  SDK and .NET 10 Desktop Runtime. See the [development guide](docs/development.md#automated-tests)
  for coverage and the Windows checks that require a test profile.

### T-009 Enable nullable reference types and review global usings

- **Task** — Enable nullable reference types across the app. Keep the SDK's existing implicit
  global usings and use modern C# features where they simplify the code touched by this work.
- **Start with** — [BingWallpaper.csproj](src/BingWallpaper.csproj), then build with
  `<Nullable>enable</Nullable>` to find the affected contracts. Pay particular attention to
  WPF bindings, Bing XML and GitHub JSON responses, and EF Core models.
  [Nullable reference types][nullable] and [implicit usings][implicit-usings]
- **Completion criteria**
  - [x] Debug and Release builds have zero nullable warnings. Use `string?` and other nullable
    references for values that can be absent, and use initialization or guards where values are
    required. Document the invariant behind any narrowly scoped warning suppression.
  - [x] Remove imports that duplicate SDK implicit usings. Use explicit `global using` only
    for namespaces shared across app areas. Use the default C# version for the target framework.
  - [x] Verify empty wallpaper history, a duplicate Bing image, and no available app update.
    Confirm the EF Core model has no schema changes due to the annotations and that an existing
    database still opens. [EF Core nullability guidance][ef-nullable]
- **Status** — Done
- **Blocked by** — None
- **Result** — The app enables nullable reference types, validates required data at its sources,
  and uses the SDK's implicit imports alongside the shared imports in
  [GlobalUsings.cs](src/Infrastructure/GlobalUsings.cs).
- **Verification** — Debug and Release built with zero warnings and passed all 53 tests on
  Windows, including duplicate downloads and incomplete Bing and GitHub responses. An isolated
  WPF check verified empty history and the no-update dialog with simulated responses. EF Core
  reported no pending model changes. The updated build opened a SQLite database created by the
  pre-change build and read its saved wallpaper and legacy setting.

## Blocked

### T-020 Verify single-installer releases and client updates

- **Task** — Verify the single-installer workflow from T-005 on GitHub and in a clean Windows
  profile.
- **Start with** — The [release checks](docs/development.md#verify-the-release) and the
  [installed app smoke checks](docs/smoke-checks.md#installed-app).
- **Completion criteria**
  - [ ] Push a mismatched three-part tag in a test repository and verify that the release job
    is skipped. Record the workflow run URL.
  - [ ] Push a matching tag and verify that GitHub publishes the tested Windows x64 build as
    the latest stable release with release notes and one `BingWallpaper.exe`. Verify that the
    file version matches the tag and that the asset size and SHA-256 digest match the download.
    Record the workflow run and release URLs.
  - [ ] Follow the README **Download** link while signed out. Download the installer from the
    latest stable release, install it in a clean Windows profile, and check its version.
  - [ ] From an older installation that supports the single installer name, select **Check for
    updates**. Verify that the app downloads and verifies the installer, then restarts at the
    new version with its settings and history intact.
- **Status** — Blocked
- **Blocked by** — A GitHub test repository authorized for tag pushes and a clean Windows test
  profile.

### T-007 Add a persistent system tray icon

- **Task** — Keep a system tray icon registered while BingWallpaper runs. Use close-to-tray
  for the main window and provide **Open BingWallpaper**, **Open wallpapers folder**,
  **Settings**, and **Exit** actions.
- **Start with** — [App.xaml.cs](src/App.xaml.cs),
  [MainWindow.xaml.cs](src/Wallpapers/MainWindow.xaml.cs), and the Settings command in
  `MainViewModel`.
- **Completion criteria**
  - [x] Both the Close button and the title bar close control hide the main window and keep the
    app active. Opening from the tray restores the same window and brings it to the front.
    Repeated open and close actions keep one tray icon.
  - [x] **Settings** opens or restores one Settings window even when the main window is hidden.
    **Open wallpapers folder** opens the configured folder or shows a message if it is missing.
  - [x] **Exit** shuts down the app and removes the icon. Windows sign-out and an in-app update
    can still shut down the process when the main window is hidden.
  - [ ] Document how users keep the icon visible through Windows taskbar settings. Windows lets
    the user choose which icons appear outside the overflow area. Verify their choice is kept
    after the app restarts. [Windows tray guidance][tray]
- **Status** — Blocked
- **Blocked by** — A Windows 11 test profile with an interactive taskbar. Enable the icon under
  **Other system tray icons**, exit, then restart the same executable to verify that the icon stays
  visible.
- **Verification** — Debug and Release builds and the Windows x64 single-file publish passed
  with .NET SDK 10.0.404. The published installer exited when declined. Isolated Windows checks
  covered both Close controls, window activation and reuse, tray registration and disposal,
  Settings reuse, the configured folder launch and missing folder warning, and shutdown from
  **Exit** and a simulated Windows sign-out message. An update with a simulated release
  completed while the main window was hidden. The [README](README.md#use-the-system-tray)
  documents the taskbar setting. The isolated desktop had no taskbar to check this setting.

### T-002 Upgrade to .NET 10 LTS

- **Task** — Retarget the WPF app to `net10.0-windows`. Update the EF Core packages and
  `dotnet-ef` to compatible 10.x versions. Update other dependencies as needed for compatibility.
- **Start with** — [BingWallpaper.csproj](src/BingWallpaper.csproj), the
  [development guide](docs/development.md), and `dotnet --list-sdks`. Install the .NET 10 SDK
  if it is missing from the verification environment.
- **Completion criteria**
  - [x] Build `BingWallpaper.slnx` in Debug and Release on Windows with the .NET 10 SDK. If the
    test project or GitHub Actions workflow exists, update its target or SDK and run its checks.
  - [x] Publish the self-contained Windows x64 executable using the documented release command.
    Update the SDK, desktop runtime, and EF tooling references in the docs.
  - [ ] In a Windows test profile, run normal startup with a fresh SQLite database and a copy of a
    pre-upgrade database. Verify migration, saved image history, and persisted settings.
  - [ ] Accept installation from the self-contained executable and run the installed-app
    [smoke checks](docs/smoke-checks.md#installed-app).
- **Status** — Blocked
- **Blocked by** — A test Windows profile for the normal app startup, Settings save, and
  installed-app smoke checks.
- **Verification** — Debug and Release builds passed on Windows with .NET SDK 10.0.404.
  `dotnet-ef` 10.0.15 reported no pending model changes. Isolated checks passed on a fresh SQLite
  database and a copy created with the .NET 9 app code. They covered migration, saved image
  history, legacy settings import, and JSON persistence. Both WPF windows opened with temporary
  data. The checks confirmed wallpaper selection, preview, and reloaded settings. The documented
  publish command produced the Windows x64 bundle. The bundle showed its install prompt and
  exited with code 0 when declined. The development guide covers the SDK, Desktop Runtime, and
  EF tool. On commit `3fbe94f`, both builds and all 58 tests in each configuration passed with
  SDK 10.0.404. The isolated database checks also passed again.

### T-003 Reduce the Windows release size

- **Task** — Minimize the size of `BingWallpaper.exe`. Keep the Windows x64 release
  self-contained and use one executable for download, install, and update.
- **Start with** — The existing [publish command](docs/development.md#windows-release) and the
  .NET 10 baseline from T-002. Use publish options supported by WPF.
  [Single-file deployment][single-file] and [WPF trimming support][wpf-trimming]
- **Completion criteria**
  - [x] Publish the baseline and candidates from the same commit with the same SDK and version.
    Record the byte count for each.
  - [ ] On a clean Windows x64 test environment, install and launch using only the published
    executable. Verify the app can open the database, show a wallpaper, and complete an update.
    Select the smallest candidate that passes and record the measured startup cost if it uses
    bundle compression.
  - [ ] Update the documented publish command and the release workflow if it exists. Keep the
    asset name and executable version compatible with `ReleaseUpdates`.
- **Status** — Blocked
- **Blocked by** — A clean Windows x64 test profile to install the candidate and verify startup,
  wallpaper display, and an in-app update. Start with the smallest candidate using
  `EnableCompressionInSingleFile=true` and `DebugType=none`. Point an older test build at a test
  release feed that serves the candidate.
- **Verification** — Four clean publishes from commit `3fbe94f` used .NET SDK 10.0.404. Each
  produced one executable with file version `2.9.2.0`.
  - Baseline with embedded symbols — 174,386,323 bytes.
  - Without symbols — 174,357,651 bytes.
  - With compression and embedded symbols — 76,155,229 bytes.
  - With compression and without symbols — 76,127,916 bytes, a 56.3% reduction.

  All four installers showed the confirmation prompt and exited with code 0 when declined. Over
  five runs per condition, the median time to the prompt rose from 251 ms to 514 ms with fresh
  bundle extraction and from 229 ms to 314 ms with existing extracted files. Installed app startup
  and the update still need verification.

### T-004 Follow the Windows 11 theme and colors

- **Task** — Follow the Windows 11 app theme. Use its light or dark surface and text colors
  and use the Windows accent for primary actions and selection highlights.
- **Start with** — The fixed Material Design colors in [App.xaml](src/App.xaml) and the
  resources used by `MainWindow.xaml` and `SettingWindow.xaml`.
- **Completion criteria**
  - [ ] Both windows choose the correct light or dark colors when opened. Switch the Windows app
    mode and accent while both windows are open and verify the colors update without a restart.
  - [ ] Verify the wallpaper selection, Settings controls, and action buttons in both modes and
    with two different accents. Text, keyboard focus, and selection remain visible in each case.
  - [ ] In a Windows contrast theme, verify that text, keyboard focus, and selection remain
    legible. Confirm that wallpaper selection and saving settings still work.
- **Status** — Blocked
- **Blocked by** — An interactive Windows 11 test profile. Change the app mode, accent, and
  contrast theme in Windows Settings while both windows are open. Check keyboard focus, wallpaper
  selection, and Settings save using the [appearance smoke checks](docs/smoke-checks.md#windows-appearance).
- **Verification** — Isolated WPF checks opened both windows in light and dark mode. With both
  windows open, the checks changed the test app mode and accent and entered and left contrast
  mode. They also checked focus styles, wallpaper selection and preview, and the Save button
  with temporary settings and registry data.

[tray]: https://learn.microsoft.com/en-us/windows/win32/shell/notification-area
[single-file]: https://learn.microsoft.com/en-us/dotnet/core/deploying/single-file/overview
[wpf-trimming]: https://learn.microsoft.com/dotnet/core/deploying/trimming/incompatibilities#wpf
[workflow]: https://docs.github.com/en/actions/reference/workflows-and-actions/workflow-syntax
[mstest]: https://learn.microsoft.com/en-us/dotnet/core/testing/unit-testing-mstest-getting-started
[nullable]: https://learn.microsoft.com/dotnet/csharp/nullable-references
[implicit-usings]: https://learn.microsoft.com/dotnet/core/project-sdk/msbuild-props#implicitusings
[ef-nullable]: https://learn.microsoft.com/ef/core/miscellaneous/nullable-reference-types
[configuration]: https://learn.microsoft.com/dotnet/core/extensions/configuration
[json-dom]: https://learn.microsoft.com/dotnet/standard/serialization/system-text-json/use-dom
