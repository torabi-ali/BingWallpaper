# Development

Build on Windows with the [.NET 10 SDK][dotnet-10]. The SDK includes the .NET 10 Desktop Runtime.
To run the build output on a machine without the SDK, install the .NET 10 Desktop Runtime.
The self-contained Windows release includes the runtime.

Run `dotnet --version` from the repository root to confirm that the active SDK starts with `10.0`.
If the command selects a newer SDK, use `dotnet.exe` from a separate .NET 10 SDK installation
for the PowerShell commands below.

```powershell
dotnet build .\BingWallpaper.slnx
dotnet run --project .\src\BingWallpaper.csproj
```

[`Program.Main`](../src/Program.cs) handles installation commands, configures services and logging,
applies SQLite migrations, and loads and applies settings. It then loads `App.xaml` and starts
the WPF message loop. `App.xaml.cs` manages the windows and system tray.

Source builds run as **BingWallpaper Dev** in both Debug and Release. The published single-file
installer installs **BingWallpaper**. Each Windows account can run one instance of each app at the
same time. A duplicate launch exits quietly. Use the existing tray icon to reopen its gallery.

| App | Settings, database, and logs | Default wallpaper folder |
| --- | --- | --- |
| BingWallpaper | `%LOCALAPPDATA%\BingWallpaper` | `%USERPROFILE%\Pictures\BingWallpaper` |
| BingWallpaper Dev | `%LOCALAPPDATA%\BingWallpaper.Dev` | `%USERPROFILE%\Pictures\BingWallpaper Dev` |

Development starts with its own settings and history. Earlier source builds stored history beside
the executable and used the installed app's settings. Those files stay in their original locations.
Only the installed app offers Windows sign-in startup. Launch the installed app once to apply its
saved sign-in choice if an older source build changed the registration. Use a test Windows profile
when testing installation, sign-in, or changes to the desktop wallpaper. See the
[manual smoke checks](smoke-checks.md).

## Automated tests

Run the MSTest suite from the repository root on Windows.

```powershell
dotnet test .\BingWallpaper.slnx
```

After package restore, the tests run offline with temporary settings files and SQLite databases.
Mirror the source folder under `tests/`. Name each test file `<SourceFile>Tests.cs`, for example
`tests/Settings/SettingServiceTests.cs`.

- Wallpaper tests cover history order and paging, download scheduling, file and database writes,
  duplicate images, failed downloads, and retries.
- Settings tests cover defaults, legacy import, JSON overrides, and unknown keys. Wallpaper setup
  tests cover folder validation, the clipboard, save and cancel, and the handoff to Windows. They
  also check that the dialog keeps the draft open when the settings file is malformed or locked.
- Update and installer tests cover release selection, asset verification, interrupted downloads,
  executable replacement and rollback, and legacy database copy.

Use the [manual smoke checks](smoke-checks.md) for tray interaction, WPF bindings, registry and
shortcut changes, the desktop wallpaper, and the installed update process.

## Visual Studio Code

1. Open the repository folder in VS Code on Windows. Install the recommended **C#** extension
   from Microsoft.
2. Press **Ctrl+Shift+B** to build the solution in Debug mode.
3. Set a breakpoint in the C# source. In **Run and Debug**, select **Debug BingWallpaper** and
   press **F5**. VS Code builds the solution before it starts the WPF app.

The build task uses `dotnet` from VS Code's environment. If you have a separate .NET 10 SDK,
put its directory first on `PATH` before starting VS Code.

## Application settings

`src/appsettings.json` supplies defaults in the `ApplicationSettings` section.
`src/appsettings.Development.json` overrides specific defaults for the source build. The build
embeds both files. Wallpaper setup saves changes to `appsettings.json` in the active app data folder.
Values in that file override the defaults. Restart the app after editing the file by hand.
The app expands Windows environment variables in `BasePath`.

