# Development

Build on Windows with the [.NET 10 SDK][dotnet-10], which the GitHub workflows also use.
The framework-dependent build needs the .NET 10 Desktop Runtime. The SDK and the self-contained
Windows release each include it.

```powershell
dotnet build .\DaywardGallery.slnx
dotnet run --project .\src\DaywardGallery.csproj
```

`Program.Main` handles installation commands and configures services and logging. Startup loads
settings, migrates SQLite, and applies the sign-in choice before WPF starts. `App.xaml.cs` manages
the windows and tray. [Program](../src/Program.cs) · [App](../src/App.xaml.cs)

Source builds run as **Dayward Gallery Dev** in both Debug and Release. The published single-file
installer installs **Dayward Gallery**. Each app data folder can have one running instance. A
duplicate launch exits quietly. Use the existing tray icon to reopen its gallery.

| App | App data folder | Default wallpaper folder |
| --- | --- | --- |
| Dayward Gallery | `%LOCALAPPDATA%\DaywardGallery` | `%USERPROFILE%\Pictures\DaywardGallery` |
| Dayward Gallery Dev (Debug) | `DaywardGallery.Dev` beside `DaywardGallery.exe` | `%USERPROFILE%\Pictures\DaywardGallery Dev` |
| Dayward Gallery Dev (Release) | `%LOCALAPPDATA%\DaywardGallery.Dev` | `%USERPROFILE%\Pictures\DaywardGallery Dev` |

To reuse overrides from a Debug build that used `%LOCALAPPDATA%`, copy `appsettings.json` from
`%LOCALAPPDATA%\DaywardGallery.Dev` into the new Debug data folder before launch.

Use a test Windows profile to verify sign-in, installation, and changes to the desktop wallpaper.
[Windows smoke checks](smoke-checks.md)

## Automated tests

Run the MSTest suite from the repository root on Windows.

```powershell
dotnet test .\DaywardGallery.slnx
```

After package restore, the tests run offline with temporary settings files and SQLite databases.
Mirror the source folder under `tests/`. Name each test file `<SourceFile>Tests.cs`, for example
`tests/Settings/SettingServiceTests.cs`.

- Wallpaper tests cover Bing's check schedule, download validation, local scans, paging, and file actions.
- Settings tests cover defaults, JSON overrides, folder validation, the clipboard, and saving.
- Update and installer tests cover release selection, download verification, and rollback.

Use the [manual smoke checks](smoke-checks.md) for tray interaction, WPF bindings, registry and
shortcut changes, the desktop wallpaper, and the installed update process.

## Visual Studio Code

1. Open the repository folder in VS Code on Windows. Install the recommended **C#** extension
   from Microsoft.
2. Press **Ctrl+Shift+B** to build the solution in Debug mode.
3. Set a breakpoint in the C# source. In **Run and Debug**, select **Debug DaywardGallery** and
   press **F5**. VS Code builds the solution before it starts the WPF app.

The build task uses `dotnet` from VS Code's environment. Run `dotnet --version` in its terminal
to check which SDK it uses.

## Application settings

The build embeds `src/appsettings.json` and `src/appsettings.Development.json`. Wallpaper setup
saves the `ApplicationSettings` section in the app data folder's `appsettings.json` and preserves
other keys. These overrides take precedence over the embedded defaults. Restart after editing
the file by hand. If startup reports a settings error, select **Open settings folder**. Repair
the file or move it to use the defaults, then select **Retry**.

- `BasePath` accepts a full folder path and expands Windows environment variables.
- `RunOnStartup` controls the installed app's **Start when I sign in** option. It is on by default
  for new installs. Users can clear it during installation or later in **Wallpaper setup…**.
  Upgrades keep the saved choice or use the existing Windows startup entry when the settings file
  has no choice saved.
- `InitialLoadingImageCount` defaults to 10 for missing, invalid, or non-positive values. The first
  page is capped at 100. **Load older wallpapers** adds up to 10 at a time.

The gallery scans the selected folder on startup, after folder changes, and every five minutes.
Refresh from the tray or press **Alt+R** to scan immediately. The scan lists JPEG, PNG, and BMP
files directly in the folder. SQLite stores the file paths and modification times. A successful
scan removes index entries for photos outside the current folder and for deleted photos. On startup,
the gallery can show the selected folder's index while the first scan runs.

## Bing downloads

