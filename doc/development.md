# Development

Build on Windows with an SDK that supports .NET 9. To run the app from source, install the .NET 9 Desktop Runtime. Run these PowerShell commands from the repository root.

```powershell
dotnet build .\BingWallpaper.sln
dotnet run --project .\src\BingWallpaper.csproj
```

The app stores `BingWallpaper.db` next to the executable and applies migrations at startup. The default image directory is `%USERPROFILE%\Pictures\BingWallpaper`. NLog writes to the `Logs` directory. Starting the app can download images and update the current user's startup registry entry. See the [manual smoke checks](../test/README.md) for what to verify on Windows.

## SQLite migrations

Use the EF Core 9 `dotnet-ef` tool to add a migration. Replace `MigrationName` with a descriptive name. The project contains both the EF Core context and the design-time factory.

```powershell
dotnet ef migrations add MigrationName --project .\src\BingWallpaper.csproj --context ApplicationDbContext --output-dir Data/Migrations
```

Review the migration and model snapshot in `src/Data/Migrations/`. Check that the migration works with a fresh database and with a copy of an existing database.

## Installer

Publish with the `FolderProfile` to produce the self-contained `win-x64` files under `src/bin/Release/net9.0-windows/publish/win-x64/`. Compile `src/Setup.iss` with Inno Setup after publishing. Run `ISCC.exe` from your Inno Setup installation or open the script in the Inno Setup Compiler.

```powershell
dotnet publish .\src\BingWallpaper.csproj -c Release -p:PublishProfile=FolderProfile
ISCC.exe .\src\Setup.iss
```

Keep `<Version>` in `src/BingWallpaper.csproj` and `MyAppVersion` in `src/Setup.iss` in sync for releases.
