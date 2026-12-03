# Development

Build on Windows with an SDK that supports .NET 9. To run the app from source, install the .NET 9 Desktop Runtime. Run these PowerShell commands from the repository root.

```powershell
dotnet build .\BingWallpaper.sln
dotnet run --project .\src\BingWallpaper.csproj
```

The app stores `BingWallpaper.db` next to the executable and applies migrations at startup. The default image directory is `%USERPROFILE%\Pictures\BingWallpaper`. NLog writes to the `Logs` directory. Starting the app can download images and update the current user's startup registry entry. See the [manual smoke checks](smoke-checks.md) for what to verify on Windows.

## Application settings

`src/appsettings.json` supplies defaults in the `ApplicationSettings` section. The build and publish
outputs include this file. The Settings window saves changes to
`%LOCALAPPDATA%\BingWallpaper\appsettings.json`. Values in that file override the defaults. Restart
the app after editing the file by hand. The app expands Windows environment variables in `BasePath`.

If the per-user file is missing, the app imports settings from the old SQLite `Settings` table when
it finds them. SQLite stores the image history.

## SQLite migrations

Use the EF Core 9 `dotnet-ef` tool to add a migration. Replace `MigrationName` with a descriptive name. The project contains both the EF Core context and the design-time factory.

```powershell
dotnet ef migrations add MigrationName --project .\src\BingWallpaper.csproj --context ApplicationDbContext --output-dir Data/Migrations
```

Review the migration and model snapshot in `src/Data/Migrations/`. Check that the migration works with a fresh database and with a copy of an existing database.

## Installer

Publish with `FolderProfile` to produce the self-contained `win-x64` files in
`src/bin/Release/net9.0-windows/publish/win-x64/`. Compile `installer/Setup.iss` with Inno Setup.
The installer executable goes in `artifacts/installer/`. Run `ISCC.exe` from your Inno Setup
installation or open the script in the Inno Setup Compiler.

```powershell
dotnet publish .\src\BingWallpaper.csproj -c Release -p:PublishProfile=FolderProfile
ISCC.exe .\installer\Setup.iss
```

Keep `<Version>` in `src/BingWallpaper.csproj` and `MyAppVersion` in `installer/Setup.iss` in sync
for releases.
