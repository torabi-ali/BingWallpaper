# BingWallpaper agent guide

BingWallpaper is a Windows WPF application that downloads Bing images for use as wallpapers or in a
Windows slideshow. `src/BingWallpaper.csproj` is the application's only project and targets
`net10.0-windows`.

| Folder | Where to work |
| --- | --- |
| `src/Wallpapers/` | Main window, view model, Bing downloads, and Bing JSON response types. |
| `src/Settings/` | Settings window, view model, and application settings storage. |
| `src/Presentation/` | Shared MVVM components and XAML view model lookup. |
| `src/Data/` | EF Core context and design-time factory, models, and migrations. |
| `src/Infrastructure/Windows/` | Installation, updates, tray icon, registry, and native calls. |
| `docs/` | Development guide and manual smoke checks. |

`src/Program.cs` registers services, configures logging, applies SQLite migrations, and loads settings.
`src/App.xaml.cs` manages the WPF windows and system tray.
`src/Infrastructure/GlobalUsings.cs` contains the app's explicit global imports. The SDK supplies
the implicit imports.

- Start with a short, ordered checklist. Read the affected code, keep changes focused, and follow `.editorconfig` and the conventions in nearby files. Use file-scoped namespaces, four-space C# indentation, and braces on their own lines.
- Record future work in [TASKS.md](TASKS.md). Update tickets as work progresses and move completed tickets to Done.
- Reuse `BaseViewModel`, `RelayCommand`, and the existing XAML bindings. Use the WPF dispatcher to update bound collections from background work.
- `MainViewModel` loads saved images before requesting recent images. `BingDownloaderService` uses the named `Default` HTTP client to read up to eight entries in one JSON archive request. It checks for existing URLs and uses Bing's publication dates for new JPEGs and history entries. When changing this flow, account for both the SQLite row and the image file if a download fails or is retried.
- `SettingService` reads embedded defaults and saves overrides in the active app data folder. See the [app data paths and defaults](docs/development.md#application-settings). When adding, renaming, or changing a setting, update the defaults and account for existing JSON and legacy SQLite values.
- Keep EF Core operations sequential when they share the singleton `ApplicationDbContext`. Add an EF Core migration in `src/Data/Migrations/` for schema changes.
- Keep installed app data separate from the executable in `%LOCALAPPDATA%\BingWallpaper`. Follow the Windows release steps in the development guide when publishing an update.
- Run `dotnet build .\BingWallpaper.slnx` from the repository root and follow the relevant [manual smoke checks](docs/smoke-checks.md). Review the final diff and report any checks you could not run. Keep generated build and installer output, databases, logs, and downloaded images out of commits.

See the [development guide](docs/development.md) for run, migration, and packaging commands.
