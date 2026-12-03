# Development

Build on Windows with an SDK that supports .NET 9. To run the app from source, install the .NET 9 Desktop Runtime. Run these PowerShell commands from the repository root.

```powershell
dotnet build .\BingWallpaper.sln
dotnet run --project .\src\BingWallpaper.csproj
```

When you run from source, the app stores `BingWallpaper.db` and `Logs` next to the executable. An installed app keeps
these files in `%LOCALAPPDATA%\BingWallpaper`. The app applies SQLite migrations at startup. The default image directory
is `%USERPROFILE%\Pictures\BingWallpaper`. Starting the app can download images and update the current user's startup
registry entry. See the [manual smoke checks](smoke-checks.md) for what to verify on Windows.

## Application settings

`src/appsettings.json` supplies defaults in the `ApplicationSettings` section. The build embeds these
defaults in the app. The Settings window saves changes to
`%LOCALAPPDATA%\BingWallpaper\appsettings.json`. Values in that file override the defaults. Restart
the app after editing the file by hand. The app expands Windows environment variables in `BasePath`.

If the per-user file is missing, the app imports settings from the old SQLite `Settings` table when
it finds them. SQLite stores the image history.

## Logging

`App` registers Serilog as the file provider for `ILogger<T>`. Serilog writes one JSON record per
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

Use the EF Core 9 `dotnet-ef` tool to add a migration. Replace `MigrationName` with a descriptive name. The project contains both the EF Core context and the design-time factory.

```powershell
dotnet ef migrations add MigrationName --project .\src\BingWallpaper.csproj --context ApplicationDbContext --output-dir Data/Migrations
```

Review the migration and model snapshot in `src/Data/Migrations/`. Check that the migration works with a fresh database and with a copy of an existing database.

## Windows release

Set `<Version>` in `src/BingWallpaper.csproj` to a new three-part version. Publish a self-contained executable for
64-bit Windows. The same executable installs the app and runs it from
`%LOCALAPPDATA%\Programs\BingWallpaper`.

```powershell
dotnet publish .\src\BingWallpaper.csproj -c Release -r win-x64 --self-contained `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=embedded `
    -o .\artifacts\windows
Copy-Item .\artifacts\windows\BingWallpaper.exe .\artifacts\windows\BingWallpaper-win-x64.exe -Force
```

Run the published executable on a test Windows profile before publishing. Attach only
`BingWallpaper-win-x64.exe` from the publish output to the GitHub release. Use the tag `v<Version>`, for example
`v2.9.2`, and mark the release as the latest stable release. The app uses that release to check for updates. Before it
installs an update, it checks the file size and SHA-256 digest from GitHub and matches the executable version to the tag.

[otel-logs]: https://opentelemetry.io/docs/specs/otel/logs/data-model/
[otel-http]: https://opentelemetry.io/docs/specs/semconv/registry/attributes/http/
