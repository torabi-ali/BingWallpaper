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

When you run from source, the app stores `BingWallpaper.db` and `Logs` next to the executable. An installed app keeps
these files in `%LOCALAPPDATA%\BingWallpaper`. The app applies SQLite migrations at startup. The default image directory
is `%USERPROFILE%\Pictures\BingWallpaper`. Starting the app can download images and update the current user's startup
registry entry. See the [manual smoke checks](smoke-checks.md) for what to verify on Windows.

## Visual Studio Code

1. Open the repository folder in VS Code on Windows. Install the recommended **C#** extension
   from Microsoft.
2. Press **Ctrl+Shift+B** to build the solution in Debug mode.
3. Set a breakpoint in the C# source. In **Run and Debug**, select **Debug BingWallpaper** and
   press **F5**. VS Code builds the solution before it starts the WPF app.

The build task uses `dotnet` from VS Code's environment. If you have a separate .NET 10 SDK,
put its directory first on `PATH` before starting VS Code.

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

[dotnet-10]: https://dotnet.microsoft.com/en-us/download/dotnet/10.0
[otel-logs]: https://opentelemetry.io/docs/specs/otel/logs/data-model/
[otel-http]: https://opentelemetry.io/docs/specs/semconv/registry/attributes/http/
