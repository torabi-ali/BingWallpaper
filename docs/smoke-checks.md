# Windows smoke checks

Build the solution and run the automated tests first. Use disposable folders for photo checks.
Use a Windows test profile for desktop, sign-in, installation, and update checks.
[Build and data paths](development.md)

## Local gallery

1. Run the Debug build. Check that the gallery and tray show **Dayward Gallery Dev** and that
   `DaywardGallery.Dev` beside the executable contains the database and `Logs` folder.
2. From the tray, open **Wallpaper setup…**. Choose a folder with more than 10 test photos, using
   JPEG, PNG, and BMP files. Include a text file and a photo in a subfolder. Save. Check that the
   gallery shows the top-level photos by newest modification date first.
3. Add, replace, and remove photos. Press **Alt+R**. Check the list, page boundaries, and current
   selection. Check that **Load older wallpapers** shows the next photos.
4. Select a photo. Check the preview, filename, and localized date. **Show in folder** selects
   the actual file in File Explorer. **Set as wallpaper** applies the photo and shows a brief result.
5. Rename the selected folder and put a file at its old path. Refresh. Check the unavailable
   folder message, **Retry**, and **Choose folder…**. Remove the test file and restore the
   folder. Refresh again and confirm that the gallery recovers.
6. In a separate test folder, start with a fresh database. Check that startup creates the
   library and that repeated scans keep one row per photo. Change folders and confirm that
   the app shows photos from the new folder and leaves the original photos in place.
7. Exit. In the test profile, back up `appsettings.json` and make the test copy invalid. Start
   the app. Check that the dialog shows the settings path and leaves the file intact. Restore
   the backup, choose **Yes**, and confirm that the gallery opens with the restored settings.

## Bing downloads

1. Use fresh app data. Before launch, set `ApplicationSettings.BasePath` in `appsettings.json`
   to an empty test folder. Start online. Confirm the available archive downloads, up to 15
   `Bing-yyyyMMdd.jpg` files. Confirm the newest photo appears first in the gallery. Use
   **Load older wallpapers** to see the rest. Refresh and check for duplicate dates.
2. Exit and restart within 12 hours. Check that the time in `bing-wallpaper.json` stays the same
   and that a downloaded photo still opens.
3. Take the test machine offline and select **Refresh wallpapers**. Check that saved
   photos remain visible, **Retry** appears, and today's file under `Logs` records a Bing warning.
   Reconnect. Check that **Retry** clears the error. The automated tests cover the 15-minute retry.

## Wallpaper setup and slideshow

1. Open **Wallpaper setup…** from the tray. Check the label and focus for **Wallpaper folder**.
   Use the native folder picker and test both confirmation and cancellation.
2. Check that **Save** is disabled for a blank path. Try a relative path and a full path occupied
   by a file. Check that **Save** shows the error and keeps the draft open. Use **Copy path** on a
   valid draft and paste it into a test window. Cancel, then reopen setup to check the saved path.
3. Choose **Open Windows Background settings** with a valid new folder. Confirm that the folder
   is saved and the gallery switches to it. In Windows Settings, select **Slideshow** and
   choose the folder. Check that Windows cycles the photos.
4. Restore the original Windows wallpaper or slideshow settings after this check.

## Tray, accessibility, and appearance

1. Hide the gallery with the title bar **X**. Use **Win+B** and **Shift+F10** to open the tray
   menu. Use the **Open** command for the running app to restore the same window and selection.
2. With the gallery hidden, refresh from the tray. Check the notification and the last-check
   time in the tooltip. Use **Exit Dayward Gallery** and confirm the icon and process are gone.
3. Check keyboard navigation and Narrator in the gallery and Wallpaper setup. Narrator should
   announce the list name, the selected filename and date, input labels, and action results.
4. Switch Windows between light, dark, and a contrast theme with both windows open. Check text,
   keyboard focus, and selection. Repeat at a higher display scaling and with the gallery narrow.
5. For an installed copy, change **Start when I sign in** and sign out and back in. Check that
   Windows honors the setting and that an enabled sign-in launch keeps the gallery hidden.

## Installed app

1. In a clean Windows profile, check **Properties > Details** and the icon for
   `DaywardGallery.exe`. Run it and cancel. Run it again and install.
2. Check Start and **Settings > Apps > Installed apps** for **Dayward Gallery** and its
   landscape icon. Confirm the executable is at
   `%LOCALAPPDATA%\Programs\DaywardGallery\DaywardGallery.exe`.
3. Install a starting build configured for the test release repository. From **Manage app**,
   choose **Check for app updates**. With a newer test release available, cancel once, then accept.
   Check that the app restarts at the new version with the selected folder and removes its update
   helper and backup. The automated updater tests cover invalid size, checksum, and version.
   [Set up a release test](development.md#verify-the-release)
4. Test uninstall from the tray. Reinstall, exit the app, and test uninstall from **Installed apps**.
   Check that both paths remove the executable, shortcut, and startup entry. Reinstall again and
   confirm that the folder setting and photos are available.