The downloader uses the Windows region and preferred language. Its first check requests two
overlapping archive pages for up to 15 dates. The app keeps completed files if a download fails.
`bing-wallpaper.json` records the check time, archive status, and latest publication date from
the last completed check. It also tracks the Bing market and metadata backfill status.

On startup and every five minutes while the app runs, the gallery checks whether Bing is due.
Successful checks are due after 12 hours and failed checks after 15 minutes. A folder change or
a manual refresh checks Bing immediately. The downloader reads the recent archive and stops when
it reaches the last completed publication date. It checks a second page if needed to fill a
longer gap. A failed check keeps the previous date so a retry can fill any remaining gaps.

The downloader tries UHD first, then the standard JPEG if needed. It saves `Bing-yyyyMMdd.jpg`
with the publication date as its modification date and leaves any existing file with the same
name in place. A folder change keeps previously downloaded photos in their original folder.

SQLite stores each downloaded photo's complete archive entry with its requested market and the
URL of the saved JPEG. The gallery shows the title, caption, photo credit, and publication date.
**Photo source** contains the available Bing links and **Copy source details (JSON)**.
The copy includes the original per-image JSON fields, including any that Bing adds. The archive's
general interface tooltips apply to the page.

On upgrade or a change of folder or Bing market, the downloader checks both recent archive pages
for existing photos. It compares the bytes of an existing JPEG to the UHD or standard image before
saving a credit. The app keeps saved details across folder changes. A file with a different size
or modification time loses its displayed details until the downloader verifies it again.

## Wallpaper setup

Open the setup window with **Folder and slideshow…** in the gallery or **Wallpaper setup…** in the
tray menu.
Wallpaper setup saves edits when you select **Save** or **Open Windows Background settings**.
An unavailable folder or a settings file error keeps the draft open and the active settings in use.
If Windows rejects the startup choice after the app saves the file, the dialog reports the partial
save so you can retry. **Copy path** copies the expanded folder path without saving the draft.

## Logging

Serilog writes warnings and errors to `Logs\DaywardGallery-YYYYMMDD.jsonl` under the same app data
folder as `DaywardGallery.db`. In Debug, both paths are under `DaywardGallery.Dev` beside the
executable. The file rolls daily and each line contains one JSON record.

Use `RenderedMessage` to find the failed step and `Properties.SourceContext` to identify the
component. Review exception text for local paths before sharing a log.

## SQLite migrations

Restore the repository's EF Core 10 `dotnet-ef` tool before adding a migration. Replace
`MigrationName` with a descriptive name. The project contains the EF Core context and the
design-time factory.

```powershell
dotnet tool restore
dotnet tool run dotnet-ef migrations add MigrationName --project .\src\DaywardGallery.csproj `
    --context ApplicationDbContext --output-dir Data/Migrations
```

Review the migration and snapshot in `src/Data/Migrations/`. Test the change with a fresh database
and a copy of an existing database.

## Windows release

Use the [release procedure](releasing.md) to select a version, write release notes, and tag or
publish a verified commit. See the [public release review](public-release.md) for the name and
icon, redistribution terms, and installer verification.

Set `<Version>` in `src/DaywardGallery.csproj` to a new three-part version. The release is a
self-contained executable for 64-bit Windows. The same executable installs the app and runs it from
`%LOCALAPPDATA%\Programs\DaywardGallery`.

### Installation and update handoff

The running app checks GitHub and verifies the download size, SHA-256 digest, and file version.
It saves the verified release as `DaywardGallery.pending`. When the user selects **Restart to update**,
the app starts a temporary copy of itself named `DaywardGallery-update.exe` and exits. The copy
waits for the app process to exit and takes the installation lock before it replaces the executable,
updates registration, and restarts the app. A normal launch clears a staged download that the user
left unapplied. First install and manual upgrades use the same placement and registration code.

An ordinary launch that finds a running app asks that instance to show the gallery. The request
uses a same-user named pipe scoped to the Windows session and app data folder. A second sign-in
launch keeps the gallery quiet.

The replacement keeps a backup of the previous executable until restart. If registration or
process launch fails after replacement, the installer restores the backup. If the update reports
an error after the app has closed, open Dayward Gallery from Start and check for updates again.
On a successful update, the restarted app waits for the helper to exit and removes the helper
and backup. Keep support for `--finish-update <process-id>` in later releases so they can perform
this cleanup. For uninstall, the installed app waits for its maintenance helper to signal that
it has started. The helper waits for the parent process to exit before it takes the installation
lock. Windows uses `cmd.exe` to remove the helper after it exits.

### Local publish

```powershell
dotnet publish .\src\DaywardGallery.csproj -c Release -r win-x64 --self-contained `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=embedded `
    -o .\artifacts\windows
