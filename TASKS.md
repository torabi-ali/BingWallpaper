# BingWallpaper tasks

## Ticket workflow

1. Add each new ticket under Open. Use the next unused ID (`T-001`, `T-002`, and so on).
   Describe the task and what must be true to close it.
2. Update the status as work progresses. Set **Blocked by** to `None` when work can proceed.
   When blocked, list what must happen before work can continue and move the ticket to Blocked.
   Move it back to Open when work can resume.
3. Check each completion criterion against the implementation. Record the checks and any gaps.
4. When all criteria are met, move the ticket to Done. Keep its ID and title. Replace the active
   ticket fields with a short **Result** and **Verification**, including any relevant limits or
   follow-up links. List completed tickets by ID, highest first.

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

No open tickets.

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

## Done

### T-019 Remove the unused lock screen method

- **Result** — Removed `NativeMethods.SetLockScreen`.
- **Verification** — A repository search found no callers. The Debug build passed without
  warnings, and all 74 tests passed with .NET SDK 11.0.100.

### T-018 Report failures when Windows cannot set the wallpaper

- **Result** — **Set Wallpaper** reports the failure and prompts the user to select another image.
- **Verification** — The Debug build passed without warnings and all 77 tests passed with .NET SDK
  11.0.100. On the signed-in Windows 11 desktop, the missing JPEG showed the cause and a recovery
  step. Selecting a valid JPEG and trying again changed the active wallpaper. The check restored
  and verified the original slideshow settings.

### T-017 Continue catch-up after an unavailable Bing image

- **Result** — A 404 for an older Bing image is logged, and the refresh continues with newer images.
- **Verification** — Debug and Release builds passed without warnings, and all 71 tests passed in
  each configuration. An isolated Windows check with simulated Bing responses verified one 404
  log entry after exit and one JPEG and history entry for today's image across two refreshes.

### T-016 Open Settings when the wallpaper folder is unavailable

- **Result** — If the wallpaper folder is unavailable at startup, the app offers to open Settings
  so the user can choose a usable path.
- **Verification** — Debug and Release builds passed without warnings, and all 68 tests passed in
  each configuration. An isolated Windows check covered an existing file in place of the folder,
  an unavailable drive, and a folder the app could create. It checked both warning choices and
  confirmed that the next refresh wrote one JPEG to the new folder and saved one history entry.

### T-015 Refresh wallpapers while the app runs

- **Result** — The app checks for new wallpapers every five minutes and retries failed downloads
  while it runs in the tray.
- **Verification** — Debug and Release builds passed without warnings, and all 67 tests passed in
  each configuration. An isolated Windows check simulated offline startup and a date change.
  It verified recovery, one JPEG and history entry for the next date, no overlapping passes,
  selection on reopen, refresh after an update failure, and cancellation on tray exit.

### T-014 Move application setup into Program

- **Result** — `Program` sets up services, Serilog, SQLite migrations, and settings. `App`
  manages the windows and tray.
- **Verification** — Debug and Release builds passed without warnings, and all 58 Debug tests
  passed. An isolated Windows check covered the main window, close-to-tray, startup settings,
  shutdown, and logging for malformed settings. Packaged install and update were outside the check.

### T-013 Add an explicit Windows application entry point

- **Result** — `Program.Main` starts WPF and returns its exit code. `App.xaml` holds shared resources.
- **Verification** — Debug and Release builds passed without warnings, and all 58 Debug tests
  passed. An isolated entry-point check verified the STA thread, XAML resources, shutdown mode,
  and exit code. Interactive launch in a test Windows profile was outside the check.

### T-012 Test the critical application workflows

- **Result** — The test suite covers wallpaper downloads and history, settings, update validation,
  and installer recovery.
