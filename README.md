<!-- PROJECT LOGO -->
<div align="center">
  <a href="https://github.com/torabi-ali/BingWallpaper">
    <img src="src/logo.ico" alt="Logo" width="80" height="80">
  </a>

  <h3 align="center">Bing Wallpaper</h3>

  <p align="center">
    Download Bing image everyday!
    <br />
    <a href="docs/development.md"><strong>Explore the docs »</strong></a>
    <br />
    <br />
    <a href="https://github.com/torabi-ali/BingWallpaper/releases/latest">Download</a>
    ·
    <a href="https://github.com/torabi-ali/BingWallpaper/issues">Report Bug</a>
    ·
    <a href="https://github.com/torabi-ali/BingWallpaper/issues">Request Feature</a>
  </p>
</div>



<!-- ABOUT THE PROJECT -->
## About Bing Wallpaper

This project is a long-standing hobby of mine. It automatically downloads the Bing image of the day and saves it in a folder that you can use to create a slideshow for your Windows theme settings. After a short period, you will have an amazing wallpaper slideshow that never bores you.



### Built With

The project originally was written by .NET Framework. I tried to migrate to .NET 8 as a playground and have some fun with it which turned out supoer fun.


* MVVM Architecture
* .NET 10 LTS
* SQLite
* WPF Fluent theme and Material Design in XAML
* Serilog

## Install and update

For Windows x64, download and run `BingWallpaper.exe` from the [latest release](https://github.com/torabi-ali/BingWallpaper/releases/latest).
BingWallpaper installs for your Windows user and opens when the installation finishes. After you exit the app, start it
again from the Start menu.

Select **Check for updates** in BingWallpaper to download and install a newer release. In-app updates from releases
with only `BingWallpaper.exe` require version 3.0.1 or later. If an older version does not offer an update, run the
installer manually.

To remove the app, select **Exit** from its system tray menu, then use **Settings > Apps > Installed apps** in Windows.
Uninstall keeps your settings, image history, and downloaded wallpapers.

If you use an older Inno Setup release, close it before you run the new installer. The first install copies its SQLite
history if Windows still lists the old installation. After you verify your history in the new app, you can uninstall
the old version from Windows.

If you see an error, open the daily log in `%LOCALAPPDATA%\BingWallpaper\Logs` and read the
`RenderedMessage` field. See the [logging guide](docs/development.md#logging).

## Use the system tray

Select **Close** or the title bar **X** to hide the window and keep BingWallpaper running. Click
the BingWallpaper icon in the system tray to reopen the window. Right-click the icon for
**Open BingWallpaper**, **Open wallpapers folder**, **Settings**, and **Exit**.

While BingWallpaper runs, it checks for new wallpapers every five minutes and retries failed
downloads automatically.

If the wallpapers folder is unavailable when BingWallpaper starts, the app shows the path and
offers to open **Settings**. Save a usable **Base Path**. The next download uses that folder.

If the icon is in the hidden icon menu, open Windows **Settings > Personalization > Taskbar**.
Under **Other system tray icons**, turn on **BingWallpaper** to keep it visible on the taskbar.
Windows saves this choice. [Microsoft taskbar guidance][taskbar]

## Repository layout

- `src/` contains the WPF app. `Wallpapers/` and `Settings/` each contain their windows, view models, and services.
- `tests/` contains the automated tests.
- `docs/` contains the [development guide](docs/development.md) and [manual smoke checks](docs/smoke-checks.md).


<!-- LICENSE -->
## License

This project is licensed under the [MIT License](LICENSE.txt). Feel free to use, modify, and distribute this codebase according to the terms and conditions of the license.

[taskbar]: https://support.microsoft.com/en-us/windows/experience/personalization/customize-the-taskbar-in-windows