```

Run the published executable on a test Windows profile before you push the release tag. Follow the
[installation and update checks](smoke-checks.md#installed-app).

Run the command below to check the metadata shown in File Explorer under **Properties > Details**.
File version uses four parts. Product version uses the three-part project version.

```powershell
(Get-Item .\artifacts\windows\DaywardGallery.exe).VersionInfo |
    Format-List FileDescription, ProductName, CompanyName, LegalCopyright, FileVersion, ProductVersion
```

When you change a bundled dependency or the Windows runtime, check the published files against
the [third-party notices](../THIRD-PARTY-NOTICES.txt). The .NET runtime pack supplies its
`LICENSE.TXT` and `THIRD-PARTY-NOTICES.TXT`. The app embeds the project license and the notices
so users can read them offline from **About Dayward Gallery…** in the tray menu.

### GitHub Actions

The [build workflow](../.github/workflows/build.yml) builds and tests pull requests to `main`
when they are opened, updated, or reopened. It checks the merged commit when a pull request merges.
Pushing a new `vMAJOR.MINOR.PATCH` tag starts the [release workflow](../.github/workflows/release.yml).
It builds, tests, and packages the tagged commit, then publishes the Windows installer on GitHub Releases.

The README and updater use `torabi-ali/DaywardGallery`. The workflow reads notes from
`docs/release-notes/X.Y.Z.md` in the tagged commit and checks the release title and notes before upload.

The tag run checks the version, builds the solution, runs the tests, and packages the same
Windows x64 executable as the local publish. It checks the published executable's product name,
company, description, copyright, file version, and product version against the project metadata.
The job uploads `DaywardGallery.exe`, reads the release back by ID, and checks that it has one
asset with the expected name, size, and SHA-256 digest. It then publishes the draft as the
latest stable release. On retry it reuses the release for that tag. If a public release and
draft share a tag, the job uses the public release. The job stops if it finds extra assets or
an installer that differs from the build artifact.

For a transient failure, rerun **Publish stable release** from the original run to reuse its
tested artifact. A rerun uses the workflow from the tagged commit. If the workflow needs a
code fix or the release cannot be edited, merge the fix and use a new patch version and tag.

### Verify the release

In a test repository with Actions enabled, open a pull request and confirm that **Windows
build** passes. Push a three-part tag that differs from the project version and confirm that
**Check release tag** fails and **Publish stable release** is skipped. Include the versioned
notes in the test commit. Push the matching tag and confirm that both jobs pass.

From an empty directory on Windows, use the GitHub CLI to inspect the release. Set `$repository`
to the repository you are testing. To test the in-app update, build the starting version with
`ReleaseUpdates.Repository` set to the test repository and use the installed app smoke checks.
[Updater source](../src/Infrastructure/Windows/ReleaseUpdates.cs) ·
[Installed app smoke checks](smoke-checks.md#installed-app)

```powershell
$repository = 'torabi-ali/DaywardGallery'
$name = 'DaywardGallery.exe'
$release = gh api "repos/$repository/releases/latest" | ConvertFrom-Json
$release | Select-Object tag_name, draft, prerelease
$release.assets | Select-Object name, size, digest
gh release download $release.tag_name --repo $repository --pattern $name
$file = Get-Item -LiteralPath $name
$version = $file.VersionInfo
"v$($version.FileMajorPart).$($version.FileMinorPart).$($version.FileBuildPart)"
$file.Length
'sha256:' + (Get-FileHash -LiteralPath $name -Algorithm SHA256).Hash.ToLowerInvariant()
```

Confirm that the latest release has the expected tag, that both `draft` and `prerelease` are
false, and that the release has one installer named `DaywardGallery.exe`. Compare the displayed file
version with the tag and compare the file length and SHA-256 digest with the asset fields.
Check that the release has notes. Open the README **Windows x64 releases** link while signed out and
download the installer. Use a test Windows profile to check the install and in-app update
with the [installed app smoke checks](smoke-checks.md#installed-app).

[dotnet-10]: https://dotnet.microsoft.com/en-us/download/dotnet/10.0
