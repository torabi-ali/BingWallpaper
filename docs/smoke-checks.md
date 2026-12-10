# Windows smoke checks

Build the solution and run the automated tests first. Use disposable folders for photo checks.
Use a Windows test profile for desktop, sign-in, installation, and update checks.
[Build and data paths](development.md)

## Local gallery

1. Run the Debug build. Check that the gallery and tray show **Dayward Gallery Dev** and that
   `DaywardGallery.Dev` beside the executable contains the database and `Logs` folder.
2. In the gallery, choose **Folder and slideshow…**. Choose a folder with more than 10 test photos
   in JPEG, PNG, and BMP formats. Include a text file and a photo in a subfolder. Save. Check that
   the gallery shows the top-level photos by newest modification date first.
3. Add, replace, and remove photos. Press **Alt+R**. Check the list, page boundaries, and current
   selection. Check that **Load older wallpapers** shows the next photos.
4. Select a photo. Check the preview, filename, and localized date. Choose **Show in folder** to
   select the file in File Explorer. **Set as wallpaper** applies the photo and shows a brief result.
   Repeat with the gallery at its minimum width and height.
5. Rename the selected folder and put a file at its old path. Refresh. Check the unavailable
   folder message, **Retry**, and **Choose folder…**. Remove the test file and restore the
   folder. Refresh again and confirm that the gallery recovers.
6. In a separate test folder, start with a fresh database. Check that startup creates the
   library and that repeated scans keep one row per photo. Change folders and confirm that
   the app shows photos from the new folder and leaves the original photos in place.
7. Exit. In the test profile, back up `appsettings.json` and make the test copy invalid. Start
   the app. Check that the dialog shows the settings path and leaves the file intact. Select
   **Open settings folder** and check that File Explorer opens the correct folder. Select
   **Retry** while the file is invalid, then restore the backup and select **Retry** again.
   Confirm that the gallery opens with the restored settings. Repeat with **Cancel** to check exit.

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
4. After a successful check, close the app for three days. Start it online and confirm that the
   gallery shows the available Bing wallpapers published during the gap. The automated tests
   simulate this startup and a retry after one missed wallpaper fails to download.
5. Select a Bing photo in the gallery. Check its title, caption, credit, and publication date.
   Use Tab to reach **Photo source** and Enter to open it. Use the arrow keys to reach **About this
   photo**, **Open image on Bing**, and **Bing quiz** when they are available. Check the browser
   destinations. Use **Copy source details (JSON)** and paste into a text editor. Check the market,
   image URL, and archive fields.
   Press Escape to dismiss the menu and repeat at the minimum window size.
6. With a saved Bing photo selected, exit and restart offline. Confirm that its credit is still
   visible. Select a local photo and confirm that it shows its filename and modification date.
   Check for **Set as wallpaper** and **Show in folder**. Check that **Photo source** is hidden.

## Wallpaper setup and slideshow

1. Open **Folder and slideshow…** from the gallery. Use **Wallpaper setup…** in the tray to return to
   the same window. Check the label and focus for **Wallpaper folder**.
   Use the native folder picker and test both confirmation and cancellation.
2. Check that **Save** is disabled for a blank path. Try a relative path and a full path occupied
   by a file. Check that **Save** shows the error and keeps the draft open. Use **Copy path** on a
   valid draft and paste it into a test window. Cancel, then reopen setup to check the saved path.
3. Choose **Open Windows Background settings** with a valid new folder. Confirm that the folder
   is saved and the gallery switches to it. In Windows Settings, select **Slideshow** and
   choose the folder. Check that Windows cycles the photos.
4. Restore the original Windows wallpaper or slideshow settings after this check.

## Tray, accessibility, and appearance

1. In a fresh test profile, hide the gallery with the title bar **X**. Check the tray notification
   that explains how to open it again. Use **Win+B** and **Shift+F10** to open the tray menu.
   Use **Open** to restore the same window and selection. Use **Hide to tray** and then launch
   from Start with the icon in tray overflow. Confirm the same window opens and one process remains.
2. With the gallery hidden, refresh from the tray. Check the notification and the last-check
   time in the tooltip. Use **Exit Dayward Gallery** and confirm the icon and process are gone.
3. Check keyboard navigation and Narrator in the gallery and Wallpaper setup. Narrator should
   announce the list name, the selected filename and date, input labels, and action results.
4. Switch Windows between light, dark, and a contrast theme with both windows open. Check text,
   keyboard focus, and selection. Repeat at a higher display scaling and with the gallery narrow.
5. For an installed copy, change **Start when I sign in** and sign out and back in. Confirm no
   launch with the setting off. With it on, confirm that the tray is available, the gallery stays
   hidden, and Start opens the same process. Pin the icon outside overflow in Windows taskbar
   settings. Exit, restart, and confirm Windows keeps the choice.

## Installed app

1. In a clean Windows profile, check **Properties > Details** and the icon for
   `DaywardGallery.exe`. Run it and confirm **Start when I sign in** is selected by default.
   Cancel, then run it again and install with the default. Confirm the `DaywardGallery` value
   under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` points to the installed executable
   with `--sign-in`. In another clean profile, clear the checkbox and install. Confirm that the
   `DaywardGallery` value is absent.
2. Check Start and **Settings > Apps > Installed apps** for **Dayward Gallery** and its
   landscape icon. Confirm the executable is at
   `%LOCALAPPDATA%\Programs\DaywardGallery\DaywardGallery.exe`.
3. Install a starting build configured for the test release repository. Check the installed version
   under **Manage app**. Choose **Check for app updates** with a current release and then with a
   newer release that lacks the installer. Compare the messages. Go offline and check the failure
   message. Restore the connection and publish a newer test release with an installer. Cancel the
   download once, then accept it. Check the download failure message with an unavailable asset URL
   or invalid installer. Retry with a valid installer and wait for **Restart to update**. Select it
   and confirm the app restarts at the new version, keeps the selected folder and sign-in choice,
   and removes the helper and backup. The automated tests cover invalid size, checksum, and version.
   [Set up a release test](development.md#verify-the-release)
4. Test uninstall from the tray. Reinstall, exit the app, and test uninstall from **Installed apps**.
   Check that both paths remove the executable, shortcut, and startup entry. Reinstall again and
   confirm that the folder setting and photos are available.