`PreferUhd` defaults to `true`. When it is `true`, the downloader uses the feed's `urlbase` to
request the UHD JPEG first. It uses the standard `url` if the UHD request or JPEG decode fails.
The standard URL identifies the wallpaper in history at either resolution. The preference
applies to new downloads.

Each refresh uses the Windows country or region and preferred languages to select the Bing market.
If Windows supplies no usable country code, the app requests the Global edition. The app reads the
returned edition from Bing's image identifiers and shows **Global** for `ROW`. Each request reads
up to eight entries. The app reuses a recent archive until the next expected publication time.
If the feed gives no usable publication time or the expected time has passed, it checks again
after 15 minutes. The next refresh can retry a failed archive request.

Wallpaper setup saves edits when you select **Save** or **Open Windows Background settings**.
The app ignores an old `WallpaperRegion` key and removes it the next time it saves settings.
It preserves other JSON keys and sections. An unavailable folder or a settings file error keeps
the draft open and the active settings in use. If Windows rejects the startup choice after the
app saves the file, the dialog reports the partial save so you can retry. **Copy path** copies
the expanded folder path without saving the draft.

If the per-user file is missing, the app imports settings from the old SQLite `Settings` table when
it finds them. SQLite stores the image history.

The gallery uses the saved `InitialLoadingImageCount` for the first page. It uses 10 when the
value is missing, invalid, or less than 1, and caps larger values at 100. **Load older wallpapers**
loads up to 10 more at a time.

## Logging

`Program` registers Serilog as the file provider for `ILogger<T>`. Serilog writes one JSON record per
line to `Logs/BingWallpaper-YYYYMMDD.jsonl` and closes the file on exit. The app logs at `Warning`
and above by default. Successful downloads and images that already exist do not produce entries.

Open the log for the day that the error occurred. Start with `RenderedMessage` for the failed step
and cause. Use `Timestamp`, `Level`, and `SourceContext` to find related entries. For example, HTTP
503 while requesting the image means Bing is temporarily unavailable. For a file write error,
check the configured wallpaper folder, its write permissions, and free space. The `Exception`
field contains details for further investigation. Review exception text for local paths before
sharing a record.

The local records keep log messages, exceptions, and typed attributes available for a future
OpenTelemetry Protocol (OTLP) exporter. Map `RenderedMessage` to the log body, and
`service.name` and `service.version` to the resource. When Bing returns an HTTP error, the record
includes the numeric `http.response.status_code` attribute. The app keeps logs on the local device.
[OpenTelemetry log data model][otel-logs] · [HTTP attributes][otel-http]

## SQLite migrations

Restore the repository's EF Core 10 `dotnet-ef` tool before adding a migration. Replace
`MigrationName` with a descriptive name. The project contains the EF Core context and the
design-time factory.

```powershell
dotnet tool restore
dotnet tool run dotnet-ef migrations add MigrationName --project .\src\BingWallpaper.csproj `
    --context ApplicationDbContext --output-dir Data/Migrations
```

Review the migration and model snapshot in `src/Data/Migrations/`. Check that the migration works with a fresh database and with a copy of an existing database.

## Windows release

Set `<Version>` in `src/BingWallpaper.csproj` to a new three-part version. The release is a
self-contained executable for 64-bit Windows. The same executable installs the app and runs it from
`%LOCALAPPDATA%\Programs\BingWallpaper`.

### Installation and update handoff

The running app checks GitHub and verifies the download size, SHA-256 digest, and file version.
It saves the verified release as `BingWallpaper.pending`. The app starts a temporary copy of
itself named `BingWallpaper-update.exe` and exits. The copy waits for the app process to exit and
takes the installation lock before it replaces the executable, updates registration, and restarts
the app. First install and manual upgrades use the same placement and registration code.

The replacement keeps a backup of the previous executable until restart. If registration or
process launch fails after replacement, the installer restores the backup. If the update reports
an error after the app has closed, open BingWallpaper from Start and check for updates again.
On a successful update, the restarted app waits for the helper to exit and removes the helper
and backup. Keep support for `--finish-update <process-id>` in later releases so they can perform
this cleanup. For uninstall, the installed app waits for its maintenance helper to signal that
it has started. The helper waits for the parent process to exit before it takes the installation
lock. Windows uses `cmd.exe` to remove the helper after it exits.

### Local publish

```powershell
dotnet publish .\src\BingWallpaper.csproj -c Release -r win-x64 --self-contained `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=embedded `
    -o .\artifacts\windows
