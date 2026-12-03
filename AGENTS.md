# BingWallpaper agent guide

BingWallpaper is a Windows WPF application that downloads Bing images for use as wallpapers or in a Windows slideshow. `src/BingWallpaper.csproj` is the application's only project and targets `net9.0-windows`.

| Folder | Where to work |
| --- | --- |
| `src/Views/`, `src/ViewModels/`, `src/Helpers/` | XAML views, MVVM view models, and WPF helpers. `src/App.xaml.cs` registers services and applies SQLite migrations. |
| `src/Services/`, `src/Dtos/` | Bing downloads, settings persistence, and the XML and settings data types. |
| `src/Data/` | EF Core context and design-time factory, models, and migrations. |
| `src/Infrastructure/` | Registry, native wallpaper calls, and application settings that affect Windows. |
| `test/`, `doc/` | Manual smoke checks and development documentation. |

- Start with a short, ordered checklist. Read the affected code, keep changes focused, and follow `.editorconfig` and the conventions in nearby files. Use file-scoped namespaces, four-space C# indentation, and braces on their own lines.
- Reuse `BaseViewModel`, `RelayCommand`, and the existing XAML bindings. Use the WPF dispatcher to update bound collections from background work.
- `MainViewModel` loads saved images before requesting recent images. `BingDownloaderService` uses the named `Default` HTTP client, reads Bing's XML archive response, checks for an existing URL, and saves date-named JPEGs. When changing this flow, account for both the SQLite row and the image file if a download fails or is retried.
- `SettingService` stores settings as string values keyed by `ApplicationSettings` property names. When adding, renaming, or changing the type of a property, handle existing rows and supply a default for missing values.
- Keep EF Core operations sequential when they share the singleton `ApplicationDbContext`. Add an EF Core migration in `src/Data/Migrations/` for schema changes.
- Run `dotnet build .\BingWallpaper.sln` from the repository root and follow the relevant [manual smoke checks](test/README.md). Review the final diff and report any checks you could not run. Keep generated build and installer output, databases, logs, and downloaded images out of commits.

See the [development guide](doc/development.md) for run, migration, and packaging commands.
