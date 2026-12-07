# Dayward Gallery

[![Build workflow status][build-badge]][build]
[![Latest stable release][release-badge]][download]

Dayward Gallery downloads the daily Bing wallpaper, lets you browse local photos, and helps you
set up a slideshow in Windows 11. It is an independent app by Ali Torabi.

**[Windows x64 releases][download]** · [Report an issue][issues]

| At a glance | Details |
| --- | --- |
| **Platform** | Windows 11 (x64) |
| **Photo formats** | JPEG, PNG, BMP |
| **Bing checks** | Every 12 hours while the app runs |

## Get started

1. Open a release and download **DaywardGallery.exe** under **Assets**.
2. Run the file and confirm installation for your Windows account. **Start when I sign in** is
   selected by default. Clear it to turn off automatic startup. The installer includes .NET.
3. Use the default `Pictures\DaywardGallery` folder in your user folder. To use a different
   folder, right-click the tray icon and choose **Wallpaper setup…**, then **Browse…** and **Save**.
4. Select a photo in the gallery and choose **Set as wallpaper** to apply it.

## Bing downloads

The first Bing check downloads up to 15 available wallpapers into the active wallpaper folder.
The app catches up on missed days the next time it starts, while those wallpapers are still
available from Bing. It checks every 12 hours while running, even if the gallery is hidden.
The app retries a failed check in about 15 minutes. To check immediately, choose **Retry**,
press **Alt+R**, or choose **Refresh wallpapers** from the tray.

## Browse the gallery

The gallery shows JPEG, PNG, and BMP files directly in the active folder, newest modification date
first. Select a photo to see its filename and date. Choose **Load older wallpapers** for more photos
or **Show in folder** to select the file in File Explorer. Changing folders leaves existing photos
in place. If the folder becomes unavailable, choose **Retry** or **Choose folder…**.

## Set up a Windows slideshow

1. Open **Wallpaper setup…** from the tray menu.
2. Select **Copy path** to copy the wallpaper folder path.
3. Choose **Open Windows Background settings**. The app saves your edits before opening Settings.
4. In **Personalization > Background**, select **Slideshow**, choose the copied folder, and set
   how often Windows changes the picture. [Microsoft background settings guide][background]

## Use the system tray

Start the app from the Start menu or click its tray icon to open the gallery. The title bar **X**
and **Hide to tray** keep the app running. Choose **Exit Dayward Gallery** from the tray to stop it.
To use the tray menu with the keyboard, press **Win+B**, select the Dayward Gallery icon,
and press **Shift+F10**.

While Dayward Gallery runs, it scans local files every five minutes. The tray tooltip shows
the refresh status. If Windows starts the app at sign-in, the gallery stays hidden until you
open it. To change the sign-in choice, open **Wallpaper setup…** and use **Start when I sign in**.

If Windows puts the icon in the hidden icon menu, open **Settings > Personalization > Taskbar**.
Under **Other system tray icons**, turn on **Dayward Gallery**. [Microsoft taskbar guidance][taskbar]

## Update and uninstall

Open **Manage app** in the tray menu to see the installed version. Choose **Check for app updates**.
After the download is ready, choose **Restart to update** to apply it before you exit the app.
To remove the app, choose **Manage app > Uninstall Dayward Gallery…** or exit the app and
use **Settings > Apps > Installed apps**. Your settings and photos stay on this PC.

## Support and development

Choose **About Dayward Gallery…** from the tray menu to find your version and read the licenses.
The installed app writes daily warning and error logs in `%LOCALAPPDATA%\DaywardGallery\Logs`.
If the app cannot read its settings, choose **Open settings folder** in the startup dialog. Repair
the file or move it to use the defaults, then choose **Retry**.

Build and test the app with the [development guide](docs/development.md) and
[Windows smoke checks](docs/smoke-checks.md).

[MIT License](LICENSE.txt) · [Third-party notices](THIRD-PARTY-NOTICES.txt)

[build]: https://github.com/torabi-ali/DaywardGallery/actions/workflows/build.yml
[build-badge]: https://github.com/torabi-ali/DaywardGallery/actions/workflows/build.yml/badge.svg
[release-badge]: https://img.shields.io/github/v/release/torabi-ali/DaywardGallery
[download]: https://github.com/torabi-ali/DaywardGallery/releases/latest
[issues]: https://github.com/torabi-ali/DaywardGallery/issues
[background]: https://support.microsoft.com/en-us/windows/experience/personalization/change-the-desktop-background-in-windows
[taskbar]: https://support.microsoft.com/en-us/windows/experience/personalization/customize-the-taskbar-in-windows
