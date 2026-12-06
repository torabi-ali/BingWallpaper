# DaywardGallery agent guide

Dayward Gallery is a WPF application for downloading Bing wallpapers, browsing local photos,
and setting up a Windows wallpaper or slideshow. `src/DaywardGallery.csproj` targets `net10.0-windows`.

| Folder | Where to work |
| --- | --- |
| `src/Wallpapers/` | Main window, view model, Bing downloader, and local wallpaper index. |
| `src/Settings/` | Settings window, view model, and application settings storage. |
| `src/Presentation/` | Shared MVVM components and XAML view model lookup. |
| `src/Data/` | EF Core context and design-time factory, models, and migrations. |
| `src/Infrastructure/Windows/` | Installation, updates, tray icon, registry, and native calls. |
| `docs/` | Development guide, smoke checks, and release procedure. |

`src/Program.cs` registers services, configures logging, loads settings, and applies SQLite migrations.
`src/App.xaml.cs` manages the WPF windows and system tray.
`src/Infrastructure/GlobalUsings.cs` contains the app's explicit global imports. The SDK supplies
the implicit imports.

- Start with a short, ordered checklist. Read the affected code, keep changes focused, and follow `.editorconfig` and the conventions in nearby files. Use file-scoped namespaces, four-space C# indentation, and braces on their own lines.
- Record future work in [TASKS.md](TASKS.md). Update tickets as work progresses and move completed tickets to Done.
- Reuse `BaseViewModel`, `RelayCommand`, and the existing XAML bindings. Use the WPF dispatcher to update bound collections from background work.
- `WallpaperLibrary` indexes the files directly in the selected folder. It orders the gallery by file modification time and leaves source files in place. Preserve the SQLite index if a scan fails.
- `SettingService` reads embedded defaults and saves overrides in the active app data folder. See the [app data paths and defaults](docs/development.md#application-settings). Update defaults when adding, renaming, or changing a setting.
- Keep EF Core operations sequential when they share the singleton `ApplicationDbContext`. Add an EF Core migration in `src/Data/Migrations/` for schema changes.
- Keep installed app data separate from the executable in `%LOCALAPPDATA%\DaywardGallery`.
- Run `dotnet build .\DaywardGallery.slnx` from the repository root and follow the relevant [manual smoke checks](docs/smoke-checks.md). Review the final diff and report any checks you could not run. Keep generated build and installer output, databases, logs, and downloaded images out of commits.

When asked to **prepare the next release**, follow the [release procedure](docs/releasing.md).
Prepare the version, release notes, verified commit, and local annotated tag. A request to
**publish** authorizes the tag push that starts the GitHub release workflow.

See the [development guide](docs/development.md) for run, migration, and packaging commands.