```

Run the published executable on a test Windows profile before you push the release tag. Follow the
[installation and update checks](smoke-checks.md#installed-app).

Run the command below to check the metadata shown in File Explorer under **Properties > Details**.
File version uses four parts. Product version uses the three-part project version.

```powershell
(Get-Item .\artifacts\windows\BingWallpaper.exe).VersionInfo |
    Format-List FileDescription, ProductName, CompanyName, LegalCopyright, FileVersion, ProductVersion
```

When you change a bundled dependency or the Windows runtime, check the published files against
the [third-party notices](../THIRD-PARTY-NOTICES.txt). The .NET runtime pack supplies its
`LICENSE.TXT` and `THIRD-PARTY-NOTICES.TXT`. The app embeds the project license and the notices
so users can read them offline from **About BingWallpaper…** in the tray menu.

### GitHub Actions

The [build workflow](../.github/workflows/build.yml) builds and tests pull requests to `main`
when they are opened, updated, or reopened. It checks the merged commit when a pull request merges.
Pushing a new `vMAJOR.MINOR.PATCH` tag starts the [release workflow](../.github/workflows/release.yml).
It builds, tests, and packages the tagged commit, then publishes the Windows installer on GitHub Releases.

After you merge the version change, tag the release commit and push that tag. Use the exact
project version with a lowercase `v` prefix. For example, use the commands below for version
`2.9.2` with the release commit checked out.

```powershell
git tag v2.9.2
git push origin v2.9.2
```

The tag run checks the version, builds the solution, runs the tests, and packages the same
Windows x64 executable as the local publish. It checks the published executable's product name,
company, description, copyright, and product version against the project metadata.
The job uploads `BingWallpaper.exe`, reads the release back by ID, and checks that it has one
asset with the expected name, size, and SHA-256 digest. It then publishes the draft as the
latest stable release. On retry it reuses the release for that tag. If a public release and
draft share a tag, the job uses the public release. The job stops if it finds extra assets or
an installer that differs from the build artifact.

For a transient failure, rerun **Publish stable release** from the original run to reuse its
tested artifact. A rerun uses the workflow from the tagged commit. If the workflow needs a
code fix or the release cannot be edited, merge the fix and use a new patch version and tag.
For `v3.0.0`, the metadata check looked up the public release after uploading to a draft with
the same tag. The `v3.0.1` workflow used the same release ID for upload and verification.

### Verify the release

In a test repository with Actions enabled, open a pull request and confirm that **Windows
build** passes. Push a three-part tag that differs from the project version and confirm that
**Check release tag** fails and **Publish stable release** is skipped. Push the matching tag
and confirm that both jobs pass.

From an empty directory on Windows, use the GitHub CLI to check what the updater sees. Set
`$repository` to the test repository when verifying a test run.

```powershell
$repository = 'torabi-ali/BingWallpaper'
$name = 'BingWallpaper.exe'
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
false, and that the release has one installer named `BingWallpaper.exe`. Compare the displayed file
version with the tag and compare the file length and SHA-256 digest with the asset fields.
Check that the release has notes. Open the README **Download** link while signed out and
download the installer. Use a test Windows profile to check the install and in-app update
with the [installed app smoke checks](smoke-checks.md#installed-app).

[dotnet-10]: https://dotnet.microsoft.com/en-us/download/dotnet/10.0
[otel-logs]: https://opentelemetry.io/docs/specs/otel/logs/data-model/
[otel-http]: https://opentelemetry.io/docs/specs/semconv/registry/attributes/http/
