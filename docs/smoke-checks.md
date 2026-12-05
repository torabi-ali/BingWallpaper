# Manual smoke checks

Run the [automated tests](development.md#automated-tests), then build and run the app using
the [development guide](development.md). Use a test Windows profile to isolate startup registry
and wallpaper changes.

- First launch. Confirm the app creates a database next to the executable, downloads images to the configured folder, and shows the images in the main window.
- Repeat launch. Confirm existing images are visible and the app does not add duplicate entries. When changing downloads or retries, also check an interrupted or failed download.
- Failed wallpaper download. Start with a fresh test database and make Bing unavailable. Wait for
  the download error in the main window, then exit from the tray menu. In today's `BingWallpaper-*.jsonl`
  file under `Logs`, confirm that one `Error` record gives the wallpaper date, failed step, and cause.
  Check for the `BingWallpaper.Wallpapers.BingDownloaderService` category and an exception. If Bing
  returned an HTTP error, check the numeric `http.response.status_code` attribute. For an installed
  run, find the log in `%LOCALAPPDATA%\BingWallpaper\Logs`. Restart the app while Bing is still
  unavailable, then restore the connection while the app runs. Check that the app retries within
  five minutes of the failed pass and the missing wallpaper appears once in the history.
- Unavailable archive image. Start with history two days behind. Use test HTTP responses that
  return 404 for yesterday's image and serve today's image. Check that the same refresh saves
  today's JPEG and shows one history entry for it. Check the log for one 404 for yesterday. Let
  another refresh run and confirm there is still one JPEG and one history entry for today.
- Settings and UI. Save settings and confirm `%LOCALAPPDATA%\BingWallpaper\appsettings.json`
  contains the new values. Relaunch the app and confirm the values persist. Select an image and
  check that the preview and wallpaper command use it.
- Failed wallpaper change. In a test Windows profile with at least two saved images, exit
  BingWallpaper from the tray and rename one JPEG in File Explorer. Start BingWallpaper and
  select the history entry for the renamed JPEG. Select **Set Wallpaper**. Check that the dialog
  gives the cause or tells you to select another image. Dismiss the dialog, select a different
  image, and select **Set Wallpaper** again. Check that Windows shows the second image on the
  desktop. Restore the first JPEG's name.
- Settings save failures. Keep a copy of the valid file in the test profile. With Settings open,
  make the file invalid JSON and select **Save**. Restore the valid file, open it for reading with
  `System.IO.FileShare.Read`, and select **Save** again while the stream stays open. For each
  failure, check that Settings shows an error, stays open with the edits, and keeps the file and
  active settings intact. Close the stream and save again. Check that the edits take effect,
  including the Windows startup choice, and that Settings closes.
- Unavailable wallpaper folder. In a test profile with a wallpaper due for download, close the
  app and set `ApplicationSettings.BasePath` in `appsettings.json` to a folder on a disconnected
  drive or to the path of an existing file. Start the app. Check that the main window opens and
  the warning shows the configured path. Select **Yes** to open **Settings**. Try to save the
  unavailable path and check that Settings shows an error, keeps the edits, and leaves the
  settings file intact. Save a usable **Base Path**. Within five minutes, check that the new JPEG
  appears in that folder and the main window shows one history entry for it. Repeat the startup
  check with the unavailable path and select **No**. Check that the app stays open and the
  **Settings** button still works.
- Database upgrade. In a test profile without a per-user settings file, place a copy of an existing
  `BingWallpaper.db` beside the executable. Verify the app imports the saved settings into JSON
  and preserves image history. Save a different value and restart to verify the app uses the JSON value.

## System tray

1. Start BingWallpaper and find its icon in the system tray or the hidden icon menu. Select a
   saved wallpaper. Use **Close** to hide the window, then select **Open BingWallpaper** from the
   icon menu. Check that the same wallpaper is selected and the window comes to the front.
   Repeat with the title bar **X** and by clicking the icon. Minimize the window, then reopen it
   from the tray. Check that there is still one icon and the window returns to its normal size.
2. With the main window hidden, select **Settings** from the tray. Edit a value without saving,
   minimize Settings, and select **Settings** again. Check that the same window and edit return.
   Open Settings from the main window and confirm it brings the same Settings window forward.
   Close Settings, reopen it, and confirm the unsaved edit is gone.
3. Use **Open wallpapers folder** and check that File Explorer opens the configured folder.
   With a temporary wallpaper folder, rename it while BingWallpaper runs, then select the
   action again. Check that BingWallpaper shows a message and stays running.
4. On Windows 11, open **Settings > Personalization > Taskbar > Other system tray icons**. Turn
   on **BingWallpaper** and check that its icon moves out of the hidden icon menu. With both
   BingWallpaper windows open, select **Exit**. Check that the process ends and the icon is gone.
   Start the same executable again and check that the icon is still visible on the taskbar.
5. In a Windows test profile, hide the main window and sign out. Verify sign-out completes
   without a prompt from BingWallpaper. In the installed app, accept an update and hide the main
   window during the download. Check that the old process exits and the new version starts with
   one tray icon.
6. Leave the app in the tray across a date change. After Bing publishes its next image, check that
   the slideshow folder receives one new date-named JPEG and the reopened window shows one history
   entry for it. Keep the app running for another check and confirm that the image stays listed once.

## Windows appearance

1. In Windows Settings, go to **Personalization > Colors**. Set the app mode to **Light** and
   choose a manual accent color. Open BingWallpaper and then open Settings. Check the surfaces
   and text in both windows.
2. With both windows open, change the app mode to **Dark** and check that both windows update.
   Choose a different accent and check both windows again. Switch back to **Light**. Start the app
   in **Dark** mode and confirm that both windows open with dark surfaces and readable text.
3. In each mode with each accent, use **Tab** to move through the buttons and Settings controls.
   Use the arrow keys to select a wallpaper. Check that the selected image, keyboard focus,
   checkbox, text fields, **Set Wallpaper**, and **Save** are easy to see.
4. With both windows open, go to **Accessibility > Contrast themes** in Windows Settings and
   apply a contrast theme. Check text, keyboard focus, and the wallpaper selection. Select a
   different wallpaper, then change and save a setting. Reopen Settings and confirm the saved
   value. Turn off the contrast theme and check that both windows use the regular colors again.

## Installed app

- First install. In a standard Windows user profile, run `BingWallpaper.exe` from Downloads
  and cancel. Confirm it leaves the app uninstalled. Run it again and confirm. Check that the app
  opens without elevation, appears in Start and Installed apps, and writes its database to
  `%LOCALAPPDATA%\BingWallpaper`. If startup is enabled, verify that it runs the installed
  executable when you sign in.
- Legacy install. Close an older Inno Setup installation with image history. Install the new version and verify that it
  shows the old history. If the per-user settings file was absent, check that it imports legacy settings. Confirm the
  old database is still present.
- Manual upgrade. Exit the installed app from its tray menu and run a higher-version executable
  from Downloads. Confirm the new version opens at the same install path with its Start
  shortcut, startup choice, settings, image history, and wallpapers. Run an older download and
  confirm the installed version stays in use.
- In-app update. Start an older built-in installation with a newer stable release available.
  Select **Check for updates** and decline. Check that the version and running app stay the same.
  Check again and accept. Confirm the app restarts at the newer version. Check the same path,
  registration, and user data as for the manual upgrade. Confirm the install folder has no
  `BingWallpaper-update.exe`, `BingWallpaper.pending`, or `BingWallpaper.previous`. Check once
  more and confirm the app reports no update.
- Failed download. Interrupt the connection after an update begins downloading. With a test HTTP
  response, also return an asset with an incorrect size, digest, or file version. Confirm each
  failure reports an error, keeps the old app running, and allows a retry with a valid asset.
- Failed replacement. In PowerShell, open the installed executable for reading with
  `System.IO.FileShare.Read` and keep that stream open. Accept the update. Confirm the helper
  reports a replacement error and the installed file still has its original version. Close the
  stream, reopen BingWallpaper, and confirm the update succeeds on retry.
- Uninstall. Exit the app from its tray menu and uninstall it through Windows Installed apps.
  Confirm it removes the executable, the helper, the Start menu shortcut, the Installed apps
  entry, and the startup entry. Reinstall and confirm the app still has its settings, history,
  and wallpapers.
