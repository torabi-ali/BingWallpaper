# BingWallpaper

Save the daily Bing photo on Windows. Browse your saved photos, set one as your desktop wallpaper,
or use the collection in a Windows slideshow. BingWallpaper is an independent app by Ali Torabi.

[**Download for Windows x64**][download] · [Report an issue][issues]

## Get started

1. Open the latest release. Under **Assets**, download **BingWallpaper.exe**. [Download][download]
2. Run the file. The installer includes .NET, installs for your Windows account, and opens the
   gallery when it finishes.
3. Select a photo and choose **Set as wallpaper**, or [set up a Windows slideshow](#set-up-a-windows-slideshow).

By default, the app saves photos to `Pictures\BingWallpaper` in your user folder. Change this
folder in **Wallpaper setup…** from the system tray. To open the app after you exit, search for
**BingWallpaper** in the Start menu.

The app downloads new wallpapers in UHD by default. If Bing's UHD image is unavailable or
cannot be read, the app downloads the standard image. To use the standard image for new
downloads, clear **Prefer UHD** in **Wallpaper setup…** and select **Save**.
Previously saved wallpapers keep their original files.

Wallpaper downloads follow your Windows country or region and preferred languages. Changes take
effect on the next refresh. The gallery shows the edition Bing returned, including **Global**
when Bing supplies its global feed.

Gallery dates and refresh times use your Windows regional format. New JPEG filenames use Bing's
publication date in `yyyyMMdd` format, such as `20261206.jpg`. If several photos share a date,
additional files get a suffix such as `20261206-2.jpg`. Saved photos keep their original names.

## Update and uninstall

Right-click the system tray icon and choose **Manage app > Check for app updates** to install a
newer release. If you have a version earlier than 3.0.1, download and run the installer. [Download][download]

To remove BingWallpaper, choose **Manage app > Uninstall BingWallpaper…** from the tray menu.
Choose **Uninstall** to confirm. Your settings, image history, and downloaded
wallpapers stay on this PC. To use Windows **Settings > Apps > Installed apps**, exit BingWallpaper first.

If you use an older Inno Setup release, close it before you run the new installer. The first
install copies its SQLite history if Windows still lists the old installation. After you verify
your history in the new app, you can uninstall the old version from Windows.

## Browse saved wallpapers

Select a photo to see its date and credit. Use **Load older wallpapers** for more history.
Use **Set as wallpaper** to apply it, **Show in folder** to select the saved JPEG in File Explorer,
or **Open image on Bing** to open the image in your browser. If the photo has a saved Bing search
link, use **Learn about this photo** to open results about its subject. You can still use saved
photos when Bing is unavailable. Select **Retry** to check again.
After you set a wallpaper, a short message appears in the gallery and closes automatically.

## Set up a Windows slideshow

1. Right-click the BingWallpaper tray icon and choose **Wallpaper setup…**.
2. Use **Browse…** or enter a full path to change the **Wallpaper folder**. Select **Copy path**
   to copy the folder path.
3. Select **Open Windows Background settings**. BingWallpaper saves any edits before it opens
   Windows Settings. Select **Slideshow** and choose the wallpaper folder you copied.

New wallpapers go to the selected folder. Older wallpapers stay in their original folders and
remain in the gallery. On a new installation, the app starts at sign-in by default. To change
this, clear **Start BingWallpaper when I sign in** in **Wallpaper setup…** and select **Save**.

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

## Support and development

To find your version, right-click the tray icon and choose **About BingWallpaper…**. If you see
an error, the daily log is in `%LOCALAPPDATA%\BingWallpaper\Logs`. [Report an issue][issues] ·
[Logging guide](docs/development.md#logging)

The app and tests are in `src/` and `tests/`. Follow the [development guide](docs/development.md)
to build the app and the [smoke checks](docs/smoke-checks.md) to test it on Windows.

## License and photo credits

The app source code uses the MIT License. **About BingWallpaper…** includes the license and
the dependency notices. [MIT License](LICENSE.txt) · [Third-party notices](THIRD-PARTY-NOTICES.txt)

Photo credits appear in the gallery. The use of Bing photos is subject to Microsoft's terms
and the rights of the photo owners. [Microsoft Services Agreement][bing-terms]

[download]: https://github.com/torabi-ali/BingWallpaper/releases/latest
[issues]: https://github.com/torabi-ali/BingWallpaper/issues
[bing-terms]: https://www.microsoft.com/en-us/servicesagreement#section_14f
[taskbar]: https://support.microsoft.com/en-us/windows/experience/personalization/customize-the-taskbar-in-windows
