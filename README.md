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
* WPF Fluent theme
* Serilog

## Install and update

For Windows x64, download and run `BingWallpaper.exe` from the [latest release](https://github.com/torabi-ali/BingWallpaper/releases/latest).
BingWallpaper installs for your Windows user and opens when the installation finishes. After you exit the app, start it
again from the Start menu.

Right-click the system tray icon and choose **Manage app > Check for app updates** to install a newer release. In-app updates from releases
with only `BingWallpaper.exe` require version 3.0.1 or later. If an older version does not offer an update, run the
installer manually.

To remove BingWallpaper, choose **Manage app > Uninstall BingWallpaper…** from the tray menu.
Choose **Uninstall** to confirm. Your settings, image history, and downloaded
wallpapers stay on this PC. To use Windows **Settings > Apps > Installed apps**, exit BingWallpaper first.
The installed copy includes **Manage app**.

If you use an older Inno Setup release, close it before you run the new installer. The first install copies its SQLite
history if Windows still lists the old installation. After you verify your history in the new app, you can uninstall
the old version from Windows.

If you see an error, open the daily log in `%LOCALAPPDATA%\BingWallpaper\Logs` and read the
`RenderedMessage` field. See the [logging guide](docs/development.md#logging).

## Browse saved wallpapers

Select a photo to see its date and credit. Use **Load older wallpapers** for more history.
Use **Set as wallpaper** to apply it, **Show in folder** to select the saved JPEG in File Explorer,
or **Open image on Bing** to open the image in your browser. You can still use saved photos when
Bing is unavailable. Select **Retry** to check again.
After you set a wallpaper, a short message appears in the gallery and closes automatically.

## Set up a Windows slideshow

1. Right-click the BingWallpaper tray icon and choose **Wallpaper setup…**.
2. Use **Browse…** or enter a full path to change the **Wallpaper folder**. Select **Copy path**
   to copy the folder path.
3. Select **Open Windows Background settings**. BingWallpaper saves any edits before it opens
   Windows Settings. Select **Slideshow** and choose the wallpaper folder you copied.

New wallpapers go to the selected folder. Older wallpapers stay in their original folders and
remain in the gallery. In the installed app, **Start BingWallpaper when I sign in** starts
background downloads at sign-in.

## Use the system tray

When Windows starts BingWallpaper at sign-in, downloads run with the gallery hidden.
Click the tray icon to open the gallery. Use the title bar **X** to hide it again.
Right-click the icon to refresh wallpapers, open the wallpapers folder, open **Wallpaper setup…**,
or hide the gallery. **Exit BingWallpaper** stops background downloads and closes the app.

While BingWallpaper runs, it checks for new wallpapers every five minutes and retries failed
downloads automatically. Choose **Refresh wallpapers** for an immediate check. In the window,
press **Alt+R** to refresh. To use the tray menu with the keyboard, press **Win+B**, select the
BingWallpaper icon, and press **Shift+F10**.

When the gallery is in the background, manual refresh results, folder errors, and update check
results appear as Windows tray notifications. Windows controls when these notifications appear.
Scheduled refreshes run quietly. The tray tooltip shows the last check time. The gallery shows
refresh progress and recovery options when needed.

If the wallpapers folder is unavailable at startup, the gallery shows the path and offers
**Choose folder…**. Enter or browse to a usable **Wallpaper folder**, then select **Save**.
The next download uses that folder.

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