- **Verification** — All 48 tests passed in Debug and Release on Windows with the .NET 11 SDK and
  .NET 10 Desktop Runtime. [Test coverage and manual checks](docs/development.md#automated-tests)

### T-011 Build and debug in Visual Studio Code

- **Result** — The VS Code configuration builds the solution and launches the WPF app with F5.
- **Verification** — The build task succeeded in a temporary VS Code profile, and the debugger hit
  a breakpoint in `Program.Main`. [VS Code instructions](docs/development.md#visual-studio-code)

### T-010 Align application settings with Microsoft configuration APIs

- **Result** — The JSON provider binds defaults, user overrides, and imported legacy settings.
  Save replaces the user settings file and preserves other JSON keys and sections.
- **Verification** — Debug and Release builds passed without warnings, and all 58 tests passed in
  each configuration. An isolated WPF check covered malformed and locked files and a successful
  retry that passed the startup choice to the apply callback. Review covered unavailable wallpaper
  folders and leaving Settings open after a failed Windows startup change.

### T-009 Enable nullable reference types and review global usings

- **Result** — The app validates required data at its sources and uses SDK implicit usings
  alongside the shared imports in [GlobalUsings.cs](src/Infrastructure/GlobalUsings.cs).
- **Verification** — Debug and Release builds passed without warnings, and all 53 tests passed on
  Windows. Isolated WPF checks covered empty history and the no-update dialog. EF Core reported no
  pending model changes, and the app read wallpaper history and a legacy setting from an existing
  database.

### T-008 Add a test project that mirrors the app

- **Result** — The solution includes an MSTest project that mirrors `src/` and tests settings
  defaults, saved overrides, and legacy SQLite imports.
- **Verification** — Debug and Release builds and all three tests passed on Windows. The workflow's
  Release test command passed locally. A hosted run was outside this check.

### T-006 Simplify installation and updates

- **Result** — Install and update share the executable placement and registration code. In-app
  updates use one helper to place the verified executable and restart the app.
- **Verification** — Debug and Release builds passed. Isolated Windows checks covered first install,
  legacy SQLite import, manual and in-app upgrades, older installers, canceled or failed updates,
  rollback, and retry. They also confirmed that uninstall retained user data and reinstall
  recovered it.

### T-005 Repair GitHub Actions releases

- **Result** — Pull requests build and run tests. The release job uses one draft release ID to
  upload and verify `BingWallpaper.exe` before publishing. The `v3.0.0` job failed because it
  checked an empty public release after uploading to a different draft.
  [Failed release job](https://github.com/torabi-ali/BingWallpaper/actions/runs/47365686550/job/145155978443)
- **Verification** — PR #4 passed CI. The `v3.0.1` run published both installer names, and the README
  download worked while signed out. The downloaded `BingWallpaper.exe` had version `3.0.1.0` and
  matched GitHub's size and SHA-256 metadata. Local build, tests, Windows x64 publish, Actionlint,
  and simulated release checks passed. The updater verified a simulated single-installer download.
  [PR build](https://github.com/torabi-ali/BingWallpaper/actions/runs/47369997724)
  [Tag run](https://github.com/torabi-ali/BingWallpaper/actions/runs/47371096382)
  [Release checked](https://github.com/torabi-ali/BingWallpaper/releases/tag/v3.0.1)
- **Follow-up** — Hosted and Windows checks for the single installer are tracked in
  [T-020](#t-020-verify-single-installer-releases-and-client-updates).

### T-001 Replace NLog with Serilog

- **Result** — Serilog writes daily JSON logs through `ILogger<T>` with readable failure messages,
  structured fields, and exception details.
- **Verification** — Debug and Release builds passed. A Windows smoke check from the build output
  covered HTTP errors, an unreachable network, missing archive data, and a denied file write.
  Each failure left one log entry after shutdown. The installed log path was checked in code.

[tray]: https://learn.microsoft.com/en-us/windows/win32/shell/notification-area
[single-file]: https://learn.microsoft.com/en-us/dotnet/core/deploying/single-file/overview
[wpf-trimming]: https://learn.microsoft.com/dotnet/core/deploying/trimming/incompatibilities#wpf
